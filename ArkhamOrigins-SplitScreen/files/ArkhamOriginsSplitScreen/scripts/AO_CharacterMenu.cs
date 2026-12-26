using BmSDK;
using BmSDK.BmGame;
using BmSDK.BmScript;
using BmSDK.Engine;
using BmSDK.GFxUI;

// Arkham Origins split-screen project - Options > Split-screen at the main menu: the character and suit of
// players 2, 3 and 4, written to mod.toml (version 1, for 2.0).
//
// How it is built (read in the main menu's scripts and Flash files, Frontend.upk and BmGame.upk):
//   - the Options screen's buttons (Game, Video, Audio, Controls, Benchmark) are added by its script
//     (RGFxMovieUI_OptionsMenu.Init: AddGridItem(id, icon name, icon package, label, ...)); a label that is not
//     empty is shown as it is (the Flash list wrapper: ItemName.text = ButtonStringRefs[i]). This script adds
//     button 7 with the game's unused "Options_Player" icon and the label SPLIT-SCREEN, and its description.
//     Choosing it opens the game's own Game options screen (TransitionForwards "FE_OptionsGame", exactly what
//     the Game button does), marked as this script's screen;
//   - on PC that screen has eight rows (UI_ListItem.swf, class rs.ui.ListItem): a label (Label.text), a list of
//     names (Names, shown in ItemText) and a value (State); a row asks the screen's script for its value with
//     Get<GameVariable>(bPlayer2) and reports a change with Set<GameVariable>(bPlayer2, State). On this
//     script's screen, six rows get new labels and names (InvertLook / InvertRotation = player 2's character /
//     suit, InvertGlide / InvertBatarang = player 3's, CameraAssist / Hints = player 4's), their Get / Set /
//     GetDefault answers come from this script, so the game's own options are never changed there, and the
//     other two rows (Vibration, Brightness) are hidden and left out of the up/down order. The title and the
//     description line say what the screen is;
//   - when the screen is closed (Back), the choices are written to mod.toml (AO_Robin.WritePlayers: only the
//     players = [ ... ] list changes, the old file is kept once as mod.toml.bak) if anything changed.
//     AO_Robin reads the file at each map load, so the choice is used from the next start of the story or
//     the next loaded map.
// Characters offered: Batman, Robin and Deathstroke when their files are on this install (Robin needs the
// Robin mod by DarkSheep), and any other character
// already written in mod.toml. Suits: every suit file of that character on this install.
// If the screen cannot be set up (its Flash parts are not where this script expects them), it stays the
// game's normal Game options screen and the log says so. Remove this file to remove the button.
//
// Version 2 (test 11: the button read "?INT?GFXUI.MENUS.OPTIONS_PLAYER?", the rows kept the Game options'
// labels, and Joker and Bruce Wayne were missing):
//   - the Options list does not use the label given to AddGridItem: its list wrapper (ListWrapper.swf, path
//     TheScreen.MenuTween.Menu) builds each entry as NameBaseRef + icon name ("$Menus.Options_Player", a key
//     the game's text files don't have) into the scrolling list's data (Menu.sl._dataProvider). Once that
//     list is built (checked every frame for up to 5 s), this script puts SPLIT-SCREEN in its entry and
//     redraws the list (invalidateData);
//   - a row's visible label is Label.Text.text, set from the row's LabelName by its label animation; both are
//     set now (and Label.text as before);
//   - the title is found by its text, the game's translation of $GFxUI.Titles.OptionsGame (Localize);
//   - characters on offer: Batman, Robin, Deathstroke, Joker (DarkSheep's Play As The Joker mod, character
//     package Playable_Cash2) and Bruce Wayne from the Initiation DLC (Playable_NinjaBruce), when installed.
//     Suit names come from the mods' own name files ([CharSelect] Name= in Robin_Alt.int, Cash2_Suit.int,
//     ... under SinglePlayer\DLC) where there is one.
//
// Version 3 (test 13: the game crashed after player 1 left the story for the main menu, inside the game's
// memory allocator): the description-line redirect (SetToolTip) handed the caller's own text to the game's
// function. That function empties its text when it is "ToolTip." (screens whose rows have no name), which frees
// the text's memory; the caller then freed the same memory again. The game's function now gets a copy.
//
// Version 3a (after test 15): the character row's description no longer says that Deathstroke, the Joker and
// Bruce Wayne are untested (all three played through story fights in tests 13-15).
[Script]
public class AO_CharacterMenu : Script
{
    const int ButtonId = 7;
    const string ButtonIcon = "Options_Player";
    const string ButtonLabel = "SPLIT-SCREEN";
    const string ButtonDescription = "Choose the characters and suits of players 2, 3 and 4.";
    const string ScreenTitle = "SPLIT-SCREEN";
    const string Screen = "_root.ScreenRoot.TheScreen";
    static readonly string[] CharacterRows = { "InvertLook", "InvertGlide", "CameraAssist" }; // players 2, 3, 4
    static readonly string[] SuitRows = { "InvertRotation", "InvertBatarang", "Hints" };
    static readonly string[] HiddenRows = { "Vibration", "Brightness" };
    static readonly string[] OfferedCharacters = { "Playable_Batman", "Playable_Robin", "Playable_DeathStroke", "Playable_Cash2", "Playable_NinjaBruce" };
    const string OptionsList = "_root.ScreenRoot.TheScreen.MenuTween.Menu.sl";

