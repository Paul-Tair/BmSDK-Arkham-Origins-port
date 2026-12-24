using System.Runtime.InteropServices;
using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - player 1 first in the game's lists (test 38).
//
// The game keeps three lists of players, and with two players player 2 was first in all of them,
// because each new entry goes in front:
//   - RGameRI.PlayerList (the player characters; [P2, P1] in every log since test 19): enemies take
//     their target player from it, and the game's after-fight refill went to player 2 (test 21);
//   - WorldInfo.ControllerList (every controller, linked through Controller.NextController): the
//     script loops "for each local player controller" walk it, and those that stop at the first
//     one reached player 2 (test 28: the Batwing's destination screen);
//   - WorldInfo.PawnList (every character, linked through Pawn.NextPawn): the same for loops over
//     characters.
// This matters more once player 2 is another character (Robin): code that takes "the first player"
// should get player 1, Batman.
//
// What this script does, every 0.25 s in a map with two players:
//   - RGameRI.PlayerList: if player 2's character comes before player 1's, the two entries are
//     swapped (nothing else in the list moves);
//   - WorldInfo.ControllerList and WorldInfo.PawnList: if player 2's controller (character) comes
//     before player 1's, player 1's is taken out of the list and put back at its start. The links are
//     changed the way the engine itself adds an entry (new entry first), so the lists stay whole;
//   - logs each change, with the order before and after, and once per map which controller the game
//     counts as its own (RGameInfo.CachedPC; left as it is).
// Nothing is changed with one player. Remove this file to switch it off.
//
// Version 2 (story play-through after test 50: at Blackgate the counter-tutorial scene, where a thug
// swings a bat and Batman blocks it, was played by player 2 instead of player 1):
//   - the scene is a level-script action (BmScript.MSeqAct_CSA_MultiTargetSpecialMove in
//     Prison_C1_Ch1, special move Anim_Level_Batman.CSA.CounterTutorialCSA01_TG) whose "Player" is a
//     level-script player variable (SeqVar_Player, "all players", the default). Such a variable is
//     filled by the game's own code (USeqVar_Player::UpdatePlayersList, +0x407E80), which walks the
//     controller list and puts each player controller at the FRONT of its list, so its list comes out
//     in the reverse order of the controller list. With the engine's own order (newest first:
//     [P2, P1]) that gives [P1, P2], but since version 1 puts player 1 first in the controller list
//     ([P1, P2]) it gave [P2, P1]: every level-script "Player" meant player 2 first.
//   - Fix: a hook on that function. After the game's own code has built the list, if player 2's
//     controller comes before player 1's, the two are swapped, so "the player" is player 1 again
//     and "all players" lists player 1 first. The rest of version 1 is unchanged.
//   - The hook is installed only if the first 16 bytes at +0x407E80 are the expected ones. It reads
//     raw pointers (players' controllers, saved every frame by OnTick); the number of swaps, and the
//     name of one variable it put in order, are logged every 10 s while swaps happen.
[Script]
public class AO_PlayerOrder : Script
{
    const int LogLimit = 200;
    static int s_logs;
    static long s_nextPoll;
    static IntPtr s_world;
    static bool s_reportedCached;
    static int s_moves;

    // USeqVar_Player::UpdatePlayersList (thiscall, no arguments): Players TArray at +0xA0 (data),
    // +0xA4 (count), +0xA8 (capacity)
    const int UpdatePlayersListOffset = 0x407E80;
    static readonly byte[] UpdatePlayersListBytes = { 0x56, 0x8B, 0xF1, 0x8B, 0x86, 0xA8, 0x00, 0x00, 0x00, 0xC7, 0x86, 0xA4, 0x00, 0x00, 0x00, 0x00 };
    const int PlayersDataOffset = 0xA0;
    const int PlayersCountOffset = 0xA4;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void UpdatePlayersListDelegate(IntPtr self);

    static UpdatePlayersListDelegate? s_updatePlayersList;
    static IntPtr s_hookP1, s_hookP2; // players' controllers, set every frame on the game thread
    static long s_listCalls, s_listSwaps, s_loggedCalls, s_loggedSwaps, s_nextHookReport;
    static string? s_swappedVariableName; // first variable put in order since the last report (named while it is in use)

    public override void Main()
    {
        Debug.Log("AO_PlayerOrder v2: loaded (player 1 kept ahead of player 2 in the game's player, controller and character lists; level-script player variables list player 1 first)");
        try
        {
            if (CodeMatches(UpdatePlayersListOffset, UpdatePlayersListBytes))
            {
                s_updatePlayersList = DetourUtil.NewDetour<UpdatePlayersListDelegate>(UpdatePlayersListOffset, UpdatePlayersListDetour);
                Debug.Log("AO_PlayerOrder: hook installed: level-script player variables (+0x407E80)");
            }
            else
            {
                Debug.Log("AO_PlayerOrder: code at +0x407E80 is not what this script expects (different game build?) - level-script player variables keep the game's order");
            }
        }
        catch (Exception e)
        {
            Debug.Log($"AO_PlayerOrder: hook not installed: {e.Message}");
        }
    }

