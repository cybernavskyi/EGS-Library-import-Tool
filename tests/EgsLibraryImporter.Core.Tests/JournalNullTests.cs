using System.Text.Json.Nodes;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Tests.TestSupport;

namespace EgsLibraryImporter.Core.Tests;

/// <summary>
/// A journal edited by hand with null in place of a list, a null list element or a null leftover path is an
/// inconsistent journal: the folder behaves like any folder with an unreadable journal (listed with the error, a
/// possibly interrupted import that blocks imports, dismissable), and nothing throws.
/// </summary>
public sealed class JournalNullTests
{
    public static TheoryData<string> Cases() => new()
    {
        "games=null",
        "games=[null]",
        "backupFiles=null",
        "backupFiles=[null]",
        "recycledTempFiles=null",
        "warnings=null",
        "rollbacks=null",
        "rollbacks=[null]",
        "rollbacks[0].actions=null",
        "rollbacks[0].actions=[null]",
        "recoveries=null",
        "cleanups=null",
        "cleanups=[null]",
        "game.replaces=null",
        "game.replaces=[null]",
        "game.leftovers=null",
        "game.leftovers=[null]",
        "game.createdFiles=null",
        "game.recycledFiles=null",
        "game.rollbackProblems=null",
        "game.warnings=null",
        "leftover.path=null",
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task NullInTheJournal_IsAnInconsistentJournal_NothingThrows(string @case)
    {
        using var fx = new ImportFixture();
        fx.AddReplaceableSecondGameEntry();
        var import = fx.CreateService().Import(await fx.PlanAsync(fx.CreateSecondGame()));
        Assert.Equal(ImportOutcome.Completed, import.Outcome);
        var id = import.BackupId!;
        var journalPath = fx.JournalPath(id);
        var root = JsonNode.Parse(File.ReadAllText(journalPath))!.AsObject();
        Apply(root, @case);
        File.WriteAllText(journalPath, root.ToJsonString());
        var plan = await fx.PlanAsync(fx.CreateThirdGame());

        var listed = Assert.Single(fx.CreateService().ListBackups());
        Assert.Equal(id, listed.Id);
        Assert.NotNull(listed.Error);
        Assert.Contains("not consistent", listed.Error, StringComparison.Ordinal);
        Assert.True(listed.IsPossiblyInterrupted);
        Assert.Empty(listed.GameEntries);
        Assert.Empty(listed.Games);
        Assert.Empty(fx.CreateService().FindIncompleteImports());
        Assert.Equal(id, Assert.Single(fx.CreateService().FindPossiblyInterruptedImports()).Id);

        var refused = fx.CreateService().Import(plan);
        Assert.Equal(ImportRefusalKind.PossiblyInterruptedImport, refused.Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.JournalInvalid, fx.CreateService().Rollback(id).Refusal!.Kind);
        Assert.Equal(RollbackRefusalKind.JournalInvalid, fx.CreateService().Recover(id).Refusal!.Kind);
        Assert.Equal(CleanupRefusalKind.JournalInvalid, fx.CreateService().CleanupLeftovers(id).RefusalKind);

        fx.RecycleBin.Recycled.Clear();
        var dismissed = fx.CreateService().DismissBackup(id);
        Assert.Equal(DismissOutcome.Recycled, dismissed.Outcome);
        Assert.Contains("not consistent", dismissed.JournalError, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(fx.BackupRoot, id), Assert.Single(fx.RecycleBin.RecycledPaths));
        Assert.Empty(fx.CreateService().ListBackups());
    }

    private static void Apply(JsonObject root, string @case)
    {
        var game = root["games"]![0]!.AsObject();
        var rollback = new JsonObject { ["at"] = "2026-10-02T12:00:00+00:00", ["outcome"] = "Completed", ["actions"] = new JsonArray() };
        switch (@case)
        {
            case "games=null": root["games"] = null; break;
            case "games=[null]": root["games"] = new JsonArray((JsonNode?)null); break;
            case "backupFiles=null": root["backupFiles"] = null; break;
            case "backupFiles=[null]": root["backupFiles"] = new JsonArray((JsonNode?)null); break;
            case "recycledTempFiles=null": root["recycledTempFiles"] = null; break;
            case "warnings=null": root["warnings"] = null; break;
            case "rollbacks=null": root["rollbacks"] = null; break;
            case "rollbacks=[null]": root["rollbacks"] = new JsonArray((JsonNode?)null); break;
            case "rollbacks[0].actions=null":
                rollback["actions"] = null;
                root["rollbacks"] = new JsonArray(rollback);
                break;
            case "rollbacks[0].actions=[null]":
                rollback["actions"] = new JsonArray((JsonNode?)null);
                root["rollbacks"] = new JsonArray(rollback);
                break;
            case "recoveries=null": root["recoveries"] = null; break;
            case "cleanups=null": root["cleanups"] = null; break;
            case "cleanups=[null]": root["cleanups"] = new JsonArray((JsonNode?)null); break;
            case "game.replaces=null": game["replaces"] = null; break;
            case "game.replaces=[null]": game["replaces"] = new JsonArray((JsonNode?)null); break;
            case "game.leftovers=null": game["leftovers"] = null; break;
            case "game.leftovers=[null]": game["leftovers"] = new JsonArray((JsonNode?)null); break;
            case "game.createdFiles=null": game["createdFiles"] = null; break;
            case "game.recycledFiles=null": game["recycledFiles"] = null; break;
            case "game.rollbackProblems=null": game["rollbackProblems"] = null; break;
            case "game.warnings=null": game["warnings"] = null; break;
            case "leftover.path=null": game["leftovers"]![0]!["path"] = null; break;
            default: throw new ArgumentOutOfRangeException(nameof(@case));
        }
    }
}
