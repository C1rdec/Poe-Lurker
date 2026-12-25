namespace PoeLurker.Core.Tests;

using PoeLurker.Core.Helpers;
using Xunit;

public class PoeGameVersionTests
{
    [Theory]
    [InlineData("1.0.1.1", "0.5.5", true)]
    [InlineData("1.0.1.1", "1.0", false)]
    [InlineData("1.0.1.1", "1.0.0", false)]
    [InlineData("1.0.0", "1.0", false)]
    [InlineData("1.0.1.1", "1.0.1b", false)]
    [InlineData("1.0.1.1", "1.0.1", false)]
    [InlineData("1.0.1.1.5", "1.0.1.9", false)]
    [InlineData("1.0.10.1", "1.0.9.99", false)]
    [InlineData("1.10.0", "1.9.9", true)]
    [InlineData("2.0.0", "1.99.99", true)]
    [InlineData("1.0.9", "1.0.10", false)]
    [InlineData("1.0.1", null, false)]
    [InlineData("unknown", "1.0.1", false)]
    public void ComparesOnlyTheNumericMajorAndMinorVersions(string bundled, string baseline, bool isNewer)
    {
        Assert.Equal(isNewer, PoeGameVersion.IsNewerRelease(bundled, baseline));
    }

    [Fact]
    public void ParsesAllNumericComponentsOfAnInternalGameVersion()
    {
        Assert.Equal(new[] { 1, 0, 1, 2, 2 }, PoeGameVersion.ParseNumericComponents("1.0.1.2.2"));
        Assert.Equal(new[] { 1, 0, 1, 1 }, PoeGameVersion.ParseNumericComponents("1.0.1.1"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("1.0.1..2")]
    [InlineData("1.0.1.-2")]
    [InlineData("1.0.1b")]
    [InlineData("1.0.1.2147483648")]
    public void RejectsInvalidNumericGameVersions(string value)
    {
        Assert.Null(PoeGameVersion.ParseNumericComponents(value));
    }
}
