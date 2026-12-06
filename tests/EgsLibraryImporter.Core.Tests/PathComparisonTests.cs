namespace EgsLibraryImporter.Core.Tests;

public sealed class PathComparisonTests
{
    [Theory]
    [InlineData(@"D:\Games\SampleGame", @"D:\Games\SampleGame")]
    [InlineData(@"D:\Games\SampleGame", @"d:\games\samplegame")]
    [InlineData(@"D:\Games\SampleGame", "D:/Games/SampleGame")]
    [InlineData(@"D:\Games\SampleGame", @"D:\Games\SampleGame\")]
    [InlineData(@"D:\Games\SampleGame", "D:/Games/SampleGame//")]
    [InlineData(@"D:\Games\SampleGame", @"D:\Games\.\SampleGame")]
    [InlineData(@"D:\Games\Игры", @"d:\games\игры\")]
    [InlineData(@"C:\", "C:/")]
    public void AreEqual_IgnoresCaseSlashesAndTrailingSeparators(string left, string right)
    {
        Assert.True(PathComparison.AreEqual(left, right));
    }

    [Theory]
    [InlineData(@"D:\Games\SampleGame", @"D:\Games\SampleGame2")]
    [InlineData(@"D:\Games\SampleGame", @"C:\Games\SampleGame")]
    [InlineData(@"D:\Games\SampleGame", "")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void AreEqual_DifferentOrEmptyPaths(string? left, string? right)
    {
        Assert.False(PathComparison.AreEqual(left, right));
    }
}
