# Arkham Origins Split-Screen and BmSDK-AO

Local two-player split-screen co-op for **Batman: Arkham Origins** on PC (Steam version), and
**BmSDK-AO**, the port of the BmSDK modding framework from Arkham City to Arkham Origins that the
co-op mod runs on.

Version 1.0.0. This is an unofficial fan project; it is not affiliated with or endorsed by
Warner Bros. Games, WB Games Montréal, Rocksteady Studios or DC.

## Download

Go to the **[latest release](https://github.com/Paul-Tair/BmSDK-Arkham-Origins-port/releases/latest)**
and download both files:

1. **`BmSDK-AO.zip`**: BmSDK-AO. Install this first.
2. **`ArkhamOrigins-SplitScreen.zip`**: the split-screen mod.

Or, on this page, click the green **Code** button and choose **Download ZIP**: that one file holds both
folders.

## Install

1. Close the game.
2. Extract `BmSDK-AO.zip`, open the `BmSDK-AO` folder and double-click **`Install.bat`**.
3. Extract `ArkhamOrigins-SplitScreen.zip`, open the `ArkhamOrigins-SplitScreen` folder and
   double-click **`Install.bat`**.
4. Start the game, connect two controllers, and press **G** at the main menu to add player 2.

Each installer finds the game through Steam (or asks for the folder), and each folder has an
`Uninstall.bat`. BmSDK-AO backs up any game file it replaces; reinstalling the mod keeps your settings
file. The installers are not signed, so Windows may warn that the file
came from the internet: choose **More info → Run anyway**, or before extracting, right-click the zip,
choose **Properties** and tick **Unblock**.

Full instructions, controls, settings (such as playing player 2 as Robin) and known issues are in
each folder's README:

- [`BmSDK-AO/README.md`](BmSDK-AO/README.md)
- [`ArkhamOrigins-SplitScreen/README.md`](ArkhamOrigins-SplitScreen/README.md)

## Requirements

- Batman: Arkham Origins, **Steam version** (the installers check the game build).
- Two controllers (one per player), and a keyboard for the mod's keys.
- Nothing else: BmSDK-AO brings its own copy of the .NET runtime.
- Optional: the **Robin mod by DarkSheep**, to play player 2 as Robin. It is not included here; get it
  from its author.

## Status

1.0.0 has been played by two people on one PC through the start of a new story (Blackgate prison, the
open world, the Batcave and Batwing fast travel). The rest of the story and the side missions have not
been played through with the mod yet. If something goes wrong, please
[open an issue](https://github.com/Paul-Tair/BmSDK-Arkham-Origins-port/issues) and attach the log
files described under "Reporting a problem" in the split-screen mod's README.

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
- The **Robin mod by DarkSheep**, which the split-screen mod can load from your own install for player 2.
- BmSDK-AO includes Ultimate ASI Loader (ThirteenAG), the .NET runtime and Roslyn compiler (.NET
  Foundation and contributors) and other components; see
  [`BmSDK-AO/THIRD-PARTY-NOTICES.md`](BmSDK-AO/THIRD-PARTY-NOTICES.md).

## Licence

BmSDK-AO is under the MIT licence: see [`BmSDK-AO/LICENSE.md`](BmSDK-AO/LICENSE.md) and the
`BmSDK-AO/licenses` folder for the included components.
