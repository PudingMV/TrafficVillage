using FluentAssertions;
using TrafficVillage.Metrics;
using Xunit;

namespace TrafficVillage.Tests.Metrics;

public sealed class ChartExporterTests
{
    private const string ValidHeader =
        "Controller,Seed,DurationSeconds,WallTimeMs,TotalVehiclesExited," +
        "VehiclesStillInNetwork,ThroughputPerHour,AverageWaitTimeSeconds," +
        "P95WaitTimeSeconds,MaxQueueLength,AverageStopCount";

    [Fact]
    public void GenerateChartsFromCsv_ShouldCreateSixValidPngFiles_WhenCsvIsValid()
    {
        var tempDir = CreateTempDir();
        var csvPath = Path.Combine(tempDir, "experiment.csv");
        var chartsDir = Path.Combine(tempDir, "charts");

        try
        {
            File.WriteAllLines(csvPath,
            [
                ValidHeader,
                "noop,1,600.00,12.5,120,5,720.00,15.20,30.00,8,1.50",
                "noop,2,600.00,14.1,115,6,690.00,17.80,34.50,10,1.70",
                "simpletimer,1,600.00,18.0,150,2,900.00,8.40,16.20,4,0.90",
                "simpletimer,2,600.00,19.2,148,3,888.00,9.10,18.00,5,1.00"
            ]);

            var generatedFiles = ChartExporter.GenerateChartsFromCsv(csvPath, chartsDir);

            generatedFiles.Should().HaveCount(6);

            byte[] pngSignature = [0x89, 0x50, 0x4E, 0x47];
            foreach (string filePath in generatedFiles)
            {
                File.Exists(filePath).Should().BeTrue();
                byte[] bytes = File.ReadAllBytes(filePath);
                bytes.Length.Should().BeGreaterThan(pngSignature.Length);
                bytes.Take(4).Should().Equal(pngSignature);
            }
        }
        finally
        {
            DeleteIfExists(tempDir);
        }
    }

    [Fact]
    public void GenerateChartsFromCsv_ShouldWork_WhenEachControllerHasSingleRun()
    {
        var tempDir = CreateTempDir();
        var csvPath = Path.Combine(tempDir, "single.csv");
        var chartsDir = Path.Combine(tempDir, "charts");

        try
        {
            File.WriteAllLines(csvPath,
            [
                ValidHeader,
                "noop,1,600.00,10.0,100,4,600.00,12.00,25.00,6,1.20"
            ]);

            var generatedFiles = ChartExporter.GenerateChartsFromCsv(csvPath, chartsDir);

            generatedFiles.Should().HaveCount(6);
            generatedFiles.Should().OnlyContain(path => File.Exists(path));
        }
        finally
        {
            DeleteIfExists(tempDir);
        }
    }

    [Fact]
    public void GenerateChartsFromCsv_ShouldThrowFileNotFoundException_WhenCsvDoesNotExist()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.csv");

        Action act = () => ChartExporter.GenerateChartsFromCsv(missingPath, Path.GetTempPath());

        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void GenerateChartsFromCsv_ShouldThrowInvalidDataException_WhenRequiredColumnIsMissing()
    {
        var tempDir = CreateTempDir();
        var csvPath = Path.Combine(tempDir, "invalid.csv");
        var chartsDir = Path.Combine(tempDir, "charts");

        try
        {
            File.WriteAllLines(csvPath,
            [
                "Controller,Seed,DurationSeconds",
                "noop,1,600.00"
            ]);

            Action act = () => ChartExporter.GenerateChartsFromCsv(csvPath, chartsDir);

            act.Should().Throw<InvalidDataException>()
                .WithMessage("*WallTimeMs*");
        }
        finally
        {
            DeleteIfExists(tempDir);
        }
    }

    [Fact]
    public void GenerateChartsFromCsv_ShouldThrowInvalidDataException_WhenRowIsTruncated()
    {
        var tempDir = CreateTempDir();
        var csvPath = Path.Combine(tempDir, "truncated.csv");
        var chartsDir = Path.Combine(tempDir, "charts");

        try
        {
            File.WriteAllLines(csvPath,
            [
                ValidHeader,
                "noop,1,600.00"
            ]);

            Action act = () => ChartExporter.GenerateChartsFromCsv(csvPath, chartsDir);

            act.Should().Throw<InvalidDataException>()
                .WithMessage("*line 2*");
        }
        finally
        {
            DeleteIfExists(tempDir);
        }
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tv_charts_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteIfExists(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
