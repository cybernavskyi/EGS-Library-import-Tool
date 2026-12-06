using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// Repair of an unreadable <c>Revision.json</c> by a recovery: number = the largest trusted known number + 1 (backup
/// copy, readable entries not far above the copy, journals of this tool for this registry); never an overflow.
/// </summary>
public sealed class RevisionRepairTests
{
    private const string ForeignId = "ABCDEFABCDEFABCDEFABCDEFABCDEF77";

    /// <summary>Crash right after Revision.json was replaced, then zero it: a recovery has to repair it.</summary>
    private static async Task<(ImportFixture Fx, string Id)> CrashWithZeroedRevisionAsync()
    {
        var fx = new ImportFixture();
        var plan = await fx.PlanAsync(fx.CreateFirstGame());
        var service = fx.CreateService();
        service.FaultInjectionAfter = (step, _) =>
        {
            if (step == ImportStep.ReplaceRevision)
            {
                throw new SimulatedCrashException();
            }
        };
        Assert.Throws<SimulatedCrashException>(() => service.Import(plan));
        var id = Assert.Single(fx.CreateService().FindIncompleteImports()).Id;
        var revision = File.ReadAllBytes(fx.Paths.EoshRevisionFilePath);
        File.WriteAllBytes(fx.Paths.EoshRevisionFilePath, new byte[revision.Length]);
        return (fx, id);
    }

    /// <summary>A readable foreign entry with the given revision number.</summary>
    private static void AddForeignEntry(ImportFixture fx, long number)
    {
        var dir = Path.Combine(fx.Scan.Root, "foreign");
        Directory.CreateDirectory(dir);
        var record = new EgiRecord
        {
            InstallationId = ForeignId,
            State = EgiStates.Installed,
            Revision = new EoshRevision(ScanFixture.RevisionTimestamp, number).ToRevisionString(),
            Dir = dir,
            MetaDir = dir + @"\.egstore",
            Platform = "Windows",
            SandboxId = "ns-foreign",
            ItemId = "item-foreign",
            ArtifactId = "app-foreign",
        };
        File.WriteAllBytes(Path.Combine(fx.RegistryDir, ForeignId + ".egi"), EgiSerializer.Serialize(record));
    }

    [Fact]
    public async Task ForeignEntryWithTheLargestNumber_IsNotUsed_NoOverflow()
    {
        var (fx, id) = await CrashWithZeroedRevisionAsync();
        using var owner = fx;
        AddForeignEntry(fx, long.MaxValue);

        var result = fx.CreateService().Recover(id);

        // max(9 in the copy, 10 in the entry of this import) + 1; the foreign number is reported, not used.
        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 11), result.RevisionAfter);
        Assert.Contains(result.Warnings, w => w.Contains(ForeignId + ".egi", StringComparison.Ordinal) && w.Contains("not used to repair Revision.json", StringComparison.Ordinal));
        Assert.Equal(11, fx.ReadRevision().Number);
    }

    [Theory]
    [InlineData(1_000_009L, 1_000_010L, false)]
    [InlineData(1_000_010L, 11L, true)]
    public async Task EntryNumbersFarAboveTheBackupCopy_AreIgnoredWithAWarning(long foreignNumber, long expected, bool ignored)
    {
        var (fx, id) = await CrashWithZeroedRevisionAsync();
        using var owner = fx;
        AddForeignEntry(fx, foreignNumber);

        var result = fx.CreateService().Recover(id);

        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(expected, result.RevisionAfter!.Value.Number);
        Assert.Equal(ignored, result.Warnings.Any(w => w.Contains("not used to repair Revision.json", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task NumbersFromJournalsOfThisRegistry_AreIncluded()
    {
        var (fx, id) = await CrashWithZeroedRevisionAsync();
        using var owner = fx;

        // An older finished import of this registry got to number 50 after a rollback; one of another registry to 900.
        fx.WriteFinishedBackup("20260101-080000");
        fx.EditJournal("20260101-080000", j =>
        {
            j.RevisionAfter = JournalRevision.From(new EoshRevision(ScanFixture.RevisionTimestamp, 40));
            j.Rollbacks.Add(new JournalRollback { Outcome = "Completed", RevisionAfter = JournalRevision.From(new EoshRevision(ScanFixture.RevisionTimestamp, 50)) });
        });
        fx.WriteFinishedBackup("20260101-090000");
        fx.EditJournal("20260101-090000", j =>
        {
            j.RegistryDirectory = Path.Combine(fx.Scan.Root, "other-registry");
            j.RevisionAfter = JournalRevision.From(new EoshRevision(ScanFixture.RevisionTimestamp, 900));
        });

        var dry = fx.CreateService().Recover(id, dryRun: true);
        var result = fx.CreateService().Recover(id);

        Assert.Equal(51, dry.RevisionAfter!.Value.Number);
        Assert.Equal(RollbackOutcome.Completed, result.Outcome);
        Assert.Equal(new EoshRevision(ScanFixture.RevisionTimestamp, 51), result.RevisionAfter);
        Assert.Equal(51, fx.ReadRevision().Number);
    }

    [Fact]
    public async Task LargestKnownNumberIsTheMaximum_IsATypedRefusal_NothingChanged()
    {
        var (fx, id) = await CrashWithZeroedRevisionAsync();
        using var owner = fx;
        fx.WriteFinishedBackup("20260101-080000");
        fx.EditJournal("20260101-080000", j => j.RevisionAfter = JournalRevision.From(new EoshRevision(ScanFixture.RevisionTimestamp, long.MaxValue)));
        var registry = fx.RegistryFiles();

        var dry = fx.CreateService().Recover(id, dryRun: true);
        var result = fx.CreateService().Recover(id);
        var rollback = fx.CreateService().Rollback(id);

        Assert.Equal(RollbackRefusalKind.RevisionRepairImpossible, dry.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.RevisionRepairImpossible, result.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.RevisionRepairImpossible, rollback.Refusal!.Kind);
        ImportFixture.AssertSameFiles(registry, fx.RegistryFiles());
        Assert.Single(fx.CreateService().FindIncompleteImports());
    }
}
