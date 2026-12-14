namespace TrafficVillage.Model;

public sealed record IntersectionState(
    NodeId Id,
    PhaseId CurrentPhase,
    PhaseState PhaseState,
    int TicksInPhase,
    IReadOnlyDictionary<MovementId, int> QueueLengths);
