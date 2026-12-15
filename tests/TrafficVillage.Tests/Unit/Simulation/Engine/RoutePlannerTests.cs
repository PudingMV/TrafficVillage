using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;

namespace TrafficVillage.Tests.Simulation.Engine;

public class RoutePlannerTests
{
    private static readonly NodeId A = new("A");
    private static readonly NodeId B = new("B");
    private static readonly NodeId C = new("C");
    private static readonly NodeId D = new("D");
    private static readonly NodeId E = new("E");

    private static RoutePlanner CreatePlanner()
    {
        var network = RoadNetwork.FromNodes(
        [
            new Node(A, NodeKind.Entry,
            [
                new Edge(A, B, 4),
                new Edge(A, C, 20),
                new Edge(A, D, 1)
            ]),
            new Node(B, NodeKind.Intersection,
            [
                new Edge(B, C, 5)
            ]),
            new Node(C, NodeKind.Entry, []),
            new Node(D, NodeKind.Entry,
            [
                new Edge(D, C, 1)
            ]),
            new Node(E, NodeKind.Entry, [])
        ]);

        return new RoutePlanner(network);
    }

    [Fact]
    public void FindRoute_returns_shortest_valid_path()
    {
        var planner = CreatePlanner();

        var route = planner.FindRoute(A, C);

        route.Should().Equal(
            new Edge(A, B, 4),
            new Edge(B, C, 5)
        );
    }

    [Fact]
    public void FindRoute_returns_empty_when_destination_is_unreachable()
    {
        var planner = CreatePlanner();

        planner.FindRoute(A, E).Should().BeEmpty();
    }

    [Fact]
    public void FindRoute_returns_empty_when_origin_does_not_exist()
    {
        var planner = CreatePlanner();

        planner.FindRoute(new NodeId("X"), C)
            .Should().BeEmpty();
    }

    [Fact]
    public void FindRoute_returns_empty_when_destination_does_not_exist()
    {
        var planner = CreatePlanner();

        planner.FindRoute(A, new NodeId("X"))
            .Should().BeEmpty();
    }

    [Fact]
    public void FindRoute_returns_empty_when_origin_equals_destination()
    {
        var planner = CreatePlanner();

        planner.FindRoute(A, A).Should().BeEmpty();
    }

    [Fact]
    public void FindRoute_does_not_pass_through_entry_nodes()
    {
        var planner = CreatePlanner();

        var route = planner.FindRoute(A, C);

        route.Should().NotContain(edge => edge.To == D);
    }

    [Fact]
    public void FindRoute_can_start_at_entry_node()
    {
        var planner = CreatePlanner();

        planner.FindRoute(D, C)
            .Should().Equal(new Edge(D, C, 1));
    }

    [Fact]
    public void FindRoute_respects_edge_direction()
    {
        var planner = CreatePlanner();

        planner.FindRoute(C, A).Should().BeEmpty();
    }
}
