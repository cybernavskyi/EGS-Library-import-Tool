using System.Globalization;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Core.Importing;

/// <summary>Pure planning: decides what will be written for the selected games. Touches no files.</summary>
public static class ImportPlanner
{
    /// <exception cref="ImportPlanningException">Registry or revision unavailable, a duplicate game, or an inconsistent snapshot.</exception>
    public static ImportPlan Plan(IEnumerable<ScannedGame> selected, EoshRegistrySnapshot registry)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(registry);

        if (!registry.DirectoryExists || registry.DirectoryError is not null)
        {
            throw new ImportPlanningException(
                ImportPlanningErrorKind.RegistryUnavailable,
                registry.DirectoryError ?? $"EOSH registry folder was not found: {registry.DirectoryPath}");
        }

        if (registry.Revision is not { } baseRevision)
        {
            throw new ImportPlanningException(
                ImportPlanningErrorKind.RevisionUnavailable,
                "Revision.json is unavailable: " + (registry.RevisionError ?? "unknown error"));
        }

        var accepted = new List<ScannedGame>();
        var rejected = new List<RejectedGame>();
        foreach (var game in selected)
        {
            ArgumentNullException.ThrowIfNull(game);
            if (game.Status is not (GameStatus.Ready or GameStatus.ConflictReplaceable))
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.StatusNotImportable,
                    $"Status {game.Status} cannot be imported: {game.Reason}"));
            }
            else if (game.Draft is null || game.SelectedManifest is null)
            {
                rejected.Add(new RejectedGame(game.Directory, game.Title, game.Status, ImportRejectionKind.NoDraft, "The scan produced no registration data."));
            }
            else if (!Identifiers.IsInstallationId(game.Draft.InstallationId))
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.InvalidIdentifier,
                    "The installation id is not 32 hexadecimal characters."));
            }
            else if (!Identifiers.IsCatalogId(game.Draft.SandboxId) || !Identifiers.IsCatalogId(game.Draft.ItemId) || !Identifiers.IsCatalogId(game.Draft.ArtifactId))
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.InvalidIdentifier,
                    "A catalog id has an unsupported format (allowed: 1-64 characters of A-Z, a-z, 0-9, '_', '.', '-')."));
            }
            else if (game.Draft.MancpnState == MancpnState.Foreign)
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.ForeignMancpn,
                    $"The existing .mancpn names another catalog item; it is never overwritten: {game.Draft.MancpnPath}"));
            }
            else if (game.Draft.MancpnState == MancpnState.Unreadable)
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.UnreadableMancpn,
                    $"The existing .mancpn cannot be opened; it is never overwritten: {game.Draft.MancpnPath}"));
            }
            else
            {
                accepted.Add(game);
            }
        }

        CheckDuplicates(accepted);

        var entriesByPath = registry.Entries.ToDictionary(e => e.FilePath, StringComparer.OrdinalIgnoreCase);
        var drafts = new List<(ScannedGame Game, IReadOnlyList<ReplacedEntry> Replaces)>(accepted.Count);
        foreach (var game in accepted)
        {
            var replaces = new List<ReplacedEntry>();
            foreach (var egiPath in game.Draft!.ReplacesEgiFiles)
            {
                if (!entriesByPath.TryGetValue(egiPath, out var entry) || entry.Record is null)
                {
                    throw new ImportPlanningException(
                        ImportPlanningErrorKind.ReplacedEntryNotInSnapshot,
                        $"Entry {Path.GetFileName(egiPath)} to be replaced is not in the registry snapshot; rescan.");
                }

                if (!Identifiers.IsEgiFileName(Path.GetFileName(entry.FilePath))
                    || !PathComparison.AreEqual(Path.GetDirectoryName(entry.FilePath), registry.DirectoryPath))
                {
                    throw new ImportPlanningException(
                        ImportPlanningErrorKind.ReplacedEntryNotInSnapshot,
                        $"Entry {Path.GetFileName(egiPath)} to be replaced does not have the standard name <32 hex>.egi; it is never replaced.");
                }

                var match = game.ConflictingEntries.FirstOrDefault(c => PathComparison.AreEqual(c.EgiFilePath, egiPath));
                replaces.Add(new ReplacedEntry(
                    entry.FilePath,
                    entry.Record.InstallationId,
                    entry.Record.Dir,
                    entry.Record.State,
                    match?.DirExists ?? false));
            }

            drafts.Add((game, replaces));
        }

        if (drafts.Count > 0 && baseRevision.Number > long.MaxValue - drafts.Count)
        {
            throw new ImportPlanningException(
                ImportPlanningErrorKind.RevisionUnavailable,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Revision.json number ({baseRevision.Number}) does not have enough headroom for {drafts.Count} game(s)."));
        }

        var games = new List<PlannedGame>(drafts.Count);
        var number = baseRevision;
        foreach (var (game, replaces) in drafts)
        {
            var draft = game.Draft!;
            var next = number.Next();
            var egiBytes = EgiSerializer.TrySerialize(draft.ToEgiRecord(next));
            var mancpnData = draft.ToMancpnData();
            if (egiBytes is null || !MancpnSerializer.CanSerialize(mancpnData))
            {
                rejected.Add(new RejectedGame(
                    game.Directory,
                    game.Title,
                    game.Status,
                    ImportRejectionKind.InvalidIdentifier,
                    "Text of the manifest or the folder path cannot be written into a registry entry."));
                continue;
            }

            number = next;
            games.Add(new PlannedGame
            {
                Directory = game.Directory,
                Title = game.Title,
                Draft = draft,
                Revision = number,
                EgiPath = Path.Combine(registry.DirectoryPath, draft.InstallationId + ".egi"),
                EgiBytes = egiBytes,
                MancpnPath = draft.MancpnPath,
                MancpnBytes = draft.NeedsMancpn ? MancpnSerializer.Serialize(mancpnData) : null,
                RecyclesUnreadableMancpn = draft.MancpnState == MancpnState.Invalid,
                Replaces = replaces,
                ManifestPath = game.SelectedManifest!.FilePath,
                ManifestLength = game.SelectedManifest.FileLength,
                ManifestLastWriteTimeUtc = game.SelectedManifest.LastWriteTimeUtc,
            });
        }

        return new ImportPlan
        {
            RegistryDirectory = registry.DirectoryPath,
            BaseRevision = baseRevision,
            Fingerprint = RegistryFingerprint.FromSnapshot(registry),
            Games = games,
            Rejected = rejected,
        };
    }

    /// <summary>Renumbers games consecutively from <paramref name="baseRevision"/> (after some were dropped).</summary>
    internal static IReadOnlyList<PlannedGame> Renumber(IEnumerable<PlannedGame> games, EoshRevision baseRevision)
    {
        var list = games as IReadOnlyCollection<PlannedGame> ?? games.ToList();
        if (list.Count > 0 && baseRevision.Number > long.MaxValue - list.Count)
        {
            throw new ImportPlanningException(
                ImportPlanningErrorKind.RevisionUnavailable,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Revision.json number ({baseRevision.Number}) does not have enough headroom for {list.Count} game(s)."));
        }

        var result = new List<PlannedGame>(list.Count);
        var number = baseRevision;
        foreach (var game in list)
        {
            number = number.Next();
            result.Add(game with
            {
                Revision = number,
                EgiBytes = EgiSerializer.Serialize(game.Draft.ToEgiRecord(number)),
            });
        }

        return result;
    }

    private static void CheckDuplicates(List<ScannedGame> games)
    {
        for (var i = 0; i < games.Count; i++)
        {
            for (var j = i + 1; j < games.Count; j++)
            {
                var a = games[i];
                var b = games[j];
                if (PathComparison.AreEqual(a.Directory, b.Directory))
                {
                    throw new ImportPlanningException(
                        ImportPlanningErrorKind.DuplicateGame,
                        $"The folder {a.Directory} was selected twice.");
                }

                var da = a.Draft!;
                var db = b.Draft!;
                var sameGame = Same(da.SandboxId, db.SandboxId) && Same(da.ItemId, db.ItemId) && Same(da.ArtifactId, db.ArtifactId);
                if (sameGame || Same(da.InstallationId, db.InstallationId))
                {
                    throw new ImportPlanningException(
                        ImportPlanningErrorKind.DuplicateGame,
                        $"{a.Directory} and {b.Directory} hold the same game ({da.ArtifactId}); select only one of them.");
                }
            }
        }
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
