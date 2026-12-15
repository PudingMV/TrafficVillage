using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Controllers.Rl;

/// <summary>
/// Extracts a fixed-size, network-aware feature vector for a candidate phase at an intersection.
/// Features:
///   0: queued vehicles in this phase (/ 10)
///   1: max wait time among queued vehicles on incoming edges of this phase (/ 30)
///   2: queued vehicles on all other movements at this intersection (/ 10)
///   3: 1 if this is the current active phase, else 0
///   4: ticks in current phase / max green ticks (clamped to [0, 1])
///   5: approaching vehicles weighted by proximity 1 / (1 + remainingTicks) (/ 5)
///   6: downstream queue pressure at immediate neighbor intersections (/ 10)
///   7: global average queue per intersection across the network (/ 10)
/// </summary>
public sealed class RlPhaseFeatureExtractor
{
    private readonly Dictionary<NodeId, IntersectionCache> _cacheByIntersection = [];

    public RlPhaseFeatureExtractor(IRoadNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);

        foreach (var intersection in network.Intersections)
        {
            var movementsById = intersection.Movements.ToDictionary(m => m.Id);
            var phaseIncomingEdges = new Dictionary<PhaseId, HashSet<EdgeId>>();
            var phaseDownstreamNodes = new Dictionary<PhaseId, HashSet<NodeId>>();
            var phaseMovementSets = new Dictionary<PhaseId, HashSet<MovementId>>();

            foreach (var phase in intersection.Phases)
            {
                var incoming = new HashSet<EdgeId>();
                var downstream = new HashSet<NodeId>();
                var movementSet = phase.GreenMovements.ToHashSet();

                foreach (var movementId in phase.GreenMovements)
                {
                    if (!movementsById.TryGetValue(movementId, out var movement))
                    {
                        continue;
                    }

                    incoming.Add(movement.Incoming);
                    downstream.Add(movement.ToNode);
                }

                phaseIncomingEdges[phase.Id] = incoming;
                phaseDownstreamNodes[phase.Id] = downstream;
                phaseMovementSets[phase.Id] = movementSet;
            }

            _cacheByIntersection[intersection.Id] = new IntersectionCache(
                intersection,
                phaseIncomingEdges,
                phaseDownstreamNodes,
                phaseMovementSets);
        }
    }

    public double[] Extract(
        NetworkState state,
        IntersectionState intersectionState,
        PhaseDefinition phase)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(intersectionState);
        ArgumentNullException.ThrowIfNull(phase);

        if (!_cacheByIntersection.TryGetValue(intersectionState.Id, out var cache))
        {
            throw new InvalidOperationException($"Unknown intersection '{intersectionState.Id}'.");
        }

        var movementSet = cache.PhaseMovementSets[phase.Id];
        var incomingEdges = cache.PhaseIncomingEdges[phase.Id];
        var downstreamNodes = cache.PhaseDownstreamNodes[phase.Id];

        var queuedInPhase = 0;
        var queuedOther = 0;
        foreach (var (movementId, count) in intersectionState.QueueLengths)
        {
            if (movementSet.Contains(movementId))
            {
                queuedInPhase += count;
            }
            else
            {
                queuedOther += count;
            }
        }

        var maxWaitInPhase = 0;
        var approachingScore = 0.0;
        for (var i = 0; i < state.Vehicles.Count; i++)
        {
            var vehicle = state.Vehicles[i];
            if (vehicle.CurrentEdge is null ||
                !incomingEdges.Contains(new EdgeId(vehicle.CurrentEdge.From, vehicle.CurrentEdge.To)))
            {
                continue;
            }

            if (vehicle.State == VehicleState.Queued)
            {
                if (vehicle.WaitTime > maxWaitInPhase)
                {
                    maxWaitInPhase = vehicle.WaitTime;
                }
            }
            else if (vehicle.State == VehicleState.Moving)
            {
                approachingScore += 1.0 / (1.0 + Math.Max(0, vehicle.RemainingEdgeTicks));
            }
        }

        var downstreamQueue = 0;
        foreach (var downstreamNodeId in downstreamNodes)
        {
            if (state.Intersections.TryGetValue(downstreamNodeId, out var downstreamState))
            {
                foreach (var count in downstreamState.QueueLengths.Values)
                {
                    downstreamQueue += count;
                }
            }
        }

        var totalNetworkQueue = 0;
        foreach (var otherState in state.Intersections.Values)
        {
            foreach (var count in otherState.QueueLengths.Values)
            {
                totalNetworkQueue += count;
            }
        }

        var avgNetworkQueue = state.Intersections.Count > 0
            ? (double)totalNetworkQueue / state.Intersections.Count
            : 0.0;

        var isCurrent = intersectionState.CurrentPhase == phase.Id ? 1.0 : 0.0;
        var ticksRatio = Math.Clamp(
            (double)intersectionState.TicksInPhase / Math.Max(1, phase.MaxGreenTicks),
            0.0,
            1.0);

        return
        [
            queuedInPhase / 10.0,
            maxWaitInPhase / 30.0,
            queuedOther / 10.0,
            isCurrent,
            ticksRatio,
            approachingScore / 5.0,
            downstreamQueue / 10.0,
            avgNetworkQueue / 10.0
        ];
    }

    private sealed record IntersectionCache(
        IntersectionDefinition Definition,
        Dictionary<PhaseId, HashSet<EdgeId>> PhaseIncomingEdges,
        Dictionary<PhaseId, HashSet<NodeId>> PhaseDownstreamNodes,
        Dictionary<PhaseId, HashSet<MovementId>> PhaseMovementSets);
}
