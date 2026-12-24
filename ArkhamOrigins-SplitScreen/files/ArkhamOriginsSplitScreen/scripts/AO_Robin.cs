using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - player 2's character, chosen in mod.toml (version 4.1).
//
// Version 4.1 (first release): only the default changed. With no settings file, or no players line in
// it, player 2 is now Batman in his Std suit (DefaultCharacter / DefaultSuit below); the released
// mod.toml says the same. Nothing else differs from version 4.
//
// Version 4 (after test 51): player 2's character and suit come from the settings file mod.toml, as in
// the Arkham City mod (where it is the mod's own mod.toml): the line
//     players = [ ["Playable_Robin", "Alt"] ]
// under [options] means character package Playable_Robin, suit package Playable_Robin_Alt. The file is
// in this script's own folder (BMGame\Scripts now; the mod's folder once it is packaged as a BmSDK mod
// under BMGame\Mods). It is read at start and again whenever a new map loads (story start, checkpoint,
// fast travel, a loading screen), so a change is used from the next map without restarting the game.
//   - character: the character's file name without _SF.upk; "Playable_" may be left out ("Robin");
//   - suit: the end of the suit's file name ("Alt" for Playable_Robin_Alt_SF.upk), or its whole name,
//     or "" for the character's Std suit; if the suit is not found the Std suit is tried;
//   - no file, or no players line: Robin in his Alt suit, as before (Batman, Std suit, from 4.1);
//   - if the character and suit are the ones player 1 already has (Batman in his Std suit in the story),
//     player 2 simply gets the game's own character. Otherwise player 2 gets slot 1 as before. For a
//     player 2 of the same class as player 1 (Batman in another suit) the game's mesh set-up picks
//     slot 0's suit (GetPlayerConfig takes the first slot with the character's class), so the suit
//     check now applies the chosen suit to player 2's character only (never player 1's), whenever it
//     is missing: right after the game's own mesh set-up, and from the 0.5 s watch at most once every
//     2 s (version 3 stopped after 8 tries);
//   - the characters and suits found under SinglePlayer\BMGame\CookedPCConsole and SinglePlayer\DLC are
//     listed in BmSDK.log at start. Robin has extra support in this mod (AO_RobinCombat, the gadget
//     icons); other characters are untested in story maps.
//
// Version 3: in test 40 the game still found neither file by name ("Playable_Robin_SF loaded in
// 328 ms: Playable_Robin.Playable_Robin not found", and no Robin object was created): in story mode
// the game does not look in the Robin mod's folder for packages asked for by name (Challenge mode
// loads them its own way). So when the name does not work, the script now finds the file itself under
// SinglePlayer\DLC (all subfolders; folders that cannot be read are skipped) and
// SinglePlayer\BMGame\CookedPCConsole, and loads it by its full path with the game's own
// UObject::LoadPackage (+0x92210; checked against the code: it starts like Unreal's LoadPackage, an
// empty name returns nothing, then the package linker with "throw on error", caught inside). Each
// step and its time are logged; if the file is not found, nothing is loaded.
//
// Version 2: test 39 could not load Robin ("Robin not available (1984 ms)"): the script asked for
// the package Playable_Robin, but the game's character packages are "seekfree" files with _SF at the
// end (the probe report of test 2 lists DLC\277830\RobinMod\Playable_Robin_SF.upk,
// Playable_Robin_Std_SF, Playable_Robin_Alt_SF, Playable_Robin_OneYearLatr_SF and
// Playable_Robin_TimDrake90_SF; the Batman ones in CookedPCConsole are named the same way). Their
// objects keep the names without _SF (test 38: Playable_Robin.Playable_Robin and
// Playable_Robin_Alt.Playable_Robin_Alt). So each object is now looked for in memory first, then its
// _SF file is loaded (DynamicLoadObject of "<package>_SF.<package>", which loads the file and finds
// nothing under that name) and the object is looked for again under its real name.
// Also from the test 39 code dump: RPawnPlayer.GetPlayerConfig (script) picks the slot whose
// character data has the character's own class (PlayerClass == Class), and SetupPlayerMesh applies
// that slot's mesh data. So a Robin-class player 2 with Robin in slot 1 gets Robin's meshes from the
// game itself; the mesh check below stays as a safety net and should not be needed.
// Change Suit below to pick Robin's suit: "Robin_Std", "Robin_Alt", "Robin_OneYearLatr" or
// "Robin_TimDrake90" (the four suit files of the Robin mod).
//
// What test 38 showed (logging only):
//   - the game makes a player's character in RGameInfo.SpawnDefaultPawnFor (script), which takes the
//     character class from GetDefaultPlayerClass (script, read in the code dump):
//         DesiredId = GetPlayerCharacterIndex(C);
//         if (DesiredId < 8 && GRI.PlayerCharacters[DesiredId].CharacterData != None)
//             return GRI.PlayerCharacters[DesiredId].CharacterData.PlayerClass;
//         return DefaultPawnClass;
//     and GetPlayerCharacterIndex (script) is just "return 0", so both players use slot 0;
//   - story mode: slot 0 = Playable_BatMan (class BmScript.RPawnPlayerBm, meshes from
//     Playable_Batman_Std); slots 1-7 empty;
//   - Challenge mode as Robin (the Robin mod by DarkSheep): slot 0 = character data
//     Playable_Robin.Playable_Robin (class BmScript.RPawnPlayerRobin, acronym RB) and mesh data
//     Playable_Robin_Alt.Playable_Robin_Alt (Robin_Head_Staff, Robin_Cape); Robin's class is a
//     sibling of Batman's (both RPawnPlayerBmBase);
//   - the character's meshes are put on by RPawnPlayer.ApplyMeshData(mesh data, InPlay) (C++),
//     reached from RPawnPlayer.SetupPlayerMesh(InPlay) (script) - which mesh data it uses is not
//     known yet (the code dump of this test shows it).
//
// What this script does (player 2 only, in story maps, not in the main menu):
//   1. When the game asks which character slot player 2 uses (GetPlayerCharacterIndex), the first
//      time in each map: loads Robin's character data and suit (the Robin mod's own packages, from
//      your install: Playable_Robin, and the first suit package of SuitPackages that exists) with
//      the game's DynamicLoadObject, and puts them in the empty slot 1, as the game fills slot 0.
//      This happens while the map loads; expect it to take a little longer.
//   2. Answers slot 1 for player 2, so the game itself spawns Robin's class for player 2. Player 1
//      keeps slot 0 (Batman). If Robin's packages are not found, or Robin's character could not be
//      spawned, player 2 stays Batman (the game's own answer), and the log says why.
//   3. Robin's meshes: after the game sets up player 2's meshes (SetupPlayerMesh), right after the
//      spawn, and every 0.5 s, if player 2's Robin does not wear Robin's head mesh, Robin's mesh data
//      is applied with the game's ApplyMeshData (at most 8 times per character, all logged).
//   4. Logs, 3 s after player 2's character appears and again after 30 s: class, meshes, the slots,
//      the gadgets (inventory), player 2's detective-mode device.
// Nothing is copied from the Robin mod: its packages are loaded from the game's own folders, as
// Challenge mode loads them. Remove this file to switch it all off (player 2 is Batman again).
[Script]
public class AO_Robin : Script
{
    // Version 4: player 2's character data (class, HUD, gadgets) and suit, from mod.toml (defaults below)
    const string DefaultCharacter = "Playable_Batman";
    const string DefaultSuit = "Playable_Batman_Std";
    static string s_characterPackage = DefaultCharacter;
    static string s_suitPackage = DefaultSuit;
    static string s_configPath = "";
    static string? s_configText;      // the file as last read (null: not read yet; "" with no file)
    const int RobinSlot = 1;
    const int LoggedMeshFixes = 8;
    const long MeshFixIntervalMs = 2000;
    static long s_lastMeshFix;
    const int LogLimit = 300;

