using TrafficVillage.Model;

namespace TrafficVillage.Metrics;

public sealed class StandardMetricsCollector : IMetricsCollector
{
    private sealed class VehicleTracker
    {
        public int LastWaitTicks { get; set; }
        public bool WasWaiting { get; set; }
        public int StopCount { get; set; }
    }
    private readonly double _tickDurationSeconds;
    private readonly List<int> _exitedStopCounts = [];
    private readonly List<int> _exitedWaitTicks = [];
    private readonly Dictionary<VehicleId, VehicleTracker> _trackers = [];

    private int _maxQueueLength;
    private double _lastTimeSeconds;

    public StandardMetricsCollector(double tickDurationSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tickDurationSeconds);
        _tickDurationSeconds = tickDurationSeconds;
    }

    public void OnTick(NetworkState state)
    {
        _lastTimeSeconds = state.CurrentTimeSeconds;

        foreach (var intersection in state.Intersections.Values)
        {
            if (intersection.QueueLengths.Count > 0)
            {
                int maxInIntersection = intersection.QueueLengths.Values.Max();
                if (maxInIntersection > _maxQueueLength)
                    _maxQueueLength = maxInIntersection;
            }
        }

        foreach (var vehicle in state.Vehicles)
        {
            if (!_trackers.TryGetValue(vehicle.Id, out var tracker))
            {
                tracker = new VehicleTracker();
                _trackers[vehicle.Id] = tracker;
            }

            bool isWaitingNow = vehicle.WaitTime > tracker.LastWaitTicks;
            if (isWaitingNow && !tracker.WasWaiting)
            {
                tracker.StopCount++;
            }

            tracker.LastWaitTicks = vehicle.WaitTime;
            tracker.WasWaiting = isWaitingNow;
        }
    }

    public void OnVehicleExited(IVehicle vehicle)
    {
        _exitedWaitTicks.Add(vehicle.WaitTime);

        int stopCount;
        if (_trackers.Remove(vehicle.Id, out var tracker))
        {
            stopCount = tracker.StopCount;
        }
        else
        {
            stopCount = 0;
        }
        _exitedStopCounts.Add(stopCount);
    }

    public SimulationMetrics Finalize()
    {
        int exitedCount = _exitedWaitTicks.Count;
        int stillInNetwork = _trackers.Count;
        double simulatedHours = _lastTimeSeconds / 3600.0;

        double avgWaitSeconds, p95WaitSeconds, avgStops, throughput;

        if (exitedCount > 0)
        {
            avgWaitSeconds = _exitedWaitTicks.Average() * _tickDurationSeconds;
            p95WaitSeconds = CalculatePercentile(_exitedWaitTicks, 0.95) * _tickDurationSeconds;
            avgStops = _exitedStopCounts.Average();
        }
        else
        {
            avgWaitSeconds = 0.0;
            p95WaitSeconds = 0.0;
            avgStops = 0.0;
        }

        if (simulatedHours > 0)
            throughput = exitedCount / simulatedHours;
        else
            throughput = 0.0;

        return new SimulationMetrics(
            AverageWaitTimeSeconds: avgWaitSeconds,
            P95WaitTimeSeconds: p95WaitSeconds,
            MaxQueueLength: _maxQueueLength,
            TotalVehiclesExited: exitedCount,
            VehiclesStillInNetwork: stillInNetwork,
            ThroughputPerHour: throughput,
            AverageStopCount: avgStops
        );
    }

    private static double CalculatePercentile(List<int> values, double percentile)
    {
        var sorted = values.OrderBy(v => v).ToList();
        int index = (int)Math.Ceiling(percentile * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }
}
