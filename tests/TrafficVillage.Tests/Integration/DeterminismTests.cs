using FluentAssertions;
using TrafficVillage.Core;
using TrafficVillage.Tests.Integration.Scenarios;

namespace TrafficVillage.Tests.Integration;

public class DeterminismTests
{
    [Fact]
    public void Simulation_is_strictly_deterministic_given_same_seed()
    {
        var runA = AppOrchestrator.CreateDefault().Run();
        var runB = AppOrchestrator.CreateDefault().Run();

        runA.DurationSeconds.Should().Be(runB.DurationSeconds);
        runA.Seed.Should().Be(runB.Seed);
        runA.Metrics.Should().BeEquivalentTo(runB.Metrics);
    }

    [Fact]
    public void CreateFromOptions_is_strictly_deterministic_given_same_seed()
    {
        var options = new CliOptions(
            MapPath: null,
            DemandPath: null,
            ControllerName: "simpletimer",
            Seed: 42,
            TickDurationSeconds: 1,
            DurationTicks: 100,
            OutputCsvPath: null);

        var runA = AppOrchestrator.CreateFromOptions(options).Run();
        var runB = AppOrchestrator.CreateFromOptions(options).Run();

        runA.DurationSeconds.Should().Be(runB.DurationSeconds);
        runA.Seed.Should().Be(runB.Seed);
        runA.Metrics.Should().BeEquivalentTo(runB.Metrics);
    }

    [Theory]
    [InlineData("priority")]
    [InlineData("ticket")]
    public void Stateful_controllers_are_strictly_deterministic_on_village_grid(string controllerName)
    {
        var options = new CliOptions(
            MapPath: BaselineScenarioTests.FindResourceMapPath("village_grid.json"),
            DemandPath: null,
            ControllerName: controllerName,
            Seed: 42,
            TickDurationSeconds: 1,
            DurationTicks: 200,
            OutputCsvPath: null);

        var runA = AppOrchestrator.CreateFromOptions(options).Run();
        var runB = AppOrchestrator.CreateFromOptions(options).Run();

        runA.DurationSeconds.Should().Be(runB.DurationSeconds);
        runA.Seed.Should().Be(runB.Seed);
        runA.Metrics.Should().BeEquivalentTo(runB.Metrics);
    }
}
