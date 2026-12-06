using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Importing.Interop;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Real Recycle Bin. The test objects are tiny, named <c>egsli-test-*</c>, and are left in the Recycle Bin
/// on purpose: emptying it would be a permanent deletion.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRecycleBinTests
{
    [Fact]
    public void File_IsMovedToRecycleBin_WithItsOriginalPath()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var path = temp.Combine($"egsli-test-file-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "egsli recycle test");

        new WindowsRecycleBin().Recycle(path);

        Assert.False(File.Exists(path));
        Assert.True(RecycleBinContains(path), $"No Recycle Bin item with original path {path}");
    }

    [Fact]
    public void Folder_IsMovedToRecycleBin_WithItsContent()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var folder = temp.Combine($"egsli-test-folder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "sub", "egsli-test-inner.txt"), "x");

        new WindowsRecycleBin().Recycle(folder);

        Assert.False(Directory.Exists(folder));
        Assert.True(RecycleBinContains(folder), $"No Recycle Bin item with original path {folder}");
    }

    [Fact]
    public void MissingPath_IsNotFound()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();

        var ex = Assert.Throws<RecycleBinException>(() => new WindowsRecycleBin().Recycle(temp.Combine("egsli-test-missing")));

        Assert.Equal(RecycleBinErrorKind.NotFound, ex.Kind);
    }

    [Fact]
    public void Timeout_IsATypedError()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var temp = new TempDirectory();
        var path = temp.Combine($"egsli-test-timeout-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "egsli recycle timeout test");

        var ex = Assert.Throws<RecycleBinException>(() => new WindowsRecycleBin(TimeSpan.Zero).Recycle(path));

        Assert.Equal(RecycleBinErrorKind.Timeout, ex.Kind);
        Assert.Contains("may still complete", ex.Message, StringComparison.Ordinal);

        // The operation goes on in the background; wait until it is done before the test folder is removed.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (File.Exists(path) && stopwatch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Thread.Sleep(100);
        }
    }

    [Fact]
    public void NegativeTimeout_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsRecycleBin(TimeSpan.FromSeconds(-1)));
        Assert.Equal(TimeSpan.FromMinutes(5), WindowsRecycleBin.DefaultTimeout);
    }

    [Fact]
    public async Task ImportAndRollback_WithTheRealRecycleBin()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        using var fx = new ImportFixture();
        var (oldEgi, _) = fx.AddReplaceableSecondGameEntry(oldFolderName: "egsli-test-old-install");
        var before = fx.RegistryFiles();
        var dir = fx.CreateSecondGame("egsli-test-game");
        var plan = await fx.PlanAsync(dir);
        var recycleBin = new WindowsRecycleBin();

        var import = fx.CreateService(recycleBin).Import(plan);

        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        Assert.False(File.Exists(oldEgi));
        Assert.True(RecycleBinContains(oldEgi), "The replaced entry must be in the Recycle Bin.");

        var mancpn = Path.Combine(dir, ".egstore", ScanFixture.Guid2 + ".mancpn");
        var egi = Path.Combine(fx.RegistryDir, ScanFixture.Guid2 + ".egi");
        var rollback = fx.CreateService(recycleBin).Rollback(import.BackupId!);

        Assert.Equal(RollbackOutcome.Completed, rollback.Outcome);
        ImportFixture.AssertSameFiles(ImportFixture.WithRevision(before, 11), fx.RegistryFiles());
        Assert.True(RecycleBinContains(egi), "The created entry must be in the Recycle Bin.");
        Assert.True(RecycleBinContains(mancpn), "The created .mancpn must be in the Recycle Bin.");
        Assert.Empty(fx.RecycleBin.Recycled);
    }

    [Fact]
    public void Sink_CancelsDeleteWithoutRecycleFlag_AllowsRecycle()
    {
        var sink = new RecycleOnlyProgressSink();

        Assert.Equal(ShellNative.S_OK, sink.PreDeleteItem(ShellNative.TSF_DELETE_RECYCLE_IF_POSSIBLE, null));
        Assert.False(sink.RefusedPermanentDelete);

        Assert.Equal(ShellNative.HResultCancelled, sink.PreDeleteItem(0, null));
        Assert.True(sink.RefusedPermanentDelete);
    }

    [Fact]
    public void Sink_FlagsDeleteWithoutRecycleItem()
    {
        var sink = new RecycleOnlyProgressSink();

        sink.PostDeleteItem(0, null, 0, null);

        Assert.True(sink.DeletedWithoutRecycleItem);
    }

    [Fact]
    public void ReadOriginalPath_ReturnsNullForALockedFile_AndThePathOnceItIsFree()
    {
        using var temp = new TempDirectory();
        var metadata = temp.Combine("$Itest-locked");
        const string originalPath = @"C:\egsli-test\original.txt";

        var locked = new FileStream(metadata, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        try
        {
            // Another process holds the file exclusively: the helper must give up quietly, not throw.
            Assert.Null(ReadOriginalPath(metadata));
        }
        finally
        {
            locked.Dispose();
        }

        // Version 2 layout: int64 version, int64 size, int64 FILETIME, int32 length in chars (with the zero), UTF-16 path.
        var path = originalPath + "\0";
        var bytes = new byte[28 + path.Length * 2];
        BitConverter.GetBytes(2L).CopyTo(bytes, 0);
        BitConverter.GetBytes(18L).CopyTo(bytes, 8);
        BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(bytes, 16);
        BitConverter.GetBytes(path.Length).CopyTo(bytes, 24);
        Encoding.Unicode.GetBytes(path).CopyTo(bytes, 28);
        File.WriteAllBytes(metadata, bytes);

        Assert.Equal(originalPath, ReadOriginalPath(metadata));
    }

    /// <summary>Looks for <c>$I*</c> metadata files of the current user on the drive of <paramref name="originalPath"/>.</summary>
    private static bool RecycleBinContains(string originalPath)
    {
        var sid = WindowsIdentity.GetCurrent().User!.Value;
        var folder = Path.Combine(Path.GetPathRoot(originalPath)!, "$Recycle.Bin", sid);
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
        foreach (var info in Directory.EnumerateFiles(folder, "$I*", options))
        {
            if (string.Equals(ReadOriginalPath(info), originalPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <c>$I</c> layout: int64 version, int64 size, int64 deletion FILETIME; version 2 then has int32 length (chars,
    /// with the terminating zero) and the UTF-16 path; version 1 has a fixed 520-byte UTF-16 path.
    /// </summary>
    private static string? ReadOriginalPath(string metadataFile)
    {
        byte[] bytes;
        try
        {
            // Another deletion (a parallel test, the shell) may hold a $I file open while it writes it.
            using var stream = new FileStream(metadataFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (bytes.Length < 28)
        {
            return null;
        }

        var version = BitConverter.ToInt64(bytes, 0);
        string text;
        if (version == 2)
        {
            var chars = BitConverter.ToInt32(bytes, 24);
            var length = Math.Min(chars * 2, bytes.Length - 28);
            text = Encoding.Unicode.GetString(bytes, 28, length);
        }
        else
        {
            text = Encoding.Unicode.GetString(bytes, 24, Math.Min(520, bytes.Length - 24));
        }

        return text.TrimEnd('\0');
    }
}
