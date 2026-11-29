using FluentAssertions;
using TrafficVillage.Simulation.Engine.RoadNetwork;

namespace TrafficVillage.Tests.Simulation.Engine;

public class RoadNetworkTests
{
    [Fact]
    public void GenerateRandom_creates_requested_number_of_nodes()
    {
        var network = RoadNetwork.GenerateRandom(20, seed: 42);

        network.Nodes.Should().HaveCount(20);
    }
}
