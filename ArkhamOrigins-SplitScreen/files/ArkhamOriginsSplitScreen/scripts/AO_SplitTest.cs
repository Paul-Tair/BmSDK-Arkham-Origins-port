using System.Numerics;
using System.Runtime.InteropServices;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;
using ESplitScreenType = BmSDK.Engine.GameViewportClient.ESplitScreenType;

// Arkham Origins split-screen project - two-player test, version 2 (written for Origins).
//   At the MAIN MENU:  G = add a player for the next controller
//   At the MAIN MENU:  H = remove the last added player (version 5; up to version 4 this was O, anywhere)
//   ANYWHERE:          [ = move every controller to the next player (version 5c)
// With two players the screen is split top/bottom. Each half keeps the game's 16:9 shape with black
// bars at the sides: the game draws every view at the window's shape, so a wide half looked stretched.
// Version 2 also logs each step of "quit to main menu", to find where that crashed.
// Version 3 removed player 2 before a Challenge map exits; that crashed inside RemovePlayer, so
// version 4 leaves the exit as the game does it and only logs it (the host's crash logger now records
// where the crash happens).
//
// Version 5 (for 2.0):
//   - H at the main menu removes the last added player (player 2 now; later players 3 and 4 one at a time).
//     O no longer removes players (user's choice: H sits next to G).
//   - Test 1 of 2.0: G then H at the main menu froze and crashed the game (BatmanOrigins.exe+0xA1E2CF, reading
//     0x34) inside the game's GameViewportClient.RemovePlayer. That function first clears the player's
//     ViewportClient, then destroys his controller; PlayerController.Destroyed kills a controller's character
//     (CleanupPawn -> Pawn.Died), Controller.PawnDied sends the controller to its Dead state, and
//     RPlayerController.Dead.BeginState calls the native GetDeathCameraLocation, which reads
//     Player.ViewportClient.Viewport - just cleared. (The same crash as version 3's removal before a challenge
//     exit; O had never been tested at the main menu.) The game's own removal at the end of a story is safe because
//     RGameInfo.EndGame first ends the game for every controller (GameHasEnded -> RoundEnded state, where
//     GamePlayEndedState() is true and a dying character does not lead to Dead). That state also switches off every
//     character in the world, so it is not used here. Instead, before RemovePlayer, the player's character is taken
//     from his controller (UnPossess, the game's own function) and destroyed; his controller then has no character
//     when it is destroyed, so nothing dies and Dead is never entered.
//   - Leaving the story no longer leaves player 1 alone at the main menu. The game itself removes the extra
//     players when a story ends: RGameInfo.EndGame (called by "exit to main menu" from the pause menu,
//     RPlayerController.FE_ExitToFrontend, and by RGameInfo.Game_ExitToFrontend) loops
//     "while there is more than one local player, RemovePlayer(player 2)" before the main menu is loaded.
//     Challenge maps leave without EndGame, which is why player 2 stayed after a challenge map. That removal
//     is left as the game does it (players are removed before the map is unloaded, the tested path). EndGame is
//     redirected only to note which controllers the removed players used; 3 s after the main menu's map has
//     loaded, each is added back for the same controller, as G does. H or O before that cancels it.
//
// Version 5c (2.0): the [ key moves every player's controller to the next player: player 1's controller goes to
// player 2, player 2's to player 3, and so on, and the last player's comes back to player 1 (with two players it is
// a swap). Characters, screens and HUDs stay where they are; only who controls them changes. In this engine each
// local player (LocalPlayer) has a ControllerId, the number of the controller whose input it gets; the game's input
// code finds the player for each input by that number. The number is changed directly, the way the engine's own
// split-screen debug command SSSwapControllers does it (that command is not in the shipped game), and not through
// LocalPlayer.SetControllerId, which would also re-register online and profile delegates for each player. Buttons
// held at that moment are released (PlayerInput.ResetInput). Each swap is logged with the numbers before and after.
// G now adds a player for the lowest controller number not in use (it used the number of players, which after a
// swap and an H could be a number already in use).
//
// Version 6 (2.0, players 3 and 4): screens for three and four players. With a third player the game kept the
// two-player layout, which has places for two views only, so player 3 got a view of size 0 (nothing drawn) and the
// two halves were left at full width. Now the split type follows the number of players: two players top/bottom as
// before, three players eSST_3P_FAVOR_TOP (player 1 on the top half, players 2 and 3 on the bottom-left and
// bottom-right quarters), four players eSST_4P (quarters: P1 top left, P2 top right, P3 bottom left, P4 bottom
// right). These layouts are the game's own (GameViewportClient.SplitscreenInfo in Engine.upk has all six types),
// and the pause check (RPlayerController.ActualPause reads player 1's entry of the current type) finds a size for
// player 1 in each. After the game places the views, each view wider than 16:9 is narrowed to 16:9 and centred in
// its place, as version 2 did for two players; quarters of a 16:9 screen are already 16:9.
// Also in version 6:
//   - the grapple gun's player number. The game gives each player's grapple gun a local player number for its
//     grapple-point search when the gun is handed over (RGrappleGun.GivenTo: LocalPlayerId = Min(ControllerId, 1);
//     the game has room for two, RGrapplePoint.ELocalGrapplePlayer LGP_Player1 / LGP_Player2). After a [ swap a
//     character made later (a respawn, a new map) gets its number from the controller he now has, so player 1 and
//     player 2 could end up with the same number. Every 0.5 s in a map each player's gun is given the number of his
//     place instead: player 1 LGP_Player1, every other player LGP_Player2 (the game has no third number, so players
//     2 to 4 share it), never while the gun is in use (bActive). Each change is logged. With two players and no
//     swap the numbers are already these and nothing changes.
//   - a look-input check (logging only), for test 1 of three players (player 3 could move but his camera did not
//     turn): every 5 s, for each player after the first who used the sticks, one line with the largest turn and
//     look-up input (PlayerInput.aTurn / aLookUp) and move input in that time, how far his view turned (controller
//     yaw and pitch), bIgnoreLookInput, his camera's state and his view's size. At most 80 lines.
//
// Version 6c (test 6 of 2.0: four players worked, but with exactly three players every screen was black, the main
// menu too, with only the HUDs drawn). Why (read in the game's code): after drawing the players' views, the engine's
// GameViewportClient::Draw (BatmanOrigins.exe VA 0x7D5FB0) clears what the views do not cover. It finds the
// rectangle around all the views and adds up the views' areas; if the views do not fill that rectangle exactly it
// draws one black tile over the whole screen, on top of the views (VA 0x7D717F-0x7D7186, then 0x7D73C8). Two equal
// views one above the other, and four quarters, fill their rectangle; with three, version 6 narrowed player 1's top
// view to 16:9, which left two empty corners. (Version 6b tried to switch that check off; its address was given as
// an offset where the code's own address was needed, so it changed nothing, and it is removed.) Now:
//   - with three players player 1's top view keeps the full width (the game's own eSST_3P_FAVOR_TOP layout), so the
//     three views fill the screen and nothing is cleared over them;
//   - so that the wide top view is not stretched: the engine builds each view's picture with the whole window's
//     shape unless the player's camera has bConstrainAspectRatio set, and then uses the camera's
//     ConstrainedAspectRatio (the scene view code at VA 0x7D46E6; it also letterboxes only when that shape differs
//     from the view's by more than 0.01, VA 0x665750). So for a view whose shape differs a lot from the window's (the
//     three-player top view: 1920x600 on a 1920x1200 screen), its camera gets bConstrainAspectRatio and the view's
//     own shape, and its field of view is widened so that it shows as much height as with one player (more width
//     instead), as the Arkham City mod does. Applied after each camera update (R3rdPersonCamera.UpdateCamera) and every
//     frame; put back to the camera's own values when the view no longer needs it. Views of two or four players are
//     not touched (their shape is within 25% of the window's).
//
// Version 6d (test 7 of 2.0: three players no longer black, but player 1's full-width top view looked stretched at
// the sides (a very wide field of view), and at the main menu with three players old menu screens stayed on the
// screen under the new ones). The version 6c view-shape fix is removed. Now:
//   - with three players player 1's top view has the same shape as the other players' views (half the screen's
//     width), in the middle of the top half. The view then has the window's shape, so the game draws it normally.
//     The views no longer fill the screen, so the engine's "black over everything" jump (see version 6c above) is
//     switched off while such a layout is in use: 6 bytes at VA 0x7D7186 (image offset 0x3D7186; the jne after the
//     area check becomes a 6-byte nop), only if the 23 bytes from VA 0x7D7175 are exactly the expected ones, put
//     back as soon as the layout fills the screen again. The engine's other branch then runs, as with two or four
//     players (it clears only the strips outside the views' rectangle), and this script paints black the two
//     places beside player 1's view (and any letterbox bars of a view whose camera asks for a fixed shape), every
//     frame, in GameViewportClient.PostRender, before the game's own PostRender. If the code is not the expected
//     one, nothing is changed and player 1's view stays full width (stretched, but visible);
//   - at the main menu there is one full-screen view for player 1 whatever the number of players (the menus are
//     player 1's), so the main menu is drawn exactly as with one player; the split views start when the game
//     leaves the main menu (GameSessionEnded) and stop when the main menu is back. While two or more players are in,
//     a line at the bottom right of the main menu says how many.
//
// Version 6e (test 9 of 2.0: the screens were right, but with three players at the main menu old menu screens still
// stayed under new ones, also with the single view). Why (read in the game's scripts): every main menu screen is
// opened by the main menu's level script (RSeqAct_GFxMovieUI.Activated, in Frontend.upk), which opens one copy of the
// screen for every player controller whose IsPrimaryLocalPlayer() is true. The game was made for at most two local
// players: RPlayerController.IsPrimaryLocalPlayer only answers false for split-screen player number 1 (player 2), so
// players 3 and 4 also count as "primary" and get their own copy of each screen. Player 1 moves on and his copy
// closes; the other copies stay, drawn into the same picture. Now, at the main menu only, IsPrimaryLocalPlayer
// answers false for every player after player 1 (as the game already does for player 2), so each screen is opened
// once. Outside the main menu the game's own answer is kept (the game uses it in play too, for example for the HUD,
// and players 3 and 4 were tested with it).
[Script]
public class AO_SplitTest : Script
{
    const float ViewAspect = 16f / 9f;

