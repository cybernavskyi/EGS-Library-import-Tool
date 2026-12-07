using System.Text;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Core.Verification;

namespace EgsLibraryImporter.Core.Tests;

public sealed class ManifestHashVerifierTests
{
    private static (ScanFixture Fx, string Dir, BuildManifest Manifest) CreateGame()
    {
        var fx = new ScanFixture();
        var builder = new ManifestBuilder { LaunchExe = "Game.exe" };
        builder.AddFileWithContent("Game.exe", Encoding.ASCII.GetBytes("MZ fake executable"));
        builder.AddFileWithContent("Data/a.pak", Enumerable.Range(0, 3000).Select(i => (byte)(i * 7)).ToArray());
        builder.AddFileWithContent("Data/empty.bin", []);
        var dir = fx.CreateGame("Hashed", builder);
        var manifest = ManifestReader.ReadFile(Path.Combine(dir, ".egstore", ScanFixture.Guid1 + ".manifest"));
        return (fx, dir, manifest);
    }

    [Fact]
    public async Task AllFilesMatch()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        var reports = new List<HashVerificationProgress>();

        var result = await ManifestHashVerifier.VerifyAsync(dir, manifest, new SyncProgress<HashVerificationProgress>(reports.Add), TestContext.Current.CancellationToken);

        Assert.True(result.IsValid);
        Assert.Equal(3, result.TotalFiles);
        Assert.Equal(manifest.BuildSize, result.TotalBytes);
        var last = reports[^1];
        Assert.Equal((3, 3, manifest.BuildSize, manifest.BuildSize), (last.FilesProcessed, last.FilesTotal, last.BytesProcessed, last.BytesTotal));
        Assert.Contains(reports, r => r.CurrentFile == "Data/a.pak");
    }

    [Fact]
    public async Task DifferentContentSameSize_IsHashMismatch()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        var path = Path.Combine(dir, "Data", "a.pak");
        var bytes = File.ReadAllBytes(path);
        bytes[1234] ^= 0xFF;
        File.WriteAllBytes(path, bytes);

        var result = await ManifestHashVerifier.VerifyAsync(dir, manifest, null, TestContext.Current.CancellationToken);

        Assert.False(result.IsValid);
        var mismatch = Assert.Single(result.HashMismatches);
        Assert.Equal("Data/a.pak", mismatch.RelativePath);
        Assert.Equal(manifest.Files[1].Sha1, mismatch.ExpectedSha1);
        Assert.NotEqual(mismatch.ExpectedSha1, mismatch.ActualSha1);
        Assert.Empty(result.Missing);
        Assert.Empty(result.SizeMismatches);
    }

    [Fact]
    public async Task DifferentSize_IsSizeMismatch_NotHashed()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        File.AppendAllText(Path.Combine(dir, "Game.exe"), "!");

        var result = await ManifestHashVerifier.VerifyAsync(dir, manifest, null, TestContext.Current.CancellationToken);

        var mismatch = Assert.Single(result.SizeMismatches);
        Assert.Equal(new FileSizeMismatch("Game.exe", 18, 19), mismatch);
        Assert.Empty(result.HashMismatches);
    }

    [Fact]
    public async Task MissingFile_IsReported()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        File.Move(Path.Combine(dir, "Data", "empty.bin"), Path.Combine(dir, "moved.bin"));

        var result = await ManifestHashVerifier.VerifyAsync(dir, manifest, null, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "Data/empty.bin" }, result.Missing);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Cancellation_StopsTheCheck()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<HashVerificationProgress>(p =>
        {
            if (p.FilesProcessed == 1)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ManifestHashVerifier.VerifyAsync(dir, manifest, progress, cts.Token));
    }

    [Fact]
    public async Task FileOpenedWithReadWriteDeleteShare_IsVerifiedSuccessfully()
    {
        var (fx, dir, manifest) = CreateGame();
        using var owner = fx;
        using var held = new FileStream(
            Path.Combine(dir, "Data", "a.pak"),
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.ReadWrite | FileShare.Delete);

        var result = await ManifestHashVerifier.VerifyAsync(dir, manifest, null, TestContext.Current.CancellationToken);

        Assert.True(result.IsValid);
        Assert.Empty(result.Unreadable);
    }
}
