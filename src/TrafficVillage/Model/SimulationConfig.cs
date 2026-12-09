namespace TrafficVillage.Model;

public sealed record SimulationConfig(
    int Seed,
    int TickDurationSeconds,
    int DurationTicks);
