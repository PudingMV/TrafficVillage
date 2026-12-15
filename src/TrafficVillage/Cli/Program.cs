using System.Diagnostics;
using System.Globalization;
using TrafficVillage.Core;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Controllers.Rl;

if (args.Contains("--help") || args.Contains("-h"))
{
    PrintHelp();
    return 0;
}

try
{
    ParsedCliArgs parsedArgs = ParseArguments(args);

    if (!string.IsNullOrWhiteSpace(parsedArgs.PlotCsvPath))
    {
        string outDir = parsedArgs.Options.OutputCsvPath ?? Path.Combine(Path.GetDirectoryName(parsedArgs.PlotCsvPath) ?? ".", "charts");
        var files = AppOrchestrator.GenerateChartsFromCsv(parsedArgs.PlotCsvPath, outDir);
        Console.WriteLine($"Generated {files.Count} charts in: {outDir}");
        return 0;
    }

    if (parsedArgs.RunTrain)
    {
        string modelPath = parsedArgs.Options.ModelPath ?? "rl-policy.json";
        Console.WriteLine("TrafficVillage - training RL controller...");
        Console.WriteLine($"  Map:      {parsedArgs.Options.MapPath ?? "(random per episode)"}");
        Console.WriteLine($"  Demand:   {parsedArgs.Options.DemandPath ?? "(random per episode)"}");
        Console.WriteLine($"  Episodes: {parsedArgs.Episodes}");
        Console.WriteLine($"  Duration: {parsedArgs.Options.DurationTicks} s");
        Console.WriteLine($"  Seed:     {parsedArgs.Options.Seed}");
        Console.WriteLine($"  Model:    {modelPath}");
        Console.WriteLine();

        var trainConfig = new RlTrainingConfig(
            Episodes: parsedArgs.Episodes,
            DurationTicks: parsedArgs.Options.DurationTicks,
            Seed: parsedArgs.Options.Seed,
            MapPath: parsedArgs.Options.MapPath,
            DemandPath: parsedArgs.Options.DemandPath,
            ModelOutputPath: modelPath);

        var trainResult = RlTrainer.Train(trainConfig, (ep, avgWait, totalReward) =>
        {
            if (ep == 1 || ep % 10 == 0 || ep == parsedArgs.Episodes)
            {
                Console.WriteLine(
                    $"  Episode {ep,4}/{parsedArgs.Episodes}: avgWait={avgWait.ToString("F2", CultureInfo.InvariantCulture)}s, reward={totalReward.ToString("F1", CultureInfo.InvariantCulture)}");
            }
        });

        Console.WriteLine();
        Console.WriteLine($"Training complete. Best avg wait: {trainResult.BestAverageWaitSeconds.ToString("F2", CultureInfo.InvariantCulture)}s (initial: {trainResult.InitialAverageWaitSeconds.ToString("F2", CultureInfo.InvariantCulture)}s)");
        Console.WriteLine($"Saved best policy to: {modelPath}");
        return 0;
    }

    if (parsedArgs.RunExperiment)
    {
        string csvPath = parsedArgs.Options.OutputCsvPath ?? "results/experiment.csv";

        var controllers = AppOrchestrator.SupportedControllers
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var seeds = Enumerable.Range(1, parsedArgs.Seeds).ToList();

        var results = AppOrchestrator.RunExperiment(
            controllers: controllers,
            seeds: seeds,
            durationTicks: parsedArgs.Options.DurationTicks,
            mapPath: parsedArgs.Options.MapPath,
            demandPath: parsedArgs.Options.DemandPath,
            outputCsvPath: csvPath,
            modelPath: parsedArgs.Options.ModelPath,
            demandScale: parsedArgs.Options.DemandScale);

        Console.WriteLine($"Experiment complete ({results.Count} runs, seeds=1..{parsedArgs.Seeds}, demandScale={parsedArgs.Options.DemandScale.ToString("F2", CultureInfo.InvariantCulture)}). Saved to: {csvPath}");
        PrintExperimentSummary(results);
        return 0;
    }

    Console.WriteLine("TrafficVillage - starting simulation...");
    Console.WriteLine($"  Map:        {parsedArgs.Options.MapPath ?? "(default)"}");
    Console.WriteLine($"  Demand:     {parsedArgs.Options.DemandPath ?? "(default)"}");
    Console.WriteLine($"  Controller: {parsedArgs.Options.ControllerName}");
    Console.WriteLine($"  Seed:       {parsedArgs.Options.Seed}");
    Console.WriteLine($"  Duration:   {parsedArgs.Options.DurationTicks} s");
    Console.WriteLine();

    AppOrchestrator orchestrator = AppOrchestrator.CreateFromOptions(parsedArgs.Options);
    var sw = Stopwatch.StartNew();
    SimulationResult result = orchestrator.Run();
    sw.Stop();

    PrintSummary(result, parsedArgs.Options.ControllerName);

    if (!string.IsNullOrWhiteSpace(parsedArgs.Options.OutputCsvPath))
    {
        AppOrchestrator.AppendResultToCsv(
            parsedArgs.Options.OutputCsvPath,
            parsedArgs.Options.ControllerName,
            result,
            sw.Elapsed);
        Console.WriteLine($"Results saved to: {parsedArgs.Options.OutputCsvPath}");
    }

    return 0;
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine($"Invalid argument: {ex.Message}");
    Console.Error.WriteLine("Run with --help to see available options.");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Simulation error: {ex.Message}");
    return 1;
}

