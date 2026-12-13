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

        ValidateDemand(demand);

        var traffic = new TrafficSimulation(_network, _routes, config.TickDurationSeconds);

        for (var i = 0; i < config.DurationTicks; i++)
        {
            var preDecisionSnapshot = traffic.BeginTick(demand);
            foreach (var intersection in _network.Intersections)
            {
                if (controllers.TryGetValue(intersection.Id, out var controller))
                {
                    var request = controller.Decide(preDecisionSnapshot, intersection.Id);
                    traffic.RequestPhase(intersection.Id, request.DesiredPhase);
                }
            }

            foreach (var exited in traffic.EndTick())
            {
                metrics.OnVehicleExited(exited);
            }

            metrics.OnTick(traffic.BuildSnapshot());
        }

        return new SimulationResult(
            metrics.Finalize(),
            (long)config.DurationTicks * config.TickDurationSeconds,
            config.Seed);
    }

    private void ValidateDemand(DemandProfile demand)
    {
        foreach (var tickTrips in demand.TickRoutes)
        {
            foreach (var trip in tickTrips)
            {
                if (_network.GetNodeById(trip.From) is null)
                {
                    throw new ArgumentException($"Unknown origin node '{trip.From.Value}'.", nameof(demand));
                }

                if (_network.GetNodeById(trip.To) is null)
                {
                    throw new ArgumentException($"Unknown destination node '{trip.To.Value}'.", nameof(demand));
                }
            }
        }
    }
}
