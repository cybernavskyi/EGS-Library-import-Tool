using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Name, size and last write time of one <c>.egi</c> file.</summary>
public sealed record RegistryFileStamp(string FileName, long Length, DateTime LastWriteTimeUtc);

/// <summary>
/// What the registry looked like when a plan was built: the exact <c>Revision.json</c> bytes and the set of
/// <c>.egi</c> files with sizes and times. Used to detect any change before writing.
/// </summary>
public sealed class RegistryFingerprint
{
    private RegistryFingerprint(byte[]? revisionBytes, IReadOnlyList<RegistryFileStamp> entries, string? error)
    {
        RevisionBytes = revisionBytes;
        Entries = entries;
        Error = error;
    }

    public byte[]? RevisionBytes { get; }

    public IReadOnlyList<RegistryFileStamp> Entries { get; }

    /// <summary>Set when the folder could not be read.</summary>
    public string? Error { get; }

    public static RegistryFingerprint FromSnapshot(EoshRegistrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var error = !snapshot.DirectoryExists ? "Registry folder was not found." : snapshot.DirectoryError;
        return new RegistryFingerprint(
            snapshot.RevisionFileBytes,
            snapshot.Entries
                .Select(e => new RegistryFileStamp(Path.GetFileName(e.FilePath), e.Length, e.LastWriteTimeUtc))
                .OrderBy(e => e.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            error);
    }

    /// <summary>Reads the current state from disk (only metadata of <c>.egi</c> files, bytes of <c>Revision.json</c>).</summary>
    public static RegistryFingerprint Capture(string installedItemsDir)
    {
        if (!Directory.Exists(installedItemsDir))
        {
            return new RegistryFingerprint(null, [], "Registry folder was not found.");
        }

        byte[]? revision = null;
        try
        {
            revision = BoundedFile.ReadAllBytes(Path.Combine(installedItemsDir, EpicPaths.RevisionFileName), EoshRegistryReader.MaxRevisionFileSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            revision = null;
        }

        try
        {
            var entries = new DirectoryInfo(installedItemsDir)
                .EnumerateFiles("*.egi", SearchOption.TopDirectoryOnly)
                .Where(f => string.Equals(f.Extension, ".egi", StringComparison.OrdinalIgnoreCase))
                .Select(f => new RegistryFileStamp(f.Name, f.Length, f.LastWriteTimeUtc))
                .OrderBy(e => e.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return new RegistryFingerprint(revision, entries, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RegistryFingerprint(revision, [], "Registry folder cannot be listed: " + ex.Message);
        }
    }

    /// <summary>Describes the first difference to <paramref name="current"/>, or returns null when both are equal.</summary>
    public string? DescribeDifference(RegistryFingerprint current) => DescribeDifference(current, null);

    /// <summary>
    /// Like <see cref="DescribeDifference(RegistryFingerprint)"/>, but entries named in <paramref name="ignoredFileNames"/>
    /// (files the caller changed itself) are not compared.
    /// </summary>
    public string? DescribeDifference(RegistryFingerprint current, IReadOnlyCollection<string>? ignoredFileNames)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.Error is not null)
        {
            return current.Error;
        }

        if (Error is not null)
        {
            return Error;
        }

        var bothMissing = RevisionBytes is null && current.RevisionBytes is null;
        if (!bothMissing && (RevisionBytes is null || current.RevisionBytes is null || !RevisionBytes.AsSpan().SequenceEqual(current.RevisionBytes)))
        {
            return "Revision.json has changed.";
        }

        var ignored = new HashSet<string>(ignoredFileNames ?? [], StringComparer.OrdinalIgnoreCase);
        var before = Entries.Where(e => !ignored.Contains(e.FileName)).ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        var after = current.Entries.Where(e => !ignored.Contains(e.FileName)).ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        foreach (var name in after.Keys.Where(k => !before.ContainsKey(k)))
        {
            return $"Registry entry {name} was added.";
        }

        foreach (var name in before.Keys.Where(k => !after.ContainsKey(k)))
        {
            return $"Registry entry {name} was removed.";
        }

        foreach (var (name, stamp) in before)
        {
            var now = after[name];
            if (now.Length != stamp.Length || now.LastWriteTimeUtc != stamp.LastWriteTimeUtc)
            {
                return $"Registry entry {name} was modified.";
            }
        }

        return null;
    }
}
