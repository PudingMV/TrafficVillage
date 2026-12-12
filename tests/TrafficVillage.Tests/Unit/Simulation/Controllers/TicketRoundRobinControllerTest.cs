using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Controllers;

public class TicketRoundRobinControllerTests
{
    private static NetworkState StateWith(
        FakeFourWay fake,
        PhaseId phase,
        PhaseState phaseState,
        int ticksInPhase,
        params (string MovementId, int QueueLength)[] queues)
    {
        var baseJunction = fake.InitialState().Intersections[FakeFourWay.A];
        var updatedQueues = new Dictionary<MovementId, int>(baseJunction.QueueLengths);

        foreach (var (movementId, queueLength) in queues)
        {
            updatedQueues[new MovementId(movementId)] = queueLength;
        }

        var junction = baseJunction with
        {
            CurrentPhase = phase,
            PhaseState = phaseState,
            TicksInPhase = ticksInPhase,
            QueueLengths = updatedQueues
        };

        return new NetworkState(
            ticksInPhase,
            [],
            new Dictionary<NodeId, IntersectionState> { [FakeFourWay.A] = junction });
    }

    [Fact]
    public void Decide_holds_current_phase_before_quantum_elapses()
    {
        var fake = new FakeFourWay();
        var controller = new TicketRoundRobinController(fake, quantumTicks: 10);
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Green,
            ticksInPhase: 9,
            ("E-A-W", 3));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_advances_to_next_phase_with_demand_when_quantum_elapses()
    {
        var fake = new FakeFourWay();
        var controller = new TicketRoundRobinController(fake, quantumTicks: 10);
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Green,
            ticksInPhase: 10,
            ("E-A-W", 2));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.EastWest);
    }

    [Fact]
    public void Decide_skips_empty_phases_and_refills_tickets_after_depletion()
    {
        var fake = new FakeFourWay();
        // Give NorthSouth 2 tickets per epoch and all other phases 1 ticket.
        var controller = new TicketRoundRobinController(
            fake,
            quantumTicks: 10,
            weightSelector: (_, phase) => phase == FakeFourWay.NorthSouth ? 2 : 1);

        // Only NorthSouth ("N-A-S") and EastWest ("E-A-W") have queued traffic;
        // NorthSouthLeft and EastWestLeft are empty and should be skipped.
        (string, int)[] activeDemand = [("N-A-S", 5), ("E-A-W", 5)];

        // NorthSouth finishes quantum 1 (tickets: 2 -> 1), yields to EastWest.
        var first = controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 10, activeDemand),
            FakeFourWay.A);
        first.DesiredPhase.Should().Be(FakeFourWay.EastWest);

        // EastWest finishes its only quantum (tickets: 1 -> 0), skips empty left-turn phases,
        // and returns to NorthSouth which still has 1 ticket left.
        var second = controller.Decide(
            StateWith(fake, FakeFourWay.EastWest, PhaseState.Green, 10, activeDemand),
            FakeFourWay.A);
        second.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);

        // NorthSouth finishes quantum 2 (tickets: 1 -> 0). All runnable phases are now at 0 tickets,
        // so tickets refill and EastWest is selected next.
        var third = controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 10, activeDemand),
            FakeFourWay.A);
        third.DesiredPhase.Should().Be(FakeFourWay.EastWest);
    }

    [Fact]
    public void Decide_holds_current_phase_when_all_phases_are_empty()
    {
        var fake = new FakeFourWay();
        var controller = new TicketRoundRobinController(fake, quantumTicks: 10);
        var state = StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, ticksInPhase: 10);

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_holds_current_phase_when_signal_is_not_green()
    {
        var fake = new FakeFourWay();
        var controller = new TicketRoundRobinController(fake, quantumTicks: 10);
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Red,
            ticksInPhase: 15,
            ("E-A-W", 4));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(9)] // Below FakeFourWay's MinGreenTicks (10t)
    public void Constructor_throws_when_quantum_is_invalid_or_below_min_green(int quantum)
    {
        var fake = new FakeFourWay();

        var act = () => new TicketRoundRobinController(fake, quantum);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_throws_when_weight_is_not_positive(int weight)
    {
        var fake = new FakeFourWay();

        var act = () => new TicketRoundRobinController(fake, weightSelector: (_, _) => weight);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
