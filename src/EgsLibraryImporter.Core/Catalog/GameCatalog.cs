namespace EgsLibraryImporter.Core.Catalog;

/// <summary>An item of the launcher catalog cache.</summary>
/// <param name="AppIds">Values of <c>releaseInfo[].appId</c> (the AppName / artifact id).</param>
/// <param name="CategoryPaths">Values of <c>categories[].path</c>.</param>
public sealed record CatalogItem(
    string Id,
    string Namespace,
    string Title,
    IReadOnlyList<string> AppIds,
    IReadOnlyList<string> CategoryPaths)
{
    /// <summary>
    /// <c>mainGameItem.id</c>: the catalog item of the base game when this item is an add-on (DLC). Null when the
    /// field is missing, not an object, or empty (the cache writes empty strings for items that are not add-ons).
    /// </summary>
    public string? MainGameItemId { get; init; }

    /// <summary><c>mainGameItem.namespace</c>; null when missing or empty.</summary>
    public string? MainGameNamespace { get; init; }
}

public enum CatalogState
{
    Available,
    NotFound,
    Unreadable,
}

/// <summary>Loaded launcher catalog, or the reason it is unavailable. Never throws on lookups.</summary>
public sealed class GameCatalog
{
    private readonly Dictionary<string, CatalogItem> _byAppId;
    private readonly Dictionary<(string Namespace, string Id), CatalogItem> _byItem;

    private GameCatalog(string sourcePath, CatalogState state, string? error, IReadOnlyList<CatalogItem> items)
    {
        SourcePath = sourcePath;
        State = state;
        Error = error;
        Items = items;
        _byAppId = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        _byItem = new Dictionary<(string, string), CatalogItem>(ItemKeyComparer.Instance);
        foreach (var item in items)
        {
            foreach (var appId in item.AppIds)
            {
                // First occurrence wins: the cache lists items in a stable order.
                _byAppId.TryAdd(appId, item);
            }

            if (!string.IsNullOrWhiteSpace(item.Namespace) && !string.IsNullOrWhiteSpace(item.Id))
            {
                _byItem.TryAdd((item.Namespace, item.Id), item);
            }
        }
    }

    public string SourcePath { get; }

    public CatalogState State { get; }

    /// <summary>Human-readable reason when the catalog is unavailable.</summary>
    public string? Error { get; }

    public bool IsAvailable => State == CatalogState.Available;

    public IReadOnlyList<CatalogItem> Items { get; }

    public CatalogItem? FindByAppId(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return null;
        }

        return _byAppId.GetValueOrDefault(appId);
    }

    /// <summary>The item with this namespace and item id (compared case-insensitively), or null.</summary>
    public CatalogItem? FindByItem(string? catalogNamespace, string? itemId)
    {
        if (string.IsNullOrWhiteSpace(catalogNamespace) || string.IsNullOrWhiteSpace(itemId))
        {
            return null;
        }

        return _byItem.GetValueOrDefault((catalogNamespace, itemId));
    }

    public static GameCatalog Unavailable(string sourcePath, CatalogState state, string error)
    {
        if (state == CatalogState.Available)
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        return new GameCatalog(sourcePath, state, error, []);
    }

    internal static GameCatalog Available(string sourcePath, IReadOnlyList<CatalogItem> items) =>
        new(sourcePath, CatalogState.Available, null, items);

    private sealed class ItemKeyComparer : IEqualityComparer<(string Namespace, string Id)>
    {
        public static readonly ItemKeyComparer Instance = new();

        public bool Equals((string Namespace, string Id) x, (string Namespace, string Id) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Namespace, y.Namespace)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Id, y.Id);

        public int GetHashCode((string Namespace, string Id) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Namespace),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Id));
    }
}
