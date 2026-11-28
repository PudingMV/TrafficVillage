using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <summary>
/// Phase state manager for all signalised intersections in the simulation.
/// </summary>
public sealed class SignalState
{
    private sealed class IntersectionRuntime
    {
        public required IntersectionDefinition Definition { get; init; }
        public required Dictionary<PhaseId, (PhaseDefinition Def, HashSet<MovementId> GreenSet)> Phases { get; init; }
        public required PhaseId CurrentPhase { get; set; }
        public PhaseState State { get; set; } = PhaseState.Green;
        public double TimeInPhaseSeconds { get; set; }
        public int CycleIndex { get; set; }
    }

    private readonly Dictionary<NodeId, IntersectionRuntime> _intersections = [];

    public SignalState(IEnumerable<IntersectionDefinition> intersections)
    {
        ArgumentNullException.ThrowIfNull(intersections);

        foreach (var intersection in intersections)
        {
            if (intersection.Phases.Count == 0)
            {
                throw new ArgumentException(
                    $"Intersection {intersection.Id} must define at least one phase.",
                    nameof(intersections));
            }

            var phases = intersection.Phases.ToDictionary(
                p => p.Id,
                p => (p, p.GreenMovements.ToHashSet()));

            var initialPhase = intersection.DefaultCycle.Count > 0
                ? intersection.DefaultCycle[0]
                : intersection.Phases[0].Id;

            if (!phases.ContainsKey(initialPhase))
            {
                throw new ArgumentException(
                    $"Initial phase {initialPhase} is not defined for intersection {intersection.Id}.",
                    nameof(intersections));
            }

            _intersections[intersection.Id] = new IntersectionRuntime
            {
                Definition = intersection,
                Phases = phases,
                CurrentPhase = initialPhase
            };
        }
    }

    public PhaseId GetCurrentPhase(NodeId intersectionId) =>
        GetRuntime(intersectionId).CurrentPhase;

    public bool IsMovementGreen(NodeId intersectionId, MovementId movementId)
    {
        var runtime = GetRuntime(intersectionId);
        return runtime.State == PhaseState.Green
            && runtime.Phases[runtime.CurrentPhase].GreenSet.Contains(movementId);
    }

    public ControllerRequestResult RequestPhase(NodeId intersectionId, PhaseId desiredPhase)
    {
        if (!_intersections.TryGetValue(intersectionId, out var runtime))
        {
            return ControllerRequestResult.Invalid("Intersection not found");
        }

        if (!runtime.Phases.ContainsKey(desiredPhase))
        {
            return ControllerRequestResult.Invalid(runtime.State, "Phase not found");
        }

        if (desiredPhase == runtime.CurrentPhase)
        {
            return ControllerRequestResult.AlreadyActive(runtime.State);
        }

        var currentDef = runtime.Phases[runtime.CurrentPhase].Def;
        if (runtime.TimeInPhaseSeconds < currentDef.MinGreenSeconds)
        {
            return ControllerRequestResult.Rejected(runtime.State, "Minimum green time not elapsed");
        }

        // shortcut: green-only phase switches without yellow/all-red clearance, upgrade when PhaseState adds them
        runtime.CurrentPhase = desiredPhase;
        runtime.TimeInPhaseSeconds = 0.0;
        var cycleIndex = IndexOfPhase(runtime.Definition.DefaultCycle, desiredPhase);
        if (cycleIndex >= 0)
        {
            runtime.CycleIndex = cycleIndex;
        }

        return ControllerRequestResult.Fulfilled(runtime.State);
    }

    public void Advance(double tickDurationSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tickDurationSeconds);

        foreach (var runtime in _intersections.Values)
        {
            runtime.TimeInPhaseSeconds += tickDurationSeconds;
            var currentDef = runtime.Phases[runtime.CurrentPhase].Def;
            var cycle = runtime.Definition.DefaultCycle;

            if (runtime.TimeInPhaseSeconds >= currentDef.MaxGreenSeconds && cycle.Count > 1)
            {
                runtime.CycleIndex = (runtime.CycleIndex + 1) % cycle.Count;
                runtime.CurrentPhase = cycle[runtime.CycleIndex];
                runtime.TimeInPhaseSeconds = 0.0;
            }
        }
    }

    public IntersectionState Snapshot(NodeId intersectionId, IReadOnlyDictionary<MovementId, int> queueLengths)
    {
        ArgumentNullException.ThrowIfNull(queueLengths);
        var runtime = GetRuntime(intersectionId);
        return new IntersectionState(
            intersectionId,
            runtime.CurrentPhase,
            runtime.State,
            runtime.TimeInPhaseSeconds,
            queueLengths);
    }

    private IntersectionRuntime GetRuntime(NodeId intersectionId)
    {
        if (!_intersections.TryGetValue(intersectionId, out var runtime))
        {
            throw new KeyNotFoundException($"Intersection {intersectionId} not found.");
        }

        return runtime;
    }

    private static int IndexOfPhase(IReadOnlyList<PhaseId> cycle, PhaseId phaseId)
    {
        for (var i = 0; i < cycle.Count; i++)
        {
            if (cycle[i] == phaseId)
            {
                return i;
            }
        }

        return -1;
    }
}