    sealed class MenuCharacter
    {
        public string Package = "";
        public string Display = "";
        public List<string> Suits = new();   // file name ends: "Std", "Alt", ...
    }

    static bool s_openNext;
    static long s_openNextAt;
    static RGFxMovieUI_OptionsGame? s_screen;
    static IntPtr s_screenPtr;
    static bool s_ready;
    static long s_openedAt;
    static bool s_changed;
    static List<MenuCharacter> s_characters = new();
    static readonly int[] s_character = new int[3];
    static readonly int[] s_suit = new int[3];
    static readonly bool[] s_suitRowPending = new bool[3];
    static int s_logs;

    // Version 2: the Options screen whose list entry still has to be renamed
    static RGFxMovieUI_OptionsMenu? s_optionsMenu;
    static long s_optionsAt;
    static int s_optionsIndex;
    static Dictionary<string, string>? s_suitNames;

    public override void Main()
    {
        Debug.Log("AO_CharacterMenu v3a: loaded (main menu: Options > Split-screen sets the character and suit of players 2, 3 and 4 in mod.toml)");
    }

    static void Log(string text)
    {
        if (s_logs++ < 200)
        {
            Debug.Log($"AO_CharacterMenu: {text}");
        }
    }

    // ---------------------------------------------------------------- the Options screen's button

    [Redirect(typeof(RGFxMovieUI_OptionsMenu), nameof(RGFxMovieUI_OptionsMenu.Init))]
    public static void OptionsMenuInitRedirect(RGFxMovieUI_OptionsMenu self, LocalPlayer LocPlay)
    {
        self.Init(LocPlay);
        try
        {
            if (!self.ButtonIds.Contains(ButtonId))
            {
                self.AddGridItem(ButtonId, ButtonIcon, self.IconSetPackage, ButtonLabel, false, false, false);
                self.ButtonsX = self.ButtonIds.Count;
                Log($"Options: button {ButtonId} ({ButtonLabel}, icon {self.IconSetPackage}.{ButtonIcon}) added; {self.ButtonIds.Count} buttons");
            }
            s_optionsMenu = self;
            s_optionsAt = Environment.TickCount64;
            s_optionsIndex = self.ButtonIds.IndexOf(ButtonId);
        }
        catch (Exception e)
        {
            Log($"Options: the button could not be added: {e.Message}");
        }
    }

    [Redirect(typeof(RGFxMovieUI_OptionsMenu), nameof(RGFxMovieUI_OptionsMenu.OnClicked))]
    public static void OptionsMenuOnClickedRedirect(RGFxMovieUI_OptionsMenu self, int inID)
    {
        if (inID != ButtonId)
        {
            self.OnClicked(inID);
            return;
        }
        try
        {
            s_openNext = true;
            s_openNextAt = Environment.TickCount64;
            Log("Options: Split-screen chosen; opening the screen");
            self.TransitionForwards("FE_OptionsGame", true);
        }
        catch (Exception e)
        {
            s_openNext = false;
            Log($"Options: could not open the screen: {e.Message}");
        }
    }

    [Redirect(typeof(RGFxMovieUI_OptionsMenu), nameof(RGFxMovieUI_OptionsMenu.GetGridButtonContext))]
    public static FString GetGridButtonContextRedirect(RGFxMovieUI_OptionsMenu self, int ButtonId)
    {
        return ButtonId == AO_CharacterMenu.ButtonId ? new FString(ButtonDescription) : self.GetGridButtonContext(ButtonId);
    }

