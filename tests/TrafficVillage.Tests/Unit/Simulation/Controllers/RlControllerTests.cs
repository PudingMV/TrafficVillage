using FluentAssertions;
using TrafficVillage.Core;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Controllers.Rl;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Controllers;

public sealed class RlControllerTests
{
    [Fact]
    public void PolicyNetwork_CreateRandom_ScoresDeterministicallyAndRoundTripsJson()
    {
        var policy = RlPolicyNetwork.CreateRandom(seed: 7);
        var features = new double[] { 0.5, 0.2, 0.1, 1.0, 0.3, 0.4, 0.0, 0.2 };

        var score1 = policy.Score(features);
        var score2 = policy.Clone().Score(features);
        score2.Should().Be(score1);

        var tempFile = Path.Combine(Path.GetTempPath(), $"rl-policy-test-{Guid.NewGuid():N}.json");
        try
        {
            policy.Save(tempFile);
            var loaded = RlPolicyNetwork.Load(tempFile);
            loaded.Score(features).Should().BeApproximately(score1, 1e-12);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void PolicyNetwork_InvalidDimensions_Throw()
    {
        var validW1 = new double[RlPolicyNetwork.HiddenSize * RlPolicyNetwork.InputSize];
        var validB1 = new double[RlPolicyNetwork.HiddenSize];
        var validW2 = new double[RlPolicyNetwork.HiddenSize];

        Action badW1 = () => _ = new RlPolicyNetwork([1.0], validB1, validW2, 0.0);
        Action badB1 = () => _ = new RlPolicyNetwork(validW1, [1.0], validW2, 0.0);
        Action badW2 = () => _ = new RlPolicyNetwork(validW1, validB1, [1.0], 0.0);
        Action badFeatures = () => RlPolicyNetwork.CreateRandom().Score([1.0, 2.0]);

        badW1.Should().Throw<ArgumentException>();
        badB1.Should().Throw<ArgumentException>();
        badW2.Should().Throw<ArgumentException>();
        badFeatures.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Controller_RespectsMinGreenMask_AndIsDeterministicInInferenceMode()
    {
        var network = new FakeFourWay();
        var intersection = network.Intersections.First();
        var policy = RlPolicyNetwork.CreateRandom(seed: 11);
        var controller = new RlTrafficController(network, policy);

        var firstPhase = intersection.Phases[0];
        var stateUnderMinGreen = new NetworkState(
            CurrentTick: 1,
            Vehicles: [],
            Intersections: new Dictionary<NodeId, IntersectionState>
            {
                [intersection.Id] = new(
                    intersection.Id,
                    firstPhase.Id,
                    PhaseState.Green,
                    TicksInPhase: Math.Max(0, firstPhase.MinGreenTicks - 1),
                    QueueLengths: intersection.Movements.ToDictionary(m => m.Id, _ => 2))
            });

        controller.Decide(stateUnderMinGreen, intersection.Id).DesiredPhase.Should().Be(firstPhase.Id);

        var stateAfterMinGreen = new NetworkState(
            CurrentTick: 10,
            Vehicles: [],
            Intersections: new Dictionary<NodeId, IntersectionState>
            {
                [intersection.Id] = new(
                    intersection.Id,
                    firstPhase.Id,
                    PhaseState.Green,
                    TicksInPhase: firstPhase.MinGreenTicks,
                    QueueLengths: intersection.Movements.ToDictionary(m => m.Id, _ => 3))
            });

        var decision1 = controller.Decide(stateAfterMinGreen, intersection.Id);
        var decision2 = controller.Decide(stateAfterMinGreen, intersection.Id);
        decision1.DesiredPhase.Should().Be(decision2.DesiredPhase);
        intersection.Phases.Select(p => p.Id).Should().Contain(decision1.DesiredPhase);
    }

    [Fact]
    public void Controller_InTrainingMode_RecordsTrajectory()
    {
        var network = new FakeFourWay();
        var intersection = network.Intersections.First();
        var policy = RlPolicyNetwork.CreateRandom(seed: 3);
        var trajectory = new List<RlDecisionRecord>();
        var controller = new RlTrafficController(network, policy, new Random(99), trajectory);

        var firstPhase = intersection.Phases[0];
        var state = new NetworkState(
            CurrentTick: 5,
            Vehicles: [],
            Intersections: new Dictionary<NodeId, IntersectionState>
            {
                [intersection.Id] = new(
                    intersection.Id,
                    firstPhase.Id,
                    PhaseState.Green,
                    TicksInPhase: firstPhase.MinGreenTicks,
                    QueueLengths: intersection.Movements.ToDictionary(m => m.Id, _ => 1))
            });

        controller.Decide(state, intersection.Id);

        trajectory.Should().HaveCount(1);
        trajectory[0].Tick.Should().Be(5);
        trajectory[0].PhaseFeatures.Should().HaveCount(intersection.Phases.Count);
        trajectory[0].Probabilities.Sum().Should().BeApproximately(1.0, 1e-9);
    }

    [Fact]
    public void Controller_UnknownIntersection_Throws()
    {
        var network = new FakeFourWay();
        var controller = new RlTrafficController(network, RlPolicyNetwork.CreateRandom());
        var emptyState = new NetworkState(0, [], new Dictionary<NodeId, IntersectionState>());

        Action act = () => controller.Decide(emptyState, new NodeId("MISSING"));
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Trainer_RunsEpisodes_SavesPolicy_AndIntegratesWithAppOrchestrator()
    {
        var tempModel = Path.Combine(Path.GetTempPath(), $"rl-trained-{Guid.NewGuid():N}.json");
        try
        {
            var episodesSeen = 0;
            var config = new RlTrainingConfig(
                Episodes: 3,
                DurationTicks: 40,
                Seed: 10,
                ModelOutputPath: tempModel);

            var trainResult = RlTrainer.Train(config, (ep, _, _) => episodesSeen = ep);

            episodesSeen.Should().Be(3);
            trainResult.EpisodesCompleted.Should().Be(3);
            trainResult.BestPolicy.Should().NotBeNull();
            File.Exists(tempModel).Should().BeTrue();

            var options = new CliOptions(
                MapPath: null,
                DemandPath: null,
                ControllerName: "rl",
                Seed: 42,
                DurationTicks: 40,
                OutputCsvPath: null,
                ModelPath: tempModel);

            var simResult = AppOrchestrator.CreateFromOptions(options).Run();
            simResult.DurationSeconds.Should().Be(40);
        }
        finally
        {
            if (File.Exists(tempModel))
            {
                File.Delete(tempModel);
            }
        }
    }
}
