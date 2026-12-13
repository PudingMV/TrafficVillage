using System.Text.Json;
using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;
using TrafficVillage.Simulation.Controllers;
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
    int TickDurationSeconds,
    int DurationTicks,
    string? OutputCsvPath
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
            new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: 100));

    public static readonly IReadOnlySet<string> SupportedControllers =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "noop",
            "simpletimer",
            "ticket",
            "priority"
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
            TickDurationSeconds: options.TickDurationSeconds,
            DurationTicks: options.DurationTicks
        );

        var network = options.MapPath is not null
            ? RoadNetwork.FromDto(LoadMapDto(options.MapPath))
            : RoadNetwork.GenerateRandom(numberOfNodes: 8, seed: options.Seed);

        var simulation = new SimulationManager(network);

        var demand = options.DemandPath is not null
            ? new JsonDemandLoader().Load(options.DemandPath)
            : DemandGenerator.GenerateRandom(
                network.Nodes.Values,
                options.DurationTicks,
                options.TickDurationSeconds,
                options.Seed);

        var controllers = CreateControllers(options.ControllerName, simulation.Network);

        var metrics = new StandardMetricsCollector(config.TickDurationSeconds);

        return new AppOrchestrator(
            simulation,
            demand,
            controllers,
            metrics,
            config
        );
    }

    private static RoadNetworkDto LoadMapDto(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<RoadNetworkDto>(json)
            ?? throw new InvalidDataException($"Failed to deserialize map from '{path}'.");
    }

    private static Dictionary<NodeId, ITrafficController> CreateControllers(
        string name,
        IRoadNetwork network)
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
            _ => throw new ArgumentException($"Unknown controller: {name}", nameof(name))
        };
    }

    public SimulationResult Run() =>
        _simulation.Run(_demand, _controllers, _metrics, _config);


    public static IReadOnlyList<ExperimentRunResult> RunExperiment(
        IReadOnlyList<string> controllers,
        IReadOnlyList<int> seeds,
        int durationTicks,
        int tickDurationSeconds = 1,
        string? mapPath = null,
        string? demandPath = null,
        string? outputCsvPath = null)
    {
        var plan = new ExperimentPlan(controllers, seeds, durationTicks, tickDurationSeconds);

        var runner = new ExperimentRunner((controller, config) =>
        {
            var options = new CliOptions(
                MapPath: mapPath,
                DemandPath: demandPath,
                ControllerName: controller,
                Seed: config.Seed,
                TickDurationSeconds: config.TickDurationSeconds,
                DurationTicks: config.DurationTicks,
                OutputCsvPath: null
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
        TimeSpan wallTime,
        int tickDurationSeconds)
    {
        var runResult = new ExperimentRunResult(controllerName, result, wallTime, tickDurationSeconds);
        ExperimentRunner.ExportToCsv(path, [runResult], append: true);
    }
}
