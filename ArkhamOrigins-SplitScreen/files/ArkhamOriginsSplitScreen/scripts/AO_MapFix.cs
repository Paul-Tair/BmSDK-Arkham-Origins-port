using System.Runtime.InteropServices;
using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - map with two players (test 21).
//
// Why the map (and the Batwing fast travel, which is chosen on the map) never opened with two
// players, from the script code AO_MenuProbe dumped in test 20:
//   - RGameRI.IsMultiplayer() is "WorldInfo.NetMode != NM_Standalone || PRIArray.Length > 1".
//     With a second local player there are two player replication infos, so it answers true
//     although the game is not online;
//   - RPlayerController.OpenLevelUpOrMap(), right after its first checks, does: if the game is
//     multiplayer, then (a) a split-screen player that is not the primary one hands the call to
//     player 1's controller, (b) in Challenge modes 1 and 3 it may open the predator challenge
//     screen, and (c) it returns - the map is never opened.
//
// This script makes IsMultiplayer() answer false only while player 1's OpenLevelUpOrMap() is
// running and only when the game is not online (NetMode standalone), so the map opens as in
// single player. Nothing else that asks IsMultiplayer() is changed. Player 2 pressing the map
// button keeps the game's own behaviour: the call is handed to player 1's controller, which then
// opens player 1's map.
//
// F5 switches the fix off and on (on at start). The script logs each map call and whether the
// answer was changed.
//
// Version 2 (test 23: after travelling to the Batcave both players were there and player 1 could
// use the map, but pressing A at the Batwing opened nothing for either player; the log showed no
// map call at all when A was pressed):
//   - the Kismet action that allows the Batwing (MSeqAct_CanUseBatwing, native code at
//     BatmanOrigins.exe+0x922210) sets RPlayerController.bBatwingUsageEnabled (+0x600, bit 0x400)
//     only on the game's own controller (RGameInfo.CachedPC, +0x470), which can be player 2's.
//     Every 0.25 s this script copies that flag from the game's own controller to player 1's
//     (player 1 is the one who travels) and logs which player the game counts as its own;
//   - IsMultiplayer() now also answers false while player 1's TriggerInteractableItem or
//     TryToTriggerInteractableItem runs (what the use button does near an interactive object), in
//     case the Batwing goes through them; both are logged for both players with the object, the
//     answer and both players' Batwing flags, so the next log shows the path even if this is not
//     the cause.
//
// Version 3 (test 24, in the Batcave: pressing A at the Batwing ran player 1's
// TriggerInteractableItem, which answered True, both players had the Batwing flag, and still nothing
// opened; no IsMultiplayer() question and no map call were logged during the press. From
// AO_ScriptDump.txt: with the controller's role as authority, TriggerInteractableItem calls the
// object's own Interact(PC); TryToTriggerInteractableItem is only for network clients):
//   - the log now names the object being used (InteractableItemActor, with its class) and logs
//     RInteractableItem.Interact, EnterInGameMenu and MLevelTransitionBatwingBase.TravelToDestinationId
//     calls, so a run in single player (where the Batwing works) and one with two players can be
//     compared step by step;
//   - for 5 s after a use-button press every IsMultiplayer() question is logged (the Batwing's
//     Kismet may run a moment later, outside the press itself), and for 3 s after player 1's press
//     it answers false with two local players (offline only).
//
// Version 4 (test 25: with one player the press on the Batwing (RInteractableItem_2) was followed
// by two IsMultiplayer() questions and TravelToDestinationId(7), and the game flew to the city.
// With two players the same press was followed by 40 or more IsMultiplayer() questions within
// 0.1 s, all answered false, and no TravelToDestinationId; no map or menu call in either run):
//   - who asks: for each logged call (IsMultiplayer, Interact, TravelToDestinationId, the map and
//     menu calls) the log now gives the chain of UnrealScript functions that led to it. It is read
//     from the game's own script call records (FFrame: function, object, previous record), which
//     sit on the game thread's stack: the stack above this script's code is searched for the record
//     of the call being redirected, then the "previous" links are followed. Only memory inside the
//     thread's stack and objects in the game's object list are read; nothing is changed;
//   - IsMultiplayer() questions are no longer logged one by one. For 5 s after a use-button press,
//     and for 5 s once per map 20 s after it starts (no button pressed, for comparison), the
//     questions are counted by caller chain and one summary is logged at the end;
//   - the Batwing destinations of the current map (RGameInfo.BatwingLevelTransitionInfo: id and
//     name) are logged once per map, with the Batwing transition nearest to player 1;
//   - experimental, F3, two players, Batcave only: player 1's RPlayerController.TriggerBatwing with
//     the destination last chosen from the Batcave this session (7, the one test 25 used, if none
//     yet). From the game's code, TriggerBatwing finds the nearest Batwing transition and calls its
//     TravelToDestinationId - most likely what the destination screen runs (the call chain logged
//     for TravelToDestinationId will show). A way out of the Batcave with both players until the
//     Batwing's own screen works; nothing happens anywhere else.
//
// Version 5 (test 26: in the Batcave, with one or two players, player 1's press ran the Batwing's
// "used" event, SeqCond_CompareBool_14 and RSeqAct_OpenBackScreen_0 - the level-script action that
// opens the destination screen - and only with one player did the screen appear; its choice then
// called TriggerBatwing from MGFxWidgetMapSystem.OnFadeCompleted_Callback, the same screen the
// open-world map uses. The IsMultiplayer() questions after the press all came from
// RPlayerController.UpdateHealthBar, about 290 a second per player, two players or one, and F3
// took both players to the city):
//   - RPlayerController.OpenBackScreen and CloseBackScreen are logged with their arguments, the player
//     and the script functions that called them; if the game opens the back screen on player 2's
//     controller while two players are in, the call is handed to player 1's controller instead (the
//     back screen is player 1's, as the map is). F5 switches this off with the rest;
//   - once per map, whether each player has a back-screen movie (RPlayerController.BatComMovie);
//   - the 3 s of "single player" answers after player 1's press are gone (they only changed the
//     health bar's questions), and so are the IsMultiplayer() summaries; IsMultiplayer() is now
//     changed only during player 1's map call, as in version 1;
//   - call chains name the players even for objects created since the last object list.
//
// Version 6 (test 27: OpenBackScreen and CloseBackScreen were never called, with one player or two.
// From AO_ScriptDump.txt, the level-script action RSeqAct_OpenBackScreen does not use them: for each
// player controller that is the primary local player (player 1) and has no back-screen movie
// (RPlayerController.BatComMovie) it creates an MGFxMovieControllerBackScreen, calls its Init with the
// player, then OpenScreen("Map", MScreenParametersMap with bForceOpenWorld from the action) - the same
// steps as the map button (OpenLevelUpOrMap), which works with two players. The action ran with two
// players and nothing appeared; why is not visible in the logs so far):
//   - every step of the back screen and of its map screen is logged, with the player it belongs to,
//     whether the movie is open and which screen it shows: MGFxMovieControllerBackScreen Init,
//     OpenScreen, LoadNewScreen, OpenScreenState, OnClose and its first widgets;
//     MGFxMovieControllerMultiScreen StartScreenTransition, NewScreenLoadComplete and CloseScreen;
//     MGFxMovieControllerMap Init, SetStartupMode, PostWidgetInit, LoadComplete, IntroComplete,
//     CloseParentScreen, OnClose and its first widgets; RGFxMovie.PreLoadAssetsAndInit for the back
//     screen's screens (a screen loads its assets through the game's object streaming before its Init).
//     Init, OpenScreen, OnClose and the closes are logged with the script functions that called them;
//   - at each use-button press that the game accepts: for each player, whether the game counts it as
//     the primary local player and whether it has a back-screen movie; then, for 12 s, every change in
//     both players' back screens and in the game's pause;
//   - fallback, two players, Batcave only: 0.75 s after player 1's press, if the Batwing's own
//     level-script action (BatcaveHQ_A1 ... RSeqAct_OpenBackScreen_0) has run but no back screen was
//     even started for player 1, this script does the action's steps for player 1 itself (new back
//     screen, Init, OpenScreen("Map") showing the open world). If the game did start a back screen,
//     nothing is done and the log shows how far it got. F5 switches the fallback off with the rest;
//     F3 is unchanged.
//
// Version 7 (test 28: the fallback ran 0.75 s after player 1's press, the destination screen opened
// and the Batwing flew both players to the chosen place; with one player the game's own path ran.
// The reason, from the action's script code: its loop over the player controllers leaves after the
// first controller, which with two players is player 2's - not the primary player - so it never
// reaches player 1. The frame rate with two players was 14 to 44 fps, against 106 to 141 in test 27):
//   - the screen logging of version 6 and the version 5 OpenBackScreen/CloseBackScreen redirects are
//     removed (their question is answered, and fewer redirects leave less to suspect for the frame rate);
//   - the fallback is now the fix: after player 1's accepted press in the Batcave with two players
//     (offline), the action's run count is checked every frame for up to 2 s, and as soon as the
//     action has run, player 1's destination screen is opened as the action would (no fixed delay).
//
// Version 8 (detective mode: vantage points are not highlighted for either player with two players,
// and many single-player features ask RGameRI.IsMultiplayer(), which says yes with two local players):
// logging only. For 3 s after a player turns detective mode on (3 times per session), every 4th
// IsMultiplayer() call records which script functions asked; at the end of the window each different
// chain is logged once with its count. The answers are not changed.
[Script]
public class AO_MapFix : Script
{
    static bool s_enabled = true;
    static int s_primaryMapCalls; // > 0 while player 1's OpenLevelUpOrMap (or, version 2, use-button call) runs
    static long s_nextFlagCheck;
    static IntPtr s_lastCachedPC;
    static bool s_flagErrorLogged;
    static int s_logs;
    const int LogLimit = 300;

