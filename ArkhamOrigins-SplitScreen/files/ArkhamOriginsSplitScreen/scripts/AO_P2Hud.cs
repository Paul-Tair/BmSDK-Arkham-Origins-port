using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - HUD step 2: give player 2 their own HUD (written for Origins).
//
// Test 4 showed player 1's HUD is the movie ModularHudBase.HUD with four parts loaded into it:
//   General (StoryModeHUD.HUD), HealthBar (ModuleHealthBar), GadgetSelect (ModuleGadgetSelectBM),
//   Targets (ModuleTargetsBM).
// The game only builds this for player 1. A few seconds into a map, once player 1's HUD is ready, this
// builds the same movie and parts for each extra player. The names are read from player 1's live HUD
// (nothing hard-coded), and their text is passed straight through, so no new game strings are made.
// AO_HudFix.cs keeps each HUD inside its player's half. Remove this file to switch the feature off.
//
// Version 2 also switches on player 2's gadget selector (the D-pad gadget wheel). Each player's
// controller has one (RGadgetSelectBM2). For player 1 the game moves it from GSS_UnInitialised to
// GSS_Closed once the HUD's gadget part is synchronised; for player 2 the game synchronises it but
// never makes that move, so the selector ignores the D-pad. Test 7 showed that calling
// ChangeState(GSS_Closed) on it, once it is synchronised, makes player 2's D-pad switch gadgets.
//
// Version 4 (test 45): player 2's own character's gadget and target panels. Test 44's screenshot showed
// player 2's Robin with question marks for every gadget and the label "RRobinStaffShield Icons_BM": the
// panels were copied from player 1's, which are Batman's (ModuleGadgetSelectBM, ModuleTargetsBM, with
// Batman's icon set). The game's own HUD set-up (RPlayerController.CreateBaseHud, read in an earlier code
// dump) puts the character's acronym (RAddContentPlayerCharacter.CharacterAcronym, "BM" for Batman, "RB"
// for Robin) into the HUD's CharacterAcronyms, and the character data names its own panels (GadgetsHUD,
// TargetsHUD); in Challenge mode as Robin the game loads ModuleGadgetSelectRB. So when player 2's
// character is not player 1's (found by its class in the game's character slots, as the game does), this
// version writes player 2's acronym into player 2's HUD and builds the gadget and target panels from
// player 2's character data: the same kind of path as player 1's panel has in player 1's character data,
// or else player 1's path with the acronym at the end swapped (ModuleGadgetSelectRB). If a panel does not
// start, Batman's panel is built instead, as before. Each step is logged.
//
// Version 5 (test 47): player 2's gadget icons. Test 46 (AO_GadgetIconProbe, logging only) showed that player
// 2's Robin gets Robin's own gadget list and IDs (RRobinBatClaw, RRobinStaffShield, GDScramblerGadget, ...),
// but his panel still looks them up in Batman's icon set: the label read "RROBINBATCLAW ICONS_BM". The game
// names the icon set in RHudExtensionGadgets.PostAdvance (read in test 46's code dump):
// SetGadgetIconName("Icons_" + the acronym of the character in slot PlayerSideIndex), which gives Batman's
// "Icons_BM" for any panel on side 0, and for player 1 only that call was seen. So once player 2's own gadget
// panel is ready and his gadget list is synchronised, this version calls SetGadgetIconName("Icons_" + player
// 2's acronym) on it ("Icons_RB" for Robin, what Challenge mode uses for Robin) and then the controller's
// GadgetsUpdated() so the panel is sent its gadgets again; if the game later sets player 2's panel to another
// icon set, player 2's is used instead (logged). Once per session it logs what the icon sets are (objects
// named Icons_BM / Icons_RB in memory, and files whose name contains "Icons_" in the DLC and Localization
// folders), and if player 2's set is in no loaded object but a file <name>_SF.upk or <name>.upk exists, it
// loads that file first (as AO_Robin loads Robin's character). Replaces AO_GadgetIconProbe.cs (remove it:
// both would redirect SetGadgetIconName).
//
// Version 6 (2.0 test 12: players 3 and 4 as Deathstroke and Joker showed question marks for every gadget, as
// player 2's Robin did before version 5): the game builds the HUD of players 3 and 4 itself (it counts them as
// primary players), so this script never built them and never gave their gadget panel the player's own icon set.
// Now any extra player whose HUD the game made, and whose character is not player 1's (by acronym), gets the
// same treatment as version 5 gives player 2: "Icons_" + his acronym on his own gadget panel, once it is ready,
// then his gadgets are sent again; the game's later SetGadgetIconName calls on that panel use his set too.
//
// Version 3 fixes the timing: each map (and each reload after a death) is detected by player 1's
// controller changing, and the 20-second wait for the selector starts when player 2's HUD exists.
[Script]
public class AO_P2Hud : Script
{
    static readonly HashSet<string> s_handled = new();
    static readonly HashSet<string> s_selectorDone = new();
    static readonly Dictionary<string, long> s_selectorDeadline = new();
    static IntPtr s_lastP1Controller;
    static long s_notBefore;
    static readonly Dictionary<string, string> s_iconSets = new(StringComparer.OrdinalIgnoreCase); // controller -> its panel's icon set ("Icons_RB")
    static readonly HashSet<string> s_iconsDone = new();
    static readonly Dictionary<string, long> s_iconDeadline = new();
    static bool s_iconReportDone;
    static int s_iconLogs;
    static readonly HashSet<string> s_iconNoted = new(); // version 6: game-made HUDs already looked at

