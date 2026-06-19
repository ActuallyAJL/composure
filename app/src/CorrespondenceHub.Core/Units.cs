namespace CorrespondenceHub.Core;

public static class Units
{
    private static readonly string[] Scales = { "", "k", "M", "B", "T", "P" };

    /// <summary>
    /// Compact count formatting: full integer up to 999, then three significant figures
    /// followed by a scale letter — e.g. 942, 1.11k, 17.2M, 234B, 2.13T.
    /// </summary>
    public static string Compact(long n)
    {
        if (n < 0) return "-" + Compact(-n);
        if (n < 1000) return n.ToString();

        double v = n;
        int i = 0;
        while (v >= 1000 && i < Scales.Length - 1) { v /= 1000.0; i++; }

        // Three significant figures within [1, 1000).
        string s = v >= 100 ? Math.Round(v).ToString("0")
                 : v >= 10 ? v.ToString("0.0")
                 : v.ToString("0.00");

        // Rounding can push the mantissa to 1000 (e.g. 999.7 -> "1000"); roll up a scale.
        if (s == "1000" && i < Scales.Length - 1) { s = "1.00"; i++; }

        return s + Scales[i];
    }
}
