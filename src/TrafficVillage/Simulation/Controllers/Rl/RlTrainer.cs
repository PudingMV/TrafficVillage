using TrafficVillage.Metrics;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Simulation.Controllers.Rl;

public sealed record RlTrainingConfig(
    int Episodes = 50,
    int DurationTicks = 200,
    int Seed = 42,
    double LearningRate = 0.01,
    double Gamma = 0.95,
    double EntropyCoef = 0.01,
    string? MapPath = null,
    string? DemandPath = null,
    string ModelOutputPath = "rl-policy.json");

public sealed record RlTrainingResult(
    RlPolicyNetwork BestPolicy,
    double InitialAverageWaitSeconds,
    double BestAverageWaitSeconds,
    int EpisodesCompleted);

/// <summary>
/// Trains an <see cref="RlPolicyNetwork"/> using REINFORCE with normalized reward-to-go returns,
/// entropy regularization, and Adam optimization.
/// </summary>
public sealed class RlTrainer
{
    public static RlTrainingResult Train(
        RlTrainingConfig config,
        Action<int, double, double>? onEpisodeComplete = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(config.Episodes, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(config.DurationTicks, 0);

        var policy = RlPolicyNetwork.CreateRandom(config.Seed);
        var adam = new AdamOptimizer(
            RlPolicyNetwork.HiddenSize * RlPolicyNetwork.InputSize,
            RlPolicyNetwork.HiddenSize,
            config.LearningRate);

        var fixedNetwork = config.MapPath is not null ? JsonMapLoader.Load(config.MapPath) : null;
        var fixedDemand = config.DemandPath is not null ? new JsonDemandLoader().Load(config.DemandPath) : null;

        // Build a fixed validation set (separate seeds from training) for fair checkpoint selection.
        var validationScenarios = BuildValidationScenarios(config, fixedNetwork, fixedDemand);
        var initialWait = EvaluatePolicy(policy, validationScenarios, config.DurationTicks);
        var bestWait = initialWait;
        var bestPolicy = policy.Clone();
        var evalInterval = Math.Max(1, Math.Min(25, config.Episodes));

        for (var episode = 1; episode <= config.Episodes; episode++)
        {
            var episodeSeed = config.Seed + episode;
            var network = fixedNetwork ?? RoadNetwork.GenerateRandom(numberOfNodes: 8, seed: episodeSeed);
            var demand = fixedDemand ?? DemandGenerator.GenerateRandom(
                network.Nodes.Values,
                config.DurationTicks,
                episodeSeed);

            var trajectory = new List<RlDecisionRecord>();
            var rng = new Random(episodeSeed * 31);
            var sharedController = new RlTrafficController(network, policy, rng, trajectory);
            var controllers = network.Intersections.ToDictionary(
                i => i.Id,
                ITrafficController (_) => sharedController);

            var collector = new RewardTrackingMetricsCollector();
            var simManager = new SimulationManager(network);
            var result = simManager.Run(
                demand,
                controllers,
                collector,
                new SimulationConfig(episodeSeed, config.DurationTicks));

            var avgWait = result.Metrics.AverageWaitTimeSeconds;
            var totalReward = collector.TickRewards.Sum();

            if (trajectory.Count > 0 && collector.TickRewards.Count > 0)
            {
                var returns = ComputeDiscountedReturns(collector.TickRewards, config.Gamma);
                UpdatePolicy(policy, adam, trajectory, returns, config.EntropyCoef);
            }

            if (episode % evalInterval == 0 || episode == config.Episodes)
            {
                var valWait = EvaluatePolicy(policy, validationScenarios, config.DurationTicks);
                if (valWait < bestWait)
                {
                    bestWait = valWait;
                    bestPolicy = policy.Clone();
                }
            }

            onEpisodeComplete?.Invoke(episode, avgWait, totalReward);
        }

        if (!string.IsNullOrWhiteSpace(config.ModelOutputPath))
        {
            bestPolicy.Save(config.ModelOutputPath);
        }

        return new RlTrainingResult(bestPolicy, initialWait, bestWait, config.Episodes);
    }

    private static List<(IRoadNetwork Network, DemandProfile Demand, int Seed)> BuildValidationScenarios(
        RlTrainingConfig config,
        RoadNetwork? fixedNetwork,
        DemandProfile? fixedDemand)
    {
        const int validationCount = 5;
        var scenarios = new List<(IRoadNetwork, DemandProfile, int)>(validationCount);
        for (var i = 0; i < validationCount; i++)
        {
            var valSeed = config.Seed + 10_000 + i;
            var network = fixedNetwork ?? RoadNetwork.GenerateRandom(numberOfNodes: 8, seed: valSeed);
            var demand = fixedDemand ?? DemandGenerator.GenerateRandom(
                network.Nodes.Values,
                config.DurationTicks,
                valSeed);
            scenarios.Add((network, demand, valSeed));
        }

        return scenarios;
    }

    private static double EvaluatePolicy(
        RlPolicyNetwork policy,
        List<(IRoadNetwork Network, DemandProfile Demand, int Seed)> scenarios,
        int durationTicks)
    {
        var waitSum = 0.0;
        var validCount = 0;

        foreach (var (network, demand, seed) in scenarios)
        {
            var sharedController = new RlTrafficController(network, policy);
            var controllers = network.Intersections.ToDictionary(
                i => i.Id,
                ITrafficController (_) => sharedController);

            var simManager = new SimulationManager(network);
            var result = simManager.Run(
                demand,
                controllers,
                new StandardMetricsCollector(),
                new SimulationConfig(seed, durationTicks));

            if (result.Metrics.TotalVehiclesExited > 0)
            {
                waitSum += result.Metrics.AverageWaitTimeSeconds;
                validCount++;
            }
        }

        return validCount > 0 ? waitSum / validCount : double.PositiveInfinity;
    }

    private static double[] ComputeDiscountedReturns(List<double> rewards, double gamma)
    {
        var returns = new double[rewards.Count];
        var running = 0.0;
        for (var t = rewards.Count - 1; t >= 0; t--)
        {
            running = rewards[t] + (gamma * running);
            returns[t] = running;
        }

        return returns;
    }

    private static void UpdatePolicy(
        RlPolicyNetwork policy,
        AdamOptimizer adam,
        List<RlDecisionRecord> trajectory,
        double[] returns,
        double entropyCoef)
    {
        // Map each decision to its tick's return and normalize advantages.
        var advantages = new double[trajectory.Count];
        var mean = 0.0;
        for (var i = 0; i < trajectory.Count; i++)
        {
            var tickIndex = Math.Clamp(trajectory[i].Tick - 1, 0, returns.Length - 1);
            advantages[i] = returns[tickIndex];
            mean += advantages[i];
        }

        mean /= trajectory.Count;

        var variance = 0.0;
        for (var i = 0; i < advantages.Length; i++)
        {
            var diff = advantages[i] - mean;
            variance += diff * diff;
        }

        var std = Math.Sqrt(variance / trajectory.Count) + 1e-8;
        for (var i = 0; i < advantages.Length; i++)
        {
            advantages[i] = (advantages[i] - mean) / std;
        }

        var gW1 = new double[policy.W1.Length];
        var gB1 = new double[policy.B1.Length];
        var gW2 = new double[policy.W2.Length];
        var gB2 = 0.0;

        for (var d = 0; d < trajectory.Count; d++)
        {
            var rec = trajectory[d];
            var adv = advantages[d];
            var probs = rec.Probabilities;

            // Entropy term: H = -sum_p probs[p] * log(probs[p])
            var entropy = 0.0;
            for (var p = 0; p < probs.Length; p++)
            {
                if (probs[p] > 1e-12)
                {
                    entropy -= probs[p] * Math.Log(probs[p]);
                }
            }

            // Gradient of objective J = adv * log(probs[chosen]) + entropyCoef * H w.r.t. logit_p
            for (var p = 0; p < probs.Length; p++)
            {
                var indicator = p == rec.ChosenIndex ? 1.0 : 0.0;
                var dLogProb = adv * (indicator - probs[p]);
                var logP = Math.Log(Math.Max(probs[p], 1e-12));
                var dEntropy = entropyCoef * (-probs[p] * (logP + entropy));
                var dLogit = dLogProb + dEntropy;

                var features = rec.PhaseFeatures[p];
                var (_, hidden) = policy.Forward(features);

                gB2 += dLogit;
                for (var h = 0; h < RlPolicyNetwork.HiddenSize; h++)
                {
                    gW2[h] += dLogit * hidden[h];
                    var dHidden = dLogit * policy.W2[h] * (1.0 - (hidden[h] * hidden[h]));
                    gB1[h] += dHidden;
                    var rowOffset = h * RlPolicyNetwork.InputSize;
                    for (var f = 0; f < RlPolicyNetwork.InputSize; f++)
                    {
                        gW1[rowOffset + f] += dHidden * features[f];
                    }
                }
            }
        }

        // Average gradients and clip global norm to 1.0 for stability.
        var scale = 1.0 / trajectory.Count;
        var normSq = gB2 * gB2 * scale * scale;
        for (var i = 0; i < gW1.Length; i++)
        {
            gW1[i] *= scale;
            normSq += gW1[i] * gW1[i];
        }

        for (var i = 0; i < gB1.Length; i++)
        {
            gB1[i] *= scale;
            gW2[i] *= scale;
            normSq += (gB1[i] * gB1[i]) + (gW2[i] * gW2[i]);
        }

        gB2 *= scale;
        var norm = Math.Sqrt(normSq);
        if (norm > 1.0)
        {
            var clip = 1.0 / norm;
            for (var i = 0; i < gW1.Length; i++)
            {
                gW1[i] *= clip;
            }

            for (var i = 0; i < gB1.Length; i++)
            {
                gB1[i] *= clip;
                gW2[i] *= clip;
            }

            gB2 *= clip;
        }

        adam.Step(policy, gW1, gB1, gW2, gB2);
    }

    private sealed class RewardTrackingMetricsCollector : IMetricsCollector
    {
        private readonly StandardMetricsCollector _inner = new();
        public List<double> TickRewards { get; } = [];

        public void OnTick(NetworkState state)
        {
            _inner.OnTick(state);

            var totalQueue = 0;
            foreach (var intersection in state.Intersections.Values)
            {
                foreach (var count in intersection.QueueLengths.Values)
                {
                    totalQueue += count;
                }
            }

            var reward = state.Intersections.Count > 0
                ? -(double)totalQueue / state.Intersections.Count
                : 0.0;
            TickRewards.Add(reward);
        }

        public void OnVehicleExited(IVehicle vehicle) => _inner.OnVehicleExited(vehicle);
        public SimulationMetrics Finalize() => _inner.Finalize();
    }

    private sealed class AdamOptimizer
    {
        private const double Beta1 = 0.9;
        private const double Beta2 = 0.999;
        private const double Eps = 1e-8;

        private readonly double _lr;
        private readonly double[] _mW1, _vW1;
        private readonly double[] _mB1, _vB1;
        private readonly double[] _mW2, _vW2;
        private double _mB2, _vB2;
        private int _step;

        public AdamOptimizer(int w1Len, int hiddenLen, double lr)
        {
            _lr = lr;
            _mW1 = new double[w1Len];
            _vW1 = new double[w1Len];
            _mB1 = new double[hiddenLen];
            _vB1 = new double[hiddenLen];
            _mW2 = new double[hiddenLen];
            _vW2 = new double[hiddenLen];
        }

        public void Step(RlPolicyNetwork policy, double[] gW1, double[] gB1, double[] gW2, double gB2)
        {
            _step++;
            var bc1 = 1.0 - Math.Pow(Beta1, _step);
            var bc2 = 1.0 - Math.Pow(Beta2, _step);

            UpdateArray(policy.W1, gW1, _mW1, _vW1, bc1, bc2);
            UpdateArray(policy.B1, gB1, _mB1, _vB1, bc1, bc2);
            UpdateArray(policy.W2, gW2, _mW2, _vW2, bc1, bc2);

            _mB2 = (Beta1 * _mB2) + ((1.0 - Beta1) * gB2);
            _vB2 = (Beta2 * _vB2) + ((1.0 - Beta2) * gB2 * gB2);
            policy.B2 += _lr * (_mB2 / bc1) / (Math.Sqrt(_vB2 / bc2) + Eps);
        }

        private void UpdateArray(
            double[] weights,
            double[] grads,
            double[] m,
            double[] v,
            double bc1,
            double bc2)
        {
            for (var i = 0; i < weights.Length; i++)
            {
                m[i] = (Beta1 * m[i]) + ((1.0 - Beta1) * grads[i]);
                v[i] = (Beta2 * v[i]) + ((1.0 - Beta2) * grads[i] * grads[i]);
                weights[i] += _lr * (m[i] / bc1) / (Math.Sqrt(v[i] / bc2) + Eps);
            }
        }
    }
}
