namespace TrafficVillage.Model;

public sealed record NetworkState(
    int CurrentTick,
    IReadOnlyList<IVehicle> Vehicles,
    IReadOnlyDictionary<NodeId, IntersectionState> Intersections);
