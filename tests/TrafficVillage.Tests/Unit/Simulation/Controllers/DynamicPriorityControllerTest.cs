using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Controllers;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Controllers;

public class DynamicPriorityControllerTests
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
    public void Decide_holds_current_phase_before_min_green_even_when_active_queue_is_empty()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake);
        // NorthSouth queue is 0, EastWest has 5 cars, but MinGreenTicks (10t) has not elapsed.
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Green,
            ticksInPhase: 9,
            ("E-A-W", 5));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_gaps_out_to_highest_queue_phase_after_min_green_when_active_queue_clears()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake);
        // Active phase NorthSouth has 0 queued vehicles; NorthSouthLeft (6) outranks EastWest (2).
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Green,
            ticksInPhase: 10,
            ("E-A-W", 2),
            ("N-A-E", 6));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouthLeft);
    }

    [Fact]
    public void Decide_keeps_serving_active_phase_while_vehicles_remain_queued_before_max_green()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake);
        // Even though EastWest has a larger queue, NorthSouth still has 1 vehicle discharging
        // and has not reached MaxGreenTicks (60t).
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Green,
            ticksInPhase: 20,
            ("N-A-S", 1),
            ("E-A-W", 10));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Decide_switches_to_highest_priority_phase_when_reaching_max_green()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake);

        // Advance one tick so dt = 1t; at 59t (MaxGreenTicks - dt), controller proactively switches
        // before SignalState.Advance forces DefaultCycle rotation at 60t.
        controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 58, ("N-A-S", 4), ("E-A-W", 7)),
            FakeFourWay.A);

        var request = controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 59, ("N-A-S", 4), ("E-A-W", 7)),
            FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.EastWest);
    }

    [Fact]
    public void Decide_prevents_starvation_via_red_wait_aging()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake, queueWeight: 1.0, waitWeight: 1.0);

        // Tick at t = 5t: NorthSouthLeft ("N-A-E") has 1 waiting car (accumulates 5t red wait);
        // EastWest ("E-A-W") is still empty.
        controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 5, ("N-A-E", 1)),
            FakeFourWay.A);

        // Tick at t = 10t (MinGreen reached, NorthSouth gaps out):
        // - NorthSouthLeft has 1 car + 10t wait => score = 11.0
        // - EastWest gets 4 fresh cars + 5t wait => score = 9.0
        var request = controller.Decide(
            StateWith(fake, FakeFourWay.NorthSouth, PhaseState.Green, 10, ("N-A-E", 1), ("E-A-W", 4)),
            FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouthLeft);
    }

    [Fact]
    public void Decide_holds_current_phase_when_signal_is_not_green()
    {
        var fake = new FakeFourWay();
        var controller = new DynamicPriorityController(fake);
        var state = StateWith(
            fake,
            FakeFourWay.NorthSouth,
            PhaseState.Red,
            ticksInPhase: 20,
            ("E-A-W", 5));

        var request = controller.Decide(state, FakeFourWay.A);

        request.DesiredPhase.Should().Be(FakeFourWay.NorthSouth);
    }

    [Fact]
    public void Constructor_throws_when_both_weights_are_zero()
    {
        var fake = new FakeFourWay();

        var act = () => new DynamicPriorityController(fake, queueWeight: 0.0, waitWeight: 0.0);

        act.Should().Throw<ArgumentException>();
    }
}
