using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Eglv2;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Cli;

internal static class EgiPreview
{
    /// <summary>
    /// The .egi text that would be written for this game with revision number = current + 1; with the new launcher the
    /// .item text.
    /// </summary>
    public static (string? Text, string? Unavailable) For(ScannedGame game, ScanResult result)
    {
        if (game.Draft is null)
        {
            return (null, null);
        }

        if (result.Launcher == LauncherKind.Eglv2)
        {
            var item = ItemSerializer.TrySerialize(ItemData.FromDraft(game.Draft, game.Title));
            return item is null ? (null, "the launcher file cannot be encoded") : (System.Text.Encoding.UTF8.GetString(item), null);
        }

        if (result.RegistryRevision is not { } current)
        {
            return (null, "Revision.json is not available");
        }

        var bytes = EgiSerializer.TrySerialize(game.Draft.ToEgiRecord(current.Next()));
        return bytes is null
            ? (null, "the entry cannot be encoded")
            : (System.Text.Encoding.UTF8.GetString(bytes), null);
    }
}

internal static class TextReport
{
    /// <summary>What to do about add-ons that are not registered; the only copy of this text.</summary>
    public const string AddOnHint =
        "This tool does not register add-ons. Once the game is registered, open the Epic Games Launcher, update the game "
        + "if an update is offered, then switch the add-on on in the game's add-ons list: the launcher checks the add-on "
        + "files already on disk and does not download them again. If the add-ons list is missing, the switch does "
        + "nothing or the Update button stays after the update has finished, restart the launcher and try again.";

    public static string AddOnName(ScannedAddOn addOn) => addOn.Title ?? "(unknown title)";

    /// <summary>What to do after an import for the new launcher; the only copy of this text.</summary>
    public const string Eglv2StartHint =
        "Start the Epic Games Launcher (if it is open, quit it from its icon near the clock and open it again); the games appear by themselves.";

    public static string LauncherName(LauncherKind launcher) => launcher switch
    {
        LauncherKind.Eglv2 => "new Epic Games Launcher (installations.jsonl)",
        LauncherKind.Eosh => "Epic Games Launcher with the EOSH registry",
        _ => "not found (neither the new launcher's installations list nor the EOSH registry)",
    };

