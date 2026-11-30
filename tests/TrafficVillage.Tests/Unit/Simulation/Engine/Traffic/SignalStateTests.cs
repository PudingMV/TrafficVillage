using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;
using TrafficVillage.Tests.Fakes;

namespace TrafficVillage.Tests.Unit.Simulation.Engine.Traffic;

public class SignalStateTests
{
    [Fact]
    public void Stub_throws_not_implemented()
    {
        var fake = new FakeFourWay();

        // shortcut: stub throws NotImplementedException, replace with phase transition assertions once implemented
        var act = () => new SignalState([fake.Intersection]);

        act.Should().Throw<NotImplementedException>();
    }
}
