using System.Numerics;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - player 2 travels with player 1 (test 22).
//
// Test 21: after a Batwing fast travel player 1 arrived at the destination, but player 2 stayed
// where he was; his area was unloaded (no collision, low-detail textures) and never came back. The
// log showed player 1 leaving his level box during the travel (t=455), arriving in OldGotham_C4
// (t=459.5), and player 2 in no level box from that moment on.
//
// What this does (it watches positions and moves player 2; no game function is changed):
//   1. Every frame both players' positions are compared with the previous frame. If player 1 moved
//      more than 3,000 units in one frame (nothing in the game moves that fast; it is the game
//      putting him somewhere else: fast travel, and probably doors to interiors and checkpoints) and
//      player 2 did not, and player 1 is now more than 2,000 units from player 2, player 2 is HELD
//      where he is (put back on that spot with no speed every frame), so he can't fall while his area
//      is unloaded.
//   2. Player 2 is moved next to player 1 once player 1 has arrived: no further jump for 2 s, in a
//      level box (on maps that have them), not hidden, levels not locked by the game, and standing
//      on the ground (or, 15 s after the last jump, doing anything but a scripted move). The spot is
//      120 units to player 1's right, left, behind or in front: the first with no wall between them
//      and ground within 300 units below. If none fits, 200 units above player 1. Player 2 then
//      faces the way player 1 faces. If player 1 has not arrived 60 s after the last jump, player 2
//      is let go and nothing else happens.
//   3. F3 moves player 2 next to player 1 at once (for when player 2 is stuck or lost).
//
// Version 2 (after test 22: both fast travels worked - player 2 was held in mid-air and put beside
// player 1 when player 1 landed - and F3 worked):
//   - keys as in the Arkham City mod: T moves player 2 next to player 1 (all players to player 1),
//     Y moves player 1 next to player 2 (all players to player 2). F3 is gone. The spot is chosen the
//     same way (beside the other player, ground below, no wall in between, facing his way);
//   - also when a player's character is new (after a map load such as travelling to or from the
//     Batcave, a checkpoint reload, or a respawn) and the players are more than 2,000 units apart,
//     player 2 is held and then put beside player 1 once player 1 has arrived, as after a fast travel.
//
// Version 3 (story play-through after test 50: when player 1 went through a door, player 2 stayed on
// the other side; the Arkham City mod brings him along):
//   - doors, vents and other passages move player 1 with RLevelTransition.SetPlayerLocation (door
//     classes RLevelTransitionDoorBase < RLevelTransitionP < RLevelTransition; the move is
//     MovePlayerHere -> MovePlayerInFront(WorldInfo.Game.GetPC(), ...) -> SetPlayerLocation, called
//     every frame while the levels on the other side load). Checkpoint and level start points move
//     him with RPlayerStartInLevel.MovePlayerHere. Both are redirected: the game's own code runs
//     unchanged, then, if it moved player 1 (not only saved a spot, bForSavingOnly), player 2 is held
//     where he is while the game swaps the levels (so he can't fall through an unloaded floor), and
//     once the game has not moved player 1 for 0.6 s, is out of its level transition
//     (RGameRI.bIsInLevelTransition), the levels are not locked, player 1 is not hidden and stands on
//     the ground (after 5 s anything but a scripted move), player 2 is put beside player 1 the same
//     way as after a fast travel. If player 2 is already within 300 units of player 1 with nothing
//     between them, he is left where he is. Gives up after 30 s.
//   - as before, the doors' code always moves player 1 (WorldInfo.Game.GetPC()), so a door opened by
//     player 2 takes player 1 through it, and player 2 follows him. Each door move is logged.
//
// Version 4 (for 2.0; after 1.0 the user found that player 2 follows through doors to a new area but not
// through a door to the next room of the same area):
//   - a door to the next room does not teleport player 1: in its Entering state the door
//     (RLevelTransitionDoorBase) plays a walk-through animation on WorldInfo.Game.GetPC() (player 1), so
//     SetPlayerLocation is never called. The door sets RPlayerController.bOpeningDoor on player 1's controller
//     when he starts through it and clears it when it has finished with him (only doors set or clear this
//     flag). When the flag goes from set to clear and no door follow is already running (a door that does
//     teleport has started one by then), the same follow as for those doors starts: player 2 is held where he
//     is, then once player 1 has not been moved for 0.6 s, is out of any level transition and stands on the
//     ground, player 2 is put beside him - unless he is already within 300 units with nothing between them.
//
// Version 5 (2.0, players 3 and 4): everything above that was done for player 2 is done for each extra player
// (players 2, 3 and 4), each held on his own spot and put beside player 1 on his own; a player already near player 1
// is left alone. T moves every other player next to player 1, Y moves every other player next to player 2. When
// several players are put beside the same player they take different spots (right of, left of, behind, in front
// of), each tried in turn from a different first choice.
//
// Version 6 (challenge maps, user: "when you press start or at the beginning of a new round in a combat map, player
// two is stuck and can't move. Teleporting does get them out"): challenge maps place player 1 with start points
// and teleports (RPlayerStartInLevel.MovePlayerHere and other far moves) at the start and between rounds. This
// script then held the other players where they were until player 1 had "arrived" (on the ground, levels not
// locked, ...) - the hold that keeps a player from falling through unloaded floors in the story. A challenge map
// is loaded whole, so the hold is not needed there, and its wait could last up to 30-60 s, which is the stuck
// player; T ends every hold, which is why teleporting freed him. Now, in a challenge map (RGameInfo.GameMode =
// EGM_Challenge):
//   - nobody is held: when the game places or moves player 1, or the characters are new, every other player is
//     moved next to player 1 (as with T) 0.8-1 s after the game's last move of player 1;
//   - at the start of every round of a combat challenge (RSeqAct_CombatChallengeWave started through its first
//     input), every other player is moved next to player 1 1.5 s later, as if T had been pressed.
// The story is unchanged.
[Script]
public class AO_Travel : Script
{
    const float JumpDistance = 3000f;
    const float FarDistance = 2000f;
    const long SettleMs = 2000;
    const long AnyPhysicsAfterMs = 15000;
    const long GiveUpMs = 60000;
    const float SideDistance = 120f;
    const float GroundBelow = 300f;
    const float AboveDistance = 200f;
    const float HoldSlack = 20f;
    const int MaxLogLines = 600;

