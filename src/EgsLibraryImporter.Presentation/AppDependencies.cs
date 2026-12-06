using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Settings;

namespace EgsLibraryImporter.Presentation;

/// <summary>Everything the window logic needs from outside; the window (or a test) creates it.</summary>
public sealed record AppDependencies
{
    /// <summary>Where the importer reads and writes; its <see cref="ImportSettings.Paths"/> are the Epic data paths.</summary>
    public required ImportSettings ImportSettings { get; init; }

    /// <summary>Launcher, Recycle Bin and clock.</summary>
    public required ImportServices Services { get; init; }

    public required IUserSettingsStore SettingsStore { get; init; }

    public ScanOptions ScanOptions { get; init; } = new();

    /// <summary>The Epic data paths (taken from <see cref="ImportSettings"/>, so the two can never disagree).</summary>
    public EpicPaths Paths => ImportSettings.Paths;

    /// <summary>
    /// Test seam: creates the import service of one operation (tests switch on its fault injection). Null in the
    /// application: every operation gets <c>new ImportService(ImportSettings, Services)</c>.
    /// </summary>
    internal Func<ImportSettings, ImportServices, ImportService>? ImportServiceFactory { get; init; }

    /// <summary>A new import service for one operation.</summary>
    internal ImportService CreateImportService() =>
        ImportServiceFactory?.Invoke(ImportSettings, Services) ?? new ImportService(ImportSettings, Services);
}
