using FluentAssertions;
using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation;
using TrafficVillage.Simulation.Engine.Traffic;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Simulation;

public class DemandSpawningTests
{
    [Fact]
    public void GetTripsAt_returns_trips_in_range_and_empty_outside_range()
    {
        var trip1 = new DemandTripRequest(new NodeId("N"), new NodeId("S"));
        var trip3 = new DemandTripRequest(new NodeId("E"), new NodeId("W"));
        var profile = new DemandProfile([[trip1], [], [trip3]]);

        profile.GetTripsAt(0).Should().BeEmpty();
        profile.GetTripsAt(-1).Should().BeEmpty();
        profile.GetTripsAt(1).Should().Equal(trip1);
        profile.GetTripsAt(2).Should().BeEmpty();
        profile.GetTripsAt(3).Should().Equal(trip3);
        profile.GetTripsAt(4).Should().BeEmpty();
        DemandProfile.Empty.GetTripsAt(1).Should().BeEmpty();
    }

    [Fact]
    public void BeginTick_creates_vehicles_only_on_scheduled_ticks()
    {
        var network = new FakeFourWay(edgeLengthTicks: 5);
        var traffic = new TrafficSimulation(network, network);
        var tripA = new DemandTripRequest(new NodeId("N"), new NodeId("S"));
        var tripB = new DemandTripRequest(new NodeId("E"), new NodeId("W"));
        var demand = new DemandProfile([[], [tripA, tripB], []]);

        var snapshot1 = traffic.BeginTick(demand);
        traffic.CurrentTick.Should().Be(1);
        snapshot1.Vehicles.Should().BeEmpty();

        var snapshot2 = traffic.BeginTick(demand);
        snapshot2.CurrentTick.Should().Be(2);
        snapshot2.Vehicles.Should().HaveCount(2);
        snapshot2.Vehicles.Select(v => (v.Origin, v.Destination)).Should().Equal((tripA.From, tripA.To), (tripB.From, tripB.To));

        traffic.BeginTick(demand).Vehicles.Should().HaveCount(2);
        traffic.BeginTick(demand).Vehicles.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("UNKNOWN", "S")]
    [InlineData("N", "UNKNOWN")]
    public void Run_throws_ArgumentException_when_demand_references_unknown_node(string from, string to)
    {
        var manager = new SimulationManager(new FakeFourWay());
        var demand = new DemandProfile([[new DemandTripRequest(new NodeId(from), new NodeId(to))]]);

        var act = () => manager.Run(
            demand,
            new Dictionary<NodeId, ITrafficController>(),
            new NullMetricsCollector(),
            new SimulationConfig(Seed: 1, TickDurationSeconds: 1, DurationTicks: 10));

        act.Should().Throw<ArgumentException>();
    }
}
