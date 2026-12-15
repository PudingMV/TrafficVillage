using System.Globalization;
using ScottPlot;

namespace TrafficVillage.Metrics;

public static class ChartExporter
{
    private sealed record CsvMetricRow(
        string Controller,
        double WallTimeMs,
        double ThroughputPerHour,
        double AverageWaitTimeSeconds,
        double P95WaitTimeSeconds,
        int MaxQueueLength,
        double AverageStopCount);

    public static IReadOnlyList<string> GenerateChartsFromCsv(string csvPath, string outputDirectory)
    {
        if (!File.Exists(csvPath))
        {
            throw new FileNotFoundException($"CSV file not found: '{csvPath}'.", csvPath);
        }

        List<CsvMetricRow> rows = ReadCsv(csvPath);
        if (rows.Count == 0)
        {
            throw new InvalidDataException($"CSV file '{csvPath}' contains no data rows.");
        }

        Directory.CreateDirectory(outputDirectory);

        var charts = new (string FileName, string Title, string YLabel, Func<CsvMetricRow, double> Selector)[]
        {
            ("average_wait_time.png", "Average Wait Time by Controller", "Wait Time [s]", r => r.AverageWaitTimeSeconds),
            ("p95_wait_time.png", "P95 Wait Time by Controller", "P95 Wait Time [s]", r => r.P95WaitTimeSeconds),
            ("throughput.png", "Throughput by Controller", "Throughput [veh/h]", r => r.ThroughputPerHour),
            ("max_queue_length.png", "Max Queue Length by Controller", "Max Queue [veh]", r => r.MaxQueueLength),
            ("wall_time.png", "Simulation Wall Time by Controller", "Wall Time [ms]", r => r.WallTimeMs),
            ("average_stop_count.png", "Average Number of Stops by Vehicle", "Stop Count", r => r.AverageStopCount)
        };

        var generatedFiles = new List<string>(charts.Length);

        foreach (var (fileName, title, yLabel, selector) in charts)
        {
            string outputPath = Path.Combine(outputDirectory, fileName);
            SaveBarChart(outputPath, rows, title, yLabel, selector);
            generatedFiles.Add(outputPath);
        }

        return generatedFiles;
    }

    private static List<CsvMetricRow> ReadCsv(string csvPath)
    {
        string[] lines = File.ReadAllLines(csvPath);
        if (lines.Length < 2)
        {
            return [];
        }

        string[] headers = lines[0].Split(',');
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < headers.Length; i++)
        {
            col[headers[i].Trim()] = i;
        }

        int GetCol(string name) => col.TryGetValue(name, out int idx)
            ? idx
            : throw new InvalidDataException($"Missing required column '{name}' in '{csvPath}'.");

        int iController = GetCol("Controller");
        int iWallTime = GetCol("WallTimeMs");
        int iThroughput = GetCol("ThroughputPerHour");
        int iAvgWait = GetCol("AverageWaitTimeSeconds");
        int iP95Wait = GetCol("P95WaitTimeSeconds");
        int iMaxQueue = GetCol("MaxQueueLength");
        int iAvgStops = GetCol("AverageStopCount");

        int maxRequiredIndex = new[]
        {
            iController,
            iWallTime,
            iThroughput,
            iAvgWait,
            iP95Wait,
            iMaxQueue,
            iAvgStops
        }.Max();

        var inv = CultureInfo.InvariantCulture;
        var rows = new List<CsvMetricRow>(lines.Length - 1);

        for (int lineIdx = 1; lineIdx < lines.Length; lineIdx++)
        {
            string line = lines[lineIdx];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string[] parts = line.Split(',');
            if (parts.Length <= maxRequiredIndex)
            {
                throw new InvalidDataException(
                    $"Malformed CSV row at line {lineIdx + 1} in '{csvPath}': " +
                    $"expected at least {maxRequiredIndex + 1} columns, found {parts.Length}.");
            }

            rows.Add(new CsvMetricRow(
                Controller: parts[iController].Trim(),
                WallTimeMs: double.Parse(parts[iWallTime], inv),
                ThroughputPerHour: double.Parse(parts[iThroughput], inv),
                AverageWaitTimeSeconds: double.Parse(parts[iAvgWait], inv),
                P95WaitTimeSeconds: double.Parse(parts[iP95Wait], inv),
                MaxQueueLength: int.Parse(parts[iMaxQueue], inv),
                AverageStopCount: double.Parse(parts[iAvgStops], inv)));
        }

        return rows;
    }

    private static void SaveBarChart(
        string outputPath,
        List<CsvMetricRow> rows,
        string title,
        string yLabel,
        Func<CsvMetricRow, double> selector)
    {
        var grouped = rows
            .GroupBy(r => r.Controller, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                double[] values = g.Select(selector).ToArray();
                double mean = values.Average();
                double stdDev = CalculateSampleStdDev(values, mean);
                return (Controller: g.Key, Mean: mean, StdDev: stdDev);
            })
            .ToList();

        var palette = new ScottPlot.Palettes.Category10();
        var bars = new List<Bar>(grouped.Count);
        var ticks = new List<Tick>(grouped.Count);

        for (int i = 0; i < grouped.Count; i++)
        {
            bars.Add(new Bar
            {
                Position = i,
                Value = grouped[i].Mean,
                Error = grouped[i].StdDev,
                FillColor = palette.GetColor(i)
            });
            ticks.Add(new Tick(i, grouped[i].Controller));
        }

        Plot plot = new();
        plot.Add.Bars(bars);
        plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(ticks.ToArray());
        plot.Axes.Bottom.MajorTickStyle.Length = 0;
        plot.Axes.Margins(bottom: 0);
        plot.Title(title);
        plot.XLabel("Controller");
        plot.YLabel(yLabel);

        plot.SavePng(outputPath, width: 900, height: 550);
    }

    private static double CalculateSampleStdDev(double[] values, double mean)
    {
        if (values.Length <= 1)
        {
            return 0.0;
        }

        double sumOfSquares = values.Sum(v => (v - mean) * (v - mean));
        return Math.Sqrt(sumOfSquares / (values.Length - 1));
    }
}
