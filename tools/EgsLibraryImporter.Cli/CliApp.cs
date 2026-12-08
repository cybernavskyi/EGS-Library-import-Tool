using System.Diagnostics;
using System.Globalization;
using System.Text;
using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Core.Verification;

namespace EgsLibraryImporter.Cli;

internal static class CliApp
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CliEnvironment environment,
        CancellationToken cancellationToken)
    {
        CliOptions options;
        try
        {
            options = CliOptions.Parse(args);
        }
        catch (CliUsageException ex)
        {
            new SafeTextWriter(error).WriteLine("error: " + ex.Message);
            error.WriteLine();
            error.WriteLine(CliOptions.Usage);
            return ExitCodes.Usage;
        }

        if (options.Command == CliCommand.Help)
        {
            output.WriteLine(CliOptions.Usage);
            return ExitCodes.Success;
        }

        // Everything printed as text may contain strings from manifests, the catalog, registry entries and file names:
        // control characters are escaped. JSON output relies on the JSON escaping instead.
        var raw = output;
        output = options.Json ? output : new SafeTextWriter(output);
        error = new SafeTextWriter(error);

        EpicPaths paths;
        string backupRoot;
        try
        {
            paths = options.EpicDataRoot is null
                ? EpicPaths.CreateDefault()
                : EpicPaths.FromEpicDataRoot(Path.GetFullPath(options.EpicDataRoot));
            if (options.CatalogPath is not null)
            {
                paths = paths with { CatalogCachePath = Path.GetFullPath(options.CatalogPath) };
            }

            backupRoot = options.BackupDir is null ? ImportSettings.DefaultBackupRoot() : Path.GetFullPath(options.BackupDir);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or InvalidOperationException)
        {
            error.WriteLine("error: " + ex.Message);
            return ExitCodes.Usage;
        }

        var settings = new ImportSettings { Paths = paths, BackupRoot = backupRoot };
        try
        {
            return options.Command switch
            {
                CliCommand.Scan => await ScanAsync(options, paths, options.Json ? raw : output, cancellationToken).ConfigureAwait(false),
                CliCommand.Import => await ImportAsync(options, settings, environment, output, cancellationToken).ConfigureAwait(false),
                CliCommand.Backups => Backups(settings, environment, output),
                CliCommand.BackupsDismiss => Dismiss(options, settings, environment, output),
                CliCommand.Rollback => Rollback(options, settings, environment, output, recovery: false),
                CliCommand.Recover => Rollback(options, settings, environment, output, recovery: true),
                CliCommand.Cleanup => Cleanup(options, settings, environment, output),
                CliCommand.Verify => await VerifyAsync(options, paths, output, error, cancellationToken).ConfigureAwait(false),
                CliCommand.LauncherStatus => LauncherStatus(paths, environment, output),
                _ => ExitCodes.Usage,
            };
        }
        catch (OperationCanceledException)
        {
            error.WriteLine("Cancelled.");
            return ExitCodes.Cancelled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error.WriteLine("I/O error: " + ex.Message);
            return ExitCodes.Io;
        }
    }

    private static async Task<int> ScanAsync(CliOptions options, EpicPaths paths, TextWriter output, CancellationToken cancellationToken)
    {
        var scanOptions = new ScanOptions { SizeMismatchBlocksImport = options.StrictSizes };
        var result = await new LibraryScanner(paths, scanOptions).ScanAsync(options.Paths, null, cancellationToken).ConfigureAwait(false);
        if (options.Json)
        {
            JsonReport.Write(output, result, paths, options.ShowEgi);
        }
        else
        {
            TextReport.Write(output, result, paths, options.ShowEgi, scanOptions.MaxDepth, options.Verbose);
        }

        return result.RootIssues.Count > 0 ? ExitCodes.Io : ExitCodes.Success;
    }

    private static async Task<int> ImportAsync(
        CliOptions options,
        ImportSettings settings,
        CliEnvironment environment,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        output.WriteLine(options.Yes
            ? "EGS Library Importer - import"
            : "EGS Library Importer - import plan (dry run, nothing is written; add --yes to import)");
        output.WriteLine();

        // Only the given folders themselves are game folders: depth 0.
        var scanOptions = new ScanOptions { MaxDepth = 0, SizeMismatchBlocksImport = options.StrictSizes };
        var scan = await new LibraryScanner(settings.Paths, scanOptions).ScanAsync(options.Paths, null, cancellationToken).ConfigureAwait(false);

        foreach (var issue in scan.RootIssues)
        {
            output.WriteLine($"Path issue: {issue.Path} - {issue.Reason}");
        }

        if (scan.RootIssues.Count > 0)
        {
            return ExitCodes.Io;
        }

        foreach (var root in scan.Roots.Where(r => !scan.Games.Any(g => PathComparison.AreEqual(g.Directory, r))))
        {
            output.WriteLine($"Not a game folder (no .egstore with a manifest): {root}");
        }

        foreach (var skipped in scan.SkippedFolders)
        {
            output.WriteLine($"Skipped: {skipped.Path} - {skipped.Reason}");
        }

        foreach (var warning in scan.Warnings)
        {
            output.WriteLine("Warning: " + warning);
        }

        output.WriteLine("Launcher: " + TextReport.LauncherName(scan.Launcher));
        output.WriteLine(scan.Launcher == LauncherKind.Eglv2
            ? $"Registry: {scan.RegistryDirectory} (new launcher; .item files go to {settings.Paths.LauncherManifestsDir})"
            : $"Registry: {scan.RegistryDirectory}" + (scan.RegistryRevision is { } r ? string.Create(Inv, $" (revision number {r.Number})") : " (revision unavailable)"));
        output.WriteLine($"Backups:  {settings.BackupRoot}");
        foreach (var game in scan.Games)
        {
            output.WriteLine();
            TextReport.WriteGameSummary(output, game);
        }

        if (scan.Games.Count == 0)
        {
            output.WriteLine();
            output.WriteLine("Nothing to import.");
            return ExitCodes.Refused;
        }

        if (scan.Launcher == LauncherKind.Eglv2 ? scan.Eglv2 is not { IsReadable: true } : scan.Registry is null)
        {
            output.WriteLine(scan.Launcher == LauncherKind.None
                ? "No launcher data was found (neither the new launcher's installations list nor the EOSH registry)."
                : "The registry could not be read.");
            return ExitCodes.Refused;
        }

        ImportPlan plan;
        try
        {
            plan = ImportPlanner.Plan(scan.Games, scan);
        }
        catch (ImportPlanningException ex)
        {
            output.WriteLine();
            output.WriteLine($"Cannot plan the import ({ex.Kind}): {ex.Message}");
            return ExitCodes.Refused;
        }

        output.WriteLine();
        Reports.WritePlan(output, plan);

        var service = new ImportService(settings, environment.Services);
        var incomplete = service.FindIncompleteImports();
        foreach (var backup in incomplete)
        {
            output.WriteLine();
            output.WriteLine($"Interrupted import {backup.Id}: recover it first with: egsli recover {backup.Id} --yes");
        }

        foreach (var backup in service.FindPossiblyInterruptedImports())
        {
            output.WriteLine();
            output.WriteLine($"Possibly interrupted import {backup.Id} ({backup.Path}): a registry copy without a usable journal ({backup.Error}); the import will be refused until it is dismissed: egsli backups dismiss {backup.Id}");
        }

        var processes = environment.Services.Launcher.GetRegistryProcesses();
        output.WriteLine();
        output.WriteLine(processes.Count == 0
            ? "Epic processes: none running."
            : "Epic processes running (the import will be refused until they exit): " + Reports.Describe(processes));

        if (plan.Games.Count == 0)
        {
            output.WriteLine();
            output.WriteLine("Nothing to import.");
            return ExitCodes.Refused;
        }

        if (!options.Yes)
        {
            Reports.WriteAddOnHint(output, scan.Games.Where(g => plan.Games.Any(p => PathComparison.AreEqual(p.Directory, g.Directory))));
            output.WriteLine();
            output.WriteLine("Dry run: nothing was written. Run the same command with --yes to import.");
            return ExitCodes.Success;
        }

        var result = service.Import(plan);
        output.WriteLine();
        Reports.WriteImportResult(output, result);
        if (result.Launcher == LauncherKind.Eglv2 && result.Games.Any(g => g.Status == GameImportStatus.Imported))
        {
            output.WriteLine();
            output.WriteLine(TextReport.Eglv2StartHint);
        }

        Reports.WriteAddOnHint(
            output,
            scan.Games.Where(g => result.Games.Any(r => r.Status == GameImportStatus.Imported && PathComparison.AreEqual(r.Directory, g.Directory))));
        return result.Outcome switch
        {
            ImportOutcome.Completed => ExitCodes.Success,
            ImportOutcome.Failed => ExitCodes.Failed,
            _ => ExitCodes.Refused,
        };
    }

    private static int Backups(ImportSettings settings, CliEnvironment environment, TextWriter output)
    {
        var service = new ImportService(settings, environment.Services);
        var backups = service.ListBackups();
        var incomplete = service.FindIncompleteImports().Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        output.WriteLine($"Backups in {service.BackupRoot}: {backups.Count}");
        if (incomplete.Count > 0)
        {
            output.WriteLine(string.Create(Inv, $"Interrupted imports: {incomplete.Count} - {string.Join(", ", incomplete)}"));
            foreach (var id in incomplete)
            {
                output.WriteLine($"  to recover: egsli recover {id} (shows the plan), then with --yes");
            }
        }

        var possiblyInterrupted = backups.Where(b => b.IsPossiblyInterrupted).ToList();
        if (possiblyInterrupted.Count > 0)
        {
            output.WriteLine(string.Create(
                Inv,
                $"Possibly interrupted imports (registry copy without a usable journal; imports are refused until they are dismissed): {possiblyInterrupted.Count} - {string.Join(", ", possiblyInterrupted.Select(b => b.Id))}"));
            foreach (var backup in possiblyInterrupted)
            {
                output.WriteLine($"  {backup.Id}: check the registry (egsli scan) and {backup.Path}; then: egsli backups dismiss {backup.Id} (shows the plan), then with --yes");
            }
        }

        foreach (var backup in backups)
        {
            output.WriteLine();
            output.WriteLine($"{backup.Id}  {backup.Path}");
            if (backup.Error is not null)
            {
                output.WriteLine($"  Journal: {backup.Error}{(backup.IsPossiblyInterrupted ? " (POSSIBLY INTERRUPTED - blocks imports; see egsli backups dismiss " + backup.Id + ")" : string.Empty)}");
                continue;
            }

            var registryText = backup.Launcher == LauncherKind.Eglv2
                ? "new launcher (.item files)"
                : string.Create(Inv, $"revision number before {backup.RevisionNumberBefore}");
            output.WriteLine(string.Create(
                Inv,
                $"  Created: {backup.CreatedAt:yyyy-MM-dd HH:mm:ss zzz}, app {backup.AppVersion}, {registryText}"));
            output.WriteLine(string.Create(
                Inv,
                $"  Outcome: {backup.Outcome}{(incomplete.Contains(backup.Id) ? " (INTERRUPTED - run: egsli recover " + backup.Id + ")" : backup.IsIncomplete ? " (not finished)" : string.Empty)}; games {backup.ImportedCount} imported of {backup.GameCount}; leftovers {backup.LeftoverCount}; rollbacks {backup.RollbackCount}; recoveries {backup.RecoveryCount}"));
            foreach (var game in backup.Games)
            {
                output.WriteLine("    - " + game);
            }
        }

        return ExitCodes.Success;
    }

    private static int Dismiss(CliOptions options, ImportSettings settings, CliEnvironment environment, TextWriter output)
    {
        var service = new ImportService(settings, environment.Services);
        var result = service.DismissBackup(options.BackupId!, dryRun: !options.Yes);
        output.WriteLine(options.Yes
            ? $"EGS Library Importer - dismiss of backup folder {result.BackupId}"
            : $"EGS Library Importer - dismiss plan for backup folder {result.BackupId} (dry run, nothing is moved; add --yes to move it to the Recycle Bin)");
        output.WriteLine();
        Reports.WriteDismissResult(output, result);
        return result.Outcome switch
        {
            DismissOutcome.DryRun or DismissOutcome.Recycled => ExitCodes.Success,
            DismissOutcome.Failed => ExitCodes.Failed,
            _ => ExitCodes.Refused,
        };
    }

    private static int Rollback(CliOptions options, ImportSettings settings, CliEnvironment environment, TextWriter output, bool recovery)
    {
        var service = new ImportService(settings, environment.Services);
        var result = recovery
            ? service.Recover(options.BackupId!, dryRun: !options.Yes)
            : service.Rollback(options.BackupId!, dryRun: !options.Yes);
        var what = recovery ? "recovery" : "rollback";
        output.WriteLine(options.Yes
            ? $"EGS Library Importer - {what} of {result.BackupId}"
            : $"EGS Library Importer - {what} plan for {result.BackupId} (dry run, nothing is written; add --yes to perform it)");
        output.WriteLine();
        Reports.WriteRollbackResult(output, result);
        return result.Outcome switch
        {
            RollbackOutcome.Completed or RollbackOutcome.DryRun => ExitCodes.Success,
            RollbackOutcome.Failed => ExitCodes.Failed,
            _ => ExitCodes.Refused,
        };
    }

    private static int Cleanup(CliOptions options, ImportSettings settings, CliEnvironment environment, TextWriter output)
    {
        var service = new ImportService(settings, environment.Services);
        var result = service.CleanupLeftovers(options.BackupId!, null, dryRun: !options.Yes);
        output.WriteLine(options.Yes
            ? $"EGS Library Importer - cleanup of leftovers recorded in {result.BackupId}"
            : $"EGS Library Importer - cleanup plan for {result.BackupId} (dry run, nothing is moved; add --yes to move to the Recycle Bin)");
        output.WriteLine();
        Reports.WriteCleanupResult(output, result);
        if (result.RefusalKind is not null)
        {
            return ExitCodes.Refused;
        }

        if (result.Items.Any(i => i.Status == CleanupItemStatus.Failed))
        {
            return ExitCodes.Failed;
        }

        var actionable = options.Yes ? CleanupItemStatus.Recycled : CleanupItemStatus.Planned;
        return result.Items.Any(i => i.Status == actionable)
            ? ExitCodes.Success
            : ExitCodes.Refused;
    }

    private static async Task<int> VerifyAsync(CliOptions options, EpicPaths paths, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var scan = await new LibraryScanner(paths, new ScanOptions { MaxDepth = 0 }).ScanAsync(options.Paths, null, cancellationToken).ConfigureAwait(false);
        if (scan.RootIssues.Count > 0)
        {
            foreach (var issue in scan.RootIssues)
            {
                output.WriteLine($"Path issue: {issue.Path} - {issue.Reason}");
            }

            return ExitCodes.Io;
        }

        var game = scan.Games.FirstOrDefault();
        if (game?.SelectedManifest is not { } summary)
        {
            output.WriteLine(game is null
                ? "Not a game folder (no .egstore with a manifest)."
                : $"No usable manifest: {game.Reason}");
            return ExitCodes.Refused;
        }

        BuildManifest manifest;
        try
        {
            manifest = await ManifestReader.ReadFileAsync(summary.FilePath, cancellationToken).ConfigureAwait(false);
        }
        catch (ManifestFormatException ex)
        {
            output.WriteLine("The manifest cannot be read: " + ex.Message);
            return ExitCodes.Refused;
        }

        output.WriteLine($"Verifying {game.Directory}");
        output.WriteLine(string.Create(Inv, $"Manifest {summary.InstallationGuid}: {manifest.Files.Count} files, {TextReport.FormatBytes(manifest.BuildSize)}"));

        var stopwatch = Stopwatch.StartNew();
        var lastReport = TimeSpan.Zero;
        var progress = new SynchronousProgress<HashVerificationProgress>(p =>
        {
            if (stopwatch.Elapsed - lastReport < TimeSpan.FromSeconds(1) && p.FilesProcessed < p.FilesTotal)
            {
                return;
            }

            lastReport = stopwatch.Elapsed;
            error.WriteLine(string.Create(
                Inv,
                $"  progress: {p.FilesProcessed}/{p.FilesTotal} files, {TextReport.FormatBytes(p.BytesProcessed)} of {TextReport.FormatBytes(p.BytesTotal)}"));
        });

        var result = await ManifestHashVerifier.VerifyAsync(game.Directory, manifest, progress, cancellationToken).ConfigureAwait(false);
        output.WriteLine(string.Create(
            Inv,
            $"Result: {(result.IsValid ? "all files match" : "problems found")} - {result.Missing.Count} missing, {result.SizeMismatches.Count} with a different size, {result.HashMismatches.Count} with a different hash, {result.Unreadable.Count} unreadable"));
        const int limit = 50;
        foreach (var path in result.Missing.Take(limit))
        {
            output.WriteLine("  missing:   " + path);
        }

        foreach (var mismatch in result.SizeMismatches.Take(limit))
        {
            output.WriteLine(string.Create(Inv, $"  size:      {mismatch.RelativePath} (expected {mismatch.ExpectedSize}, actual {mismatch.ActualSize})"));
        }

        foreach (var mismatch in result.HashMismatches.Take(limit))
        {
            output.WriteLine($"  hash:      {mismatch.RelativePath} (expected {mismatch.ExpectedSha1}, actual {mismatch.ActualSha1})");
        }

        foreach (var issue in result.Unreadable.Take(limit))
        {
            output.WriteLine($"  unreadable: {issue.Path} - {issue.Reason}");
        }

        return result.IsValid ? ExitCodes.Success : ExitCodes.VerifyProblems;
    }

    private static int LauncherStatus(EpicPaths paths, CliEnvironment environment, TextWriter output)
    {
        output.WriteLine("Launcher: " + TextReport.LauncherName(paths.DetectLauncher()));
        var processes = environment.Services.Launcher.GetRegistryProcesses();
        output.WriteLine(processes.Count == 0
            ? "No Epic process that changes the registry is running."
            : "Running: " + Reports.Describe(processes));
        return ExitCodes.Success;
    }

    private sealed class SynchronousProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }
}

