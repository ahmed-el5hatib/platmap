namespace Platmap.Core;

public readonly record struct Rect(double X, double Y, double W, double H)
{
    public double Area => W > 0 && H > 0 ? W * H : 0;

    public bool Overlaps(Rect other, double epsilon = 1e-7)
    {
        double x = Math.Max(0, Math.Min(X + W, other.X + other.W) - Math.Max(X, other.X));
        double y = Math.Max(0, Math.Min(Y + H, other.Y + other.H) - Math.Max(Y, other.Y));
        return x * y > epsilon;
    }

    public override string ToString() => $"({X:0.##},{Y:0.##} {W:0.##}x{H:0.##})";
}

public readonly record struct Tile(int Index, Rect Rect, double Value);

/// <summary>
/// Squarified treemap layout. The one rule this has to keep: a tile's area is
/// exactly its value's share of the bounds area. Everything else is aesthetics.
/// </summary>
public static class Treemap
{
    public static Tile[] Squarify(IReadOnlyList<double> values, Rect bounds)
    {
        ArgumentNullException.ThrowIfNull(values);
        var tiles = new Tile[values.Count];
        if (values.Count == 0) return tiles;

        double total = 0;
        for (int i = 0; i < values.Count; i++) if (values[i] > 0) total += values[i];

        double bw = Math.Max(0, bounds.W), bh = Math.Max(0, bounds.H);
        if (total <= 0 || bw <= 0 || bh <= 0)
        {
            for (int i = 0; i < values.Count; i++) tiles[i] = new Tile(i, new Rect(bounds.X, bounds.Y, 0, 0), values[i]);
            return tiles;
        }

        var order = new List<int>(values.Count);
        for (int i = 0; i < values.Count; i++) if (values[i] > 0) order.Add(i);

        double scale = bw * bh / total;
        var remaining = order.Select(i => new Item(i, values[i] * scale)).ToList();
        double fx = bounds.X, fy = bounds.Y, fw = bw, fh = bh;

        while (remaining.Count > 0)
        {
            double len = Math.Min(fw, fh);
            var row = new List<Item> { remaining[0] };
            int next = 1;
            while (next < remaining.Count)
            {
                row.Add(remaining[next]);
                if (Worst(row, len) <= Worst(row.Take(row.Count - 1).ToList(), len)) next++;
                else { row.RemoveAt(row.Count - 1); break; }
            }

            double rowArea = row.Sum(r => r.Area);
            if (fw >= fh)
            {
                double sw = fh > 0 ? rowArea / fh : 0;
                double y = fy;
                foreach (var it in row)
                {
                    double h = sw > 0 ? it.Area / sw : 0;
                    tiles[it.Index] = new Tile(it.Index, new Rect(fx, y, sw, h), values[it.Index]);
                    y += h;
                }
                fx += sw; fw -= sw;
            }
            else
            {
                double sh = fw > 0 ? rowArea / fw : 0;
                double x = fx;
                foreach (var it in row)
                {
                    double w = sh > 0 ? it.Area / sh : 0;
                    tiles[it.Index] = new Tile(it.Index, new Rect(x, fy, w, sh), values[it.Index]);
                    x += w;
                }
                fy += sh; fh -= sh;
            }

            remaining = remaining.Skip(row.Count).ToList();
        }

        for (int i = 0; i < values.Count; i++) if (values[i] <= 0) tiles[i] = new Tile(i, new Rect(bounds.X, bounds.Y, 0, 0), values[i]);
        return tiles;
    }

    private readonly record struct Item(int Index, double Area);

    private static double Worst(List<Item> row, double len)
    {
        if (row.Count == 0 || len <= 0) return double.PositiveInfinity;
        double sum = 0, max = double.MinValue, min = double.MaxValue;
        foreach (var r in row) { sum += r.Area; if (r.Area > max) max = r.Area; if (r.Area < min) min = r.Area; }
        if (sum <= 0 || min <= 0) return double.PositiveInfinity;
        return Math.Max(len * len * max / (sum * sum), (sum * sum) / (len * len * min));
    }
}
