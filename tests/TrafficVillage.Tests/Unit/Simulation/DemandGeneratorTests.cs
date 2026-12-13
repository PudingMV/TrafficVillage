using System.Diagnostics;
using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Tests.Simulation;

public sealed class DemandGeneratorTests
{
    [Fact]
    public void GenerateRandom_is_deterministic_for_same_seed()
    {
        var nodes = CreateNodes(12);

        var first = DemandGenerator.GenerateRandom(nodes, durationTicks: 100, tickDurationSeconds: 1, seed: 42);
        var second = DemandGenerator.GenerateRandom(nodes, durationTicks: 100, tickDurationSeconds: 1, seed: 42);

        first.TickRoutes.Should().BeEquivalentTo(second.TickRoutes, options => options.WithStrictOrdering());
    }

    [Fact]
    public void GenerateRandom_follows_daily_curve_evening_peak_above_morning_peak_above_night_low()
    {
        var nodes = CreateNodes(20);

        var nightLow = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 60, tickDurationSeconds: 60, seed: 123, startSecondOfDay: 4 * 3600);
        var morningPeak = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 60, tickDurationSeconds: 60, seed: 123, startSecondOfDay: 7 * 3600);
        var eveningPeak = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 60, tickDurationSeconds: 60, seed: 123, startSecondOfDay: 17 * 3600);

        var nightCount = nightLow.TickRoutes.Sum(t => t.Count);
        var morningCount = morningPeak.TickRoutes.Sum(t => t.Count);
        var eveningCount = eveningPeak.TickRoutes.Sum(t => t.Count);

        eveningCount.Should().BeGreaterThan(morningCount);
        morningCount.Should().BeGreaterThan(nightCount);
        nightCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void GenerateRandom_scales_total_volume_by_simulated_seconds()
    {
        var nodes = CreateNodes(20);
        const int startAtEveningPeak = 17 * 3600;

        var oneSecondTicks = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 2000, tickDurationSeconds: 1, seed: 42, startSecondOfDay: startAtEveningPeak);
        var twoSecondTicks = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 1000, tickDurationSeconds: 2, seed: 42, startSecondOfDay: startAtEveningPeak);

        var count1s = oneSecondTicks.TickRoutes.Sum(t => t.Count);
        var count2s = twoSecondTicks.TickRoutes.Sum(t => t.Count);

        count1s.Should().BeCloseTo(count2s, (uint)(count2s * 0.1));
    }

    [Fact]
    public void GenerateRandom_varies_arrival_counts_across_seeds_and_prefers_entry_nodes()
    {
        var nodes = CreateNodes(20);
        var entryIds = nodes.Where(n => n.Kind == NodeKind.Entry).Select(n => n.Id).ToHashSet();

        var seedA = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 300, tickDurationSeconds: 1, seed: 7, startSecondOfDay: 8 * 3600);
        var seedB = DemandGenerator.GenerateRandom(
            nodes, durationTicks: 300, tickDurationSeconds: 1, seed: 8, startSecondOfDay: 8 * 3600);

        var countsA = seedA.TickRoutes.Select(t => t.Count).ToArray();
        var countsB = seedB.TickRoutes.Select(t => t.Count).ToArray();
        countsA.Should().NotEqual(countsB);

        var allTrips = seedA.TickRoutes.SelectMany(t => t).ToList();
        allTrips.Should().NotBeEmpty();
        allTrips.Should().OnlyContain(t => t.From != t.To);

        var entryToEntryRatio = allTrips.Count(t => entryIds.Contains(t.From) && entryIds.Contains(t.To)) / (double)allTrips.Count;
        entryToEntryRatio.Should().BeGreaterThan(0.6);
    }

    [Theory]
    [InlineData(0, 100, 1)]
    [InlineData(1, 100, 1)]
    [InlineData(5, 0, 1)]
    [InlineData(5, -10, 1)]
    [InlineData(5, 100, 0)]
    [InlineData(5, 100, -2)]
    public void GenerateRandom_returns_empty_for_invalid_inputs(
        int nodeCount,
        int durationTicks,
        int tickDurationSeconds)
    {
        var nodes = CreateNodes(nodeCount);

        var profile = DemandGenerator.GenerateRandom(nodes, durationTicks, tickDurationSeconds, seed: 42);

        profile.Should().Be(DemandProfile.Empty);
    }

    [Fact]
    public void GenerateRandom_scales_fast_for_ten_thousand_nodes()
    {
        var nodes = CreateNodes(10_000);

        var sw = Stopwatch.StartNew();
        var profile = DemandGenerator.GenerateRandom(nodes, durationTicks: 200, tickDurationSeconds: 1, seed: 99);
        sw.Stop();

        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
        profile.TickRoutes.Should().HaveCount(200);
        profile.TickRoutes.SelectMany(t => t).Should().NotBeEmpty();
    }

    private static List<INode> CreateNodes(int count)
    {
        var nodes = new List<INode>(count);
        for (var i = 0; i < count; i++)
        {
            var kind = i % 2 == 0 ? NodeKind.Entry : NodeKind.Intersection;
            nodes.Add(new StubNode(new NodeId($"N{i}"), kind));
        }

        return nodes;
    }

    private sealed class StubNode(NodeId id, NodeKind kind) : INode
    {
        public NodeId Id { get; } = id;
        public NodeKind Kind { get; } = kind;
        public IReadOnlyList<Edge> OutgoingEdges { get; } = [];
        public IReadOnlyList<NodeId> ArmOrder { get; } = [];
    }
}