    static int s_logs;
    static long s_nextPoll;
    static IntPtr s_world;          // the map the slot was prepared for
    static bool s_failedThisMap;    // loading failed in this map: do not try again until the next map
    static bool s_forceGameAnswer;  // spawn retry without Robin
    static bool s_answeredRobin;    // logged "player 2 -> slot 1" in this map
    static bool s_sameAsPlayer1;    // version 4: the chosen character and suit are player 1's (slot 0 used)
    static RAddContentPlayerCharacter? s_data;
    static RAddContentPlayerCharacterMesh? s_mesh;
    static string s_suit = "";
    static IntPtr s_p2Pawn;
    static long s_reportAt;
    static long s_secondReportAt;
    static int s_meshFixes;
    static int s_setupCalls;
    static bool s_slotChangeLogged;

    public override void Main()
    {
        try
        {
            var folder = Mod?.DirectoryPath;
            if (string.IsNullOrEmpty(folder))
            {
                var exe = Environment.ProcessPath ?? "";
                folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", "..", "BMGame", "Scripts"));
            }
            s_configPath = System.IO.Path.Combine(folder, "mod.toml");
        }
        catch (Exception e)
        {
            Debug.Log($"AO_Robin: the settings file's folder could not be worked out: {e.Message}");
        }
        Debug.Log($"AO_Robin v4.1: loaded (player 2's character and suit from {s_configPath}, read at start and at each map load; the characters' packages are loaded from your install)");
        ReadConfig("at start");
        ListCharacters();
    }

