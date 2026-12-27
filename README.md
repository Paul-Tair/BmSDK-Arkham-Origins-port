# Arkham Origins Split-Screen and BmSDK-AO

Local split-screen co-op for up to four players for **Batman: Arkham Origins** on PC (Steam version),
and **BmSDK-AO**, the port of the BmSDK modding framework from Arkham City to Arkham Origins that the
co-op mod runs on.

Arkham Origins Split-Screen **1.1.0** with BmSDK-AO **1.0.1** (1.0.1 only rebuilds BmSDK-AO's host file;
see [its changes](BmSDK-AO/README.md#changes-in-101)).
This is an unofficial fan project; it is not affiliated with or endorsed by Warner Bros. Games,
WB Games Montréal, Rocksteady Studios or DC.

## New in 1.1.0

- Up to **four players** (2: top and bottom, 3: one on top and two below, 4: quarters), with everything
  the mod did for player 2 now done for every extra player.
- **Options > Split-screen** at the main menu to choose the character and suit of players 2, 3 and 4.
- More characters: **Deathstroke**, **the Joker** (Play As The Joker mod by DarkSheep) and **Bruce
  Wayne** (Initiation DLC), besides Batman and Robin, with their own gadget icons, combat moves and
  knockout effects.
- **Challenge maps**: one team score for all players, and nobody is left stuck at the start of a round.
- No combat slow motion with two or more players, a working crime-scene scanner, the cryptographic
  sequencer on its player's part of the screen, boss fights that belong to player 1, new keys
  (**H** removes a player, **[** moves the controllers along), and several crash fixes.

The full list of changes since 1.0.0 is in the mod's README:
[Changes in 1.1.0](ArkhamOrigins-SplitScreen/README.md#changes-in-110).

## Download

Go to the **[latest release](https://github.com/Paul-Tair/BmSDK-Arkham-Origins-port/releases/latest)**
and download both files:

1. **`BmSDK-AO.zip`**: BmSDK-AO 1.0.1. Install this first. If you already have 1.0.0, the mod works
   with it too; installing 1.0.1 over it is optional.
2. **`ArkhamOrigins-SplitScreen.zip`**: the split-screen mod, 1.1.0.

Or, on this page, click the green **Code** button and choose **Download ZIP**: that one file holds both
folders.

The mod is also on Nexus Mods as a **"Nexus version"**: the same files without the installers, to be
copied into the game folder by hand (instructions below).

## Install

### GitHub download (with installers)

1. Close the game.
2. Extract `BmSDK-AO.zip`, open the `BmSDK-AO` folder and double-click **`Install.bat`**.
3. Extract `ArkhamOrigins-SplitScreen.zip`, open the `ArkhamOrigins-SplitScreen` folder and
   double-click **`Install.bat`**. (Updating from 1.0.0: just run the new one; your settings are kept.)
4. Start the game, connect the controllers, and press **G** at the main menu once for each extra
   player.

Each installer finds the game through Steam (or asks for the folder), and each folder has an
`Uninstall.bat`. BmSDK-AO backs up any game file it replaces; reinstalling the mod keeps your settings
file. The installers are not signed, so Windows may warn that the file
came from the internet: choose **More info → Run anyway**, or before extracting, right-click the zip,
choose **Properties** and tick **Unblock**.

### Nexus version (no installers, copy by hand)

1. Close the game, and open the game folder: in Steam, right-click **Batman: Arkham Origins**,
   **Manage**, **Browse local files**. It is the folder that contains `SinglePlayer`.
2. **BmSDK-AO**: extract the `BmSDK-AO 1.0.1 Nexus version` download. If the game's
   `SinglePlayer\Binaries\Win32` already has a `dinput8.dll` from another mod, copy it somewhere safe
   first. Then drag the download's `SinglePlayer` folder into the game folder, and choose to merge the
   folders and replace the files.
3. **The mod**: extract the `ArkhamOrigins-SplitScreen 1.1.0 Nexus version` download. If you are
   updating, first delete the folder `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\scripts` in
   the game folder (keep `mod.toml` there to keep your characters). Then drag the download's
   `SinglePlayer` folder into the game folder and choose to merge the folders. If Windows asks about
   `mod.toml`, choose **Skip this file** to keep your characters.
4. Start the game, connect the controllers, and press **G** at the main menu once for each extra
   player.

Each Nexus download also has a `How to install - Nexus version.txt` with these steps in more detail,
and how to uninstall by hand.

Full instructions, controls, settings and known issues are in each folder's README:

- [`BmSDK-AO/README.md`](BmSDK-AO/README.md)
- [`ArkhamOrigins-SplitScreen/README.md`](ArkhamOrigins-SplitScreen/README.md)

## Requirements

- Batman: Arkham Origins, **Steam version** (the installers check the game build).
- One controller per player (up to four), and a keyboard for the mod's keys.
- Nothing else: BmSDK-AO brings its own copy of the .NET runtime.
- Optional: the **Robin mod** and the **Play As The Joker mod** by DarkSheep, to play as Robin or the
  Joker. They are not included here; get them from their author.

## Status

1.1.0 has been played on one PC with two players through the start of a new story and further story
sections (including the Copperhead and Deathstroke fights) and in combat challenge maps, and with three
and four players in story mode, with Batman, Robin, Deathstroke, the Joker and Bruce Wayne as the other
players. Large parts of the story and the side missions have not been played through with the mod yet,
and Copperhead's fight still stops with two or more players (see the mod's Known issues). If something
goes wrong, please [open an issue](https://github.com/Paul-Tair/BmSDK-Arkham-Origins-port/issues) and
attach the log files described under "Reporting a problem" in the split-screen mod's README.

## What is in this repository

| Folder | Contents |
| --- | --- |
| [`BmSDK-AO`](BmSDK-AO) | BmSDK for Arkham Origins: the files that go into the game, its installer, licences, an example script and the source code (`source`). |
| [`ArkhamOrigins-SplitScreen`](ArkhamOrigins-SplitScreen) | The split-screen mod: its scripts and settings file, its installer, and the development log (`docs`). |

The release zips contain exactly these two folders, one each.

## Credits

- **BmSDK** by Eli Kramer (etkramer), BitCrusader and Samuil Petrov (Samuil1337) of
  [Team-BmSDK](https://github.com/Team-BmSDK/BmSDK-AC), MIT licence. BmSDK-AO is a port of it.
- The **[Arkham City split-screen mod](https://github.com/etkramer/SplitScreenMod)** by Eli Kramer
  (etkramer), with contributions from Samuil Petrov, Kendoismebutmaybenot, Lucas Góes and CeZeY,
  which showed how this can be done. This mod was written for Arkham Origins; no code from the Arkham
  City mod is included.
- The **Robin mod** and the **Play As The Joker mod** by DarkSheep, which the split-screen mod can load
  from your own install.
- BmSDK-AO includes Ultimate ASI Loader (ThirteenAG), the .NET runtime and Roslyn compiler (.NET
  Foundation and contributors) and other components; see
  [`BmSDK-AO/THIRD-PARTY-NOTICES.md`](BmSDK-AO/THIRD-PARTY-NOTICES.md).

## Licence

BmSDK-AO is under the MIT licence: see [`BmSDK-AO/LICENSE.md`](BmSDK-AO/LICENSE.md) and the
`BmSDK-AO/licenses` folder for the included components.
