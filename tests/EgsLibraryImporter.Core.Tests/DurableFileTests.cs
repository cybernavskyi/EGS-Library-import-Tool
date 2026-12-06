using System.Runtime.Versioning;
using System.Security.AccessControl;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>Direct tests of the flushed writes, atomic renames and the write access probe.</summary>
public sealed class DurableFileTests
{
    /// <summary>A folder whose full path is longer than 260 characters.</summary>
    private static string LongFolder(TempDirectory temp)
    {
        var path = temp.Path;
        var i = 0;
        while (path.Length < 300)
        {
            path = Path.Combine(path, $"long-segment-{i++:D2}-abcdefghijklmnopqrstuvwxyz");
        }

        Directory.CreateDirectory(path);
        Assert.True(path.Length > 260);
        return path;
    }

    [Fact]
    public void WriteNew_Move_Replace_WorkWithPathsLongerThan260()
    {
        using var temp = new TempDirectory();
        var folder = LongFolder(temp);
        var a = Path.Combine(folder, "a.egi.egsli-tmp");
        var b = Path.Combine(folder, "a.egi");

        DurableFile.WriteNew(a, "first"u8);
        DurableFile.MoveNoOverwrite(a, b);
        DurableFile.WriteNew(a, "second"u8);
        DurableFile.MoveReplace(a, b);
        DurableFile.WriteReplace(b, "third"u8);
        DurableFile.CreateNewDirectory(Path.Combine(folder, "sub"));

        Assert.Equal("third"u8.ToArray(), File.ReadAllBytes(b));
        Assert.False(File.Exists(a));
        Assert.True(Directory.Exists(Path.Combine(folder, "sub")));
        Assert.Null(WriteAccessProbe.CanCreateFiles(folder));
        Assert.Null(WriteAccessProbe.CanReplaceFile(b));
        Assert.Null(WriteAccessProbe.CanDeleteFile(b));
        Assert.Null(WriteAccessProbe.CanCreateSubdirectories(Path.Combine(folder, "not", "yet")));
    }

    [Fact]
    public void WriteNew_FailsWhenTheFileExists_AndLeavesItAlone()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("x.bin");
        File.WriteAllBytes(path, [1, 2, 3]);

        Assert.ThrowsAny<IOException>(() => DurableFile.WriteNew(path, "new"u8));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
    }

    [Fact]
    public void MoveNoOverwrite_FailsWhenTheTargetExists()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("s");
        var target = temp.Combine("t");
        File.WriteAllBytes(source, [1]);
        File.WriteAllBytes(target, [2]);

        Assert.ThrowsAny<IOException>(() => DurableFile.MoveNoOverwrite(source, target));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(target));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void MoveReplace_FailsOnAReadOnlyTarget_AndOnATargetOpenWithoutDeleteSharing()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("s");
        var target = temp.Combine("t");
        File.WriteAllBytes(source, [1]);
        File.WriteAllBytes(target, [2]);
        File.SetAttributes(target, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<IOException>(() => DurableFile.MoveReplace(source, target));
            Assert.NotNull(WriteAccessProbe.CanReplaceFile(target));
        }
        finally
        {
            File.SetAttributes(target, FileAttributes.Normal);
        }

        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => DurableFile.MoveReplace(source, target));
            Assert.NotNull(WriteAccessProbe.CanReplaceFile(target));
            Assert.NotNull(WriteAccessProbe.CanDeleteFile(target));
        }

        DurableFile.MoveReplace(source, target);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(target));
    }

    [Fact]
    public void CreateNewDirectory_FailsWhenTheNameIsTaken()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("backup");
        DurableFile.CreateNewDirectory(folder);

        Assert.ThrowsAny<IOException>(() => DurableFile.CreateNewDirectory(folder));
        File.WriteAllBytes(temp.Combine("file"), [1]);
        Assert.ThrowsAny<IOException>(() => DurableFile.CreateNewDirectory(temp.Combine("file")));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Probe_ReportsMissingRights_AndMissingObjects()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows ACL test.");
        using var temp = new TempDirectory();
        var folder = temp.Combine("locked");
        Directory.CreateDirectory(folder);

        using (new DenyAccess(folder, FileSystemRights.CreateFiles))
        {
            Assert.NotNull(WriteAccessProbe.CanCreateFiles(folder));
        }

        using (new DenyAccess(folder, FileSystemRights.CreateDirectories))
        {
            Assert.NotNull(WriteAccessProbe.CanCreateSubdirectories(Path.Combine(folder, "new")));
        }

        Assert.Null(WriteAccessProbe.CanCreateFiles(folder));
        Assert.NotNull(WriteAccessProbe.CanCreateFiles(temp.Combine("missing")));
        Assert.NotNull(WriteAccessProbe.CanReplaceFile(temp.Combine("missing.txt")));
        Assert.NotNull(WriteAccessProbe.CanDeleteFile(temp.Combine("missing.txt")));
        File.WriteAllBytes(temp.Combine("blocker"), [1]);
        Assert.NotNull(WriteAccessProbe.CanCreateSubdirectories(temp.Combine("blocker", "x")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder));
    }

    [Fact]
    public void BoundedRead_RefusesFilesOverTheLimit()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("big.bin");
        File.WriteAllBytes(path, new byte[1025]);

        Assert.Equal(1025, BoundedFile.ReadAllBytes(path, 1025).Length);
        Assert.Throws<FileTooLargeException>(() => BoundedFile.ReadAllBytes(path, 1024));
    }
}
