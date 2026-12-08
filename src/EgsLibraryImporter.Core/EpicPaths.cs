using EgsLibraryImporter.Core.Eglv2;

namespace EgsLibraryImporter.Core;

/// <summary>Which Epic Games Launcher the importer works with.</summary>
public enum LauncherKind
{
    /// <summary>Neither the data of the new launcher nor the EOSH registry folder was found.</summary>
    None,

    /// <summary>The old launcher: EOSH registry (<c>InstalledItems\*.egi</c> + <c>Revision.json</c>).</summary>
    Eosh,

    /// <summary>
    /// The new launcher (eglv2): its own list <c>installations.jsonl</c> (read only); games are registered through
    /// <c>.item</c> files in the old launcher's <c>Manifests</c> folder, which it imports when it starts.
    /// </summary>
    Eglv2,
}

/// <summary>
/// Locations of the Epic system data the importer reads. Nothing in the core hardcodes these paths;
/// callers pass an instance, normally created by <see cref="CreateDefault"/>.
/// </summary>
/// <param name="EoshInstalledItemsDir">EOSH registry folder holding <c>*.egi</c> files and <c>Revision.json</c>.</param>
/// <param name="CatalogCachePath">Launcher catalog cache (<c>catcache.bin</c>).</param>
public sealed record EpicPaths(string EoshInstalledItemsDir, string CatalogCachePath)
{
    public const string RevisionFileName = "Revision.json";

    /// <summary>Folder name of the new launcher's data under <c>%LOCALAPPDATA%</c> (and under a test Epic data root).</summary>
    public const string Eglv2FolderName = "com.epicgames.eglv2";

    /// <summary>The new launcher's list of installations.</summary>
    public const string Eglv2InstallationsFileName = "installations.jsonl";

    public string EoshRevisionFilePath => Path.Combine(EoshInstalledItemsDir, RevisionFileName);

    /// <summary>
    /// Data folder of the new launcher (<c>%LOCALAPPDATA%\com.epicgames.eglv2</c>); null when the new launcher is not
    /// considered at all.
    /// </summary>
    public string? Eglv2DataDir { get; init; }

    /// <summary>
    /// The old launcher's <c>Manifests</c> folder (<c>%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests</c>): the new
    /// launcher imports <c>&lt;InstallationGuid&gt;.item</c> files from it when it starts. Null when unknown.
    /// </summary>
    public string? LauncherManifestsDir { get; init; }

    /// <summary><c>installations.jsonl</c> of the new launcher; null when <see cref="Eglv2DataDir"/> is null.</summary>
    public string? Eglv2InstallationsPath => Eglv2DataDir is null ? null : Path.Combine(Eglv2DataDir, Eglv2InstallationsFileName);

    /// <summary>The new launcher's previous list, kept next to <c>installations.jsonl</c> while it rewrites it.</summary>
    public string? Eglv2PreviousInstallationsPath => Eglv2InstallationsPath is null ? null : Eglv2InstallationsPath + Eglv2InstallationsReader.PreviousSuffix;

    /// <summary>
    /// The launcher whose data is on disk now. The new launcher when its data folder exists and either holds its list
    /// (<c>installations.jsonl</c> or its previous copy <c>.prev</c>) or no EOSH registry folder exists: it wins over an
    /// old EOSH folder left behind, and a fresh data folder without a list counts only when there is no EOSH. A data
    /// folder left without a list next to a working EOSH is a leftover, not the new launcher. Otherwise EOSH when its
    /// registry folder exists, otherwise none.
    /// </summary>
    public LauncherKind DetectLauncher()
    {
        var eosh = DirectoryExistsSafe(EoshInstalledItemsDir);
        if (LauncherManifestsDir is not null && Eglv2DataDir is { } eglv2 && DirectoryExistsSafe(eglv2)
            && (FileExistsSafe(Eglv2InstallationsPath) || FileExistsSafe(Eglv2PreviousInstallationsPath) || !eosh))
        {
            return LauncherKind.Eglv2;
        }

        return eosh ? LauncherKind.Eosh : LauncherKind.None;
    }

    /// <summary>
    /// Builds paths from the Epic data root, i.e. the folder that is <c>%ProgramData%\Epic</c> by default. The new
    /// launcher's data folder is taken as <c>&lt;root&gt;\com.epicgames.eglv2</c>: a test root holds everything in one place.
    /// </summary>
    public static EpicPaths FromEpicDataRoot(string epicDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(epicDataRoot);
        return new EpicPaths(
            Path.Combine(epicDataRoot, "EpicOnlineServicesShared", "InstallHelper", "InstalledItems"),
            Path.Combine(epicDataRoot, "EpicGamesLauncher", "Data", "Catalog", "catcache.bin"))
        {
            LauncherManifestsDir = Path.Combine(epicDataRoot, "EpicGamesLauncher", "Data", "Manifests"),
            Eglv2DataDir = Path.Combine(epicDataRoot, Eglv2FolderName),
        };
    }

    public static EpicPaths FromProgramData(string programDataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programDataDir);
        return FromEpicDataRoot(Path.Combine(programDataDir, "Epic"));
    }

    /// <summary>The real paths of this computer: <c>%ProgramData%\Epic</c> and <c>%LOCALAPPDATA%\com.epicgames.eglv2</c>.</summary>
    public static EpicPaths CreateDefault()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(programData))
        {
            throw new InvalidOperationException("The ProgramData folder could not be resolved.");
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
        {
            throw new InvalidOperationException("The LocalApplicationData folder could not be resolved.");
        }

        return FromProgramData(programData) with { Eglv2DataDir = DefaultEglv2DataDir(local) };
    }

    /// <summary><c>&lt;localAppData&gt;\com.epicgames.eglv2</c>.</summary>
    public static string DefaultEglv2DataDir(string localAppData) => Path.Combine(localAppData, Eglv2FolderName);

    private static bool FileExistsSafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return File.Exists(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool DirectoryExistsSafe(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
