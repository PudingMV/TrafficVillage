using System.Text.Json;

namespace TrafficVillage.Simulation.Controllers.Rl;

/// <summary>
/// Compact 2-layer MLP (InputSize -> HiddenSize with tanh -> 1 scalar logit)
/// shared across all intersections and phases so one policy works on any village layout.
/// </summary>
public sealed class RlPolicyNetwork
{
    public const int InputSize = 8;
    public const int HiddenSize = 16;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public double[] W1 { get; }
    public double[] B1 { get; }
    public double[] W2 { get; }
    public double B2 { get; set; }

    public RlPolicyNetwork(double[] w1, double[] b1, double[] w2, double b2)
    {
        ArgumentNullException.ThrowIfNull(w1);
        ArgumentNullException.ThrowIfNull(b1);
        ArgumentNullException.ThrowIfNull(w2);

        if (w1.Length != HiddenSize * InputSize)
        {
            throw new ArgumentException($"W1 must have length {HiddenSize * InputSize}.", nameof(w1));
        }

        if (b1.Length != HiddenSize)
        {
            throw new ArgumentException($"B1 must have length {HiddenSize}.", nameof(b1));
        }

        if (w2.Length != HiddenSize)
        {
            throw new ArgumentException($"W2 must have length {HiddenSize}.", nameof(w2));
        }

        W1 = w1;
        B1 = b1;
        W2 = w2;
        B2 = b2;
    }

    public static RlPolicyNetwork CreateRandom(int seed = 42)
    {
        var rng = new Random(seed);
        var w1 = new double[HiddenSize * InputSize];
        var b1 = new double[HiddenSize];
        var w2 = new double[HiddenSize];

        var scale1 = Math.Sqrt(2.0 / (InputSize + HiddenSize));
        for (var i = 0; i < w1.Length; i++)
        {
            w1[i] = ((rng.NextDouble() * 2.0) - 1.0) * scale1;
        }

        var scale2 = Math.Sqrt(2.0 / (HiddenSize + 1));
        for (var i = 0; i < w2.Length; i++)
        {
            w2[i] = ((rng.NextDouble() * 2.0) - 1.0) * scale2;
        }

        return new RlPolicyNetwork(w1, b1, w2, 0.0);
    }

    public double Score(double[] features)
    {
        var (logit, _) = Forward(features);
        return logit;
    }

    public (double Logit, double[] Hidden) Forward(double[] features)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.Length != InputSize)
        {
            throw new ArgumentException($"Expected {InputSize} features, got {features.Length}.", nameof(features));
        }

        var hidden = new double[HiddenSize];
        var logit = B2;

        for (var h = 0; h < HiddenSize; h++)
        {
            var sum = B1[h];
            var rowOffset = h * InputSize;
            for (var i = 0; i < InputSize; i++)
            {
                sum += W1[rowOffset + i] * features[i];
            }

            var act = Math.Tanh(sum);
            hidden[h] = act;
            logit += W2[h] * act;
        }

        return (logit, hidden);
    }

    public RlPolicyNetwork Clone() =>
        new((double[])W1.Clone(), (double[])B1.Clone(), (double[])W2.Clone(), B2);

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var dto = new PolicyDto(InputSize, HiddenSize, W1, B1, W2, B2);
        File.WriteAllText(path, JsonSerializer.Serialize(dto, JsonOptions));
    }

    public static RlPolicyNetwork Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path);
        var dto = JsonSerializer.Deserialize<PolicyDto>(json)
            ?? throw new InvalidDataException($"Could not deserialize RL policy from '{path}'.");

        if (dto.InputSize != InputSize || dto.HiddenSize != HiddenSize)
        {
            throw new InvalidDataException(
                $"Policy dimensions ({dto.InputSize}x{dto.HiddenSize}) do not match expected ({InputSize}x{HiddenSize}).");
        }

        return new RlPolicyNetwork(dto.W1, dto.B1, dto.W2, dto.B2);
    }

    private sealed record PolicyDto(
        int InputSize,
        int HiddenSize,
        double[] W1,
        double[] B1,
        double[] W2,
        double B2);
}
