using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.RoadNetwork;

/// <summary>
/// Stub route planner. Eryk: implement shortest path (Dijkstra) over IRoadNetwork.
/// </summary>
public sealed class RoutePlanner : IRoutePlanner
{
    private readonly IRoadNetwork _network;

    public RoutePlanner(IRoadNetwork network)
    {
        _network = network;
    }
    public IReadOnlyList<EdgeId> FindRoute(NodeId origin, NodeId destination)
    {
        var distances = new Dictionary<NodeId, long>();
        var parents = new Dictionary<NodeId, EdgeId>();
        var queue = new PriorityQueue<NodeId, long>();

        if (_network.GetNodeById(origin) is null || _network.GetNodeById(destination) is null) 
            return [];

        distances[origin] = 0;
        queue.Enqueue(origin, 0);

        while (queue.TryDequeue(out var current, out var distance))
        {
            if (distance > distances[current])
                continue;

            if (current == destination)
                break;

            var node = _network.GetNodeById(current);

            if (node is null)
                continue;

            if (node.Kind == NodeKind.Entry && current != origin)
                continue;

            foreach (var edge in node.OutgoingEdges)
            {
                long newDistance = distance + edge.Length;

                if (!distances.TryGetValue(edge.To, out var oldDistance) || newDistance < oldDistance)
                {
                    distances[edge.To] = newDistance;
                    parents[edge.To] = new EdgeId(edge.From, edge.To);

                    queue.Enqueue(edge.To, newDistance);
                }
            }
        }

        if (!distances.ContainsKey(destination))
            return [];

        var route = new List<EdgeId>();
        var currentNode = destination;

        while (currentNode != origin)
        {
            var edge = parents[currentNode];

            route.Add(edge);
            currentNode = edge.SourceNodeId;
        }

        route.Reverse();

        return route;
    }
}