    // Version 5: index = player number - 1 (index 0 is player 1, who is never held)
    const int MaxPlayers = 4;
    static bool s_haveLast;
    static IntPtr s_lastP1Pawn;
    static Vector3 s_lastP1;
    static readonly IntPtr[] s_lastPawn = new IntPtr[MaxPlayers];
    static readonly Vector3[] s_last = new Vector3[MaxPlayers];

    static readonly bool[] s_holding = new bool[MaxPlayers];
    static readonly Vector3[] s_holdSpot = new Vector3[MaxPlayers];
    static long s_lastJump;
    static readonly long[] s_holdStart = new long[MaxPlayers];
    static readonly int[] s_holdResets = new int[MaxPlayers];
    static int s_logLines;
    static bool s_errorLogged;
    static int s_moveRequest; // 1 = T (every other player to player 1), 2 = Y (every other player to player 2)

    // Version 6: challenge maps - every other player moved next to player 1 at this time (0 = none)
    static long s_autoMoveAt;
    static string s_autoReason = "";
    static int s_challengeLogs;

    // Version 3: doors and level start points
    const long DoorSettleMs = 600;
    const long DoorAnyPhysicsAfterMs = 5000;
    const long DoorGiveUpMs = 30000;
    const float DoorNearEnough = 300f;
    static bool s_doorFollow;
    static long s_doorStart, s_doorLastMove;
    static int s_doorCalls;
    static string s_doorName = "";
    static readonly Vector3[] s_doorSpot = new Vector3[MaxPlayers];
    static int s_doorErrors;
    static int s_p2DoorLogs;

