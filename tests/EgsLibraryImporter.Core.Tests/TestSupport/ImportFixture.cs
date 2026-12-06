using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Tests.TestSupport;

/// <summary>Launcher fake: a list of "running" processes; closing clears it.</summary>
internal sealed class FakeLauncher : IEpicLauncher
{
    public List<EpicProcessInfo> Running { get; } = [];

    public int CloseCalls { get; private set; }

    /// <summary>Called on every <see cref="GetRegistryProcesses"/> call before the list is returned (test hook).</summary>
    public Action<int>? OnQuery { get; set; }

    public int QueryCount { get; private set; }

    public IReadOnlyList<EpicProcessInfo> GetRegistryProcesses()
    {
        OnQuery?.Invoke(++QueryCount);
        return Running.ToList();
    }

    public Task<LauncherCloseResult> CloseLauncherAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        CloseCalls++;
        Running.Clear();
        return Task.FromResult(new LauncherCloseResult(LauncherCloseStatus.Closed, []));
    }
}

/// <summary>
/// Recycle Bin fake: moves objects into a holding folder inside the test folder (nothing is deleted). It refuses
/// every path outside <paramref name="allowedRoot"/>, so a regression can never move a real file.
/// </summary>
internal sealed class FakeRecycleBin(string holdingDirectory, string allowedRoot) : IRecycleBin
{
    private int _counter;

    public List<(string Original, string HeldAt)> Recycled { get; } = [];

    /// <summary>Paths outside the fixture that something tried to recycle (must stay empty).</summary>
    public List<string> RefusedOutside { get; } = [];

    /// <summary>When it returns true for a path, recycling fails as if the system could not recycle it.</summary>
    public Func<string, bool>? FailWhen { get; set; }

    /// <summary>When it returns an exception for a path, that exception is thrown instead of recycling.</summary>
    public Func<string, Exception?>? ThrowWhen { get; set; }

    public IEnumerable<string> RecycledPaths => Recycled.Select(r => r.Original);

    public void Recycle(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(allowedRoot)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            RefusedOutside.Add(path);
            throw new RecycleBinException(RecycleBinErrorKind.Failed, "Test fake refuses a path outside the fixture: " + path);
        }

        if (ThrowWhen?.Invoke(path) is { } exception)
        {
            throw exception;
        }

        if (FailWhen?.Invoke(path) == true)
        {
            throw new RecycleBinException(RecycleBinErrorKind.CannotRecycle, "Injected: cannot recycle " + path);
        }

        Directory.CreateDirectory(holdingDirectory);
        var target = Path.Combine(holdingDirectory, $"{++_counter:D3}-{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}");
        if (File.Exists(path))
        {
            File.Move(path, target);
        }
        else if (Directory.Exists(path))
        {
            Directory.Move(path, target);
        }
        else
        {
            throw new RecycleBinException(RecycleBinErrorKind.NotFound, "Not found: " + path);
        }

        Recycled.Add((path, target));
    }
}

/// <summary>Clock fake with UTC as the local zone.</summary>
internal sealed class FakeTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>Thrown by a test hook to stop an operation as if the process died (not handled by the importer).</summary>
internal sealed class SimulatedCrashException() : Exception("Simulated crash");

/// <summary><see cref="ScanFixture"/> plus backup folder, fakes and helpers for import tests.</summary>
internal sealed class ImportFixture : IDisposable
{
    public const string SecretUri = "https://download.example/manifest?token=" + EgiSerializerTests.SecretToken;

    public const string OldInstallationId = "0123456789ABCDEF0123456789ABCDEF";