    public override void OnTick()
    {
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 1)
        {
            return;
        }

        // A new map (or a reload after death) gives player 1 a new controller: start over, and wait
        // 3 seconds before building, as player 1's HUD is set up by the game first. (Version 2 timed
        // this from the "entered gameplay" signal, which in story mode can come after the HUD is
        // needed, and its 20-second limit could already have run out; that left player 2's gadget
        // selector off in test 8's New Game+ save.)
        var p1Controller = players[0].Actor?.Ptr ?? IntPtr.Zero;
        if (p1Controller != s_lastP1Controller)
        {
            s_lastP1Controller = p1Controller;
            s_handled.Clear();
            s_selectorDone.Clear();
            s_selectorDeadline.Clear();
            s_iconSets.Clear();
            s_iconsDone.Clear();
            s_iconDeadline.Clear();
            s_iconNoted.Clear();
            s_notBefore = Environment.TickCount64 + 3000;
        }

        if (Environment.TickCount64 < s_notBefore || IsFrontendOrLoading())
        {
            return;
        }
        if (players.Count < 2 || players[0].Actor is not RPlayerController p1)
        {
            return;
        }

        var source = p1.HudMovieNew;
        if (source is null || !source.bCommonElementsInitialised || source.GeneralMovie is null)
        {
            return; // player 1's HUD is not ready yet
        }

        for (var i = 1; i < players.Count; i++)
        {
            if (players[i].Actor is not RPlayerController controller || controller.HudMovieNew is not null)
            {
                continue;
            }

            var key = controller.GetPathName();
            if (!s_handled.Add(key))
            {
                continue; // already tried for this controller on this map
            }

            try
            {
                BuildHud(i, players[i], controller, source, p1);
            }
            catch (Exception e)
            {
                Debug.Log($"AO_P2Hud: P{i + 1}: building the HUD failed: {e.Message}");
            }
        }

