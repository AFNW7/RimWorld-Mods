namespace RimDpsAnalysis;

internal static class DpsNumberFormatter
{
    public static string Format(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
        {
            return "0";
        }

        // Keep map labels compact. Values under 100 use at most three
        // significant digits, while small values retain no more than two
        // decimal places as requested.
        if (value >= 999.5f)
        {
            return (value / 1000f).ToString("0.##") + "k";
        }

        if (value >= 100f)
        {
            return value.ToString("0");
        }

        if (value >= 10f)
        {
            return value.ToString("0.#");
        }

        return value.ToString("0.##");
    }
}
