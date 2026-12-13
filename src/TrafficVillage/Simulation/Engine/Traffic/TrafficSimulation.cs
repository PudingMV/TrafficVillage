using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <summary>
/// Manages vehicle spawning, movement queues, and per-tick vehicle progression.
/// </summary>
public sealed class TrafficSimulation
{
    private readonly IRoutePlanner _routes;
    private readonly SignalState _signals;
    private readonly int _tickDurationSeconds;
    private readonly List<Vehicle> _vehicles = [];
    private readonly Dictionary<(NodeId Intersection, EdgeId Incoming, EdgeId Outgoing), MovementId> _movementLookup = [];
    private readonly Dictionary<NodeId, Dictionary<MovementId, Queue<Vehicle>>> _queues = [];
    private int _nextVehicleNumber;

    public int CurrentTick { get; private set; }

    public TrafficSimulation(IRoadNetwork network, IRoutePlanner routes, int tickDurationSeconds = 1)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tickDurationSeconds);

        _routes = routes;
        _tickDurationSeconds = tickDurationSeconds;
        _signals = new SignalState(network.Intersections);

        foreach (var intersection in network.Intersections)
        {
            var movementQueues = new Dictionary<MovementId, Queue<Vehicle>>(intersection.Movements.Count);
            foreach (var movement in intersection.Movements)
            {
                _movementLookup[(intersection.Id, movement.Incoming, movement.Outgoing)] = movement.Id;
                movementQueues[movement.Id] = new Queue<Vehicle>();
            }

            _queues[intersection.Id] = movementQueues;
        }
    }

    /// <summary>
    /// Advances to the next tick, spawns scheduled vehicles, and returns the pre-decision snapshot.
    /// </summary>
    /// <param name="demand">Demand profile.</param>
    /// <returns>Pre-decision network state snapshot.</returns>
    public NetworkState BeginTick(DemandProfile demand)
    {
        ArgumentNullException.ThrowIfNull(demand);

        CurrentTick++;

        foreach (var trip in demand.GetTripsAt(CurrentTick))
        {
            var route = _routes.FindRoute(trip.From, trip.To);
            if (route.Count == 0)
            {
                continue;
            }

            var id = new VehicleId($"V{++_nextVehicleNumber}");
            _vehicles.Add(new Vehicle(id, trip.From, trip.To, route));
        }

        return BuildSnapshot();
    }

    public void RequestPhase(NodeId intersectionId, PhaseId desiredPhase) =>
        _signals.RequestPhase(intersectionId, desiredPhase);

    /// <summary>
    /// Advances signals and steps all vehicles for the current tick.
    /// </summary>
    /// <returns>List of vehicles that exited the network.</returns>
    public IReadOnlyList<IVehicle> EndTick()
    {
        _signals.Advance();

        var discharged = new Dictionary<(NodeId Intersection, MovementId Movement), int>();

        foreach (var (intersectionId, movementQueues) in _queues)
        {
            foreach (var (movementId, queue) in movementQueues)
            {
                if (!_signals.IsMovementGreen(intersectionId, movementId))
                {
                    continue;
                }

                var count = 0;
                while (queue.Count > 0 && count < _tickDurationSeconds)
                {
                    queue.Dequeue().EnterNextEdge();
                    count++;
                }

                if (count > 0)
                {
                    discharged[(intersectionId, movementId)] = count;
                }
            }
        }

        var exited = new List<IVehicle>();

        foreach (var vehicle in _vehicles)
        {
            if (vehicle.State == VehicleState.Queued)
            {
                vehicle.Wait();
            }
            else if (vehicle.State == VehicleState.Moving)
            {
                vehicle.AdvanceOnEdge(_tickDurationSeconds);

                if (vehicle.State == VehicleState.Queued && vehicle.NextEdge is not null)
                {
                    var intersectionId = vehicle.CurrentEdge.To;
                    var incoming = new EdgeId(vehicle.CurrentEdge.From, vehicle.CurrentEdge.To);
                    var outgoing = new EdgeId(vehicle.NextEdge.From, vehicle.NextEdge.To);

                    if (_movementLookup.TryGetValue((intersectionId, incoming, outgoing), out var movementId))
                    {
                        var queue = _queues[intersectionId][movementId];
                        var usedCapacity = discharged.GetValueOrDefault((intersectionId, movementId), 0);

                        // Cross immediately on an empty green approach instead of leaving a 1-tick ghost queue.
                        if (queue.Count == 0
                            && _signals.IsMovementGreen(intersectionId, movementId)
                            && usedCapacity < _tickDurationSeconds)
                        {
                            discharged[(intersectionId, movementId)] = usedCapacity + 1;
                            vehicle.EnterNextEdge();
                        }
                        else
                        {
                            queue.Enqueue(vehicle);
                        }
                    }
                    else
                    {
                        vehicle.EnterNextEdge();
                    }
                }
                else if (vehicle.State == VehicleState.Finished)
                {
                    exited.Add(vehicle);
                }
            }
        }

        if (exited.Count > 0)
        {
            _vehicles.RemoveAll(v => v.State == VehicleState.Finished);
        }

        return exited;
    }

    public NetworkState BuildSnapshot()
    {
        var intersections = new Dictionary<NodeId, IntersectionState>(_queues.Count);

        foreach (var (intersectionId, movementQueues) in _queues)
        {
            var queueLengths = movementQueues.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Count);
            intersections[intersectionId] = _signals.Snapshot(intersectionId, queueLengths);
        }

        return new NetworkState(CurrentTick, _vehicles.ToArray(), intersections);
    }
}
