using System.Runtime.InteropServices;
using BmSDK;

// Arkham Origins split-screen project - crash when a player character without an AI controller is checked
// against the enemies' wander points (version 1, for 2.0).
//
// The crash (2.0 test 12, player 4 as the Joker of DarkSheep's Play As The Joker mod, class
// MPawnPlayerJokerChallenge, in a fight with thugs, right after the Joker's floor takedown started):
// ACCESS_VIOLATION at BatmanOrigins.exe+0x9D530C reading 0x378. Read in the game's code:
//   - BatmanOrigins.exe+0x9D52D0 (VA 0xDD52D0) is a wander point's "can this character use me" check (thiscall,
//     one argument: the character; vtable slot 0x3F4 of RWanderPoint). When the point is switched on and free (or
//     held by that character) and the character passes a class check (+0xAA8EB0), it reads the character's
//     AIController (RPawnCharacter.AIController, +0x53C) and then that controller's +0x378 without checking it.
//   - It is called from a character's native function (+0x9BE090, reached from script through an exec function at
//     +0x899DA0, vtable slot 0x818) that goes through the GRI's WanderPoints list for the character itself, and
//     that also reads the character's AIController afterwards if a point said yes.
// The enemies all have an AI controller. The Joker's challenge class takes part of its code from the enemies'
// side, so the game ran these checks for a player's Joker, whose AIController is empty: crash. In Challenge maps
// there are no wander points, which is why it never happened there.
//
// What this does: before the game's wander-point check, if the character has no AI controller (a player's
// character), the answer is "no" (0) - the answer the check gives itself for a point that is switched off -
// without running it. Everyone with an AI controller gets the game's check unchanged. The first few times are
// logged. Safety: only installed if the first 24 bytes at +0x9D52D0 match the Origins Steam build.
[Script]
public class AO_AIFix : Script
{
    const int WanderCheckOffset = 0x9D52D0;
    const int AIControllerOffset = 0x53C; // RPawnCharacter.AIController (offset 1340 in the bindings)

    static readonly byte[] ExpectedBytes = new byte[]
    {
        0x83, 0xEC, 0x08, 0x56, 0x8B, 0xF1, 0xF6, 0x86, 0xCC, 0x01, 0x00, 0x00, 0x01, 0x75, 0x09, 0x33,
        0xC0, 0x5E, 0x83, 0xC4, 0x08, 0xC2, 0x04, 0x00,
    };

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate int WanderCheckDelegate(IntPtr wanderPoint, IntPtr character);

    static WanderCheckDelegate? s_original;
    static long s_skipped;
    static int s_logs;

    public override unsafe void Main()
    {
        var code = (byte*)MemUtil.GetPointer(WanderCheckOffset);
        for (var i = 0; i < ExpectedBytes.Length; i++)
        {
            if (code[i] != ExpectedBytes[i])
            {
                Debug.Log("AO_AIFix: code at +0x9D52D0 is not what this fix expects (different game build) - not installed");
                return;
            }
        }
        s_original = DetourUtil.NewDetour<WanderCheckDelegate>(WanderCheckOffset, WanderCheckDetour);
        Debug.Log("AO_AIFix v1: installed (a player's character without an AI controller is never offered an enemy wander point; stops the crash at +0x9D530C)");
    }

    static unsafe int WanderCheckDetour(IntPtr wanderPoint, IntPtr character)
    {
        if (character != IntPtr.Zero && *(IntPtr*)((byte*)character + AIControllerOffset) == IntPtr.Zero)
        {
            s_skipped++;
            if (s_logs < 5)
            {
                s_logs++;
                Debug.Log($"AO_AIFix: a character without an AI controller ({Describe(character)}) was checked against a wander point: answered no ({s_skipped} so far)");
            }
            return 0;
        }
        return s_original!(wanderPoint, character);
    }

    static string Describe(IntPtr character)
    {
        try
        {
            var players = Game.GetEngine().GamePlayers;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i]?.Actor?.Pawn is { } pawn && pawn.Ptr == character)
                {
                    return $"player {i + 1}'s {pawn.Class?.Name}";
                }
            }
        }
        catch (Exception)
        {
        }
        return "not a player's";
    }
}
