namespace EgsLibraryImporter.Core;

/// <summary>
/// Locations of the Epic system data the importer reads. Nothing in the core hardcodes these paths;
/// callers pass an instance, normally created by <see cref="CreateDefault"/>.
/// </summary>
/// <param name="EoshInstalledItemsDir">EOSH registry folder holding <c>*.egi</c> files and <c>Revision.json</c>.</param>
/// <param name="CatalogCachePath">Launcher catalog cache (<c>catcache.bin</c>).</param>
public sealed record EpicPaths(string EoshInstalledItemsDir, string CatalogCachePath)
{
    public const string RevisionFileName = "Revision.json";

    public string EoshRevisionFilePath => Path.Combine(EoshInstalledItemsDir, RevisionFileName);

    /// <summary>Builds paths from the Epic data root, i.e. the folder that is <c>%ProgramData%\Epic</c> by default.</summary>
    public static EpicPaths FromEpicDataRoot(string epicDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(epicDataRoot);
        return new EpicPaths(
            Path.Combine(epicDataRoot, "EpicOnlineServicesShared", "InstallHelper", "InstalledItems"),
            Path.Combine(epicDataRoot, "EpicGamesLauncher", "Data", "Catalog", "catcache.bin"));
    }

    public static EpicPaths FromProgramData(string programDataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programDataDir);
        return FromEpicDataRoot(Path.Combine(programDataDir, "Epic"));
    }

    public static EpicPaths CreateDefault()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(programData))
        {
            throw new InvalidOperationException("The ProgramData folder could not be resolved.");
        }

        return FromProgramData(programData);
    }
}