    // ---------------------------------------------------------------- the screen

    [Redirect(typeof(RGFxMovieUI_OptionsGame), nameof(RGFxMovieUI_OptionsGame.Init))]
    public static void OptionsGameInitRedirect(RGFxMovieUI_OptionsGame self, LocalPlayer LocPlay)
    {
        var ours = s_openNext && Environment.TickCount64 - s_openNextAt < 10000;
        s_openNext = false;
        if (ours)
        {
            try
            {
                LoadChoices();
                s_screen = self;
                s_screenPtr = self.Ptr;
                s_ready = false;
                s_changed = false;
                s_openedAt = Environment.TickCount64;
                Array.Clear(s_suitRowPending);
            }
            catch (Exception e)
            {
                Log($"screen: the choices could not be read: {e.Message}; this is the normal Game options screen");
                s_screen = null;
                s_screenPtr = IntPtr.Zero;
            }
        }
        self.Init(LocPlay);
        if (s_screen is not null && s_screenPtr == self.Ptr)
        {
            TrySetUp();
        }
    }

    [Redirect(typeof(RGFxMovieUI_OptionsGame), nameof(RGFxMovieUI_OptionsGame.CloseScreen))]
    public static void OptionsGameCloseScreenRedirect(RGFxMovieUI_OptionsGame self)
    {
        if (s_screenPtr != IntPtr.Zero && self.Ptr == s_screenPtr)
        {
            Finish("closed");
        }
        self.CloseScreen();
    }

    public override void OnTick()
    {
        if (s_optionsMenu is not null)
        {
            try
            {
                RenameOptionsEntry();
            }
            catch (Exception e)
            {
                Log($"Options: renaming the entry failed: {e.Message}");
                s_optionsMenu = null;
            }
        }
        if (s_screen is null)
        {
            return;
        }
        try
        {
            if (!s_screen.IsValid || !s_screen.bMovieIsOpen)
            {
                Finish("gone");
                return;
            }
            if (!s_ready)
            {
                if (!TrySetUp() && Environment.TickCount64 - s_openedAt > 5000)
                {
                    Log("screen: its rows were not found within 5 s; it stays the normal Game options screen");
                    s_screen = null;
                    s_screenPtr = IntPtr.Zero;
                }
                return;
            }
            for (var k = 0; k < 3; k++)
            {
                if (s_suitRowPending[k])
                {
                    s_suitRowPending[k] = false;
                    var character = s_characters[s_character[k]];
                    SetRow(s_screen, SuitRows[k], $"Player {k + 2} suit", character.Suits.Select(x => SuitName(character, x)).ToList(), s_suit[k], StdIndex(character));
                }
            }
        }
        catch (Exception e)
        {
            Log($"screen update failed: {e.Message}");
        }
    }

    // Version 2: once the Options list is built, its entry for this button reads SPLIT-SCREEN
    static void RenameOptionsEntry()
    {
        var menu = s_optionsMenu!;
        if (!menu.IsValid || !menu.bMovieIsOpen || s_optionsIndex < 0)
        {
            s_optionsMenu = null;
            return;
        }
        var entry = $"{OptionsList}._dataProvider.{s_optionsIndex}";
        var text = menu.GetVariableString(entry).ToString() ?? "";
        if (text.Contains(ButtonIcon, StringComparison.OrdinalIgnoreCase))
        {
            menu.SetVariableString(entry, ButtonLabel);
            using var args = new TArray<GFxMoviePlayer.FASValue>(1);
            menu.Invoke($"{OptionsList}.invalidateData", args);
            Log($"Options: list entry {s_optionsIndex} '{text}' -> '{menu.GetVariableString(entry)}' ({Environment.TickCount64 - s_optionsAt} ms after opening)");
            s_optionsMenu = null;
            return;
        }
        if (Environment.TickCount64 - s_optionsAt > 5000)
        {
            Log($"Options: the list entry was not found within 5 s (entry {s_optionsIndex}: '{text}', list length {menu.GetVariableNumber($"{OptionsList}._dataProvider.length")}, first entry '{menu.GetVariableString($"{OptionsList}._dataProvider.0")}')");
            s_optionsMenu = null;
        }
    }

