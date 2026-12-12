using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Controllers;

/// <summary>
/// Closed-loop actuated controller that uses a max-priority queue over waiting phases:
///   Score(phase) = queueWeight * TotalQueuedVehicles + waitWeight * MaxMovementRedWaitTicks
///
/// Respects each phase's <see cref="PhaseDefinition.MinGreenTicks"/> and
/// <see cref="PhaseDefinition.MaxGreenTicks"/>, and terminates green early (gap-out)
/// once all movements in the active phase have cleared their queues.
/// </summary>
public sealed class DynamicPriorityController : ITrafficController
{
    private readonly double _queueWeight;
    private readonly double _waitWeight;
    private readonly bool _allowGapOut;
    private readonly Dictionary<NodeId, IntersectionPriorityState> _statesByIntersection;

    public DynamicPriorityController(
        IntersectionDefinition intersection,
        double queueWeight = 1.0,
        double waitWeight = 0.5,
        bool allowGapOut = true)
        : this([intersection], queueWeight, waitWeight, allowGapOut) { }

    public DynamicPriorityController(
        IRoadNetwork network,
        double queueWeight = 1.0,
        double waitWeight = 0.5,
        bool allowGapOut = true)
        : this(
            (network ?? throw new ArgumentNullException(nameof(network))).Intersections,
            queueWeight,
            waitWeight,
            allowGapOut)
    { }

    public DynamicPriorityController(
        IEnumerable<IntersectionDefinition> intersections,
        double queueWeight = 1.0,
        double waitWeight = 0.5,
        bool allowGapOut = true)
    {
        ArgumentNullException.ThrowIfNull(intersections);

        if (queueWeight < 0 || double.IsNaN(queueWeight) || double.IsInfinity(queueWeight) ||
            waitWeight < 0 || double.IsNaN(waitWeight) || double.IsInfinity(waitWeight) ||
            (queueWeight == 0 && waitWeight == 0))
        {
            throw new ArgumentException("Weights must be finite, non-negative, and at least one must be > 0.");
        }

        _queueWeight = queueWeight;
        _waitWeight = waitWeight;
        _allowGapOut = allowGapOut;
        _statesByIntersection = new Dictionary<NodeId, IntersectionPriorityState>();

        foreach (var intersection in intersections)
        {
            ArgumentNullException.ThrowIfNull(intersection);

            if (intersection.Phases.Count == 0)
            {
                throw new ArgumentException(
                    $"Intersection '{intersection.Id}' must define at least one legal phase.",
                    nameof(intersections));
            }

            _statesByIntersection[intersection.Id] = new IntersectionPriorityState(intersection);
        }
    }

    public ControllerRequest Decide(NetworkState state, NodeId intersectionId)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (!state.Intersections.TryGetValue(intersectionId, out var intersection))
        {
            throw new KeyNotFoundException(
                $"Intersection '{intersectionId}' was not found in the current network state.");
        }

        if (!_statesByIntersection.TryGetValue(intersectionId, out var priorityState))
        {
            throw new InvalidOperationException(
                $"No priority state was configured for intersection '{intersectionId}'.");
        }

        var dt = priorityState.AdvanceClock(intersection.CurrentPhase, intersection.TicksInPhase);

        priorityState.PhasesById.TryGetValue(intersection.CurrentPhase, out var currentPhaseDef);
        var activeGreenMovements = intersection.PhaseState == PhaseState.Green && currentPhaseDef is not null
            ? currentPhaseDef.GreenMovementSet
            : IntersectionPriorityState.EmptyMovements;

        // Update red-light wait timers per MovementId, because a single movement can belong to multiple phases;
        // Tracking per movement ensures a movement never accumulates red
        // wait time while it is actively receiving a green signal.
        foreach (var movementId in priorityState.AllMovements)
        {
            var queueLength = intersection.QueueLengths.GetValueOrDefault(movementId, 0);
            if (activeGreenMovements.Contains(movementId) || queueLength <= 0)
            {
                priorityState.MovementRedWaitTicks[movementId] = 0;
            }
            else
            {
                priorityState.MovementRedWaitTicks[movementId] += dt;
            }
        }

        if (currentPhaseDef is null || intersection.PhaseState != PhaseState.Green)
        {
            return new ControllerRequest(intersection.CurrentPhase);
        }

        if (intersection.TicksInPhase < currentPhaseDef.MinGreenTicks)
        {
            return new ControllerRequest(intersection.CurrentPhase);
        }

