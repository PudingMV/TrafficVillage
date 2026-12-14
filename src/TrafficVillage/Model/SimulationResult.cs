namespace TrafficVillage.Model;

public sealed record SimulationResult(
    SimulationMetrics Metrics,
    long DurationSeconds,
    int Seed);
