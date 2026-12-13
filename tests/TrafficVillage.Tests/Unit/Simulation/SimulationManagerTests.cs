using FluentAssertions;
using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Simulation;

public class SimulationManagerTests
{
    private sealed class RecordingMetricsCollector : IMetricsCollector
    {
        public List<NetworkState> Snapshots { get; } = [];
        public List<IVehicle> ExitedVehicles { get; } = [];

        public void OnTick(NetworkState state) => Snapshots.Add(state);

        public void OnVehicleExited(IVehicle vehicle) => ExitedVehicles.Add(vehicle);

        public SimulationMetrics Finalize() =>
            new(
                AverageWaitTimeSeconds: ExitedVehicles.Count > 0 ? ExitedVehicles.Average(v => v.WaitTime) : 0,
                P95WaitTimeSeconds: 0,
                MaxQueueLength: Snapshots.SelectMany(s => s.Intersections.Values)
                    .SelectMany(i => i.QueueLengths.Values)
                    .DefaultIfEmpty(0)
                    .Max(),
                TotalVehiclesExited: ExitedVehicles.Count,
                ThroughputPerHour: 0,
                AverageStopCount: 0);
    }

    private static SimulationResult Run(SimulationConfig config)
    {
        return new SimulationManager().Run(
            DemandProfile.Empty,
            new Dictionary<NodeId, ITrafficController>(),
            new NullMetricsCollector(),
            config);
    }

    [Fact]
    public void Run_advances_time_for_requested_duration()
    {
        var result = Run(new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: 100));

        result.DurationSeconds.Should().Be(100);
        result.Seed.Should().Be(42);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Run_throws_when_tick_duration_is_zero_or_negative(int tickDuration)
    {
        var act = () => Run(new SimulationConfig(42, tickDuration, 100));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Run_throws_when_duration_is_negative()
    {
        var act = () => Run(new SimulationConfig(42, 1, -10));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Run_on_FakeFourWay_spawns_queues_discharges_and_exits_vehicles()
    {
        var network = new FakeFourWay(edgeLengthTicks: 5);
        var metrics = new RecordingMetricsCollector();
        var manager = new SimulationManager(network);
        var config = new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: 600);

        var result = manager.Run(
            FakeFourWay.MorningRush,
            new Dictionary<NodeId, ITrafficController>(),
            metrics,
            config);

        manager.Network.Should().BeSameAs(network);
        result.Metrics.TotalVehiclesExited.Should().BeGreaterThan(0);
        result.Metrics.MaxQueueLength.Should().BeGreaterThan(0);
        metrics.ExitedVehicles.Should().OnlyContain(v => v.State == VehicleState.Finished);
        metrics.ExitedVehicles.Should().Contain(v => v.WaitTime > 0);
        metrics.Snapshots.Should().HaveCount(600);
    }

    [Fact]
    public void Run_on_FakeFourWay_is_deterministic_for_same_seed()
    {
        var network = new FakeFourWay(edgeLengthTicks: 5);
        var config = new SimulationConfig(Seed: 99, TickDurationSeconds: 1, DurationTicks: 300);
        var metricsA = new RecordingMetricsCollector();
        var metricsB = new RecordingMetricsCollector();

        new SimulationManager(network).Run(
            FakeFourWay.MorningRush,
            new Dictionary<NodeId, ITrafficController>(),
            metricsA,
            config);

        new SimulationManager(network).Run(
            FakeFourWay.MorningRush,
            new Dictionary<NodeId, ITrafficController>(),
            metricsB,
            config);

        metricsA.ExitedVehicles.Select(v => (v.Id, v.RouteTime, v.WaitTime))
            .Should().Equal(metricsB.ExitedVehicles.Select(v => (v.Id, v.RouteTime, v.WaitTime)));
        metricsA.Snapshots.Last().Intersections[FakeFourWay.A].CurrentPhase
            .Should().Be(metricsB.Snapshots.Last().Intersections[FakeFourWay.A].CurrentPhase);
    }

    [Fact]
    public void Run_applies_controller_phase_requests()
    {
        var network = new FakeFourWay(edgeLengthTicks: 5);
        var metrics = new RecordingMetricsCollector();
        var controllers = new Dictionary<NodeId, ITrafficController>
        {
            [FakeFourWay.A] = new SimpleTimerController(network, trafficLightDurationTicks: 10)
        };

        new SimulationManager(network).Run(
            DemandProfile.Empty,
            controllers,
            metrics,
            new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: 15));

        metrics.Snapshots[10].Intersections[FakeFourWay.A].CurrentPhase
            .Should().Be(FakeFourWay.EastWest);
    }

    [Fact]
    public void Green_arrival_on_empty_approach_crosses_without_ghost_queue()
    {
        var network = new FakeFourWay(edgeLengthTicks: 3);
        var metrics = new RecordingMetricsCollector();
        var demand = new DemandProfile([[new DemandTripRequest(new NodeId("N"), new NodeId("S"))]]);

        var result = new SimulationManager(network).Run(
            demand,
            new Dictionary<NodeId, ITrafficController>(),
            metrics,
            new SimulationConfig(Seed: 1, TickDurationSeconds: 1, DurationTicks: 10));

        result.Metrics.TotalVehiclesExited.Should().Be(1);
        result.Metrics.MaxQueueLength.Should().Be(0);
        metrics.ExitedVehicles[0].WaitTime.Should().Be(0);
        metrics.ExitedVehicles[0].RouteTime.Should().Be(6);
    }

    [Fact]
    public void Travel_time_in_seconds_is_invariant_to_tick_duration()
    {
        var network = new FakeFourWay(edgeLengthTicks: 6);
        var demand = new DemandProfile([[new DemandTripRequest(new NodeId("N"), new NodeId("S"))]]);
        var metrics1s = new RecordingMetricsCollector();
        var metrics2s = new RecordingMetricsCollector();

        new SimulationManager(network).Run(
            demand,
            new Dictionary<NodeId, ITrafficController>(),
            metrics1s,
            new SimulationConfig(Seed: 1, TickDurationSeconds: 1, DurationTicks: 20));

        new SimulationManager(network).Run(
            demand,
            new Dictionary<NodeId, ITrafficController>(),
            metrics2s,
            new SimulationConfig(Seed: 1, TickDurationSeconds: 2, DurationTicks: 10));

        metrics1s.ExitedVehicles.Should().HaveCount(1);
        metrics2s.ExitedVehicles.Should().HaveCount(1);
        (metrics1s.ExitedVehicles[0].RouteTime * 1).Should().Be(metrics2s.ExitedVehicles[0].RouteTime * 2);
    }
}