    /// <param name="maxDepth">The depth limit of the scan (for the line that counts folders skipped there).</param>
    /// <param name="verbose">List every folder skipped at the depth limit instead of one line with their number.</param>
    public static void Write(TextWriter output, ScanResult result, EpicPaths paths, bool showEgi, int maxDepth = ScanOptions.DefaultMaxDepth, bool verbose = false)
    {
        var inv = CultureInfo.InvariantCulture;
        output.WriteLine("EGS Library Importer - scan (read-only, nothing is written)");
        output.WriteLine();

        output.WriteLine("Launcher: " + LauncherName(result.Launcher));
        if (result.Launcher == LauncherKind.Eglv2)
        {
            output.WriteLine(result.RegistryAvailable
                ? string.Create(
                    inv,
                    $"Registry: {result.RegistryDirectory} - {result.RegistryEntryCount} installations; {result.Eglv2?.PendingItems.Count ?? 0} launcher file(s) waiting in {paths.LauncherManifestsDir} ({result.RegistryInvalidEntryCount} unreadable)")
                : $"Registry: {result.RegistryDirectory} - not available: {result.Eglv2?.Error}");
        }
        else if (result.RegistryAvailable)
        {
            var revision = result.RegistryRevision is { } r
                ? string.Create(inv, $"revision {r.ToRevisionString()} (number {r.Number})")
                : "revision unavailable";
            output.WriteLine(string.Create(
                inv,
                $"Registry: {result.RegistryDirectory} - {result.RegistryEntryCount} entries ({result.RegistryInvalidEntryCount} unreadable), {revision}"));
        }
        else
        {
            output.WriteLine($"Registry: {result.RegistryDirectory} - not available");
        }

        output.WriteLine(result.CatalogState == Core.Catalog.CatalogState.Available
            ? string.Create(inv, $"Catalog:  {result.CatalogPath} - {result.CatalogItemCount} items")
            : $"Catalog:  {paths.CatalogCachePath} - {result.CatalogState}: {result.CatalogError}");
        output.WriteLine("Roots:    " + (result.Roots.Count == 0 ? "(none)" : string.Join("; ", result.Roots)));

        if (result.Warnings.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Warnings:");
            foreach (var warning in result.Warnings)
            {
                output.WriteLine("  - " + warning);
            }
        }

        for (var i = 0; i < result.Games.Count; i++)
        {
            var game = result.Games[i];
            output.WriteLine();
            output.WriteLine(string.Create(inv, $"[{i + 1}/{result.Games.Count}] {game.Directory}"));
            Line(output, "Title", game.Title ?? "(unknown)");
            Line(output, "Status", game.Status.ToString());
            Line(output, "Reason", game.Reason);

            if (game.SelectedManifest is { } m)
            {
                Line(output, "Manifest", m.InstallationGuid);
                Line(output, "Version", Or(m.BuildVersion));
                Line(output, "Launch exe", Or(m.LaunchExe));
                Line(output, "Launch command", Or(m.LaunchCommand));
                Line(output, "Build size", FormatBytes(m.BuildSize));
            }

            if (game.Identity is { } id)
            {
                Line(output, "Identity", $"{id.CatalogNamespace} / {id.CatalogItemId} / {id.AppName}");
            }

            Line(output, "Identified by", game.IdentitySource.ToString());
            Line(output, ".mancpn", game.MancpnState switch
            {
                MancpnState.Invalid => "Invalid (unreadable; an import moves it to the Recycle Bin and writes a new one)",
                MancpnState.Foreign => "Foreign (names another catalog item; never overwritten)",
                MancpnState.Unreadable => "Unreadable (cannot be opened; never overwritten)",
                _ => game.MancpnState.ToString(),
            });

            Line(output, "Other manifests", game.OtherManifests.Count.ToString(inv));
            foreach (var other in game.OtherManifests)
            {
                var description = other.IsReadable
                    ? $"version {Or(other.BuildVersion)}, exe {Or(other.LaunchExe)}, item {other.CatalogItemId ?? "(none)"}, {FormatBytes(other.BuildSize)}"
                    : $"unreadable ({other.ErrorKind?.ToString() ?? "IO"}): {other.Error}";
                output.WriteLine($"{"",20}- {other.InstallationGuid}: {description}");
            }

            if (game.AddOns.Count > 0)
            {
                Line(output, "Add-ons", game.AddOns.Count.ToString(inv));
                foreach (var addOn in game.AddOns)
                {
                    var registration = addOn.IsRegistered
                        ? "registered (entry " + string.Join(", ", addOn.RegisteredInstallationIds) + ")"
                        : "not registered";
                    output.WriteLine(
                        $"{"",20}- {AddOnName(addOn)}: item {addOn.CatalogItemId}, manifest {string.Join(", ", addOn.InstallationGuids)}, {FormatBytes(addOn.BuildSize)} - {registration}");
                }

                if (game.AddOns.Any(a => !a.IsRegistered))
                {
                    Line(output, "Add-on hint", AddOnHint);
                }
            }

            WriteFiles(output, game.Files);

            if (game.RegisteredEntry is { } registered)
            {
                Line(output, "Registered entry", $"{registered.InstallationId} [{registered.State}] {registered.Dir}");
            }

            foreach (var conflict in game.ConflictingEntries)
            {
                Line(
                    output,
                    "Conflicting entry",
                    $"{conflict.Dir} [{conflict.State}, folder {(conflict.DirExists ? "exists" : "missing")}] ({Path.GetFileName(conflict.EgiFilePath)})");
            }

            foreach (var warning in game.Warnings)
            {
                Line(output, "Warning", warning);
            }

            if (showEgi && game.Draft is { } draft)
            {
                var (text, unavailable) = EgiPreview.For(game, result);
                Line(output, result.Launcher == LauncherKind.Eglv2 ? ".item preview" : ".egi preview", text ?? $"(unavailable: {unavailable})");
                Line(output, ".mancpn action", draft.MancpnState == MancpnState.Invalid
                    ? $"the unreadable one goes to the Recycle Bin and a new one would be written to {draft.MancpnPath}"
                    : draft.NeedsMancpn ? $"would be written to {draft.MancpnPath}" : "already present");
                foreach (var replaced in draft.ReplacesEgiFiles)
                {
                    Line(output, "Would replace", replaced);
                }
            }
        }

        output.WriteLine();
        var counts = result.Games
            .GroupBy(g => g.Status)
            .OrderBy(g => g.Key)
            .Select(g => string.Create(inv, $"{g.Key} {g.Count()}"));
        output.WriteLine(string.Create(inv, $"Summary: {result.Games.Count} game folder(s)") + (result.Games.Count > 0 ? ": " + string.Join(", ", counts) : string.Empty));

        foreach (var issue in result.RootIssues)
        {
            output.WriteLine($"Root issue: {issue.Path} - {issue.Reason}");
        }

        foreach (var issue in result.InaccessiblePaths)
        {
            output.WriteLine($"Inaccessible: {issue.Path} - {issue.Reason}");
        }

        if (verbose)
        {
            foreach (var skipped in result.SkippedFolders)
            {
                output.WriteLine($"Skipped: {skipped.Path} - {skipped.Reason}");
            }

            if (result.SkippedFolderCount > result.SkippedFolders.Count)
            {
                output.WriteLine(string.Create(inv, $"Skipped: ... and {result.SkippedFolderCount - result.SkippedFolders.Count} more folder(s)"));
            }
        }
        else
        {
            // Folders at the depth limit are only counted; junctions and hidden system folders are listed.
            var depthReason = ScanResult.DepthLimitReason(maxDepth);
            var others = result.SkippedFolders.Where(s => !string.Equals(s.Reason, depthReason, StringComparison.Ordinal)).ToList();
            foreach (var skipped in others)
            {
                output.WriteLine($"Skipped: {skipped.Path} - {skipped.Reason}");
            }

            var unlistedOthers = result.SkippedFolderCount - result.DepthLimitSkippedCount - others.Count;
            if (unlistedOthers > 0)
            {
                output.WriteLine(string.Create(inv, $"Skipped: ... and {unlistedOthers} more folder(s)"));
            }

            if (result.DepthLimitSkippedCount > 0)
            {
                output.WriteLine(string.Create(inv, $"Skipped: {result.DepthLimitSkippedCount} folder(s) at depth limit {maxDepth} (list them with --verbose)"));
            }
        }

        foreach (var name in result.UnreadableRegistryEntries)
        {
            output.WriteLine($"Unreadable registry entry: {name} (never touched; if an interrupted import left it, see 'egsli backups')");
        }
    }

