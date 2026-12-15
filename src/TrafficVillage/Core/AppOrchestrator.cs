using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Simulation.Controllers.Rl;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Core;

/// <summary>
/// Composition root — wires modules and runs a simulation scenario end-to-end.
/// </summary>


public sealed record CliOptions(
    string? MapPath,
    string? DemandPath,
    string ControllerName,
    int Seed,
    int DurationTicks,
    string? OutputCsvPath,
    string? ModelPath = null,
    double DemandScale = 1.0
);

public sealed class AppOrchestrator
{
    private readonly ISimulationManager _simulation;
    private readonly DemandProfile _demand;
    private readonly IReadOnlyDictionary<NodeId, ITrafficController> _controllers;
    private readonly IMetricsCollector _metrics;
    private readonly SimulationConfig _config;

    public AppOrchestrator(
        ISimulationManager simulation,
        DemandProfile demand,
        IReadOnlyDictionary<NodeId, ITrafficController> controllers,
        IMetricsCollector metrics,
        SimulationConfig config)
    {
        _simulation = simulation;
        _demand = demand;
        _controllers = controllers;
        _metrics = metrics;
        _config = config;
    }

    public static AppOrchestrator CreateDefault() =>
        new(
            new SimulationManager(),
            DemandProfile.Empty,
            new Dictionary<NodeId, ITrafficController>(),
            new NullMetricsCollector(),
            new SimulationConfig(Seed: 42, DurationTicks: 100));

    public static readonly IReadOnlySet<string> SupportedControllers =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "noop",
            "simpletimer",
            "ticket",
            "priority",
            "rl"
        };

    public static AppOrchestrator CreateFromOptions(CliOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!SupportedControllers.Contains(options.ControllerName))
        {
            throw new ArgumentException(
                $"Unknown controller '{options.ControllerName}'. Supported controllers: {string.Join(", ", SupportedControllers)}.",
                nameof(options));
        }

        var config = new SimulationConfig(
            Seed: options.Seed,
            DurationTicks: options.DurationTicks
        );

        var network = options.MapPath is not null
            ? JsonMapLoader.Load(options.MapPath)
            : RoadNetwork.GenerateRandom(numberOfNodes: 8, seed: options.Seed);

        var simulation = new SimulationManager(network);

        var demand = options.DemandPath is not null
            ? new JsonDemandLoader().Load(options.DemandPath)
            : DemandGenerator.GenerateRandom(
                network.Nodes.Values,
                options.DurationTicks,
                options.Seed,
                demandScale: options.DemandScale);

        var controllers = CreateControllers(options.ControllerName, simulation.Network, options.ModelPath);

        var metrics = new StandardMetricsCollector();

        return new AppOrchestrator(
            simulation,
            demand,
            controllers,
            metrics,
            config
        );
    }

    private static Dictionary<NodeId, ITrafficController> CreateControllers(
        string name,
        IRoadNetwork network,
        string? modelPath)
    {
        return name.ToLowerInvariant() switch
        {
            "noop" => network.Intersections.ToDictionary(intersection => intersection.Id,
                ITrafficController (_) => new NoOpController()),
            "simpletimer" => network.Intersections.ToDictionary(intersection => intersection.Id,
                ITrafficController (intersection) => new SimpleTimerController(intersection)),
            "ticket" => network.Intersections.ToDictionary(intersection => intersection.Id,
                ITrafficController (intersection) => new TicketRoundRobinController(intersection)),
            "priority" => network.Intersections.ToDictionary(intersection => intersection.Id,
                ITrafficController (intersection) => new DynamicPriorityController(intersection)),
            "rl" => CreateRlControllers(network, modelPath),
            _ => throw new ArgumentException($"Unknown controller: {name}", nameof(name))
        };
    }

    private static Dictionary<NodeId, ITrafficController> CreateRlControllers(
        IRoadNetwork network,
        string? modelPath)
    {
        RlPolicyNetwork policy;
        if (!string.IsNullOrWhiteSpace(modelPath))
        {
            policy = RlPolicyNetwork.Load(modelPath);
        }
        else if (File.Exists("rl-policy.json"))
        {
            policy = RlPolicyNetwork.Load("rl-policy.json");
        }
        else
        {
            policy = RlPolicyNetwork.CreateRandom();
        }

        var shared = new RlTrafficController(network, policy);
        return network.Intersections.ToDictionary(
            intersection => intersection.Id,
            ITrafficController (_) => shared);
    }

    public SimulationResult Run() =>
        _simulation.Run(_demand, _controllers, _metrics, _config);


    public static IReadOnlyList<ExperimentRunResult> RunExperiment(
        IReadOnlyList<string> controllers,
        IReadOnlyList<int> seeds,
        int durationTicks,
        string? mapPath = null,
        string? demandPath = null,
        string? outputCsvPath = null,
        string? modelPath = null,
        double demandScale = 1.0)
    {
        var plan = new ExperimentPlan(controllers, seeds, durationTicks);

        var runner = new ExperimentRunner((controller, config) =>
        {
            var options = new CliOptions(
                MapPath: mapPath,
                DemandPath: demandPath,
                ControllerName: controller,
                Seed: config.Seed,
                DurationTicks: config.DurationTicks,
                OutputCsvPath: null,
                ModelPath: modelPath,
                DemandScale: demandScale
            );

            return CreateFromOptions(options).Run();
        });

        var results = runner.Run(plan);

        if (!string.IsNullOrWhiteSpace(outputCsvPath))
        {
            ExperimentRunner.ExportToCsv(outputCsvPath, results);
        }

        return results;
    }

    public static void AppendResultToCsv(
        string path,
        string controllerName,
        SimulationResult result,
        TimeSpan wallTime)
    {
        var runResult = new ExperimentRunResult(controllerName, result, wallTime);
        ExperimentRunner.ExportToCsv(path, [runResult], append: true);
    }

    public static IReadOnlyList<string> GenerateChartsFromCsv(string csvPath, string outputDirectory) =>
        ChartExporter.GenerateChartsFromCsv(csvPath, outputDirectory);
}