    const int TableDelayMs = 5000;

    // Version 4: per-map state
    static IntPtr s_mapWorld;
    static long s_mapStart;
    static bool s_tableLogged;
    static int s_lastDestination = -1;
    const int DefaultDestination = 7; // the one the game used from the Batcave in test 25
    const int GameBatwingTable = 944; // RGameInfo.BatwingLevelTransitionInfo (TArray, 52 bytes each)

    public override void Main()
    {
        Debug.Log("AO_MapFix v8: loaded (map and Batwing with two players: IsMultiplayer() answers false during player 1's map call; Batwing flag copied to player 1; the Batcave Batwing's destination screen opened for player 1; who asks IsMultiplayer() for 3 s after detective mode turns on is logged; F5 = on/off, on at start; F3 = Batwing launch from the Batcave with two players)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.F5)
        {
            s_enabled = !s_enabled;
            Debug.Log($"AO_MapFix: map fix switched {(s_enabled ? "ON" : "OFF")} (F5)");
            return;
        }
        if (key == Keys.F3)
        {
            try
            {
                LaunchBatwing();
            }
            catch (Exception e)
            {
                Debug.Log($"AO_MapFix: F3 Batwing launch failed: {e.Message}");
            }
        }
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_MapFix: {text}");
    }

    static int PlayerNumber(RPlayerController self)
    {
        try
        {
            var players = Game.GetEngine().GamePlayers;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i].Actor is not null && players[i].Actor.Ptr == self.Ptr)
                {
                    return i + 1;
                }
            }
        }
        catch (Exception)
        {
            // fall through
        }
        return 0;
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.OpenLevelUpOrMap))]
    public static void OpenLevelUpOrMapRedirect(RPlayerController self)
    {
        var player = PlayerNumber(self);
        var players = PlayerCount();
        var fix = s_enabled && player == 1 && players > 1;
        Log($"OpenLevelUpOrMap called for {(player > 0 ? $"P{player}" : "a controller that is not a player")}{(fix ? " (fix on for this call)" : "")}; called by {CallChain.Describe(self.Ptr, "OpenLevelUpOrMap")}");
        if (fix)
        {
            s_primaryMapCalls++;
        }
        try
        {
            self.OpenLevelUpOrMap();
        }
        finally
        {
            if (fix)
            {
                s_primaryMapCalls--;
            }
        }
    }

    // ---------------------------------------------------------------- per frame: summaries, Batwing flag, per-map logs

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (s_fallbackUntil != 0)
        {
            try
            {
                CheckFallback(now);
            }
            catch (Exception e)
            {
                s_fallbackUntil = 0;
                Log($"Batwing destination-screen check failed: {e.Message}");
            }
        }
        if (now < s_nextFlagCheck)
        {
            return;
        }
        s_nextFlagCheck = now + 250;
        try
        {
            WatchDetectiveMode(now);
        }
        catch (Exception e)
        {
            Log($"detective-mode watch failed: {e.Message}");
        }
        try
        {
            if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_lastCachedPC = IntPtr.Zero;
                s_mapWorld = IntPtr.Zero;
                return;
            }
            var world = Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero;
            if (world != s_mapWorld)
            {
                s_mapWorld = world;
                s_mapStart = now;
                s_tableLogged = false;
            }
            var players = Game.GetEngine().GamePlayers;
            if (!s_tableLogged && now - s_mapStart >= TableDelayMs)
            {
                s_tableLogged = true;
                LogBatwingTable(gi);
                LogBackScreenMovies();
            }
            if (players.Count < 2 || players[0].Actor is not RPlayerController p1)
            {
                return;
            }
            var cached = gi.CachedPC;
            var cachedPtr = cached?.Ptr ?? IntPtr.Zero;
            if (cachedPtr != s_lastCachedPC)
            {
                s_lastCachedPC = cachedPtr;
                Log($"the game's own controller (RGameInfo.CachedPC) is now {Who(cachedPtr)}");
            }
            if (!s_enabled || cached is null || cachedPtr == p1.Ptr)
            {
                return;
            }
            var wanted = cached.bBatwingUsageEnabled;
            if (p1.bBatwingUsageEnabled != wanted)
            {
                p1.bBatwingUsageEnabled = wanted;
                Log($"Batwing use {(wanted ? "allowed" : "not allowed")} by the game for {Who(cachedPtr)}: copied to P1");
            }
        }
        catch (Exception e)
        {
            if (!s_flagErrorLogged)
            {
                s_flagErrorLogged = true;
                Log($"per-frame check failed: {e.Message}");
            }
        }
    }

    static string Who(IntPtr controller)
    {
        if (controller == IntPtr.Zero)
        {
            return "none";
        }
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Actor is not null && players[i].Actor.Ptr == controller)
            {
                return $"P{i + 1}";
            }
        }
        return "a controller that is not a player";
    }

    static string Flags()
    {
        var players = Game.GetEngine().GamePlayers;
        var text = "";
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Actor is RPlayerController controller)
            {
                text += $"{(text.Length > 0 ? ", " : "")}P{i + 1} Batwing flag {(controller.bBatwingUsageEnabled ? "on" : "off")}";
            }
        }
        return text;
    }

    static string Describe(GameObject? item)
    {
        if (item is null)
        {
            return "no object";
        }
        try
        {
            return item.GetPathName();
        }
        catch (Exception)
        {
            return "an object";
        }
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.TryToTriggerInteractableItem))]
    public static void TryToTriggerRedirect(RPlayerController self, Actor Item)
    {
        var player = PlayerNumber(self);
        var fix = s_enabled && player == 1 && PlayerCount() > 1;
        try
        {
            Log($"TryToTriggerInteractableItem for {(player > 0 ? $"P{player}" : "a controller that is not a player")}: {Describe(Item)}; {Flags()}{(fix ? " (fix on for this call)" : "")}");
        }
        catch (Exception)
        {
        }
        if (fix)
        {
            s_primaryMapCalls++;
        }
        try
        {
            self.TryToTriggerInteractableItem(Item);
        }
        finally
        {
            if (fix)
            {
                s_primaryMapCalls--;
            }
        }
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.TriggerInteractableItem))]
    public static bool TriggerRedirect(RPlayerController self)
    {
        var player = PlayerNumber(self);
        var fix = s_enabled && player == 1 && PlayerCount() > 1;
        if (fix)
        {
            s_primaryMapCalls++;
        }
        bool result;
        try
        {
            result = self.TriggerInteractableItem();
        }
        finally
        {
            if (fix)
            {
                s_primaryMapCalls--;
            }
        }
        try
        {
            Actor? item = null;
            try
            {
                item = self.InteractableItemActor;
            }
            catch (Exception)
            {
            }
            if (result)
            {
                Log($"TriggerInteractableItem for {(player > 0 ? $"P{player}" : "a controller that is not a player")} answered True; object {Describe(item)} (class {ClassOf(item)}); {Flags()}");
                if (fix)
                {
                    ArmFallback();
                }
            }
            else if (item is not null)
            {
                Log($"TriggerInteractableItem for {(player > 0 ? $"P{player}" : "a controller that is not a player")} answered False; object {Describe(item)} (class {ClassOf(item)}); {Flags()}");
            }
        }
        catch (Exception)
        {
        }
        return result;
    }

    static string ClassOf(GameObject? obj)
    {
        if (obj is null)
        {
            return "none";
        }
        try
        {
            return obj.Class.GetPathName();
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    // Version 3: the object's own Interact (RInteractableItem), logged (version 4: with its callers)
    [Redirect(typeof(RInteractableItem), nameof(RInteractableItem.Interact))]
    public static void InteractRedirect(RInteractableItem self, RPlayerController PC)
    {
        try
        {
            Log($"Interact on {Describe(self)} (class {ClassOf(self)}) by {(PC is null ? "no controller" : Who(PC.Ptr))}; called by {CallChain.Describe(self.Ptr, "Interact")}");
        }
        catch (Exception)
        {
        }
        self.Interact(PC);
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.EnterInGameMenu))]
    public static void EnterInGameMenuRedirect(RPlayerController self)
    {
        try
        {
            Log($"EnterInGameMenu called for {Who(self.Ptr)}; called by {CallChain.Describe(self.Ptr, "EnterInGameMenu")}");
        }
        catch (Exception)
        {
        }
        self.EnterInGameMenu();
    }

    [Redirect(typeof(MLevelTransitionBatwingBase), nameof(MLevelTransitionBatwingBase.TravelToDestinationId))]
    public static void TravelToDestinationIdRedirect(MLevelTransitionBatwingBase self, int DestinationTransitionId)
    {
        try
        {
            var where = Describe(self);
            if (where.IndexOf("BatCave", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                s_lastDestination = DestinationTransitionId; // F3 reuses the last destination chosen from the Batcave
            }
            Log($"Batwing TravelToDestinationId({DestinationTransitionId}) on {where}; called by {CallChain.Describe(self.Ptr, "TravelToDestinationId")}");
        }
        catch (Exception)
        {
        }
        self.TravelToDestinationId(DestinationTransitionId);
    }

    static int PlayerCount()
    {
        try
        {
            return Game.GetEngine().GamePlayers.Count;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    static bool Standalone()
    {
        try
        {
            return Game.GetWorldInfo().NetMode == WorldInfo.ENetMode.NM_Standalone;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Asked about 290 times a second per player (RPlayerController.UpdateHealthBar), so kept short
    [Redirect(typeof(RGameRI), nameof(RGameRI.IsMultiplayer))]
    public static bool IsMultiplayerRedirect(RGameRI self)
    {
        var answer = self.IsMultiplayer();
        if (s_askersUntil != 0)
        {
            RecordAsker(self);
        }
        if (!answer || s_primaryMapCalls <= 0 || !s_enabled || !Standalone())
        {
            return answer;
        }
        Log("IsMultiplayer() answered false for player 1's map or use-button call (the game is not online)");
        return false;
    }

    // ---------------------------------------------------------------- version 8: who asks IsMultiplayer() in detective mode

    const int AskerWindowMs = 3000;
    const int AskerWindows = 3;
    static long s_askersUntil;
    static int s_askerWindows;
    static int s_askerCalls;
    static readonly Dictionary<string, int> s_askers = new();
    static bool s_anyXray;

    static void WatchDetectiveMode(long now)
    {
        var players = Game.GetEngine().GamePlayers;
        var anyXray = false;
        for (var i = 0; i < players.Count; i++)
        {
            anyXray |= players[i].IsXrayEnabled;
        }
        if (anyXray && !s_anyXray && s_askersUntil == 0 && s_askerWindows < AskerWindows && players.Count > 1)
        {
            s_askerWindows++;
            s_askerCalls = 0;
            s_askers.Clear();
            s_askersUntil = now + AskerWindowMs;
        }
        s_anyXray = anyXray;
        if (s_askersUntil != 0 && now >= s_askersUntil)
        {
            s_askersUntil = 0;
            Log($"detective mode window {s_askerWindows}: {s_askerCalls} IsMultiplayer() calls in 3 s, every 4th traced; {s_askers.Count} different callers:");
            foreach (var (chain, count) in s_askers.OrderByDescending(pair => pair.Value).Take(15))
            {
                Log($"  {count}x {chain}");
            }
            s_askers.Clear();
        }
    }

    static void RecordAsker(RGameRI self)
    {
        if (Environment.TickCount64 >= s_askersUntil || ++s_askerCalls % 4 != 0)
        {
            return;
        }
        try
        {
            var chain = CallChain.Describe(self.Ptr, "IsMultiplayer");
            s_askers[chain] = s_askers.TryGetValue(chain, out var count) ? count + 1 : 1;
        }
        catch (Exception)
        {
        }
    }

    // ---------------------------------------------------------------- version 5: which players have a back-screen movie (logged once per map)

    static string BackScreenMovies()
    {
        var players = Game.GetEngine().GamePlayers;
        var text = "";
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Actor is RPlayerController controller)
            {
                text += $"{(text.Length > 0 ? ", " : "")}P{i + 1} back-screen movie {(controller.BatComMovie is null ? "none" : "yes")}";
            }
        }
        return text.Length > 0 ? text : "no players";
    }

    static void LogBackScreenMovies()
    {
        try
        {
            Log($"back-screen movies (RPlayerController.BatComMovie) in this map: {BackScreenMovies()}");
        }
        catch (Exception e)
        {
            Log($"reading the back-screen movies failed: {e.Message}");
        }
    }

    // ---------------------------------------------------------------- version 7: the Batcave Batwing's destination screen with two players

    // The level-script action the Batcave's Batwing runs (RSeqAct_OpenBackScreen_0). From its script
    // code: it goes through the game's player controllers but stops after the first one, and opens the
    // screen only if that one is the primary player. With two players the first controller in the
    // game's list is player 2's, so nothing opens. This script then does the action's own steps for
    // player 1 (test 28: the screen opened and the Batwing flew both players to the chosen place).
    const string BatwingActionPath = "BatcaveHQ_A1.TheWorld.PersistentLevel.Main_Sequence.RSeqAct_OpenBackScreen_0";
    const int SequenceOpActivateCount = 192;
    const int FallbackWindowMs = 2000;
    static long s_fallbackUntil;    // 0 = not waiting for the action
    static IntPtr s_fallbackAction;
    static IntPtr s_fallbackWorld;
    static int s_fallbackActionCount;

    // At player 1's accepted use-button press with two players: if this is the Batcave's Batwing
    // (its level-script action exists), wait up to 2 s for that action to run
    static void ArmFallback()
    {
        s_fallbackUntil = 0;
        if (!Standalone())
        {
            return;
        }
        var action = FindBatwingAction();
        if (action == IntPtr.Zero)
        {
            return; // not the Batcave (or its level script is not loaded)
        }
        s_fallbackAction = action;
        s_fallbackWorld = Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero;
        s_fallbackActionCount = ActivateCount(action);
        s_fallbackUntil = Environment.TickCount64 + FallbackWindowMs;
    }

    // Looked up by its full name (no stored pointer kept beyond the 2 s wait, in the same map)
    static IntPtr FindBatwingAction()
    {
        try
        {
            return GameObject.StaticFindObjectChecked<GameObject>(null, null, BatwingActionPath, false).Ptr;
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
    }

    static unsafe int ActivateCount(IntPtr op) => *(int*)((byte*)op + SequenceOpActivateCount);

    // Every frame while waiting (a few integer reads), so the screen opens one frame after the action
    static void CheckFallback(long now)
    {
        if (now > s_fallbackUntil)
        {
            s_fallbackUntil = 0;
            Log("the Batwing's level-script action did not run within 2 s of player 1's press (the game did not ask for the destination screen); nothing done");
            return;
        }
        if ((Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero) != s_fallbackWorld)
        {
            s_fallbackUntil = 0; // the map changed
            return;
        }
        if (ActivateCount(s_fallbackAction) == s_fallbackActionCount)
        {
            return; // not run yet
        }
        s_fallbackUntil = 0;
        var players = Game.GetEngine().GamePlayers;
        if (!s_enabled || players.Count < 2 || players[0].Actor is not RPlayerController p1)
        {
            return;
        }
        if (p1.BatComMovie is not null)
        {
            Log("the Batwing's level-script action ran and player 1 already has a back screen; nothing done");
            return;
        }
        Log("the Batwing's level-script action ran (it only looks at the game's first player controller, player 2's): opening player 1's destination screen");
        OpenDestinationScreen(p1);
    }

    // The action's own steps for the map screen (RSeqAct_OpenBackScreen.Activated, _TheScreen 1;
    // Force_OpenWorld taken as true, which test 28 confirmed: the open-world map with the destinations)
    static void OpenDestinationScreen(RPlayerController p1)
    {
        try
        {
            if (p1.Player is not LocalPlayer local)
            {
                Log("destination screen: player 1 has no local player; nothing done");
                return;
            }
            var movie = GameObject.ConstructObject<MGFxMovieControllerBackScreen>();
            p1.BatComMovie = movie;
            p1.TapeSubtitlesToMovie = movie;
            movie.Init(local);
            var screenParams = GameObject.ConstructObject<MScreenParametersMap>();
            screenParams.bForceOpenWorld = true;
            using var screenName = new FString("Map");
            movie.OpenScreen(screenName, screenParams, false);
            Log($"destination screen opened for player 1 (movie open {movie.bMovieIsOpen})");
        }
        catch (Exception e)
        {
            Log($"opening player 1's destination screen failed: {e.Message}");
        }
    }

    // ---------------------------------------------------------------- version 4: Batwing destinations and the F3 test

    static unsafe void LogBatwingTable(RGameInfo gi)
    {
        try
        {
            var p = (byte*)gi.Ptr;
            var data = *(byte**)(p + GameBatwingTable);
            var count = *(int*)(p + GameBatwingTable + 4);
            if (data == null || count <= 0 || count > 200)
            {
                Log("Batwing destinations in this map: none listed");
                return;
            }
            var text = new StringBuilder();
            for (var i = 0; i < count; i++)
            {
                var entry = data + i * 52;
                var name = ReadFString(entry);
                var beacon = ReadFString(entry + 28);
                text.Append(i > 0 ? "; " : "").Append($"{*(int*)(entry + 24)}={name}");
                if (beacon.Length > 0)
                {
                    text.Append($" ({beacon})");
                }
            }
            Log($"Batwing destinations in this map ({count}): {text}");
            Log($"Batwing transition nearest to player 1: {Describe(gi.GetClosestLevelTransitionBatwing())}");
        }
        catch (Exception e)
        {
            Log($"reading the Batwing destinations failed: {e.Message}");
        }
    }

    static unsafe bool HasDestination(RGameInfo gi, int id, out string name)
    {
        name = "";
        var p = (byte*)gi.Ptr;
        var data = *(byte**)(p + GameBatwingTable);
        var count = *(int*)(p + GameBatwingTable + 4);
        for (var i = 0; data != null && i < count && i < 200; i++)
        {
            var entry = data + i * 52;
            if (*(int*)(entry + 24) == id)
            {
                name = ReadFString(entry);
                return true;
            }
        }
        return false;
    }

    static void LaunchBatwing()
    {
        if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
        {
            Debug.Log("AO_MapFix: F3: not in a game");
            return;
        }
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 2 || players[0].Actor is not RPlayerController p1)
        {
            Debug.Log("AO_MapFix: F3 only works with two players (it is for the Batcave's Batwing)");
            return;
        }
        var transition = gi.GetClosestLevelTransitionBatwing();
        var where = Describe(transition);
        if (transition is null || where.IndexOf("BatCave", StringComparison.OrdinalIgnoreCase) < 0)
        {
            Debug.Log($"AO_MapFix: F3 only works in the Batcave (nearest Batwing transition: {where})");
            return;
        }
        var destination = s_lastDestination >= 0 ? s_lastDestination : DefaultDestination;
        if (!HasDestination(gi, destination, out var name))
        {
            Debug.Log($"AO_MapFix: F3: destination {destination} is not in this map's Batwing list; nothing done");
            LogBatwingTable(gi);
            return;
        }
        Debug.Log($"AO_MapFix: F3: player 1's TriggerBatwing(\"\", {destination}) - destination {destination} = {name}, from {where}");
        p1.TriggerBatwing(default, destination);
    }

    static unsafe string ReadFString(byte* p)
    {
        var data = *(IntPtr*)p;
        var length = *(int*)(p + 4);
        if (data == IntPtr.Zero || length <= 1 || length > 1024)
        {
            return "";
        }
        return Marshal.PtrToStringUni(data, length - 1) ?? "";
    }

    // ---------------------------------------------------------------- version 4: script call chains

    // The game keeps one record (FFrame) per running UnrealScript call on the game thread's stack:
    // +0x8 the function, +0xC the object, +0x10 the position in the function's script code, +0x18 the
    // caller's record (0 when the game's own code made the call). The record of the call being
    // redirected lies above this script's code on the same stack, and its code position is still at
    // the very start of the function's script (this script runs before the function itself). A
    // caller's code position lies inside the caller's script. Both are checked, so old records left
    // on the stack by earlier calls are not mistaken for the current one.
    static unsafe class CallChain
    {
        const int GObjectsOffset = 0x14B1ACC; // TArray of all objects (Origins Steam)
        const int ObjectOuterOffset = 24;
        const int ObjectNameOffset = 28;
        const int StructScriptOffset = 68;    // UStruct::Script (TArray<BYTE>)
        const int FrameNode = 0x8;
        const int FrameObject = 0xC;
        const int FrameCode = 0x10;
        const int FramePrevious = 0x18;
        const int MaxScanBytes = 0x40000;
        const int MaxDepth = 6;

        static delegate* unmanaged[Stdcall]<nuint*, nuint*, void> s_stackLimits;
        static bool s_ready;
        static bool s_broken;
        static HashSet<IntPtr>? s_objects;
        static long s_objectsBuilt;
        static readonly Dictionary<IntPtr, string> s_functionNames = new();

        public static string Describe(IntPtr self, string functionName)
        {
            if (s_broken)
            {
                return "(call chain not available)";
            }
            try
            {
                return Find(self, functionName);
            }
            catch (Exception e)
            {
                s_broken = true;
                Debug.Log($"AO_MapFix: reading script call chains failed and is switched off: {e.Message}");
                return "(call chain not available)";
            }
        }

        static string Find(IntPtr self, string functionName)
        {
            if (!s_ready)
            {
                s_ready = true;
                var kernel32 = NativeLibrary.Load("kernel32.dll");
                s_stackLimits = (delegate* unmanaged[Stdcall]<nuint*, nuint*, void>)NativeLibrary.GetExport(kernel32, "GetCurrentThreadStackLimits");
            }
            if (s_stackLimits == null)
            {
                return "(call chain not available)";
            }
            nuint low = 0, high = 0;
            s_stackLimits(&low, &high);
            var marker = 0;
            var start = (byte*)&marker;
            if ((nuint)start < low || (nuint)start >= high)
            {
                return "(stack not recognised)";
            }
            var top = (byte*)high - 0x20;
            var end = start + MaxScanBytes < top ? start + MaxScanBytes : top;
            if (s_objects is null)
            {
                BuildObjectList();
            }
            var result = Scan(start, end, top, self, functionName);
            if (result is null && Environment.TickCount64 - s_objectsBuilt > 2000)
            {
                BuildObjectList(); // the function may belong to a package loaded since the last list
                result = Scan(start, end, top, self, functionName);
            }
            return result ?? "(own record not found)";
        }

        // The nearest record of this call that has a caller; else (the BmSDK hand-over between two
        // redirects of one function adds a record without a caller) the first one found
        static string? Scan(byte* start, byte* end, byte* top, IntPtr self, string functionName)
        {
            byte* withoutCaller = null;
            for (var p = (byte*)(((nuint)start + 3) & ~(nuint)3); p < end; p += 4)
            {
                if (*(IntPtr*)(p + FrameObject) != self)
                {
                    continue;
                }
                var node = *(IntPtr*)(p + FrameNode);
                if (!Known(node) || !CodeAt(p, node, atStart: true) || ObjectName(node) != functionName)
                {
                    continue;
                }
                if (*(byte**)(p + FramePrevious) != null)
                {
                    return Walk(p, top);
                }
                if (withoutCaller == null)
                {
                    withoutCaller = p;
                }
            }
            return withoutCaller != null ? Walk(withoutCaller, top) : null;
        }

        static bool CodeAt(byte* frame, IntPtr node, bool atStart)
        {
            var script = (byte*)node + StructScriptOffset;
            var data = *(byte**)script;
            var count = *(int*)(script + 4);
            var code = *(byte**)(frame + FrameCode);
            if (data == null || count <= 0)
            {
                return false;
            }
            return atStart ? code == data : code >= data && code <= data + count;
        }

        static string Walk(byte* frame, byte* top)
        {
            var text = new StringBuilder();
            var current = frame;
            for (var depth = 0; depth < MaxDepth; depth++)
            {
                var previous = *(byte**)(current + FramePrevious);
                if (previous == null)
                {
                    text.Append(text.Length > 0 ? " <- " : "").Append("the game's own code");
                    return text.ToString();
                }
                if (previous <= current || previous >= top)
                {
                    text.Append(text.Length > 0 ? " <- " : "").Append("?");
                    return text.ToString();
                }
                var node = *(IntPtr*)(previous + FrameNode);
                var obj = *(IntPtr*)(previous + FrameObject);
                if (!Known(node) || !CodeAt(previous, node, atStart: false))
                {
                    text.Append(text.Length > 0 ? " <- " : "").Append("?");
                    return text.ToString();
                }
                text.Append(text.Length > 0 ? " <- " : "").Append(FunctionName(node)).Append(ObjectLabel(obj));
                current = previous;
            }
            return text.Append(" <- ...").ToString();
        }

        static string ObjectLabel(IntPtr obj)
        {
            if (obj == IntPtr.Zero)
            {
                return "";
            }
            var players = Game.GetEngine().GamePlayers;
            for (var i = 0; i < players.Count; i++)
            {
                var controller = players[i].Actor;
                if (controller is not null && controller.Ptr == obj)
                {
                    return $"[P{i + 1}]";
                }
                var pawn = controller?.Pawn;
                if (pawn is not null && pawn.Ptr == obj)
                {
                    return $"[P{i + 1}'s pawn]";
                }
                if (controller is RPlayerController rpc && rpc.BatComMovie is { } movie && movie.Ptr == obj)
                {
                    return $"[P{i + 1}'s back screen]";
                }
            }
            return Known(obj) ? $"[{ObjectName(obj)}]" : "";
        }

        // Only pointers in the game's object list are read as objects
        static bool Known(IntPtr obj) => obj != IntPtr.Zero && s_objects is not null && s_objects.Contains(obj);

        static void BuildObjectList()
        {
            var array = (int*)MemUtil.GetPointer(GObjectsOffset);
            var data = (IntPtr*)array[0];
            var count = array[1];
            var set = new HashSet<IntPtr>(Math.Max(count, 16));
            for (var i = 0; data != null && i < count; i++)
            {
                if (data[i] != IntPtr.Zero)
                {
                    set.Add(data[i]);
                }
            }
            s_objects = set;
            s_objectsBuilt = Environment.TickCount64;
            s_functionNames.Clear();
        }

        // "Class.Function" from the function object and its outer (the class or state)
        static string FunctionName(IntPtr function)
        {
            if (s_functionNames.TryGetValue(function, out var name))
            {
                return name;
            }
            var outer = *(IntPtr*)((byte*)function + ObjectOuterOffset);
            name = Known(outer) ? $"{ObjectName(outer)}.{ObjectName(function)}" : ObjectName(function);
            s_functionNames[function] = name;
            return name;
        }

        static string ObjectName(IntPtr obj)
        {
            try
            {
                var p = (byte*)obj;
                return new FName(*(int*)(p + ObjectNameOffset)) { Number = *(int*)(p + ObjectNameOffset + 4) }.ToString();
            }
            catch (Exception)
            {
                return "?";
            }
        }
    }
}
