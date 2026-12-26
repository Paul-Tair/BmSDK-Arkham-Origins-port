using System.Runtime.InteropServices;
using BmSDK;

// Arkham Origins split-screen project - crash in the snow-footprint system (version 1, written for Origins, for 2.0).
//
// The crash (2.0 test 3, near the bridge with two players: BatmanOrigins.exe+0x79AF39, reading 0x228): every player
// controller owns an MDeformableSnowController (spawned by RPlayerController.InitializeDeformableSnowController) and
// calls its native PlayerTick(DeltaTime) each frame (+0x79DD50, reached from script through +0x88D960 and vtable
// slot 0x3F0). The controller keeps a list of the snow surfaces near its player, DeformableSnowActors (+0x1C8: data,
// count, capacity; entries of 8 bytes: MDeformableSnowActor, distance), and SortedAllocated (+0x1D4).
// PlayerTick first drops entries whose surface is gone (Actor = None, or the surface's field at +0x238 is 0), sorts,
// and so on, and last updates the surfaces (+0x79AE80, which reads Actor+0x228). But on every 32nd frame
// (GFrameCounter & 0x1F == 0) it skips straight to that last step, without the clean-up. A surface destroyed just
// before such a frame - its level unloaded, and the game emptied the entry - is then read through an empty pointer:
// crash. Here the log showed player 2's level loading and unloading levels around the bridge right before it
// (AO_Streaming), which is when surfaces are destroyed.
//
// What this does: before the game's PlayerTick, every frame, it does the game's own clean-up of
// DeformableSnowActors (removes entries whose Actor is None or whose +0x238 is 0, keeping the order) and removes
// entries with no Actor from SortedAllocated. Then the game's PlayerTick runs unchanged. Nothing else is touched.
// Safety: only installed if the first 20 bytes at +0x79DD50 match the Origins Steam build.
[Script]
public class AO_SnowFix : Script
{
    const int PlayerTickOffset = 0x79DD50;

    static readonly byte[] ExpectedBytes = new byte[]
    {
        0x83, 0xEC, 0x10, 0x33, 0xC0, 0x89, 0x04, 0x24, 0x89, 0x44, 0x24, 0x04, 0xA1, 0x18, 0x01, 0x80, 0x01, 0x83,
        0xE0, 0x1F,
    };

    const int SnowActorsArray = 0x1C8; // MDeformableSnowController.DeformableSnowActors (offset 456 in the bindings)
    const int SortedArray = 0x1D4;     // MDeformableSnowController.SortedAllocated (offset 468)
    const int EntrySize = 8;           // FSnowActorDesc: Actor, PlayerToBoundingSphereDistanceSq
    const int SurfaceKeepField = 0x238; // the game's clean-up drops entries whose surface has 0 here
    const int MaxLogLines = 20;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void PlayerTickDelegate(IntPtr controller, float deltaTime);

    static PlayerTickDelegate? s_original;
    static long s_removed;
    static int s_logLines;
    static int s_errors;

    public override unsafe void Main()
    {
        var code = (byte*)MemUtil.GetPointer(PlayerTickOffset);
        for (var i = 0; i < ExpectedBytes.Length; i++)
        {
            if (code[i] != ExpectedBytes[i])
            {
                Debug.Log("AO_SnowFix: code at +0x79DD50 is not what this fix expects (different game build) - not installed");
                return;
            }
        }
        s_original = DetourUtil.NewDetour<PlayerTickDelegate>(PlayerTickOffset, PlayerTickDetour);
        Debug.Log("AO_SnowFix v1: installed (the snow-footprint list is cleaned every frame; stops the crash at +0x79AF39)");
    }

    static unsafe void PlayerTickDetour(IntPtr controller, float deltaTime)
    {
        try
        {
            if (controller != IntPtr.Zero)
            {
                var removed = Purge((byte*)controller + SnowActorsArray, checkSurface: true)
                    + Purge((byte*)controller + SortedArray, checkSurface: false);
                if (removed > 0)
                {
                    s_removed += removed;
                    if (s_logLines < MaxLogLines)
                    {
                        s_logLines++;
                        Debug.Log($"AO_SnowFix: removed {removed} gone snow surface(s) from a snow controller's list before its update ({s_removed} in all)");
                    }
                }
            }
        }
        catch (Exception e)
        {
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_SnowFix: clean-up failed ({e.Message}); the game's update runs as usual");
            }
        }
        s_original!(controller, deltaTime);
    }

    // Removes unusable entries from a TArray of 8-byte entries, keeping the order; returns how many were removed
    static unsafe int Purge(byte* array, bool checkSurface)
    {
        var data = *(byte**)array;
        var count = *(int*)(array + 4);
        if (data == null || count <= 0)
        {
            return 0;
        }
        var kept = 0;
        for (var i = 0; i < count; i++)
        {
            var surface = *(byte**)(data + i * EntrySize);
            var keep = surface != null && (!checkSurface || *(int*)(surface + SurfaceKeepField) != 0);
            if (!keep)
            {
                continue;
            }
            if (kept != i)
            {
                *(long*)(data + kept * EntrySize) = *(long*)(data + i * EntrySize);
            }
            kept++;
        }
        *(int*)(array + 4) = kept;
        return count - kept;
    }
}
