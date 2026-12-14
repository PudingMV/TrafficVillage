using System.Diagnostics;
using System.Globalization;
using TrafficVillage.Core;
using TrafficVillage.Model;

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

    if (parsedArgs.RunExperiment)
    {
        string csvPath = parsedArgs.Options.OutputCsvPath ?? "results/experiment.csv";

        var controllers = AppOrchestrator.SupportedControllers
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var results = AppOrchestrator.RunExperiment(
            controllers: controllers,
            seeds: [1, 2, 3, 4, 5],
            durationTicks: parsedArgs.Options.DurationTicks,
            mapPath: parsedArgs.Options.MapPath,
            demandPath: parsedArgs.Options.DemandPath,
            outputCsvPath: csvPath);

        Console.WriteLine($"Experiment complete ({results.Count} runs). Saved to: {parsedArgs.Options.OutputCsvPath}");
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
    bool runExperiment = false;
    string? plotCsvPath = null;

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
            OutputCsvPath: outputCsvPath),
        RunExperiment: runExperiment,
        PlotCsvPath: plotCsvPath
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
          -e, --experiment          Runs batch experiment for all controllers on seeds 1-5 (ignores -c and -s)
          -p, --plot                Creates a plot from given csv file
        """);
}

file sealed record ParsedCliArgs(CliOptions Options, bool RunExperiment, string? PlotCsvPath);
