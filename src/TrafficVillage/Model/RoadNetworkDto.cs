namespace TrafficVillage.Model;

public sealed record NodeDto(
    NodeId Id,
    NodeKind Kind,
    IReadOnlyList<NodeId>? ArmOrder = null);

/// <summary>
///  Road Network serializable DTO, used for loading and saving to file
/// </summary>
public sealed record RoadNetworkDto(
    IReadOnlyList<NodeDto> Nodes,
    IReadOnlyList<Edge> Edges);
