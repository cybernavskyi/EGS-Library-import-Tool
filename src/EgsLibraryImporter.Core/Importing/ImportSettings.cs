using System.Reflection;
using System.Runtime.Versioning;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Where the importer reads and writes. Nothing is hardcoded in the import code itself.</summary>
public sealed record ImportSettings
{
    public const int DefaultBackupsToKeep = 10;

    public required EpicPaths Paths { get; init; }

    /// <summary>Folder that holds one sub-folder per import run.</summary>
    public required string BackupRoot { get; init; }

    /// <summary>After a successful import, only this many newest backups are kept; older ones go to the Recycle Bin.</summary>
    public int BackupsToKeep { get; init; } = DefaultBackupsToKeep;

    /// <summary>Version string written to the journal.</summary>
    public string AppVersion { get; init; } = DefaultAppVersion;

    public static string DefaultAppVersion { get; } =
        typeof(ImportSettings).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(ImportSettings).Assembly.GetName().Version?.ToString()
        ?? "unknown";

    /// <summary><c>%LOCALAPPDATA%\EGS Library Importer\Backups</c>.</summary>
    public static string DefaultBackupRoot()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
        {
            throw new InvalidOperationException("The LocalApplicationData folder could not be resolved.");
        }

        return Path.Combine(local, "EGS Library Importer", "Backups");
    }
}

/// <summary>Operating system services the importer depends on; replaced by fakes in tests.</summary>
public sealed record ImportServices
{
    public required IEpicLauncher Launcher { get; init; }

    public required IRecycleBin RecycleBin { get; init; }

    public TimeProvider Time { get; init; } = TimeProvider.System;

    [SupportedOSPlatform("windows")]
    public static ImportServices CreateDefault() => new()
    {
        Launcher = new EpicLauncher(),
        RecycleBin = new WindowsRecycleBin(),
        Time = TimeProvider.System,
    };
}
