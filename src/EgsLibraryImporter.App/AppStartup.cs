using System.Globalization;
using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Settings;
using EgsLibraryImporter.Presentation.Text;
using Microsoft.UI.Xaml;

namespace EgsLibraryImporter.App;

/// <summary>What the window starts with: the window model, or the reason why it can't start.</summary>
public sealed record StartupResult
{
    public MainViewModel? Main { get; init; }

    /// <summary>Set when the program runs on test data (both start-up settings given): what it works with.</summary>
    public string? TestModeText { get; init; }

    /// <summary>Raw test-mode Epic data folder so the banner can be re-localized on live language switches.</summary>
    public string? TestModeEpicData { get; init; }

    /// <summary>Raw test-mode app data folder so the banner can be re-localized on live language switches.</summary>
    public string? TestModeDataDir { get; init; }

    public string? ErrorTitle { get; init; }

    public string? ErrorText { get; init; }

    public string? ErrorDetails { get; init; }
}

/// <summary>
/// Composition of the window's dependencies. Without start-up settings the program works with the real Epic data and
/// its data folder <c>%LOCALAPPDATA%\EGS Library Importer</c> (settings and backups). With <c>--epic-data</c> and
/// <c>--data-dir</c>, given together, it works with test data only and never looks at or closes the real Epic Games
/// Launcher; settings it doesn't understand stop the start with a message, so that a mistyped test run never falls
/// back to the real data. <c>--theme light|dark</c> (optional, in any mode) forces the window's colours, and
/// <c>--lang en|ru|uk</c> (optional, in any mode) forces the interface language.
/// </summary>
internal static class AppStartup
{
    public const string EpicDataOption = "--epic-data";
    public const string DataDirOption = "--data-dir";
    public const string ThemeOption = "--theme";
    public const string LangOption = "--lang";

    private const string SettingsFileName = "settings.json";
    private const string BackupsFolderName = "Backups";

    /// <summary>
    /// Process names of the launcher in test mode: no program on this computer is called like that, so the launcher
    /// always counts as closed and nothing is ever terminated (the real launcher is neither checked nor closed).
    /// </summary>
    private const string TestModeLauncherName = "EgsLibraryImporter.TestMode.NoLauncher";
    private const string TestModeHelperName = "EgsLibraryImporter.TestMode.NoLauncherHelper";

    /// <summary>
    /// Resolves the initial language before building startup messages or creating the window:
    /// 1) explicit <c>--lang</c>, 2) saved <c>settings.json</c> language, 3) Windows UI language (ru/uk/en fallback).
    /// </summary>
    public static AppLanguage ResolveInitialLanguage(IReadOnlyList<string> args)
    {
        var parseProblem = Parse(args, out _, out var dataDir, out _, out var forcedLang);
        var cliCode = parseProblem is null && forcedLang is { } lang ? AppLanguages.ToCode(lang) : null;

        string? savedCode = null;
        try
        {
            var folder = dataDir ?? Path.GetDirectoryName(ImportSettings.DefaultBackupRoot());
            if (!string.IsNullOrEmpty(folder))
            {
                var loaded = new JsonUserSettingsStore(Path.Combine(folder, SettingsFileName)).Load();
                savedCode = loaded.Settings.Language;
            }
        }
        catch (Exception)
        {
            // Fall back to OS UI culture cleanly.
        }

        return AppLanguages.Resolve(cliCode, savedCode, CultureInfo.CurrentUICulture);
    }

