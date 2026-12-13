using System.Globalization;

namespace Platmap.Core;

/// <summary>
/// One size formatter for the whole app, so the map, the folder list and the
/// duplicates screen can never disagree about what a megabyte is.
/// </summary>
public static class Units
{
    /// <summary>Binary units, 1,024 bytes to the step, the same arithmetic Windows Explorer uses.</summary>
    public const int BytesPerStep = 1024;

    /// <summary>Shown in the UI so the number is never ambiguous.</summary>
    public const string Convention = "1 MB = 1,024 x 1,024 bytes, the same as Windows Explorer";

    private static readonly string[] Steps = { "B", "KB", "MB", "GB", "TB", "PB" };

    public static string Human(long bytes)
    {
        if (bytes < 0) bytes = 0;
        double value = bytes;
        int step = 0;
        while (value >= BytesPerStep && step < Steps.Length - 1)
        {
            value /= BytesPerStep;
            step++;
        }
        var text = step == 0
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);
        return text + " " + Steps[step];
    }

    /// <summary>Exact byte count with thousands separators, for the details panel.</summary>
    public static string Exact(long bytes) => bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";
}
