using System.ComponentModel;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Tests.TestSupport;
using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Settings;

namespace EgsLibraryImporter.Core.Tests.Presentation;

/// <summary>Launcher fake with scripted results; closing never touches a real process.</summary>
internal sealed class ScriptedLauncher : IEpicLauncher
{
    private readonly object _gate = new();
    private int _closeCalls;
    private int _queryCalls;

    public List<EpicProcessInfo> Running { get; } = [];

    /// <summary>Result of the next close; default: Closed (and the running list is cleared).</summary>
    public Func<LauncherCloseResult>? CloseResult { get; set; }

    /// <summary>When set, closing waits for this task.</summary>
    public TaskCompletionSource<LauncherCloseResult>? PendingClose { get; set; }

    public Exception? ThrowOnQuery { get; set; }

    public Exception? ThrowOnClose { get; set; }

    public int CloseCalls => Volatile.Read(ref _closeCalls);

    public int QueryCalls => Volatile.Read(ref _queryCalls);

    public void SetRunning(params string[] names)
    {
        lock (_gate)
        {
            Running.Clear();
            Running.AddRange(names.Select((n, i) => new EpicProcessInfo(n, 1000 + i)));
        }
    }

    public IReadOnlyList<EpicProcessInfo> GetRegistryProcesses()
    {
        Interlocked.Increment(ref _queryCalls);
        if (ThrowOnQuery is { } error)
        {
            throw error;
        }

        lock (_gate)
        {
            return Running.ToList();
        }
    }

    public async Task<LauncherCloseResult> CloseLauncherAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _closeCalls);
        if (ThrowOnClose is { } error)
        {
            throw error;
        }

        var result = PendingClose is { } pending
            ? await pending.Task
            : CloseResult?.Invoke() ?? new LauncherCloseResult(LauncherCloseStatus.Closed, []);
        if (result.Status == LauncherCloseStatus.Closed)
        {
            lock (_gate)
            {
                Running.Clear();
            }
        }

        return result;
    }
}

/// <summary>Settings store in memory, with injectable failures.</summary>
internal sealed class MemorySettingsStore : IUserSettingsStore
{
    private int _saveCount;

    public UserSettings Stored { get; set; } = UserSettings.Default;

    public Exception? ThrowOnLoad { get; set; }

    public Exception? ThrowOnSave { get; set; }

    public SettingsSaveResult? SaveResult { get; set; }

    public int SaveCount => Volatile.Read(ref _saveCount);

    public SettingsLoadResult Load()
    {
        if (ThrowOnLoad is { } error)
        {
            throw error;
        }

        return new SettingsLoadResult(Stored, Stored.ScanFolders.Count == 0 ? SettingsLoadStatus.NotFound : SettingsLoadStatus.Loaded);
    }

    public SettingsSaveResult Save(UserSettings settings)
    {
        Interlocked.Increment(ref _saveCount);
        if (ThrowOnSave is { } error)
        {
            throw error;
        }

        if (SaveResult is { Succeeded: false } failure)
        {
            return failure;
        }

        Stored = settings;
        return SettingsSaveResult.Success;
    }
}

/// <summary><see cref="ImportFixture"/> (synthetic games folder, Epic data and backups) plus the window dependencies.</summary>
internal sealed class PresentationFixture : IDisposable
{
    public ImportFixture Import { get; } = new();

    public ScriptedLauncher Launcher { get; } = new();

    public MemorySettingsStore Store { get; } = new();

    public string GamesDir => Import.Scan.GamesDir;

    /// <summary>When set, creates the import service of every operation (for example with fault injection).</summary>
    public Func<ImportSettings, ImportServices, ImportService>? ServiceFactory { get; set; }

    /// <summary>Options of the search; null keeps the defaults.</summary>
    public ScanOptions? ScanOptions { get; init; }

    public AppDependencies Dependencies => new()
    {
        ImportSettings = Import.Settings,
        Services = Import.Services with { Launcher = Launcher },
        SettingsStore = Store,
        ImportServiceFactory = ServiceFactory,
        ScanOptions = ScanOptions ?? new(),
    };

