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
        ArgumentNullException.ThrowIfNull(dto);

        if (dto.Nodes is null || dto.Nodes.Count == 0)
        {
            throw new InvalidDataException("Map must contain at least one node.");
        }

        if (dto.Edges is null)
        {
            throw new InvalidDataException("Map must contain an 'edges' array.");
        }

        var nodeDtos = new Dictionary<NodeId, NodeDto>(dto.Nodes.Count);
        foreach (var node in dto.Nodes)
        {
            if (node is null)
            {
                throw new InvalidDataException("Map nodes must not contain null entries.");
            }

            if (string.IsNullOrWhiteSpace(node.Id.Value))
            {
                throw new InvalidDataException("Node ID must not be empty.");
            }

            if (!Enum.IsDefined(node.Kind))
            {
                throw new InvalidDataException($"Node '{node.Id}' has invalid kind '{node.Kind}'.");
            }

            if (!nodeDtos.TryAdd(node.Id, node))
            {
                throw new InvalidDataException($"Duplicate node ID '{node.Id}'.");
            }

            if (node.ArmOrder is not null && node.ArmOrder.Any(arm => string.IsNullOrWhiteSpace(arm.Value)))
            {
                throw new InvalidDataException($"Node '{node.Id}' armOrder must not contain empty node IDs.");
            }
        }

        var outgoingByNode = nodeDtos.Keys.ToDictionary(id => id, _ => new List<Edge>());
        var seenEdges = new HashSet<(NodeId From, NodeId To)>();

        foreach (var edge in dto.Edges)
        {
            if (edge is null)
            {
                throw new InvalidDataException("Map edges must not contain null entries.");
            }

            if (string.IsNullOrWhiteSpace(edge.From.Value) || string.IsNullOrWhiteSpace(edge.To.Value))
            {
                throw new InvalidDataException("Edge 'from' and 'to' node IDs must not be empty.");
            }

            if (edge.From == edge.To)
            {
                throw new InvalidDataException($"Self-loop edge on '{edge.From}' is not allowed.");
            }

            if (edge.Length <= 0)
            {
                throw new InvalidDataException($"Edge {edge.From}->{edge.To} must have positive length.");
            }

            if (!nodeDtos.ContainsKey(edge.From))
            {
                throw new InvalidDataException($"Edge references unknown source node '{edge.From}'.");
            }

            if (!nodeDtos.ContainsKey(edge.To))
            {
                throw new InvalidDataException($"Edge references unknown destination node '{edge.To}'.");
            }

            if (!seenEdges.Add((edge.From, edge.To)))
            {
                throw new InvalidDataException($"Duplicate edge {edge.From}->{edge.To}.");
            }

            outgoingByNode[edge.From].Add(edge);
        }

        var nodes = dto.Nodes
            .Select(n => new Node(n.Id, n.Kind, outgoingByNode[n.Id], n.ArmOrder))
            .ToList();

        RoadNetwork network;
        try
        {
            network = FromNodes(nodes);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }

        foreach (var intersection in network.Intersections)
        {
            if (intersection.Phases.Count == 0)
            {
                throw new InvalidDataException($"Intersection '{intersection.Id}' has no legal phases.");
            }
        }

        return network;
    }

    public RoadNetworkDto ToDto()
    {
        var nodes = Nodes.Values
            .OrderBy(n => n.Id.Value, StringComparer.Ordinal)
            .Select(n => new NodeDto(n.Id, n.Kind, n.ArmOrder.Count > 0 ? n.ArmOrder : null))
            .ToList();

        var edges = Nodes.Values
            .SelectMany(n => n.OutgoingEdges)
            .OrderBy(e => e.From.Value, StringComparer.Ordinal)
            .ThenBy(e => e.To.Value, StringComparer.Ordinal)
            .ToList();

        return new RoadNetworkDto(nodes, edges);
    }

    public INode? GetNodeById(NodeId id)
    {
        return Nodes.GetValueOrDefault(id);
    }

    public Edge? GetEdgeByRelatedNodeIds(NodeId source, NodeId destination)
    {
        return GetNodeById(source)?.OutgoingEdges.FirstOrDefault(edge => edge.To == destination);
    }

    public IntersectionDefinition? GetIntersection(NodeId id) =>
        _intersections.GetValueOrDefault(id);
}
