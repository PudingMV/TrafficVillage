using FluentAssertions;
using TrafficVillage.Core;

namespace TrafficVillage.Tests.Integration.Scenarios;

public class BaselineScenarioTests
{
    [Fact]
    public void Default_baseline_scenario_runs_without_error()
    {
        var result = AppOrchestrator.CreateDefault().Run();

        result.Should().NotBeNull();
        result.DurationSeconds.Should().Be(100);
        result.Seed.Should().Be(42);
        result.Metrics.Should().NotBeNull();
    }

    [Fact]
    public void CreateFromOptions_without_files_runs_random_network_and_demand()
    {
        var options = new CliOptions(
            MapPath: null,
            DemandPath: null,
            ControllerName: "simpletimer",
            Seed: 42,
            TickDurationSeconds: 1,
            DurationTicks: 100,
            OutputCsvPath: null);

        var result = AppOrchestrator.CreateFromOptions(options).Run();

        result.Metrics.TotalVehiclesExited.Should().BeGreaterThan(0);
    }

    [Fact]
    public void CreateFromOptions_with_invalid_map_throws_InvalidDataException()
    {
        var tempMap = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempMap, "{}");
            var options = new CliOptions(
                MapPath: tempMap,
                DemandPath: null,
                ControllerName: "noop",
                Seed: 42,
                TickDurationSeconds: 1,
                DurationTicks: 100,
                OutputCsvPath: null);

            var act = () => AppOrchestrator.CreateFromOptions(options);

            act.Should().Throw<InvalidDataException>();
        }
        finally
        {
            File.Delete(tempMap);
        }
    }

    [Theory]
    [InlineData("four_way.json")]
    [InlineData("corridor.json")]
    [InlineData("village_grid.json")]
    public void CreateFromOptions_with_canonical_map_runs_simulation(string mapFileName)
    {
        var mapPath = FindResourceMapPath(mapFileName);
        var options = new CliOptions(
            MapPath: mapPath,
            DemandPath: null,
            ControllerName: "simpletimer",
            Seed: 42,
            TickDurationSeconds: 1,
            DurationTicks: 200,
            OutputCsvPath: null);

        var result = AppOrchestrator.CreateFromOptions(options).Run();

        result.Metrics.TotalVehiclesExited.Should().BeGreaterThan(0);
    }

    internal static string FindResourceMapPath(string mapFileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TrafficVillage.sln")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("repository root containing TrafficVillage.sln must be reachable from test bin");
        return Path.Combine(dir!.FullName, "resources", "maps", mapFileName);
    }

    [Fact]
    public void CreateFromOptions_with_noop_controller_runs_without_error()
    {
        var options = new CliOptions(
            MapPath: null,
            DemandPath: null,
            ControllerName: "noop",
            Seed: 42,
            TickDurationSeconds: 1,
            DurationTicks: 100,
            OutputCsvPath: null);

        var result = AppOrchestrator.CreateFromOptions(options).Run();

        result.DurationSeconds.Should().Be(100);
        result.Seed.Should().Be(42);
        result.Metrics.TotalVehiclesExited.Should().BeGreaterThanOrEqualTo(0);
        result.Metrics.MaxQueueLength.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void CreateFromOptions_with_demand_path_loads_json_and_runs_simulation()
    {
        var tempDemand = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempDemand, """
                {
                  "tickRoutes": [
                    [{ "from": "N1", "to": "N4" }],
                    [],
                    [{ "from": "N2", "to": "N3" }]
                  ]
                }
                """);

            var options = new CliOptions(
                MapPath: null,
                DemandPath: tempDemand,
                ControllerName: "simpletimer",
                Seed: 42,
                TickDurationSeconds: 1,
                DurationTicks: 100,
                OutputCsvPath: null);

            var result = AppOrchestrator.CreateFromOptions(options).Run();

            result.Metrics.TotalVehiclesExited.Should().Be(2);
        }
        finally
        {
            File.Delete(tempDemand);
        }
    }
}
