using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - the characters of players 2, 3 and 4, chosen in mod.toml (version 5).
//
// Version 5 (2.0): players 3 and 4 as well. The players line of mod.toml now lists player 2, player 3 and
// player 4 in that order:
//     players = [
//         ["Playable_Robin", "Alt"],
//         ["Playable_Batman", "Std"],
//         ["Playable_Batman", "Noel"],
//     ]
// A player with no entry is Batman in his Std suit (so an old file with one entry works as before). Each
// player gets his own character slot in the game's list (player 2 slot 1, player 3 slot 2, player 4 slot
// 3), loaded and checked exactly as version 4 does for player 2: the same character and suit as player 1
// means the game's own slot 0; a player of player 1's class in another suit gets his suit from the mesh
// check; if a character can't be loaded or spawned, that player keeps the game's character for that map.
// The file can now also be written from the game (Options > Split-screen, AO_CharacterMenu.cs): this
// script's ReadPlayers / WritePlayers / InstalledCharacters are used by it.
//
// Version 5a (test 11: player 4 as Batman in the Earth-2 suit stood in an A-pose; the game crashed when the
// story was left). Version 4/5 put a suit on a player of player 1's class (Batman in another suit) right after
// the character was spawned (ApplyMeshData "not in play" on a finished character), which left his animation
// without its mesh set-up. Now the chosen suit is put on at the moment the game itself puts suits on: when
// the new character sets up its meshes (RPawnPlayer.SetupPlayerMesh, run from PreBeginPlay while it is
// spawned, and again by the game in play). The game's own SetupPlayerMesh takes the first slot with the
// character's class (GetPlayerConfig), which for a second Batman (or a second Robin) is someone else's
// suit; in that case this script makes the same ApplyMeshData call with the player's own suit instead
// of the game's call. A player whose class is first found in his own slot (player 2's Robin) is left to the
// game, as before. The 0.5 s watch stays as a safety net (in play only, logged).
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
    // Version 4/5: each extra player's character data (class, HUD, gadgets) and suit, from mod.toml
    public const string DefaultCharacter = "Playable_Batman";
    public const string DefaultSuit = "Playable_Batman_Std";
    public const int ExtraPlayers = 3; // players 2, 3 and 4
    static string s_configPath = "";
    static string? s_configText;      // the file as last read (null: not read yet; "" with no file)
    const int LoggedMeshFixes = 8;
    const long MeshFixIntervalMs = 2000;
    const int LogLimit = 400;

    // Version 5: one of these for each of players 2, 3 and 4
    sealed class Choice
    {
        public int Index;                 // in the game's player list: 1 = player 2 ... 3 = player 4; also his character slot
        public string CharacterPackage = DefaultCharacter;
        public string SuitPackage = DefaultSuit;
        public RAddContentPlayerCharacter? Data;
        public RAddContentPlayerCharacterMesh? Mesh;
        public string Suit = "";
        public bool FailedThisMap;        // loading failed in this map: do not try again until the next map
        public bool Answered;             // logged "player N -> slot N" in this map
        public bool SameAsPlayer1;        // the chosen character and suit are player 1's (slot 0 used)
        public bool SlotChangeLogged;
        public IntPtr Pawn;
        public long ReportAt;
        public long SecondReportAt;
        public int MeshFixes;
        public long LastMeshFix;
        public int Number => Index + 1;
    }

    static readonly Choice[] s_choices = { new() { Index = 1 }, new() { Index = 2 }, new() { Index = 3 } };

    static int s_logs;
    static Choice? s_spawningFor;   // version 5a: the extra player whose character is being spawned
    static long s_nextPoll;
    static IntPtr s_world;          // the map the slots were prepared for
    static bool s_forceGameAnswer;  // spawn retry without the chosen character
    static int s_setupCalls;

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
        Debug.Log($"AO_Robin v5a: loaded (the characters and suits of players 2, 3 and 4 from {s_configPath}, read at start and at each map load; the characters' packages are loaded from your install)");
        ReadConfig("at start");
        ListCharacters();
    }

    // ---------------------------------------------------------------- the settings file (versions 4 and 5)

    public static string ConfigPath => s_configPath;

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
            Log($"settings file {s_configPath} could not be read ({e.Message}); the players keep their characters");
            return;
        }
        if (text == s_configText)
        {
            return; // unchanged
        }
        s_configText = text;
        var players = ParsePlayers(text);
        string source = text.Length == 0
            ? $"no settings file ({s_configPath}), so the default"
            : players.Count == 0 ? "mod.toml has no players = [ [\"character\", \"suit\"], ... ] line, so the default" : "mod.toml";
        var lines = new List<string>();
        for (var k = 0; k < s_choices.Length; k++)
        {
            var choice = s_choices[k];
            var (character, suit) = k < players.Count ? players[k] : (DefaultCharacter, DefaultSuit);
            var characterPackage = NormaliseCharacter(character);
            var suitPackage = NormaliseSuit(characterPackage, suit);
            if (!string.Equals(characterPackage, choice.CharacterPackage, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(suitPackage, choice.SuitPackage, StringComparison.OrdinalIgnoreCase))
            {
                choice.Data = null;
                choice.Mesh = null;
                choice.FailedThisMap = false;
            }
            choice.CharacterPackage = characterPackage;
            choice.SuitPackage = suitPackage;
            lines.Add($"player {choice.Number} {characterPackage}, suit {suitPackage}{(k < players.Count ? "" : " (no entry: default)")}");
        }
        Log($"characters ({when}, {source}): {string.Join("; ", lines)}");
    }

    // Version 5: every ["character", "suit"] pair of the players = [ ... ] list, outside # comments, in order
    // (players 2, 3, 4). An old single pair (players = ["character", "suit"]) counts as player 2's.
    public static List<(string Character, string Suit)> ParsePlayers(string text)
    {
        var result = new List<(string, string)>();
        var all = StripComments(text);
        var at = System.Text.RegularExpressions.Regex.Match(all, @"(^|\n)\s*players\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!at.Success)
        {
            return result;
        }
        var rest = all[(at.Index + at.Length)..];
        var end = ListEnd(rest);
        var list = end > 0 ? rest[..end] : rest;
        const string Quoted = "\"([^\"\\n]*)\"|'([^'\\n]*)'";
        static string Value(System.Text.RegularExpressions.Match m) => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        var pairs = System.Text.RegularExpressions.Regex.Matches(list, @"\[\s*(?:" + Quoted + @")\s*(?:,\s*(?:" + Quoted + @"))?\s*,?\s*\]");
        foreach (System.Text.RegularExpressions.Match pair in pairs)
        {
            var values = System.Text.RegularExpressions.Regex.Matches(pair.Value, Quoted);
            if (values.Count == 0)
            {
                continue;
            }
            var character = Value(values[0]).Trim();
            if (character.Length > 0)
            {
                result.Add((character, values.Count > 1 ? Value(values[1]).Trim() : ""));
            }
        }
        if (result.Count == 0)
        {
            var values = System.Text.RegularExpressions.Regex.Matches(list, Quoted);
            if (values.Count > 0 && Value(values[0]).Trim().Length > 0)
            {
                result.Add((Value(values[0]).Trim(), values.Count > 1 ? Value(values[1]).Trim() : ""));
            }
        }
        return result;
    }

    public static List<(string Character, string Suit)> ReadPlayers()
    {
        try
        {
            return s_configPath.Length > 0 && File.Exists(s_configPath) ? ParsePlayers(File.ReadAllText(s_configPath)) : new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    // Text with # comments (outside quotes) removed; line breaks kept, so positions of lines stay
    static string StripComments(string text)
    {
        var clean = new StringBuilder();
        foreach (var rawLine in text.Split('\n'))
        {
            clean.Append(rawLine, 0, CommentStart(rawLine)).Append('\n');
        }
        return clean.ToString();
    }

    static int CommentStart(string line)
    {
        var inQuote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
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
                return i;
            }
        }
        return line.Length;
    }

    // In text that starts right after "players =": the index just after the list's closing bracket, or -1
    static int ListEnd(string text)
    {
        var depth = 0;
        var inQuote = '\0';
        var inComment = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inComment)
            {
                inComment = ch != '\n';
                continue;
            }
            if (inQuote != '\0')
            {
                if (ch == inQuote)
                {
                    inQuote = '\0';
                }
                continue;
            }
            switch (ch)
            {
                case '"' or '\'':
                    inQuote = ch;
                    break;
                case '#':
                    inComment = true;
                    break;
                case '[':
                    depth++;
                    break;
                case ']':
                    depth--;
                    if (depth == 0)
                    {
                        return i + 1;
                    }
                    break;
                case '\n' when depth == 0:
                    return -1; // no list on the players line
            }
        }
        return -1;
    }

    // Version 5: writes the players list (players 2, 3, 4) into mod.toml, keeping everything else in the file.
    // The old file is kept once as mod.toml.bak. False (with the reason) if it could not be written.
    public static bool WritePlayers(IReadOnlyList<(string Character, string Suit)> players, out string error)
    {
        error = "";
        try
        {
            if (s_configPath.Length == 0)
            {
                error = "the settings file's folder is not known";
                return false;
            }
            var text = File.Exists(s_configPath) ? File.ReadAllText(s_configPath) : "";
            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var block = new StringBuilder("players = [").Append(newline);
            foreach (var (character, suit) in players)
            {
                block.Append($"    [\"{character.Replace("\"", "")}\", \"{suit.Replace("\"", "")}\"],").Append(newline);
            }
            block.Append(']');

            string updated;
            var normalised = text.Replace("\r\n", "\n");
            var newBlock = block.ToString().Replace("\r\n", "\n");
            // The line that starts the players list (its text before any # comment says "players =")
            var lineStart = 0;
            var found = -1;
            var afterEquals = -1;
            while (lineStart <= normalised.Length)
            {
                var lineEnd = normalised.IndexOf('\n', lineStart);
                if (lineEnd < 0)
                {
                    lineEnd = normalised.Length;
                }
                var line = normalised[lineStart..lineEnd];
                var code = line[..CommentStart(line)];
                var m = System.Text.RegularExpressions.Regex.Match(code, @"^[ \t]*players[ \t]*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    found = lineStart;
                    afterEquals = lineStart + m.Length;
                    break;
                }
                lineStart = lineEnd + 1;
            }
            if (found >= 0)
            {
                var end = ListEnd(normalised[afterEquals..]);
                if (end < 0)
                {
                    error = "the players line in mod.toml has no complete [ ... ] list";
                    return false;
                }
                updated = normalised[..found] + newBlock + normalised[(afterEquals + end)..];
            }
            else
            {
                var section = System.Text.RegularExpressions.Regex.Match(normalised, @"(^|\n)\[options\][ \t]*(\n|$)");
                if (section.Success)
                {
                    var insertAt = section.Index + section.Length;
                    updated = normalised[..insertAt] + newBlock + "\n" + normalised[insertAt..];
                }
                else
                {
                    updated = normalised.TrimEnd('\n') + "\n\n[options]\n" + newBlock + "\n";
                }
            }
            if (newline == "\r\n")
            {
                updated = updated.Replace("\n", "\r\n");
            }
            // Check: the new file must give back exactly these players
            var check = ParsePlayers(updated);
            if (check.Count != players.Count || check.Where((p, i) => p.Character != players[i].Character || p.Suit != players[i].Suit).Any())
            {
                error = "the new file did not read back the same (nothing written)";
                return false;
            }
            var backup = s_configPath + ".bak";
            if (File.Exists(s_configPath) && !File.Exists(backup))
            {
                File.Copy(s_configPath, backup);
            }
            var temporary = s_configPath + ".new";
            File.WriteAllText(temporary, updated);
            File.Move(temporary, s_configPath, true);
            Log($"settings file written ({s_configPath}): {string.Join("; ", players.Select((p, i) => $"player {i + 2} {p.Character}, suit {p.Suit}"))}");
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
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

    public static string NormaliseCharacter(string character)
    {
        var name = StripFileEnding(character.Trim());
        return name.StartsWith("Playable_", StringComparison.OrdinalIgnoreCase) ? name : $"Playable_{name}";
    }

    public static string NormaliseSuit(string characterPackage, string suit)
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

    // Version 5: the characters and their suits on this install (Playable_*_SF.upk files), e.g.
    // ("Playable_Robin", ["Alt", "OneYearLatr", "Std", "TimDrake90"]); read once
    static List<(string Character, List<string> Suits)>? s_installed;

    public static List<(string Character, List<string> Suits)> InstalledCharacters()
    {
        if (s_installed is not null)
        {
            return s_installed;
        }
        var result = new List<(string, List<string>)>();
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
            foreach (var character in names)
            {
                var suits = names.Where(n => n.Length > character.Length + 1 && n.StartsWith(character + "_", StringComparison.OrdinalIgnoreCase)
                        && !names.Any(other => other.Length > character.Length && other.Length < n.Length && n.StartsWith(other + "_", StringComparison.OrdinalIgnoreCase) && other.StartsWith(character + "_", StringComparison.OrdinalIgnoreCase)))
                    .Select(n => n[(character.Length + 1)..]).ToList();
                if (suits.Count > 0)
                {
                    result.Add((character, suits));
                }
            }
        }
        catch (Exception e)
        {
            Log($"listing the characters failed: {e.Message}");
        }
        s_installed = result;
        return result;
    }

    // Logs the characters and suits found on this install
    static void ListCharacters()
    {
        var characters = InstalledCharacters();
        Log($"characters on this install ({characters.Count}): {string.Join("; ", characters.Select(c => $"{c.Character} (suits: {string.Join(", ", c.Suits)})"))}");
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

    // ---------------------------------------------------------------- which slot each extra player uses

    // Version 5: the slot of the game's character list for player index 1, 2 or 3 (slots 1, 2, 3)
    static ref RGameRI.FLoadedPlayerCharacter SlotRef(RGameRI gri, int index)
    {
        switch (index)
        {
            case 1:
                return ref gri.PlayerCharacters_1;
            case 2:
                return ref gri.PlayerCharacters_2;
            default:
                return ref gri.PlayerCharacters_3;
        }
    }

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.GetPlayerCharacterIndex))]
    public static int GetPlayerCharacterIndexRedirect(RGameInfo self, Controller C)
    {
        var index = self.GetPlayerCharacterIndex(C);
        try
        {
            if (s_forceGameAnswer || C is null || ChoiceFor(C) is not { } choice || self.IsFrontend())
            {
                return index;
            }
            if (!PrepareSlot(choice))
            {
                return index;
            }
            if (!choice.Answered)
            {
                choice.Answered = true;
                Log($"player {choice.Number}'s character slot: {choice.Index} ({choice.CharacterPackage}, suit {choice.Suit}) instead of the game's {index}");
            }
            return choice.Index;
        }
        catch (Exception e)
        {
            Log($"slot choice failed: {e.Message}; the player keeps slot {index}");
            return index;
        }
    }

    // Loads the player's chosen data once per map and puts it in his slot. False if he should keep the game's slot.
    static bool PrepareSlot(Choice choice)
    {
        var gri = Game.GetGameRI();
        ref var slot0 = ref gri.PlayerCharacters_0;
        ref var slot = ref SlotRef(gri, choice.Index);
        var worldPtr = Game.GetWorldInfo().Ptr;
        if (worldPtr != s_world)
        {
            s_world = worldPtr;
            foreach (var each in s_choices)
            {
                each.FailedThisMap = false;
                each.Answered = false;
                each.SlotChangeLogged = false;
            }
            ReadConfig("new map");
        }

        if (IsValid(choice.Data) && IsValid(choice.Mesh) && slot.CharacterData?.Ptr == choice.Data!.Ptr && slot.MeshData?.Ptr == choice.Mesh!.Ptr)
        {
            return true;
        }
        if (choice.FailedThisMap)
        {
            return false;
        }

        var started = Environment.TickCount64;
        if (!IsValid(choice.Data))
        {
            choice.Data = Load<RAddContentPlayerCharacter>(choice.CharacterPackage);
        }
        if (!IsValid(choice.Mesh))
        {
            choice.Mesh = null;
            foreach (var suit in new[] { choice.SuitPackage, $"{choice.CharacterPackage}_Std" }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                choice.Mesh = Load<RAddContentPlayerCharacterMesh>(suit);
                if (IsValid(choice.Mesh))
                {
                    choice.Suit = suit;
                    break;
                }
                Log($"suit package {suit} not found");
            }
        }
        var took = Environment.TickCount64 - started;
        if (!IsValid(choice.Data) || !IsValid(choice.Mesh) || choice.Data!.PlayerClass is null)
        {
            choice.FailedThisMap = true;
            Log($"{choice.CharacterPackage} not available ({took} ms): character data {Path(choice.Data)} (class {Path(choice.Data?.PlayerClass)}), suit {Path(choice.Mesh)}; player {choice.Number} keeps the game's character in this map");
            return false;
        }

        // The same character and suit as player 1's: the player simply gets the game's own slot.
        if (slot0.CharacterData?.Ptr == choice.Data!.Ptr && slot0.MeshData?.Ptr == choice.Mesh!.Ptr)
        {
            if (!choice.Answered)
            {
                choice.Answered = true;
                Log($"player {choice.Number}'s character {choice.CharacterPackage}, suit {choice.Suit}, is player 1's: player {choice.Number} keeps the game's slot 0");
            }
            choice.SameAsPlayer1 = true;
            return false;
        }
        choice.SameAsPlayer1 = false;

        var before = Describe(slot);
        slot.CharacterData = choice.Data;
        slot.MeshData = choice.Mesh;
        slot.CharacterName = choice.Mesh!.Outer?.Name ?? choice.Mesh.Name;
        if (slot.MeshName.ToString() is null or "")
        {
            slot.MeshName = new FString(choice.Suit);
        }
        slot.DamageLevel = 0;
        Log($"{choice.CharacterPackage} loaded in {took} ms for player {choice.Number}; slot {choice.Index} was {before}, now {Describe(slot)}");
        Log($"  player {choice.Number}'s character data: class {Path(choice.Data.PlayerClass)}, acronym {choice.Data.CharacterAcronym}; suit: main {Path(choice.Mesh.MainMesh)}, body {Path(choice.Mesh.BodyMesh)}, cape {Path(choice.Mesh.CapeMesh)}, physics {Path(choice.Mesh.PhysicsAsset)}");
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
        Choice? spawning = null;
        try
        {
            spawning = NewPlayer is not null && !self.IsFrontend() ? ChoiceFor(NewPlayer) : null;
        }
        catch (Exception)
        {
        }
        Pawn pawn;
        s_spawningFor = spawning;
        try
        {
            pawn = self.SpawnDefaultPawnFor(NewPlayer, StartSpot);
        }
        finally
        {
            s_spawningFor = null;
        }
        try
        {
            if (spawning is not { } choice)
            {
                return pawn;
            }
            Log($"player {choice.Number}'s character spawned: {Name(pawn)} (class {ClassPath(pawn)}) at {Name(StartSpot)}");
            if (pawn is null && choice.Answered && !choice.SameAsPlayer1)
            {
                // The chosen character could not be spawned: spawn the game's own character instead.
                s_forceGameAnswer = true;
                try
                {
                    pawn = self.SpawnDefaultPawnFor(NewPlayer, StartSpot);
                }
                finally
                {
                    s_forceGameAnswer = false;
                }
                choice.Answered = false;
                choice.FailedThisMap = true;
                Log($"  {choice.CharacterPackage} could not be spawned; player {choice.Number} gets the game's character: {Name(pawn)} (class {ClassPath(pawn)})");
            }
            if (pawn is RPawnPlayer player && IsOurCharacter(choice, player, true))
            {
                Log($"  player {choice.Number}'s parts after the spawn: {Parts(player)}");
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
        // Version 5a: an extra player whose class the game would find first in another slot gets his own suit
        // here, with the same call the game makes (see the header)
        try
        {
            var choice = s_spawningFor ?? OwnerChoice(self);
            if (choice is not null && IsOurCharacter(choice, self, true) && FirstSlotWithClass(self) != choice.Index)
            {
                self.ApplyMeshData(choice.Mesh, InPlay);
                s_setupCalls++;
                if (s_setupCalls <= 40)
                {
                    Log($"SetupPlayerMesh({(InPlay ? "in play" : "not in play")}) for player {choice.Number}'s {Name(self)}: his own suit {Path(choice.Mesh)} instead of slot {FirstSlotWithClass(self)}'s; head mesh now {Path(self.Mesh?.SkeletalMesh)}");
                }
                return;
            }
        }
        catch (Exception e)
        {
            Log($"own-suit set-up failed: {e.Message}; the game's set-up is used");
        }
        self.SetupPlayerMesh(InPlay);
        try
        {
            s_setupCalls++;
            if (s_setupCalls <= 40)
            {
                Log($"SetupPlayerMesh({(InPlay ? "in play" : "not in play")}) for {WhoPawn(self)} {Name(self)} (class {ClassPath(self)}): head mesh now {Path(self.Mesh?.SkeletalMesh)}");
            }
        }
        catch (Exception e)
        {
            Log($"SetupPlayerMesh check failed: {e.Message}");
        }
    }

    // Version 5a: the first slot (0-7) whose character data has this character's class, as GetPlayerConfig picks it
    static int FirstSlotWithClass(RPawnPlayer pawn)
    {
        var gri = Game.GetGameRI();
        var cls = pawn.Class?.Ptr ?? IntPtr.Zero;
        for (var i = 0; i < 8; i++)
        {
            var slotClass = i switch
            {
                0 => gri.PlayerCharacters_0.CharacterData?.PlayerClass,
                1 => gri.PlayerCharacters_1.CharacterData?.PlayerClass,
                2 => gri.PlayerCharacters_2.CharacterData?.PlayerClass,
                3 => gri.PlayerCharacters_3.CharacterData?.PlayerClass,
                4 => gri.PlayerCharacters_4.CharacterData?.PlayerClass,
                5 => gri.PlayerCharacters_5.CharacterData?.PlayerClass,
                6 => gri.PlayerCharacters_6.CharacterData?.PlayerClass,
                _ => gri.PlayerCharacters_7.CharacterData?.PlayerClass,
            };
            if (slotClass is not null && slotClass.Ptr == cls)
            {
                return i;
            }
        }
        return -1;
    }

    // Version 5a: the choice of the extra player who controls this character, or null
    static Choice? OwnerChoice(Pawn pawn)
    {
        var players = Game.GetEngine().GamePlayers;
        foreach (var choice in s_choices)
        {
            if (players.Count > choice.Index && players[choice.Index]?.Actor?.Pawn is { } own && own.Ptr == pawn.Ptr)
            {
                return choice;
            }
        }
        return null;
    }

    // The player's own character (never player 1's, also when both have the same class), of the chosen
    // character's class, in a map where the player was given his own slot
    static bool IsOurCharacter(Choice choice, RPawnPlayer pawn, bool known)
    {
        if (!choice.Answered || choice.SameAsPlayer1 || !IsValid(choice.Data) || !IsValid(choice.Mesh) || choice.Data!.PlayerClass is not { } chosenClass || pawn.Class?.Ptr != chosenClass.Ptr)
        {
            return false;
        }
        if (known)
        {
            return true;
        }
        var players = Game.GetEngine().GamePlayers;
        return players.Count > choice.Index && players[choice.Index]?.Actor?.Pawn is { } own && own.Ptr == pawn.Ptr;
    }

    static void FixMesh(Choice choice, RPawnPlayer pawn, bool inPlay, string why)
    {
        var main = choice.Mesh!.MainMesh;
        var current = pawn.Mesh?.SkeletalMesh;
        if (main is null || (current is not null && current.Ptr == main.Ptr))
        {
            return;
        }
        var now = Environment.TickCount64;
        if (why == "watch" && now - choice.LastMeshFix < MeshFixIntervalMs)
        {
            return; // the watch re-applies at most once every 2 s (no overall limit)
        }
        choice.LastMeshFix = now;
        choice.MeshFixes++;
        var logIt = choice.MeshFixes <= LoggedMeshFixes || choice.MeshFixes % 50 == 0;
        if (logIt)
        {
            Log($"player {choice.Number}'s {choice.CharacterPackage} wears {Path(current)} ({why}); applying the chosen suit {Path(choice.Mesh)} ({(inPlay ? "in play" : "not in play")}), time {choice.MeshFixes}{(choice.MeshFixes == LoggedMeshFixes ? " (from now on every 50th is logged)" : "")}");
        }
        pawn.ApplyMeshData(choice.Mesh, inPlay);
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
                foreach (var each in s_choices)
                {
                    each.Pawn = IntPtr.Zero;
                }
                return;
            }
            var players = Game.GetEngine().GamePlayers;
            var gri = Game.GetGameRI();
            foreach (var choice in s_choices)
            {
                if (players.Count <= choice.Index || players[choice.Index]?.Actor is not RPlayerController controller)
                {
                    continue;
                }
                var pawn = controller.Pawn;
                var pawnPtr = pawn?.Ptr ?? IntPtr.Zero;
                if (pawnPtr != choice.Pawn)
                {
                    choice.Pawn = pawnPtr;
                    choice.MeshFixes = 0;
                    if (pawn is not null)
                    {
                        choice.ReportAt = now + 3000;
                        choice.SecondReportAt = now + 30000;
                    }
                }
                if (pawn is RPawnPlayer player && IsOurCharacter(choice, player, true))
                {
                    FixMesh(choice, player, true, "watch");
                }
                if (IsValid(choice.Data) && !choice.SlotChangeLogged && choice.Answered && Game.GetWorldInfo().Ptr == s_world
                    && SlotRef(gri, choice.Index).CharacterData?.Ptr != choice.Data!.Ptr)
                {
                    choice.SlotChangeLogged = true;
                    Log($"slot {choice.Index} was changed by the game: now {Describe(SlotRef(gri, choice.Index))}");
                }
                if (choice.ReportAt != 0 && now >= choice.ReportAt)
                {
                    choice.ReportAt = 0;
                    Report(choice, controller);
                }
                if (choice.SecondReportAt != 0 && now >= choice.SecondReportAt)
                {
                    choice.SecondReportAt = 0;
                    Report(choice, controller);
                }
            }
        }
        catch (Exception e)
        {
            Log($"watch failed: {e.Message}");
        }
    }

    static void Report(Choice choice, RPlayerController controller)
    {
        var gri = Game.GetGameRI();
        Log($"report: slot 0 {Describe(gri.PlayerCharacters_0)}; slot {choice.Index} {Describe(SlotRef(gri, choice.Index))}");
        var pawn = controller.Pawn;
        if (pawn is null)
        {
            Log($"  player {choice.Number} has no character");
            return;
        }
        var text = new StringBuilder($"  player {choice.Number}: {Name(pawn)}, class {ClassPath(pawn)}");
        try
        {
            text.Append($", character name {controller.GetCharacterName()}");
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
        Log($"  player {choice.Number}'s inventory ({gadgets.Count}): {string.Join(", ", gadgets)}");
        Log($"  player {choice.Number}'s detective-mode device: {Name(controller.CurrentForensicsDevice)} (class {ClassPath(controller.CurrentForensicsDevice)})");
        var players = Game.GetEngine().GamePlayers;
        if (players[0]?.Actor?.Pawn is { } p1)
        {
            Log($"  player 1: {Name(p1)}, class {ClassPath(p1)}; parts: {Parts(p1)}");
        }
    }

    // ---------------------------------------------------------------- helpers

    // Version 5: the choice of the extra player with this controller (players 2 to 4), or null
    static Choice? ChoiceFor(Controller controller)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 1; i < players.Count && i <= ExtraPlayers; i++)
        {
            if (players[i]?.Actor is { } actor && actor.Ptr == controller.Ptr)
            {
                return s_choices[i - 1];
            }
        }
        return null;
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
