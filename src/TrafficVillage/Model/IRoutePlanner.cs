namespace TrafficVillage.Model;

public interface IRoutePlanner
{
    IReadOnlyList<Edge> FindRoute(NodeId origin, NodeId destination);
}
