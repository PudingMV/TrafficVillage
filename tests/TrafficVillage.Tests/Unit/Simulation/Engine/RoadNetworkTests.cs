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

    [Fact]
    public void GenerateRandom_is_deterministic_for_same_seed()
    {
        var first = RoadNetwork.GenerateRandom(30, seed: 42);
        var second = RoadNetwork.GenerateRandom(30, seed: 42);

        first.ToDto().Should().BeEquivalentTo(second.ToDto());
    }

    [Fact]
    public void GenerateRandom_respects_road_length_limits()
    {
        var network = RoadNetwork.GenerateRandom(
            30,
            seed: 42,
            minRoadLength: 5,
            maxRoadLength: 20
        );

        var edges = network.Nodes.Values
            .SelectMany(node => node.OutgoingEdges);

        edges.Should().NotBeEmpty();

        edges.Should().OnlyContain(
            edge => edge.Length >= 5 && edge.Length <= 20
        );
    }

    [Fact]
    public void GenerateRandom_creates_bidirectional_roads()
    {
        var network = RoadNetwork.GenerateRandom(30, seed: 42);

        foreach (var node in network.Nodes.Values)
        {
            foreach (var edge in node.OutgoingEdges)
            {
                var reverse = network.GetEdgeByRelatedNodeIds(
                    edge.To,
                    edge.From
                );

                reverse.Should().NotBeNull();
                reverse!.Length.Should().Be(edge.Length);
            }
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(100)]
    public void GenerateRandom_creates_connected_network(int count)
    {
        var network = RoadNetwork.GenerateRandom(count, seed: 42);

        var visited = new HashSet<NodeId>();
        var queue = new Queue<NodeId>();

        var start = network.Nodes.Keys.First();

        visited.Add(start);
        queue.Enqueue(start);

        while (queue.TryDequeue(out var current))
        {
            foreach (var edge in network.Nodes[current].OutgoingEdges)
            {
                if (visited.Add(edge.To))
                    queue.Enqueue(edge.To);
            }
        }

        visited.Should().HaveCount(count);
    }

    [Theory]
    [InlineData(-1, 0.3, 5, 20)]
    [InlineData(0, 0.3, 5, 20)]
    [InlineData(2, 0.3, 5, 20)]
    [InlineData(20, -0.1, 5, 20)]
    [InlineData(20, 1.1, 5, 20)]
    [InlineData(20, 0.3, 0, 20)]
    [InlineData(20, 0.3, 20, 5)]
    public void GenerateRandom_rejects_invalid_arguments(
        int count,
        double probability,
        int minLength,
        int maxLength)
    {
        var act = () => RoadNetwork.GenerateRandom(
            count,
            seed: 42,
            extraEdgeProbability: probability,
            minRoadLength: minLength,
            maxRoadLength: maxLength
        );

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
