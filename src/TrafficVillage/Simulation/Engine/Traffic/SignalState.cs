using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <summary>
/// State manager for all traffic lights in the simulation.
/// </summary>
// Possible implementation:
// 1. Replace the old single-edge approach and non-existent PhaseState.Red with phase management from
//    IntersectionDefinition (starting with the first phase in DefaultCycle in PhaseState.Green).
// 2. In RequestPhaseChange, validate the requested phase and reject the change if an intermediate
//    state (Red) is active or MinGreenSeconds has not elapsed.
// 3. In AdvanceTime, implement the Green -> Red -> Green state machine, including
//    automatic phase switching once MaxGreenSeconds is exceeded.
// 4. Implement IsMovementGreen (checking if a movement belongs to the active green phase's
//    GreenMovements) and GetIntersectionState (creating an immutable snapshot of the intersection's state).
public sealed class SignalState
{
    public SignalState(
        IEnumerable<IntersectionDefinition> intersections,
        double redDurationSeconds = 1.0)
    {
        throw new NotImplementedException();
    }

    public ControllerRequestResult RequestPhaseChange(NodeId intersectionId, PhaseId desiredPhase)
    {
        throw new NotImplementedException();
    }

    public void AdvanceTime(double deltaSeconds)
    {
        throw new NotImplementedException();
    }

    public bool IsMovementGreen(NodeId intersectionId, MovementId movementId)
    {
        throw new NotImplementedException();
    }

    public IntersectionState GetIntersectionState(
        NodeId intersectionId,
        IReadOnlyDictionary<MovementId, int> queueLengths)
    {
        throw new NotImplementedException();
    }
}
