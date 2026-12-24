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
    const int MaxLogLines = 200;

    static bool s_haveLast;
    static IntPtr s_lastP1Pawn, s_lastP2Pawn;
    static Vector3 s_lastP1, s_lastP2;

    static bool s_holding;
    static Vector3 s_holdSpot;
    static long s_lastJump;
    static long s_holdStart;
    static int s_holdResets;
    static int s_logLines;
    static bool s_errorLogged;
    static int s_moveRequest; // 1 = T (player 2 to player 1), 2 = Y (player 1 to player 2)

    // Version 3: doors and level start points
    const long DoorSettleMs = 600;
    const long DoorAnyPhysicsAfterMs = 5000;
    const long DoorGiveUpMs = 30000;
    const float DoorNearEnough = 300f;
    static bool s_doorFollow;
    static long s_doorStart, s_doorLastMove;
    static int s_doorCalls;
    static string s_doorName = "";
    static Vector3 s_doorP2Spot;
    static int s_doorErrors;
    static int s_p2DoorLogs;

    public override void Main()
    {
        Debug.Log("AO_Travel v3: loaded (player 2 follows player 1 through doors, when the game moves player 1 far, and after a map load; T = all players to player 1, Y = all players to player 2)");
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
            var c2 = players[1]?.Actor;
            var p1 = c1?.Pawn;
            var p2 = c2?.Pawn;
            if (c1 is null || c2 is null || p1 is null || p2 is null || p1.Health <= 0 || p2.Health <= 0)
            {
                return;
            }
            if (moved is not null && moved.Ptr != c1.Ptr)
            {
                if (s_p2DoorLogs < 5)
                {
                    s_p2DoorLogs++;
                    Log($"the game moved {(moved.Ptr == c2.Ptr ? "player 2" : "another controller")} through {Describe(transition)}; nothing done");
                }
                return;
            }
            var now = Environment.TickCount64;
            if (!s_doorFollow)
            {
                s_doorFollow = true;
                s_doorStart = now;
                s_doorCalls = 0;
                s_doorP2Spot = p2.Location;
                s_doorName = Describe(transition);
                if (s_holding)
                {
                    s_holding = false; // the door's own follow takes over
                }
                Log($"player 1 is being moved by {s_doorName} (to {Format(p1.Location)}); player 2 is held at {Format(s_doorP2Spot)}, {Vector3.Distance(p1.Location, p2.Location):F0} units away, until the move is over");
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

    // While a door moves player 1: hold player 2, then put him beside player 1
    static void DoorFollow(Pawn p1, Pawn p2, long now)
    {
        if (now - s_doorStart > DoorGiveUpMs)
        {
            s_doorFollow = false;
            Log($"gave up following {s_doorName} after {DoorGiveUpMs / 1000} s (player 1 {Where(p1)}, physics {p1.Physics}, hidden {p1.bHidden}); player 2 let go where he is (T moves him to player 1)");
            return;
        }
        if (Vector3.Distance(p2.Location, s_doorP2Spot) > HoldSlack)
        {
            p2.SetLocation(s_doorP2Spot);
        }
        p2.Velocity = Vector3.Zero;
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
        var apart = Vector3.Distance(p1.Location, p2.Location);
        var took = (now - s_doorStart) / 1000.0;
        if (apart <= DoorNearEnough && p1.FastTrace(p2.Location, p1.Location, Vector3.Zero, false))
        {
            Log($"{s_doorName} is done ({s_doorCalls} moves, {took:0.0} s); player 2 is already {apart:F0} units from player 1 with nothing between them, left where he is");
            return;
        }
        MoveNextTo(p1, p2, 1, $"after {s_doorName} moved player 1 ({s_doorCalls} moves, {took:0.0} s)");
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
            s_holding = false;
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
        var p2 = players.Count > 1 ? players[1]?.Actor?.Pawn : null;
        if (gi.IsFrontend() || p1 is null || p2 is null || p1.Health <= 0 || p2.Health <= 0)
        {
            if (s_holding)
            {
                Log("player 2 let go: a player is missing or not alive");
            }
            s_holding = false;
            s_doorFollow = false;
            s_haveLast = false;
            s_moveRequest = 0;
            return;
        }

        var p1Location = p1.Location;
        var p2Location = p2.Location;

        if (s_doorFollow && s_moveRequest == 0)
        {
            DoorFollow(p1, p2, now);
            Remember(p1, p2);
            return;
        }

        if (s_moveRequest != 0)
        {
            var request = s_moveRequest;
            s_moveRequest = 0;
            s_holding = false;
            s_doorFollow = false;
            if (request == 1)
            {
                MoveNextTo(p1, p2, 1, "T pressed");
            }
            else
            {
                MoveNextTo(p2, p1, 0, "Y pressed");
            }
            Remember(p1, p2);
            return;
        }

        var newCharacters = !s_haveLast || s_lastP1Pawn != p1.Ptr || s_lastP2Pawn != p2.Ptr;
        if (newCharacters)
        {
            // Version 2: after a map load, checkpoint reload or respawn
            var apart = Vector3.Distance(p1Location, p2Location);
            if (apart > FarDistance && !s_holding)
            {
                s_holding = true;
                s_holdSpot = p2Location;
                s_holdStart = now;
                s_holdResets = 0;
                s_lastJump = now;
                Log($"new characters (map load, checkpoint or respawn) with the players {apart:F0} units apart (player 1 at {Format(p1Location)}, {Where(p1)}); player 2 is held at {Format(s_holdSpot)} ({Where(p2)}) until player 1 has arrived");
            }
        }
        else
        {
            var p1Jump = Vector3.Distance(p1Location, s_lastP1);
            var p2Jump = Vector3.Distance(p2Location, s_lastP2);
            var apart = Vector3.Distance(p1Location, p2Location);
            if (p1Jump > JumpDistance)
            {
                if (p2Jump > JumpDistance)
                {
                    Log($"both players were moved far in one frame (P1 {p1Jump:F0}, P2 {p2Jump:F0} units); nothing to do. Now {apart:F0} apart");
                    s_holding = false;
                }
                else if (apart > FarDistance || s_holding)
                {
                    if (!s_holding)
                    {
                        s_holding = true;
                        s_holdSpot = s_lastP2;
                        s_holdStart = now;
                        s_holdResets = 0;
                        Log($"the game moved player 1 {p1Jump:F0} units in one frame (to {Format(p1Location)}, {Where(p1)}); player 2 is held at {Format(s_holdSpot)} ({Where(p2)}), {apart:F0} units away, until player 1 has arrived");
                    }
                    else
                    {
                        Log($"player 1 moved again, {p1Jump:F0} units (to {Format(p1Location)}, {Where(p1)}); still holding player 2");
                    }
                    s_lastJump = now;
                }
                else
                {
                    Log($"the game moved player 1 {p1Jump:F0} units in one frame (to {Format(p1Location)}, {Where(p1)}), but he is only {apart:F0} units from player 2; nothing to do");
                }
            }
        }

        if (s_holding)
        {
            Hold(p1, p2, now);
        }
        Remember(p1, p2);
    }

    static void Remember(Pawn p1, Pawn p2)
    {
        s_haveLast = true;
        s_lastP1Pawn = p1.Ptr;
        s_lastP2Pawn = p2.Ptr;
        s_lastP1 = p1.Location;
        s_lastP2 = p2.Location;
    }

    static void Hold(Pawn p1, Pawn p2, long now)
    {
        if (Vector3.Distance(p1.Location, p2.Location) <= FarDistance)
        {
            s_holding = false;
            Log("player 1 is back near player 2; player 2 let go");
            return;
        }
        if (now - s_lastJump > GiveUpMs)
        {
            s_holding = false;
            Log($"player 1 has not arrived {GiveUpMs / 1000} s after his last jump ({Where(p1)}, physics {p1.Physics}, hidden {p1.bHidden}); player 2 let go where he is (F3 moves him to player 1)");
            return;
        }

        if (Arrived(p1, now, out var why))
        {
            s_holding = false;
            Log($"player 1 has arrived ({Where(p1)}, physics {p1.Physics}; held {(now - s_holdStart) / 1000.0:0.0} s, player 2 put back on his spot {s_holdResets} times)");
            MoveNextTo(p1, p2, 1, "after player 1 was moved");
            return;
        }

        // Keep player 2 where he was
        if (Vector3.Distance(p2.Location, s_holdSpot) > HoldSlack)
        {
            p2.SetLocation(s_holdSpot);
            s_holdResets++;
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

    // Put one player (mover, player number moverIndex + 1) next to the other (target)
    static void MoveNextTo(Pawn target, Pawn mover, int moverIndex, string reason)
    {
        var targetName = moverIndex == 0 ? "player 2" : "player 1";
        var moverName = moverIndex == 0 ? "player 1" : "player 2";
        var p1 = target;
        var p2 = mover;
        var p1Location = p1.Location;
        var yaw = p1.Rotation.Yaw * MathF.PI / 180f;
        var forward = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        var right = new Vector3(-MathF.Sin(yaw), MathF.Cos(yaw), 0f);
        var candidates = new (string Name, Vector3 Offset)[]
        {
            ("right of", right * SideDistance),
            ("left of", -right * SideDistance),
            ("behind", -forward * SideDistance),
            ("in front of", forward * SideDistance),
        };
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
