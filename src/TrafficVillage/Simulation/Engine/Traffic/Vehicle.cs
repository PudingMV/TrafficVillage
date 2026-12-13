using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <inheritdoc/>
public sealed class Vehicle : IVehicle
{
    private int _edgeIndex;

    public VehicleId Id { get; }
    public NodeId Origin { get; }
    public NodeId Destination { get; }

    public IReadOnlyList<Edge> Route { get; }

    public Edge CurrentEdge { get; private set; }

    public Edge? NextEdge => _edgeIndex + 1 < Route.Count ? Route[_edgeIndex + 1] : null;

    public int RemainingEdgeTicks { get; private set; }

    public int RouteTime { get; private set; }

    public int WaitTime { get; private set; }

    public VehicleState State { get; private set; }

    public Vehicle(VehicleId id, NodeId origin, NodeId destination, IReadOnlyList<Edge> route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Count == 0)
        {
            throw new ArgumentException("Route cannot be empty", nameof(route));
        }

        Id = id;
        Origin = origin;
        Destination = destination;
        Route = route;
        CurrentEdge = route[0];
        RemainingEdgeTicks = CurrentEdge.Length;
        State = VehicleState.Moving;
    }

    public void AdvanceOnEdge(int stepSeconds = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);

        if (State != VehicleState.Moving)
        {
            return;
        }

        RouteTime++;
        RemainingEdgeTicks -= stepSeconds;
        if (RemainingEdgeTicks <= 0)
        {
            RemainingEdgeTicks = 0;
            State = NextEdge is null ? VehicleState.Finished : VehicleState.Queued;
        }
    }

    public void Wait()
    {
        if (State != VehicleState.Queued)
        {
            return;
        }

        RouteTime++;
        WaitTime++;
    }

    public void EnterNextEdge()
    {
        if (NextEdge is null)
        {
            throw new InvalidOperationException("Vehicle has no next edge in route.");
        }

        _edgeIndex++;
        CurrentEdge = Route[_edgeIndex];
        RemainingEdgeTicks = CurrentEdge.Length;
        State = VehicleState.Moving;
    }
}
