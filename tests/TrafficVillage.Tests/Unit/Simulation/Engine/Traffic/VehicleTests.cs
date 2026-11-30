using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Tests.Unit.Simulation.Engine.Traffic;

public class VehicleTests
{
    [Fact]
    public void Vehicle_transitions_from_moving_to_queued_to_next_edge_and_finished()
    {
        var edge1 = new Edge(new NodeId("N"), new NodeId("A"), 2);
        var edge2 = new Edge(new NodeId("A"), new NodeId("S"), 1);
        var vehicle = new Vehicle(new VehicleId("V1"), new NodeId("N"), new NodeId("S"), [edge1, edge2]);

        vehicle.State.Should().Be(VehicleState.Moving);
        vehicle.RemainingEdgeTicks.Should().Be(2);
        vehicle.NextEdge.Should().Be(edge2);

        vehicle.AdvanceOnEdge();
        vehicle.State.Should().Be(VehicleState.Moving);
        vehicle.RemainingEdgeTicks.Should().Be(1);

        vehicle.AdvanceOnEdge();
        vehicle.State.Should().Be(VehicleState.Queued);
        vehicle.RemainingEdgeTicks.Should().Be(0);

        vehicle.Wait();
        vehicle.WaitTime.Should().Be(1);
        vehicle.RouteTime.Should().Be(3);

        vehicle.EnterNextEdge();
        vehicle.State.Should().Be(VehicleState.Moving);
        vehicle.CurrentEdge.Should().Be(edge2);
        vehicle.NextEdge.Should().BeNull();
        vehicle.RemainingEdgeTicks.Should().Be(1);

        vehicle.AdvanceOnEdge();
        vehicle.State.Should().Be(VehicleState.Finished);
        vehicle.RouteTime.Should().Be(4);
        vehicle.WaitTime.Should().Be(1);
    }
}
