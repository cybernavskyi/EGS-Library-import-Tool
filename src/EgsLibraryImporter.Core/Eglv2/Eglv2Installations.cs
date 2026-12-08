using System.Globalization;
using System.Text;
using System.Text.Json;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Eglv2;

/// <summary>One live installation of the new launcher's <c>installations.jsonl</c> (the last line of its id, not deleted).</summary>
/// <param name="InstallationId">The id of the installation (32 hex characters in real data; the manifest's file name).</param>
/// <param name="Dir">Folder of the installation.</param>
/// <param name="Namespace">Catalog namespace.</param>
/// <param name="ItemId">Catalog item id.</param>
/// <param name="ArtifactId">App name (catalog asset name).</param>
/// <param name="ParentInstallationId">Set for an add-on (DLC): the installation of its game.</param>
public sealed record Eglv2Installation(
    string InstallationId,
    string Dir,
    string Namespace,
    string ItemId,
    string ArtifactId,
    string? ParentInstallationId,
    bool Complete,
    string Version)
{
    public bool IsAddOn => !string.IsNullOrEmpty(ParentInstallationId);
}

/// <summary>
/// Read-only view of the new launcher's <c>installations.jsonl</c>: a journal of JSON lines. The first line is a header
/// <c>{"version":1,"writtenAt":...,"entries":N}</c>; every other line is an installation, or a tombstone
/// <c>{"installationId":...,"deleted":true}</c>. The last line of an id wins. Unknown fields are ignored.
/// </summary>
public sealed record Eglv2InstallationsSnapshot
{
    public required string FilePath { get; init; }

    public bool FileExists { get; init; }

    /// <summary>Set when the list cannot be used (missing, unreadable, too large, a broken line, unknown version).</summary>
    public string? Error { get; init; }

    public bool IsReadable => Error is null;

    /// <summary>Header version, when the file has a header.</summary>
    public int? Version { get; init; }

    /// <summary>Live installations in the order of their last line.</summary>
    public IReadOnlyList<Eglv2Installation> Installations { get; init; } = [];

    /// <summary>Size of the file when it was read; -1 when unknown.</summary>
    public long Length { get; init; } = -1;

    /// <summary>Last write time when it was read.</summary>
    public DateTime LastWriteTimeUtc { get; init; }

    /// <summary>Lower-case hex SHA-256 of the bytes that were read; null when not read.</summary>
    public string? Sha256 { get; init; }

    /// <summary>The live installation with this id (case-insensitive), or null.</summary>
    public Eglv2Installation? Find(string installationId) =>
        Installations.FirstOrDefault(i => string.Equals(i.InstallationId, installationId, StringComparison.OrdinalIgnoreCase));
}

public static class Eglv2InstallationsReader
{
    /// <summary>The newest header version that is understood.</summary>
    public const int SupportedVersion = 1;

    /// <summary>Largest list that is read (real lists are a few KB).</summary>
    public const int MaxFileSize = 16 * 1024 * 1024;

    /// <summary>Suffix of the previous list the launcher keeps while it rewrites <c>installations.jsonl</c>.</summary>
    public const string PreviousSuffix = ".prev";

    /// <summary>
    /// Reads the list. Never throws for file problems: they are reported in <see cref="Eglv2InstallationsSnapshot.Error"/>.
    /// When the list is missing but its folder exists, the list is empty (a launcher that has no games yet), unless the
    /// previous list <c>installations.jsonl.prev</c> exists: then the launcher stopped while rewriting it, and the list
    /// counts as unreadable.
    /// </summary>
    public static Eglv2InstallationsSnapshot Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        long length = -1;
        var lastWrite = DateTime.MinValue;
        byte[] bytes;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                if (!Directory.Exists(Path.GetDirectoryName(path)))
                {
                    return new Eglv2InstallationsSnapshot { FilePath = path, Error = "The new launcher's installations list was not found." };
                }

                if (File.Exists(path + PreviousSuffix))
                {
                    return new Eglv2InstallationsSnapshot
                    {
                        FilePath = path,
                        Error = "The new launcher's installations list is missing while its previous copy (installations.jsonl.prev) exists; "
                                + "the launcher may have stopped while rewriting it.",
                    };
                }

