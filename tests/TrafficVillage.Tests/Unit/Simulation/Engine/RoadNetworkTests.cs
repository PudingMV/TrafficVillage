using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;

namespace TrafficVillage.Tests.Simulation.Engine;

public class RoadNetworkTests
{
    [Fact]
    public void GenerateRandom_creates_requested_number_of_nodes()
    {
        var network = RoadNetwork.GenerateRandom(20, seed: 42);

        network.Nodes.Should().HaveCount(20);
    }

    [Fact]
    public void ToDto_and_FromDto_roundtrip_preserves_topology_and_intersections()
    {
        var original = RoadNetwork.GenerateRandom(12, seed: 42);

        var dto = original.ToDto();
        var restored = RoadNetwork.FromDto(dto);

        restored.Nodes.Keys.Should().BeEquivalentTo(original.Nodes.Keys);
        foreach (var (id, node) in original.Nodes)
        {
            var restoredNode = restored.Nodes[id];
            restoredNode.Kind.Should().Be(node.Kind);
            restoredNode.ArmOrder.Should().Equal(node.ArmOrder);
            restoredNode.OutgoingEdges.Should().BeEquivalentTo(node.OutgoingEdges);
        }

        restored.Intersections.Should().HaveSameCount(original.Intersections);
        foreach (var intersection in original.Intersections)
        {
            var restoredIntersection = restored.GetIntersection(intersection.Id);
            restoredIntersection.Should().NotBeNull();
            restoredIntersection!.Phases.Should().HaveSameCount(intersection.Phases);
            restoredIntersection.DefaultCycle.Should().Equal(intersection.DefaultCycle);
        }
    }

    [Fact]
    public void FromDto_null_throws_ArgumentNullException()
    {
        var act = () => RoadNetwork.FromDto(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void FromDto_invalid_node_kind_throws_InvalidDataException()
    {
        var dto = new RoadNetworkDto(
            [new NodeDto(new NodeId("A"), (NodeKind)99)],
            []);

        var act = () => RoadNetwork.FromDto(dto);

        act.Should().Throw<InvalidDataException>();
    }
}
