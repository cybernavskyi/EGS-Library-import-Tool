namespace EgsLibraryImporter.Cli;

internal sealed class CliUsageException(string message) : Exception(message);

internal enum CliCommand
{
    Help,
    Scan,
    Import,
    Backups,

    /// <summary><c>backups dismiss &lt;backupId&gt;</c>: a possibly interrupted backup folder goes to the Recycle Bin.</summary>
    BackupsDismiss,
    Rollback,
    Recover,
    Cleanup,
    Verify,
    LauncherStatus,
}

internal sealed record CliOptions
{
    public const string Usage = """
        EGS Library Importer - registers already downloaded Epic games in the Epic Games Launcher (EOSH registry).

        Usage:
          egsli scan <path> [<path>...] [--json] [--show-egi] [--verbose] [--allow-size-mismatch|--strict-sizes] [common options]
          egsli import <game folder> [<game folder>...] [--yes] [--allow-size-mismatch|--strict-sizes] [common options]
          egsli backups [common options]
          egsli backups dismiss <backupId> [--yes] [common options]
          egsli rollback <backupId> [--yes] [common options]
          egsli recover <backupId> [--yes] [common options]
          egsli cleanup <backupId> [--yes] [common options]
          egsli verify <game folder> [common options]
          egsli launcher status
          egsli --help

        Commands:
          scan       Read-only scan: finds game folders and classifies them. Nothing is written.
          import     Scans the given game folders and shows the import plan (including the .egi entries).
                     With --yes: checks, backs up the registry and writes the entries.
          backups    Lists import backups with a short summary of each journal; shows interrupted imports and
                     possibly interrupted ones (a registry copy without a usable journal; they block imports).
          backups dismiss
                     Shows (or with --yes moves to the Recycle Bin as a whole) one possibly interrupted backup
                     folder, after you checked the registry; nothing else is ever dismissed.
          rollback   Shows (or with --yes performs) the rollback of one import by its journal.
          recover    Shows (or with --yes performs) the recovery of an interrupted import: the game that was
                     being written is undone, completely imported games are kept, Revision.json is repaired.
          cleanup    Shows (or with --yes moves to the Recycle Bin) folders of replaced installations
                     recorded in the journal of one import.
          verify     Full SHA-1 check of every file of the game's manifest (slow on large games).
          launcher status
                     Lists running Epic processes that change the registry (read-only).

        Writing commands (import, rollback, recover, cleanup, backups dismiss) only print what they would do unless
        --yes is given.
        Anything removed goes to the Recycle Bin; nothing is deleted permanently.

        Options:
          --yes                  Perform the writing command (otherwise dry run).
          --allow-size-mismatch  Files with a different size only warn (default).
          --strict-sizes         Files with a different size make the game IncompleteFiles.
          --json                 scan: print the result as JSON.
          --show-egi             scan: print the .egi entry that would be written (revision = current + 1).
          --verbose              scan: list every folder skipped at the depth limit (otherwise only their number).
        Common options:
          --epic-data <dir>      Epic data root (default: %ProgramData%\Epic).
          --catalog <file>       Catalog cache (default: <epic-data>\EpicGamesLauncher\Data\Catalog\catcache.bin).
          --backup-dir <dir>     Backup folder (default: %LOCALAPPDATA%\EGS Library Importer\Backups).

        Exit codes:
          0  success (for a dry run: the plan was printed)
          1  invalid arguments
          2  I/O error, or a given path does not exist
          3  cancelled
          4  refused: a check failed or there is nothing to do; nothing was written
          5  failed part-way: the failing step was undone where possible; see the output
          6  verify: files are missing or differ
        """;

    public CliCommand Command { get; init; }

    public IReadOnlyList<string> Paths { get; init; } = [];

    public string? BackupId { get; init; }

    public bool Yes { get; init; }

    public bool Json { get; init; }

    public bool ShowEgi { get; init; }

    public bool Verbose { get; init; }

    public bool StrictSizes { get; init; }

    public string? EpicDataRoot { get; init; }

    public string? CatalogPath { get; init; }

