using System.Diagnostics.CodeAnalysis;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork.Intersections;

namespace TrafficVillage.Simulation.Engine.RoadNetwork;

using GridPoint = (int X, int Y);

/// <summary>
/// Road network. Eryk: build from a loaded map. Intersection phases are generated on construction.
/// </summary>
public sealed class RoadNetwork : IRoadNetwork
{
    private readonly Dictionary<NodeId, IntersectionDefinition> _intersections;

    public IReadOnlyDictionary<NodeId, Node> Nodes { get; }

    public IReadOnlyCollection<IntersectionDefinition> Intersections => _intersections.Values;

    private RoadNetwork(IReadOnlyList<Node> nodes)
    {
        Nodes = nodes.ToDictionary(node => node.Id);
        _intersections = IntersectionBuilder.BuildAll(nodes);
    }

    public static RoadNetwork FromNodes(IReadOnlyList<Node> nodes) => new(nodes);


    public static RoadNetwork GenerateRandom(int numberOfNodes, int? seed = null, double extraEdgeProbability = 0.3, int minRoadLength = 5, int maxRoadLength = 20)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(numberOfNodes, 3);
        ArgumentOutOfRangeException.ThrowIfLessThan(minRoadLength, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRoadLength, minRoadLength);

        if (!(extraEdgeProbability >= 0 && extraEdgeProbability <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(extraEdgeProbability));
        }

        var random = new Random(seed ?? Random.Shared.Next());

        GridPoint[] directions =
        [
            (0, -1),
            (1, 0),
            (0, 1),
            (-1, 0)
        ];

        var roads = new Dictionary<GridPoint, Dictionary<GridPoint, int>>();

        var frontier = new List<(GridPoint From, GridPoint To)>();

        void AddPoint(GridPoint point)
        {
            roads.Add(point, []);

            foreach (var (X, Y) in directions)
            {
                GridPoint neighbor = (
                    point.X + X,
                    point.Y + Y
                );

                if (!roads.ContainsKey(neighbor))
                    frontier.Add((point, neighbor));
            }
        }

        void Connect(GridPoint a, GridPoint b)
        {
            int length = (int)random.NextInt64(
                minRoadLength, (long)maxRoadLength + 1);

            roads[a].Add(b, length);
            roads[b].Add(a, length);
        }

        AddPoint((0, 0));

        while (roads.Count < numberOfNodes - 2)
        {
            int index = random.Next(frontier.Count);
            var (from, to) = frontier[index];

            frontier[index] = frontier[^1];
            frontier.RemoveAt(frontier.Count - 1);

            if (roads.ContainsKey(to))
                continue;

            AddPoint(to);
            Connect(from, to);
        }

        foreach (var point in roads.Keys)
        {
            foreach (var direction in new GridPoint[] { (1, 0), (0, 1) })
            {
                GridPoint neighbor = (
                    point.X + direction.X,
                    point.Y + direction.Y
                );

                if (roads.ContainsKey(neighbor) && !roads[point].ContainsKey(neighbor) && random.NextDouble() < extraEdgeProbability)
                {
                    Connect(point, neighbor);
                }
            }
        }

        var leftmost = roads.Keys.MinBy(p => p.X);
        var rightmost = roads.Keys.MaxBy(p => p.X);

        GridPoint leftEntry = (leftmost.X - 1, leftmost.Y);
        GridPoint rightEntry = (rightmost.X + 1, rightmost.Y);

        AddPoint(leftEntry);
        AddPoint(rightEntry);

        Connect(leftmost, leftEntry);
        Connect(rightmost, rightEntry);

        var ids = roads.Keys
            .OrderBy(p => p.X)
            .ThenBy(p => p.Y)
            .Select((point, index) => (
                Point: point,
                Id: new NodeId($"N{index}")
            ))
            .ToDictionary(x => x.Point, x => x.Id);

        var nodes = new List<Node>();

        foreach (var (point, neighbors) in roads)
        {
            var outgoingEdges = new List<Edge>();
            var armOrder = new List<NodeId>();

            foreach (var (X, Y) in directions)
            {
                GridPoint neighbor = (
                    point.X + X,
                    point.Y + Y
                );

                if (!neighbors.TryGetValue(neighbor, out int length))
                    continue;

                outgoingEdges.Add(
                    new Edge(ids[point], ids[neighbor], length)
                );

                armOrder.Add(ids[neighbor]);
            }

            var kind = neighbors.Count == 1 ? NodeKind.Entry : NodeKind.Intersection;

            nodes.Add(new Node(ids[point], kind, outgoingEdges, armOrder));
        }

        return FromNodes(nodes);
    }

    public static RoadNetwork FromDto(RoadNetworkDto dto)
    {
        // todo Eryk: parse the loaded map (dto) return RoadNetwork ready to use
        throw new NotImplementedException();
    }

    public RoadNetworkDto ToDto()
    {
        // todo Eryk: pack RoadNetwork into serializable RoadNetworkDto
        throw new NotImplementedException();
    }

    public INode? GetNodeById(NodeId id)
    {
        return Nodes.GetValueOrDefault(id);
    }

    public Edge? GetEdgeByRelatedNodeIds(NodeId source, NodeId destination)
    {
        return GetNodeById(source)?.OutgoingEdges.FirstOrDefault(edge => edge.To == destination);
    }

    public bool TryGetIntersection(NodeId id, [MaybeNullWhen(false)] out IntersectionDefinition intersection) =>
        _intersections.TryGetValue(id, out intersection);
}