    // Writes the choices if they changed, then forgets the screen
    static void Finish(string why)
    {
        try
        {
            if (s_ready && s_changed)
            {
                var players = new List<(string Character, string Suit)>();
                for (var k = 0; k < 3; k++)
                {
                    var character = s_characters[s_character[k]];
                    players.Add((character.Package, character.Suits[s_suit[k]]));
                }
                if (AO_Robin.WritePlayers(players, out var error))
                {
                    Log($"screen {why}: saved to mod.toml: {string.Join("; ", players.Select((p, i) => $"player {i + 2} {p.Character}, suit {p.Suit}"))} (used from the next map load)");
                }
                else
                {
                    Log($"screen {why}: mod.toml could NOT be written: {error}");
                }
            }
            else
            {
                Log($"screen {why}: {(s_ready ? "nothing changed" : "was not set up")}, mod.toml not written");
            }
        }
        catch (Exception e)
        {
            Log($"screen {why}: saving failed: {e.Message}");
        }
        s_screen = null;
        s_screenPtr = IntPtr.Zero;
        s_ready = false;
        s_changed = false;
    }

    // The characters on offer and each player's current choice, from mod.toml
    static void LoadChoices()
    {
        var installed = AO_Robin.InstalledCharacters();
        s_characters = new List<MenuCharacter>();
        foreach (var name in OfferedCharacters)
        {
            var found = installed.FirstOrDefault(c => string.Equals(c.Character, name, StringComparison.OrdinalIgnoreCase));
            if (found.Character is not null)
            {
                s_characters.Add(new MenuCharacter { Package = found.Character, Display = CharacterDisplay(found.Character), Suits = OrderSuits(found.Suits) });
            }
        }
        if (s_characters.Count == 0)
        {
            s_characters.Add(new MenuCharacter { Package = AO_Robin.DefaultCharacter, Display = "Batman", Suits = new() { "Std" } });
        }
        var configured = AO_Robin.ReadPlayers();
        for (var k = 0; k < 3; k++)
        {
            var (characterName, suitName) = k < configured.Count ? configured[k] : (AO_Robin.DefaultCharacter, "Std");
            var package = AO_Robin.NormaliseCharacter(characterName);
            var index = s_characters.FindIndex(c => string.Equals(c.Package, package, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                // A character written in mod.toml by hand: offered too, so it is not lost
                var other = installed.FirstOrDefault(c => string.Equals(c.Character, package, StringComparison.OrdinalIgnoreCase));
                s_characters.Add(new MenuCharacter { Package = package, Display = CharacterDisplay(package), Suits = other.Character is not null ? OrderSuits(other.Suits) : new() { "Std" } });
                index = s_characters.Count - 1;
            }
            var character = s_characters[index];
            var suitPackage = AO_Robin.NormaliseSuit(character.Package, suitName);
            var suit = suitPackage.Length > character.Package.Length + 1 ? suitPackage[(character.Package.Length + 1)..] : "Std";
            var suitIndex = character.Suits.FindIndex(s => string.Equals(s, suit, StringComparison.OrdinalIgnoreCase));
            if (suitIndex < 0)
            {
                character.Suits.Add(suit);
                suitIndex = character.Suits.Count - 1;
            }
            s_character[k] = index;
            s_suit[k] = suitIndex;
        }
        Log($"screen: characters on offer: {string.Join(", ", s_characters.Select(c => $"{c.Display} ({c.Suits.Count} suits)"))}; now: {string.Join("; ", Enumerable.Range(0, 3).Select(k => $"player {k + 2} {s_characters[s_character[k]].Package}, suit {s_characters[s_character[k]].Suits[s_suit[k]]}"))}");
    }

    static List<string> OrderSuits(List<string> suits)
    {
        var ordered = suits.Where(s => !string.Equals(s, "Std", StringComparison.OrdinalIgnoreCase)).ToList();
        var std = suits.FirstOrDefault(s => string.Equals(s, "Std", StringComparison.OrdinalIgnoreCase));
        if (std is not null)
        {
            ordered.Insert(0, std);
        }
        return ordered.Count > 0 ? ordered : new() { "Std" };
    }

    static int StdIndex(MenuCharacter character)
    {
        var index = character.Suits.FindIndex(s => string.Equals(s, "Std", StringComparison.OrdinalIgnoreCase));
        return Math.Max(0, index);
    }

    static string CharacterDisplay(string package) => package.ToLowerInvariant() switch
    {
        "playable_batman" => "Batman",
        "playable_robin" => "Robin",
        "playable_deathstroke" => "Deathstroke",
        "playable_cash2" => "Joker",
        "playable_ninjabruce" => "Bruce Wayne (Initiation)",
        _ => package.StartsWith("Playable_", StringComparison.OrdinalIgnoreCase) ? package["Playable_".Length..] : package,
    };

    // Version 2: a mod's own name for the suit ([CharSelect] Name= in <character>_<suit>.int, or <character>.int
    // for the Std suit, anywhere under SinglePlayer\DLC), else the names below
    static string SuitName(MenuCharacter character, string suit)
    {
        s_suitNames ??= ReadSuitNames();
        var baseName = character.Package.StartsWith("Playable_", StringComparison.OrdinalIgnoreCase) ? character.Package["Playable_".Length..] : character.Package;
        var key = string.Equals(suit, "Std", StringComparison.OrdinalIgnoreCase) ? baseName : $"{baseName}_{suit}";
        return s_suitNames.TryGetValue(key, out var name) ? name : SuitDisplay(suit);
    }

    static Dictionary<string, string> ReadSuitNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var dlc = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", "..", "DLC"));
            if (!Directory.Exists(dlc))
            {
                return names;
            }
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            foreach (var file in Directory.EnumerateFiles(dlc, "*.int", options))
            {
                if (new FileInfo(file).Length > 4096)
                {
                    continue; // the game's big text files, not a suit's name file
                }
                var bytes = File.ReadAllBytes(file);
                var text = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE ? System.Text.Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
                    : System.Text.Encoding.UTF8.GetString(bytes);
                var section = System.Text.RegularExpressions.Regex.Match(text, @"\[CharSelect\][^\[]*?^\s*Name\s*=\s*(.+?)\s*$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (section.Success)
                {
                    names[System.IO.Path.GetFileNameWithoutExtension(file)] = section.Groups[1].Value.Trim();
                }
            }
            Log($"suit names from the mods' name files ({names.Count}): {string.Join(", ", names.Select(n => $"{n.Key} = {n.Value}"))}");
        }
        catch (Exception e)
        {
            Log($"reading the suit name files failed: {e.Message}");
        }
        return names;
    }

