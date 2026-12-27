using System.Globalization;

namespace Cutline.Analysis;

/// <summary>Median and full range. With this few repetitions a range is more honest than a confidence interval.</summary>
internal sealed record Spread(double Median, double Minimum, double Maximum, int Count)
{
    public static Spread? Of(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        if (sorted.Length == 0)
        {
            return null;
        }

        int middle = sorted.Length / 2;
        double median = sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
        return new Spread(median, sorted[0], sorted[^1], sorted.Length);
    }

    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture, $"{Median:0.00} [{Minimum:0.00}, {Maximum:0.00}]");
}
