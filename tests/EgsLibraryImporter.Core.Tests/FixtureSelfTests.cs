using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>The test doubles themselves must be safe.</summary>
public sealed class FixtureSelfTests
{
    [Fact]
    public void FakeRecycleBin_RefusesPathsOutsideTheFixture()
    {
        using var fixtureRoot = new TempDirectory();
        using var elsewhere = new TempDirectory();
        var outside = elsewhere.Combine("egsli-test-outside.txt");
        File.WriteAllText(outside, "must stay");
        var bin = new FakeRecycleBin(fixtureRoot.Combine("recycled"), fixtureRoot.Path);

        var ex = Assert.Throws<RecycleBinException>(() => bin.Recycle(outside));
        var sibling = Assert.Throws<RecycleBinException>(() => bin.Recycle(fixtureRoot.Path + "-sibling\\x"));

        Assert.Equal(RecycleBinErrorKind.Failed, ex.Kind);
        Assert.Equal(RecycleBinErrorKind.Failed, sibling.Kind);
        Assert.Equal("must stay", File.ReadAllText(outside));
        Assert.Equal(2, bin.RefusedOutside.Count);
        Assert.Empty(bin.Recycled);
    }

    [Fact]
    public void ImportFixture_FailsOnDispose_WhenSomethingTriedToRecycleOutside()
    {
        var fx = new ImportFixture();
        Assert.Throws<RecycleBinException>(() => fx.RecycleBin.Recycle(Path.GetTempPath()));

        Assert.Throws<InvalidOperationException>(fx.Dispose);
    }
}
