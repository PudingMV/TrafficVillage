namespace TrafficVillage.Model;

public sealed record DemandTripRequest(NodeId From, NodeId To);

public sealed record DemandProfile(IReadOnlyList<IReadOnlyList<DemandTripRequest>> TickRoutes)
{
    public static DemandProfile Empty { get; } = new([]);

    public IReadOnlyList<DemandTripRequest> GetTripsAt(int tick) =>
        tick >= 1 && tick <= TickRoutes.Count ? TickRoutes[tick - 1] : [];
}
