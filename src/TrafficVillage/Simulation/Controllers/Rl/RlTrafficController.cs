using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Controllers.Rl;

/// <summary>
/// Records a single stochastic decision made during training for policy-gradient updates.
/// </summary>
public sealed record RlDecisionRecord(
    int Tick,
    double[][] PhaseFeatures,
    double[] Probabilities,
    int ChosenIndex);

/// <summary>
/// Network-aware reinforcement learning traffic controller.
/// Uses a shared <see cref="RlPolicyNetwork"/> to score each legal phase at any intersection.
/// Deterministic (argmax) in inference mode; stochastic (softmax sampling) when a Random is provided for training.
/// </summary>
public sealed class RlTrafficController : ITrafficController
{
    private readonly RlPolicyNetwork _policy;
    private readonly RlPhaseFeatureExtractor _featureExtractor;
    private readonly Dictionary<NodeId, IntersectionDefinition> _intersectionsById;
    private readonly Random? _rng;
    private readonly List<RlDecisionRecord>? _trajectory;

    public RlTrafficController(
        IRoadNetwork network,
        RlPolicyNetwork policy,
        Random? trainingRng = null,
        List<RlDecisionRecord>? trajectory = null)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(policy);

        _policy = policy;
        _featureExtractor = new RlPhaseFeatureExtractor(network);
        _intersectionsById = network.Intersections.ToDictionary(i => i.Id);
        _rng = trainingRng;
        _trajectory = trajectory;
    }

    public ControllerRequest Decide(NetworkState state, NodeId intersectionId)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (!state.Intersections.TryGetValue(intersectionId, out var intersectionState))
        {
            throw new KeyNotFoundException(
                $"Intersection '{intersectionId}' was not found in the current network state.");
        }

        if (!_intersectionsById.TryGetValue(intersectionId, out var definition))
        {
            throw new InvalidOperationException(
                $"No intersection definition was configured for '{intersectionId}'.");
        }

        var phases = definition.Phases;
        if (phases.Count <= 1 || intersectionState.PhaseState != PhaseState.Green)
        {
            return new ControllerRequest(intersectionState.CurrentPhase);
        }

        // Action masking: hold current phase until MinGreenTicks is satisfied.
        for (var i = 0; i < phases.Count; i++)
        {
            if (phases[i].Id == intersectionState.CurrentPhase &&
                intersectionState.TicksInPhase < phases[i].MinGreenTicks)
            {
                return new ControllerRequest(intersectionState.CurrentPhase);
            }
        }

        var features = new double[phases.Count][];
        var logits = new double[phases.Count];
        for (var i = 0; i < phases.Count; i++)
        {
            features[i] = _featureExtractor.Extract(state, intersectionState, phases[i]);
            logits[i] = _policy.Score(features[i]);
        }

        if (_rng is null)
        {
            var bestIndex = ArgMax(logits);
            return new ControllerRequest(phases[bestIndex].Id);
        }

        var probs = Softmax(logits);
        var chosenIndex = Sample(probs, _rng);
        _trajectory?.Add(new RlDecisionRecord(state.CurrentTick, features, probs, chosenIndex));
        return new ControllerRequest(phases[chosenIndex].Id);
    }

    private static int ArgMax(double[] values)
    {
        var bestIdx = 0;
        var bestVal = values[0];
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > bestVal)
            {
                bestVal = values[i];
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    private static double[] Softmax(double[] logits)
    {
        var max = logits[0];
        for (var i = 1; i < logits.Length; i++)
        {
            if (logits[i] > max)
            {
                max = logits[i];
            }
        }

        var probs = new double[logits.Length];
        var sum = 0.0;
        for (var i = 0; i < logits.Length; i++)
        {
            var e = Math.Exp(logits[i] - max);
            probs[i] = e;
            sum += e;
        }

        for (var i = 0; i < probs.Length; i++)
        {
            probs[i] /= sum;
        }

        return probs;
    }

    private static int Sample(double[] probs, Random rng)
    {
        var u = rng.NextDouble();
        var cumulative = 0.0;
        for (var i = 0; i < probs.Length; i++)
        {
            cumulative += probs[i];
            if (u <= cumulative)
            {
                return i;
            }
        }

        return probs.Length - 1;
    }
}
