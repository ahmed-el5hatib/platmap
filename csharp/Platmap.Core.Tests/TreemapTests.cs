using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class TreemapTests
{
    private static double[] RandomValues(int n, int seed)
    {
        var rng = new Random(seed);
        var v = new double[n];
        for (int i = 0; i < n; i++) v[i] = rng.NextDouble() * 1_000_000 + 1;
        return v;
    }

    [Theory]
    [InlineData(1, 1000, 600)]
    [InlineData(2, 1000, 600)]
    [InlineData(7, 1000, 600)]
    [InlineData(40, 1000, 600)]
    [InlineData(300, 1340, 700)]
    [InlineData(11, 40, 900)]
    public void AreaIsProportionalToValue(int count, double w, double h)
    {
        var values = RandomValues(count, count * 7 + 1);
        var bounds = new Rect(0, 0, w, h);
        var tiles = Treemap.Squarify(values, bounds);

        Assert.Equal(count, tiles.Length);
        double total = values.Sum();
        foreach (var t in tiles)
        {
            double expected = values[t.Index] / total * w * h;
            Assert.InRange(t.Rect.Area, expected * (1 - 1e-9), expected * (1 + 1e-9));
        }
        // the tiles together are exactly the bounds
        Assert.InRange(tiles.Sum(t => t.Rect.Area), w * h * (1 - 1e-9), w * h * (1 + 1e-9));
    }

    [Theory]
    [InlineData(5, 800, 500)]
    [InlineData(60, 1200, 640)]
    [InlineData(120, 300, 300)]
    public void TilesDoNotOverlapAndStayInside(int count, double w, double h)
    {
        var values = RandomValues(count, count);
        var bounds = new Rect(0, 0, w, h);
        var tiles = Treemap.Squarify(values, bounds);

        foreach (var t in tiles)
        {
            Assert.True(t.Rect.X >= -1e-9 && t.Rect.Y >= -1e-9, "outside the bounds");
            Assert.True(t.Rect.X + t.Rect.W <= w + 1e-6, "overflows width");
            Assert.True(t.Rect.Y + t.Rect.H <= h + 1e-6, "overflows height");
        }
        for (int i = 0; i < tiles.Length; i++)
            for (int j = i + 1; j < tiles.Length; j++)
                Assert.False(tiles[i].Rect.Overlaps(tiles[j].Rect), $"tile {i} overlaps tile {j}");
    }

    [Fact]
    public void SingleValueFillsTheBounds()
    {
        var tiles = Treemap.Squarify(new double[] { 42 }, new Rect(10, 20, 400, 300));
        Assert.Single(tiles);
        Assert.Equal(10, tiles[0].Rect.X, 6);
        Assert.Equal(20, tiles[0].Rect.Y, 6);
        Assert.Equal(400, tiles[0].Rect.W, 6);
        Assert.Equal(300, tiles[0].Rect.H, 6);
    }

    [Fact]
    public void EmptyAndZeroValuesAreHandled()
    {
        Assert.Empty(Treemap.Squarify(Array.Empty<double>(), new Rect(0, 0, 100, 100)));

        var tiles = Treemap.Squarify(new double[] { 0, 100, 0 }, new Rect(0, 0, 100, 100));
        Assert.Equal(0, tiles[0].Rect.Area);
        Assert.Equal(0, tiles[2].Rect.Area);
        Assert.Equal(10_000, tiles[1].Rect.Area, 6);
    }

    [Fact]
    public void DegenerateBoundsProduceNoArea()
    {
        var tiles = Treemap.Squarify(new double[] { 5, 5 }, new Rect(0, 0, 0, 500));
        Assert.All(tiles, t => Assert.Equal(0, t.Rect.Area));
    }

    [Fact]
    public void LayoutIsDeterministic()
    {
        var values = RandomValues(50, 99);
        var a = Treemap.Squarify(values, new Rect(0, 0, 900, 500));
        var b = Treemap.Squarify(values, new Rect(0, 0, 900, 500));
        Assert.Equal(a.Length, b.Length);
        for (int i = 0; i < a.Length; i++)
        {
            Assert.Equal(a[i].Rect.X, b[i].Rect.X, 9);
            Assert.Equal(a[i].Rect.Y, b[i].Rect.Y, 9);
            Assert.Equal(a[i].Rect.W, b[i].Rect.W, 9);
            Assert.Equal(a[i].Rect.H, b[i].Rect.H, 9);
        }
    }
}