    static string SuitDisplay(string suit) => suit.ToLowerInvariant() switch
    {
        "std" => "Standard",
        "1stappear" => "First Appearance",
        "60stvshow" => "60s TV Show",
        "blkestnight" => "Blackest Night",
        "brightday" => "Brightest Day",
        "darkknight" => "Dark Knight",
        "earthtwo" => "Earth-2",
        "earthtwoalt" => "Earth-2 Alternative",
        "gotgaslight" => "Gotham by Gaslight",
        "injustice" => "Injustice",
        "knightfall" => "Knightfall",
        "lghalloween" => "Long Halloween",
        "n52graphic" => "New 52 Graphic",
        "n52metallic" => "New 52 Metallic",
        "noel" => "Noel",
        "onemillion" => "One Million",
        "redson" => "Red Son",
        "roundtable" => "Round Table",
        "thrillkiller" => "Thrillkiller",
        "alt" => "Alternative",
        "oneyearlatr" => "One Year Later",
        "timdrake90" => "Tim Drake 90s",
        "judas" => "Judas",
        "vigilante" => "Vigilante",
        "redhood" => "Red Hood",
        "suit" => "Suit",
        _ => suit,
    };

    // Puts this script's labels, names and values on the screen's rows, once they exist. True when done.
    static bool TrySetUp()
    {
        var movie = s_screen;
        if (movie is null || s_ready)
        {
            return s_ready;
        }
        var probe = movie.GetVariableString($"{Screen}.{CharacterRows[0]}.GameVariable").ToString();
        if (probe != CharacterRows[0])
        {
            return false; // not built yet (or not the expected screen)
        }
        foreach (var row in CharacterRows.Concat(SuitRows))
        {
            if (movie.GetVariableString($"{Screen}.{row}.GameVariable").ToString() != row)
            {
                Log($"screen: row {row} not found; it stays the normal Game options screen");
                s_screen = null;
                s_screenPtr = IntPtr.Zero;
                return false;
            }
        }
        s_ready = true;
        foreach (var row in HiddenRows)
        {
            movie.SetVariableBool($"{Screen}.{row}._visible", false);
        }
        // Up/down: from player 4's suit (id 6) down to player 2's character (id 1), and back up
        movie.SetVariableNumber($"{Screen}.InputArray.6.down", 1f);
        movie.SetVariableNumber($"{Screen}.InputArray.1.up", 6f);
        var navigation = $"6 down -> {movie.GetVariableNumber($"{Screen}.InputArray.6.down"):0}, 1 up -> {movie.GetVariableNumber($"{Screen}.InputArray.1.up"):0}";
        var names = s_characters.Select(c => c.Display).ToList();
        for (var k = 0; k < 3; k++)
        {
            var character = s_characters[s_character[k]];
            SetRow(movie, CharacterRows[k], $"Player {k + 2} character", names, s_character[k], 0);
            SetRow(movie, SuitRows[k], $"Player {k + 2} suit", character.Suits.Select(x => SuitName(character, x)).ToList(), s_suit[k], StdIndex(character));
        }
        var title = SetTitle(movie);
        Log($"screen: set up ({Environment.TickCount64 - s_openedAt} ms after opening); navigation {navigation}; title {title}");
        return true;
    }

