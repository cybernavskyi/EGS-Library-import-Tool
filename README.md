# EGS Library Importer

Adds games that are already on your disk to the Epic Games Launcher, so the launcher shows them as installed and does not download them again.

**English** · [Українська](README.uk.md) · [Русский](README.ru.md)

[![Latest release](https://img.shields.io/github/v/release/cybernavskyi/EGS-Library-import-Tool)](https://github.com/cybernavskyi/EGS-Library-import-Tool/releases/latest)
[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)
[![Platform: Windows 10/11 x64](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)](https://github.com/cybernavskyi/EGS-Library-import-Tool/releases/latest)
[![Interface: EN, RU, UK](https://img.shields.io/badge/interface-EN%20%C2%B7%20RU%20%C2%B7%20UK-informational)](#interface-language)

![EGS Library Importer window: found games with their statuses](docs/images/app-en.png)

## Why you may need it

The game files are still on your disk, but the launcher has forgotten them. This happens:

- after reinstalling Windows or the launcher;
- after moving games to another drive;
- after copying games from another computer.

## Is it safe

> [!NOTE]
> The program never copies, moves or changes the files of the games themselves.

- It adds an entry to the launcher's list of installed games, and one small file that names the game to the hidden `.egstore` folder inside each game folder. With the new launcher, the program only reads its list of installed games and never changes it: it prepares a file for each chosen game, and the launcher adds the game itself on its next start.
- Before it changes anything, it saves a backup of the launcher's list of installed games.
- An import can be undone from the import history for as long as its backup is kept (the backups of the last 10 imports).
- Anything it removes goes to the Recycle Bin. Nothing is deleted permanently.
- While the Epic Games Launcher is running, it changes nothing. It can close the launcher for you, but only after you confirm.
- With the old launcher, it can only add a game that belongs to the account the launcher has loaded the library for on this computer: the program checks this against the launcher's catalog. With the new launcher, the launcher itself checks that the game is on the account.

## Download and run

1. Open the [latest release](https://github.com/cybernavskyi/EGS-Library-import-Tool/releases/latest) and download the `.zip` file (for example `EGS-Library-Importer-2.1.0-win-x64.zip`).
2. Extract it anywhere.
3. Run `EgsLibraryImporter.exe`.

There is nothing to install: .NET and the Windows App SDK are already inside.

Requirements:

- Windows 10 version 1809 or newer, or Windows 11, 64-bit (x64).
- The Epic Games Launcher, installed and started at least once. It must have been signed in and loaded your library at least once.

Epic has released a new Epic Games Launcher. It installs itself in place of the old one and removes it. The program works with both and detects which one is installed.

> [!NOTE]
> The program is not signed, so Windows SmartScreen may show a warning on the first start. This is expected for unsigned programs. It was checked with Epic Games Launcher 20.3.11 and with the new launcher 0.130.0.

## How to use

1. Add the folders where your Epic games are stored. On the first start the window asks "Where are your Epic games stored?": click **Choose folder…**, or paste a path into the field and click **Add**. Each folder is searched together with its subfolders. The program may also offer folders under **Suggested by launcher**: add one with **Add**, or all of them with **Add all**. Later you can change the list under **FOLDERS (N)**; **Remove** only takes a folder off the list and does not touch files on the disk.
2. Click **Search for games**. The search only reads; nothing is changed. You can stop it with **Stop**. After the first search the button is called **Rescan**.
3. Look at the status of each found game. Use the filters **All**, **Ready**, **Issues** and **In launcher**, or type in the **Filter games…** field. Click a game to see **STATUS DETAILS** (what the status means) and **NEXT STEP** (what you can do). All statuses are described in the table below.
4. If the launcher is running, close it with **Close launcher** (the program asks you to confirm with **Close now**; **Keep open** cancels), or close it yourself, including its icon next to the clock. With the new launcher, before closing it with the button, the program saves a copy of its list of games to the backup folder.
5. Tick the games to import (**Select all ready** ticks all games that are ready) and click **Import (N)**, where N is the number of ticked games. The program shows exactly what will be added. Click **Confirm import** to start, or **Cancel** to leave without changes. An import takes a few seconds and cannot be stopped once it has started.
6. Start the Epic Games Launcher. The imported games should show as installed. With the new launcher, the program only prepares a file for each game, and the launcher adds the game itself on its next start, without downloading it again. If the launcher is open, quit it from its icon next to the clock and open it again. Until the launcher has added the games, they have the status **Waiting for launcher start**.

> [!TIP]
> With the old launcher: if an imported game shows as installed but does not start, close the launcher completely, including its icon next to the clock, and start it again. The launcher lets you start a newly added game only from its second start.

## Game statuses

| Status | What it means | What to do |
| --- | --- | --- |
| Ready to import | The game was recognized and all its files are in place. The launcher does not list this folder yet. | Keep it ticked and click **Import (N)**. |
| Replaces old entry | The launcher lists this game for another folder where the installation was never finished or which no longer exists. Importing replaces that old entry with this folder. This status appears only with the old launcher. | Tick the game if you want to use this copy. A backup is made first. Afterwards you can move the old folder to the Recycle Bin. |
| Already in launcher | The launcher already knows this game in this folder. | Nothing to do. If the launcher does not show the game, restart it. |
| Registered elsewhere | The launcher already lists the game in another existing folder, or its entry is damaged. | If you want to use this folder instead, uninstall the other copy in the launcher and click **Rescan**. With the new launcher this status always blocks the import: the program never replaces the new launcher's entries. If the other folder no longer exists, start the launcher and close it: it removes that entry itself, then click **Rescan**. If both copies exist, uninstall the other one in the launcher (this deletes its files) and click **Rescan**. |
| Files missing | Some of the game's files are not there, for example after an unfinished download or copy. | Finish copying the game, or install or repair it in the launcher, then click **Rescan**. |
| Not in library | The game is not in the library of the account the launcher is signed in to, or the launcher has not synced it yet. | Sign in to the launcher with the account that owns the game, let the library load, close the launcher and click **Rescan**. |
| Not recognized | The program cannot tell which game the folder contains. | Open the launcher signed in to your account to refresh its catalog, close it and click **Rescan**. |
| Can't be read | The game's information file (manifest) is missing, damaged or in an unsupported format. | This folder cannot be imported. Install or repair the game in the launcher. |
| Conflicting game info | The small file in the folder that names the game points to a different game. The program never overwrites it. If that file cannot be opened, the status is called "Game info can't be read". | If the folder really holds this game, move the conflicting file (its name is in the technical details) out of the folder and click **Rescan**. If the file could not be read, close programs that may be using it, check read permissions and search again. |
| Waiting for launcher start | The file for the launcher is already in place. The launcher adds the game the next time it starts. | Start the launcher (if it's open, quit it from its icon next to the clock and open it again). The games will appear by themselves. |
| Launcher list unreadable | The launcher's list of installed games can't be read, so it's unknown whether this game is already there. | Start Epic Games Launcher once, close it and search again. The note at the top tells more. |
| Launcher not found | Epic Games Launcher's data wasn't found on this computer, so the game can't be added yet. | Install Epic Games Launcher, start it, sign in, close it and search again. |

## Undoing an import

Open **History** and click **Undo** next to an import, or click **Undo last import** on the **Games** screen. The program shows what will be changed, and you confirm with **Undo import**. The games show as not installed in the launcher again. The games' own files stay on the disk; the small file the import added to each game's `.egstore` folder is moved to the Recycle Bin.

With the new launcher, an import can be undone only while the launcher has not started: the prepared files go to the Recycle Bin. Games the launcher has already added are not undone by the program. Do not remove such a game through the launcher: it would delete the game's files.

## Add-ons (DLC)

The program does not register add-ons. After importing a game:

1. Open the Epic Games Launcher and install the game update if one is offered.
2. Turn the add-on on in the game's add-ons list.

The launcher checks the add-on files that are already on the disk and does not download them again. If the add-ons list is missing, the switch does nothing, or the Update button stays after the update has finished, restart the launcher and try again. The add-ons the program found are listed in the game's details under **ADD-ONS (DLC)**.

## An import that did not finish

If the computer turned off or the program was closed during an import, the program notices it at the next start and shows **An import didn't finish** at the top of the window. Click **Recover…** and confirm with **Recover**. Recovery undoes the changes made for a game that was not added completely and keeps the games that were added completely. New games cannot be imported until the unfinished import is recovered. With the new launcher, recovery moves the files prepared for games that were not finished to the Recycle Bin.

If a backup's record cannot be read, the program shows **A backup needs checking** and asks you to check the backup and move it to the Recycle Bin (**Move to Recycle Bin…**, then **Move to Recycle Bin**) before importing.

## Old folders left over

When an import replaces an old, unfinished entry, the files in the old folder are not touched. The import result shows **Old folders left over**, and you can click **Move old folders to Recycle Bin…** there or later in **History**. You see which folders would be moved and confirm first.

## Checking a game's files

Select a game and click **Verify files**. The program reads every file of the game and compares it with the game's manifest. It only reads, it can take from minutes to hours for large games, and you can stop it at any time with **Stop**. The result is **All files intact** or **Some files differ**.

## Interface language

The interface is available in English, Ukrainian and Russian.

- By default it follows your Windows language: Russian or Ukrainian if Windows is set to one of them, otherwise English (**Auto (Windows)**).
- To choose a language yourself, use the language button at the top of the window: **Auto (Windows)**, Русский, Українська or English. The choice is saved.
- The start-up argument `--lang en`, `--lang ru` or `--lang uk` overrides the saved choice and the Windows language.

> [!NOTE]
> Ukrainian and Russian are available starting with version 2.1.0. Version 2.0.0 has an English-only interface, and some of its button names differ from this guide.

## Where the program keeps its data

Settings (your list of folders and the interface language) and backups are stored in `%LOCALAPPDATA%\EGS Library Importer`. The backups of the last 10 imports are kept; older ones are moved to the Recycle Bin.

## Limitations

- This project is not affiliated with Epic Games.
- It was tested with the version of the Epic Games Launcher that the author had. The launcher's list of installed games is an internal format of the launcher and may change with a launcher update.
- Games that have prerequisites (components the launcher installs together with a game) are imported with a warning.
- Without the old launcher's catalog (that is, with the new launcher), game names are taken from folder names and add-ons (DLC) are not detected.

## Advanced

<details>
<summary>Command-line client: egsli</summary>

`egsli` does the same work from a console. Its texts are in English only.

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

The commands that write (`import`, `rollback`, `recover`, `cleanup`, `backups dismiss`) only print what they would do unless you add `--yes`. `scan` and `import` also accept `--allow-size-mismatch` (files of a different size only warn; this is the default) and `--strict-sizes` (such a game gets the status "Files missing"). `egsli --help` shows all options, including `--epic-data`, `--catalog` and `--backup-dir`, and the exit codes.

</details>

<details>
<summary>Building from source</summary>

You need the .NET SDK 10.

```
dotnet build EgsLibraryImporter.sln
dotnet test
```

The window is built to `src/EgsLibraryImporter.App/bin/x64/<Configuration>/net10.0-windows10.0.17763.0/win-x64/EgsLibraryImporter.exe` (for example `Release` with `dotnet build EgsLibraryImporter.sln -c Release`). The command-line client is built to `tools/EgsLibraryImporter.Cli/bin/<Configuration>/net10.0/egsli.exe` and needs the .NET 10 runtime.

</details>

<details>
<summary>Start-up arguments for testing</summary>

The window accepts these start-up arguments:

- `--epic-data <folder> --data-dir <folder>`, given together: test mode. The program reads and changes only test Epic data in the first folder, and keeps its own settings and backups in the second. The real Epic Games Launcher is neither checked nor closed. Both folders must exist, be given as full paths, and be separate from the real ones.
- `--theme light` or `--theme dark`: forces the window's colours.
- `--lang en`, `--lang ru` or `--lang uk`: forces the interface language.

</details>

## Credits

This project grew out of [Epic Games Import Tool](https://github.com/FFouetil/EpicGamesImportTool) by FFouetil. A fork with fixes and builds was made by Letoonik: [EpicGamesLibraryImporter](https://github.com/Letoonik/EpicGamesLibraryImporter). Version 2.0 was rewritten from scratch; the old code remains in the repository history.

## License

GPL-3.0. See [LICENSE](LICENSE).