    /// <summary>Must be called on the interface thread (the window model is created here). Never throws.</summary>
    public static StartupResult Create(IReadOnlyList<string> args, string appVersion)
    {
        var problem = Parse(args, out var epicData, out var dataDir, out _, out _);
        if (problem is not null)
        {
            return new StartupResult
            {
                ErrorTitle = UiText.StartupErrorTitle,
                ErrorText = UiText.StartupErrorText(problem),
            };
        }

        try
        {
            EpicPaths paths;
            string backupRoot;
            string dataFolder;
            ImportServices services;
            if (epicData is not null && dataDir is not null)
            {
                // Test data must never mix with the real data: neither folder may be, contain or lie inside the real one.
                var overlap = CheckTestFolders(epicData, dataDir);
                if (overlap is not null)
                {
                    return new StartupResult
                    {
                        ErrorTitle = UiText.StartupErrorTitle,
                        ErrorText = UiText.StartupErrorText(overlap),
                    };
                }

                paths = EpicPaths.FromEpicDataRoot(epicData);
                dataFolder = dataDir;
                backupRoot = Path.Combine(dataFolder, BackupsFolderName);
                services = CreateTestModeServices();
            }
            else
            {
                paths = EpicPaths.CreateDefault();
                backupRoot = ImportSettings.DefaultBackupRoot();
                dataFolder = Path.GetDirectoryName(backupRoot)
                    ?? throw new InvalidOperationException("The program's data folder could not be resolved.");
                services = ImportServices.CreateDefault();
            }

            var dependencies = new AppDependencies
            {
                ImportSettings = new ImportSettings { Paths = paths, BackupRoot = backupRoot, AppVersion = appVersion },
                Services = services,
                SettingsStore = new JsonUserSettingsStore(Path.Combine(dataFolder, SettingsFileName)),
            };

            return new StartupResult
            {
                Main = new MainViewModel(dependencies),
                TestModeText = epicData is null ? null : UiText.TestModeText(epicData, dataFolder),
                TestModeEpicData = epicData,
                TestModeDataDir = epicData is null ? null : dataFolder,
            };
        }
        catch (Exception ex)
        {
            return new StartupResult
            {
                ErrorTitle = UiText.StartupFailedTitle,
                ErrorText = UiText.StartupFailedText,
                ErrorDetails = ex.ToString(),
            };
        }
    }

    /// <summary>
    /// Services of a test run: the real Recycle Bin and clock, and a launcher whose process names never run (also as
    /// the processes that may be closed with it), so the real Epic Games Launcher can neither block nor be closed.
    /// </summary>
    private static ImportServices CreateTestModeServices() => new()
    {
        Launcher = new EpicLauncher(TestModeLauncherName, TestModeHelperName, new[] { TestModeLauncherName, TestModeHelperName }),
        RecycleBin = new WindowsRecycleBin(),
        Time = TimeProvider.System,
    };