        // Determine whether the active phase should yield.
        var effectiveMaxGreen = dt > 0 && currentPhaseDef.MaxGreenTicks - dt >= currentPhaseDef.MinGreenTicks
            ? currentPhaseDef.MaxGreenTicks - dt
            : currentPhaseDef.MaxGreenTicks;

        var activeQueue = SumQueue(intersection, currentPhaseDef.GreenMovements);
        var gappedOut = _allowGapOut && activeQueue <= 0;
        var maxGreenReached = intersection.TicksInPhase >= effectiveMaxGreen;

        // Keep serving the active phase while vehicles are still queued and within max green.
        if (!gappedOut && !maxGreenReached)
        {
            return new ControllerRequest(intersection.CurrentPhase);
        }

        // Rank all non-active phases with queued vehicles using a max-priority heap.
        // .NET's PriorityQueue<TElement, TPriority> dequeues the lowest priority value first,
        // so we negate the score.
        var candidates = new PriorityQueue<PhaseId, double>();

        foreach (var phase in priorityState.Phases)
        {
            if (phase.Id == intersection.CurrentPhase)
            {
                continue;
            }

            var totalQueue = 0;
            var maxWaitTicks = 0;

            for (var i = 0; i < phase.GreenMovements.Count; i++)
            {
                var movementId = phase.GreenMovements[i];
                var q = intersection.QueueLengths.GetValueOrDefault(movementId, 0);
                if (q <= 0)
                {
                    continue;
                }

                totalQueue += q;
                var wait = priorityState.MovementRedWaitTicks.GetValueOrDefault(movementId, 0);
                if (wait > maxWaitTicks)
                {
                    maxWaitTicks = wait;
                }
            }

            if (totalQueue <= 0)
            {
                continue;
            }

            var score = (_queueWeight * totalQueue) + (_waitWeight * maxWaitTicks);
            candidates.Enqueue(phase.Id, -score);
        }

        // Switch to the highest-scoring phase, or remain on CurrentPhase if all other approaches are empty.
        return candidates.TryDequeue(out var nextPhase, out _)
            ? new ControllerRequest(nextPhase)
            : new ControllerRequest(intersection.CurrentPhase);
    }

    private static int SumQueue(IntersectionState intersection, IReadOnlyList<MovementId> movements)
    {
        var sum = 0;
        for (var i = 0; i < movements.Count; i++)
        {
            sum += intersection.QueueLengths.GetValueOrDefault(movements[i], 0);
        }

        return sum;
    }

    private sealed class IntersectionPriorityState
    {
        public static readonly HashSet<MovementId> EmptyMovements = [];

        public sealed record PhaseEntry(
            PhaseId Id,
            IReadOnlyList<MovementId> GreenMovements,
            HashSet<MovementId> GreenMovementSet,
            int MinGreenTicks,
            int MaxGreenTicks);

        public PhaseEntry[] Phases { get; }
        public Dictionary<PhaseId, PhaseEntry> PhasesById { get; }
        public MovementId[] AllMovements { get; }
        public Dictionary<MovementId, int> MovementRedWaitTicks { get; }

        private PhaseId _lastPhase;
        private int _lastTicksInPhase;
        private bool _initialized;

        public IntersectionPriorityState(IntersectionDefinition intersection)
        {
            Phases = intersection.Phases
                .Select(p => new PhaseEntry(
                    p.Id,
                    p.GreenMovements,
                    p.GreenMovements.ToHashSet(),
                    p.MinGreenTicks,
                    p.MaxGreenTicks))
                .ToArray();

            PhasesById = Phases.ToDictionary(p => p.Id);

            AllMovements = intersection.Movements
                .Select(m => m.Id)
                .Concat(intersection.Phases.SelectMany(p => p.GreenMovements))
                .Distinct()
                .ToArray();

            MovementRedWaitTicks = AllMovements.ToDictionary(m => m, _ => 0);
        }

        public int AdvanceClock(PhaseId currentPhase, int ticksInPhase)
        {
            if (!_initialized)
            {
                _initialized = true;
                _lastPhase = currentPhase;
                _lastTicksInPhase = ticksInPhase;
                return Math.Max(0, ticksInPhase);
            }

            var dt = currentPhase == _lastPhase && ticksInPhase >= _lastTicksInPhase
                ? ticksInPhase - _lastTicksInPhase
                : Math.Max(0, ticksInPhase);

            _lastPhase = currentPhase;
            _lastTicksInPhase = ticksInPhase;
            return dt;
        }
    }
}
