# Arkham Origins Split-Screen

Local two-player split-screen co-op for **Batman: Arkham Origins** on PC: two people, two controllers,
one screen split top and bottom, playing the story together.

Version 1.0.0. It is a script mod for
[BmSDK-AO](#requirements), and it was made with the
[Arkham City split-screen mod](https://github.com/etkramer/SplitScreenMod) by etkramer as the model.

## Status

The mod has been played by two people on one PC (Steam version, all DLC) through the start of a new
story: Blackgate prison, the open world, the Batcave and Batwing fast travel, with player 2 as Batman
and as Robin. The rest of the story and the side missions have not been played through with the mod
yet, so expect rough spots later on, and please report them
(see [Reporting a problem](#reporting-a-problem)).

## What it does

- Splits the screen top and bottom, each half in the game's 16:9 shape (with black bars at the sides).
- Gives player 2 his own HUD, with his own gadget list and icons.
- Detective mode works for both players; each sees both players as green skeletons.
- The world around player 2 is loaded too, so he can explore away from player 1, and enemies near
  player 2 wake up, see him, and fight whichever player is nearest.
- Player 2 follows player 1 through doors, vents, fast travel, checkpoints and map loads.
- Scripted story moments (for example the counter tutorial in Blackgate) are played by player 1, as
  in single player, and an interrogation's conversation plays for whoever is interrogating.
- Both players' health and armour refill after a fight.
- Player 1 can use the map and the Batwing fast travel with two players.
- Fixes a crash when quitting to the main menu with two players.
- With two players, switches off depth of field, bloom and motion blur on player 2's half. The game
  draws their blur in the wrong place on the second half of the screen, which showed as a large,
  blurred, misaligned copy of the picture (also at the main menu). Player 1's half is not changed. With
  one player everything is back. Nothing is changed in your settings files.
- Player 2's character can be chosen in a settings file: Batman (the default) in any suit, or another
  playable character. Robin (from the Robin mod by DarkSheep) gets his own combat moves.

By design, only player 1 can pause the game, quit, and fully use the map.

## Requirements

1. **Batman: Arkham Origins** from Steam (current version).
2. **BmSDK-AO 1.0.0** installed first. It is the separate "BmSDK-AO" download; run its Install.bat.
3. **Two game controllers** connected (one per player), and a keyboard for the mod's keys.
4. Optional: the **Robin mod by DarkSheep**, only if you want player 2 to be Robin. It is not included;
   get it from its author.

## Install

1. Install BmSDK-AO first (see above).
2. Download and extract this folder (right-click the zip, **Extract All**).
3. Close the game if it is running.
4. Double-click **Install.bat**.
   - It finds the game through Steam, or asks you to pick the "Batman Arkham Origins" folder.
   - If the game is in a protected folder such as Program Files, Windows asks for administrator
     permission. Say yes; the setup carries on in a new window.
5. When it says **Finished**, close the window.

Windows may warn that Install.bat is from the internet. Click **More info**, then **Run anyway**.
Install.bat only starts `installer\SplitScreen-Setup.ps1` with Windows PowerShell; you can open both
in Notepad to see what they do.

### What the installer changes

It puts the mod in `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\`:

```
ArkhamOriginsSplitScreen\
    mod.toml                 the settings file (player 2's character)
    install-record.json      what the installer put there
    scripts\AO_*.cs          the mod's 16 scripts; BmSDK builds them when the game starts
```

- If you install again over an older version, your `mod.toml` is kept.
- If it finds older copies of the mod's scripts loose in `BMGame\Scripts` (`AO_*.cs`), it asks to
  move them to `BMGame\_SplitScreen-old-scripts\` first, because they would run twice otherwise.
- No game files are changed.

### Installing by hand instead

Copy the folder `files\ArkhamOriginsSplitScreen` into `SinglePlayer\BMGame\Mods\` (create `Mods` if
it isn't there), so that the path is `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\mod.toml`.
Make sure no other copy of the `AO_*.cs` scripts is in `BMGame\Scripts`.

## Playing

1. Connect both controllers, then start the game.
2. At the **main menu**, press **G** on the keyboard. Player 2 joins on the second controller and the
   screen splits.
3. Player 1 starts a new story or continues one as usual.

### Keys (keyboard)

| Key | What it does |
| --- | --- |
| **G** | At the main menu: add player 2 |
| **O** | At the main menu: remove player 2 |
| **T** | Move everyone to player 1 |
| **Y** | Move everyone to player 2 |
| **U** | If a player is left stuck holding a thug after an interrogation, frees him |

For troubleshooting only (all are on at the start; you normally don't need them): **F2** health
refill, **F4** enemies seeing player 2, **F5** map and Batwing fix, **F6** waking enemies near
player 2, **F7** loading the world around player 2, **F8** enemies fighting the nearest player,
**F10** depth of field, bloom and motion blur off on player 2's half. These switch that part of the
mod off and on again. **F9** and **K** write reports to `BmSDK.log`. **F3** is an experimental Batwing
launch from the Batcave.

## Choosing player 2's character

Open `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\mod.toml` with Notepad. At the bottom is

```toml
[options]
players = [
    ["Playable_Batman", "Std"],
]
```

Change the two names and save the file: first the character, then the suit. Examples:

| Line | Player 2 |
| --- | --- |
| `["Playable_Batman", "Std"],` | Batman, standard suit (the default) |
| `["Playable_Batman", "Noel"],` | Batman, Noel suit |
| `["Playable_DeathStroke", ""],` | Deathstroke (`""` means the character's standard suit) |
| `["Playable_Robin", "Alt"],` | Robin, needs the Robin mod |

- The character is the name of its file without `_SF.upk`, and the suit is the end of the suit's file
  name (`Noel` for `Playable_Batman_Noel_SF.upk`). The files are in `SinglePlayer\BMGame\CookedPCConsole`
  and `SinglePlayer\DLC`. What you have depends on your DLC and mods: after the first start with the
  mod, search `SinglePlayer\Binaries\Win32\BmSDK.log` for **characters on this install** to see the
  full list.
- The change is used from the next map load (a new game, a checkpoint, fast travel, a loading
  screen); no restart needed.
- Keep the quotes, commas and brackets. If the file is broken, BmSDK can't load the mod at the next
  start (`BmSDK.log` then says "Failed to load mod").
- Batman and Robin have been played in the story as player 2, and Deathstroke tried briefly. Other
  characters have not been tested and may have problems. If a character or suit can't be loaded,
  player 2 stays Batman for that map.

## Known issues

- When player 2 opens the map, the game can pause for about 20 seconds.
- After a fast travel, player 2 appears next to player 1 instead of flying in with him.
- In detective mode, enemies' skeletons and some highlights also show on the other player's half of
  the screen.
- The Batcave's suit selection is made for player 1. Player 2's suit is chosen in `mod.toml`.
- Dying, checkpoints and cutscenes with two players still have rough edges.
- Player 2's half has no depth of field, bloom or motion blur (see above). Where the game changes its
  colour grading for an area or scene, player 2's half may not follow; please report it if you see it.
- Two views cost more than one. On the test PC (a gaming laptop) the game ran at about 110 to 143 fps
  with two players, but in two sessions it dropped to about 35 fps for minutes at a time. The logs
  point to the PC slowing down (power or heat limits, other programs) rather than to the mod. On a
  laptop, play plugged in and in the high-performance power mode. `BmSDK.log` records the frame rate
  every 30 s (lines with `[fps]`), so include it if you report a slowdown.
- During testing, with Robin as player 2, the game sometimes crashed when a pre-rendered cutscene
  ended. A crash of that kind, while a new area loaded, was traced to the way the mod loaded Robin's
  animations and was fixed, and it did not happen again in the next test. Whether the cutscene
  crashes are gone completely still needs a longer play-through: please report one if you see it.

## Uninstall

Close the game and double-click **Uninstall.bat**. It removes the mod's folder
(`BMGame\Mods\ArkhamOriginsSplitScreen`, including `mod.toml`) and, if you agree, the mod's log file
`Binaries\Win32\AO_Watchdog.log`. BmSDK-AO stays installed; it has its own Uninstall.bat.

By hand: delete the folder `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen`.

## Reporting a problem

The game writes these logs to `SinglePlayer\Binaries\Win32`:

- `BmSDK.log`: what the mod did (it logs a lot on purpose).
- `BmSDK.Host.log`: BmSDK's start-up, and a CRASH REPORT if the game crashed.
- `AO_Watchdog.log`: added to whenever no game frame ran for 10 seconds (a long loading screen, or a
  freeze), with a report of what the game was doing.

`BmSDK.log` and `BmSDK.Host.log` start fresh every time the game starts, so **after a crash or freeze,
copy the three files somewhere before starting the game again**, and include them in your report
with what you were doing.

If the mod doesn't seem to load at all, open `BmSDK.log` and look for lines starting with `AO_` near
the top, or for "Failed to load mod" or compile errors.

## Credits

- The [Arkham City split-screen mod](https://github.com/etkramer/SplitScreenMod) by etkramer, which showed how this can be done. This mod was
  written for Arkham Origins from scratch; no code from the Arkham City mod is included.
- BmSDK by Eli Kramer (etkramer) and the Team-BmSDK contributors (MIT licence), ported to Arkham
  Origins as BmSDK-AO.
- The Robin mod by DarkSheep (not included; the mod loads it from your own install if you have it).

`docs\DEVELOPMENT-LOG.md` is the raw development log: every script's versions, what each test showed
and the game details that were found.

This mod is not associated with Warner Bros. Games or WB Games Montreal. All product and company
names are trademarks of their respective holders.