    static bool s_loggedLayout;

    // Version 5: players to add back at the main menu after the game removed them at the end of a story
    const long RestoreDelayMs = 3000;
    static readonly List<int> s_restoreControllers = new();
    static IntPtr s_endGameWorld;
    static IntPtr s_menuWorld;
    static long s_menuSince;
    static int s_restoreErrors;

    // Version 6d: the engine's "views leave gaps: black over everything" jump (see the header)
    const int FullClearCheckOffset = 0x3D7175; // VA 0x7D7175; MemUtil takes the offset from the image base (VA - 0x400000)
    static readonly byte[] FullClearExpected = { 0x2B, 0x44, 0x24, 0x58, 0x8B, 0x4C, 0x24, 0x4C, 0x2B, 0xCE, 0x0F, 0xAF, 0xC1, 0x39, 0x44, 0x24, 0x3C, 0x0F, 0x85, 0x3C, 0x02, 0x00, 0x00 };
    static readonly byte[] SixByteNop = { 0x66, 0x0F, 0x1F, 0x44, 0x00, 0x00 };
    const int JumpAt = 17; // the jne within the expected bytes
    static int s_clearCodeState; // 0 = not checked yet, 1 = the expected code (may be switched), -1 = other code: never touched
    static bool s_fullClearOff;
    static int s_clearLogs;
    static int s_gapLogs;
    static int s_gapErrors;
    static bool s_postRenderSeen;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate int VirtualProtectDelegate(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);

