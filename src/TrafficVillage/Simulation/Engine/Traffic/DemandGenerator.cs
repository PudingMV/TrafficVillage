using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

public static class DemandGenerator
{
    private const int SecondsPerDay = 86_400;
    private const int DefaultStartSecondOfDay = 7 * 3600;
    private const int MaxTotalTrips = 50_000;
    private const double EntryPairProbability = 0.8;

    // 24-hour normalized traffic index curve (00:00..23:00).
    private static readonly double[] HourlyWeights =
    [
        0.15, 0.13, 0.12, 0.10, 0.08, 0.12, // 00:00–05:00 night low
        0.35, 0.78, 0.82,                   // 06:00–08:00 morning ramp & peak
        0.68, 0.70, 0.76, 0.84, 0.85,       // 09:00–13:00 late morning & midday bump
        0.78, 0.72, 0.88, 1.00, 0.92,       // 14:00–18:00 afternoon dip & evening peak
        0.70, 0.50, 0.36, 0.25, 0.18        // 19:00–23:00 evening wind-down
    ];

    public static DemandProfile GenerateRandom(
        IEnumerable<INode> nodes,
        int durationTicks,
        int seed,
        int startSecondOfDay = DefaultStartSecondOfDay,
        double demandScale = 1.0)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (demandScale <= 0 || double.IsNaN(demandScale) || double.IsInfinity(demandScale))
        {
            throw new ArgumentOutOfRangeException(nameof(demandScale), "Demand scale must be a positive finite number.");
        }

        if (durationTicks <= 0)
        {
            return DemandProfile.Empty;
        }

        // Sort for determinism independent of caller collection order.
        var sortedNodes = nodes.OrderBy(n => n.Id.Value, StringComparer.Ordinal).ToArray();
        if (sortedNodes.Length < 2)
        {
            return DemandProfile.Empty;
        }

        var allNodeIds = sortedNodes.Select(n => n.Id).ToArray();
        var entryNodeIds = sortedNodes.Where(n => n.Kind == NodeKind.Entry).Select(n => n.Id).ToArray();

        var rng = new Random(seed);
        var buckets = new IReadOnlyList<DemandTripRequest>[durationTicks];
        Array.Fill<IReadOnlyList<DemandTripRequest>>(buckets, []);
        var baseRatePerSecond = Math.Min(Math.Sqrt(allNodeIds.Length) * 0.25, 25.0);
        var morningCommuters = new Queue<(NodeId From, NodeId To)>();

        var generated = 0;

        for (var t = 0; t < durationTicks && generated < MaxTotalTrips; t++)
        {
            var secondOfDay = ((startSecondOfDay + t + 0.5) % SecondsPerDay + SecondsPerDay) % SecondsPerDay;
            var hour = (int)(secondOfDay / 3600.0) % 24;
            var frac = (secondOfDay - (hour * 3600.0)) / 3600.0;
            var weight = HourlyWeights[hour] + ((HourlyWeights[(hour + 1) % 24] - HourlyWeights[hour]) * frac);

            var lambda = baseRatePerSecond * weight * demandScale;
            var count = Math.Min(SamplePoisson(lambda, rng), MaxTotalTrips - generated);

            if (count == 0)
            {
                continue;
            }

            var trips = new DemandTripRequest[count];
            for (var i = 0; i < count; i++)
            {
                var pair = hour is >= 16 and < 19 && morningCommuters.TryDequeue(out var c)
                    ? (From: c.To, To: c.From)
                    : PickPair(allNodeIds, entryNodeIds, rng);

                if (hour is >= 6 and < 10)
                {
                    morningCommuters.Enqueue(pair);
                }

                trips[i] = new DemandTripRequest(pair.From, pair.To);
                generated++;
            }

            buckets[t] = trips;
        }

        return new DemandProfile(buckets);
    }

    private static int SamplePoisson(double lambda, Random rng)
    {
        if (lambda <= 0)
        {
            return 0;
        }

        if (lambda <= 30.0)
        {
            var limit = Math.Exp(-lambda);
            var product = 1.0;
            var k = 0;
            do
            {
                k++;
                product *= rng.NextDouble();
            } while (product > limit);

            return k - 1;
        }

        var u1 = Math.Max(rng.NextDouble(), double.Epsilon);
        var u2 = rng.NextDouble();
        var z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return Math.Max(0, (int)Math.Round(lambda + (Math.Sqrt(lambda) * z)));
    }

    private static (NodeId From, NodeId To) PickPair(NodeId[] allNodes, NodeId[] entryNodes, Random rng)
    {
        var pool = entryNodes.Length >= 2 && rng.NextDouble() < EntryPairProbability
            ? entryNodes
            : allNodes;

        var fromIdx = rng.Next(pool.Length);
        var toIdx = rng.Next(pool.Length - 1);
        if (toIdx >= fromIdx)
        {
            toIdx++;
        }

        return (pool[fromIdx], pool[toIdx]);
    }
}
