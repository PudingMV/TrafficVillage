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
    public void CreateFromOptions_with_map_path_loads_dto_and_throws_not_implemented()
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

            act.Should().Throw<NotImplementedException>();
        }
        finally
        {
            File.Delete(tempMap);
        }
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