    // Version 6d: one view at the main menu (see the header)
    static IntPtr s_leftMenuInfo; // the main menu's game info after GameSessionEnded: the game is leaving the main menu
    static bool s_layoutSingle; // the last layout was the main menu's single view
    static (bool Single, IntPtr Info) s_lastForced; // the last re-layout asked by this script: once per state and map
    static int s_menuViewLogs;
    static int s_textErrors;

    // Version 6e: main menu screens opened once
    static int s_primaryLogs;

    // Version 6: grapple gun player numbers and the look-input check
    static long s_nextGrappleCheck;
    static int s_grappleLogs;
    static long s_nextLookReport;
    static int s_lookLogs;
    static readonly float[] s_maxTurn = new float[4], s_maxLookUp = new float[4], s_maxMove = new float[4];
    static readonly float[] s_startYaw = new float[4], s_startPitch = new float[4];
    static readonly bool[] s_haveStart = new bool[4];

    public override void Main()
    {
        // The game normally allows a single local player
        Game.GetGameInfo().MaxPlayers = 4;
        RGameInfo.DefaultObject.MaxPlayers = 4;
        CheckClearCode();
        Debug.Log("AO_SplitTest v6e: loaded (screens for 2, 3 or 4 players, all the same shape, player 1's on top in the middle with three; one full-screen view at the main menu, each menu screen opened for player 1 only; G = add a player at the main menu, H = remove the last added player at the main menu, character detached first; [ = move every controller to the next player, anywhere; players removed by the game when a story ends are added back at the main menu)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.G)
        {
            AddPlayer();
        }
        else if (key == Keys.H)
        {
            if (!Game.GetGameInfo().IsFrontend())
            {
                Debug.Log("AO_SplitTest: H removes a player at the main menu only");
                return;
            }
            RemoveLastPlayer();
        }
        else if (key == Keys.OemOpenBrackets)
        {
            RotateControllers();
        }
    }

    // Version 5c: player 1's controller to player 2, player 2's to player 3, ..., the last player's to player 1
    static void RotateControllers()
    {
        try
        {
            var players = Game.GetEngine().GamePlayers;
            var count = players.Count;
            if (count < 2)
            {
                Debug.Log("AO_SplitTest: [ moves controllers between players; there is only one player");
                return;
            }
            for (var i = 0; i < count; i++)
            {
                if (players[i] is null)
                {
                    Debug.Log($"AO_SplitTest: [ player {i + 1} is missing; controllers left as they were");
                    return;
                }
            }

            var before = new int[count];
            for (var i = 0; i < count; i++)
            {
                before[i] = players[i].ControllerId;
            }
            for (var i = 0; i < count; i++)
            {
                players[i].ControllerId = before[(i + count - 1) % count];
            }

            var summary = new List<string>();
            for (var i = 0; i < count; i++)
            {
                (players[i].Actor as PlayerController)?.PlayerInput?.ResetInput();
                summary.Add($"player {i + 1}: controller {before[i]} -> {players[i].ControllerId}");
            }
            Debug.Log($"AO_SplitTest: [ controllers moved to the next player: {string.Join(", ", summary)}");
        }
        catch (Exception e)
        {
            Debug.Log($"AO_SplitTest: [ moving the controllers failed: {e.Message}");
        }
    }

    static void AddPlayer()
    {
        if (!Game.GetGameInfo().IsFrontend())
        {
            Debug.Log("AO_SplitTest: add players from the main menu only");
            return;
        }

        var engine = Game.GetEngine();
        var error = new FString();
        // Version 5c: the lowest controller number no player uses (after a [ swap and an H the number of players can be in use)
        var controllerId = 0;
        while (HasController(engine.GamePlayers, controllerId))
        {
            controllerId++;
        }
        var newPlayer = Game.GetGameViewportClient().CreatePlayer(controllerId, out error, true);
        s_loggedLayout = false;
        Debug.Log(
            $"AO_SplitTest: CreatePlayer(pad {controllerId}) -> {(newPlayer is null ? "null" : "ok")}, "
                + $"error='{error}', players now {engine.GamePlayers.Count}"
        );
    }

    static void RemoveLastPlayer()
    {
        if (s_restoreControllers.Count > 0)
        {
            s_restoreControllers.Clear();
            Debug.Log("AO_SplitTest: players removed by the game at the end of the story will not be added back");
        }
        var engine = Game.GetEngine();
        if (engine.GamePlayers.Count < 2)
        {
            Debug.Log("AO_SplitTest: no extra player to remove");
            return;
        }

        RemovePlayersDownTo(engine.GamePlayers.Count - 1, "at the main menu");
    }

    // Removes the most recently added players until `count` are left (never player 1)
    static void RemovePlayersDownTo(int count, string why)
    {
        var engine = Game.GetEngine();
        var viewport = Game.GetGameViewportClient();
        count = Math.Max(count, 1);
        while (engine.GamePlayers.Count > count)
        {
            var number = engine.GamePlayers.Count;
            Debug.Log($"AO_SplitTest: removing player {number} ({why})...");
            var player = engine.GamePlayers[number - 1];
            DetachCharacter(player, number);
            var removed = viewport.RemovePlayer(player);
            Debug.Log($"AO_SplitTest: RemovePlayer -> {removed}, players now {engine.GamePlayers.Count}");
            if (!removed || engine.GamePlayers.Count >= number)
            {
                break;
            }
        }
        s_loggedLayout = false;
    }

    // Version 5 (after test 1 of 2.0): before the game's RemovePlayer, the player's character is taken from his
    // controller and destroyed, so destroying the controller does not lead to its Dead state (see the header)
    static void DetachCharacter(LocalPlayer player, int number)
    {
        try
        {
            var controller = player.Actor;
            var pawn = controller?.Pawn;
            if (controller is null || pawn is null)
            {
                Debug.Log($"AO_SplitTest: player {number} has no character to detach");
                return;
            }
            controller.UnPossess();
            Debug.Log($"AO_SplitTest: player {number}'s character detached from his controller (controller still has a character: {controller.Pawn is not null})");
            var destroyed = pawn.Destroy();
            Debug.Log($"AO_SplitTest: player {number}'s character destroyed: {destroyed}");
        }
        catch (Exception e)
        {
            Debug.Log($"AO_SplitTest: detaching player {number}'s character failed: {e.Message}");
        }
    }

    // --- Version 5: add back at the main menu the players the game removed when the story ended ---

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.EndGame))]
    public static void EndGameRedirect(RGameInfo self, PlayerReplicationInfo Winner, FString Reason)
    {
        var before = new List<int>();
        try
        {
            var players = Game.GetEngine().GamePlayers;
            for (var i = 1; i < players.Count; i++)
            {
                if (players[i] is { } extra)
                {
                    before.Add(extra.ControllerId);
                }
            }
        }
        catch (Exception e)
        {
            Debug.Log($"AO_SplitTest: [end] could not note the players before EndGame: {e.Message}");
        }

        self.EndGame(Winner, Reason);

        if (before.Count == 0)
        {
            return;
        }
        try
        {
            var players = Game.GetEngine().GamePlayers;
            var removed = before.Where(id => !HasController(players, id)).ToList();
            if (removed.Count == 0)
            {
                return;
            }
            s_restoreControllers.Clear();
            s_restoreControllers.AddRange(removed);
            s_endGameWorld = WorldPtr();
            s_menuWorld = IntPtr.Zero;
            Debug.Log($"AO_SplitTest: [end] the game ended the story and removed {removed.Count} player(s) (controller(s) {string.Join(", ", removed)}); they will be added back at the main menu");
        }
        catch (Exception e)
        {
            Debug.Log($"AO_SplitTest: [end] could not note the removed players: {e.Message}");
        }
    }

    public override void OnTick()
    {
        try
        {
            MenuViewTick();
        }
        catch (Exception e)
        {
            if (s_restoreErrors++ < 5)
            {
                Debug.Log($"AO_SplitTest: main menu view check failed: {e.Message}");
            }
        }
        try
        {
            PlayersTick();
        }
        catch (Exception e)
        {
            if (s_restoreErrors++ < 5)
            {
                Debug.Log($"AO_SplitTest: grapple numbers / look check failed: {e.Message}");
            }
        }
        if (s_restoreControllers.Count == 0)
        {
            return;
        }
        try
        {
            RestoreTick();
        }
        catch (Exception e)
        {
            if (s_restoreErrors++ < 5)
            {
                Debug.Log($"AO_SplitTest: [end] error while adding players back: {e.Message}");
            }
        }
    }

    // Version 6: each player's grapple gun number from his place (every 0.5 s), and the look-input check
    static void PlayersTick()
    {
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 2 || Game.GetGameInfo().IsFrontend())
        {
            Array.Clear(s_haveStart);
            return;
        }
        var now = Environment.TickCount64;
        if (now >= s_nextGrappleCheck)
        {
            s_nextGrappleCheck = now + 500;
            for (var i = 0; i < players.Count && i < 4; i++)
            {
                if ((players[i]?.Actor?.Pawn as RPawnPlayer)?.GrappleGun is not { } gun || gun.bActive)
                {
                    continue;
                }
                var want = i == 0 ? RGrapplePoint.ELocalGrapplePlayer.LGP_Player1 : RGrapplePoint.ELocalGrapplePlayer.LGP_Player2;
                if (gun.LocalPlayerId != want)
                {
                    var before = gun.LocalPlayerId;
                    gun.LocalPlayerId = want;
                    if (s_grappleLogs++ < 20)
                    {
                        Debug.Log($"AO_SplitTest: player {i + 1}'s grapple gun number {before} -> {want} (from his place, not his controller {players[i].ControllerId})");
                    }
                }
            }
        }

        // Look-input check: track each extra player's sticks and view every frame
        for (var i = 1; i < players.Count && i < 4; i++)
        {
            if (players[i]?.Actor is not PlayerController controller || controller.PlayerInput is not { } input)
            {
                s_haveStart[i] = false;
                continue;
            }
            var rotation = controller.Rotation;
            if (!s_haveStart[i])
            {
                s_haveStart[i] = true;
                s_startYaw[i] = rotation.Yaw;
                s_startPitch[i] = rotation.Pitch;
                s_maxTurn[i] = s_maxLookUp[i] = s_maxMove[i] = 0f;
            }
            s_maxTurn[i] = Math.Max(s_maxTurn[i], Math.Abs(input.aTurn));
            s_maxLookUp[i] = Math.Max(s_maxLookUp[i], Math.Abs(input.aLookUp));
            s_maxMove[i] = Math.Max(s_maxMove[i], Math.Max(Math.Abs(input.aBaseY), Math.Abs(input.aStrafe)));
        }
        if (now < s_nextLookReport)
        {
            return;
        }
        s_nextLookReport = now + 5000;
        for (var i = 1; i < players.Count && i < 4; i++)
        {
            if (!s_haveStart[i] || players[i]?.Actor is not PlayerController controller)
            {
                continue;
            }
            if ((s_maxTurn[i] > 0f || s_maxLookUp[i] > 0f || s_maxMove[i] > 0f) && s_lookLogs < 80)
            {
                s_lookLogs++;
                var rotation = controller.Rotation;
                var yawChange = Math.Abs(((rotation.Yaw - s_startYaw[i]) % 360f + 540f) % 360f - 180f);
                var pitchChange = Math.Abs(rotation.Pitch - s_startPitch[i]);
                var size = players[i].Size;
                Debug.Log($"AO_SplitTest: look check, player {i + 1} (controller {players[i].ControllerId}), last 5 s: largest turn input {s_maxTurn[i]:0.###}, look-up input {s_maxLookUp[i]:0.###}, move input {s_maxMove[i]:0.###}; "
                    + $"view turned {yawChange:0.#} degrees, pitch changed {pitchChange:0.#}; ignore look input {controller.bIgnoreLookInput}; camera {controller.PlayerCamera?.Class?.Name} state {controller.PlayerCamera?.GetStateName()}; view size {size.X:0.###} x {size.Y:0.###}");
            }
            s_haveStart[i] = false; // next window starts from here
        }
    }

    static void RestoreTick()
    {
        var world = WorldPtr();
        if (world == IntPtr.Zero || world == s_endGameWorld)
        {
            s_menuWorld = IntPtr.Zero;
            return; // still in the old map, or loading
        }
        bool frontend;
        try
        {
            frontend = Game.GetGameInfo().IsFrontend();
        }
        catch (Exception)
        {
            return; // loading
        }
        if (!frontend)
        {
            s_menuWorld = IntPtr.Zero;
            return;
        }

        var now = Environment.TickCount64;
        if (world != s_menuWorld)
        {
            s_menuWorld = world;
            s_menuSince = now;
            return;
        }
        if (now - s_menuSince < RestoreDelayMs)
        {
            return;
        }

        var engine = Game.GetEngine();
        var ids = s_restoreControllers.ToList();
        s_restoreControllers.Clear();
        foreach (var id in ids)
        {
            if (engine.GamePlayers.Count >= 4 || HasController(engine.GamePlayers, id))
            {
                continue;
            }
            var error = new FString();
            var newPlayer = Game.GetGameViewportClient().CreatePlayer(id, out error, true);
            s_loggedLayout = false;
            Debug.Log(
                $"AO_SplitTest: [end] at the main menu: CreatePlayer(pad {id}) -> {(newPlayer is null ? "null" : "ok")}, "
                    + $"error='{error}', players now {engine.GamePlayers.Count}"
            );
        }
    }

    static bool HasController(TArray<LocalPlayer> players, int controllerId)
    {
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i] is { } player && player.ControllerId == controllerId)
            {
                return true;
            }
        }
        return false;
    }

    static IntPtr WorldPtr()
    {
        try
        {
            return Game.GetWorldInfo().Ptr;
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
    }

    // Choose the split layout from the number of local players (the game would otherwise keep one view).
    // Version 6d: one full-screen view at the main menu (until the game leaves it)
    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.UpdateActiveSplitscreenType))]
    public static void UpdateActiveSplitscreenTypeRedirect(GameViewportClient self)
    {
        var players = Game.GetEngine().GamePlayers.Count;
        self.ActiveSplitscreenType = players <= 1 || AtMenu() ? ESplitScreenType.eSST_NONE : players switch
        {
            2 => ESplitScreenType.eSST_2P_HORIZONTAL,
            3 => ESplitScreenType.eSST_3P_FAVOR_TOP,
            _ => ESplitScreenType.eSST_4P,
        };
    }

    // Version 6d: at the main menu (and not leaving it)
    static bool AtMenu()
    {
        try
        {
            var info = Game.GetGameInfo();
            return info is not null && info.Ptr != s_leftMenuInfo && info.IsFrontend();
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Version 6e: at the main menu only player 1 is the game's "primary" player (see the header)
    [Redirect(typeof(RPlayerController), nameof(RPlayerController.IsPrimaryLocalPlayer))]
    public static bool IsPrimaryLocalPlayerRedirect(RPlayerController self)
    {
        var primary = self.IsPrimaryLocalPlayer();
        if (!primary)
        {
            return false;
        }
        try
        {
            var players = Game.GetEngine().GamePlayers;
            if (players.Count < 3 || self.Player is not { } player)
            {
                return true;
            }
            var index = -1;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i]?.Ptr == player.Ptr)
                {
                    index = i;
                    break;
                }
            }
            if (index <= 0 || !Game.GetGameInfo().IsFrontend())
            {
                return true;
            }
            if (s_primaryLogs++ < 10)
            {
                Debug.Log($"AO_SplitTest: main menu: player {index + 1} is not counted as a primary player (no copy of the menu screen for him)");
            }
            return false;
        }
        catch (Exception e)
        {
            if (s_primaryLogs++ < 10)
            {
                Debug.Log($"AO_SplitTest: primary player check failed: {e.Message}");
            }
            return true;
        }
    }

    // Version 6d: lay the views out again when the main menu comes or goes
    static void MenuViewTick()
    {
        if (s_leftMenuInfo != IntPtr.Zero)
        {
            IntPtr current;
            try
            {
                current = Game.GetGameInfo()?.Ptr ?? IntPtr.Zero;
            }
            catch (Exception)
            {
                current = IntPtr.Zero;
            }
            if (current != IntPtr.Zero && current != s_leftMenuInfo)
            {
                s_leftMenuInfo = IntPtr.Zero;
            }
        }
        if (Game.GetEngine().GamePlayers.Count < 2)
        {
            return;
        }
        var single = AtMenu();
        IntPtr infoPtr;
        try
        {
            infoPtr = Game.GetGameInfo()?.Ptr ?? IntPtr.Zero;
        }
        catch (Exception)
        {
            infoPtr = IntPtr.Zero;
        }
        if (single != s_layoutSingle && (single, infoPtr) != s_lastForced)
        {
            s_lastForced = (single, infoPtr);
            if (s_menuViewLogs++ < 20)
            {
                Debug.Log($"AO_SplitTest: {(single ? "main menu: one full-screen view" : "left the main menu: split views")}");
            }
            s_loggedLayout = false;
            Game.GetGameViewportClient().LayoutPlayers();
        }
    }

    // After the game places the views, narrow each view wider than 16:9 to 16:9 and centre it in its place.
    // Version 6d: with three players player 1's top view gets the other players' width, in the middle; where the
    // views leave gaps the engine's black-over-everything jump is switched off and the gaps are painted (see header)
    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.LayoutPlayers))]
    public static void LayoutPlayersRedirect(GameViewportClient self)
    {
        self.LayoutPlayers();

        var players = Game.GetEngine().GamePlayers;
        s_layoutSingle = players.Count >= 2 && self.ActiveSplitscreenType == ESplitScreenType.eSST_NONE;
        if (players.Count < 2 || s_layoutSingle)
        {
            SetFullClear(false);
            if (s_layoutSingle && !s_loggedLayout)
            {
                s_loggedLayout = true;
                Debug.Log($"AO_SplitTest: layout: {players.Count} players, one full-screen view for player 1 (main menu)");
            }
            return;
        }

        self.GetViewportSize(out var screen);
        if (!(screen.X > 0f && screen.Y > 0f))
        {
            return;
        }

        var views = new List<string>();
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i] is not { } player)
            {
                continue;
            }
            var size = player.Size;
            var origin = player.Origin;
            if (size.X <= 0f || size.Y <= 0f)
            {
                views.Add($"P{i + 1} none");
                continue;
            }
            // Width (as a fraction of the screen) that gives this view the 16:9 shape at its height (not player 1's top
            // view with three players: see below)
            var width = players.Count == 3 && i == 0 ? size.X : Math.Min(size.X, Math.Max(0.05f, ViewAspect * size.Y * screen.Y / screen.X));
            player.Size = new Vector2(width, size.Y);
            player.Origin = new Vector2(origin.X + (size.X - width) / 2f, origin.Y);
        }

        // Three players: player 1's top view as wide as player 2's, in the middle (only if the gaps can be handled)
        if (players.Count == 3 && players[0] is { } first && players[1] is { } second && second.Size.X > 0f && second.Size.X < first.Size.X)
        {
            if (s_clearCodeState == 1)
            {
                var cellX = first.Origin.X + first.Size.X / 2f;
                first.Origin = new Vector2(cellX - second.Size.X / 2f, first.Origin.Y);
                first.Size = new Vector2(second.Size.X, first.Size.Y);
            }
            else if (s_clearLogs++ < 5)
            {
                Debug.Log("AO_SplitTest: player 1's top view stays full width (the engine's view-clearing code could not be checked)");
            }
        }

        var area = 0f;
        float minX = 1f, minY = 1f, maxX = 0f, maxY = 0f;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i] is not { } player || player.Size.X <= 0f || player.Size.Y <= 0f)
            {
                continue;
            }
            var size = player.Size;
            var origin = player.Origin;
            views.Add($"P{i + 1} {screen.X * size.X:0}x{screen.Y * size.Y:0} at {screen.X * origin.X:0},{screen.Y * origin.Y:0}");
            area += size.X * size.Y;
            minX = Math.Min(minX, origin.X);
            minY = Math.Min(minY, origin.Y);
            maxX = Math.Max(maxX, origin.X + size.X);
            maxY = Math.Max(maxY, origin.Y + size.Y);
        }
        var gaps = area > 0f && area < (maxX - minX) * (maxY - minY) - 0.001f;
        SetFullClear(gaps);

        if (!s_loggedLayout)
        {
            s_loggedLayout = true;
            Debug.Log($"AO_SplitTest: layout for a {screen.X:0}x{screen.Y:0} screen, {players.Count} players: {string.Join("; ", views)}{(gaps ? " (gaps beside the views, painted black)" : "")}");
        }
    }

    // Version 6d: is the engine's view-clearing code the expected one (or already switched by this script)?
    static unsafe void CheckClearCode()
    {
        try
        {
            var code = (byte*)MemUtil.GetPointer(FullClearCheckOffset);
            var original = true;
            var patched = true;
            for (var i = 0; i < FullClearExpected.Length; i++)
            {
                var want = i >= JumpAt && i < JumpAt + SixByteNop.Length ? SixByteNop[i - JumpAt] : FullClearExpected[i];
                original &= code[i] == FullClearExpected[i];
                patched &= code[i] == want;
            }
            if (original || patched)
            {
                s_clearCodeState = 1;
                s_fullClearOff = patched;
                Debug.Log($"AO_SplitTest: the engine's view-clearing code (VA 0x7D7175) is the expected one{(patched ? ", jump already off (put back when the views fill the screen)" : "")}");
                return;
            }
            s_clearCodeState = -1;
            var found = string.Join(" ", Enumerable.Range(0, FullClearExpected.Length).Select(i => code[i].ToString("X2")));
            Debug.Log($"AO_SplitTest: the engine's view-clearing code at VA 0x7D7175 is not the expected one ({found}) - never changed; with three players player 1's view stays full width");
        }
        catch (Exception e)
        {
            s_clearCodeState = -1;
            Debug.Log($"AO_SplitTest: could not read the engine's view-clearing code: {e.Message}");
        }
    }

    // Version 6d: switch the engine's black-over-everything jump off (views with gaps) or back on
    static unsafe void SetFullClear(bool off)
    {
        if (s_clearCodeState != 1 || off == s_fullClearOff)
        {
            return;
        }
        var jump = (byte*)MemUtil.GetPointer(FullClearCheckOffset) + JumpAt;
        var kernel32 = NativeLibrary.Load("kernel32.dll");
        var virtualProtect = Marshal.GetDelegateForFunctionPointer<VirtualProtectDelegate>(NativeLibrary.GetExport(kernel32, "VirtualProtect"));
        const uint PageExecuteReadWrite = 0x40;
        if (virtualProtect((IntPtr)jump, (UIntPtr)SixByteNop.Length, PageExecuteReadWrite, out var oldProtect) == 0)
        {
            s_clearCodeState = -1;
            Debug.Log("AO_SplitTest: could not make the view-clearing code writable - not changed");
            return;
        }
        for (var i = 0; i < SixByteNop.Length; i++)
        {
            jump[i] = off ? SixByteNop[i] : FullClearExpected[JumpAt + i];
        }
        virtualProtect((IntPtr)jump, (UIntPtr)SixByteNop.Length, oldProtect, out _);
        s_fullClearOff = off;
        if (s_clearLogs++ < 20)
        {
            Debug.Log(off
                ? "AO_SplitTest: the views leave gaps: the engine's black-over-everything jump switched off (VA 0x7D7186); the gaps are painted black"
                : "AO_SplitTest: the views fill their space again: the engine's jump put back as it was");
        }
    }

    // Version 6d: paint the gaps (jump off), then the game's own PostRender; at the main menu, the number of players
    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.PostRender))]
    public static void PostRenderRedirect(GameViewportClient self, Canvas Canvas)
    {
        if (Canvas is not null)
        {
            if (!s_postRenderSeen)
            {
                s_postRenderSeen = true;
                Debug.Log($"AO_SplitTest: PostRender hook running (canvas {Canvas.ClipX:0}x{Canvas.ClipY:0})");
            }
            if (s_fullClearOff)
            {
                try
                {
                    FillGaps(Canvas);
                }
                catch (Exception e)
                {
                    if (s_gapErrors++ < 3)
                    {
                        Debug.Log($"AO_SplitTest: painting the gaps between views failed: {e.Message}");
                    }
                }
            }
        }
        self.PostRender(Canvas);
        if (Canvas is not null && s_layoutSingle)
        {
            try
            {
                DrawPlayerCount(Canvas);
            }
            catch (Exception e)
            {
                if (s_textErrors++ < 3)
                {
                    Debug.Log($"AO_SplitTest: the main menu's player count line failed: {e.Message}");
                }
            }
        }
    }

    // Version 6d: the drawn part of each view: the view, or its letterboxed middle when its camera asks for a fixed
    // shape that differs from the view's by more than 0.01 (as the engine does), then black over every grid cell
    // that no drawn part covers
    static void FillGaps(Canvas canvas)
    {
        var players = Game.GetEngine().GamePlayers;
        var width = canvas.ClipX;
        var height = canvas.ClipY;
        if (players.Count < 2 || !(width > 0f && height > 0f))
        {
            return;
        }
        var drawn = new List<(float X0, float Y0, float X1, float Y1)>();
        var xs = new List<float> { 0f, width };
        var ys = new List<float> { 0f, height };
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i] is not { } player || player.Size.X <= 0f || player.Size.Y <= 0f)
            {
                continue;
            }
            var x = player.Origin.X * width;
            var y = player.Origin.Y * height;
            var w = player.Size.X * width;
            var h = player.Size.Y * height;
            if (player.Actor?.PlayerCamera is { bConstrainAspectRatio: true } camera && camera.ConstrainedAspectRatio > 0f)
            {
                var difference = camera.ConstrainedAspectRatio - w / h;
                if (Math.Abs(difference) > 0.01f)
                {
                    if (difference > 0f)
                    {
                        var newHeight = w / camera.ConstrainedAspectRatio;
                        y += (h - newHeight) / 2f;
                        h = newHeight;
                    }
                    else
                    {
                        var newWidth = h * camera.ConstrainedAspectRatio;
                        x += (w - newWidth) / 2f;
                        w = newWidth;
                    }
                }
            }
            drawn.Add((x, y, x + w, y + h));
            xs.Add(x);
            xs.Add(x + w);
            ys.Add(y);
            ys.Add(y + h);
        }
        if (drawn.Count == 0)
        {
            return;
        }
        xs = xs.Distinct().OrderBy(v => v).ToList();
        ys = ys.Distinct().OrderBy(v => v).ToList();
        var saved = canvas.DrawColor;
        var texture = canvas.DefaultTexture;
        canvas.SetDrawColor(0, 0, 0, 255);
        var painted = 0;
        for (var a = 0; a + 1 < xs.Count; a++)
        {
            for (var b = 0; b + 1 < ys.Count; b++)
            {
                var cx = (xs[a] + xs[a + 1]) / 2f;
                var cy = (ys[b] + ys[b + 1]) / 2f;
                if (xs[a + 1] - xs[a] < 0.5f || ys[b + 1] - ys[b] < 0.5f || drawn.Any(v => cx >= v.X0 && cx < v.X1 && cy >= v.Y0 && cy < v.Y1))
                {
                    continue;
                }
                // One pixel more on each side, so that no stale line stays at the edges (the views are drawn first)
                var x0 = MathF.Floor(xs[a]);
                var y0 = MathF.Floor(ys[b]);
                canvas.SetPos(x0, y0, 0f);
                canvas.DrawRect(MathF.Ceiling(xs[a + 1]) - x0, MathF.Ceiling(ys[b + 1]) - y0, texture);
                painted++;
            }
        }
        canvas.DrawColor = saved;
        if (s_gapLogs < 3)
        {
            s_gapLogs++;
            Debug.Log($"AO_SplitTest: {players.Count} players: {painted} place(s) beside the views painted black ({width:0}x{height:0} screen)");
        }
    }

    // Version 6d: at the main menu with two or more players, a line at the bottom right with the number of players
    static void DrawPlayerCount(Canvas canvas)
    {
        var count = Game.GetEngine().GamePlayers.Count;
        if (count < 2 || !AtMenu())
        {
            return;
        }
        var font = canvas.Font ?? _Engine.GetMediumFont();
        if (font is null)
        {
            return;
        }
        var savedFont = canvas.Font;
        var savedColor = canvas.DrawColor;
        canvas.Font = font;
        var text = $"Split-screen: {count} players";
        canvas.StrLen(text, out var textWidth, out var textHeight);
        var scale = Math.Max(1f, canvas.ClipY / 1080f * 1.5f);
        canvas.SetDrawColor(140, 230, 240, 230);
        canvas.SetPos(canvas.ClipX - 40f - textWidth * scale, canvas.ClipY - 40f - textHeight * scale, 0f);
        canvas.DrawText(text, false, scale, scale, out _);
        canvas.Font = savedFont;
        canvas.DrawColor = savedColor;
    }

    // --- Log lines around "quit to main menu" (each calls the game's own function unchanged) ---

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.FE_PauseExitToFrontend))]
    public static void PauseExitRedirect(RPlayerController self)
    {
        Debug.Log($"AO_SplitTest: [quit] pause menu: exit to main menu chosen, players {Game.GetEngine().GamePlayers.Count}");
        self.FE_PauseExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] pause-menu exit handled");
    }

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.Game_PauseExitToFrontend))]
    public static void GamePauseExitRedirect(RGameInfo self)
    {
        Debug.Log($"AO_SplitTest: [quit] game info: pause exit starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_PauseExitToFrontend();
        Debug.Log($"AO_SplitTest: [quit] game info: pause exit done, players {Game.GetEngine().GamePlayers.Count}");
    }

    [Redirect(typeof(RGIChallenge), nameof(RGIChallenge.Game_PauseExitToFrontend))]
    public static void ChallengePauseExitRedirect(RGIChallenge self)
    {
        Debug.Log($"AO_SplitTest: [quit] challenge: pause exit starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_PauseExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] challenge: pause exit done");
    }

    [Redirect(typeof(RGIChallenge), nameof(RGIChallenge.Game_ExitToFrontend))]
    public static void ChallengeExitRedirect(RGIChallenge self)
    {
        Debug.Log($"AO_SplitTest: [quit] challenge: exit to main menu starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_ExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] challenge: exit to main menu done");
    }

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.Game_ExitToFrontend))]
    public static void GameExitRedirect(RGameInfo self)
    {
        Debug.Log($"AO_SplitTest: [quit] game info: exit to main menu starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_ExitToFrontend();
        Debug.Log($"AO_SplitTest: [quit] game info: exit to main menu done, players {Game.GetEngine().GamePlayers.Count}");
    }

    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.GameSessionEnded))]
    public static void GameSessionEndedRedirect(GameViewportClient self)
    {
        Debug.Log($"AO_SplitTest: [quit] game session ending, players {Game.GetEngine().GamePlayers.Count}");
        // Version 6d: leaving the main menu: the split views start now, before the next map is loaded
        try
        {
            if (AtMenu() && Game.GetGameInfo() is { } info)
            {
                s_leftMenuInfo = info.Ptr;
                if (Game.GetEngine().GamePlayers.Count >= 2)
                {
                    if (s_menuViewLogs++ < 20)
                    {
                        Debug.Log("AO_SplitTest: leaving the main menu: split views");
                    }
                    s_loggedLayout = false;
                    self.LayoutPlayers();
                }
            }
        }
        catch (Exception e)
        {
            Debug.Log($"AO_SplitTest: [quit] could not lay out the split views: {e.Message}");
        }
        self.GameSessionEnded();
        Debug.Log("AO_SplitTest: [quit] game session ended");
    }
}