    static unsafe bool CodeMatches(int offset, byte[] expected)
    {
        var code = (byte*)MemUtil.GetPointer(offset);
        for (var i = 0; i < expected.Length; i++)
        {
            if (code[i] != expected[i])
            {
                return false;
            }
        }
        return true;
    }

    // The game's own list, then player 1's controller put before player 2's
    static unsafe void UpdatePlayersListDetour(IntPtr self)
    {
        s_updatePlayersList!(self);
        try
        {
            s_listCalls++;
            var p1 = s_hookP1;
            var p2 = s_hookP2;
            if (self == IntPtr.Zero || p1 == IntPtr.Zero || p2 == IntPtr.Zero)
            {
                return;
            }
            var data = *(IntPtr**)((byte*)self + PlayersDataOffset);
            var count = *(int*)((byte*)self + PlayersCountOffset);
            if (data == null || count < 2 || count > 64)
            {
                return;
            }
            int i1 = -1, i2 = -1;
            for (var i = 0; i < count; i++)
            {
                if (data[i] == p1)
                {
                    i1 = i;
                }
                else if (data[i] == p2)
                {
                    i2 = i;
                }
            }
            if (i1 >= 0 && i2 >= 0 && i2 < i1)
            {
                data[i2] = p1;
                data[i1] = p2;
                s_listSwaps++;
                if (s_swappedVariableName is null)
                {
                    s_swappedVariableName = DescribeObject(self);
                }
            }
        }
        catch (Exception)
        {
            // never let an error leave the hook
        }
    }

    // Every frame: the players' controllers for the hook; every 10 s: what the hook did
    static void UpdateHookPlayers()
    {
        IntPtr p1 = IntPtr.Zero, p2 = IntPtr.Zero;
        try
        {
            var players = Game.GetEngine().GamePlayers;
            if (players.Count >= 2)
            {
                p1 = players[0]?.Actor?.Ptr ?? IntPtr.Zero;
                p2 = players[1]?.Actor?.Ptr ?? IntPtr.Zero;
            }
        }
        catch (Exception)
        {
            p1 = p2 = IntPtr.Zero;
        }
        s_hookP1 = p1;
        s_hookP2 = p2;

        var now = Environment.TickCount64;
        if (s_updatePlayersList is null || now < s_nextHookReport)
        {
            return;
        }
        s_nextHookReport = now + 10000;
        if (s_listSwaps != s_loggedSwaps)
        {
            Log($"level-script player variables: {s_listCalls - s_loggedCalls} lists built in the last 10 s, {s_listSwaps - s_loggedSwaps} put in player order (player 2 had come first); {s_listSwaps} in all; one of them: {s_swappedVariableName ?? "?"}");
            s_loggedSwaps = s_listSwaps;
            s_swappedVariableName = null;
        }
        s_loggedCalls = s_listCalls;
    }

    static unsafe string DescribeObject(IntPtr ptr)
    {
        try
        {
            var value = ptr;
            var obj = MarshalUtil.ToManaged<GameObject>(&value);
            return obj is null ? "?" : $"{obj.GetPathName()}";
        }
        catch (Exception)
        {
            return "?";
        }
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_PlayerOrder: {text}");
    }

