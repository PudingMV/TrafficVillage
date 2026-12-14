using System.Text.Json;
using TrafficVillage.Model;

namespace TrafficVillage.Simulation.Engine.Traffic;

/// <summary>
/// Loads demand profile from JSON file.
///
/// No Demand DTO used since DemandProfile is already a static, public record.
/// </summary>
public sealed class JsonDemandLoader : IDemandLoader
{
    /// <summary>
    /// Loads demand profile from JSON file.
    /// </summary>
    public DemandProfile Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);


        // SECTION: load
        var json = File.ReadAllText(path);

        DemandProfile? profile;
        try
        {
            profile = JsonSerializer.Deserialize<DemandProfile>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid demand JSON in '{path}'.", ex);
        }

        if (profile?.TickRoutes is null)
        {
            throw new InvalidDataException($"Demand file '{path}' must contain a non-null 'tickRoutes' array.");
        }

        // SECTION: validate
        for (var tickIndex = 0; tickIndex < profile.TickRoutes.Count; tickIndex++)
        {
            var tick = profile.TickRoutes[tickIndex]
                ?? throw new InvalidDataException($"Tick {tickIndex + 1} in '{path}' must not be null.");

            for (var tripIndex = 0; tripIndex < tick.Count; tripIndex++)
            {
                var trip = tick[tripIndex]
                    ?? throw new InvalidDataException($"Trip {tripIndex} at tick {tickIndex + 1} in '{path}' must not be null.");

                if (string.IsNullOrWhiteSpace(trip.From.Value) || string.IsNullOrWhiteSpace(trip.To.Value))
                {
                    throw new InvalidDataException(
                        $"Trip {tripIndex} at tick {tickIndex + 1} in '{path}' must have non-empty 'from' and 'to' node IDs.");
                }

                if (trip.From == trip.To)
                {
                    throw new InvalidDataException(
                        $"Trip {tripIndex} at tick {tickIndex + 1} in '{path}' cannot have the same 'from' and 'to' node ID ('{trip.From}').");
                }
            }
        }

        return profile;
    }

    public static void Save(string path, DemandProfile profile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(profile);

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(profile, JsonSerializerOptions.Web) + "\n";
        File.WriteAllText(path, json);
    }
}
