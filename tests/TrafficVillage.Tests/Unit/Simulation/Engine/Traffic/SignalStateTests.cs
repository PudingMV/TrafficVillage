using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.Traffic;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Engine.Traffic;

public class SignalStateTests
{
    [Fact]
    public void Initializes_on_first_phase_of_default_cycle_with_green_movements()
    {
        var network = new FakeFourWay();
        var signals = new SignalState(network.Intersections);

        signals.GetCurrentPhase(FakeFourWay.A).Should().Be(FakeFourWay.NorthSouth);
        signals.IsMovementGreen(FakeFourWay.A, new MovementId("N-A-S")).Should().BeTrue();
        signals.IsMovementGreen(FakeFourWay.A, new MovementId("E-A-W")).Should().BeFalse();
    }

    [Fact]
    public void RequestPhase_returns_already_active_when_phase_matches()
    {
        var network = new FakeFourWay();
        var signals = new SignalState(network.Intersections);

        var result = signals.RequestPhase(FakeFourWay.A, FakeFourWay.NorthSouth);

        result.State.Should().Be(ControllerRequestResultState.AlreadyActive);
        result.CurrentState.Should().Be(PhaseState.Green);
    }

    [Fact]
    public void RequestPhase_rejects_before_min_green_and_fulfills_after_min_green()
    {
        var network = new FakeFourWay();
        var signals = new SignalState(network.Intersections);

        signals.Advance(5);
        var rejected = signals.RequestPhase(FakeFourWay.A, FakeFourWay.EastWest);
        rejected.State.Should().Be(ControllerRequestResultState.Rejected);
        signals.GetCurrentPhase(FakeFourWay.A).Should().Be(FakeFourWay.NorthSouth);

        signals.Advance(5);
        var fulfilled = signals.RequestPhase(FakeFourWay.A, FakeFourWay.EastWest);
        fulfilled.State.Should().Be(ControllerRequestResultState.Fulfilled);
        signals.GetCurrentPhase(FakeFourWay.A).Should().Be(FakeFourWay.EastWest);
        signals.IsMovementGreen(FakeFourWay.A, new MovementId("E-A-W")).Should().BeTrue();
    }

    [Fact]
    public void RequestPhase_returns_invalid_for_unknown_intersection_or_phase()
    {
        var network = new FakeFourWay();
        var signals = new SignalState(network.Intersections);

        var unknownNode = signals.RequestPhase(new NodeId("UNKNOWN"), FakeFourWay.NorthSouth);
        unknownNode.State.Should().Be(ControllerRequestResultState.Invalid);

        var unknownPhase = signals.RequestPhase(FakeFourWay.A, new PhaseId("UNKNOWN"));
        unknownPhase.State.Should().Be(ControllerRequestResultState.Invalid);
    }

    [Fact]
    public void Advance_rotates_along_default_cycle_at_max_green()
    {
        var network = new FakeFourWay();
        var signals = new SignalState(network.Intersections);

        signals.Advance(60);

        signals.GetCurrentPhase(FakeFourWay.A).Should().Be(FakeFourWay.EastWest);
        var snapshot = signals.Snapshot(FakeFourWay.A, new Dictionary<MovementId, int>());
        snapshot.CurrentPhase.Should().Be(FakeFourWay.EastWest);
        snapshot.TimeInPhaseSeconds.Should().Be(0);
    }
}
