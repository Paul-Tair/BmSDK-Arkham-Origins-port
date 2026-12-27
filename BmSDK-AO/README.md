# BmSDK-AO: BmSDK for Batman: Arkham Origins

BmSDK lets you write mods for the Arkham games as C# scripts. It was made for Batman: Arkham City
([BmSDK-AC](https://github.com/Team-BmSDK/BmSDK-AC)). **BmSDK-AO** is a port of BmSDK-AC to
**Batman: Arkham Origins** on PC.

You need it to run script mods for Arkham Origins, such as
[Arkham Origins Split-Screen](#mods-that-use-it). On its own it changes nothing in the game.

Version 1.0.1. This is an unofficial port; it is not made or supported by the BmSDK team.
There are two downloads of the same files: the GitHub download with an installer, and the
**Nexus version** without one (see [Nexus version](#nexus-version-no-installer-copy-by-hand)).

## Requirements

- Windows 10 or 11.
- **Batman: Arkham Origins from Steam**, current version. BmSDK-AO only knows that build of
  `BatmanOrigins.exe` (build stamp `0x53597942`, 24 April 2014). The installer checks this for you.
- Nothing else: BmSDK-AO brings its own copy of the .NET 10 runtime, so you don't have to install .NET.

## Install

1. Download and extract this folder (right-click the zip, **Extract All**). Don't run anything from
   inside the zip.
2. Close the game if it is running.
3. Double-click **Install.bat**.
   - A window opens and finds the game through Steam. If it can't, it asks you to pick the
     "Batman Arkham Origins" folder (in Steam: right-click the game, **Manage**, **Browse local files**).
   - If the game is in a protected folder such as Program Files, Windows asks for administrator
     permission. Say yes; the setup carries on in a new window.
4. When it says **Finished**, close the window and start the game from Steam as usual.

Windows may warn that Install.bat is from the internet ("Windows protected your PC"). Click
**More info**, then **Run anyway**. Install.bat only starts `installer\BmSDK-AO-Setup.ps1` with
Windows PowerShell; you can open both files in Notepad to see exactly what they do.

### What the installer changes

It copies the contents of `files\Binaries\Win32` into the game's
`SinglePlayer\Binaries\Win32` folder:

| File | What it is |
| --- | --- |
| `dinput8.dll` | [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader) 9.7.2. The game loads it at start, and it loads the plugins in `plugins\` |
| `plugins\BmSDK.Host.asi` | Starts BmSDK inside the game (and writes `BmSDK.Host.log`) |
| `sdk\` | BmSDK itself (`BmSDK.dll`), the C# compiler that builds script mods, and the .NET 10 runtime |

If a file it would replace is already there (for example a `dinput8.dll` from another mod), that file
is first copied to `SinglePlayer\_BmSDK-AO-backup\`. The installer checks every copied file and
writes a list of what it installed to `Binaries\Win32\BmSDK-AO.install.json`. No other game files are
touched.

### Installing by hand instead

Copy everything inside `files\Binaries\Win32` into
`<your game folder>\SinglePlayer\Binaries\Win32`, and let Windows merge the folders. (Without the
installer there is no install record; Uninstall.bat can still remove the files by name.)

### Nexus version (no installer, copy by hand)

The "Nexus version" holds the same BmSDK-AO files as the GitHub download, without Install.bat,
Uninstall.bat, the installer script, the source zip and the class dumper (`extras`); those are only
in the GitHub download. Its files are laid out exactly as they go into the game folder.

1. Close the game if it is running.
2. Extract the download (right-click the zip, **Extract All**). Open the extracted
   `BmSDK-AO 1.0.1 Nexus version` folder.
3. Open the game folder: in Steam, right-click **Batman: Arkham Origins**, **Manage**, **Browse local
   files**. It is the folder that contains `SinglePlayer`.
4. Look in `SinglePlayer\Binaries\Win32` of the game folder. If a `dinput8.dll` is already there, it
   belongs to another mod: copy it somewhere safe first, because BmSDK-AO's (Ultimate ASI Loader)
   replaces it. If the other one was an ASI loader too, that mod's `.asi` plugins are still loaded.
5. Drag the `SinglePlayer` folder from the download into the game folder. Windows says the folder
   already exists: choose to merge it (**Yes**), and **Replace** the files if it asks.
6. Check: `SinglePlayer\Binaries\Win32` of the game folder now has `dinput8.dll`,
   `plugins\BmSDK.Host.asi` and an `sdk` folder with about 287 files.

Then start the game from Steam as usual. To see that it works, follow
[Check that it works](#check-that-it-works) below (`examples\AO_Hello.cs` is in the Nexus version too).

If your antivirus program removes or blocks `dinput8.dll` or `BmSDK.Host.asi`: both are DLLs that load
into the game, which is what some antivirus programs warn about. They are the same files as in the
GitHub download, where the source is published.

## Changes in 1.0.1

- `BmSDK.Host.asi` is now a normal release build of the same source code (in 1.0.0 it was a debug
  build), with a file description and version. It is smaller (306 KB instead of 2.2 MB), and it no
  longer contains folder paths of the PC it was built on. Some antivirus programs had flagged the
  1.0.0 build as suspicious. Nothing else changed; it was tested in the game with the split-screen mod.
- If you have 1.0.0, updating is optional: install 1.0.1 over it the same way.

## Check that it works

1. Create the folder `SinglePlayer\BMGame\Scripts` in the game folder, if it isn't there.
2. Copy `examples\AO_Hello.cs` into it.
3. Start the game and wait for the main menu, then close the game.
4. Open `SinglePlayer\Binaries\Win32\BmSDK.log` with Notepad. It should contain
   `AO_Hello: Main() ran - BmSDK is running inside Arkham Origins` and `AO_Hello: main menu reached`.

Delete `AO_Hello.cs` again afterwards if you like (it only writes to the log; in a game, J writes one
line per player).

## Where mods go

BmSDK builds every script mod when the game starts:

- **Loose scripts**: `.cs` files in `SinglePlayer\BMGame\Scripts` (and its subfolders) are built
  together as one mod.
- **Packaged mods**: `SinglePlayer\BMGame\Mods\<mod name>\mod.toml` plus the mod's
  `scripts\*.cs`. Each such folder is built as its own mod, and the mod's scripts can read its
  `mod.toml`. Mods that come with an installer put themselves there.

If any script of a mod has an error, that whole mod is not loaded; `BmSDK.log` lists the errors.
While the game is running, BmSDK rebuilds a mod whenever one of its `.cs` files changes, so for
playing it is safest to change scripts only while the game is closed.

## Log files

Both are in `SinglePlayer\Binaries\Win32`, and both start fresh every time the game starts:

- `BmSDK.log`: BmSDK and the scripts (which mods loaded, compile errors, what scripts log).
- `BmSDK.Host.log`: each start-up step of BmSDK, and a **CRASH REPORT** if the game crashes.

If the game crashes, copy these two files somewhere **before** starting the game again, or they
are overwritten.

## Uninstall

Close the game and double-click **Uninstall.bat**. It removes exactly the files listed in the
install record, puts back any files the install had replaced, removes the folders it created (if
they are empty) and, if you agree, the log files.

`BMGame\Scripts` and `BMGame\Mods` are left alone: without BmSDK they do nothing. Mods with their
own uninstaller should be removed with it (before or after, it doesn't matter).

By hand (also for the Nexus version): close the game and delete `dinput8.dll` (unless another mod
uses it), `plugins\BmSDK.Host.asi`, the `sdk` folder, `BmSDK.log`, `BmSDK.Host.log` and
`BmSDK-AO.install.json` (if there is one) from `SinglePlayer\Binaries\Win32`. If you had saved another
mod's `dinput8.dll` before installing, put it back.

## Mods that use it

- **Arkham Origins Split-Screen**: local split-screen co-op for up to four players (separate download).

## What is different from BmSDK for Arkham City

The changes are listed in [`source/ORIGINS-PORT.md`](source/ORIGINS-PORT.md). In short:

- BmSDK-AO recognises the Origins Steam build and uses Origins' own addresses (engine start-up, object
  and name tables, package loading, garbage collection and the script-call machinery).
- The C# classes for the game (`BmSDK.Engine`, `BmSDK.BmGame` and so on) were generated from Arkham
  Origins itself, from the classes loaded at the main menu. Classes that only exist inside a level's
  own script package (`BmScript.*`) are not in the bindings; scripts can still find them at run time.
- BmSDK-AC's loader for DLC bundles is switched off on Origins (Origins' DLC code differs).
- `BmSDK.Host.log` records start-up and crashes, and the host only hooks the game after checking the
  game's code at that address.
- The class dumper (`extras\BmSDK.Generator.asi`) works on Origins and writes its output next to the
  game exe.

Most of BmSDK's documentation at [bmsdk.dev](https://bmsdk.dev/docs) applies, but its examples use
Arkham City classes; Origins' classes and functions have different names in places.

## For mod makers

- `source\BmSDK-AO-source.zip` is the full source of this port (C++ host and class dumper, C#
  BmSDK, and the generated Origins bindings). Inside it, `README.md` is the original BmSDK-AC readme
  (building), and `ORIGINS-PORT.md` (also next to the zip) lists what changed.
- `extras\BmSDK.Generator.asi` is the class dumper used to make the Origins bindings. It is **not**
  installed. Read `extras\README.md` before using it: with it installed, pressing **P** or **L** in
  the game writes a class dump and then **closes the game**.

## Credits and licence

- BmSDK by Eli Kramer (etkramer) and the Team-BmSDK contributors, MIT licence; see `LICENSE.md`.
  BmSDK-AO is based on BmSDK-AC commit `a2f6a02`.
- Ultimate ASI Loader by ThirteenAG (MIT), the .NET runtime and Roslyn compiler by Microsoft and the
  .NET Foundation, and other components: see `THIRD-PARTY-NOTICES.md`.

BmSDK-AO is not associated with Warner Bros. Games, WB Games Montreal or Rocksteady Studios. All
product and company names are trademarks of their respective holders. Script mods are programs: only
install mods from people you trust.
