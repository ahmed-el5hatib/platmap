namespace Platmap.Core;

/// <summary>
/// Which rows Shift with a click, or Shift with an arrow, picks: everything between the row the
/// cursor was on and the row it lands on, both ends included. Kept here so the list and the
/// second pane answer the same question the same way.
/// </summary>
public static class Picking
{
    public static List<string> Range(IReadOnlyList<string> paths, int from, int to)
    {
        var picked = new List<string>();
        if (paths.Count == 0) return picked;
        int lo = Math.Clamp(Math.Min(from, to), 0, paths.Count - 1);
        int hi = Math.Clamp(Math.Max(from, to), 0, paths.Count - 1);
        for (int i = lo; i <= hi; i++) picked.Add(paths[i]);
        return picked;
    }
}
