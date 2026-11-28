using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Simulation;

/// <summary>
/// Central tick-loop orchestrator.
/// </summary>
public sealed class SimulationManager : ISimulationManager
{
    private readonly IRoadNetwork? _network;
    private readonly IRoutePlanner? _routes;

    public SimulationManager()
    {
    }

    public SimulationManager(IRoadNetwork network, IRoutePlanner routes)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(routes);
        _network = network;
        _routes = routes;
    }

    public SimulationResult Run(
        DemandProfile demand,
        IReadOnlyDictionary<NodeId, ITrafficController> controllers,
        IMetricsCollector metrics,
        SimulationConfig config)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(controllers);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(config.TickDurationSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(config.DurationSeconds);

        var tickCount = (int)(config.DurationSeconds / config.TickDurationSeconds);

        if (_network is null || _routes is null)
        {
            for (var tick = 0; tick < tickCount; tick++)
            {
                var currentTime = (tick + 1) * config.TickDurationSeconds;
                var state = new NetworkState(
                    currentTime,
                    [],
                    new Dictionary<NodeId, IntersectionState>());

                metrics.OnTick(state);
            }

            return new SimulationResult(
                metrics.Finalize(),
                config.DurationSeconds,
                config.Seed);
        }

        var traffic = new TrafficSimulation(_network, _routes, config.Seed);

        for (var tick = 0; tick < tickCount; tick++)
        {
            var currentTime = (tick + 1) * config.TickDurationSeconds;

            traffic.Spawn(demand, config.TickDurationSeconds);

            var preDecisionSnapshot = traffic.BuildSnapshot(currentTime);
            foreach (var intersection in _network.Intersections)
            {
                if (controllers.TryGetValue(intersection.Id, out var controller))
                {
                    // shortcut: ControllerRequest uses EdgeId instead of PhaseId, wire phase switching once Model updates it
                    _ = controller.Decide(preDecisionSnapshot, intersection.Id);
                }
            }

            traffic.Signals.Advance(config.TickDurationSeconds);

            foreach (var exited in traffic.Step())
            {
                metrics.OnVehicleExited(exited);
            }

            metrics.OnTick(traffic.BuildSnapshot(currentTime));
        }

        return new SimulationResult(
            metrics.Finalize(),
            config.DurationSeconds,
            config.Seed);
    }
}