/// <summary>
/// Text writer that escapes control characters (C0, DEL, C1), Unicode line separators and bidirectional formatting
/// characters as <c>\uXXXX</c>. Line breaks written with <c>WriteLine</c> stay real line breaks.
/// </summary>
internal sealed class SafeTextWriter(TextWriter inner) : TextWriter(inner.FormatProvider)
{
    public override Encoding Encoding => inner.Encoding;

    public override string NewLine
    {
        get => inner.NewLine;
#pragma warning disable CS8765 // Nullability of the setter parameter matches TextWriter.
        set => inner.NewLine = value;
#pragma warning restore CS8765
    }

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        StringBuilder? builder = null;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (NeedsEscape(c))
            {
                builder ??= new StringBuilder(value.Length + 16).Append(value, 0, i);
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder?.Append(c);
            }
        }

        return builder?.ToString() ?? value;
    }

    private static bool NeedsEscape(char c) =>
        char.IsControl(c)
        || c is (char)0x061C or (char)0x200E or (char)0x200F or (char)0x2028 or (char)0x2029
        || (c >= (char)0x202A && c <= (char)0x202E)
        || (c >= (char)0x2066 && c <= (char)0x2069);

    public override void Write(char value) => inner.Write(Sanitize(value.ToString()));

    public override void Write(string? value) => inner.Write(Sanitize(value));

    public override void Write(char[] buffer, int index, int count) => inner.Write(Sanitize(new string(buffer, index, count)));

    public override void WriteLine() => inner.WriteLine();

    public override void WriteLine(string? value)
    {
        inner.Write(Sanitize(value));
        inner.WriteLine();
    }

    public override void Flush() => inner.Flush();
}