                // A launcher that has not registered any game yet.
                return new Eglv2InstallationsSnapshot { FilePath = path };
            }

            length = info.Length;
            lastWrite = info.LastWriteTimeUtc;
            bytes = BoundedFile.ReadAllBytes(path, MaxFileSize);
        }
        catch (FileTooLargeException)
        {
            return new Eglv2InstallationsSnapshot
            {
                FilePath = path,
                FileExists = true,
                Length = length,
                LastWriteTimeUtc = lastWrite,
                Error = $"The installations list is larger than {MaxFileSize} bytes; it is not read.",
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Eglv2InstallationsSnapshot
            {
                FilePath = path,
                FileExists = File.Exists(path),
                Length = length,
                LastWriteTimeUtc = lastWrite,
                Error = "The installations list cannot be read: " + ex.Message,
            };
        }

        return Parse(bytes, path) with { FileExists = true, Length = length, LastWriteTimeUtc = lastWrite };
    }

    /// <summary>Parses the bytes of a list. Problems are reported in <see cref="Eglv2InstallationsSnapshot.Error"/>.</summary>
    public static Eglv2InstallationsSnapshot Parse(ReadOnlySpan<byte> bytes, string path)
    {
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        Eglv2InstallationsSnapshot Fail(string error) => new() { FilePath = path, FileExists = true, Error = error, Sha256 = sha };

        string text;
        try
        {
            text = JsonText.StrictUtf8.GetString(JsonText.StripUtf8Bom(bytes.ToArray()).Span);
        }
        catch (DecoderFallbackException)
        {
            return Fail("The installations list is not valid UTF-8.");
        }

        var live = new Dictionary<string, (int Order, Eglv2Installation Installation)>(StringComparer.OrdinalIgnoreCase);
        int? version = null;
        var lineNumber = 0;
        var first = true;
        var order = 0;
        foreach (var rawLine in text.Split('\n'))
        {
            lineNumber++;
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"Line {lineNumber} of the installations list is not valid JSON."));
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return Fail(string.Create(CultureInfo.InvariantCulture, $"Line {lineNumber} of the installations list is not a JSON object."));
                }

                var hasId = root.TryGetProperty("installationId", out var idElement);
                if (first && !hasId)
                {
                    first = false;
                    if (!root.TryGetProperty("version", out var versionElement)
                        || versionElement.ValueKind != JsonValueKind.Number
                        || !versionElement.TryGetInt32(out var headerVersion))
                    {
                        return Fail("The header of the installations list has no version number.");
                    }

                    if (headerVersion != SupportedVersion)
                    {
                        return Fail(string.Create(CultureInfo.InvariantCulture, $"The installations list has version {headerVersion}; only version {SupportedVersion} is understood."));
                    }

                    version = headerVersion;
                    continue;
                }

                first = false;
                if (!hasId || idElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idElement.GetString()))
                {
                    return Fail(string.Create(CultureInfo.InvariantCulture, $"Line {lineNumber} of the installations list has no installation id."));
                }

                var id = idElement.GetString()!;
                if (root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
                {
                    live.Remove(id);
                    continue;
                }

                var installation = new Eglv2Installation(
                    id,
                    StringOf(root, "dir"),
                    StringOf(root, "namespace"),
                    StringOf(root, "itemId"),
                    StringOf(root, "artifactId"),
                    root.TryGetProperty("parentInstallationId", out var parent) && parent.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(parent.GetString())
                        ? parent.GetString()
                        : null,
                    !root.TryGetProperty("complete", out var complete) || complete.ValueKind != JsonValueKind.False,
                    StringOf(root, "version"));
                live.Remove(id);
                live[id] = (order++, installation);
            }
        }

        return new Eglv2InstallationsSnapshot
        {
            FilePath = path,
            FileExists = true,
            Version = version,
            Installations = live.Values.OrderBy(v => v.Order).Select(v => v.Installation).ToList(),
            Sha256 = sha,
        };
    }

    private static string StringOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
}
