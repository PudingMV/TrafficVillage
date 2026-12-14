using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrafficVillage.Model;

[JsonConverter(typeof(NodeIdJsonConverter))]
public readonly record struct NodeId(string Value)
{
    public override string ToString() => Value;
}

public sealed class NodeIdJsonConverter : JsonConverter<NodeId>
{
    public override NodeId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"Expected string token for NodeId, got {reader.TokenType}.");
        }

        var value = reader.GetString()
            ?? throw new JsonException("NodeId value cannot be null.");

        return new NodeId(value);
    }

    public override void Write(Utf8JsonWriter writer, NodeId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}

public readonly record struct PhaseId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct MovementId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct VehicleId(string Value)
{
    public override string ToString() => Value;
}

/// <summary>
/// Edges don't have an ID - they are identified by source and destination nodes.
/// </summary>
public readonly record struct EdgeId(NodeId SourceNodeId, NodeId DestinationNodeId) { }
