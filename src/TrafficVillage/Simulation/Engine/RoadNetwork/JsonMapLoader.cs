using System.Text.Json;
using System.Text.Json.Serialization;
using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.RoadNetwork;

/// <summary>
/// Loads a road network map from a JSON file.
/// </summary>
public sealed class JsonMapLoader : IMapLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerOptions.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static RoadNetwork Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var json = File.ReadAllText(path);

        RoadNetworkDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RoadNetworkDto>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid map JSON in '{path}'.", ex);
        }

        if (dto is null)
        {
            throw new InvalidDataException($"Map file '{path}' must contain a JSON object.");
        }

        return RoadNetwork.FromDto(dto);
    }

    IRoadNetwork IMapLoader.Load(string path) => Load(path);
}