    public ImportFixture()
    {
        Scan = new ScanFixture();
        BackupRoot = Path.Combine(Scan.Root, "backups");
        RecycleBin = new FakeRecycleBin(Path.Combine(Scan.Root, "recycled"), Scan.Root);
        Time = new FakeTime(new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero));
        Scan.WriteCatalog(
            ScanFixture.DefaultCatalogItem,
            new TestCatalogItem("app-two", "Second Game", "ns-two", "item-two"),
            new TestCatalogItem("app-three", "Third Game", "ns-three", "item-three"));
    }

    public const string Guid4 = "DDDDDDDDDDDDDDDDDDDDDDDDDDDDDDD4";

    public ScanFixture Scan { get; }

    public string BackupRoot { get; }

    public FakeLauncher Launcher { get; } = new();

    public FakeRecycleBin RecycleBin { get; }

    public FakeTime Time { get; }

    public EpicPaths Paths => Scan.Paths;

    public string RegistryDir => Paths.EoshInstalledItemsDir;

    public ImportSettings Settings => new() { Paths = Paths, BackupRoot = BackupRoot, AppVersion = "test-1.0" };

    public ImportServices Services => new() { Launcher = Launcher, RecycleBin = RecycleBin, Time = Time };

    public ImportService CreateService() => new(Settings, Services);

    public ImportService CreateService(IRecycleBin recycleBin) => new(Settings, Services with { RecycleBin = recycleBin });

    /// <summary>Game "app-game" (Guid1) at games\First, files present.</summary>
    public string CreateFirstGame(string relative = "First") => Scan.CreateGame(relative, ScanFixture.GameManifest(), ScanFixture.Guid1);

    /// <summary>Game "app-two" (Guid2) at games\Second, files present.</summary>
    public string CreateSecondGame(string relative = "Second")
    {
        var builder = ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-two", "item-two", "app-two");
        builder.BuildVersion = "2.0";
        return Scan.CreateGame(relative, builder, ScanFixture.Guid2);
    }

    /// <summary>Game "app-three" (Guid4) at games\Third, files present.</summary>
    public string CreateThirdGame(string relative = "Third")
    {
        var builder = ScanFixture.GameManifest(withCatalogIds: false).WithCatalogIds("ns-three", "item-three", "app-three");
        return Scan.CreateGame(relative, builder, Guid4);
    }

    /// <summary>
    /// Registers "app-two" as Incomplete at an existing old folder (two small files and an <c>.egstore</c> whose
    /// <c>.mancpn</c> names app-two, like a real interrupted EGS install): a replaceable conflict.
    /// </summary>
    public (string EgiPath, string OldDir) AddReplaceableSecondGameEntry(string oldInstallationId = OldInstallationId, string oldFolderName = "Second")
    {
        var oldDir = Path.Combine(Scan.Root, "old-install", oldFolderName);
        Directory.CreateDirectory(Path.Combine(oldDir, ".egstore"));
        File.WriteAllBytes(Path.Combine(oldDir, "partial1.bin"), new byte[10]);
        File.WriteAllBytes(Path.Combine(oldDir, "partial2.bin"), new byte[5]);
        File.WriteAllBytes(Path.Combine(oldDir, ".egstore", oldInstallationId + ".mancpn"), MancpnSerializer.Serialize("ns-two", "item-two", "app-two"));
        var egi = Scan.AddEgi(oldInstallationId, oldDir, EgiStates.Incomplete, "ns-two", "item-two", "app-two");
        return (egi, oldDir);
    }

    /// <summary>Number of files and bytes <see cref="AddReplaceableSecondGameEntry"/> puts into the old folder.</summary>
    public static (int Files, long Bytes) OldFolderContent => (3, 15 + MancpnSerializer.Serialize("ns-two", "item-two", "app-two").Length);

    /// <summary>An unrelated registered game whose entry carries manifestUris with a secret token.</summary>
    public string AddForeignEntryWithManifestUris(string id = "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0")
    {
        var dir = Path.Combine(Scan.Root, "foreign-game");
        Directory.CreateDirectory(dir);
        var record = new EgiRecord
        {
            InstallationId = id,
            State = EgiStates.Installed,
            Revision = new EoshRevision(ScanFixture.RevisionTimestamp, 4).ToRevisionString(),
            Dir = dir,
            Platform = "Windows",
            SandboxId = "ns-foreign",
            ItemId = "item-foreign",
            ArtifactId = "app-foreign",
        };
        var json = JsonText.StrictUtf8.GetString(EgiSerializer.Serialize(record))
            .Replace("\"tags\":[]", "\"manifestUris\":[{\"uri\":\"" + SecretUri + "\"}],\"tags\":[]", StringComparison.Ordinal);
        var path = Path.Combine(RegistryDir, id + ".egi");
        File.WriteAllText(path, json);
        return path;
    }

    public async Task<ScanResult> ScanAsync(params string[] dirs) =>
        await new LibraryScanner(Paths, new ScanOptions { MaxDepth = 0 })
            .ScanAsync(dirs, null, TestContext.Current.CancellationToken);

    public async Task<ImportPlan> PlanAsync(params string[] dirs)
    {
        var scan = await ScanAsync(dirs);
        return ImportPlanner.Plan(scan.Games, scan.Registry!);
    }

    /// <summary>Scans, plans and imports the given folders with the fakes.</summary>
    public async Task<ImportResult> ImportAsync(params string[] dirs) => CreateService().Import(await PlanAsync(dirs));

    /// <summary>File name to content of every file directly in the registry folder.</summary>
    public SortedDictionary<string, byte[]> RegistryFiles()
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(RegistryDir))
        {
            files[Path.GetFileName(file)] = File.ReadAllBytes(file);
        }

        return files;
    }

    /// <summary>Asserts both registry states have the same file names and identical bytes.</summary>
    public static void AssertSameFiles(SortedDictionary<string, byte[]> expected, SortedDictionary<string, byte[]> actual)
    {
        Assert.Equal(expected.Keys, actual.Keys);
        foreach (var (name, bytes) in expected)
        {
            Assert.True(bytes.AsSpan().SequenceEqual(actual[name]), $"{name} differs");
        }
    }

    /// <summary>Registry state <paramref name="before"/> with Revision.json replaced by <paramref name="number"/>.</summary>
    public static SortedDictionary<string, byte[]> WithRevision(SortedDictionary<string, byte[]> before, long number) =>
        new(before, StringComparer.OrdinalIgnoreCase)
        {
            ["Revision.json"] = new EoshRevision(ScanFixture.RevisionTimestamp, number).ToRevisionFileBytes(),
        };

    public EoshRevision ReadRevision() => EoshRegistryReader.ReadRevisionFile(Paths.EoshRevisionFilePath);

    public string JournalPath(string backupId) => Path.Combine(BackupRoot, backupId, "journal.json");

    public ImportJournal ReadJournal(string backupId) => ImportJournal.Parse(File.ReadAllBytes(JournalPath(backupId)));

    public void EditJournal(string backupId, Action<ImportJournal> edit)
    {
        var journal = ReadJournal(backupId);
        edit(journal);
        File.WriteAllBytes(JournalPath(backupId), journal.ToUtf8());
    }

    /// <summary>Writes a minimal valid journal (and the registry copy folder) for a finished backup of this registry.</summary>
    public void WriteFinishedBackup(string backupId)
    {
        Directory.CreateDirectory(Path.Combine(BackupRoot, backupId, "registry"));
        var journal = new ImportJournal
        {
            BackupId = backupId,
            RegistryDirectory = RegistryDir,
            Outcome = JournalOutcome.Completed,
        };
        File.WriteAllBytes(JournalPath(backupId), journal.ToUtf8());
    }

    public void Dispose()
    {
        var outside = RecycleBin.RefusedOutside.ToList();
        Scan.Dispose();
        if (outside.Count > 0)
        {
            throw new InvalidOperationException("Something tried to recycle paths outside the fixture: " + string.Join("; ", outside));
        }
    }
}