internal static class Reports
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Describe(IEnumerable<EpicProcessInfo> processes) =>
        string.Join(", ", processes.Select(p => string.Create(Inv, $"{p.Name} (pid {p.ProcessId})")));

    public static void WritePlan(TextWriter output, ImportPlan plan)
    {
        var eglv2 = plan.Launcher == LauncherKind.Eglv2;
        output.WriteLine(eglv2
            ? string.Create(Inv, $"Import plan: {plan.Games.Count} game(s); new launcher: .item files in {plan.RegistryDirectory}, imported when the launcher starts")
            : string.Create(Inv, $"Import plan: {plan.Games.Count} game(s); Revision.json number {plan.BaseRevision.Number} -> {plan.FinalRevision.Number}"));
        for (var i = 0; i < plan.Games.Count; i++)
        {
            var game = plan.Games[i];
            output.WriteLine(string.Create(Inv, $"  [{i + 1}] {game.Directory}{(game.Title is null ? string.Empty : " (" + game.Title + ")")}"));
            Line(output, eglv2 ? "Launcher file" : "Entry", eglv2 ? game.EgiPath : string.Create(Inv, $"{game.EgiPath} (revision {game.Revision.ToRevisionString()}, number {game.Revision.Number})"));
            Line(output, ".mancpn", game.RecyclesUnreadableMancpn
                ? "unreadable; it goes to the Recycle Bin and a new one is written: " + game.MancpnPath
                : game.WritesMancpn ? "will be created: " + game.MancpnPath : "already present: " + game.MancpnPath);
            foreach (var replaced in game.Replaces)
            {
                Line(output, "Replaces", $"{Path.GetFileName(replaced.EgiFilePath)} at {replaced.Dir} [{replaced.State}, folder {(replaced.DirExists ? "exists" : "missing")}] -> Recycle Bin");
            }

            Line(output, eglv2 ? ".item" : ".egi", Encoding.UTF8.GetString(game.EgiBytes));
        }

        if (plan.Rejected.Count > 0)
        {
            output.WriteLine("  Not imported:");
            foreach (var rejected in plan.Rejected)
            {
                output.WriteLine($"    - {rejected.Directory}: {rejected.Status} ({rejected.Kind}) - {rejected.Reason}");
            }
        }
    }

    /// <summary>
    /// Lists the add-ons of the given games that are not registered, followed by <see cref="TextReport.AddOnHint"/>
    /// once. Writes nothing when there are none.
    /// </summary>
    public static void WriteAddOnHint(TextWriter output, IEnumerable<ScannedGame> games)
    {
        var withAddOns = games.Where(g => g.AddOns.Any(a => !a.IsRegistered)).ToList();
        if (withAddOns.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Add-ons that are not registered (the import does not register add-ons):");
        foreach (var game in withAddOns)
        {
            output.WriteLine($"  {game.Directory}{(game.Title is null ? string.Empty : " (" + game.Title + ")")}");
            foreach (var addOn in game.AddOns.Where(a => !a.IsRegistered))
            {
                Line(output, "Add-on", $"{TextReport.AddOnName(addOn)} (item {addOn.CatalogItemId})");
            }
        }

        output.WriteLine(TextReport.AddOnHint);
    }

    public static void WriteImportResult(TextWriter output, ImportResult result)
    {
        output.WriteLine($"Import result: {result.Outcome}");
        if (result.Refusal is { } refusal)
        {
            output.WriteLine($"Refused ({refusal.Kind}): {refusal.Message}");
            if (refusal.Processes.Count > 0)
            {
                output.WriteLine("  Processes: " + Describe(refusal.Processes));
            }
        }

        if (result.BackupId is not null)
        {
            output.WriteLine($"Backup: {result.BackupId} ({result.BackupPath})");
        }

        if (result.RevisionBefore is { } before)
        {
            output.WriteLine(string.Create(
                Inv,
                $"Revision.json number: {before.Number} -> {(result.RevisionAfter is { } after ? after.Number.ToString(Inv) : "unchanged")}"));
        }

        foreach (var game in result.Games)
        {
            output.WriteLine($"  [{game.Status}] {game.Directory}{(game.Title is null ? string.Empty : " (" + game.Title + ")")}");
            if (game.RevisionNumber is { } number && game.Status == GameImportStatus.Imported)
            {
                Line(output, "Revision number", number.ToString(Inv));
            }

            if (game.RejectionKind is { } kind)
            {
                Line(output, "Rejected", kind.ToString());
            }

            if (game.FailedStep is { } step)
            {
                Line(output, "Failed step", step.ToString());
            }

            if (game.Reason is not null)
            {
                Line(output, "Reason", game.Reason);
            }

            foreach (var file in game.CreatedFiles)
            {
                Line(output, "Created", file);
            }

            foreach (var file in game.RecycledFiles)
            {
                Line(output, "Recycled", file);
            }

            foreach (var problem in game.RollbackProblems)
            {
                Line(output, "Undo problem", problem);
            }

            foreach (var warning in game.Warnings)
            {
                Line(output, "Warning", warning);
            }

            foreach (var leftover in game.Leftovers)
            {
                var atLeast = leftover.IsTruncated ? "at least " : string.Empty;
                Line(output, "Leftover", string.Create(
                    Inv,
                    $"{leftover.Path} ({atLeast}{leftover.FileCount} files, {atLeast}{TextReport.FormatBytes(leftover.TotalBytes)}); to move it to the Recycle Bin: egsli cleanup {game.BackupId} --yes"));
            }
        }

        foreach (var file in result.RecycledTempFiles)
        {
            output.WriteLine("Temporary file of an earlier run moved to the Recycle Bin: " + file);
        }

        foreach (var id in result.IncompleteBackupIds)
        {
            output.WriteLine($"Interrupted import: {id}; recover it with: egsli recover {id} --yes");
        }

        foreach (var name in result.UnreadableRegistryEntries)
        {
            output.WriteLine("Unreadable registry entry (left untouched): " + name);
        }

        foreach (var warning in result.Warnings)
        {
            output.WriteLine("Warning: " + warning);
        }
    }

    public static void WriteRollbackResult(TextWriter output, RollbackResult result)
    {
        output.WriteLine($"{(result.IsRecovery ? "Recovery" : "Rollback")} result: {result.Outcome}");
        if (result.Refusal is { } refusal)
        {
            output.WriteLine($"Refused ({refusal.Kind}): {refusal.Message}");
            if (refusal.Processes.Count > 0)
            {
                output.WriteLine("  Processes: " + Describe(refusal.Processes));
            }
        }

        if (result.RevisionRepaired || (result.Outcome == RollbackOutcome.DryRun && result.RevisionBefore is null && result.RevisionAfter is not null))
        {
            output.WriteLine(string.Create(
                Inv,
                $"Revision.json is unreadable; {(result.Outcome == RollbackOutcome.DryRun ? "it would be rewritten" : "it was rewritten")} with number {result.RevisionAfter?.Number}."));
        }
        else if (result.RevisionBefore is { } before)
        {
            output.WriteLine(string.Create(
                Inv,
                $"Revision.json number: {before.Number}{(result.RevisionAfter is { } after ? " -> " + after.Number.ToString(Inv) : result.Outcome == RollbackOutcome.DryRun ? " (would become current + 1 if any entry changes)" : " (unchanged)")}"));
        }

        if (result.PreRollbackCopyPath is not null)
        {
            output.WriteLine("Copy of the registry before the changes: " + result.PreRollbackCopyPath);
        }

        if (result.Games.Count == 0 && result.Refusal is null)
        {
            output.WriteLine("Nothing of this import is left to undo.");
        }

        foreach (var game in result.Games)
        {
            output.WriteLine($"  {game.Directory}{(game.Title is null ? string.Empty : " (" + game.Title + ")")} [{game.InstallationId}]");
            foreach (var action in game.Actions)
            {
                Line(output, action.Kind.ToString(), $"{action.Status}: {action.Path}{(action.Reason is null ? string.Empty : " - " + action.Reason)}");
            }
        }

        if (result.Refusal is null && result.GamesInLauncher.Count > 0)
        {
            output.WriteLine(
                "Already in the launcher, not undone (removing a game in the launcher would also delete its files): "
                + string.Join(", ", result.GamesInLauncher.Select(g => g.Title ?? g.Directory)));
        }

        foreach (var name in result.UnreadableRegistryEntries)
        {
            output.WriteLine("Unreadable registry entry (not of this import, left untouched): " + name);
        }

        if (result.Error is not null)
        {
            output.WriteLine("Error: " + result.Error);
        }
    }

    public static void WriteDismissResult(TextWriter output, DismissResult result)
    {
        if (result.Path is not null)
        {
            output.WriteLine("Folder: " + result.Path);
        }

        if (result.JournalError is not null)
        {
            output.WriteLine("Journal: " + result.JournalError);
        }

        output.WriteLine(result.Outcome switch
        {
            DismissOutcome.DryRun => "Result: DryRun - every check passed; with --yes the whole folder goes to the Recycle Bin.",
            DismissOutcome.Recycled when result.Warnings.Count > 0 => "Result: Recycled (not confirmed, see the warning) - the folder is gone; it no longer blocks imports.",
            DismissOutcome.Recycled => "Result: Recycled - the folder was moved to the Recycle Bin; it no longer blocks imports.",
            DismissOutcome.Refused => $"Refused ({result.RefusalKind}): {result.Error}",
            _ => $"Result: Failed - {result.Error}",
        });

        foreach (var warning in result.Warnings)
        {
            output.WriteLine("Warning: " + warning);
        }
    }

    public static void WriteCleanupResult(TextWriter output, CleanupResult result)
    {
        if (result.RefusalKind is { } kind)
        {
            output.WriteLine($"Refused ({kind}): {result.Error}");
            return;
        }

        if (result.Items.Count == 0)
        {
            output.WriteLine("No leftover folders are recorded in this backup.");
        }

        foreach (var item in result.Items)
        {
            output.WriteLine($"  [{item.Status}] {item.Path}");
            if (item.RefusalKind is { } refusal)
            {
                Line(output, "Refused", refusal.ToString());
            }

            if (item.Reason is not null)
            {
                Line(output, "Reason", item.Reason);
            }

            if (item.Status is CleanupItemStatus.Planned or CleanupItemStatus.Recycled)
            {
                var atLeast = item.CountIsLowerBound ? "at least " : string.Empty;
                Line(output, "Content", string.Create(Inv, $"{atLeast}{item.FileCount} files, {atLeast}{TextReport.FormatBytes(item.TotalBytes)}"));
            }
        }

        if (result.Error is not null)
        {
            output.WriteLine("Error: " + result.Error);
        }
    }

    private static void Line(TextWriter output, string label, string value) =>
        output.WriteLine($"      {label + ":",-22}{value}");
}