    static void SetRow(GFxMoviePlayer movie, string row, string label, List<string> names, int state, int defaultState)
    {
        var path = $"{Screen}.{row}";
        movie.SetVariableString($"{path}.LabelName", label);
        movie.SetVariableString($"{path}.Label.Text.text", label);
        movie.SetVariableString($"{path}.Label.text", label);
        using (var array = new TArray<FString>(Math.Max(1, names.Count)))
        {
            foreach (var name in names)
            {
                array.Add(new FString(name));
            }
            movie.SetVariableStringArray($"{path}.Names", 0, array);
        }
        movie.SetVariableNumber($"{path}.Names.length", names.Count);
        state = Math.Clamp(state, 0, Math.Max(0, names.Count - 1));
        movie.SetVariableNumber($"{path}.State", state);
        movie.SetVariableNumber($"{path}.Initial", state);
        movie.SetVariableNumber($"{path}.Default", Math.Clamp(defaultState, 0, Math.Max(0, names.Count - 1)));
        using var args = new TArray<GFxMoviePlayer.FASValue>(1);
        movie.Invoke($"{path}.UpdateLRMarkersReal", args);
    }

    // The title is a text field without a name; Flash names such fields instance1, instance2, ...
    static string SetTitle(GFxMoviePlayer movie)
    {
        string translated = "";
        try
        {
            translated = GameObject.Localize("Titles", "OptionsGame", "GFxUI").ToString() ?? "";
        }
        catch (Exception)
        {
        }
        var seen = new List<string>();
        for (var n = 1; n <= 2000; n++)
        {
            var path = $"{Screen}.instance{n}.text";
            var text = movie.GetVariableString(path).ToString() ?? "";
            if (text.Length == 0)
            {
                continue;
            }
            if (seen.Count < 12)
            {
                seen.Add($"instance{n} '{text}'");
            }
            if (text == "$GFxUI.Titles.OptionsGame" || (translated.Length > 0 && string.Equals(text.Trim(), translated.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                movie.SetVariableString(path, ScreenTitle);
                return $"instance{n} '{text}' -> '{ScreenTitle}'";
            }
        }
        return $"not found (translated title '{translated}'; texts seen: {string.Join(", ", seen)})";
    }

    // ---------------------------------------------------------------- the rows' values

    static bool Ours(RGFxMovieUI self) => s_ready && s_screenPtr != IntPtr.Zero && self.Ptr == s_screenPtr;
    static bool OurScreen(RGFxMovieUI self) => s_screenPtr != IntPtr.Zero && self.Ptr == s_screenPtr;

    static void CharacterChosen(int k, int value)
    {
        value = Math.Clamp(value, 0, s_characters.Count - 1);
        if (value == s_character[k])
        {
            return;
        }
        s_character[k] = value;
        s_suit[k] = StdIndex(s_characters[value]);
        s_suitRowPending[k] = true;
        s_changed = true;
        Log($"screen: player {k + 2}'s character -> {s_characters[value].Package}");
    }

    static void SuitChosen(int k, int value)
    {
        if (s_suitRowPending[k])
        {
            return; // the suit row still shows the old character's suits
        }
        var character = s_characters[s_character[k]];
        value = Math.Clamp(value, 0, character.Suits.Count - 1);
        if (value == s_suit[k])
        {
            return;
        }
        s_suit[k] = value;
        s_changed = true;
        Log($"screen: player {k + 2}'s suit -> {character.Suits[value]}");
    }

    static int DefaultSuitOf(int k) => StdIndex(s_characters[s_character[k]]);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetInvertLook))]
    public static int GetInvertLookRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_character[0] : self.GetInvertLook(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetInvertRotation))]
    public static int GetInvertRotationRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_suit[0] : self.GetInvertRotation(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetInvertGlide))]
    public static int GetInvertGlideRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_character[1] : self.GetInvertGlide(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetInvertBatarang))]
    public static int GetInvertBatarangRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_suit[1] : self.GetInvertBatarang(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetCameraAssist))]
    public static int GetCameraAssistRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_character[2] : self.GetCameraAssist(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetHints))]
    public static int GetHintsRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? s_suit[2] : self.GetHints(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultInvertLook))]
    public static int GetDefaultInvertLookRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? 0 : self.GetDefaultInvertLook(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultInvertRotation))]
    public static int GetDefaultInvertRotationRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? DefaultSuitOf(0) : self.GetDefaultInvertRotation(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultInvertGlide))]
    public static int GetDefaultInvertGlideRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? 0 : self.GetDefaultInvertGlide(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultInvertBatarang))]
    public static int GetDefaultInvertBatarangRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? DefaultSuitOf(1) : self.GetDefaultInvertBatarang(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultCameraAssist))]
    public static int GetDefaultCameraAssistRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? 0 : self.GetDefaultCameraAssist(bPlayer2);

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.GetDefaultHints))]
    public static int GetDefaultHintsRedirect(RGFxMovieUI self, bool bPlayer2) => Ours(self) ? DefaultSuitOf(2) : self.GetDefaultHints(bPlayer2);

    // On this script's screen a change never reaches the game's own options
    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetInvertLook))]
    public static void SetInvertLookRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetInvertLook(bPlayer2, Value); return; }
        if (s_ready) { CharacterChosen(0, Value); }
    }

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetInvertRotation))]
    public static void SetInvertRotationRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetInvertRotation(bPlayer2, Value); return; }
        if (s_ready) { SuitChosen(0, Value); }
    }

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetInvertGlide))]
    public static void SetInvertGlideRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetInvertGlide(bPlayer2, Value); return; }
        if (s_ready) { CharacterChosen(1, Value); }
    }

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetInvertBatarang))]
    public static void SetInvertBatarangRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetInvertBatarang(bPlayer2, Value); return; }
        if (s_ready) { SuitChosen(1, Value); }
    }

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetCameraAssist))]
    public static void SetCameraAssistRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetCameraAssist(bPlayer2, Value); return; }
        if (s_ready) { CharacterChosen(2, Value); }
    }

    [Redirect(typeof(RGFxMovieUI), nameof(RGFxMovieUI.SetHints))]
    public static void SetHintsRedirect(RGFxMovieUI self, bool bPlayer2, int Value)
    {
        if (!OurScreen(self)) { self.SetHints(bPlayer2, Value); return; }
        if (s_ready) { SuitChosen(2, Value); }
    }

    // The description line under the rows
    [Redirect(typeof(RGFxMovie), nameof(RGFxMovie.SetToolTip))]
    public static void SetToolTipRedirect(RGFxMovie self, FString Text)
    {
        if (s_ready && s_screenPtr != IntPtr.Zero && self.Ptr == s_screenPtr)
        {
            var key = Text.ToString() ?? "";
            for (var k = 0; k < 3; k++)
            {
                if (key == $"ToolTip.{CharacterRows[k]}")
                {
                    ShowToolTip($"Player {k + 2}'s character, used from the next time a map loads.");
                    return;
                }
                if (key == $"ToolTip.{SuitRows[k]}")
                {
                    ShowToolTip($"Player {k + 2}'s suit.");
                    return;
                }
            }
        }
        // Version 3: the game's own function gets a copy of the text. Its script empties the text it was given
        // when that text is "ToolTip." ("Text = \"\"" frees the text's memory); with the caller's own text that
        // memory was freed again by the caller afterwards, which broke the game's memory and crashed it later
        // (on the way back to the main menu in test 13).
        var copy = new FString(Text.ToString() ?? "");
        self.SetToolTip(copy);
    }

    static void ShowToolTip(string text)
    {
        try
        {
            Game.GetGameRI().FrontMostMovie?.SetToolTip(text);
        }
        catch (Exception e)
        {
            Log($"description line failed: {e.Message}");
        }
    }
}
