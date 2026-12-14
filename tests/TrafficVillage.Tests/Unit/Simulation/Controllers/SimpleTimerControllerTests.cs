using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Controllers;

public class SimpleTimerControllerTests
{
    private static NetworkState StateWith(
        FakeFourWay fake,
        PhaseId phase,
        PhaseState phaseState,
        int ticksInPhase)
    {
        var junction = fake.InitialState().Intersections[FakeFourWay.A] with
        {
            CurrentPhase = phase,
            PhaseState = phaseState,
            TicksInPhase = ticksInPhase
        };

        return new NetworkState(
            ticksInPhase,
            [],
            new Dictionary<NodeId, IntersectionState> { [FakeFourWay.A] = junction });
    }

    [Fact]
    public void Decide_holds_current_phase_before_duration_elapses()
    {
        var fake = new FakeFourWay();
        var controller = new SimpleTimerController(fake, trafficLightDurationTicks: 10);
        var state = StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, ticksInPhase: 9);

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_advances_to_next_phase_when_duration_elapses()
    {
        var fake = new FakeFourWay();
        var controller = new SimpleTimerController(fake, trafficLightDurationTicks: 10);
        var state = StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, ticksInPhase: 10);

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.EastWest);
    }

    [Fact]
    public void Decide_wraps_around_to_first_phase_after_last_phase_in_cycle()
    {
        var fake = new FakeFourWay();
        var controller = new SimpleTimerController(fake, trafficLightDurationTicks: 10);
        var state = StateWith(fake, FakeFourWay.EastWestLeft, PhaseState.Green, ticksInPhase: 10);

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_holds_current_phase_when_signal_is_not_green()
    {
        var fake = new FakeFourWay();
        var controller = new SimpleTimerController(fake, trafficLightDurationTicks: 10);
        var state = StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Red, ticksInPhase: 15);

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Constructor_throws_when_duration_is_not_positive(int duration)
    {
        var fake = new FakeFourWay();

        var act = () => new SimpleTimerController(fake, duration);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
