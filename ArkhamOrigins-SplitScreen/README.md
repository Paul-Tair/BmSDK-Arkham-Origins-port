# Arkham Origins Split-Screen

Local split-screen co-op for **Batman: Arkham Origins** on PC: up to four people on one PC, one
controller each, playing the story or the challenge maps together on one split screen.

Version 1.1.0. It is a script mod for [BmSDK-AO](#requirements), and it was made with the
[Arkham City split-screen mod](https://github.com/etkramer/SplitScreenMod) by etkramer as the model.
What changed since 1.0.0 is listed under [Changes in 1.1.0](#changes-in-110).

## Status

Tested on one PC (Steam version, all DLC):

- **Two players** through the start of a new story (Blackgate prison, the open world, the Batcave and
  Batwing fast travel) and further story sections, including the Copperhead and Deathstroke fights, and
  in combat challenge maps.
- **Three and four players** in story mode: each with his own screen, HUD, detective mode and health
  refill, enemies fighting all of them, and each player's own area of the open world loaded.
- **Characters**: Batman (in his suits), Robin, Deathstroke, the Joker and Bruce Wayne from the
  Initiation DLC have all been played as players 2 to 4 in story fights.

Large parts of the story and the side missions have not been played through with the mod yet, so
expect rough spots, and please report them (see [Reporting a problem](#reporting-a-problem)).

## What it does

- Splits the screen for 2, 3 or 4 players:
  - two players: top and bottom halves;
  - three players: player 1 on the top half, players 2 and 3 side by side below;
  - four players: four quarters.

  No view is stretched: black bars fill the rest of the screen where needed. The main menu stays one
  full screen for player 1; the split starts when the story or a challenge map starts.
- Gives every player his own HUD, with his own gadget list and icons.
- Detective mode works for every player; each sees all players as green skeletons.
- The world around every player is loaded, so players can explore away from player 1, and enemies near
  any player wake up, see him, and fight whichever player is nearest.
- The other players follow player 1 through doors (also to the next room), vents, fast travel,
  checkpoints and map loads.
- Scripted story moments (for example the counter tutorial in Blackgate), crime-scene scanning and boss
  fights are player 1's, as in single player. An interrogation's conversation plays for whoever is
  interrogating.
- Every player's health and armour refill after a fight.
- Player 1 can use the map and the Batwing fast travel with more than one player.
- No combat slow motion while two or more players are in, so one player's takedown doesn't slow down
  everybody's screen.
- In challenge maps: one team score that every player adds to and sees, and the other players are
  moved next to player 1 at the start and at every new round of a combat challenge.
- Each player can be another character, chosen at the main menu in **Options > Split-screen**: Batman in
  any suit, Robin, Deathstroke, the Joker or Bruce Wayne (Initiation). They get their own gadget icons,
  their own combat moves with enemies, and their own knockout effect.
- With two or more players, depth of field, bloom and motion blur are switched off on every player's
  part of the screen, so all parts look the same. The game draws their blur in the wrong place in split
  screen (a large, blurred, misaligned copy of the picture). With one player everything is back.
  Nothing is changed in your settings files.
- Fixes several crashes that only happen with more than one player (see the change list).

By design, only player 1 can pause the game, quit, and fully use the map.

## Requirements

1. **Batman: Arkham Origins** from Steam (current version).
2. **BmSDK-AO 1.0.1** installed first. It is the separate "BmSDK-AO" download. (If you already have
   BmSDK-AO 1.0.0, the mod works with it too: 1.0.1 only rebuilds its host file.)
3. **One game controller per player**, and a keyboard for the mod's keys.
4. Optional, only to play as these characters (not included; get them from their authors):
   - the **Robin mod by DarkSheep**, for Robin;
   - the **Play As The Joker mod by DarkSheep**, for the Joker.

   Deathstroke and Bruce Wayne come with the game's DLC.

## Install

There are two downloads of this mod. They hold the same mod; only the way to install it differs.

### GitHub download (with installer)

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

Updating from 1.0.0: run the new Install.bat. It replaces the scripts and keeps your `mod.toml`
(a 1.0.0 `mod.toml` with one character in it still works: that is player 2's).

What the installer changes: it puts the mod in `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\`:

```
ArkhamOriginsSplitScreen\
    mod.toml                 the settings file (the characters of players 2, 3 and 4)
    install-record.json      what the installer put there
    scripts\AO_*.cs          the mod's 24 scripts; BmSDK builds them when the game starts
```

- If you install again over an older version, your `mod.toml` is kept, and scripts that are not part
  of the new version are moved to `BMGame\_SplitScreen-old-scripts\`.
- If it finds older copies of the mod's scripts loose in `BMGame\Scripts` (`AO_*.cs`), it asks to
  move them to `BMGame\_SplitScreen-old-scripts\` first, because they would run twice otherwise.
- No game files are changed.

### Nexus version (no installer, copy by hand)

The "Nexus version" has no Install.bat, Uninstall.bat or installer script. Its files are laid out
exactly as they go into the game folder.

1. Install the Nexus version of BmSDK-AO first (or the GitHub one; either works).
2. Close the game if it is running.
3. Extract the download (right-click the zip, **Extract All**). Open the extracted
   `ArkhamOrigins-SplitScreen 1.1.0 Nexus version` folder.
4. Open the game folder: in Steam, right-click **Batman: Arkham Origins**, **Manage**, **Browse local
   files**. It is the folder that contains `SinglePlayer`.
5. **Updating from an older version?** In the game folder, open
   `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen` and delete its `scripts` folder (only that
   folder). Leave `mod.toml` there if you want to keep your characters.
6. Drag the `SinglePlayer` folder from the download into the game folder. Windows says the folder
   already exists: choose to merge it (**Yes**). If it asks about `mod.toml`, choose **Skip this file**
   to keep your characters, or **Replace** to start again with Batman for everyone.
7. Check: `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\scripts` now holds 24 files whose names
   start with `AO_`, and `SinglePlayer\BMGame\Scripts` (if it exists) holds no `AO_*.cs` files from an
   older test version of this mod (move any you find out of it; they would run twice).

The result is the same as with the installer, except that there is no `install-record.json`.

## Playing

1. Connect the controllers, then start the game.
2. At the **main menu**, press **G** on the keyboard once for each extra player (up to 4 players in
   all). Each new player gets the next controller. A line at the bottom right of the main menu says how
   many players are in.
3. Player 1 starts a new story, continues one, or picks a challenge map as usual.

When the story is left for the main menu, the game itself removes the extra players; the mod adds them
back at the main menu after a few seconds, on the same controllers.

### Keys (keyboard)

| Key | What it does |
| --- | --- |
| **G** | At the main menu: add a player (up to 4) |
| **H** | At the main menu: remove the last added player |
| **[** | Move every controller to the next player (with two players: swap them). Use it if a controller ended up on the wrong player |
| **T** | Move everyone to player 1 |
| **Y** | Move everyone to player 2 |
| **U** | If a player is left stuck holding a thug after an interrogation, frees him |

**O** no longer removes players (it did in 1.0.0); use **H** at the main menu.

For troubleshooting only (all are on at the start; you normally don't need them): **F1** crime-scene
scanner fix, **F2** health refill, **F4** enemies seeing the other players, **F5** map and Batwing
fix, **F6** waking enemies near the other players, **F7** loading the world around the other players,
**F8** enemies fighting the nearest player, **F10** depth of field, bloom and motion blur off,
**F11** no slow motion. These switch that part of the mod off and on again. **F9** and **K** write
reports to `BmSDK.log`. **F3** is an experimental Batwing launch from the Batcave.

## Choosing the characters of players 2, 3 and 4

The easy way: at the **main menu**, choose **Options**, then **Split-screen**. The screen has a
character row and a suit row for each of players 2, 3 and 4. Pick them and press **Back**: the choice is
saved and used from the next start of the story or the next loaded map. Player 1 keeps the game's own
suit choice.

The characters offered are Batman, Robin, Deathstroke, the Joker and Bruce Wayne (Initiation) when
their files are on your install, and the suits are every suit file of that character you have.

The same choice is kept in `SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen\mod.toml`, which you
can also change with Notepad. At the bottom is

```toml
[options]
players = [
    ["Playable_Batman", "Std"],
    ["Playable_Batman", "Std"],
    ["Playable_Batman", "Std"],
]
```

One line per player, in order: player 2, player 3, player 4. Each line is the character, then the suit.
Examples:

| Line | Character |
| --- | --- |
| `["Playable_Batman", "Std"],` | Batman, standard suit (the default) |
| `["Playable_Batman", "Noel"],` | Batman, Noel suit |
| `["Playable_DeathStroke", ""],` | Deathstroke (`""` means the character's standard suit) |
| `["Playable_Robin", "Alt"],` | Robin, needs the Robin mod |
| `["Playable_Cash2", "Std"],` | the Joker, needs the Play As The Joker mod |
| `["Playable_NinjaBruce", ""],` | Bruce Wayne, Initiation DLC |

- The character is the name of its file without `_SF.upk`, and the suit is the end of the suit's file
  name (`Noel` for `Playable_Batman_Noel_SF.upk`). The files are in `SinglePlayer\BMGame\CookedPCConsole`
  and `SinglePlayer\DLC`. After the first start with the mod, search
  `SinglePlayer\Binaries\Win32\BmSDK.log` for **characters on this install** to see the full list.
- A player with no line is Batman in his standard suit.
- Keep the quotes, commas and brackets. If the file is broken, BmSDK can't load the mod at the next
  start (`BmSDK.log` then says "Failed to load mod"). The Split-screen screen keeps a copy of the file
  as it was, `mod.toml.bak`, the first time it saves.
- If a character or suit can't be loaded, that player stays Batman for that map (`BmSDK.log` says why).
- The other characters' own combat moves with enemies are used while player 1 is Batman.

## Changes in 1.1.0

Changes since 1.0.0 (released 24 December 2026).

**New**

- **Up to four players.** G adds players 3 and 4 too, with the screen layouts above. Everything the
  mod did for player 2 is done for every extra player: own screen, HUD and gadget icons, detective
  mode, the world loaded around him, enemies waking up and fighting the nearest player, following
  player 1 through doors and travel, health and armour refill, interrogations.
- **Options > Split-screen** at the main menu: choose the character and suit of players 2, 3 and 4 in
  the game. `mod.toml` now lists players 2, 3 and 4 (a 1.0.0 file with one entry still works).
- **More characters**: Deathstroke, the Joker (Play As The Joker mod by DarkSheep) and Bruce Wayne from
  the Initiation DLC, besides Batman and Robin, each with his own gadget icons and his own combat moves
  with enemies (counters, takedowns and weapon moves such as the lead-pipe and knife disarms).
- **H** at the main menu removes the last added player (replaces **O**).
- **[** moves every controller to the next player (a swap with two players).
- Players who were in when the story is left for the main menu are added back at the main menu (in
  1.0.0 player 1 was left alone there).
- **Challenge maps**: one team score for all players, shown to every player (in 1.0.0 the score was on
  player 2's part of the screen only, and only one player's moves counted). The other players are moved
  next to player 1 at the start of a challenge and at every new round of a combat challenge (in 1.0.0
  player 2 was stuck there until T was pressed).
- **No combat slow motion** while two or more players are in (F11 switches this off).
- **Knockout effect** follows the player who knocked the enemy out: bats for Batman and Robin, cards
  for the Joker, dollar bills for Deathstroke (in 1.0.0 every knockout used the effect of the last
  player who joined).
- **Boss fights belong to player 1**, as the game's fight scripts expect: the boss targets player 1, and
  the other players' strikes skip the boss (they still fight its henchmen and Copperhead's copies).
  This fixed Deathstroke going down early with health left and the fight stopping (not replayed since;
  see Known issues for Copperhead).
- **Both halves look the same**: player 1's part of the screen now also has no depth of field, bloom
  or motion blur while two or more players are in (in 1.0.0 only player 2's had them off).

**Fixed**

- The crime-scene scanner did not appear with two players. Player 1 scans as in single player, and
  the other players' cameras are no longer moved along with his.
- The cryptographic sequencer's screen covered the whole screen; it is now drawn flat on its player's
  part of the screen (the gauntlet hologram it normally uses does not work in split screen).
- A player did not follow player 1 through a door to the next room of the same area.
- A crash in the snow footprints near the bridge, while the other player's area was loading.
- A crash in fights when a player was the Joker.
- A second Batman in another suit could stand in an A-pose; his suit is now put on when the game sets
  up the character.
- While Deathstroke or Bruce Wayne (Initiation) was in detective mode, the enemies had no skeletons in
  detective mode; they keep them now when two or more players are in.

**Unchanged**: the map and Batwing fix, the quit crash fix and the rendering of the extra views are the
same as in 1.0.0. BmSDK-AO 1.0.1 only rebuilds BmSDK-AO's host file (it works the same; 1.0.0 still
works with this mod).

## Known issues

- **Copperhead's fight** with two or more players stops after her first copies are beaten: the copies
  after her second special attack never come (with one player they do; the cause is not found yet).
  Until it is fixed, play that fight alone: quit to the main menu, press **H** to remove the other
  players, continue the story, and add them back with **G** afterwards.
- **Deathstroke's fight** was changed in 1.1.0 so that his beatdown and finisher are player 1's; it has
  not been played again with two players since.
- The gauntlet hologram in some scripted scenes is not seen with two or more players.
- In challenge maps, the game refills player 1's armour at the end of a round; the other players'
  armour is refilled a little later (10 to 30 seconds) by the mod's own refill.
- When player 2 opens the map, the game can pause for about 20 seconds.
- After a fast travel, the other players appear next to player 1 instead of flying in with him.
- In detective mode, enemies' skeletons and some highlights also show on the other players' parts of
  the screen.
- The Batcave's suit selection is made for player 1. The other players' suits are chosen in
  **Options > Split-screen**.
- Dying, checkpoints and cutscenes with more than one player still have rough edges.
- Where the game changes its colour grading for an area or scene, the extra players' views may not
  follow; please report it if you see it.
- Once, Bruce Wayne (Initiation) stopped for about a second after his quick-fire grapple hit a thug who
  was picking up a rifle, then played on. The cause is not known.
- More views cost more frame rate. On the test PC (a gaming laptop) the game ran at about 110 to 143 fps
  with two players, about 45 to 52 fps with four, and 33 to 40 fps with four players in four different
  districts. In two sessions with two players it dropped to about 35 fps for minutes at a time; the logs
  point to the PC slowing down (power or heat limits, other programs) rather than to the mod. On a
  laptop, play plugged in and in the high-performance power mode. `BmSDK.log` records the frame rate
  every 30 s (lines with `[fps]`), so include it if you report a slowdown.
- During testing of 1.0.0, with Robin as player 2, the game sometimes crashed when a pre-rendered
  cutscene ended. The cause that was found was fixed, and it has not happened since, but please report
  one if you see it.

## Uninstall

GitHub download: close the game and double-click **Uninstall.bat**. It removes the mod's folder
(`BMGame\Mods\ArkhamOriginsSplitScreen`, including `mod.toml`) and, if you agree, the mod's log file
`Binaries\Win32\AO_Watchdog.log`.

By hand (also for the Nexus version): close the game and delete the folder
`SinglePlayer\BMGame\Mods\ArkhamOriginsSplitScreen`, and if you like the file
`SinglePlayer\Binaries\Win32\AO_Watchdog.log`.

BmSDK-AO stays installed either way; it is removed separately.

## Reporting a problem

The game writes these logs to `SinglePlayer\Binaries\Win32`:

- `BmSDK.log`: what the mod did (it logs a lot on purpose).
- `BmSDK.Host.log`: BmSDK's start-up, and a CRASH REPORT if the game crashed.
- `AO_Watchdog.log`: added to whenever no game frame ran for 10 seconds (a long loading screen, or a
  freeze), with a report of what the game was doing.

`BmSDK.log` and `BmSDK.Host.log` start fresh every time the game starts, so **after a crash or freeze,
copy the three files somewhere before starting the game again**, and include them in your report
with what you were doing, how many players were in and which characters they were.

If the mod doesn't seem to load at all, open `BmSDK.log` and look for lines starting with `AO_` near
the top, or for "Failed to load mod" or compile errors.

## Credits

- The [Arkham City split-screen mod](https://github.com/etkramer/SplitScreenMod) by etkramer, which
  showed how this can be done. This mod was written for Arkham Origins from scratch; no code from the
  Arkham City mod is included.
- BmSDK by Eli Kramer (etkramer) and the Team-BmSDK contributors (MIT licence), ported to Arkham
  Origins as BmSDK-AO.
- The Robin mod and the Play As The Joker mod by DarkSheep (not included; the mod loads them from your
  own install if you have them).

`docs\DEVELOPMENT-LOG.md` is the raw development log: every script's versions, what each test showed
and the game details that were found.

This mod is not associated with Warner Bros. Games or WB Games Montreal. All product and company
names are trademarks of their respective holders.
