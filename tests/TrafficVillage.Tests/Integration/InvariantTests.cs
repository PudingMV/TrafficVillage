using FluentAssertions;
using TrafficVillage.Core;
using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;

namespace TrafficVillage.Tests.Integration;

public class InvariantTests
{
    [Fact]
    public void Tick_count_and_simulation_duration_match_requested_parameters()
    {
        var result = new SimulationManager().Run(
            DemandProfile.Empty,
            new Dictionary<NodeId, ITrafficController>(),
            new NullMetricsCollector(),
            new SimulationConfig(Seed: 123, TickDurationSeconds: 0.5, DurationSeconds: 50.0));

        result.DurationSeconds.Should().Be(50.0);
        result.Seed.Should().Be(123);
    }

    [Fact]
    public void Zero_duration_simulation_exits_no_vehicles()
    {
        var result = new SimulationManager().Run(
            DemandProfile.Empty,
            new Dictionary<NodeId, ITrafficController>(),
            new StandardMetricsCollector(1.0),
            new SimulationConfig(Seed: 42, TickDurationSeconds: 1.0, DurationSeconds: 0.0));

        result.Metrics.TotalVehiclesExited.Should().Be(0);
        result.Metrics.MaxQueueLength.Should().Be(0);
        result.Metrics.ThroughputPerHour.Should().Be(0);
    }

    [Fact]
    public void Full_simulation_metrics_satisfy_basic_invariants()
    {
        var options = new CliOptions(
            MapPath: null,
            DemandPath: null,
            ControllerName: "simpletimer",
            Seed: 42,
            TickDurationSeconds: 1.0,
            DurationSeconds: 100.0,
            OutputCsvPath: null);

        var m = AppOrchestrator.CreateFromOptions(options).Run().Metrics;

        m.TotalVehiclesExited.Should().BeGreaterThan(0);
        m.MaxQueueLength.Should().BeGreaterThanOrEqualTo(0);
        m.AverageWaitTimeSeconds.Should().BeGreaterThanOrEqualTo(0);
        m.P95WaitTimeSeconds.Should().BeGreaterThanOrEqualTo(m.AverageWaitTimeSeconds);
        m.AverageStopCount.Should().BeGreaterThanOrEqualTo(0);
        m.ThroughputPerHour.Should().Be(Math.Round(m.TotalVehiclesExited / (100.0 / 3600.0), 2));
    }
}
