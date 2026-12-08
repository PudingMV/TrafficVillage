using TrafficVillage.Model;
using TrafficVillage.Simulation.Engine.RoadNetwork;
using TrafficVillage.Simulation.Engine.Traffic;

namespace TrafficVillage.Simulation;

/// <summary>
/// Central tick-loop orchestrator.
/// </summary>
public sealed class SimulationManager : ISimulationManager
{
    private readonly IRoadNetwork _network;
    private readonly IRoutePlanner _routes;

    public IRoadNetwork Network => _network;

    public SimulationManager()
        : this(RoadNetwork.FromNodes([]))
    {
    }

    public SimulationManager(IRoadNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        _network = network;
        _routes = new RoutePlanner(network);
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
        ArgumentOutOfRangeException.ThrowIfNegative(config.DurationTicks);

        var traffic = new TrafficSimulation(_network, _routes, config.Seed);

        for (var tick = 1; tick <= config.DurationTicks; tick++)
        {
            traffic.Spawn(demand, config.TickDurationSeconds);

            var preDecisionSnapshot = traffic.BuildSnapshot(tick);
            foreach (var intersection in _network.Intersections)
            {
                if (controllers.TryGetValue(intersection.Id, out var controller))
                {
                    var request = controller.Decide(preDecisionSnapshot, intersection.Id);
                    traffic.Signals.RequestPhase(intersection.Id, request.DesiredPhase);
                }
            }

            traffic.Signals.Advance();

            foreach (var exited in traffic.Step())
            {
                metrics.OnVehicleExited(exited);
            }

            metrics.OnTick(traffic.BuildSnapshot(tick));
        }

        return new SimulationResult(
            metrics.Finalize(),
            config.DurationTicks * config.TickDurationSeconds,
            config.Seed);
    }
}