    /// <summary>Short block of one game for the import command.</summary>
    public static void WriteGameSummary(TextWriter output, ScannedGame game)
    {
        output.WriteLine(game.Directory);
        Line(output, "Title", game.Title ?? "(unknown)");
        Line(output, "Status", game.Status.ToString());
        Line(output, "Reason", game.Reason);
        if (game.Identity is { } id)
        {
            Line(output, "Identity", $"{id.CatalogNamespace} / {id.CatalogItemId} / {id.AppName} (from {game.IdentitySource})");
        }

        WriteFiles(output, game.Files);
        foreach (var conflict in game.ConflictingEntries)
        {
            Line(
                output,
                "Conflicting entry",
                $"{conflict.Dir} [{conflict.State}, folder {(conflict.DirExists ? "exists" : "missing")}] ({Path.GetFileName(conflict.EgiFilePath)})");
        }

        foreach (var warning in game.Warnings)
        {
            Line(output, "Warning", warning);
        }
    }

    private static void WriteFiles(TextWriter output, FileCheckResult? files)
    {
        if (files is null)
        {
            return;
        }

        var inv = CultureInfo.InvariantCulture;
        Line(output, "Files", string.Create(
            inv,
            $"{files.TotalFiles} total, {files.MissingCount} missing ({FormatBytes(files.MissingBytes)}), {files.SizeMismatchCount} size mismatch ({FormatBytes(files.SizeMismatchBytes)} expected)"));
        foreach (var missing in files.MissingFiles)
        {
            Line(output, "Missing file", missing);
        }

        if (files.MissingCount > files.MissingFiles.Count)
        {
            Line(output, "Missing file", string.Create(inv, $"... and {files.MissingCount - files.MissingFiles.Count} more"));
        }

        foreach (var mismatch in files.SizeMismatchFiles)
        {
            Line(output, "Size mismatch", string.Create(inv, $"{mismatch.RelativePath} (expected {mismatch.ExpectedSize:N0}, actual {mismatch.ActualSize:N0} bytes)"));
        }

        if (files.SizeMismatchCount > files.SizeMismatchFiles.Count)
        {
            Line(output, "Size mismatch", string.Create(inv, $"... and {files.SizeMismatchCount - files.SizeMismatchFiles.Count} more"));
        }
    }

