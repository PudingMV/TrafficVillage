namespace TrafficVillage.Model;

public interface ISimulationManager
{
    IRoadNetwork Network { get; }

    SimulationResult Run(
        DemandProfile demand,
        IReadOnlyDictionary<NodeId, ITrafficController> controllers,
        IMetricsCollector metrics,
        SimulationConfig config);
}