    // ---------------------------------------------------------------- the settings file (version 4)

    // Reads mod.toml; a change of character or suit takes effect from the next prepared map
    static void ReadConfig(string when)
    {
        string text;
        try
        {
            text = s_configPath.Length > 0 && File.Exists(s_configPath) ? File.ReadAllText(s_configPath) : "";
        }
        catch (Exception e)
        {
            Log($"settings file {s_configPath} could not be read ({e.Message}); player 2 keeps {s_characterPackage}, suit {s_suitPackage}");
            return;
        }
        if (text == s_configText)
        {
            return; // unchanged
        }
        s_configText = text;
        string character = DefaultCharacter, suit = DefaultSuit, source;
        if (text.Length == 0)
        {
            source = $"no settings file ({s_configPath}), so the default";
        }
        else if (ParsePlayers(text, out var c, out var su))
        {
            character = c;
            suit = su;
            source = "mod.toml";
        }
        else
        {
            source = "mod.toml has no players = [ [\"character\", \"suit\"] ] line, so the default";
        }
        var characterPackage = NormaliseCharacter(character);
        var suitPackage = NormaliseSuit(characterPackage, suit);
        if (!string.Equals(characterPackage, s_characterPackage, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(suitPackage, s_suitPackage, StringComparison.OrdinalIgnoreCase))
        {
            s_data = null;
            s_mesh = null;
            s_failedThisMap = false;
        }
        s_characterPackage = characterPackage;
        s_suitPackage = suitPackage;
        Log($"player 2's character ({when}): {characterPackage}, suit {suitPackage} ({source})");
    }

    // The first two quoted texts after "players =", outside # comments
    static bool ParsePlayers(string text, out string character, out string suit)
    {
        character = "";
        suit = "";
        var clean = new StringBuilder();
        foreach (var rawLine in text.Split('\n'))
        {
            var inQuote = '\0';
            var cut = rawLine.Length;
            for (var i = 0; i < rawLine.Length; i++)
            {
                var ch = rawLine[i];
                if (inQuote != '\0')
                {
                    if (ch == inQuote)
                    {
                        inQuote = '\0';
                    }
                }
                else if (ch == '"' || ch == '\'')
                {
                    inQuote = ch;
                }
                else if (ch == '#')
                {
                    cut = i;
                    break;
                }
            }
            clean.Append(rawLine, 0, cut).Append('\n');
        }
        var all = clean.ToString();
        var at = System.Text.RegularExpressions.Regex.Match(all, @"(^|\n)\s*players\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!at.Success)
        {
            return false;
        }
        var values = System.Text.RegularExpressions.Regex.Matches(all[(at.Index + at.Length)..], "\"([^\"\n]*)\"|'([^'\n]*)'");
        if (values.Count == 0)
        {
            return false;
        }
        string Value(int k) => values[k].Groups[1].Success ? values[k].Groups[1].Value : values[k].Groups[2].Value;
        character = Value(0).Trim();
        suit = values.Count > 1 ? Value(1).Trim() : "";
        return character.Length > 0;
    }

    static string StripFileEnding(string name)
    {
        foreach (var ending in new[] { "_SF.upk", ".upk", "_SF" })
        {
            if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^ending.Length];
            }
        }
        return name;
    }