    public static string FormatBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes:N0} bytes ({bytes / 1024d / 1024 / 1024:F2} GiB)")
            : bytes >= 1024L * 1024
                ? string.Create(CultureInfo.InvariantCulture, $"{bytes:N0} bytes ({bytes / 1024d / 1024:F2} MiB)")
                : string.Create(CultureInfo.InvariantCulture, $"{bytes:N0} bytes");

    private static void Line(TextWriter output, string label, string value) =>
        output.WriteLine($"  {label + ":",-18}{value}");

    private static string Or(string value) => string.IsNullOrEmpty(value) ? "(none)" : value;
}

internal static class JsonReport
{
    public static void Write(TextWriter output, ScanResult result, EpicPaths paths, bool showEgi)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() },
        };

        var document = new
        {
            launcher = result.Launcher,
            registry = new
            {
                directory = result.RegistryDirectory,
                available = result.RegistryAvailable,
                revision = result.RegistryRevision?.ToRevisionString(),
                revisionNumber = result.RegistryRevision?.Number,
                entryCount = result.RegistryEntryCount,
                unreadableEntryCount = result.RegistryInvalidEntryCount,
            },
            catalog = new
            {
                path = paths.CatalogCachePath,
                state = result.CatalogState,
                error = result.CatalogError,
                itemCount = result.CatalogItemCount,
            },
            roots = result.Roots,
            rootIssues = result.RootIssues,
            inaccessiblePaths = result.InaccessiblePaths,
            skippedFolders = result.SkippedFolders,
            skippedFolderCount = result.SkippedFolderCount,
            depthLimitSkippedCount = result.DepthLimitSkippedCount,
            unreadableRegistryEntries = result.UnreadableRegistryEntries,
            warnings = result.Warnings,
            games = result.Games.Select(g => new
            {
                directory = g.Directory,
                title = g.Title,
                status = g.Status,
                reason = g.Reason,
                selectedManifest = g.SelectedManifest,
                otherManifests = g.OtherManifests,
                addOns = g.AddOns,
                identity = g.Identity,
                identitySource = g.IdentitySource,
                mancpnState = g.MancpnState,
                files = g.Files,
                registeredEntry = g.RegisteredEntry,
                conflictingEntries = g.ConflictingEntries,
                warnings = g.Warnings,
                draft = g.Draft,
                egiPreview = showEgi ? EgiPreview.For(g, result).Text : null,
            }),
        };

        output.WriteLine(JsonSerializer.Serialize(document, options));
    }
}
