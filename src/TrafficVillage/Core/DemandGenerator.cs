using TrafficVillage.Model;

namespace TrafficVillage.Core;

internal static class DemandGenerator
{
    // generates random demand by seed. should be moved somewhere appropriate later
    // todo: refactor
    public static DemandProfile GenerateRandom(IEnumerable<INode> nodes, int seed)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        var entries = nodes
            .Where(n => n.Kind == NodeKind.Entry)
            .Select(n => n.Id)
            .ToList();

        var rng = new Random(seed);
        var pairs = new List<OdPair>();

        foreach (var from in entries)
        {
            foreach (var to in entries)
            {
                if (from != to)
                {
                    pairs.Add(new OdPair(from, to, rng.Next(120, 361)));
                }
            }
        }

        return new DemandProfile(pairs);
    }
}