        for (var i = 1; i < players.Count; i++)
        {
            if (players[i].Actor is RPlayerController controller && controller.HudMovieNew is not null)
            {
                try
                {
                    StartGadgetSelector(i, controller, p1);
                }
                catch (Exception e)
                {
                    Debug.Log($"AO_P2Hud: P{i + 1}: switching on the gadget selector failed: {e.Message}");
                    s_selectorDone.Add(controller.GetPathName());
                }
                try
                {
                    NoteOwnIconSet(i, controller, p1);
                    ApplyIconSet(i, controller);
                }
                catch (Exception e)
                {
                    Debug.Log($"AO_P2Hud: P{i + 1}: setting the gadget icons failed: {e.Message}");
                    s_iconsDone.Add(controller.GetPathName());
                }
            }
        }
    }

    // Version 6: a HUD the game made for an extra player whose character is not player 1's gets his own icon set
    static void NoteOwnIconSet(int index, RPlayerController controller, RPlayerController p1)
    {
        var key = controller.GetPathName();
        if (s_iconSets.ContainsKey(key) || s_iconsDone.Contains(key) || s_iconNoted.Contains(key))
        {
            return;
        }
        if (controller.Pawn is null || p1.Pawn is null)
        {
            return; // characters not there yet: look again later
        }
        s_iconNoted.Add(key);
        var own = CharacterDataFor(controller.Pawn)?.CharacterAcronym.ToString() ?? "";
        var first = CharacterDataFor(p1.Pawn)?.CharacterAcronym.ToString() ?? "";
        if (own.Length == 0 || first.Length == 0 || Eq(own, first))
        {
            return;
        }
        s_iconSets[key] = "Icons_" + own;
        Debug.Log($"AO_P2Hud: P{index + 1}: HUD made by the game for character '{own}' (player 1's is '{first}'): his gadget icons will be 'Icons_{own}'");
    }

    // Version 5: the player's own icon set on the player's own gadget panel, once the panel is ready and the
    // gadget list is synchronised (then GadgetsUpdated sends the gadgets again, as PostAdvance does for player 1)
    static void ApplyIconSet(int index, RPlayerController controller)
    {
        var key = controller.GetPathName();
        if (s_iconsDone.Contains(key) || !s_iconSets.TryGetValue(key, out var wanted))
        {
            return;
        }
        var p = $"AO_P2Hud: P{index + 1}";
        RHudExtensionGadgets? panel = null;
        var panels = controller.HudMovieNew?.GadgetSelects;
        for (var k = 0; panels is not null && k < panels.Count; k++)
        {
            if (panels[k] is { } candidate && candidate.RPC is { } owner && owner.Ptr == controller.Ptr)
            {
                panel = candidate;
                break;
            }
        }
        var synced = controller.GadgetSelect is not RGadgetSelectBM2 selector || selector.bIsSynced;
        if (panel is null || !panel.bReadyToCallFunctions || !synced)
        {
            if (!s_iconDeadline.TryGetValue(key, out var deadline))
            {
                s_iconDeadline[key] = Environment.TickCount64 + 30000;
            }
            else if (Environment.TickCount64 >= deadline)
            {
                Debug.Log($"{p}: gadget icons not set: panel {(panel is null ? "missing" : $"ready {panel.bReadyToCallFunctions}")}, gadget list synchronised {synced} after 30 s");
                s_iconsDone.Add(key);
            }
            return;
        }
        s_iconsDone.Add(key);
        ReportIconSets(wanted);
        panel.SetGadgetIconName(new FString(wanted));
        controller.GadgetsUpdated();
        Debug.Log($"{p}: gadget icons set to '{wanted}' on panel '{panel.ExtensionPath}', and the gadgets sent again");
    }

    // If the game names another icon set for a panel this script set up, that panel's own set is used.
    [Redirect(typeof(RHudExtensionGadgets), nameof(RHudExtensionGadgets.SetGadgetIconName))]
    public static void SetGadgetIconNameRedirect(RHudExtensionGadgets self, FString gadget_icon_name)
    {
        var name = gadget_icon_name;
        try
        {
            if (self.RPC is { } owner && s_iconSets.TryGetValue(owner.GetPathName(), out var wanted) && !Eq(gadget_icon_name.ToString() ?? "", wanted))
            {
                if (s_iconLogs++ < 5)
                {
                    Debug.Log($"AO_P2Hud: the game set a player's gadget icons to '{gadget_icon_name}'; that player's '{wanted}' is used instead");
                }
                name = new FString(wanted);
            }
        }
        catch (Exception)
        {
            // keep the game's name
        }
        self.SetGadgetIconName(name);
    }

    // Once per session: what the icon sets are, and player 2's set loaded from its file if no object has its name.
    static void ReportIconSets(string wanted)
    {
        if (s_iconReportDone)
        {
            return;
        }
        s_iconReportDone = true;
        try
        {
            var names = new[] { "Icons_BM", wanted }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var objects = ObjectsNamed(names);
            Debug.Log($"AO_P2Hud: icon sets in memory: {string.Join("; ", names.Select(n => $"{n}: {(objects[n].Count == 0 ? "none" : string.Join(", ", objects[n]))}"))}");
            var files = IconFiles();
            Debug.Log($"AO_P2Hud: files named like 'Icons_' ({files.Count}): {string.Join(", ", files.Take(30))}");
            if (objects[wanted].Count == 0)
            {
                var file = files.FirstOrDefault(f => Eq(System.IO.Path.GetFileName(f), wanted + "_SF.upk"))
                    ?? files.FirstOrDefault(f => Eq(System.IO.Path.GetFileName(f), wanted + ".upk"));
                if (file is null)
                {
                    Debug.Log($"AO_P2Hud: no package file for '{wanted}'; nothing loaded");
                    return;
                }
                Debug.Log($"AO_P2Hud: loading {file} ...");
                var started = Environment.TickCount64;
                var package = Game.LoadPackage(file);
                var after = ObjectsNamed(new[] { wanted });
                Debug.Log($"AO_P2Hud: loaded {file} in {Environment.TickCount64 - started} ms ({(package is null ? "no package returned" : package.GetPathName())}); objects named {wanted} now: {(after[wanted].Count == 0 ? "none" : string.Join(", ", after[wanted]))}");
            }
        }
        catch (Exception e)
        {
            Debug.Log($"AO_P2Hud: icon set report failed: {e.Message}");
        }
    }

    // Objects in the game's object list whose own name is one of the given names (name at +28, class at +36).
    static unsafe Dictionary<string, List<string>> ObjectsNamed(string[] names)
    {
        const int GObjectsOffset = 0x14B1ACC;
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var byIndex = new Dictionary<int, string>();
        foreach (var name in names)
        {
            result[name] = new List<string>();
            byIndex[new FName(name).Index] = name;
        }
        var objectsArray = (int*)MemUtil.GetPointer(GObjectsOffset);
        var objectData = (int*)objectsArray[0];
        var objectCount = objectsArray[1];
        for (var i = 0; i < objectCount; i++)
        {
            var obj = objectData[i];
            if (obj == 0 || *(int*)(obj + 32) != 0 || !byIndex.TryGetValue(*(int*)(obj + 28), out var name) || result[name].Count >= 10)
            {
                continue;
            }
            var value = obj;
            var wrapped = MarshalUtil.ToManaged<GameObject>(&value);
            result[name].Add(wrapped is null ? $"0x{obj:X8}" : $"{wrapped.GetPathName()} ({wrapped.Class?.Name})");
        }
        return result;
    }

    // Files whose name contains "Icons_" under SinglePlayer\DLC and SinglePlayer\BMGame\Localization.
    static List<string> IconFiles()
    {
        var files = new List<string>();
        var exe = Environment.ProcessPath ?? "";
        var singlePlayer = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", ".."));
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var folder in new[] { System.IO.Path.Combine(singlePlayer, "DLC"), System.IO.Path.Combine(singlePlayer, "BMGame", "Localization") })
        {
            if (Directory.Exists(folder))
            {
                files.AddRange(Directory.EnumerateFiles(folder, "*Icons_*", options).Take(50));
            }
        }
        return files;
    }

    static bool IsFrontendOrLoading()
    {
        try
        {
            return Game.GetGameInfo().IsFrontend();
        }
        catch (Exception)
        {
            return true; // no game info right now (between maps)
        }
    }

    // Moves an extra player's gadget selector out of GSS_UnInitialised once the game has
    // synchronised it with that player's HUD, as the game does by itself for player 1
    static void StartGadgetSelector(int index, RPlayerController controller, RPlayerController p1)
    {
        var key = controller.GetPathName();
        if (s_selectorDone.Contains(key))
        {
            return;
        }
        var p = $"AO_P2Hud: P{index + 1}";

        if (controller.GadgetSelect is not RGadgetSelectBM2 selector)
        {
            Debug.Log($"{p}: no RGadgetSelectBM2 gadget selector - gadget switching left as it is");
            s_selectorDone.Add(key);
            return;
        }
        if (selector.CurrentState != RGadgetSelectBM2.EGadgetSelectState.GSS_UnInitialised)
        {
            s_selectorDone.Add(key); // already running (the game did it, or we did)
            return;
        }

        var ready = selector.bIsSynced
            && p1.GadgetSelect is RGadgetSelectBM2 p1Selector
            && p1Selector.CurrentState != RGadgetSelectBM2.EGadgetSelectState.GSS_UnInitialised;
        if (!ready)
        {
            // Give the game 20 seconds from when this player's HUD exists to synchronise the selector
            if (!s_selectorDeadline.TryGetValue(key, out var deadline))
            {
                deadline = Environment.TickCount64 + 20000;
                s_selectorDeadline[key] = deadline;
            }
            if (Environment.TickCount64 >= deadline)
            {
                Debug.Log($"{p}: gadget selector never got synchronised with the HUD - gadget switching not switched on");
                s_selectorDone.Add(key);
            }
            return; // wait for the game to synchronise it
        }

        selector.ChangeState(RGadgetSelectBM2.EGadgetSelectState.GSS_Closed);
        s_selectorDone.Add(key);
        Debug.Log($"{p}: gadget selector switched on (state now {selector.CurrentState}); the D-pad changes gadgets");
    }

    static void BuildHud(int index, LocalPlayer localPlayer, RPlayerController controller, RGFxMovieHudExtendable source, RPlayerController p1)
    {
        var p = $"AO_P2Hud: P{index + 1}";
        Debug.Log($"{p}: building a HUD like player 1's ({source.MovieInfo?.GetPathName()})...");

        // Whose panels: player 2's own character, when it is not player 1's
        RAddContentPlayerCharacter? p1Data = null;
        RAddContentPlayerCharacter? p2Data = null;
        var p1Acronym = "";
        var p2Acronym = "";
        try
        {
            p1Data = CharacterDataFor(p1.Pawn);
            p2Data = CharacterDataFor(controller.Pawn);
            p1Acronym = p1Data?.CharacterAcronym.ToString() ?? "";
            p2Acronym = p2Data?.CharacterAcronym.ToString() ?? "";
            Debug.Log($"{p}: player 1's character data {PathOf(p1Data)} (acronym '{p1Acronym}', gadget panel {PathOf(p1Data?.GadgetsHUD)}, target panel {PathOf(p1Data?.TargetsHUD)}); "
                + $"this player's {PathOf(p2Data)} (acronym '{p2Acronym}', gadget panel {PathOf(p2Data?.GadgetsHUD)}, target panel {PathOf(p2Data?.TargetsHUD)})");
        }
        catch (Exception e)
        {
            Debug.Log($"{p}: characters not readable ({e.Message}); player 1's panels are used");
        }
        var own = p2Acronym.Length > 0 && p1Acronym.Length > 0 && !Eq(p1Acronym, p2Acronym);

        // The HUD movie itself
        var hud = new RGFxMovieHudExtendable(controller) { MovieInfo = source.MovieInfo };
        var started = hud.Start(false);
        hud.Init(localPlayer);
        hud.Advance(0f);
        hud.SetFocus(false, false);
        controller.HudMovieNew = hud;
        controller.HudMovieSide = 0;
        Debug.Log($"{p}: movie {hud.GetPathName()} started={started}");

        // This player's character acronym in the HUD (the game's CreateBaseHud does this for player 1)
        if (own)
        {
            try
            {
                var hudAcronyms = hud.CharacterAcronyms;
                if (hudAcronyms.Count > 0)
                {
                    var before = hudAcronyms[0].ToString();
                    hudAcronyms[0] = new FString(p2Acronym);
                    Debug.Log($"{p}: HUD acronym '{before}' -> '{p2Acronym}'");
                }
            }
            catch (Exception e)
            {
                Debug.Log($"{p}: HUD acronym not set: {e.Message}");
            }
        }

        // Its parts, with the same names and files as player 1's
        var general = source.GeneralMovie;
        if (general is not null)
        {
            var ok = new RHudExtensionGeneral(controller).Init(controller, general.ExtensionName, general.ExtensionPath);
            Debug.Log($"{p}: general '{general.ExtensionPath}' -> {ok}");
        }
        foreach (var e in source.HealthBars)
        {
            var ok = new RHudExtensionHealth(controller) { PlayerSideIndex = 0 }.Init(controller, e.ExtensionName, e.ExtensionPath);
            Debug.Log($"{p}: health bar '{e.ExtensionPath}' -> {ok}");
        }
        foreach (var e in source.GadgetSelects)
        {
            var ok = false;
            var path = own ? PathFor(e.ExtensionPath.ToString() ?? "", p1Data!.GadgetsHUD, p2Data!.GadgetsHUD, p1Acronym, p2Acronym) : null;
            if (path is not null && !Eq(path, e.ExtensionPath.ToString() ?? ""))
            {
                ok = new RHudExtensionGadgets(controller) { PlayerSideIndex = 0 }.Init(controller, e.ExtensionName, new FString(path));
                Debug.Log($"{p}: gadget select, this player's own '{path}' -> {ok} (gadget selects now {hud.GadgetSelects.Count})");
                if (ok)
                {
                    s_iconSets[controller.GetPathName()] = "Icons_" + p2Acronym; // version 5: set once the panel is ready
                }
            }
            if (!ok)
            {
                ok = new RHudExtensionGadgets(controller) { PlayerSideIndex = 0 }.Init(controller, e.ExtensionName, e.ExtensionPath);
                Debug.Log($"{p}: gadget select '{e.ExtensionPath}' -> {ok}");
            }
        }
        foreach (var e in source.HudTargets)
        {
            var ok = false;
            var path = own ? PathFor(e.ExtensionPath.ToString() ?? "", p1Data!.TargetsHUD, p2Data!.TargetsHUD, p1Acronym, p2Acronym) : null;
            if (path is not null && !Eq(path, e.ExtensionPath.ToString() ?? ""))
            {
                ok = new RHudExtensionTargets(controller) { PlayerSideIndex = 0 }.Init(controller, e.ExtensionName, new FString(path));
                Debug.Log($"{p}: targets, this player's own '{path}' -> {ok} (targets now {hud.HudTargets.Count})");
            }
            if (!ok)
            {
                ok = new RHudExtensionTargets(controller) { PlayerSideIndex = 0 }.Init(controller, e.ExtensionName, e.ExtensionPath);
                Debug.Log($"{p}: targets '{e.ExtensionPath}' -> {ok}");
            }
        }

        // Stop the game trying to set the parts up again for this HUD
        hud.bCommonElementsInitialised = true;

        var acronyms = string.Join(", ", hud.CharacterAcronyms.Select(a => $"'{a}'"));
        Debug.Log(
            $"{p}: HUD built: health bars {hud.HealthBars.Count}, gadget selects {hud.GadgetSelects.Count}, "
                + $"targets {hud.HudTargets.Count}, general {(hud.GeneralMovie is null ? "none" : "yes")}, acronyms [{acronyms}]"
        );
    }

    // The character data of the slot whose character class is the pawn's (as the game's GetPlayerConfig picks it)
    static RAddContentPlayerCharacter? CharacterDataFor(Pawn? pawn)
    {
        if (pawn?.Class is not { } cls)
        {
            return null;
        }
        var slots = Game.GetGameRI().PlayerCharacters;
        for (var i = 0; i < slots.Count; i++)
        {
            var data = slots[i].CharacterData;
            if (data?.PlayerClass is { } playerClass && playerClass.Ptr == cls.Ptr)
            {
                return data;
            }
        }
        return null;
    }

    // Player 2's panel path: written the way player 1's panel path relates to player 1's character data
    // (full path, package name or object name), else player 1's path with its acronym ending swapped.
    static string? PathFor(string p1Path, BmSDK.GFxUI.SwfMovie? p1Movie, BmSDK.GFxUI.SwfMovie? p2Movie, string p1Acronym, string p2Acronym)
    {
        if (p1Movie is not null && p2Movie is not null)
        {
            if (Eq(p1Path, p1Movie.GetPathName()))
            {
                return p2Movie.GetPathName();
            }
            if (Eq(p1Path, Outermost(p1Movie)))
            {
                return Outermost(p2Movie);
            }
            if (Eq(p1Path, p1Movie.Name.ToString()))
            {
                return p2Movie.Name.ToString();
            }
        }
        if (p1Path.EndsWith(p1Acronym, StringComparison.OrdinalIgnoreCase))
        {
            return p1Path[..^p1Acronym.Length] + p2Acronym;
        }
        return null;
    }

    static string Outermost(GameObject obj)
    {
        var current = obj;
        for (var depth = 0; depth < 16 && current.Outer is { } outer; depth++)
        {
            current = outer;
        }
        return current.Name.ToString();
    }

    static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static string PathOf(GameObject? obj)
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
}