    // Version 4: doors to the next room of the same area
    static bool s_p1WasOpeningDoor;
    static int s_roomDoors;

    public override void Main()
    {
        Debug.Log("AO_Travel v6: loaded (challenge maps: no holding; every other player is moved next to player 1 when the game places player 1 and at the start of each combat round; every extra player, up to 4 players, follows player 1 through doors (also to the next room), when the game moves player 1 far, and after a map load; T = all players to player 1, Y = all players to player 2)");
    }

    // A door, vent or other passage moves player 1 (every frame while the other side loads)
    [Redirect(typeof(RLevelTransition), nameof(RLevelTransition.SetPlayerLocation))]
    public static void SetPlayerLocationRedirect(RLevelTransition self, RPlayerController PC, Vector3 pos, Rotator Rot, bool TellPlayerHesMoved, bool bForSavingOnly)
    {
        self.SetPlayerLocation(PC, pos, Rot, TellPlayerHesMoved, bForSavingOnly);
        if (bForSavingOnly)
        {
            return; // only a save spot, nobody moved
        }
        NoteDoorMove(self, PC);
    }

    // A checkpoint or level start point moves player 1
    [Redirect(typeof(RPlayerStartInLevel), nameof(RPlayerStartInLevel.MovePlayerHere))]
    public static void MovePlayerHereRedirect(RPlayerStartInLevel self)
    {
        self.MovePlayerHere();
        if (self.bSkipMovingPlayer)
        {
            return;
        }
        NoteDoorMove(self, null);
    }

    static void NoteDoorMove(Actor transition, Controller? moved)
    {
        try
        {
            var players = Game.GetEngine().GamePlayers;
            if (players.Count < 2 || Game.GetGameInfo().IsFrontend())
            {
                return;
            }
            var c1 = players[0]?.Actor;
            var p1 = c1?.Pawn;
            var extras = Extras(players);
            if (c1 is null || p1 is null || p1.Health <= 0 || extras.Count == 0)
            {
                return;
            }
            if (moved is not null && moved.Ptr != c1.Ptr)
            {
                if (s_p2DoorLogs < 5)
                {
                    s_p2DoorLogs++;
                    var index = ControllerIndex(players, moved);
                    Log($"the game moved {(index > 0 ? $"player {index + 1}" : "another controller")} through {Describe(transition)}; nothing done");
                }
                return;
            }
            var now = Environment.TickCount64;
            if (InChallenge())
            {
                // Version 6: a challenge map is loaded whole; nobody is held, everyone follows once the game is done
                ScheduleAutoMove($"challenge map: {Describe(transition)} placed player 1", 800);
                return;
            }
            if (!s_doorFollow)
            {
                s_doorFollow = true;
                s_doorStart = now;
                s_doorCalls = 0;
                s_doorName = Describe(transition);
                foreach (var (k, pawn) in extras)
                {
                    s_doorSpot[k] = pawn.Location;
                    s_holding[k] = false; // the door's own follow takes over
                }
                Log($"player 1 is being moved by {s_doorName} (to {Format(p1.Location)}); {Names(extras)} held where they are ({string.Join(", ", extras.Select(e => $"P{e.Index + 1} {Vector3.Distance(p1.Location, e.Pawn.Location):F0} units away"))}) until the move is over");
            }
            s_doorLastMove = now;
            s_doorCalls++;
        }
        catch (Exception e)
        {
            if (s_doorErrors < 5)
            {
                s_doorErrors++;
                Debug.Log($"AO_Travel: door move not noted: {e.Message}");
            }
        }
    }