    static string NormaliseCharacter(string character)
    {
        var name = StripFileEnding(character.Trim());
        return name.StartsWith("Playable_", StringComparison.OrdinalIgnoreCase) ? name : $"Playable_{name}";
    }

    static string NormaliseSuit(string characterPackage, string suit)
    {
        var name = StripFileEnding(suit.Trim());
        if (name.Length == 0)
        {
            return $"{characterPackage}_Std";
        }
        if (name.StartsWith("Playable_", StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }
        return $"{characterPackage}_{name}";
    }

    // Logs the characters and suits found on this install (Playable_*_SF.upk files)
    static void ListCharacters()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var singlePlayer = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", ".."));
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in new[] { System.IO.Path.Combine(singlePlayer, "BMGame", "CookedPCConsole"), System.IO.Path.Combine(singlePlayer, "DLC") })
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }
                foreach (var file in Directory.EnumerateFiles(folder, "Playable_*_SF.upk", options))
                {
                    if (new FileInfo(file).Length > 0)
                    {
                        names.Add(System.IO.Path.GetFileName(file)[..^"_SF.upk".Length]);
                    }
                }
            }
            var lines = new List<string>();
            foreach (var character in names)
            {
                var suits = names.Where(n => n.Length > character.Length + 1 && n.StartsWith(character + "_", StringComparison.OrdinalIgnoreCase)
                        && !names.Any(other => other.Length > character.Length && other.Length < n.Length && n.StartsWith(other + "_", StringComparison.OrdinalIgnoreCase) && other.StartsWith(character + "_", StringComparison.OrdinalIgnoreCase)))
                    .Select(n => n[(character.Length + 1)..]).ToList();
                if (suits.Count > 0)
                {
                    lines.Add($"{character} (suits: {string.Join(", ", suits)})");
                }
            }
            Log($"characters on this install ({lines.Count}): {string.Join("; ", lines)}");
        }
        catch (Exception e)
        {
            Log($"listing the characters failed: {e.Message}");
        }
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_Robin: {text}");
    }

    // ---------------------------------------------------------------- which slot player 2 uses

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.GetPlayerCharacterIndex))]
    public static int GetPlayerCharacterIndexRedirect(RGameInfo self, Controller C)
    {
        var index = self.GetPlayerCharacterIndex(C);
        try
        {
            if (s_forceGameAnswer || C is null || !IsPlayer2(C) || self.IsFrontend())
            {
                return index;
            }
            if (!PrepareRobinSlot())
            {
                return index;
            }
            if (!s_answeredRobin)
            {
                s_answeredRobin = true;
                Log($"player 2's character slot: {RobinSlot} ({s_characterPackage}, suit {s_suit}) instead of the game's {index}");
            }
            return RobinSlot;
        }
        catch (Exception e)
        {
            Log($"slot choice failed: {e.Message}; player 2 keeps slot {index}");
            return index;
        }
    }

    // Loads Robin's data once per map and puts it in slot 1. False if player 2 should keep the game's slot.
    static bool PrepareRobinSlot()
    {
        var gri = Game.GetGameRI();
        ref var slot0 = ref gri.PlayerCharacters_0;
        ref var slot = ref gri.PlayerCharacters_1;
        var worldPtr = Game.GetWorldInfo().Ptr;
        if (worldPtr != s_world)
        {
            s_world = worldPtr;
            s_failedThisMap = false;
            s_answeredRobin = false;
            s_slotChangeLogged = false;
            ReadConfig("new map");
        }

        if (IsValid(s_data) && IsValid(s_mesh) && slot.CharacterData?.Ptr == s_data!.Ptr && slot.MeshData?.Ptr == s_mesh!.Ptr)
        {
            return true;
        }
        if (s_failedThisMap)
        {
            return false;
        }

        var started = Environment.TickCount64;
        if (!IsValid(s_data))
        {
            s_data = Load<RAddContentPlayerCharacter>(s_characterPackage);
        }
        if (!IsValid(s_mesh))
        {
            s_mesh = null;
            foreach (var suit in new[] { s_suitPackage, $"{s_characterPackage}_Std" }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                s_mesh = Load<RAddContentPlayerCharacterMesh>(suit);
                if (IsValid(s_mesh))
                {
                    s_suit = suit;
                    break;
                }
                Log($"suit package {suit} not found");
            }
        }
        var took = Environment.TickCount64 - started;
        if (!IsValid(s_data) || !IsValid(s_mesh) || s_data!.PlayerClass is null)
        {
            s_failedThisMap = true;
            Log($"{s_characterPackage} not available ({took} ms): character data {Path(s_data)} (class {Path(s_data?.PlayerClass)}), suit {Path(s_mesh)}; player 2 keeps the game's character in this map");
            return false;
        }

        // Version 4: the same character and suit as player 1's (Batman in his Std suit in the story, or
        // the character player 1 picked in a Challenge map): player 2 simply gets the game's own slot.
        if (slot0.CharacterData?.Ptr == s_data!.Ptr && slot0.MeshData?.Ptr == s_mesh!.Ptr)
        {
            if (!s_answeredRobin)
            {
                s_answeredRobin = true;
                Log($"player 2's character {s_characterPackage}, suit {s_suit}, is player 1's: player 2 keeps the game's slot 0");
            }
            s_sameAsPlayer1 = true;
            return false;
        }
        s_sameAsPlayer1 = false;

        var before = Describe(slot);
        slot.CharacterData = s_data;
        slot.MeshData = s_mesh;
        slot.CharacterName = s_mesh!.Outer?.Name ?? s_mesh.Name;
        if (slot.MeshName.ToString() is null or "")
        {
            slot.MeshName = new FString(s_suit);
        }
        slot.DamageLevel = 0;
        Log($"{s_characterPackage} loaded in {took} ms; slot {RobinSlot} was {before}, now {Describe(slot)}");
        Log($"  player 2's character data: class {Path(s_data.PlayerClass)}, acronym {s_data.CharacterAcronym}; suit: main {Path(s_mesh.MainMesh)}, body {Path(s_mesh.BodyMesh)}, cape {Path(s_mesh.CapeMesh)}, physics {Path(s_mesh.PhysicsAsset)}");
        return true;
    }

    // The object <package>.<package>: from memory, else after loading the file <package>_SF.upk.
    static T? Load<T>(string package) where T : GameObject, IGameObject
    {
        var path = $"{package}.{package}";
        if (Game.FindObject<T>(path) is { } found && found.IsValid)
        {
            Log($"{path} already in memory");
            return found;
        }
        // 1. by name, as the game would (this also lets the game finish its own loading first)
        var started = Environment.TickCount64;
        GameObject.DynamicLoadObject($"{package}_SF.{package}", T.StaticClass(), true);
        var loaded = Game.FindObject<T>(path);
        if (loaded is not null && loaded.IsValid)
        {
            Log($"{package}_SF loaded by name in {Environment.TickCount64 - started} ms: found {path}");
            return loaded;
        }
        // 2. by its full path
        var file = FindPackageFile($"{package}_SF.upk");
        if (file is null)
        {
            Log($"{package}_SF: not found by name ({Environment.TickCount64 - started} ms), and no file {package}_SF.upk under the DLC or CookedPCConsole folders");
            return null;
        }
        started = Environment.TickCount64;
        var result = Game.LoadPackage(file);
        loaded = Game.FindObject<T>(path);
        Log($"{package}_SF loaded from {file} in {Environment.TickCount64 - started} ms: package {(result is null ? "none" : result.Name.ToString())}, {(loaded is not null && loaded.IsValid ? $"found {path}" : $"{path} not found")}");
        return loaded is not null && loaded.IsValid ? loaded : null;
    }

    static readonly Dictionary<string, string?> s_files = new(StringComparer.OrdinalIgnoreCase);

    // The full path of a package file under SinglePlayer\DLC (all subfolders) or SinglePlayer\BMGame\CookedPCConsole.
    static string? FindPackageFile(string fileName)
    {
        if (s_files.TryGetValue(fileName, out var known))
        {
            return known;
        }
        string? found = null;
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var singlePlayer = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", ".."));
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            var dlc = System.IO.Path.Combine(singlePlayer, "DLC");
            if (Directory.Exists(dlc))
            {
                found = Directory.EnumerateFiles(dlc, fileName, options).FirstOrDefault();
            }
            var cooked = System.IO.Path.Combine(singlePlayer, "BMGame", "CookedPCConsole", fileName);
            if (found is null && File.Exists(cooked))
            {
                found = cooked;
            }
            if (found is null)
            {
                Log($"looked for {fileName} under {dlc} and {System.IO.Path.GetDirectoryName(cooked)}: not there");
            }
        }
        catch (Exception e)
        {
            Log($"looking for {fileName} failed: {e.Message}");
        }
        s_files[fileName] = found;
        return found;
    }

    // ---------------------------------------------------------------- the spawn

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.SpawnDefaultPawnFor))]
    public static Pawn SpawnDefaultPawnForRedirect(RGameInfo self, Controller NewPlayer, NavigationPoint StartSpot)
    {
        var pawn = self.SpawnDefaultPawnFor(NewPlayer, StartSpot);
        try
        {
            if (NewPlayer is null || !IsPlayer2(NewPlayer) || self.IsFrontend())
            {
                return pawn;
            }
            Log($"player 2's character spawned: {Name(pawn)} (class {ClassPath(pawn)}) at {Name(StartSpot)}");
            if (pawn is null && s_answeredRobin && !s_sameAsPlayer1)
            {
                // Robin's character could not be spawned: spawn the game's own character instead.
                s_forceGameAnswer = true;
                try
                {
                    pawn = self.SpawnDefaultPawnFor(NewPlayer, StartSpot);
                }
                finally
                {
                    s_forceGameAnswer = false;
                }
                s_failedThisMap = true;
                Log($"  {s_characterPackage} could not be spawned; player 2 gets the game's character: {Name(pawn)} (class {ClassPath(pawn)})");
            }
            if (pawn is RPawnPlayer player && IsOurCharacter(player, true))
            {
                FixMesh(player, false, "just spawned");
            }
        }
        catch (Exception e)
        {
            Log($"spawn check failed: {e.Message}");
        }
        return pawn!;
    }

    // ---------------------------------------------------------------- the meshes

    [Redirect(typeof(RPawnPlayer), nameof(RPawnPlayer.SetupPlayerMesh))]
    public static void SetupPlayerMeshRedirect(RPawnPlayer self, bool InPlay)
    {
        self.SetupPlayerMesh(InPlay);
        try
        {
            s_setupCalls++;
            if (s_setupCalls <= 20)
            {
                Log($"SetupPlayerMesh({(InPlay ? "in play" : "not in play")}) for {WhoPawn(self)} {Name(self)} (class {ClassPath(self)}): head mesh now {Path(self.Mesh?.SkeletalMesh)}");
            }
            if (IsOurCharacter(self, false))
            {
                FixMesh(self, InPlay, "after the game's SetupPlayerMesh");
            }
        }
        catch (Exception e)
        {
            Log($"SetupPlayerMesh check failed: {e.Message}");
        }
    }

    // Version 4: player 2's own character (never player 1's, also when both have the same class), of the
    // chosen character's class, in a map where player 2 was given slot 1
    static bool IsOurCharacter(RPawnPlayer pawn, bool knownPlayer2)
    {
        if (!s_answeredRobin || s_sameAsPlayer1 || !IsValid(s_data) || !IsValid(s_mesh) || s_data!.PlayerClass is not { } chosenClass || pawn.Class?.Ptr != chosenClass.Ptr)
        {
            return false;
        }
        if (knownPlayer2)
        {
            return true;
        }
        var players = Game.GetEngine().GamePlayers;
        return players.Count >= 2 && players[1]?.Actor?.Pawn is { } p2 && p2.Ptr == pawn.Ptr;
    }

    static void FixMesh(RPawnPlayer pawn, bool inPlay, string why)
    {
        var main = s_mesh!.MainMesh;
        var current = pawn.Mesh?.SkeletalMesh;
        if (main is null || (current is not null && current.Ptr == main.Ptr))
        {
            return;
        }
        var now = Environment.TickCount64;
        if (why == "watch" && now - s_lastMeshFix < MeshFixIntervalMs)
        {
            return; // version 4: the watch re-applies at most once every 2 s (no overall limit)
        }
        s_lastMeshFix = now;
        s_meshFixes++;
        var logIt = s_meshFixes <= LoggedMeshFixes || s_meshFixes % 50 == 0;
        if (logIt)
        {
            Log($"player 2's {s_characterPackage} wears {Path(current)} ({why}); applying the chosen suit {Path(s_mesh)} ({(inPlay ? "in play" : "not in play")}), time {s_meshFixes}{(s_meshFixes == LoggedMeshFixes ? " (from now on every 50th is logged)" : "")}");
        }
        pawn.ApplyMeshData(s_mesh, inPlay);
        if (logIt)
        {
            Log($"  after: {Parts(pawn)}");
        }
    }

    // ---------------------------------------------------------------- the watch and the report

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (now < s_nextPoll)
        {
            return;
        }
        s_nextPoll = now + 500;
        try
        {
            if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_p2Pawn = IntPtr.Zero;
                return;
            }
            var players = Game.GetEngine().GamePlayers;
            if (players.Count < 2 || players[1]?.Actor is not RPlayerController c2)
            {
                return;
            }
            var pawn = c2.Pawn;
            var pawnPtr = pawn?.Ptr ?? IntPtr.Zero;
            if (pawnPtr != s_p2Pawn)
            {
                s_p2Pawn = pawnPtr;
                s_meshFixes = 0;
                if (pawn is not null)
                {
                    s_reportAt = now + 3000;
                    s_secondReportAt = now + 30000;
                }
            }
            if (pawn is RPawnPlayer player && IsOurCharacter(player, true))
            {
                FixMesh(player, true, "watch");
            }
            var gri = Game.GetGameRI();
            if (IsValid(s_data) && !s_slotChangeLogged && s_answeredRobin && Game.GetWorldInfo().Ptr == s_world
                && gri.PlayerCharacters_1.CharacterData?.Ptr != s_data!.Ptr)
            {
                s_slotChangeLogged = true;
                Log($"slot {RobinSlot} was changed by the game: now {Describe(gri.PlayerCharacters_1)}");
            }
            if (s_reportAt != 0 && now >= s_reportAt)
            {
                s_reportAt = 0;
                Report(c2);
            }
            if (s_secondReportAt != 0 && now >= s_secondReportAt)
            {
                s_secondReportAt = 0;
                Report(c2);
            }
        }
        catch (Exception e)
        {
            Log($"watch failed: {e.Message}");
        }
    }

    static void Report(RPlayerController c2)
    {
        var gri = Game.GetGameRI();
        Log($"report: slot 0 {Describe(gri.PlayerCharacters_0)}; slot {RobinSlot} {Describe(gri.PlayerCharacters_1)}");
        var pawn = c2.Pawn;
        if (pawn is null)
        {
            Log("  player 2 has no character");
            return;
        }
        var text = new StringBuilder($"  player 2: {Name(pawn)}, class {ClassPath(pawn)}");
        try
        {
            text.Append($", character name {c2.GetCharacterName()}");
        }
        catch (Exception)
        {
        }
        text.Append($"; parts: {Parts(pawn)}");
        Log(text.ToString());
        var gadgets = new List<string>();
        for (var item = pawn.InvManager?.InventoryChain; item is not null && gadgets.Count < 40; item = item._Inventory)
        {
            gadgets.Add(Name(item.Class));
        }
        Log($"  player 2's inventory ({gadgets.Count}): {string.Join(", ", gadgets)}");
        Log($"  player 2's detective-mode device: {Name(c2.CurrentForensicsDevice)} (class {ClassPath(c2.CurrentForensicsDevice)})");
        var players = Game.GetEngine().GamePlayers;
        if (players[0]?.Actor?.Pawn is { } p1)
        {
            Log($"  player 1: {Name(p1)}, class {ClassPath(p1)}; parts: {Parts(p1)}");
        }
    }

    // ---------------------------------------------------------------- helpers

    static bool IsPlayer2(Controller controller)
    {
        var players = Game.GetEngine().GamePlayers;
        return players.Count >= 2 && players[1]?.Actor is { } second && second.Ptr == controller.Ptr;
    }

    static bool IsValid(GameObject? obj) => obj is not null && obj.IsValid;

    static string Describe(RGameRI.FLoadedPlayerCharacter slot)
    {
        var name = slot.CharacterName.ToString();
        if ((name is "None" or "") && slot.CharacterData is null && slot.MeshData is null)
        {
            return "empty";
        }
        return $"[name {name}, mesh name {slot.MeshName}, data {Path(slot.CharacterData)}, suit {Path(slot.MeshData)}, damage level {slot.DamageLevel}]";
    }

    static string Parts(Pawn pawn)
    {
        var text = new StringBuilder();
        var components = pawn.AllComponents;
        for (var c = 0; c < components.Count; c++)
        {
            if (components[c] is SkeletalMeshComponent part && part.SkeletalMesh is { } skeletal)
            {
                text.Append($"[{Path(skeletal)}{(part.Ptr == pawn.Mesh?.Ptr ? ", main" : "")}{(part.bOnlyXraySee ? ", x-ray only" : "")}{(part.HiddenGame ? ", hidden" : "")}] ");
            }
        }
        return text.Length > 0 ? text.ToString().TrimEnd() : "none";
    }

    static string WhoPawn(Pawn pawn)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor?.Pawn is { } p && p.Ptr == pawn.Ptr)
            {
                return $"P{i + 1}'s";
            }
        }
        return "a not yet possessed";
    }

    static string ClassPath(GameObject? obj) => obj is null ? "none" : Path(obj.Class);

    static string Path(GameObject? obj)
    {
        if (obj is null)
        {
            return "none";
        }
        try
        {
            return obj.GetPathName();
        }
        catch (Exception)
        {
            return "?";
        }
    }

    static string Name(GameObject? obj)
    {
        if (obj is null)
        {
            return "none";
        }
        try
        {
            var path = obj.GetPathName();
            var dot = path.LastIndexOfAny(new[] { '.', ':' });
            return dot >= 0 ? path[(dot + 1)..] : path;
        }
        catch (Exception)
        {
            return "?";
        }
    }
}
