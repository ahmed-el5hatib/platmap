using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class PickingTests
{
    private static readonly List<string> Rows = new() { "a", "b", "c", "d", "e" };

    [Fact]
    public void ARangeFromOneRowToAnotherIncludesBothEnds()
    {
        Assert.Equal(new[] { "b", "c", "d" }, Picking.Range(Rows, 1, 3));
    }

    [Fact]
    public void ARangeWorksBackwardsToo()
    {
        Assert.Equal(new[] { "b", "c", "d" }, Picking.Range(Rows, 3, 1));
    }

    [Fact]
    public void ARangeStaysInsideTheRowsItWasGiven()
    {
        Assert.Equal(new[] { "d", "e" }, Picking.Range(Rows, 99, 3));
        Assert.Equal(new[] { "a", "b" }, Picking.Range(Rows, -5, 1));
        Assert.Empty(Picking.Range(new List<string>(), 0, 3));
    }
}
