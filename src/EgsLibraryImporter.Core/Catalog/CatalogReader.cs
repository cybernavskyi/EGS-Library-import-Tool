using System.Text.Json;

namespace EgsLibraryImporter.Core.Catalog;

/// <summary>
/// Reads <c>catcache.bin</c>: base64 text of a JSON array of catalog items.
/// Missing or unreadable files produce an unavailable <see cref="GameCatalog"/>, not an exception.
/// </summary>
public static class CatalogReader
{
    /// <summary>Largest catalog cache file that is read.</summary>
    public const int MaxFileSize = 256 * 1024 * 1024;

    public static GameCatalog Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return GameCatalog.Unavailable(path, CatalogState.NotFound, "Catalog cache file was not found.");
        }

        string text;
        try
        {
            var bytes = BoundedFile.ReadAllBytes(path, MaxFileSize);
            text = new System.Text.UTF8Encoding(false).GetString(Eosh.JsonText.StripUtf8Bom(bytes).Span);
        }
        catch (FileTooLargeException)
        {
            return GameCatalog.Unavailable(path, CatalogState.Unreadable, $"Catalog cache file is larger than {MaxFileSize} bytes; it is not read.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return GameCatalog.Unavailable(path, CatalogState.Unreadable, "Catalog cache file cannot be read: " + ex.Message);
        }

        return Parse(text, path);
    }

    public static Task<GameCatalog> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Task.Run(() => Load(path), cancellationToken);
    }

    public static GameCatalog Parse(string base64Text, string sourcePath = "")
    {
        ArgumentNullException.ThrowIfNull(base64Text);

        byte[] json;
        try
        {
            json = Convert.FromBase64String(base64Text.Trim());
        }
        catch (FormatException)
        {
            return GameCatalog.Unavailable(sourcePath, CatalogState.Unreadable, "Catalog cache is not valid base64.");
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return GameCatalog.Unavailable(sourcePath, CatalogState.Unreadable, "Catalog cache JSON is not an array.");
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
