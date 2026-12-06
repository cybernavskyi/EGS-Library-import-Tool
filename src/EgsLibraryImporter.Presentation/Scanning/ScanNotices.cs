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

        if (!result.RegistryAvailable)
        {
            notices.Add(UiText.RegistryUnavailableNotice(result.RegistryDirectory));
        }
        else if (result.UnreadableRegistryEntries.Count > 0)
        {
            notices.Add(UiText.UnreadableEntriesNotice(result.UnreadableRegistryEntries));
        }

        if (result.CatalogState != CatalogState.Available)
        {
            notices.Add(UiText.CatalogNotice(result.CatalogState, result.CatalogError, result.CatalogPath));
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