    /// <summary>
    /// The test folders against the real ones (the program's data folder and the Epic data root this computer uses):
    /// the problem in plain words when a test folder is, contains or lies inside a real one; null otherwise. Folders
    /// are compared as the file system resolves them (short names, links), see <see cref="FolderIdentity"/>.
    /// </summary>
    private static string? CheckTestFolders(string epicData, string dataDir)
    {
        var realDataFolder = Path.GetDirectoryName(ImportSettings.DefaultBackupRoot())
            ?? throw new InvalidOperationException("The program's data folder could not be resolved.");
        if (FolderIdentity.Overlap(dataDir, realDataFolder))
        {
            return UiText.ArgumentOverlapsRealDataFolder(dataDir, realDataFolder);
        }

        // The Epic data root is three levels above the launcher's list of installed games (see EpicPaths.FromEpicDataRoot).
        var realPaths = EpicPaths.CreateDefault();
        var realEpicRoot = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(realPaths.EoshInstalledItemsDir)))
            ?? throw new InvalidOperationException("The Epic data folder could not be resolved.");
        if (FolderIdentity.Overlap(epicData, realEpicRoot))
        {
            return UiText.ArgumentOverlapsRealEpicData(epicData, realEpicRoot);
        }

        // The new launcher's data (installations.jsonl) lies elsewhere, in the user's local application data.
        return realPaths.Eglv2DataDir is { } realEglv2 && FolderIdentity.Overlap(epicData, realEglv2)
            ? UiText.ArgumentOverlapsRealEpicData(epicData, realEglv2)
            : null;
    }

    /// <summary>
    /// Reads the start-up settings; returns the problem in plain words, or null when they are fine. The theme is null
    /// when none was given (the window follows Windows).
    /// </summary>
    internal static string? Parse(IReadOnlyList<string> args, out string? epicData, out string? dataDir, out ApplicationTheme? theme) =>
        Parse(args, out epicData, out dataDir, out theme, out _);

    internal static string? Parse(
        IReadOnlyList<string> args,
        out string? epicData,
        out string? dataDir,
        out ApplicationTheme? theme,
        out AppLanguage? language)
    {
        epicData = null;
        dataDir = null;
        theme = null;
        language = null;
        var problem = ParseArguments(args, ref epicData, ref dataDir, ref theme, ref language);
        if (problem is not null)
        {
            epicData = null;
            dataDir = null;
            theme = null;
            language = null;
        }

        return problem;
    }

    private static string? ParseArguments(
        IReadOnlyList<string> args,
        ref string? epicData,
        ref string? dataDir,
        ref ApplicationTheme? theme,
        ref AppLanguage? language)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, ThemeOption, StringComparison.OrdinalIgnoreCase))
            {
                if (theme is not null)
                {
                    return UiText.ArgumentRepeated(ThemeOption);
                }

                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    return UiText.ArgumentMissingTheme;
                }

                var themeValue = args[++i].Trim().Trim('"').Trim();
                if (string.Equals(themeValue, "light", StringComparison.OrdinalIgnoreCase))
                {
                    theme = ApplicationTheme.Light;
                }
                else if (string.Equals(themeValue, "dark", StringComparison.OrdinalIgnoreCase))
                {
                    theme = ApplicationTheme.Dark;
                }
                else
                {
                    return UiText.ArgumentThemeInvalid(themeValue);
                }

                continue;
            }

            if (string.Equals(arg, LangOption, StringComparison.OrdinalIgnoreCase))
            {
                if (language is not null)
                {
                    return UiText.ArgumentRepeated(LangOption);
                }

                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    return UiText.ArgumentMissingLang;
                }

                var langValue = args[++i].Trim().Trim('"').Trim();
                if (AppLanguages.TryParse(langValue, out var parsedLang))
                {
                    language = parsedLang;
                }
                else
                {
                    return UiText.ArgumentLangInvalid(langValue);
                }

                continue;
            }

            var isEpic = string.Equals(arg, EpicDataOption, StringComparison.OrdinalIgnoreCase);
            var isData = string.Equals(arg, DataDirOption, StringComparison.OrdinalIgnoreCase);
            if (!isEpic && !isData)
            {
                return UiText.ArgumentUnknown(arg);
            }

            var option = isEpic ? EpicDataOption : DataDirOption;
            if ((isEpic ? epicData : dataDir) is not null)
            {
                return UiText.ArgumentRepeated(option);
            }

            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return UiText.ArgumentMissingValue(option);
            }

            var value = args[++i].Trim().Trim('"').Trim();
            var problem = CheckFolder(option, value, out var full);
            if (problem is not null)
            {
                return problem;
            }

            if (isEpic)
            {
                epicData = full;
            }
            else
            {
                dataDir = full;
            }
        }

        if ((epicData is null) != (dataDir is null))
        {
            epicData = null;
            dataDir = null;
            return UiText.ArgumentsNotTogether;
        }

        return null;
    }

    private static string? CheckFolder(string option, string value, out string? full)
    {
        full = null;
        try
        {
            if (value.Length == 0 || !Path.IsPathFullyQualified(value))
            {
                return UiText.ArgumentNotFullPath(option, value);
            }

            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return UiText.ArgumentNotFullPath(option, value);
        }

        return Directory.Exists(full) ? null : UiText.ArgumentFolderMissing(option, full);
    }
}
