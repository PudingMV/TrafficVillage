using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Controllers;

/// <summary>
/// Weighted round-robin traffic controller modeled on OS scheduler ticket depletion.
/// Each phase receives one green quantum per sweep until its tickets reach zero;
/// once all runnable (non-empty) phases are out of tickets, every phase refills
/// to its configured weight.
/// </summary>
public sealed class TicketRoundRobinController : ITrafficController
{
    private readonly int? _quantumTicksOverride;
    private readonly bool _skipEmptyPhases;
    private readonly Dictionary<NodeId, IntersectionTicketState> _statesByIntersection;

    public TicketRoundRobinController(
        IntersectionDefinition intersection,
        int? quantumTicks = null,
        Func<NodeId, PhaseId, int>? weightSelector = null,
        bool skipEmptyPhases = true)
        : this([intersection], quantumTicks, weightSelector, skipEmptyPhases) { }

    public TicketRoundRobinController(
        IRoadNetwork network,
        int? quantumTicks = null,
        Func<NodeId, PhaseId, int>? weightSelector = null,
        bool skipEmptyPhases = true)
        : this(
            (network ?? throw new ArgumentNullException(nameof(network))).Intersections,
            quantumTicks,
            weightSelector,
            skipEmptyPhases)
    { }

    public TicketRoundRobinController(
        IEnumerable<IntersectionDefinition> intersections,
        int? quantumTicks = null,
        Func<NodeId, PhaseId, int>? weightSelector = null,
        bool skipEmptyPhases = true)
    {
        ArgumentNullException.ThrowIfNull(intersections);

        if (quantumTicks is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantumTicks),
                "Quantum duration must be a positive number of ticks.");
        }

        _quantumTicksOverride = quantumTicks;
        _skipEmptyPhases = skipEmptyPhases;
        _statesByIntersection = new Dictionary<NodeId, IntersectionTicketState>();

        foreach (var intersection in intersections)
        {
            ArgumentNullException.ThrowIfNull(intersection);

            var phasesById = intersection.Phases.ToDictionary(p => p.Id);

            // Use DefaultCycle order when present; distinct ensures one ticket counter per phase.
            var cycle = intersection.DefaultCycle.Count > 0
                ? intersection.DefaultCycle.Distinct().ToArray()
                : intersection.Phases.Select(p => p.Id).ToArray();

            if (cycle.Length == 0)
            {
                throw new ArgumentException(
                    $"Intersection '{intersection.Id}' must define at least one legal phase.",
                    nameof(intersections));
            }

            var phaseDefs = new PhaseDefinition[cycle.Length];
            var weights = new int[cycle.Length];

            for (var i = 0; i < cycle.Length; i++)
            {
                if (!phasesById.TryGetValue(cycle[i], out var phaseDef))
                {
                    throw new ArgumentException(
                        $"Intersection '{intersection.Id}' contains cycle phase '{cycle[i]}' not listed in Phases.",
                        nameof(intersections));
                }

                // SignalState rejects phase changes before PhaseDefinition.MinGreenSeconds elapses.
                // Enforcing quantumDuration >= MinGreenSeconds prevents burning tickets on rejected switches.
                if (_quantumTicksOverride.HasValue && _quantumTicksOverride.Value < phaseDef.MinGreenTicks)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(quantumTicks),
                        $"Quantum duration ({_quantumTicksOverride.Value} ticks) cannot be less than " +
                        $"phase '{phaseDef.Id}' MinGreenTicks ({phaseDef.MinGreenTicks} ticks).");
                }

                var weight = weightSelector?.Invoke(intersection.Id, cycle[i]) ?? 1;
                if (weight <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(weightSelector),
                        $"Ticket weight for phase '{cycle[i]}' at intersection '{intersection.Id}' must be >= 1.");
                }

                phaseDefs[i] = phaseDef;
                weights[i] = weight;
            }

            _statesByIntersection[intersection.Id] = new IntersectionTicketState(phaseDefs, weights);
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

        if (!_statesByIntersection.TryGetValue(intersectionId, out var ticketState))
        {
            throw new InvalidOperationException(
                $"No ticket state was configured for intersection '{intersectionId}'.");
        }

        // Synchronize local quantum tracking with SignalState's phase clock.
        ticketState.Observe(intersection.CurrentPhase, intersection.TicksInPhase);

        if (intersection.PhaseState != PhaseState.Green)
        {
            return new ControllerRequest(intersection.CurrentPhase);
        }

        var currentIndex = ticketState.IndexOf(intersection.CurrentPhase);
        var quantumTicks = currentIndex >= 0
            ? (_quantumTicksOverride ?? ticketState.Phases[currentIndex].MinGreenTicks)
            : (_quantumTicksOverride ?? 10);

        // Hold current phase until a full quantum has elapsed since the last ticket decision.
        var elapsedInQuantum = intersection.TicksInPhase - ticketState.QuantumStartTickInPhase;
        if (elapsedInQuantum < quantumTicks)
        {
            return new ControllerRequest(intersection.CurrentPhase);
        }

        // Consume one quantum ticket from the phase that just finished.
        if (currentIndex >= 0 && ticketState.RemainingTickets[currentIndex] > 0)
        {
            ticketState.RemainingTickets[currentIndex]--;
        }

        // Sweep forward in round-robin order for the next runnable phase with remaining tickets.
        var nextIndex = FindNextRunnableWithTickets(intersection, ticketState, currentIndex, out var anyRunnable);

        // When at least one phase has waiting cars, but all such phases have 0 tickets left,
        // refill every phase's tickets back to its configured weight and pick the next phase.
        if (nextIndex < 0 && anyRunnable)
        {
            ticketState.Refill();
            nextIndex = FindNextRunnableWithTickets(intersection, ticketState, currentIndex, out _);
        }

        // If no phase has queued cars (!anyRunnable), hold the current green phase without
        // wasting switches or resetting tickets.
        var chosenPhase = nextIndex >= 0
            ? ticketState.Phases[nextIndex].Id
            : intersection.CurrentPhase;

        ticketState.QuantumStartTickInPhase = intersection.TicksInPhase;

        return new ControllerRequest(chosenPhase);
    }

    private int FindNextRunnableWithTickets(
        IntersectionState intersection,
        IntersectionTicketState ticketState,
        int currentIndex,
        out bool anyRunnable)
    {
        anyRunnable = false;
        var count = ticketState.Phases.Length;
        var start = currentIndex >= 0 ? (currentIndex + 1) % count : 0;

        for (var offset = 0; offset < count; offset++)
        {
            var idx = (start + offset) % count;
            var phaseDef = ticketState.Phases[idx];

            // A phase is "runnable" if skipping is disabled or at least one of its green movements has a queue.
            var isRunnable = !_skipEmptyPhases || HasQueuedVehicles(intersection, phaseDef);
            if (!isRunnable)
            {
                continue;
            }

            anyRunnable = true;

            if (ticketState.RemainingTickets[idx] > 0)
            {
                return idx;
            }
        }

        return -1;
    }

    private static bool HasQueuedVehicles(IntersectionState intersection, PhaseDefinition phase)
    {
        for (var i = 0; i < phase.GreenMovements.Count; i++)
        {
            if (intersection.QueueLengths.GetValueOrDefault(phase.GreenMovements[i], 0) > 0)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class IntersectionTicketState
    {
        public PhaseDefinition[] Phases { get; }
        public int[] InitialTickets { get; }
        public int[] RemainingTickets { get; }
        public int QuantumStartTickInPhase { get; set; }

        private PhaseId _lastObservedPhase;
        private int _lastObservedTicksInPhase;
        private bool _initialized;

        public IntersectionTicketState(PhaseDefinition[] phases, int[] initialTickets)
        {
            Phases = phases;
            InitialTickets = initialTickets;
            RemainingTickets = (int[])initialTickets.Clone();
        }

        public void Observe(PhaseId currentPhase, int ticksInPhase)
        {
            // Reset quantum baseline whenever SignalState switches phases or resets TimeInPhaseSeconds.
            if (!_initialized ||
                currentPhase != _lastObservedPhase ||
                ticksInPhase < _lastObservedTicksInPhase)
            {
                QuantumStartTickInPhase = 0;
                _initialized = true;
            }

            _lastObservedPhase = currentPhase;
            _lastObservedTicksInPhase = ticksInPhase;
        }

        public int IndexOf(PhaseId phaseId)
        {
            for (var i = 0; i < Phases.Length; i++)
            {
                if (Phases[i].Id == phaseId)
                {
                    return i;
                }
            }

            return -1;
        }

        public void Refill() => Array.Copy(InitialTickets, RemainingTickets, InitialTickets.Length);
    }
}
