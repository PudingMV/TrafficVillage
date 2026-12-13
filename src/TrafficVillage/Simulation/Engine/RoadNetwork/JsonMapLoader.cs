using System.Text.Json;
using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.RoadNetwork;

/// <summary>
/// Loads and saves road network maps from/to JSON files.
/// </summary>
public sealed class JsonMapLoader : IMapLoader
{
    public static RoadNetwork Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var json = File.ReadAllText(path);

        RoadNetworkDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RoadNetworkDto>(json, JsonSerializerOptions.Web);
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

    public static void Save(string path, RoadNetwork network)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(network);

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(network.ToDto(), JsonSerializerOptions.Web) + "\n";
        File.WriteAllText(path, json);
    }

    IRoadNetwork IMapLoader.Load(string path) => Load(path);
}