    // Version 6: challenge mode (challenge maps of every kind)
    static bool InChallenge()
    {
        try
        {
            return Game.GetGameInfo() is RGameInfo { GameMode: RGameInfo.EGameModes.EGM_Challenge };
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Version 6: every other player is moved next to player 1 delayMs from now (a later call moves the time on)
    public static void ScheduleAutoMove(string reason, long delayMs)
    {
        var at = Environment.TickCount64 + delayMs;
        if (s_autoMoveAt == 0 || at > s_autoMoveAt)
        {
            s_autoMoveAt = at;
        }
        if (s_autoReason != reason && s_challengeLogs < 200)
        {
            s_challengeLogs++;
            Log($"{reason}: every other player will be moved next to player 1 in {delayMs / 1000.0:0.0} s");
        }
        s_autoReason = reason;
    }

    // Version 6: the start of a round of a combat challenge (the wave's first input; its second input ends the round)
    [Redirect(typeof(RSeqAct_CombatChallengeWave), nameof(RSeqAct_CombatChallengeWave.Activated))]
    public static void WaveActivatedRedirect(RSeqAct_CombatChallengeWave self)
    {
        var start = false;
        try
        {
            var links = self.InputLinks;
            start = links.Count > 0 && links[0].bHasImpulse;
        }
        catch (Exception)
        {
            start = false;
        }
        self.Activated();
        if (!start)
        {
            return;
        }
        try
        {
            if (Game.GetEngine().GamePlayers.Count >= 2)
            {
                var round = Game.GetGameInfo().ChallengeManager?.CombatRound ?? -1;
                ScheduleAutoMove($"combat challenge: round {round + 1} starts", 1500);
            }
        }
        catch (Exception e)
        {
            if (s_challengeLogs++ < 200)
            {
                Log($"combat round start not handled: {e.Message}");
            }
        }
    }

    // Version 5: players 2 to 4 with a living character, with their number - 1
    static List<(int Index, Pawn Pawn)> Extras(TArray<LocalPlayer> players)
    {
        var list = new List<(int Index, Pawn Pawn)>();
        for (var k = 1; k < players.Count && k < MaxPlayers; k++)
        {
            if (players[k]?.Actor?.Pawn is { } pawn && pawn.Health > 0)
            {
                list.Add((k, pawn));
            }
        }
        return list;
    }

    static int ControllerIndex(TArray<LocalPlayer> players, Controller controller)
    {
        for (var k = 0; k < players.Count; k++)
        {
            if (players[k]?.Actor is { } own && own.Ptr == controller.Ptr)
            {
                return k;
            }
        }
        return -1;
    }

    static string Names(List<(int Index, Pawn Pawn)> extras) =>
        extras.Count == 1 ? $"player {extras[0].Index + 1} is" : $"players {string.Join(", ", extras.Select(e => e.Index + 1))} are";

    // Version 4: the door's walk-through is over; follow as after a door that teleports player 1
    static void StartRoomDoorFollow(Pawn p1, List<(int Index, Pawn Pawn)> extras, long now)
    {
        s_roomDoors++;
        s_doorFollow = true;
        s_doorStart = now;
        s_doorLastMove = now;
        s_doorCalls = 1;
        s_doorName = "a door to the next room";
        foreach (var (k, pawn) in extras)
        {
            s_doorSpot[k] = pawn.Location;
            s_holding[k] = false; // the door follow takes over
        }
        Log($"player 1 has walked through a door to the next room (door {s_roomDoors} this session; now at {Format(p1.Location)}); {Names(extras)} held where they are until player 1 has settled");
    }

    static string Describe(Actor actor)
    {
        try
        {
            return $"{actor.Class?.Name} {actor.Name}";
        }
        catch (Exception)
        {
            return "a level transition";
        }
    }

    // While a door moves player 1: hold the other players, then put each beside player 1
    static void DoorFollow(Pawn p1, List<(int Index, Pawn Pawn)> extras, long now)
    {
        if (now - s_doorStart > DoorGiveUpMs)
        {
            s_doorFollow = false;
            Log($"gave up following {s_doorName} after {DoorGiveUpMs / 1000} s (player 1 {Where(p1)}, physics {p1.Physics}, hidden {p1.bHidden}); the other players let go where they are (T moves them to player 1)");
            return;
        }
        foreach (var (k, pawn) in extras)
        {
            if (Vector3.Distance(pawn.Location, s_doorSpot[k]) > HoldSlack)
            {
                pawn.SetLocation(s_doorSpot[k]);
            }
            pawn.Velocity = Vector3.Zero;
        }
        if (now - s_doorLastMove < DoorSettleMs)
        {
            return;
        }
        var gri = Game.GetGameRI();
        if (gri.bIsInLevelTransition || gri.LevelStreamingLocked || gri.LevelStreamingInitialising || p1.bHidden)
        {
            return;
        }
        var physics = p1.Physics;
        var anyPhysics = now - s_doorLastMove >= DoorAnyPhysicsAfterMs && physics != Actor.EPhysics.PHYS_None && physics != Actor.EPhysics.PHYS_Interpolating;
        if (physics != Actor.EPhysics.PHYS_Walking && !anyPhysics)
        {
            return;
        }
        s_doorFollow = false;
        var took = (now - s_doorStart) / 1000.0;
        var slot = 0;
        foreach (var (k, pawn) in extras)
        {
            var apart = Vector3.Distance(p1.Location, pawn.Location);
            if (apart <= DoorNearEnough && p1.FastTrace(pawn.Location, p1.Location, Vector3.Zero, false))
            {
                Log($"{s_doorName} is done ({s_doorCalls} moves, {took:0.0} s); player {k + 1} is already {apart:F0} units from player 1 with nothing between them, left where he is");
                continue;
            }
            MoveNextTo(p1, 0, pawn, k, slot++, $"after {s_doorName} moved player 1 ({s_doorCalls} moves, {took:0.0} s)");
        }
    }

    public override void OnKeyDown(Keys key)
    {
        // Done in OnTick, on the game thread's normal frame
        if (key == Keys.T)
        {
            s_moveRequest = 1;
        }
        else if (key == Keys.Y)
        {
            s_moveRequest = 2;
        }
    }

    public override void OnTick()
    {
        try
        {
            Tick();
        }
        catch (Exception e)
        {
            Array.Clear(s_holding);
            if (!s_errorLogged)
            {
                s_errorLogged = true;
                Debug.Log($"AO_Travel: error (only the first is logged): {e}");
            }
        }
    }

    static void Tick()
    {
        var now = Environment.TickCount64;
        var players = Game.GetEngine().GamePlayers;
        var gi = Game.GetGameInfo();
        var p1 = players.Count > 0 ? players[0]?.Actor?.Pawn : null;
        var extras = gi.IsFrontend() || p1 is null || p1.Health <= 0 ? new List<(int Index, Pawn Pawn)>() : Extras(players);
        // Version 5: a held player who is missing or not alive is let go
        for (var k = 1; k < MaxPlayers; k++)
        {
            if (s_holding[k] && !extras.Any(e => e.Index == k))
            {
                s_holding[k] = false;
                Log($"player {k + 1} let go: he or player 1 is missing or not alive");
            }
        }
        if (extras.Count == 0)
        {
            s_doorFollow = false;
            s_haveLast = false;
            s_moveRequest = 0;
            s_autoMoveAt = 0;
            s_p1WasOpeningDoor = false;
            return;
        }
        p1 = p1!;
        var p1Location = p1.Location;
        var challenge = InChallenge();
        if (challenge && (s_doorFollow || s_holding.Any(h => h)))
        {
            s_doorFollow = false;
            Array.Clear(s_holding);
            Log("challenge map: nobody is held here; every hold ended");
        }

        // Version 6: challenge maps - every other player next to player 1, as with T
        if (s_autoMoveAt != 0 && now >= s_autoMoveAt && s_moveRequest == 0)
        {
            var reason = s_autoReason;
            s_autoMoveAt = 0;
            s_autoReason = "";
            s_doorFollow = false;
            Array.Clear(s_holding);
            var autoSlot = 0;
            foreach (var (k, pawn) in extras)
            {
                MoveNextTo(p1, 0, pawn, k, autoSlot++, reason);
            }
            Remember(p1, extras);
            return;
        }

        // Version 4: player 1 has just finished walking through a door (to the next room of the same area)
        var p1OpeningDoor = players[0]?.Actor is RPlayerController { bOpeningDoor: true };
        if (!challenge && s_p1WasOpeningDoor && !p1OpeningDoor && !s_doorFollow && s_moveRequest == 0)
        {
            StartRoomDoorFollow(p1, extras, now);
        }
        s_p1WasOpeningDoor = p1OpeningDoor;

        if (s_doorFollow && s_moveRequest == 0)
        {
            DoorFollow(p1, extras, now);
            Remember(p1, extras);
            return;
        }

        if (s_moveRequest != 0)
        {
            var request = s_moveRequest;
            s_moveRequest = 0;
            s_doorFollow = false;
            Array.Clear(s_holding);
            if (request == 1)
            {
                var slot = 0;
                foreach (var (k, pawn) in extras)
                {
                    MoveNextTo(p1, 0, pawn, k, slot++, "T pressed");
                }
            }
            else if (players.Count > 1 && players[1]?.Actor?.Pawn is { } p2 && p2.Health > 0)
            {
                // Y: every other player next to player 2
                MoveNextTo(p2, 1, p1, 0, 0, "Y pressed");
                var slot = 1;
                foreach (var (k, pawn) in extras)
                {
                    if (k != 1)
                    {
                        MoveNextTo(p2, 1, pawn, k, slot++, "Y pressed");
                    }
                }
            }
            Remember(p1, extras);
            return;
        }

        var p1New = !s_haveLast || s_lastP1Pawn != p1.Ptr;
        var p1Jump = s_haveLast && !p1New ? Vector3.Distance(p1Location, s_lastP1) : 0f;
        var p1Jumped = p1Jump > JumpDistance;
        if (p1Jumped)
        {
            s_lastJump = now;
        }
        foreach (var (k, pawn) in extras)
        {
            var location = pawn.Location;
            var apart = Vector3.Distance(p1Location, location);
            var newCharacters = p1New || s_lastPawn[k] != pawn.Ptr;
            if (challenge)
            {
                // Version 6: no holding in a challenge map; follow player 1 once the game has placed him
                if (newCharacters && apart > FarDistance)
                {
                    ScheduleAutoMove("challenge map: new characters far apart", 1000);
                }
                else if (!newCharacters && p1Jumped && apart > FarDistance)
                {
                    ScheduleAutoMove("challenge map: the game moved player 1 far", 800);
                }
                continue;
            }
            if (newCharacters)
            {
                // Version 2: after a map load, checkpoint reload or respawn
                if (apart > FarDistance && !s_holding[k])
                {
                    s_holding[k] = true;
                    s_holdSpot[k] = location;
                    s_holdStart[k] = now;
                    s_holdResets[k] = 0;
                    s_lastJump = now;
                    Log($"new characters (map load, checkpoint or respawn) with player 1 and player {k + 1} {apart:F0} units apart (player 1 at {Format(p1Location)}, {Where(p1)}); player {k + 1} is held at {Format(s_holdSpot[k])} ({Where(pawn)}) until player 1 has arrived");
                }
                continue;
            }
            if (!p1Jumped)
            {
                continue;
            }
            var jump = Vector3.Distance(location, s_last[k]);
            if (jump > JumpDistance)
            {
                Log($"player 1 and player {k + 1} were moved far in one frame (P1 {p1Jump:F0}, P{k + 1} {jump:F0} units); nothing to do for him. Now {apart:F0} apart");
                s_holding[k] = false;
            }
            else if (apart > FarDistance || s_holding[k])
            {
                if (!s_holding[k])
                {
                    s_holding[k] = true;
                    s_holdSpot[k] = s_last[k];
                    s_holdStart[k] = now;
                    s_holdResets[k] = 0;
                    Log($"the game moved player 1 {p1Jump:F0} units in one frame (to {Format(p1Location)}, {Where(p1)}); player {k + 1} is held at {Format(s_holdSpot[k])} ({Where(pawn)}), {apart:F0} units away, until player 1 has arrived");
                }
                else
                {
                    Log($"player 1 moved again, {p1Jump:F0} units (to {Format(p1Location)}, {Where(p1)}); still holding player {k + 1}");
                }
            }
            else
            {
                Log($"the game moved player 1 {p1Jump:F0} units in one frame (to {Format(p1Location)}, {Where(p1)}), but he is only {apart:F0} units from player {k + 1}; nothing to do for him");
            }
        }

        var holdSlot = 0;
        foreach (var (k, pawn) in extras)
        {
            if (s_holding[k])
            {
                Hold(p1, pawn, k, holdSlot++, now);
            }
        }
        Remember(p1, extras);
    }

    static void Remember(Pawn p1, List<(int Index, Pawn Pawn)> extras)
    {
        s_haveLast = true;
        s_lastP1Pawn = p1.Ptr;
        s_lastP1 = p1.Location;
        Array.Clear(s_lastPawn);
        foreach (var (k, pawn) in extras)
        {
            s_lastPawn[k] = pawn.Ptr;
            s_last[k] = pawn.Location;
        }
    }

    static void Hold(Pawn p1, Pawn p2, int k, int slot, long now)
    {
        if (Vector3.Distance(p1.Location, p2.Location) <= FarDistance)
        {
            s_holding[k] = false;
            Log($"player 1 is back near player {k + 1}; player {k + 1} let go");
            return;
        }
        if (now - s_lastJump > GiveUpMs)
        {
            s_holding[k] = false;
            Log($"player 1 has not arrived {GiveUpMs / 1000} s after his last jump ({Where(p1)}, physics {p1.Physics}, hidden {p1.bHidden}); player {k + 1} let go where he is (T moves him to player 1)");
            return;
        }

        if (Arrived(p1, now, out var why))
        {
            s_holding[k] = false;
            Log($"player 1 has arrived ({Where(p1)}, physics {p1.Physics}; player {k + 1} held {(now - s_holdStart[k]) / 1000.0:0.0} s, put back on his spot {s_holdResets[k]} times)");
            MoveNextTo(p1, 0, p2, k, slot, "after player 1 was moved");
            return;
        }

        // Keep this player where he was
        if (Vector3.Distance(p2.Location, s_holdSpot[k]) > HoldSlack)
        {
            p2.SetLocation(s_holdSpot[k]);
            s_holdResets[k]++;
        }
        p2.Velocity = Vector3.Zero;
        _ = why;
    }

    static bool Arrived(Pawn p1, long now, out string why)
    {
        if (now - s_lastJump < SettleMs)
        {
            why = "too soon after his last jump";
            return false;
        }
        var gri = Game.GetGameRI();
        if (gri.LevelStreamingLocked || gri.LevelStreamingInitialising)
        {
            why = "levels locked by the game";
            return false;
        }
        if (gri.LevelVolumeList.Count > 0 && FindVolume(gri, p1) is null)
        {
            why = "not in a level box";
            return false;
        }
        if (p1.bHidden)
        {
            why = "hidden";
            return false;
        }
        var physics = p1.Physics;
        if (physics == Actor.EPhysics.PHYS_Walking)
        {
            why = "";
            return true;
        }
        if (now - s_lastJump >= AnyPhysicsAfterMs && physics != Actor.EPhysics.PHYS_None && physics != Actor.EPhysics.PHYS_Interpolating)
        {
            why = "";
            return true;
        }
        why = $"physics {physics}";
        return false;
    }

    // Put one player (mover, player number moverIndex + 1) next to another (target, player number targetIndex + 1).
    // Version 5: slot = which spot to try first (0 right of, 1 left of, 2 behind, 3 in front of), so that several
    // players put beside the same one take different spots
    static void MoveNextTo(Pawn target, int targetIndex, Pawn mover, int moverIndex, int slot, string reason)
    {
        var targetName = $"player {targetIndex + 1}";
        var moverName = $"player {moverIndex + 1}";
        var p1 = target;
        var p2 = mover;
        var p1Location = p1.Location;
        var yaw = p1.Rotation.Yaw * MathF.PI / 180f;
        var forward = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        var right = new Vector3(-MathF.Sin(yaw), MathF.Cos(yaw), 0f);
        var spots = new (string Name, Vector3 Offset)[]
        {
            ("right of", right * SideDistance),
            ("left of", -right * SideDistance),
            ("behind", -forward * SideDistance),
            ("in front of", forward * SideDistance),
        };
        var first = ((slot % spots.Length) + spots.Length) % spots.Length;
        var candidates = spots.Skip(first).Concat(spots.Take(first)).ToArray();
        var from = p2.Location;
        var placed = "";
        foreach (var (name, offset) in candidates)
        {
            var spot = p1Location + offset;
            var clear = p1.FastTrace(spot, p1Location, Vector3.Zero, false);
            var ground = !p1.FastTrace(spot - new Vector3(0f, 0f, GroundBelow), spot, Vector3.Zero, false);
            if (!clear || !ground)
            {
                continue;
            }
            if (p2.SetLocation(spot))
            {
                placed = $"{name} {targetName}";
                break;
            }
        }
        if (placed.Length == 0)
        {
            var above = p1Location + new Vector3(0f, 0f, AboveDistance);
            if (p2.SetLocation(above))
            {
                placed = $"above {targetName} (no free spot beside him)";
            }
            else if (p2 is RPawn rpawn)
            {
                rpawn.SetLocationIgnoringCollision(above);
                placed = $"above {targetName}, ignoring collision (no free spot beside him)";
            }
        }
        p2.Velocity = Vector3.Zero;
        var facing = new Rotator(0f, p1.Rotation.Yaw, 0f);
        p2.SetRotation(facing);
        var players = Game.GetEngine().GamePlayers;
        if (players.Count > moverIndex && players[moverIndex]?.Actor is { } controller)
        {
            controller.SetRotation(facing);
        }
        var to = p2.Location;
        if (placed.Length == 0 || Vector3.Distance(to, p1Location) > FarDistance)
        {
            Log($"{reason}: could NOT move {moverName} next to {targetName} ({moverName} at {Format(to)}, {targetName} at {Format(p1Location)})");
            return;
        }
        Log($"{reason}: {moverName} moved {Vector3.Distance(from, to):F0} units, {placed} ({Format(to)}, {Where(p2)}; {Vector3.Distance(to, p1Location):F0} units from {targetName})");
    }

    // The level box a character is in (as in AO_Streaming): the highest-priority box used for level
    // loading that contains it, preferring the box the game has active
    static RLevelVolume? FindVolume(RGameRI gri, Pawn pawn)
    {
        RLevelVolume? best = null;
        var bestPriority = float.MinValue;
        var location = pawn.Location;
        var volumes = gri.LevelVolumeList;
        for (var i = 0; i < volumes.Count; i++)
        {
            var volume = volumes[i];
            if (volume is null || !volume.bUsedByLevelVisibilityVolume || !volume.EncompassesPoint(location))
            {
                continue;
            }
            var priority = volume.Priority + (volume.bIsLevelActive ? 1000000f : 0f);
            if (best is null || priority > bestPriority)
            {
                best = volume;
                bestPriority = priority;
            }
        }
        return best;
    }

    static string Where(Pawn pawn)
    {
        var gri = Game.GetGameRI();
        if (gri.LevelVolumeList.Count == 0)
        {
            return "map without level boxes";
        }
        var volume = FindVolume(gri, pawn);
        return volume is null ? "in no level box" : $"in {volume.Level}";
    }

    static string Format(Vector3 v) => $"({v.X:F0}, {v.Y:F0}, {v.Z:F0})";

    static void Log(string text)
    {
        if (s_logLines >= MaxLogLines)
        {
            return;
        }
        s_logLines++;
        var time = Game.GetWorldInfo()?.TimeSeconds ?? 0f;
        Debug.Log($"AO_Travel: t={time:0.0} {text}{(s_logLines == MaxLogLines ? " (log limit reached; no more AO_Travel lines)" : "")}");
    }
}