    public string? BackupDir { get; init; }

    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            throw new CliUsageException("No command given.");
        }

        if (args[0] is "--help" or "-h" or "/?" or "help")
        {
            return new CliOptions { Command = CliCommand.Help };
        }

        var command = args[0].ToLowerInvariant() switch
        {
            "scan" => CliCommand.Scan,
            "import" => CliCommand.Import,
            "backups" => CliCommand.Backups,
            "rollback" => CliCommand.Rollback,
            "recover" => CliCommand.Recover,
            "cleanup" => CliCommand.Cleanup,
            "verify" => CliCommand.Verify,
            "launcher" => CliCommand.LauncherStatus,
            _ => throw new CliUsageException($"Unknown command '{args[0]}'."),
        };

        var start = 1;
        if (command == CliCommand.LauncherStatus)
        {
            if (args.Count < 2 || !string.Equals(args[1], "status", StringComparison.OrdinalIgnoreCase))
            {
                throw new CliUsageException("Only 'launcher status' is supported.");
            }

            start = 2;
        }

        var positional = new List<string>();
        bool yes = false, json = false, showEgi = false, verbose = false, allow = false, strict = false;
        string? epicData = null, catalog = null, backupDir = null;
        for (var i = start; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    return new CliOptions { Command = CliCommand.Help };
                case "--yes":
                    yes = true;
                    break;
                case "--json":
                    json = true;
                    break;
                case "--show-egi":
                    showEgi = true;
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                case "--allow-size-mismatch":
                    allow = true;
                    break;
                case "--strict-sizes":
                    strict = true;
                    break;
                case "--epic-data":
                    epicData = RequireValue(args, ref i, arg);
                    break;
                case "--catalog":
                    catalog = RequireValue(args, ref i, arg);
                    break;
                case "--backup-dir":
                    backupDir = RequireValue(args, ref i, arg);
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new CliUsageException($"Unknown option '{arg}'.");
                    }

                    positional.Add(arg);
                    break;
            }
        }

        if (allow && strict)
        {
            throw new CliUsageException("--allow-size-mismatch and --strict-sizes cannot be combined.");
        }

        if (command == CliCommand.Backups && positional.Count > 0)
        {
            if (!string.Equals(positional[0], "dismiss", StringComparison.OrdinalIgnoreCase))
            {
                throw new CliUsageException($"Unknown backups sub-command '{positional[0]}' (only 'backups dismiss <backupId>').");
            }

            if (positional.Count != 2)
            {
                throw new CliUsageException("backups dismiss takes exactly one backup id (see 'egsli backups').");
            }

            command = CliCommand.BackupsDismiss;
            positional.RemoveAt(0);
        }

        if (yes && command is not (CliCommand.Import or CliCommand.Rollback or CliCommand.Recover or CliCommand.Cleanup or CliCommand.BackupsDismiss))
        {
            throw new CliUsageException("--yes is only valid for import, rollback, recover, cleanup and backups dismiss.");
        }

        if ((json || showEgi || verbose) && command != CliCommand.Scan)
        {
            throw new CliUsageException("--json, --show-egi and --verbose are only valid for scan.");
        }

        if ((allow || strict) && command is not (CliCommand.Scan or CliCommand.Import))
        {
            throw new CliUsageException("--allow-size-mismatch and --strict-sizes are only valid for scan and import.");
        }

        string? backupId = null;
        switch (command)
        {
            case CliCommand.Scan or CliCommand.Import:
                if (positional.Count == 0)
                {
                    throw new CliUsageException("At least one folder is required.");
                }

                break;
            case CliCommand.Verify:
                if (positional.Count != 1)
                {
                    throw new CliUsageException("verify takes exactly one game folder.");
                }

                break;
            case CliCommand.Rollback or CliCommand.Recover or CliCommand.Cleanup or CliCommand.BackupsDismiss:
                if (positional.Count != 1)
                {
                    throw new CliUsageException("A backup id is required (see 'egsli backups').");
                }

                backupId = positional[0];
                positional.Clear();
                break;
            default:
                if (positional.Count > 0)
                {
                    throw new CliUsageException($"Unexpected argument '{positional[0]}'.");
                }

                break;
        }

        return new CliOptions
        {
            Command = command,
            Paths = positional,
            BackupId = backupId,
            Yes = yes,
            Json = json,
            ShowEgi = showEgi,
            Verbose = verbose,
            StrictSizes = strict,
            EpicDataRoot = epicData,
            CatalogPath = catalog,
            BackupDir = backupDir,
        };
    }

    private static string RequireValue(IReadOnlyList<string> args, ref int index, string option)
    {
        if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal)
                                    || string.IsNullOrWhiteSpace(args[index + 1]))
        {
            throw new CliUsageException($"Option '{option}' requires a value.");
        }

        index++;
        return args[index];
    }
}
