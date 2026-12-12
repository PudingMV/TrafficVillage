using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Tests.Simulation;

public sealed class JsonDemandLoaderTests : IDisposable
{
    private readonly List<string> _tempFiles = [];
    private readonly JsonDemandLoader _loader = new();

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    [Fact]
    public void Load_valid_json_parses_empty_ticks_case_insensitive_and_allows_duplicates()
    {
        var path = WriteTempFile("""
            {
              "TickRoutes": [
                [
                  { "FROM": "N1", "to": "N2" },
                  { "from": "N1", "To": "N2" }
                ],
                [],
                [
                  { "from": "N2", "to": "N1" }
                ]
              ]
            }
            """);

        var profile = _loader.Load(path);

        profile.TickRoutes.Should().HaveCount(3);
        profile.GetTripsAt(1).Should().Equal(
            new DemandTripRequest(new NodeId("N1"), new NodeId("N2")),
            new DemandTripRequest(new NodeId("N1"), new NodeId("N2")));
        profile.GetTripsAt(2).Should().BeEmpty();
        profile.GetTripsAt(3).Should().Equal(
            new DemandTripRequest(new NodeId("N2"), new NodeId("N1")));
    }

    [Fact]
    public void Load_missing_file_throws_FileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing-demand-{Guid.NewGuid():N}.json");

        var act = () => _loader.Load(missingPath);

        act.Should().Throw<FileNotFoundException>();
    }

    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("{}")]
    [InlineData("""{ "tickRoutes": null }""")]
    [InlineData("""{ "tickRoutes": [ null ] }""")]
    [InlineData("""{ "tickRoutes": [ [ null ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "from": "", "to": "N2" } ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "from": "N1", "to": "   " } ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "from": "N1", "to": "N1" } ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "from": 123, "to": "N2" } ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "from": null, "to": "N2" } ] ] }""")]
    [InlineData("""{ "tickRoutes": [ [ { "to": "N2" } ] ] }""")]
    public void Load_invalid_content_throws_InvalidDataException(string json)
    {
        var path = WriteTempFile(json);

        var act = () => _loader.Load(path);

        act.Should().Throw<InvalidDataException>();
    }

    private string WriteTempFile(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }
}
