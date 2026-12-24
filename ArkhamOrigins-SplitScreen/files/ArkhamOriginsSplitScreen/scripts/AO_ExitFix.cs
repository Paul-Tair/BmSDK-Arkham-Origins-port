using System.Runtime.InteropServices;
using BmSDK;

// Arkham Origins split-screen project - fix for the crash when leaving a map with two players
// (written for Origins).
//
// What crashed (crash report from test 5: BatmanOrigins.exe + 0x2CF409, reading address 0xCC):
// Origins' controller-rumble code (ForceFeedbackManager.PlayForceFeedbackWaveform, native code at
// BatmanOrigins.exe + 0x2CF3D0) first checks whether the game's main player controller
// (WorldInfo.Game.CachedPC, player 1) is using a gamepad, by reading that controller's PlayerInput.
// While a map is being unloaded the game shuts the controllers down one after another, player 1's
// first, which empties its PlayerInput. With two players, player 2's controller is shut down after
// that, something in its shutdown asks for a rumble, and the check reads through player 1's emptied
// PlayerInput: crash. With one player nobody is left to ask for a rumble, so the game never hits it.
// (Story mode didn't crash because the game's story exit removes player 2 before unloading.)
//
// What this does: before the game's rumble code runs, it does the same lookup itself, carefully.
// If the main controller or its PlayerInput is missing, the rumble request is skipped - the same
// result the game's own code gives when its gamepad check says no. Otherwise the game's code runs
// unchanged, so rumble during play is not affected.
//
// Safety: only installed if the first 16 bytes at that address match the Origins Steam build.
//
// Layout facts used (read from the Origins code and the BmSDK bindings):
//   BatmanOrigins.exe + 0x14F9514  the current world (global)
//   world + 0x58                   its persistent level; level + 0x2C / + 0x30 its actor list / count
//   actor list [0]                 WorldInfo; WorldInfo + 0x4CC = Game (offset 1228 in the bindings)
//   Game + 0x470                   RGameInfo.CachedPC (offset 1136); if empty the game asks the
//                                  Game object (virtual function at vtable + 0x444) instead
//   + 0x2CCD80                     the game's own "is this a player controller of the right kind" check
//   controller + 0x458             PlayerController.PlayerInput (offset 1112)
[Script]
public class AO_ExitFix : Script
{
    const int PlayWaveformOffset = 0x2CF3D0;

    static readonly byte[] ExpectedBytes = new byte[]
    {
        0xA1, 0x14, 0x95, 0x8F, 0x01, 0x56, 0x8B, 0xF1, 0x8B, 0x48, 0x58, 0x8B, 0x51, 0x2C, 0x8B, 0x02,
    };

    const int WorldGlobalOffset = 0x14F9514;
    const int ControllerCheckOffset = 0x2CCD80;
    const int WorldPersistentLevel = 0x58;
    const int LevelActorsData = 0x2C;
    const int LevelActorsCount = 0x30;
    const int WorldInfoGame = 0x4CC;
    const int GameCachedPC = 0x470;
    const int GameControllerVirtual = 0x444;
    const int ControllerPlayerInput = 0x458;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void PlayWaveformDelegate(IntPtr manager, IntPtr waveform, IntPtr instigator);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate IntPtr ControllerCheckDelegate(IntPtr obj);

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate IntPtr GameControllerDelegate(IntPtr game);

    static PlayWaveformDelegate? s_original;
    static ControllerCheckDelegate? s_controllerCheck;
    static long s_skipped;

    public override unsafe void Main()
    {
        var code = (byte*)MemUtil.GetPointer(PlayWaveformOffset);
        for (var i = 0; i < ExpectedBytes.Length; i++)
        {
            if (code[i] != ExpectedBytes[i])
            {
                Debug.Log(
                    "AO_ExitFix: code at +0x2CF3D0 is not what this fix expects "
                        + "(different game build, or the fix is already installed) - not installed"
                );
                return;
            }
        }

        s_controllerCheck = Marshal.GetDelegateForFunctionPointer<ControllerCheckDelegate>(
            MemUtil.GetIntPointer(ControllerCheckOffset)
        );
        s_original = DetourUtil.NewDetour<PlayWaveformDelegate>(PlayWaveformOffset, PlayWaveformDetour);
        Debug.Log("AO_ExitFix: installed (stops the rumble crash when a map is left with two players)");
    }

    static void PlayWaveformDetour(IntPtr manager, IntPtr waveform, IntPtr instigator)
    {
        bool safe;
        try
        {
            safe = MainControllerHasInput();
        }
        catch (Exception e)
        {
            // Our own check failed for some other reason: behave exactly as the game would
            Debug.Log($"AO_ExitFix: check failed ({e.Message}); leaving the game's code alone");
            safe = true;
        }

        if (!safe)
        {
            s_skipped++;
            if (s_skipped <= 3)
            {
                Debug.Log(
                    "AO_ExitFix: skipped a controller rumble because player 1's controller is already "
                        + $"shut down (map unloading) - this is where the game used to crash ({s_skipped})"
                );
            }
            return;
        }

        s_original!(manager, waveform, instigator);
    }

    // Repeats the lookup the game's rumble code does, checking every step for "missing"
    static unsafe bool MainControllerHasInput()
    {
        var world = *(byte**)MemUtil.GetPointer(WorldGlobalOffset);
        if (world == null)
        {
            return false;
        }
        var level = *(byte**)(world + WorldPersistentLevel);
        if (level == null)
        {
            return false;
        }
        var actors = *(byte***)(level + LevelActorsData);
        if (actors == null || *(int*)(level + LevelActorsCount) <= 0)
        {
            return false;
        }
        var worldInfo = actors[0];
        if (worldInfo == null)
        {
            return false;
        }
        var game = *(byte**)(worldInfo + WorldInfoGame);
        if (game == null)
        {
            return false;
        }

        var controller = (IntPtr)(*(byte**)(game + GameCachedPC));
        if (controller == IntPtr.Zero)
        {
            var vtable = *(IntPtr**)game;
            var getController = Marshal.GetDelegateForFunctionPointer<GameControllerDelegate>(
                vtable[GameControllerVirtual / IntPtr.Size]
            );
            controller = getController((IntPtr)game);
        }

        var checkedController = s_controllerCheck!(controller);
        if (checkedController == IntPtr.Zero)
        {
            return false;
        }
        return *(IntPtr*)((byte*)checkedController + ControllerPlayerInput) != IntPtr.Zero;
    }
}
