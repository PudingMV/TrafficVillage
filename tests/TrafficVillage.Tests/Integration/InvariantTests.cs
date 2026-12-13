using FluentAssertions;
using TrafficVillage.Core;
using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;
using TrafficVillage.Tests.Integration.Scenarios;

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
            new SimulationConfig(Seed: 123, TickDurationSeconds: 2, DurationTicks: 100));

        result.DurationSeconds.Should().Be(200);
        result.Seed.Should().Be(123);
    }

    [Fact]
    public void Zero_duration_simulation_exits_no_vehicles()
    {
        var result = new SimulationManager().Run(
            DemandProfile.Empty,
            new Dictionary<NodeId, ITrafficController>(),
            new StandardMetricsCollector(1),
            new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: 0));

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
            TickDurationSeconds: 1,
            DurationTicks: 100,
            OutputCsvPath: null);

        var m = AppOrchestrator.CreateFromOptions(options).Run().Metrics;

        m.TotalVehiclesExited.Should().BeGreaterThan(0);
        m.MaxQueueLength.Should().BeGreaterThanOrEqualTo(0);
        m.AverageWaitTimeSeconds.Should().BeGreaterThanOrEqualTo(0);
        m.P95WaitTimeSeconds.Should().BeGreaterThanOrEqualTo(m.AverageWaitTimeSeconds);
        m.AverageStopCount.Should().BeGreaterThanOrEqualTo(0);
        m.ThroughputPerHour.Should().Be(Math.Round(m.TotalVehiclesExited / (100.0 / 3600.0), 2));
    }

    [Theory]
    [InlineData("noop")]
    [InlineData("simpletimer")]
    [InlineData("ticket")]
    [InlineData("priority")]
    public void Simulation_conserves_vehicles_and_keeps_signals_valid_on_every_tick(string controllerName)
    {
        const int durationTicks = 200;
        var network = JsonMapLoader.Load(BaselineScenarioTests.FindResourceMapPath("village_grid.json"));
        var demand = DemandGenerator.GenerateRandom(network.Nodes.Values, durationTicks, 1, seed: 42);
        var expectedSpawned = Enumerable.Range(1, durationTicks).Sum(tick => demand.GetTripsAt(tick).Count);

        IReadOnlyDictionary<NodeId, ITrafficController> controllers = network.Intersections.ToDictionary(
            i => i.Id,
            i => CreateController(controllerName, i));

        var observer = new InvariantObserver(network);
        new SimulationManager(network).Run(
            demand,
            controllers,
            observer,
            new SimulationConfig(Seed: 42, TickDurationSeconds: 1, DurationTicks: durationTicks));

        observer.ObservedTicks.Should().Be(durationTicks);
        expectedSpawned.Should().BeGreaterThan(0);
        (observer.ExitedCount + observer.LastVehicleCount).Should().Be(expectedSpawned);
    }

    private static ITrafficController CreateController(string name, IntersectionDefinition intersection) => name switch
    {
        "noop" => new NoOpController(),
        "simpletimer" => new SimpleTimerController(intersection),
        "ticket" => new TicketRoundRobinController(intersection),
        "priority" => new DynamicPriorityController(intersection),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
    };

    private sealed class InvariantObserver : IMetricsCollector
    {
        private readonly Dictionary<NodeId, Dictionary<PhaseId, PhaseDefinition>> _phasesByIntersection;

        public int ObservedTicks { get; private set; }
        public int ExitedCount { get; private set; }
        public int LastVehicleCount { get; private set; }

        public InvariantObserver(IRoadNetwork network)
        {
            _phasesByIntersection = network.Intersections.ToDictionary(
                i => i.Id,
                i => i.Phases.ToDictionary(p => p.Id));
        }

        public void OnTick(NetworkState state)
        {
            ObservedTicks++;
            LastVehicleCount = state.Vehicles.Count;

            foreach (var (id, intersection) in state.Intersections)
            {
                var phases = _phasesByIntersection[id];
                phases.Should().ContainKey(intersection.CurrentPhase);
                var phaseDef = phases[intersection.CurrentPhase];
                intersection.TicksInPhase.Should().BeInRange(0, phaseDef.MaxGreenTicks);
            }
        }

        public void OnVehicleExited(IVehicle vehicle) => ExitedCount++;

        public SimulationMetrics Finalize() => new(0, 0, 0, ExitedCount, 0, 0);
    }
}
