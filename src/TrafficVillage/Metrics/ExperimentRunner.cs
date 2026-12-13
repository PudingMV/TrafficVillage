using System.Diagnostics;
using System.Globalization;
using TrafficVillage.Model;

namespace TrafficVillage.Metrics;

public sealed record ExperimentPlan(
    IReadOnlyList<string> Controllers,
    IReadOnlyList<int> Seeds,
    int DurationTicks,
    int TickDurationSeconds = 1);

public sealed record ExperimentRunResult(
    string ControllerName,
    SimulationResult Result,
    TimeSpan WallTime,
    int TickDurationSeconds = 1);

public sealed class ExperimentRunner
{
    private readonly Func<string, SimulationConfig, SimulationResult> _runSimulation;

    public ExperimentRunner(Func<string, SimulationConfig, SimulationResult> runSimulation)
    {
        _runSimulation = runSimulation ?? throw new ArgumentNullException(nameof(runSimulation));
    }

    public IReadOnlyList<ExperimentRunResult> Run(ExperimentPlan plan)
    {
        var results = new List<ExperimentRunResult>(plan.Controllers.Count * plan.Seeds.Count);

        foreach (string controller in plan.Controllers)
        {
            foreach (int seed in plan.Seeds)
            {
                var config = new SimulationConfig(
                    Seed: seed,
                    TickDurationSeconds: plan.TickDurationSeconds,
                    DurationTicks: plan.DurationTicks);

                var sw = Stopwatch.StartNew();
                SimulationResult simResult = _runSimulation(controller, config);
                sw.Stop();

                results.Add(new ExperimentRunResult(controller, simResult, sw.Elapsed, plan.TickDurationSeconds));
            }
        }

        return results;
    }

    public static void ExportToCsv(string path, IEnumerable<ExperimentRunResult> results, bool append = false)
    {
        var inv = CultureInfo.InvariantCulture;
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        bool writeHeader = !append || !File.Exists(path);
        using var writer = new StreamWriter(path, append: append);
        if (writeHeader)
        {
            writer.WriteLine(
                "Controller,Seed,DurationSeconds,TickDurationSeconds,WallTimeMs," +
                "TotalVehiclesExited,VehiclesStillInNetwork,ThroughputPerHour," +
                "AverageWaitTimeSeconds,P95WaitTimeSeconds,MaxQueueLength,AverageStopCount");
        }

        foreach (var run in results)
        {
            SimulationMetrics m = run.Result.Metrics;
            writer.WriteLine(string.Join(",",
                run.ControllerName,
                run.Result.Seed.ToString(inv),
                run.Result.DurationSeconds.ToString("F2", inv),
                run.TickDurationSeconds.ToString(inv),
                run.WallTime.TotalMilliseconds.ToString("F1", inv),
                m.TotalVehiclesExited.ToString(inv),
                m.VehiclesStillInNetwork.ToString(inv),
                m.ThroughputPerHour.ToString("F2", inv),
                m.AverageWaitTimeSeconds.ToString("F2", inv),
                m.P95WaitTimeSeconds.ToString("F2", inv),
                m.MaxQueueLength.ToString(inv),
                m.AverageStopCount.ToString("F2", inv)));
        }
    }
}
