using FluentAssertions;
using TrafficVillage.Metrics;
using TrafficVillage.Model;

namespace TrafficVillage.Tests.Metrics;

public sealed class ExperimentRunnerTests
{
    [Fact]
    public void Constructor_ShouldThrow_WhenRunSimulationIsNull()
    {
        var act = () => new ExperimentRunner(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Run_ShouldExecuteAllControllerAndSeedCombinations()
    {
        var recordedCalls = new List<(string Controller, SimulationConfig Config)>();

        var runner = new ExperimentRunner((controller, config) =>
        {
            recordedCalls.Add((controller, config));
            return CreateDummyResult(config.Seed, (long)config.DurationTicks * config.TickDurationSeconds);
        });

        var plan = new ExperimentPlan(
            Controllers: ["noop", "simpletimer"],
            Seeds: [10, 20, 30],
            DurationTicks: 600,
            TickDurationSeconds: 2);

        var results = runner.Run(plan);

        results.Should().HaveCount(6);
        recordedCalls.Should().HaveCount(6);

        recordedCalls.Select(c => (c.Controller, c.Config.Seed)).Should().Equal(
            ("noop", 10),
            ("noop", 20),
            ("noop", 30),
            ("simpletimer", 10),
            ("simpletimer", 20),
            ("simpletimer", 30));

        recordedCalls.Should().OnlyContain(c =>
            c.Config.DurationTicks == 600 &&
            c.Config.TickDurationSeconds == 2);

        results.Should().OnlyContain(r => r.WallTime >= TimeSpan.Zero);
    }

    [Fact]
    public void ExportToCsv_ShouldWriteHeaderAndInvariantCultureRows()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tv_test_{Guid.NewGuid():N}");
        var csvPath = Path.Combine(tempDir, "nested", "experiment.csv");

        try
        {
            var metrics = new SimulationMetrics(
                AverageWaitTimeSeconds: 12.345,
                P95WaitTimeSeconds: 30.5,
                MaxQueueLength: 7,
                TotalVehiclesExited: 100,
                ThroughputPerHour: 200.25,
                AverageStopCount: 1.5,
                VehiclesStillInNetwork: 4);

            var runResults = new[]
            {
                new ExperimentRunResult(
                    ControllerName: "simpletimer",
                    Result: new SimulationResult(
                        Seed: 42,
                        DurationSeconds: 1800,
                        Metrics: metrics),
                    WallTime: TimeSpan.FromMilliseconds(15.4))
            };

            ExperimentRunner.ExportToCsv(csvPath, runResults);

            File.Exists(csvPath).Should().BeTrue();
            var lines = File.ReadAllLines(csvPath);

            lines.Should().HaveCount(2);
            lines[0].Should().Be(
                "Controller,Seed,DurationSeconds,TickDurationSeconds,WallTimeMs," +
                "TotalVehiclesExited,VehiclesStillInNetwork,ThroughputPerHour," +
                "AverageWaitTimeSeconds,P95WaitTimeSeconds,MaxQueueLength,AverageStopCount");

            lines[1].Should().Be("simpletimer,42,1800.00,1,15.4,100,4,200.25,12.35,30.50,7,1.50");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void ExportToCsv_ShouldAppendRowsWithoutDuplicatingHeader_WhenAppendIsTrue()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tv_test_{Guid.NewGuid():N}");
        var csvPath = Path.Combine(tempDir, "single_runs.csv");

        try
        {
            var firstRun = new ExperimentRunResult(
                ControllerName: "noop",
                Result: CreateDummyResult(seed: 1, durationSeconds: 100),
                WallTime: TimeSpan.FromMilliseconds(10.0),
                TickDurationSeconds: 1);

            var secondRun = new ExperimentRunResult(
                ControllerName: "simpletimer",
                Result: CreateDummyResult(seed: 2, durationSeconds: 200),
                WallTime: TimeSpan.FromMilliseconds(25.5),
                TickDurationSeconds: 2);

            ExperimentRunner.ExportToCsv(csvPath, [firstRun], append: true);
            ExperimentRunner.ExportToCsv(csvPath, [secondRun], append: true);

            var lines = File.ReadAllLines(csvPath);

            lines.Should().HaveCount(3);
            lines[0].Should().Be(
                "Controller,Seed,DurationSeconds,TickDurationSeconds,WallTimeMs," +
                "TotalVehiclesExited,VehiclesStillInNetwork,ThroughputPerHour," +
                "AverageWaitTimeSeconds,P95WaitTimeSeconds,MaxQueueLength,AverageStopCount");
            lines[1].Should().Be("noop,1,100.00,1,10.0,0,0,0.00,0.00,0.00,0,0.00");
            lines[2].Should().Be("simpletimer,2,200.00,2,25.5,0,0,0.00,0.00,0.00,0,0.00");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static SimulationResult CreateDummyResult(int seed, long durationSeconds) =>
        new(
            Seed: seed,
            DurationSeconds: durationSeconds,
            Metrics: new SimulationMetrics(0, 0, 0, 0, 0, 0, 0));
}
