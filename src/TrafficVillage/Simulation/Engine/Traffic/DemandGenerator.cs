using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

public static class DemandGenerator
{
    private const int SecondsPerDay = 86_400;
    private const int MaxUniqueAttempts = 16;
    private const int MaxTotalTrips = 50_000;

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
        int tickDurationSeconds,
        int seed,
        int startSecondOfDay = 0)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        if (durationTicks <= 0 || tickDurationSeconds <= 0)
        {
            return DemandProfile.Empty;
        }

        var nodeIds = nodes.Select(n => n.Id).ToArray();
        if (nodeIds.Length < 2)
        {
            return DemandProfile.Empty;
        }

        var rng = new Random(seed);
        var buckets = new IReadOnlyList<DemandTripRequest>[durationTicks];
        Array.Fill<IReadOnlyList<DemandTripRequest>>(buckets, []);
        var baseRatePerSecond = Math.Min(Math.Sqrt(nodeIds.Length) * 0.25, 25.0);
        var used = new HashSet<(NodeId, NodeId)>();
        var morningCommuters = new Queue<(NodeId From, NodeId To)>();

        var carry = 0.0;
        var generated = 0;

        for (var t = 0; t < durationTicks && generated < MaxTotalTrips; t++)
        {
            var secondOfDay = ((startSecondOfDay + ((t + 0.5) * tickDurationSeconds)) % SecondsPerDay + SecondsPerDay) % SecondsPerDay;
            var hour = (int)(secondOfDay / 3600.0) % 24;
            var frac = (secondOfDay - (hour * 3600.0)) / 3600.0;
            var weight = HourlyWeights[hour] + ((HourlyWeights[(hour + 1) % 24] - HourlyWeights[hour]) * frac);

            carry += baseRatePerSecond * tickDurationSeconds * weight;
            var count = Math.Min((int)carry, MaxTotalTrips - generated);
            carry -= count;

            if (count == 0)
            {
                continue;
            }

            var trips = new DemandTripRequest[count];
            for (var i = 0; i < count; i++)
            {
                var pair = hour is >= 16 and < 19 && morningCommuters.TryDequeue(out var c)
                    ? (From: c.To, To: c.From)
                    : PickPair(nodeIds, rng, used);

                used.Add(pair);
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

    private static (NodeId From, NodeId To) PickPair(NodeId[] nodes, Random rng, HashSet<(NodeId, NodeId)> used)
    {
        (NodeId From, NodeId To) pair = default;
        for (var attempt = 0; attempt < MaxUniqueAttempts; attempt++)
        {
            var fromIdx = rng.Next(nodes.Length);
            var toIdx = rng.Next(nodes.Length - 1);
            if (toIdx >= fromIdx)
            {
                toIdx++;
            }

            pair = (nodes[fromIdx], nodes[toIdx]);
            if (!used.Contains(pair))
            {
                break;
            }
        }

        return pair;
    }
}