    public override void OnTick()
    {
        UpdateHookPlayers();
        var now = Environment.TickCount64;
        if (now < s_nextPoll)
        {
            return;
        }
        s_nextPoll = now + 250;
        try
        {
            if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_world = IntPtr.Zero;
                return;
            }
            var world = Game.GetWorldInfo();
            if (world.Ptr != s_world)
            {
                s_world = world.Ptr;
                s_reportedCached = false;
            }
            var players = Game.GetEngine().GamePlayers;
            if (players.Count < 2)
            {
                return;
            }
            var c1 = players[0]?.Actor;
            var c2 = players[1]?.Actor;
            if (c1 is null || c2 is null)
            {
                return;
            }
            FixPlayerList(c1.Pawn, c2.Pawn);
            FixControllerList(world, c1, c2);
            FixPawnList(world, c1.Pawn, c2.Pawn);
            if (!s_reportedCached && gi.CachedPC is { } cached)
            {
                s_reportedCached = true;
                Log($"the game's own controller (RGameInfo.CachedPC) is {(cached.Ptr == c1.Ptr ? "P1" : cached.Ptr == c2.Ptr ? "P2" : "another controller")}");
            }
        }
        catch (Exception e)
        {
            Log($"update failed: {e.Message}");
        }
    }

    // RGameRI.PlayerList: player 1's character before player 2's
    static void FixPlayerList(Pawn? p1, Pawn? p2)
    {
        if (p1 is null || p2 is null || Game.GetGameRI() is not { } gri)
        {
            return;
        }
        var list = gri.PlayerList;
        int i1 = -1, i2 = -1;
        for (var i = 0; i < list.Count; i++)
        {
            var entry = list[i];
            if (entry is null)
            {
                continue;
            }
            if (entry.Ptr == p1.Ptr)
            {
                i1 = i;
            }
            else if (entry.Ptr == p2.Ptr)
            {
                i2 = i;
            }
        }
        if (i1 < 0 || i2 < 0 || i1 < i2)
        {
            return;
        }
        var before = DescribePlayerList(list, p1, p2);
        var first = list[i2];
        list[i2] = list[i1];
        list[i1] = first;
        Changed($"the game's player list (RGameRI.PlayerList): {before} -> {DescribePlayerList(list, p1, p2)}");
    }

    static string DescribePlayerList(TArray<RPawnPlayerCombat> list, Pawn p1, Pawn p2)
    {
        var text = new StringBuilder("[");
        for (var i = 0; i < list.Count; i++)
        {
            var entry = list[i];
            text.Append(i > 0 ? ", " : "").Append(entry is null ? "none" : entry.Ptr == p1.Ptr ? "P1" : entry.Ptr == p2.Ptr ? "P2" : "other");
        }
        return text.Append(']').ToString();
    }

    // WorldInfo.ControllerList: if player 2's controller is reached first, player 1's goes to the start
    static void FixControllerList(WorldInfo world, Controller c1, Controller c2)
    {
        Controller? previous = null;
        Controller? previousOfP1 = null;
        var foundP1 = false;
        var p2First = false;
        var steps = 0;
        for (var c = world.ControllerList; c is not null && steps < 4096; c = c.NextController, steps++)
        {
            if (c.Ptr == c2.Ptr && !foundP1)
            {
                p2First = true;
            }
            if (c.Ptr == c1.Ptr)
            {
                foundP1 = true;
                previousOfP1 = previous;
                break;
            }
            previous = c;
        }
        if (!foundP1 || !p2First || previousOfP1 is null)
        {
            return; // player 1 not in the list, already ahead of player 2, or already first
        }
        var before = DescribeControllers(world, c1, c2);
        previousOfP1.NextController = c1.NextController!; // take player 1 out
        c1.NextController = world.ControllerList;          // and put him at the start
        world.ControllerList = c1;
        Changed($"the game's controller list (WorldInfo.ControllerList): {before} -> {DescribeControllers(world, c1, c2)}");
    }

    static string DescribeControllers(WorldInfo world, Controller c1, Controller c2)
    {
        var text = new StringBuilder();
        var steps = 0;
        for (var c = world.ControllerList; c is not null && steps < 12; c = c.NextController, steps++)
        {
            text.Append(steps > 0 ? ", " : "").Append(c.Ptr == c1.Ptr ? "P1" : c.Ptr == c2.Ptr ? "P2" : c is PlayerController ? "another player controller" : "AI");
        }
        return $"[{text}{(steps >= 12 ? ", ..." : "")}]";
    }

    // WorldInfo.PawnList: if player 2's character is reached first, player 1's goes to the start
    static void FixPawnList(WorldInfo world, Pawn? p1, Pawn? p2)
    {
        if (p1 is null || p2 is null)
        {
            return;
        }
        Pawn? previous = null;
        Pawn? previousOfP1 = null;
        var foundP1 = false;
        var p2First = false;
        var steps = 0;
        for (var p = world.PawnList; p is not null && steps < 8192; p = p.NextPawn, steps++)
        {
            if (p.Ptr == p2.Ptr && !foundP1)
            {
                p2First = true;
            }
            if (p.Ptr == p1.Ptr)
            {
                foundP1 = true;
                previousOfP1 = previous;
                break;
            }
            previous = p;
        }
        if (!foundP1 || !p2First || previousOfP1 is null)
        {
            return;
        }
        var position = steps;
        previousOfP1.NextPawn = p1.NextPawn!;
        p1.NextPawn = world.PawnList;
        world.PawnList = p1;
        Changed($"the game's character list (WorldInfo.PawnList): player 1's character was at position {position + 1}, after player 2's; now first");
    }

    static void Changed(string text)
    {
        s_moves++;
        if (s_moves <= 60)
        {
            Log(text);
        }
        else if (s_moves == 61)
        {
            Log("(more changes are not logged)");
        }
    }
}