    public MainViewModel CreateMain() => new(Dependencies);

    public void SaveFolders(params string[] folders) => Store.Stored = new UserSettings { ScanFolders = folders };

    /// <summary>Saves the games folder, creates the window model and initializes it (which searches right away).</summary>
    public async Task<MainViewModel> CreateReadyMainAsync()
    {
        SaveFolders(GamesDir);
        var main = CreateMain();
        await main.InitializeAsync();
        return main;
    }

    /// <summary>Backup folders made so far (none when the backup root does not exist).</summary>
    public IReadOnlyList<string> BackupFolders() =>
        Directory.Exists(Import.BackupRoot) ? Directory.GetDirectories(Import.BackupRoot) : [];

    public void Dispose() => Import.Dispose();
}

/// <summary>Records the value of a property every time it is reported as changed, in order (thread-safe).</summary>
internal sealed class ValueRecorder<T>
{
    private readonly List<T> _values = [];

    public ValueRecorder(INotifyPropertyChanged source, string propertyName, Func<T> read)
    {
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == propertyName)
            {
                lock (_values)
                {
                    _values.Add(read());
                }
            }
        };
    }

    public IReadOnlyList<T> Values
    {
        get
        {
            lock (_values)
            {
                return _values.ToList();
            }
        }
    }
}

/// <summary>Records <see cref="INotifyPropertyChanged.PropertyChanged"/> names (thread-safe).</summary>
internal sealed class PropertyRecorder
{
    private readonly List<string> _names = [];

    public PropertyRecorder(INotifyPropertyChanged source)
    {
        source.PropertyChanged += (_, e) =>
        {
            lock (_names)
            {
                _names.Add(e.PropertyName ?? string.Empty);
            }
        };
    }

    public IReadOnlyList<string> Names
    {
        get
        {
            lock (_names)
            {
                return _names.ToList();
            }
        }
    }

    public void Clear()
    {
        lock (_names)
        {
            _names.Clear();
        }
    }
}

internal static class TestGames
{
    /// <summary>A scanned game with neutral sample data.</summary>
    public static ScannedGame Make(GameStatus status, string? title = "Sample Game", string? directory = null) => new()
    {
        Directory = directory ?? @"X:\Library\" + (title ?? "Sample Folder"),
        Title = title,
        Status = status,
        Reason = "CORE-REASON " + status,
        OtherManifests = [],
    };

    public static ScanResult Result(Action<ScanResultBuilder>? configure = null)
    {
        var builder = new ScanResultBuilder();
        configure?.Invoke(builder);
        return builder.Build();
    }
}

internal sealed class ScanResultBuilder
{
    public List<string> Roots { get; } = [@"X:\Library"];

    public List<ScannedGame> Games { get; } = [];

    public List<PathIssue> RootIssues { get; } = [];

    public List<PathIssue> Inaccessible { get; } = [];

    public List<PathIssue> Skipped { get; } = [];

    public int SkippedCount { get; set; }

    public int DepthLimitCount { get; set; }

    public List<string> Warnings { get; } = [];

    public List<string> UnreadableEntries { get; } = [];

    public Core.Catalog.CatalogState CatalogState { get; set; } = Core.Catalog.CatalogState.Available;

    public bool RegistryAvailable { get; set; } = true;

    public ScanResult Build() => new()
    {
        Roots = Roots,
        Games = Games,
        RootIssues = RootIssues,
        InaccessiblePaths = Inaccessible,
        SkippedFolders = Skipped,
        SkippedFolderCount = SkippedCount,
        DepthLimitSkippedCount = DepthLimitCount,
        Warnings = Warnings,
        UnreadableRegistryEntries = UnreadableEntries,
        CatalogPath = @"X:\EpicData\catcache.bin",
        CatalogState = CatalogState,
        CatalogError = CatalogState == Core.Catalog.CatalogState.Available ? null : "CORE-CATALOG-ERROR",
        RegistryDirectory = @"X:\EpicData\InstalledItems",
        RegistryAvailable = RegistryAvailable,
    };
}
