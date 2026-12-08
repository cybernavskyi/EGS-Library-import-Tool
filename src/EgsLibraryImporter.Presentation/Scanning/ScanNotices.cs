using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Presentation.Scanning;

/// <summary>Messages about a finished scan, chosen from the result's data (never from the wording of its texts).</summary>
public static class ScanNotices
{
    public static IReadOnlyList<Notification> Build(ScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var notices = new List<Notification>();

        var eglv2 = result.Launcher == LauncherKind.Eglv2;
        if (!result.RegistryAvailable)
        {
            // No launcher found at all reads like an EOSH registry that is missing: the same notice as before.
            notices.Add(eglv2
                ? UiText.Eglv2ListUnavailableNotice(result.RegistryDirectory, result.Eglv2?.Error)
                : UiText.RegistryUnavailableNotice(result.RegistryDirectory));
        }
        else if (result.UnreadableRegistryEntries.Count > 0)
        {
            notices.Add(eglv2
                ? UiText.Eglv2UnreadableItemsNotice(result.UnreadableRegistryEntries)
                : UiText.UnreadableEntriesNotice(result.UnreadableRegistryEntries));
        }

        if (result.CatalogState != CatalogState.Available)
        {
            // The new launcher keeps no catalog this program reads: opening it does not help, so no advice to do so.
            notices.Add(eglv2
                ? UiText.Eglv2CatalogNotice(result.CatalogState, result.CatalogError, result.CatalogPath)
                : UiText.CatalogNotice(result.CatalogState, result.CatalogError, result.CatalogPath));
        }

        var pending = result.Games.Count(g => g.Status == GameStatus.PendingLauncherImport);
        if (pending > 0)
        {
            notices.Add(UiText.PendingLauncherImportNotice(pending));
        }

        foreach (var issue in result.RootIssues)
        {
            notices.Add(UiText.RootIssueNotice(issue));
        }

        if (result.InaccessiblePaths.Count > 0)
        {
            notices.Add(UiText.InaccessibleNotice(result.InaccessiblePaths));
        }

        if (result.SkippedFolderCount > 0)
        {
            notices.Add(UiText.SkippedNotice(result.SkippedFolderCount, result.DepthLimitSkippedCount, result.SkippedFolders));
        }

        // Only when at least one folder was really searched; otherwise the folder messages above explain it.
        if (result.Games.Count == 0 && result.Roots.Count > 0)
        {
            notices.Add(UiText.NoGamesNotice);
        }

        if (result.Warnings.Count > 0)
        {
            notices.Add(UiText.ScanWarningsNotice(result.Warnings));
        }

        return notices;
    }
}
