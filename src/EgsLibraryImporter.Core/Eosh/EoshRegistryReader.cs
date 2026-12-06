using System.Text.Json;

namespace EgsLibraryImporter.Core.Eosh;

/// <summary>Result of reading one <c>.egi</c> file: either a record or a typed error.</summary>
public sealed record EgiEntry(string FilePath, EgiRecord? Record, EoshErrorKind? ErrorKind, string? Error)
{
    public bool IsValid => Record is not null;

    /// <summary>File size when the entry was read; -1 when unknown.</summary>
    public long Length { get; init; } = -1;

    /// <summary>Last write time when the entry was read; <see cref="DateTime.MinValue"/> when unknown.</summary>
    public DateTime LastWriteTimeUtc { get; init; }
}

/// <summary>Read-only snapshot of the EOSH registry folder.</summary>
public sealed record EoshRegistrySnapshot
{
    public required string DirectoryPath { get; init; }

    public required bool DirectoryExists { get; init; }

    /// <summary>Set when the folder exists but could not be listed.</summary>
    public string? DirectoryError { get; init; }

    /// <summary>Content of <c>Revision.json</c>, or null when it is missing or invalid.</summary>
    public EoshRevision? Revision { get; init; }

    public string? RevisionError { get; init; }

    /// <summary>Raw bytes of <c>Revision.json</c> as read (tiny, no secrets), or null when it could not be read.</summary>
    public byte[]? RevisionFileBytes { get; init; }

    public required IReadOnlyList<EgiEntry> Entries { get; init; }

    public IEnumerable<EgiEntry> ValidEntries => Entries.Where(e => e.Record is not null);
}

public static class EoshRegistryReader
{
    /// <summary>Largest <c>.egi</c> file that is read (real entries are a few KB).</summary>
    public const int MaxEgiFileSize = 1024 * 1024;

    /// <summary>Largest <c>Revision.json</c> that is read (real files are about 50 bytes).</summary>
    public const int MaxRevisionFileSize = 4 * 1024;

    /// <summary>Largest <c>.mancpn</c> file that is read (real files are about 150 bytes).</summary>
    public const int MaxMancpnFileSize = 64 * 1024;

    public static EoshRegistrySnapshot Read(string installedItemsDir, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(installedItemsDir);

        if (!Directory.Exists(installedItemsDir))
        {
            return new EoshRegistrySnapshot
            {
                DirectoryPath = installedItemsDir,
                DirectoryExists = false,
                RevisionError = "Registry folder was not found.",
                Entries = [],
            };
        }

        EoshRevision? revision = null;
        string? revisionError = null;
        byte[]? revisionBytes = null;
        var revisionPath = Path.Combine(installedItemsDir, EpicPaths.RevisionFileName);
        try
        {
            revisionBytes = BoundedFile.ReadAllBytes(revisionPath, MaxRevisionFileSize);
            revision = ParseRevision(revisionBytes);
        }
        catch (FileTooLargeException)
        {
            revisionError = $"Revision.json is larger than {MaxRevisionFileSize} bytes.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            revisionError = "Revision.json cannot be read: " + ex.Message;
        }
        catch (EoshFormatException ex)
        {
            revisionError = ex.Message;
        }

        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(installedItemsDir, "*.egi", SearchOption.TopDirectoryOnly)
                .Where(f => string.Equals(Path.GetExtension(f), ".egi", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new EoshRegistrySnapshot
            {
                DirectoryPath = installedItemsDir,
                DirectoryExists = true,
                DirectoryError = "Registry folder cannot be listed: " + ex.Message,
                Revision = revision,
                RevisionError = revisionError,
                RevisionFileBytes = revisionBytes,
                Entries = [],
            };
        }

        var entries = new List<EgiEntry>(files.Count);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.Add(ReadEntry(file));
        }

        return new EoshRegistrySnapshot
        {
            DirectoryPath = installedItemsDir,
            DirectoryExists = true,
            Revision = revision,
            RevisionError = revisionError,
            RevisionFileBytes = revisionBytes,
            Entries = entries,
        };
    }

    public static EgiEntry ReadEntry(string path)
    {
        byte[] bytes;
        long length = -1;
        var lastWrite = DateTime.MinValue;
        try
        {
            var info = new FileInfo(path);
            length = info.Length;
            lastWrite = info.LastWriteTimeUtc;
            bytes = BoundedFile.ReadAllBytes(path, MaxEgiFileSize);
        }
        catch (FileTooLargeException)
        {
            return new EgiEntry(path, null, EoshErrorKind.TooLarge, $"Registry entry is larger than {MaxEgiFileSize} bytes; it is not read.")
            {
                Length = length,
                LastWriteTimeUtc = lastWrite,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new EgiEntry(path, null, EoshErrorKind.IoError, "Registry entry cannot be read: " + ex.Message)
            {
                Length = length,
                LastWriteTimeUtc = lastWrite,
            };
        }

        try
        {
            return new EgiEntry(path, EgiSerializer.Parse(bytes), null, null) { Length = length, LastWriteTimeUtc = lastWrite };
        }
        catch (EoshFormatException ex)
        {
            return new EgiEntry(path, null, ex.Kind, ex.Message) { Length = length, LastWriteTimeUtc = lastWrite };
        }
    }

    /// <exception cref="EoshFormatException">The file is missing, unreadable or malformed.</exception>
    public static EoshRevision ReadRevisionFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, MaxRevisionFileSize);
        }
        catch (FileTooLargeException)
        {
            throw new EoshFormatException(EoshErrorKind.TooLarge, $"Revision.json is larger than {MaxRevisionFileSize} bytes.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new EoshFormatException(EoshErrorKind.IoError, "Revision.json cannot be read: " + ex.Message);
        }

        return ParseRevision(bytes);
    }

    /// <summary>Parses <c>{"timestamp":&lt;int64&gt;,"number":&lt;int64&gt;}</c>.</summary>
    public static EoshRevision ParseRevision(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = JsonText.ParseDocument(utf8Json, "Revision.json");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new EoshFormatException(EoshErrorKind.InvalidStructure, "Revision.json root is not a JSON object.");
        }

        return new EoshRevision(RequiredInt64(root, "timestamp"), RequiredInt64(root, "number"));
    }

    private static long RequiredInt64(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var number))
        {
            return number;
        }

        throw new EoshFormatException(
            EoshErrorKind.InvalidStructure,
            $"Revision.json field '{name}' is missing or is not an integer.");
    }
}