static ParsedCliArgs ParseArguments(string[] args)
{
    string? mapPath = null;
    string? demandPath = null;
    string controllerName = "noop";
    int seed = 42;
    int durationTicks = 100;
    string? outputCsvPath = null;
    string? modelPath = null;
    bool runExperiment = false;
    string? plotCsvPath = null;
    bool runTrain = false;
    int episodes = 50;
    int seeds = 5;
    double demandScale = 1.0;

    for (int i = 0; i < args.Length; i++)
    {
        string flag = args[i];

        string RequireValue()
        {
            if (i + 1 >= args.Length)
            {
                throw new ArgumentException($"Missing value for option '{flag}'.");
            }
            return args[++i];
        }

        switch (flag)
        {
            case "--map":
            case "-m":
                mapPath = RequireValue();
                break;

            case "--demand":
            case "-d":
                demandPath = RequireValue();
                break;

            case "--controller":
            case "-c":
                controllerName = RequireValue();
                if (!AppOrchestrator.SupportedControllers.Contains(controllerName))
                {
                    throw new ArgumentException(
                        $"Unknown controller '{controllerName}'. Supported controllers: {string.Join(", ", AppOrchestrator.SupportedControllers)}.");
                }
                break;

            case "--seed":
            case "-s":
                string seedRaw = RequireValue();
                if (!int.TryParse(seedRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                {
                    throw new ArgumentException($"Invalid integer for {flag}: '{seedRaw}'.");
                }
                break;

            case "--duration":
            case "-t":
                string durationRaw = RequireValue();
                if (!int.TryParse(durationRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out durationTicks) || durationTicks <= 0)
                {
                    throw new ArgumentException($"Duration for {flag} must be a positive integer: '{durationRaw}'.");
                }
                break;

            case "--out":
            case "-o":
                outputCsvPath = RequireValue();
                break;

            case "--experiment":
            case "-e":
                runExperiment = true;
                break;

            case "--plot":
            case "-p":
                plotCsvPath = RequireValue();
                break;

            case "--train":
                runTrain = true;
                break;

            case "--episodes":
                string episodesRaw = RequireValue();
                if (!int.TryParse(episodesRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out episodes) || episodes <= 0)
                {
                    throw new ArgumentException($"Episodes for {flag} must be a positive integer: '{episodesRaw}'.");
                }
                break;

            case "--model":
                modelPath = RequireValue();
                break;

            case "--seeds":
                string seedsRaw = RequireValue();
                if (!int.TryParse(seedsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out seeds) || seeds <= 0)
                {
                    throw new ArgumentException($"Seeds for {flag} must be a positive integer: '{seedsRaw}'.");
                }
                break;

            case "--demand-scale":
                string scaleRaw = RequireValue();
                if (!double.TryParse(scaleRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out demandScale) || demandScale <= 0 || double.IsNaN(demandScale) || double.IsInfinity(demandScale))
                {
                    throw new ArgumentException($"Demand scale for {flag} must be a positive number: '{scaleRaw}'.");
                }
                break;

            default:
                throw new ArgumentException($"Unknown option: '{flag}'.");
        }
    }

    return new ParsedCliArgs(
        new CliOptions(
            MapPath: mapPath,
            DemandPath: demandPath,
            ControllerName: controllerName,
            Seed: seed,
            DurationTicks: durationTicks,
            OutputCsvPath: outputCsvPath,
            ModelPath: modelPath,
            DemandScale: demandScale),
        RunExperiment: runExperiment,
        PlotCsvPath: plotCsvPath,
        RunTrain: runTrain,
        Episodes: episodes,
        Seeds: seeds
    );
}

static void PrintSummary(SimulationResult result, string controllerName)
{
    SimulationMetrics m = result.Metrics;
    var inv = CultureInfo.InvariantCulture;

    Console.WriteLine("TrafficVillage — simulation complete");
    Console.WriteLine("--------------------------------------------------");
    Console.WriteLine($"  Controller:                {controllerName}");
    Console.WriteLine($"  Duration:                  {result.DurationSeconds.ToString(inv)} s");
    Console.WriteLine($"  Seed:                      {result.Seed}");
    Console.WriteLine("--------------------------------------------------");
    Console.WriteLine($"  Total vehicles exited:     {m.TotalVehiclesExited}");
    Console.WriteLine($"  Vehicles still in network: {m.VehiclesStillInNetwork}");
    Console.WriteLine($"  Throughput:                {m.ThroughputPerHour.ToString("F2", inv)} veh/h");
    Console.WriteLine($"  Average wait time:         {m.AverageWaitTimeSeconds.ToString("F2", inv)} s");
    Console.WriteLine($"  P95 wait time:             {m.P95WaitTimeSeconds.ToString("F2", inv)} s");
    Console.WriteLine($"  Max queue length:          {m.MaxQueueLength} veh");
    Console.WriteLine($"  Average stop count:        {m.AverageStopCount.ToString("F2", inv)} stops/veh");
    Console.WriteLine("--------------------------------------------------");
}


static void PrintHelp()
{
    Console.WriteLine("""
        TrafficVillage — Traffic Simulation CLI

        Usage:
          dotnet run --project src/TrafficVillage -- [options]

        Options:
          -m, --map <path>          Path to road network map file
          -d, --demand <path>       Path to traffic demand profile file
          -c, --controller <name>   Traffic controller algorithm (default: noop)
          -s, --seed <int>          Random seed for reproducibility (default: 42)
          -t, --duration <seconds>  Simulation duration in seconds / 1s ticks (default: 100)
          -o, --out <path>          Append summary metrics to a CSV file
          -h, --help                Show this help message
          -e, --experiment <path>   Runs batch experiment for all controllers on seeds 1-5 (ignores -c and -s)
          -p, --plot <csv-path>     Creates a plot from existing csv file (use --out to set output directory)
          --train                   Train the RL controller and save weights to --model (default: rl-policy.json)
          --episodes <int>          Number of training episodes for --train (default: 50)
          --model <path>            Path to RL policy JSON file for --train or --controller rl
          --seeds <int>             Number of seeds (1..N) for --experiment (default: 5)
          --demand-scale <double>   Multiplier for random demand rate (default: 1.0)
        """);
}

static void PrintExperimentSummary(IReadOnlyList<TrafficVillage.Metrics.ExperimentRunResult> results)
{
    var inv = CultureInfo.InvariantCulture;
    Console.WriteLine();
    Console.WriteLine("Controller    | Avg Wait (s)      | P95 Wait (s)      | Throughput (veh/h)  | Avg Stops");
    Console.WriteLine("--------------+-------------------+-------------------+---------------------+------------");

    foreach (var group in results.GroupBy(r => r.ControllerName).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
    {
        var waits = group.Select(r => r.Result.Metrics.AverageWaitTimeSeconds).ToArray();
        var p95s = group.Select(r => r.Result.Metrics.P95WaitTimeSeconds).ToArray();
        var tps = group.Select(r => r.Result.Metrics.ThroughputPerHour).ToArray();
        var stops = group.Select(r => r.Result.Metrics.AverageStopCount).ToArray();

        Console.WriteLine(
            $"{group.Key,-13} | {FormatMeanCi(waits, inv),-17} | {FormatMeanCi(p95s, inv),-17} | {FormatMeanCi(tps, inv, "F0"),-19} | {stops.Average().ToString("F2", inv)}");
    }

    static string FormatMeanCi(double[] values, CultureInfo inv, string fmt = "F2")
    {
        double mean = values.Average();
        if (values.Length <= 1)
        {
            return mean.ToString(fmt, inv);
        }

        double variance = values.Sum(v => (v - mean) * (v - mean)) / (values.Length - 1);
        double se = Math.Sqrt(variance / values.Length);
        double t = values.Length >= 20 ? 2.093 : 2.776;
        double ci = t * se;
        return $"{mean.ToString(fmt, inv)} +/- {ci.ToString(fmt, inv)}";
    }
}

file sealed record ParsedCliArgs(CliOptions Options, bool RunExperiment, string? PlotCsvPath, bool RunTrain, int Episodes, int Seeds);
