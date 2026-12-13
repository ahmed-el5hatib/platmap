using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class UnitsTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(999, "999 B")]
    [InlineData(1024, "1.0 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(707216199, "674.5 MB")]
    [InlineData(6605160495, "6.2 GB")]
    public void SizesUseBinaryStepsWithOneDecimal(long bytes, string expected)
    {
        Assert.Equal(expected, Units.Human(bytes));
    }

    [Fact]
    public void TheConventionIsStatedOnceForTheWholeApp()
    {
        Assert.Contains("1,024", Units.Convention);
        Assert.Equal(1024, Units.BytesPerStep);
        Assert.Equal("1.0 MB", Units.Human(1024 * 1024));
        Assert.Equal("707,216,199 bytes", Units.Exact(707216199));
    }

    [Fact]
    public void TheSuggestionEngineUsesTheSameFormatter()
    {
        Assert.Equal(Units.Human(1048576), SuggestionEngine.Human(1048576));
    }
}
