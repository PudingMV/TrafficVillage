using FluentAssertions;
using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;

namespace TrafficVillage.Tests.Simulation.Engine;

public sealed class JsonMapLoaderTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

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
    public void Load_valid_json_parses_case_insensitive_keys_enums_and_optional_arm_order()
    {
        var path = WriteTempFile("""
            {
              "Nodes": [
                { "ID": "W", "Kind": "entry" },
                { "id": "E", "kind": "ENTRY" },
                { "id": "C", "kind": "Intersection", "armOrder": ["W", "E"] }
              ],
              "Edges": [
                { "From": "W", "to": "C", "length": 10 },
                { "from": "C", "To": "W", "Length": 10 },
                { "from": "E", "to": "C", "length": 12 },
                { "from": "C", "to": "E", "length": 12 }
              ]
            }
            """);

        IMapLoader interfaceLoader = new JsonMapLoader();
        var network = interfaceLoader.Load(path);

        network.GetNodeById(new NodeId("W"))!.Kind.Should().Be(NodeKind.Entry);
        network.GetNodeById(new NodeId("C"))!.ArmOrder.Should().Equal(new NodeId("W"), new NodeId("E"));
        network.GetEdgeByRelatedNodeIds(new NodeId("E"), new NodeId("C"))!.Length.Should().Be(12);
        network.Intersections.Should().ContainSingle(i => i.Id == new NodeId("C"));
    }

    [Fact]
    public void Load_null_path_throws_ArgumentNullException()
    {
        var act = () => JsonMapLoader.Load(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Load_missing_file_throws_FileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing-map-{Guid.NewGuid():N}.json");

        var act = () => JsonMapLoader.Load(missingPath);

        act.Should().Throw<FileNotFoundException>();
    }

    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "nodes": [], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": null }""")]
    [InlineData("""{ "nodes": [null], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": " ", "kind": "Entry" }], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "UnknownKind" }], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": 0 }], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }, { "id": "A", "kind": "Entry" }], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Intersection", "armOrder": [""] }], "edges": [] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [null] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [{ "from": "", "to": "A", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [{ "from": "A", "to": " ", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [{ "from": "A", "to": "A", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }, { "id": "B", "kind": "Entry" }], "edges": [{ "from": "A", "to": "B", "length": 0 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [{ "from": "X", "to": "A", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }], "edges": [{ "from": "A", "to": "X", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }, { "id": "B", "kind": "Entry" }], "edges": [{ "from": "A", "to": "B", "length": 5 }, { "from": "A", "to": "B", "length": 6 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "A", "kind": "Entry" }, { "id": "C", "kind": "Intersection", "armOrder": ["B"] }], "edges": [{ "from": "A", "to": "C", "length": 5 }] }""")]
    [InlineData("""{ "nodes": [{ "id": "C", "kind": "Intersection" }], "edges": [] }""")]
    public void Load_invalid_content_throws_InvalidDataException(string json)
    {
        var path = WriteTempFile(json);

        var act = () => JsonMapLoader.Load(path);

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
