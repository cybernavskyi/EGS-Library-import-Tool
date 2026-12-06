# EGS Library Importer

EGS Library Importer adds games that are already on your disk to the Epic Games Launcher, so the launcher shows them as installed and does not download them again. It is meant for the cases where the files are still there but the launcher has forgotten them: after reinstalling Windows or the launcher, after moving games to another drive, or after copying them from another computer.

## What it does and what it does not do

- It does not copy, move or change the files of the games themselves.
- It adds an entry to the launcher's list of installed games, and one small file that names the game to the hidden `.egstore` folder inside each game folder.
- Before it changes anything, it saves a backup of the launcher's list of installed games.
- An import can be undone from the import history for as long as its backup is kept (the backups of the last 10 imports).
- Anything it removes goes to the Recycle Bin. Nothing is deleted permanently.
- While the Epic Games Launcher is running, it changes nothing. It can close the launcher for you, but only after you confirm.
- It can only add a game that belongs to the account the launcher has loaded the library for on this computer. The launcher must have been signed in and loaded your library at least once.

## Requirements

- Windows 10 version 1809 or newer, or Windows 11, 64-bit (x64).
- The Epic Games Launcher, installed and started at least once.

You do not need to install .NET: the program already includes what it needs.

## How to use it

1. Add the folders where your Epic games are stored, with "Add folder..." or by typing a path. Each folder is searched together with its subfolders. The program may also suggest folders that hold games the launcher already knows about.
2. Click "Search for games". The search only reads; nothing is changed.
3. Look at the status of each found game. The main ones are:
   - Ready to import: the game was recognized and all its files are in place.
   - Can replace an old entry: the launcher lists this game for another folder where the installation was never finished or which no longer exists. Importing replaces that old entry with this folder.
   - Already in the launcher: the launcher already knows this game in this folder. Nothing to do.
   - Registered elsewhere: the launcher lists the game in a way the program will not change on its own, for example another existing folder.
   - Files missing: some of the game's files are not there, for example an unfinished copy.
   - Not in your library: the game is not in the launcher's list of games for the signed-in account.
   - Not recognized: the program cannot tell which game the folder contains.
   - Can't be read: the game's information files are missing, damaged or in an unknown format.
   - Conflicting game info: the small file in the folder that names the game points to a different game. The program never overwrites it.

   Select a game to see what its status means and what you can do about it.
4. If the launcher is running, close it with the "Close launcher" button (you are asked to confirm) or yourself, including its icon next to the clock.
5. Tick the games to import and click "Import selected games...". The program shows exactly what will be added and asks for confirmation. An import takes a few seconds and cannot be stopped once it has started.
6. Start the Epic Games Launcher. The imported games should show as installed. If an imported game shows as installed but does not start, close the launcher completely, including its icon next to the clock, and start it again: the launcher lets you start a newly added game only from its second start.

### Undoing an import

Open the import history and use "Undo" next to an import, or "Undo last import". The games show as not installed in the launcher again. The games' own files stay on the disk; the small file the import added to each game's `.egstore` folder is moved to the Recycle Bin. You see what will be changed and confirm first.

### Add-ons (DLC)

The program does not register add-ons. After importing a game:

1. Open the Epic Games Launcher and install the game update if one is offered.
2. Turn the add-on on in the game's add-ons list.

The launcher checks the add-on files that are already on the disk and does not download them again. If the add-ons list is missing, the switch does nothing, or the Update button stays after the update has finished, restart the launcher and try again.

### An import that did not finish

If the computer turned off or the program was closed during an import, the program notices it at the next start and shows a message at the top of the window. Recovering undoes the changes made for a game that was not added completely and keeps the games that were added completely. New games cannot be imported until the unfinished import is recovered. If a backup's record cannot be read, the program asks you to check the backup and move it to the Recycle Bin before importing.

### Old folders left over

When an import replaces an old, unfinished entry, the files in the old folder are not touched. Afterwards you can use "Move old folders to the Recycle Bin..." (also available from the import history). You see which folders would be moved and confirm first.

### Checking a game's files

"Check all files" reads every file of a game and compares it with the game's information file. It only reads, it can be slow for large games, and you can stop it at any time.

## Where the program keeps its data

Settings (your list of folders) and backups are stored in `%LOCALAPPDATA%\EGS Library Importer`. The backups of the last 10 imports are kept; older ones are moved to the Recycle Bin.

## Command-line client: egsli

`egsli` does the same work from a console.

| Command | What it does |
| --- | --- |
| `egsli scan <path>...` | Read-only scan: finds game folders and classifies them. `--json`, `--show-egi` and `--verbose` change the output. |
| `egsli import <game folder>...` | Shows the import plan; with `--yes`, checks, backs up the launcher's list and writes the entries. |
| `egsli backups` | Lists import backups; shows interrupted imports and possibly interrupted ones. |
| `egsli backups dismiss <backupId>` | Shows, or with `--yes` moves to the Recycle Bin, one possibly interrupted backup folder. |
| `egsli rollback <backupId>` | Shows, or with `--yes` performs, the undo of one import. |
| `egsli recover <backupId>` | Shows, or with `--yes` performs, the recovery of an interrupted import. |
| `egsli cleanup <backupId>` | Shows, or with `--yes` moves to the Recycle Bin, the folders of replaced installations recorded for that import. |
| `egsli verify <game folder>` | Full SHA-1 check of every file in the game's manifest (slow on large games). |
| `egsli launcher status` | Lists running Epic processes that change the launcher's list (read-only). |

The commands that write (`import`, `rollback`, `recover`, `cleanup`, `backups dismiss`) only print what they would do unless you add `--yes`. `egsli --help` shows all options, including `--epic-data`, `--catalog` and `--backup-dir`, and the exit codes.

## Building from source

You need the .NET SDK 10.

```
dotnet build EgsLibraryImporter.sln
dotnet test
```

The window is built to `src/EgsLibraryImporter.App/bin/x64/<Configuration>/net10.0-windows10.0.17763.0/win-x64/EgsLibraryImporter.exe` (for example `Release` with `dotnet build EgsLibraryImporter.sln -c Release`). The command-line client is built to `tools/EgsLibraryImporter.Cli/bin/<Configuration>/net10.0/egsli.exe` and needs the .NET 10 runtime.

For testing, the window accepts these start-up arguments:

- `--epic-data <folder> --data-dir <folder>`, given together: test mode. The program reads and changes only test Epic data in the first folder, and keeps its own settings and backups in the second. The real Epic Games Launcher is neither checked nor closed. Both folders must exist, be given as full paths, and be separate from the real ones.
- `--theme light` or `--theme dark`: forces the window's colours.

## Limitations

- This project is not affiliated with Epic Games.
- It was tested with the version of the Epic Games Launcher that the author had. The launcher's list of installed games is an internal format of the launcher and may change with a launcher update.
- Games that have prerequisites (components the launcher installs together with a game) are imported with a warning.

## Credits

This project grew out of [Epic Games Import Tool](https://github.com/FFouetil/EpicGamesImportTool) by FFouetil. A fork with fixes and builds was made by Letoonik: [EpicGamesLibraryImporter](https://github.com/Letoonik/EpicGamesLibraryImporter). Version 2.0 was rewritten from scratch; the old code remains in the repository history.

## License

GPL-3.0. See [LICENSE](LICENSE).
