using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EgsLibraryImporter.Core.Catalog;

/// <summary>
/// Reads <c>catcache.bin</c>: base64 text of a JSON array of catalog items.
/// Missing or unreadable files produce an unavailable <see cref="GameCatalog"/>, not an exception.
/// </summary>
public static class CatalogReader
{
    /// <summary>Largest catalog cache file that is read.</summary>
    public const int MaxFileSize = 64 * 1024 * 1024;

    /// <summary>Largest number of catalog items accepted in the JSON array.</summary>
    public const int MaxItemCount = 100_000;

    private static readonly SearchValues<byte> AsciiWhitespace = SearchValues.Create(" \t\r\n"u8);

    public static GameCatalog Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return GameCatalog.Unavailable(path, CatalogState.NotFound, "Catalog cache file was not found.");
        }

        byte[] bytes;
        try
        {
            bytes = BoundedFile.ReadAllBytes(path, MaxFileSize);
        }
        catch (FileTooLargeException)
        {
            return GameCatalog.Unavailable(path, CatalogState.Unreadable, $"Catalog cache file is larger than {MaxFileSize} bytes; it is not read.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return GameCatalog.Unavailable(path, CatalogState.Unreadable, "Catalog cache file cannot be read: " + ex.Message);
        }

        return ParseUtf8InPlace(bytes, path);
    }

    public static Task<GameCatalog> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Task.Run(() => Load(path), cancellationToken);
    }

    public static GameCatalog Parse(string base64Text, string sourcePath = "")
    {
        ArgumentNullException.ThrowIfNull(base64Text);
        return ParseUtf8InPlace(Encoding.UTF8.GetBytes(base64Text), sourcePath);
    }

    private static GameCatalog ParseUtf8InPlace(byte[] bytes, string sourcePath)
    {
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var base64 = StripWhitespaceInPlace(bytes.AsSpan(start));
        if (Base64.DecodeFromUtf8InPlace(base64, out var bytesWritten) != OperationStatus.Done)
        {
            return GameCatalog.Unavailable(sourcePath, CatalogState.Unreadable, "Catalog cache is not valid base64.");
        }

        try
        {
            using var document = JsonDocument.Parse(bytes.AsMemory(start, bytesWritten));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return GameCatalog.Unavailable(sourcePath, CatalogState.Unreadable, "Catalog cache JSON is not an array.");
            }

            if (document.RootElement.GetArrayLength() > MaxItemCount)
            {
                return GameCatalog.Unavailable(
                    sourcePath,
                    CatalogState.Unreadable,
                    string.Create(CultureInfo.InvariantCulture, $"Catalog cache has more than {MaxItemCount} items; it is not read."));
            }

            var items = new List<CatalogItem>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.Object)
                {
                    items.Add(ReadItem(element));
                }
            }

            return GameCatalog.Available(sourcePath, items);
        }
        catch (JsonException)
        {
            return GameCatalog.Unavailable(sourcePath, CatalogState.Unreadable, "Catalog cache does not contain valid JSON.");
        }
    }

    private static Span<byte> StripWhitespaceInPlace(Span<byte> buffer)
    {
        var firstWhitespace = buffer.IndexOfAny(AsciiWhitespace);
        if (firstWhitespace < 0)
        {
            return buffer;
        }

        var write = firstWhitespace;
        for (var read = firstWhitespace + 1; read < buffer.Length; read++)
        {
            var value = buffer[read];
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                buffer[write++] = value;
            }
        }

        return buffer[..write];
    }

    private static CatalogItem ReadItem(JsonElement item)
    {
        var appIds = new List<string>();
        if (item.TryGetProperty("releaseInfo", out var releases) && releases.ValueKind == JsonValueKind.Array)
        {
            foreach (var release in releases.EnumerateArray())
            {
                var appId = GetString(release, "appId");
                if (appId.Length > 0)
                {
                    appIds.Add(appId);
                }
            }
        }

        var categories = new List<string>();
        if (item.TryGetProperty("categories", out var categoryArray) && categoryArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var category in categoryArray.EnumerateArray())
            {
                var path = GetString(category, "path");
                if (path.Length > 0)
                {
                    categories.Add(path);
                }
            }
        }

        // mainGameItem is { "id": ..., "namespace": ... }; both are empty strings for items that are not add-ons.
        string? mainGameId = null, mainGameNamespace = null;
        if (item.TryGetProperty("mainGameItem", out var mainGame) && mainGame.ValueKind == JsonValueKind.Object)
        {
            mainGameId = NullIfBlank(GetString(mainGame, "id"));
            mainGameNamespace = NullIfBlank(GetString(mainGame, "namespace"));
        }

        return new CatalogItem(
            GetString(item, "id"),
            GetString(item, "namespace"),
            GetString(item, "title"),
            appIds,
            categories)
        {
            MainGameItemId = mainGameId,
            MainGameNamespace = mainGameNamespace,
        };
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
