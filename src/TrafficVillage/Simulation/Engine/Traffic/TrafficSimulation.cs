using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <summary>
/// Manages vehicle spawning, movement queues, and per-tick vehicle progression.
/// </summary>
public sealed class TrafficSimulation
{
    private readonly IRoadNetwork _network;
    private readonly IRoutePlanner _routes;
    private readonly Random _rng;
    private readonly List<Vehicle> _vehicles = [];
    private readonly Dictionary<(NodeId Intersection, EdgeId Incoming, EdgeId Outgoing), MovementId> _movementLookup = [];
    private readonly Dictionary<NodeId, Dictionary<MovementId, Queue<Vehicle>>> _queues = [];
    private int _nextVehicleNumber;

    public SignalState Signals { get; }

    public TrafficSimulation(IRoadNetwork network, IRoutePlanner routes, int seed)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(routes);

        _network = network;
        _routes = routes;
        _rng = new Random(seed);
        Signals = new SignalState(network.Intersections);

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

    public void Spawn(DemandProfile demand, double tickDurationSeconds)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentOutOfRangeException.ThrowIfNegative(tickDurationSeconds);

        foreach (var pair in demand.Pairs)
        {
            if (pair.RatePerHour <= 0)
            {
                continue;
            }

            var lambda = pair.RatePerHour * tickDurationSeconds / 3600.0;
            var arrivals = SamplePoisson(lambda);
            if (arrivals <= 0)
            {
                continue;
            }

            var route = ResolveRoute(pair.From, pair.To);
            if (route is null)
            {
                continue;
            }

            for (var i = 0; i < arrivals; i++)
            {
                var id = new VehicleId($"V{++_nextVehicleNumber}");
                _vehicles.Add(new Vehicle(id, pair.From, pair.To, route));
            }
        }
    }

    public IReadOnlyList<IVehicle> Step()
    {
        foreach (var (intersectionId, movementQueues) in _queues)
        {
            foreach (var (movementId, queue) in movementQueues)
            {
                if (queue.Count > 0 && Signals.IsMovementGreen(intersectionId, movementId))
                {
                    queue.Dequeue().EnterNextEdge();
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
                vehicle.AdvanceOnEdge();

                if (vehicle.State == VehicleState.Queued && vehicle.NextEdge is not null)
                {
                    var intersectionId = vehicle.CurrentEdge.To;
                    var incoming = new EdgeId(vehicle.CurrentEdge.From, vehicle.CurrentEdge.To);
                    var outgoing = new EdgeId(vehicle.NextEdge.From, vehicle.NextEdge.To);

                    if (_movementLookup.TryGetValue((intersectionId, incoming, outgoing), out var movementId))
                    {
                        _queues[intersectionId][movementId].Enqueue(vehicle);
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

    public NetworkState BuildSnapshot(double currentTimeSeconds)
    {
        var intersections = new Dictionary<NodeId, IntersectionState>(_queues.Count);

        foreach (var (intersectionId, movementQueues) in _queues)
        {
            var queueLengths = movementQueues.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Count);
            intersections[intersectionId] = Signals.Snapshot(intersectionId, queueLengths);
        }

        return new NetworkState(currentTimeSeconds, _vehicles.ToArray(), intersections);
    }

    private Edge[]? ResolveRoute(NodeId origin, NodeId destination)
    {
        var edgeIds = _routes.FindRoute(origin, destination);
        if (edgeIds.Count == 0)
        {
            return null;
        }

        var edges = new Edge[edgeIds.Count];
        for (var i = 0; i < edgeIds.Count; i++)
        {
            var edge = _network.GetEdgeByRelatedNodeIds(edgeIds[i].SourceNodeId, edgeIds[i].DestinationNodeId);
            if (edge is null)
            {
                return null;
            }

            edges[i] = edge;
        }

        return edges;
    }

    private int SamplePoisson(double lambda)
    {
        if (lambda <= 0)
        {
            return 0;
        }

        if (lambda >= 500)
        {
            return (int)Math.Round(lambda);
        }

        var limit = Math.Exp(-lambda);
        var count = 0;
        var product = 1.0;

        do
        {
            count++;
            product *= _rng.NextDouble();
        }
        while (product > limit);

        return count - 1;
    }
}
