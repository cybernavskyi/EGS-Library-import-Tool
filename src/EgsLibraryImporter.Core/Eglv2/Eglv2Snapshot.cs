using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Eglv2;

/// <summary>An <c>.item</c> file waiting in the <c>Manifests</c> folder for the new launcher to import it.</summary>
public sealed record PendingItem(string FilePath, ItemSummary? Item, string? Error)
{
    public long Length { get; init; } = -1;

    public DateTime LastWriteTimeUtc { get; init; }

    /// <summary>The file name without <c>.item</c> (the installation id it is meant for).</summary>
    public string FileId => Path.GetFileNameWithoutExtension(FilePath);

    public bool IsReadable => Item is not null;
}

/// <summary>What the new launcher knows now: its list of installations and the <c>.item</c> files waiting to be imported.</summary>
public sealed record Eglv2Snapshot
{
    public required Eglv2InstallationsSnapshot Installations { get; init; }

    public required string ManifestsDirectory { get; init; }

    public bool ManifestsDirectoryExists { get; init; }

    /// <summary>Set when the <c>Manifests</c> folder exists but cannot be listed.</summary>
    public string? ManifestsDirectoryError { get; init; }

    public IReadOnlyList<PendingItem> PendingItems { get; init; } = [];

    /// <summary>Both the list and the <c>Manifests</c> folder could be read.</summary>
    public bool IsReadable => Installations.IsReadable && ManifestsDirectoryError is null;

    /// <summary>Why the launcher's state cannot be used, or null.</summary>
    public string? Error => Installations.Error ?? ManifestsDirectoryError;
}

public static class Eglv2SnapshotReader
{
    /// <exception cref="ArgumentException">The paths do not name the new launcher's folders.</exception>
    public static Eglv2Snapshot Read(EpicPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Eglv2InstallationsPath is not { } list || paths.LauncherManifestsDir is not { } manifests)
        {
            throw new ArgumentException("The paths do not name the new launcher's data.", nameof(paths));
        }

        var installations = Eglv2InstallationsReader.Read(list);
        if (!Directory.Exists(manifests))
        {
            return new Eglv2Snapshot { Installations = installations, ManifestsDirectory = manifests };
        }

        List<FileInfo> files;
        try
        {
            files = new DirectoryInfo(manifests)
                .EnumerateFiles("*" + ItemSerializer.FileExtension, SearchOption.TopDirectoryOnly)
                .Where(f => f.Extension.Equals(ItemSerializer.FileExtension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Eglv2Snapshot
            {
                Installations = installations,
                ManifestsDirectory = manifests,
                ManifestsDirectoryExists = true,
                ManifestsDirectoryError = "The launcher's Manifests folder cannot be listed: " + ex.Message,
            };
        }

        return new Eglv2Snapshot
        {
            Installations = installations,
            ManifestsDirectory = manifests,
            ManifestsDirectoryExists = true,
            PendingItems = files.Select(ReadItem).ToList(),
        };
    }

    public static PendingItem ReadItem(FileInfo file)
    {
        try
        {
            return new PendingItem(file.FullName, ItemSerializer.ReadFile(file.FullName), null) { Length = file.Length, LastWriteTimeUtc = file.LastWriteTimeUtc };
        }
        catch (EoshFormatException ex)
        {
            return new PendingItem(file.FullName, null, ex.Message) { Length = file.Length, LastWriteTimeUtc = file.LastWriteTimeUtc };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new PendingItem(file.FullName, null, "The .item cannot be read: " + ex.Message);
        }
    }
}

/// <summary>Name, size and time of one <c>.item</c> file.</summary>
public sealed record ItemFileStamp(string FileName, long Length, DateTime LastWriteTimeUtc);

/// <summary>
/// What the new launcher's state looked like when a plan was built: the list's size, time and checksum, and the
/// <c>.item</c> files of the <c>Manifests</c> folder. Used to detect any change before writing.
/// </summary>
public sealed class Eglv2Fingerprint
{
    private Eglv2Fingerprint(string? listSha256, long listLength, DateTime listTime, IReadOnlyList<ItemFileStamp> items, string? error)
    {
        ListSha256 = listSha256;
        ListLength = listLength;
        ListLastWriteTimeUtc = listTime;
        Items = items;
        Error = error;
    }

    public string? ListSha256 { get; }

    public long ListLength { get; }

    public DateTime ListLastWriteTimeUtc { get; }

    public IReadOnlyList<ItemFileStamp> Items { get; }

    public string? Error { get; }

    public static Eglv2Fingerprint FromSnapshot(Eglv2Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Eglv2Fingerprint(
            snapshot.Installations.Sha256,
            snapshot.Installations.Length,
            snapshot.Installations.LastWriteTimeUtc,
            snapshot.PendingItems
                .Select(i => new ItemFileStamp(Path.GetFileName(i.FilePath), i.Length, i.LastWriteTimeUtc))
                .OrderBy(i => i.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            snapshot.Error);
    }

    public static Eglv2Fingerprint Capture(EpicPaths paths) => FromSnapshot(Eglv2SnapshotReader.Read(paths));

    /// <summary>
    /// The first difference to <paramref name="current"/>, or null when both are equal. <c>.item</c> files named in
    /// <paramref name="ignoredFileNames"/> (files the caller wrote itself) are not compared.
    /// </summary>
    public string? DescribeDifference(Eglv2Fingerprint current, IReadOnlyCollection<string>? ignoredFileNames = null)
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

        if (!string.Equals(ListSha256, current.ListSha256, StringComparison.Ordinal)
            || ListLength != current.ListLength
            || ListLastWriteTimeUtc != current.ListLastWriteTimeUtc)
        {
            return "The new launcher's installations list has changed.";
        }

        var ignored = new HashSet<string>(ignoredFileNames ?? [], StringComparer.OrdinalIgnoreCase);
        var before = Items.Where(i => !ignored.Contains(i.FileName)).ToDictionary(i => i.FileName, StringComparer.OrdinalIgnoreCase);
        var after = current.Items.Where(i => !ignored.Contains(i.FileName)).ToDictionary(i => i.FileName, StringComparer.OrdinalIgnoreCase);
        foreach (var name in after.Keys.Where(k => !before.ContainsKey(k)))
        {
            return $"The .item file {name} was added to the Manifests folder.";
        }

        foreach (var name in before.Keys.Where(k => !after.ContainsKey(k)))
        {
            return $"The .item file {name} was removed from the Manifests folder.";
        }

        foreach (var (name, stamp) in before)
        {
            var now = after[name];
            if (now.Length != stamp.Length || now.LastWriteTimeUtc != stamp.LastWriteTimeUtc)
            {
                return $"The .item file {name} was modified.";
            }
        }

        return null;
    }
}
