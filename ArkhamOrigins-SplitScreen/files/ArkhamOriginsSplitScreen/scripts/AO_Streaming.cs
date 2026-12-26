using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - open world around player 2, step 1 (written for Origins).
//
// What test 8 showed: Origins only loads the open world around player 1. When player 2 flew to
// another district, the ground there had no collision and only low-detail buildings, and player 2
// fell into the water under the map until the game's rescue pulled them back near player 1.
//
// How Origins decides what to load (from its scripts' data, same design as Arkham City):
//   - the map is divided by RLevelVolume boxes (RGameRI.LevelVolumeList);
//   - the box the player is in names the levels to load in full (its Level plus
//     OtherLevelsVisibleInfo) and the levels to show in low detail (OtherLevelLODsVisibleInfo);
//   - those go to the game as requests (RGameRI.StreamingLevels / StreamingLevelsLODs), each tagged
//     with who asked for it (Originator). A level stays loaded while anyone still requests it.
//
// What this does (the same approach as the Arkham City split-screen mod, written for Origins):
//   1. Every half second it finds the box each player is in. If player 2's box is not player 1's,
//      it adds requests for player 2's box's levels, tagged with WorldInfo as the requester (the
//      game never uses WorldInfo for this, so our requests are easy to tell apart), and removes
//      its own requests once they are no longer needed. The game's own requests are never touched.
//      F7 switches this on and off (on at start).
//   2. Player 2's character is kept from "touching" the level boxes (RLevelVolume.Touch/UnTouch).
//      Those touches are how the game decides which box is the current one; if player 2's touches
//      counted, player 2 could switch the game's current box away from player 1, dropping player
//      1's area to low detail, and an autosave taken then could store that state. Player 1's
//      touches are unchanged.
//   3. It logs which box each player is in when that changes, and what it requests or removes.
//
// Not done yet: the game also has a "late and far" clean-up that removes moving characters from
// levels far from player 1 (Arkham City's mod switches that off natively); this version only logs
// the game's own switch for it (RGameRI.bAllowLateAndFarLevelRefresh).
//
// Version 2 (after test 9, where the world loaded around player 2 but the game crashed when the
// players were far apart):
//   4. Bigger octree pools. The crash (BatmanOrigins.exe + 0x754F58, writing address 0x1C) is in
//      the function that takes a free entry from an octree's fixed-size pool (the octree is the
//      game's spatial index of everything in the world). With two areas loaded the pool ran out:
//      the free-list head was 0, the function returned no entry, and the next write crashed. The
//      pools are sized where the octree is created, at + 0x4AE329: push 0F / push 4E20h / push
//      2EE0h / call (20,000 entries and 12,000 nodes, 32 bytes each). At start-up, before any map
//      is loaded, this raises them to 50,000 entries and 30,000 nodes (about 2.5 MB more memory),
//      the same values Arkham City's split-screen mod uses at the identical call site in City.
//      The entry indices are 16-bit, so these stay well under the 65,535 limit. Only patched if
//      the 13 bytes there are exactly the expected ones.
//   5. (Removed in version 4.) Levels requested for player 2 stayed requested for 15 seconds
//      after player 2 left the box that needed them.
//   6. Each level's border list is copied out of the level box straight away (version 1 kept a
//      reference to a temporary copy and read it a moment later, which could pick up the wrong
//      borders).
//   7. Pauses ("hitches") of 250 ms or more during play are logged with what was last requested,
//      to find out whether the freezes seen in test 9 come from player 2's loading.
//   8. Version 3 (after test 10, where the game hung while player 2 flew far away): version 2
//      asked again and again for the low-detail version of levels it was still keeping in full
//      (because of the 15-second rule in 5.), adding several duplicate requests every half second.
//      Now a level wanted in full is never also asked for in low detail; before adding a request
//      the game's own list is checked for an entry of ours; duplicates of ours are removed; and if
//      our requests ever exceed 120 the loading around player 2 switches itself off and says so.
//      It also logs how many requests are ours whenever that changes, and a background check
//      appends one line to AO_Watchdog.log (next to BmSDK.log) if the game stops running frames
//      for 10 seconds, so a hang can be matched to what this script did last.
//   9. Version 4 (after test 11, where the duplicates were gone but the game still hung, with
//      36 full and 58 low-detail levels in the game's lists, ours 25 / 38): the 15-second keep
//      rule (5.) is removed, so player 2 only gets the levels of the one box player 2 is in, as in
//      version 1 (test 9 ran far without hanging). The game's memory use is logged with the
//      request counts (and every 15 s), and a guard stops adding levels for player 2 when the
//      game's address space passes 3,700 MB and releases them above 3,900 MB (Origins is a 32-bit
//      program: 4 GB at most).
//  10. Version 5 (after test 12, which hung the same way with only 25 full / 43 low-detail levels
//      in the game's lists and 2,753 MB of address space in use, so not out of memory). Loading
//      behaviour is unchanged; this version records where the game is stuck:
//        - Hang report: when the game has run no frames for 10 seconds, the background check
//          looks at the game's own threads (those started inside BatmanOrigins.exe). Each one is
//          paused for a moment, its current position and the game-code return addresses on its
//          stack are copied, and it is let go again; nothing is changed. The main game thread is
//          sampled three times, 1.5 s apart (the same spot each time = waiting for something;
//          moving spots = stuck in a loop). Results go to AO_Watchdog.log.
//        - Level states: the game's streaming levels (WorldInfo.StreamingLevels) are checked ten
//          times a second and changes are logged (loading, loaded, visible, unloading), with a
//          time stamp t= in seconds. The hang report lists the levels that were still changing.
//        - The last 25 request and level changes, and whether this script's own code was running
//          on the game thread when it stopped, are added to the hang report.
//  11. Version 6 (after test 13, whose hang report showed the cause). The game thread was looping
//      inside the octree's search (BatmanOrigins.exe + 0x753000 calling the box test at + 0x7512F0,
//      three samples at three different spots of it), so the octree's tree of nodes had a loop in
//      it. Why: each node stores its parent as (parent index x 4) + child slot in a 16-bit field
//      (+ 0x752C72 to + 0x752C7A write it; + 0x752E32 and + 0x752FDC read it back with "shr 2").
//      So only node numbers below 16,384 can be stored as a parent. Version 2 raised
//      the node pool to 30,000; once player 2's areas pushed the game past 16,384 nodes, parents
//      were recorded wrongly, emptied nodes were unlinked from the wrong parent and reused while
//      still in the tree, and the search went round in circles. The original 12,000 never reached
//      the limit. Now:
//        - the node pool is 16,384 (the most the parent field can hold); the entry pool stays at
//          50,000 (entry numbers are stored in full 16-bit fields, and running out of entries is
//          what crashed test 9). Running out of nodes is harmless: the game's insert code then
//          keeps the entry in the existing node instead of splitting it (+ 0x752C1F);
//        - every 2 seconds the script counts the free nodes and entries of the world's octree
//          (UWorld + 0x130, checked by its vtable) and logs the use; if fewer than 3,000 entries
//          are free it adds no new levels for player 2, and below 1,000 it releases player 2's
//          levels, so the test 9 crash can't come back;
//        - the pool patch also accepts a game already patched by version 2-5 (in memory only).
//  12. Version 7 (after test 14: no freezes, player 2 flew from the Industrial District to the end
//      of Park Row). The level log showed that no level was ever unloaded: dropping our request by
//      removing our entry from the game's list leaves the level loaded and visible, so everything
//      player 2 flew past stayed in memory (address space 2,134 to 2,921 MB, octree entries 6,297
//      to 23,118 in two minutes), and F7 changed nothing. Now:
//        - when no one else (the game, for player 1) still asks for a level, our request is
//          dropped with the game's own RemoveStreamingLevelRequest / RemoveStreamingLevelLODRequest
//          with UnloadLevel = true, so the game unloads it. If someone else still asks for it, only
//          our entry is removed, as before. If the game's function leaves our entry in place, it is
//          removed directly and that is logged;
//        - the game's own calls to those two functions are logged (who asked, which level, unload
//          or not), to learn how the game drops levels when player 1 moves between boxes, and to
//          check that player 1 leaving an area doesn't unload what player 2 still needs.
//  13. Version 8 (after test 15: unloading works, memory stayed about 2.6 to 2.75 GB and octree
//      entries went up and down; player 1 flew from OldGotham_C3 to A1 while player 2 stayed in C3,
//      and player 2's area held). Two findings:
//        - the logging redirects of version 7 never fired, not even for this script's own calls:
//          RemoveStreamingLevelRequest / RemoveStreamingLevelLODRequest are native functions, which
//          redirects can't see. They are removed again;
//        - when player 1 left C3 (t=292), the game dropped C3's own set straight away (OldGotham_RC4,
//          C6 and the low-detail C7 and RC3 unloaded) before this script saw player 1 in another box
//          (t=295.7) and asked for them for player 2; they were back by t=298.8. For those few
//          seconds part of player 2's surroundings was missing. While our requests existed (t=299
//          to 396), none of them were unloaded by the game. So now player 2's box levels are always
//          requested, also while both players are in the same box; then they are already ours when
//          player 1 leaves, and nothing player 2 needs is ever dropped;
//        - RemoveStreamingLevelLODRequest unloads the low-detail level but leaves our entry in the
//          list (every time); the entry is removed directly, as in version 7, now without a note
//          each time.
//  14. Version 9 (after test 19: four long pauses of 3.6 to 19.6 s in mid-game, one caught by the
//      hang report: the game thread was waiting inside the engine tick, and the game's rendering
//      thread was running in d3d9.dll, not waiting). The report sampled the other threads only once,
//      which can't tell a busy thread from a stuck one. Threads that are running code (not inside a
//      Windows wait) are now sampled twice more, 1.5 s apart. Nothing else changed.
//  15. Version 10 (after test 21: after a Batwing fast travel player 1 arrived, player 2 stayed
//      behind, and from that moment the log showed player 2 in no level box; this script then asked
//      for nothing for him, so his area was never loaded again). Now, while player 2 is in no level
//      box, the levels of the last box he was in are still asked for (if that box still exists), and
//      the status line says so. Moving player 2 along with player 1 is done by AO_Travel.cs.
//  16. Version 11 (test 22: one report of 22 s without frames, which you did not notice as a freeze;
//      the game thread was in d3d9.dll and then in Windows' window functions): the watchdog line now
//      also says whether the game's window was in front, which other program's window was, and
//      whether the game's window was minimised, so time spent in another window can be told from a
//      real freeze. Nothing else changed.
//  17. Version 12 (test 23: the frame rate felt lower): every 30 s one "[fps]" line gives the frames
//      per second over that time (pauses of 250 ms or more left out and counted separately), the
//      slowest frame, the share of frames slower than 33 ms (under 30 fps) and 50 ms (under 20 fps),
//      the time this script used, and how far apart the players are, so frame rates can be compared
//      between tests and places. The level-state check runs every 0.5 s instead of every 0.1 s.
//  18. Version 13 (test 30; target: no frame slower than 1/60 s with two players): the [fps] line also
//      gives the share and number of frames slower than 16.7 ms (under 60 fps).
//  19. Version 14 (2.0, players 3 and 4): the world is loaded around every extra player (players 2, 3 and 4), not
//      only player 2: each one's level box (or, while he is in none, the last box he was in) is found every half
//      second, and the levels of all those boxes together are requested (a level two players need is asked for
//      once). The safety limits are the same (120 requests of ours, octree and memory guards), so with players in
//      three or four districts the guards may stop adding levels sooner; the log says so. Only player 1's touches
//      of the level boxes reach the game, as before. The status line names each player's box, and the [fps] line
//      gives the greatest distance between player 1 and another player.
[Script]
public class AO_Streaming : Script
{
    const int UpdateIntervalMs = 500;
    const int LevelCheckIntervalMs = 500; // version 12: was 100
    const int LogLimit = 1000;
    const int LevelLogLimit = 2000;
    const int HitchMs = 250;
    const int HitchLogLimit = 40;
    const int MaxOurRequests = 120;
    const int MemoryHoldMb = 3700;
    const int MemoryStopMb = 3900;
    const int CountLogLimit = 400;
    const int RecentEventCount = 25;

    // Octree pool sizes, pushed as arguments where the octree is created
    const int OctreeCallSiteOffset = 0x4AE329;
    // Expected there: 6A 0F / 68 <entries> / 68 <nodes> / E8 (push 0Fh, push entries, push nodes, call)
    const int OctreeElements = 50000; // was 20,000 (0x4E20)
    const int OctreeNodes = 16384; // was 12,000 (0x2EE0). Not more: a node's parent is stored as index x 4 in 16 bits
    const int OctreeVtableOffset = 0x11CF748; // the octree class's vtable (VA 0x15CF748)
    const int GWorldOffset = 0x14F9514;
    const int EntriesHoldFree = 3000;
    const int EntriesStopFree = 1000;
    const int OctreeCheckIntervalMs = 2000;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate int VirtualProtectDelegate(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);

    static long s_lastTick;
    static long s_startTick;
    static int s_hitchLogs;
    static string s_lastRequestNote = "none yet";
    static string s_lastCounts = "";
    static string s_loggedCounts = "";
    static int s_countLogs;
    static bool s_watchdogStarted;
    static bool s_stallLogged;
    static int s_memoryState;
    static bool s_holdNewRequests;
    static long s_nextOctreeCheck;
    static int s_octreeState;
    static bool s_octreeNodesFullLogged;
    static string s_octreeText = "octree not read yet";
    static int s_fallbackLogs;

    static int s_octreeEntriesFree = int.MaxValue;
    static long s_nextMemoryLog;
    static long s_lastRequestAt;

    static bool s_loadAroundP2 = true;
    static long s_nextUpdate;
    static long s_nextLevelCheck;
    static string s_lastStatus = "";
    // Version 10: the last level box player 2 was in, used while he is in none (version 14: each player's; index = player number - 1)
    static readonly RLevelVolume?[] s_lastVolumes = new RLevelVolume?[4];
    static int s_touchSkipsLogged;
    static int s_requestLogs;
    static int s_levelLogs;
    static bool s_errorLogged;
    static bool s_levelErrorLogged;

    // What this script was doing on the game thread (shown in the hang report)
    static volatile int s_stage;

    // Recent changes and levels still changing, kept as finished strings for the background check
    static readonly Queue<string> s_recentEvents = new();
    static volatile string s_recentText = "";
    static volatile string s_levelsChanging = "";
    static readonly Dictionary<IntPtr, int> s_levelStates = new();

    // The game's used address space (reserved + committed) and committed memory, in MB
    static long ProcessMemoryMb()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return process.VirtualMemorySize64 / (1024 * 1024);
    }

    static long CommittedMb()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return process.PrivateMemorySize64 / (1024 * 1024);
    }

    public override void Main()
    {
        Debug.Log("AO_Streaming v14: loaded (loads the world around every extra player, up to 4 players, also his last level box while he is in none; F7 = on/off, on at start; hang report on; frame rate every 30 s)");
        try
        {
            Debug.Log($"AO_Streaming: hang report: {HangReport.Init()}");
        }
        catch (Exception e)
        {
            Debug.Log($"AO_Streaming: hang report could not be set up ({e.Message}) - only the one-line note will be written");
        }
        StartWatchdog();
        try
        {
            PatchOctreePools();
        }
        catch (Exception e)
        {
            Debug.Log($"AO_Streaming: octree pool patch failed ({e.Message}) - not applied");
        }
    }

    static string Stamp(long now) => $"t={(now - s_startTick) / 1000.0:0.0}";

    static void AddEvent(string text)
    {
        s_recentEvents.Enqueue($"{Stamp(Environment.TickCount64)} {text}");
        while (s_recentEvents.Count > RecentEventCount)
        {
            s_recentEvents.Dequeue();
        }
        s_recentText = string.Join(Environment.NewLine + "    ", s_recentEvents);
    }

    static string StageText(int stage) =>
        stage switch
        {
            0 => "not running",
            1 => "running (AO_Streaming frame check)",
            2 => "running (AO_Streaming: finding level boxes)",
            3 => "running (AO_Streaming: changing full-detail requests)",
            4 => "running (AO_Streaming: changing low-detail requests)",
            5 => "running (AO_Streaming: reading level states)",
            10 => "running (AO_Streaming: level-box touch check)",
            _ => $"stage {stage}",
        };

    // If the game stops running its frames for 10 seconds (a long loading screen, or a hang), a
    // background thread appends a report to AO_Watchdog.log (next to BmSDK.log) with the last
    // things this script did and, from version 5, where the game's threads are.
    static void StartWatchdog()
    {
        if (s_watchdogStarted)
        {
            return;
        }
        s_watchdogStarted = true;
        var thread = new Thread(() =>
        {
            while (true)
            {
                Thread.Sleep(2000);
                var last = s_lastTick;
                var stalled = last != 0 ? Environment.TickCount64 - last : 0;
                if (stalled >= 10000 && !s_stallLogged && s_lastStatus.Length > 0)
                {
                    s_stallLogged = true;
                    var path = Path.Combine(Environment.CurrentDirectory, "AO_Watchdog.log");
                    var stage = s_stage;
                    // Its own file: BmSDK.log is written by the game thread, and two threads
                    // writing to it at once could break it
                    Append(
                        path,
                        $"{DateTime.Now:HH:mm:ss} no game frames for {stalled / 1000} s (a loading screen, or the game is stuck), "
                            + $"last frame at {Stamp(last)}. "
                            + $"Last request change: {s_lastRequestNote}, {(Environment.TickCount64 - s_lastRequestAt) / 1000} s ago. "
                            + $"{s_lastCounts}; memory now {SafeMemory()}. {s_lastStatus}"
                    );
                    Append(path, $"  windows: {ForegroundText()}");
                    Append(path, $"  this script's code on the game thread: {StageText(stage)}");
                    Append(path, $"  levels still changing at the last check: {(s_levelsChanging.Length > 0 ? s_levelsChanging : "none")}");
                    Append(path, $"  last changes:{Environment.NewLine}    {s_recentText}");
                    try
                    {
                        HangReport.Write(path);
                    }
                    catch (Exception e)
                    {
                        Append(path, $"  hang report failed: {e.Message}");
                    }
                    Append(path, "  (end of report)");
                }
            }
        })
        {
            IsBackground = true,
            Name = "AO_Streaming watchdog",
        };
        thread.Start();
    }

    // Version 11: which window is in front (for the watchdog line)
    static unsafe string ForegroundText()
    {
        try
        {
            var user32 = NativeLibrary.Load("user32.dll");
            var getForegroundWindow = (delegate* unmanaged[Stdcall]<IntPtr>)NativeLibrary.GetExport(user32, "GetForegroundWindow");
            var getWindowThreadProcessId = (delegate* unmanaged[Stdcall]<IntPtr, uint*, uint>)NativeLibrary.GetExport(user32, "GetWindowThreadProcessId");
            var isIconic = (delegate* unmanaged[Stdcall]<IntPtr, int>)NativeLibrary.GetExport(user32, "IsIconic");
            var own = (uint)Environment.ProcessId;
            var window = getForegroundWindow();
            string front;
            if (window == IntPtr.Zero)
            {
                front = "no window in front";
            }
            else
            {
                uint pid = 0;
                getWindowThreadProcessId(window, &pid);
                if (pid == own)
                {
                    front = "the game's window is in front";
                }
                else
                {
                    var name = "";
                    try
                    {
                        name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;
                    }
                    catch (Exception)
                    {
                    }
                    front = $"another program's window is in front ({(name.Length > 0 ? name : "process " + pid)})";
                }
            }
            var main = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            var minimised = main != IntPtr.Zero && isIconic(main) != 0;
            return $"{front}; game window minimised: {(main == IntPtr.Zero ? "unknown" : minimised ? "yes" : "no")}";
        }
        catch (Exception e)
        {
            return $"unknown ({e.Message})";
        }
    }

    static void Append(string path, string line)
    {
        try
        {
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch (Exception)
        {
            // nothing else to do here
        }
    }

    static string SafeMemory()
    {
        try
        {
            return $"{ProcessMemoryMb()} MB address space, {CommittedMb()} MB committed";
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    static unsafe void PatchOctreePools()
    {
        var code = (byte*)MemUtil.GetPointer(OctreeCallSiteOffset);
        var opcodesMatch =
            code[0] == 0x6A && code[1] == 0x0F && code[2] == 0x68 && code[7] == 0x68 && code[12] == 0xE8;
        var elements = *(int*)(code + 3);
        var nodes = *(int*)(code + 8);
        if (opcodesMatch && elements == OctreeElements && nodes == OctreeNodes)
        {
            Debug.Log("AO_Streaming: octree pools already set");
            return;
        }
        // Accept the original values, or the values of versions 2-5 (50,000 / 30,000)
        var knownValues = (elements == 20000 && nodes == 12000) || (elements == 50000 && nodes == 30000);
        if (!opcodesMatch || !knownValues)
        {
            Debug.Log("AO_Streaming: octree pool call site is not what this script expects - pools not changed");
            return;
        }

        var kernel32 = NativeLibrary.Load("kernel32.dll");
        var virtualProtect = Marshal.GetDelegateForFunctionPointer<VirtualProtectDelegate>(
            NativeLibrary.GetExport(kernel32, "VirtualProtect")
        );
        const uint PageExecuteReadWrite = 0x40;
        if (virtualProtect((IntPtr)code, (UIntPtr)13, PageExecuteReadWrite, out var oldProtect) == 0)
        {
            Debug.Log("AO_Streaming: could not make the octree call site writable - pools not enlarged");
            return;
        }
        *(int*)(code + 3) = OctreeElements;
        *(int*)(code + 8) = OctreeNodes;
        virtualProtect((IntPtr)code, (UIntPtr)13, oldProtect, out _);
        Debug.Log($"AO_Streaming: octree pools set to {OctreeElements} entries / {OctreeNodes} nodes (were {elements} / {nodes}; the game's own values are 20000 / 12000)");
    }

    public override void OnEnterGame()
    {
        s_lastStatus = "";
        s_errorLogged = false;
        s_levelStates.Clear();
    }

    public override void OnKeyDown(Keys key)
    {
        if (key != Keys.F7)
        {
            return;
        }
        s_loadAroundP2 = !s_loadAroundP2;
        Debug.Log($"AO_Streaming: {Stamp(Environment.TickCount64)} loading around player 2 switched {(s_loadAroundP2 ? "ON" : "OFF")} (F7)");
        AddEvent($"F7: loading around player 2 {(s_loadAroundP2 ? "ON" : "OFF")}");
        s_nextUpdate = 0;
    }

    public override void OnTick()
    {
        s_stage = 1;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            Tick();
        }
        finally
        {
            s_stage = 0;
            var ended = System.Diagnostics.Stopwatch.GetTimestamp();
            s_fpsOwnTicks += ended - started;
            try
            {
                CountFrame(started);
            }
            catch (Exception e)
            {
                if (!s_fpsErrorLogged)
                {
                    s_fpsErrorLogged = true;
                    Debug.Log($"AO_Streaming: frame rate count failed: {e.Message}");
                }
            }
        }
    }

    // ---------------------------------------------------------------- version 12: frame rate

    const long FpsWindowMs = 30000;
    static long s_fpsLastFrame, s_fpsWindowStart, s_fpsFrames, s_fpsFrameTicks, s_fpsMaxTicks, s_fpsOver17, s_fpsOver33, s_fpsOver50, s_fpsPauses, s_fpsOwnTicks;
    static bool s_fpsErrorLogged;

    static void CountFrame(long now)
    {
        var frequency = System.Diagnostics.Stopwatch.Frequency;
        if (s_fpsLastFrame == 0)
        {
            s_fpsLastFrame = now;
            s_fpsWindowStart = now;
            return;
        }
        var delta = now - s_fpsLastFrame;
        s_fpsLastFrame = now;
        if (delta >= frequency / 4)
        {
            s_fpsPauses++; // 250 ms or more: loading or a pause, already logged as a hitch
        }
        else
        {
            s_fpsFrames++;
            s_fpsFrameTicks += delta;
            s_fpsMaxTicks = Math.Max(s_fpsMaxTicks, delta);
            if (delta * 60 > frequency) // longer than 1/60 s
            {
                s_fpsOver17++;
            }
            if (delta * 1000 > 33 * frequency)
            {
                s_fpsOver33++;
            }
            if (delta * 1000 > 50 * frequency)
            {
                s_fpsOver50++;
            }
        }
        if ((now - s_fpsWindowStart) * 1000 < FpsWindowMs * frequency)
        {
            return;
        }
        var ms = 1000.0 / frequency;
        var frames = Math.Max(1, s_fpsFrames);
        var average = s_fpsFrameTicks * ms / frames;
        var players = Game.GetEngine().GamePlayers;
        var apart = "";
        if (players.Count > 1 && players[0].Actor?.Pawn is { } p1)
        {
            // Version 14: the greatest distance from player 1 to another player
            var farthest = -1f;
            for (var k = 1; k < players.Count; k++)
            {
                if (players[k]?.Actor?.Pawn is { } other)
                {
                    farthest = Math.Max(farthest, System.Numerics.Vector3.Distance(p1.Location, other.Location));
                }
            }
            if (farthest >= 0f)
            {
                apart = players.Count > 2 ? $"; farthest player {farthest:F0} units from P1" : $"; players {farthest:F0} units apart";
            }
        }
        var windowSeconds = (now - s_fpsWindowStart) * ms / 1000.0;
        Debug.Log(
            $"AO_Streaming: {Stamp(Environment.TickCount64)} [fps] last {windowSeconds:F0} s: {(s_fpsFrames > 0 ? 1000.0 / average : 0):F1} fps on average ({average:F1} ms a frame), "
                + $"slowest {s_fpsMaxTicks * ms:F0} ms, slower than 16.7 ms (under 60 fps) {100.0 * s_fpsOver17 / frames:F2}% ({s_fpsOver17} frames), slower than 33 ms {100.0 * s_fpsOver33 / frames:F1}%, slower than 50 ms {100.0 * s_fpsOver50 / frames:F1}%, "
                + $"pauses of 250 ms or more {s_fpsPauses}; this script {s_fpsOwnTicks * ms:F0} ms{apart}"
        );
        s_fpsWindowStart = now;
        s_fpsFrames = s_fpsFrameTicks = s_fpsMaxTicks = s_fpsOver17 = s_fpsOver33 = s_fpsOver50 = s_fpsPauses = s_fpsOwnTicks = 0;
    }

    static void Tick()
    {
        var now = Environment.TickCount64;
        if (s_startTick == 0)
        {
            s_startTick = now;
            HangReport.NoteGameThread();
        }
        var gap = s_lastTick == 0 ? 0 : now - s_lastTick;
        s_lastTick = now;
        if (s_stallLogged)
        {
            s_stallLogged = false;
            Debug.Log($"AO_Streaming: {Stamp(now)} [watchdog] game frames resumed after {gap / 1000.0:0.0} s");
        }
        if (gap >= HitchMs && gap < 20000 && s_lastStatus.Length > 0 && s_hitchLogs < HitchLogLimit)
        {
            s_hitchLogs++;
            var ago = s_lastRequestAt == 0 ? "" : $", {(now - gap - s_lastRequestAt) / 1000.0:0.0} s before the pause";
            Debug.Log($"AO_Streaming: {Stamp(now)} [hitch] the game paused for {gap} ms. Last request change: {s_lastRequestNote}{ago}. {s_lastStatus}");
            AddEvent($"pause of {gap} ms");
        }

        if (now >= s_nextLevelCheck)
        {
            s_nextLevelCheck = now + LevelCheckIntervalMs;
            s_stage = 5;
            try
            {
                TrackLevels(now);
            }
            catch (Exception e)
            {
                if (!s_levelErrorLogged)
                {
                    s_levelErrorLogged = true;
                    Debug.Log($"AO_Streaming: reading level states failed: {e.Message}");
                }
            }
            s_stage = 1;
        }

        if (now < s_nextUpdate)
        {
            return;
        }
        s_nextUpdate = now + UpdateIntervalMs;

        try
        {
            s_stage = 2;
            Update();
        }
        catch (Exception e)
        {
            if (!s_errorLogged)
            {
                s_errorLogged = true;
                Debug.Log($"AO_Streaming: update failed: {e.Message}");
            }
        }
    }

    // ---------------------------------------------------------------- level states (version 5)

    const int StateLoaded = 1;
    const int StateVisible = 2;
    const int StateLoading = 4;
    const int StateUnloading = 8;
    const int StateWantLoaded = 16;
    const int StateWantVisible = 32;
    const int StateBlocking = 64;

    static string LoadText(int state) =>
        (state & StateLoading) != 0 ? "loading"
        : (state & StateUnloading) != 0 ? "unloading"
        : (state & StateVisible) != 0 ? "visible"
        : (state & StateLoaded) != 0 ? "loaded (not shown yet)"
        : "not loaded";

    static string WantText(int state) =>
        (state & StateWantVisible) != 0 ? "visible" : (state & StateWantLoaded) != 0 ? "loaded" : "not loaded";

    static void TrackLevels(long now)
    {
        if (Game.GetGameInfo().IsFrontend())
        {
            s_levelStates.Clear();
            s_levelsChanging = "";
            return;
        }
        var levels = Game.GetWorldInfo().StreamingLevels;
        List<string>? changes = null;
        var changing = new StringBuilder();
        var changingCount = 0;
        for (var i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            if (level is null)
            {
                continue;
            }
            var state =
                (level.LoadedLevel is not null ? StateLoaded : 0)
                | (level.bIsVisible ? StateVisible : 0)
                | (level.bHasLoadRequestPending ? StateLoading : 0)
                | (level.bHasUnloadRequestPending ? StateUnloading : 0)
                | (level.bShouldBeLoaded ? StateWantLoaded : 0)
                | (level.bShouldBeVisible ? StateWantVisible : 0)
                | (level.bShouldBlockOnLoad ? StateBlocking : 0);
            var blocking = (state & StateBlocking) != 0 ? " [game waits for it]" : "";
            if (s_levelStates.TryGetValue(level.Ptr, out var old) && (old & 15) != (state & 15))
            {
                changes ??= new List<string>();
                changes.Add($"{level.PackageName} {LoadText(state)}{blocking}");
            }
            s_levelStates[level.Ptr] = state;

            var loaded = (state & StateLoaded) != 0;
            var visible = (state & StateVisible) != 0;
            var wantLoaded = (state & (StateWantLoaded | StateWantVisible)) != 0;
            var wantVisible = (state & StateWantVisible) != 0;
            if ((state & (StateLoading | StateUnloading)) != 0 || loaded != wantLoaded || visible != wantVisible)
            {
                changingCount++;
                if (changingCount <= 40)
                {
                    if (changing.Length > 0)
                    {
                        changing.Append("; ");
                    }
                    changing.Append($"{level.PackageName} {LoadText(state)}, wanted {WantText(state)}{blocking}");
                }
            }
        }
        if (changingCount > 40)
        {
            changing.Append($"; and {changingCount - 40} more");
        }
        s_levelsChanging = changing.ToString();

        if (changes is not null)
        {
            var text = string.Join("; ", changes);
            AddEvent($"levels: {text}");
            s_levelLogs++;
            if (s_levelLogs <= LevelLogLimit)
            {
                Debug.Log($"AO_Streaming: {Stamp(now)} levels: {text}");
            }
            else if (s_levelLogs == LevelLogLimit + 1)
            {
                Debug.Log("AO_Streaming: (further level changes not logged)");
            }
        }
    }

    // ---------------------------------------------------------------- requests around player 2

    static void Update()
    {
        if (Game.GetGameInfo().IsFrontend())
        {
            return;
        }
        var gri = Game.GetGameRI();
        var originator = Game.GetWorldInfo();
        if (gri.LevelStreamingLocked || gri.LevelStreamingInitialising || gri.LevelVolumeList.Count == 0)
        {
            return; // loading, or a map without level boxes (Challenge maps)
        }

        var players = Game.GetEngine().GamePlayers;
        var p1Pawn = players.Count > 0 ? players[0].Actor?.Pawn : null;
        var p1Volume = p1Pawn is not null && p1Pawn.Health > 0 ? FindVolume(gri, p1Pawn) : null;

        // Version 14: each extra player's level box; version 10's rule for each: while he is in no level box, his
        // last box's levels are still asked for
        var status = new System.Text.StringBuilder($"P1 in {Describe(p1Volume)}");
        var events = new System.Text.StringBuilder($"P1 box {(p1Volume is null ? "none" : p1Volume.Level.ToString())}");
        var requestVolumes = new List<RLevelVolume>();
        for (var k = 1; k < s_lastVolumes.Length; k++)
        {
            var pawn = k < players.Count ? players[k]?.Actor?.Pawn : null;
            var volume = pawn is not null && pawn.Health > 0 ? FindVolume(gri, pawn) : null;
            RLevelVolume? requestVolume = volume;
            if (pawn is null)
            {
                s_lastVolumes[k] = null;
            }
            else if (volume is not null)
            {
                s_lastVolumes[k] = volume;
            }
            else if (s_lastVolumes[k] is { } last)
            {
                if (StillListed(gri, last))
                {
                    requestVolume = last;
                }
                else
                {
                    s_lastVolumes[k] = null;
                }
            }
            if (k >= players.Count)
            {
                continue;
            }
            status.Append($"; P{k + 1} in {Describe(volume)}");
            if (volume is null && requestVolume is not null)
            {
                status.Append($" (still asking for his last box {requestVolume.Level})");
            }
            events.Append($", P{k + 1} box {(volume is null ? "none" : volume.Level.ToString())}");
            if (requestVolume is not null && !requestVolumes.Any(v => v.Ptr == requestVolume.Ptr))
            {
                requestVolumes.Add(requestVolume);
            }
        }
        if (players.Count < 2)
        {
            status.Append("; (no player 2)");
        }
        status.Append($"; game's current box {Describe(gri.CurrentLevelVolume)}; late/far clean-up allowed={gri.bAllowLateAndFarLevelRefresh}");
        var statusText = status.ToString();
        if (statusText != s_lastStatus)
        {
            s_lastStatus = statusText;
            Debug.Log($"AO_Streaming: {Stamp(Environment.TickCount64)} {statusText}");
            AddEvent(events.ToString());
        }

        var desiredFull = new Dictionary<string, Request>(StringComparer.OrdinalIgnoreCase);
        var desiredLod = new Dictionary<string, Request>(StringComparer.OrdinalIgnoreCase);
        // The extra players' box levels are always requested (version 8), also when player 1 is in the same
        // box: then they stay loaded the moment player 1 leaves
        if (s_loadAroundP2)
        {
            foreach (var requestVolume in requestVolumes)
            {
                AddDesired(desiredFull, requestVolume.Level, null, 0f);
                foreach (var info in requestVolume.OtherLevelsVisibleInfo)
                {
                    AddDesired(desiredFull, info.LevelName, info.Borders, info.RoadHeight);
                }
                foreach (var info in requestVolume.OtherLevelLODsVisibleInfo)
                {
                    AddDesired(desiredLod, info.LevelName, info.Borders, info.RoadHeight);
                }
            }
        }

        // A level wanted in full is never also asked for in low detail.
        foreach (var key in desiredFull.Keys)
        {
            desiredLod.Remove(key);
        }

        // Safety: remove any duplicate entries of ours, and stop altogether if our entries ever
        // grow far beyond what one level box needs
        var removed = RemoveDuplicates(gri.StreamingLevels, originator) + RemoveDuplicates(gri.StreamingLevelsLODs, originator);
        if (removed > 0)
        {
            Debug.Log($"AO_Streaming: removed {removed} duplicate request(s) of ours");
        }
        var ourCount = CountOurs(gri.StreamingLevels, originator) + CountOurs(gri.StreamingLevelsLODs, originator);
        if (ourCount > MaxOurRequests)
        {
            Debug.Log($"AO_Streaming: SAFETY STOP: {ourCount} requests of ours (limit {MaxOurRequests}); loading around player 2 switched off");
            s_loadAroundP2 = false;
            desiredFull.Clear();
            desiredLod.Clear();
        }

        // Octree guard (version 6): running out of octree entries crashes the game (test 9), so
        // stop adding levels for player 2 when few are left, and release them when very few are
        var octreeNow = Environment.TickCount64;
        if (octreeNow >= s_nextOctreeCheck)
        {
            s_nextOctreeCheck = octreeNow + OctreeCheckIntervalMs;
            CheckOctree();
        }
        var octreeState = s_octreeEntriesFree < EntriesStopFree ? 2 : s_octreeEntriesFree < EntriesHoldFree ? 1 : 0;
        if (octreeState != s_octreeState)
        {
            s_octreeState = octreeState;
            Debug.Log(
                octreeState switch
                {
                    2 => $"AO_Streaming: OCTREE STOP: only {s_octreeEntriesFree} octree entries free; releasing player 2's levels",
                    1 => $"AO_Streaming: octree entries low ({s_octreeEntriesFree} free); no new levels for player 2 until more are free",
                    _ => $"AO_Streaming: octree entries back to {s_octreeEntriesFree} free",
                }
            );
        }
        if (octreeState == 2)
        {
            desiredFull.Clear();
            desiredLod.Clear();
        }

        // Memory guard: Origins is a 32-bit program (up to 4 GB of address space). If the game's
        // address space gets close to that, stop asking for more for player 2.
        var memoryMb = ProcessMemoryMb();
        if (memoryMb >= MemoryStopMb)
        {
            if (s_memoryState != 2)
            {
                s_memoryState = 2;
                Debug.Log($"AO_Streaming: MEMORY STOP: the game uses {memoryMb} MB of address space (limit {MemoryStopMb}); releasing player 2's levels");
            }
            desiredFull.Clear();
            desiredLod.Clear();
        }
        else if (memoryMb >= MemoryHoldMb)
        {
            if (s_memoryState != 1)
            {
                s_memoryState = 1;
                Debug.Log($"AO_Streaming: memory high ({memoryMb} MB of address space, hold limit {MemoryHoldMb}); no new levels for player 2 until it drops");
            }
            s_holdNewRequests = true;
        }
        else
        {
            if (s_memoryState != 0)
            {
                Debug.Log($"AO_Streaming: memory back to {memoryMb} MB");
            }
            s_memoryState = 0;
            s_holdNewRequests = false;
        }
        if (octreeState != 0)
        {
            s_holdNewRequests = true;
        }

        // Our current requests. Adding a full request also creates a low-detail entry for the same
        // level, which belongs to the full request, so it isn't counted as a separate one.
        var ourFull = CollectOurs(gri.StreamingLevels, originator);
        var ourLod = CollectOurs(gri.StreamingLevelsLODs, originator);
        foreach (var key in ourFull.Keys)
        {
            ourLod.Remove(key);
        }

        s_stage = 3;
        Sync(gri, originator, ourFull, desiredFull, lod: false);
        s_stage = 4;
        Sync(gri, originator, ourLod, desiredLod, lod: true);
        s_stage = 2;

        var counts =
            $"requests: ours {CountOurs(gri.StreamingLevels, originator)} full / {CountOurs(gri.StreamingLevelsLODs, originator)} low-detail; "
            + $"game's lists {gri.StreamingLevels.Count} full / {gri.StreamingLevelsLODs.Count} low-detail";
        s_lastCounts = $"{counts}; memory {memoryMb} MB; {s_octreeText}";
        var now = Environment.TickCount64;
        if ((counts != s_loggedCounts || now >= s_nextMemoryLog) && s_countLogs < CountLogLimit)
        {
            s_loggedCounts = counts;
            s_nextMemoryLog = now + 15000;
            s_countLogs++;
            Debug.Log($"AO_Streaming: {Stamp(now)} {counts}; game's address space {memoryMb} MB, committed {CommittedMb()} MB; {s_octreeText}");
        }
    }

    // Counts the free nodes and entries of the world's octree by walking its two free lists.
    // Layout (from the game's code): +0x4 node array, +0x8 entry array (32 bytes each), +0x84 node
    // count, +0x88 first free node (next at node +0xE), +0x8A entry count, +0x8E first free entry
    // (next at entry +0x1C). Index 0 means "none". Only reads memory.
    static unsafe void CheckOctree()
    {
        try
        {
            var world = *(byte**)MemUtil.GetPointer(GWorldOffset);
            if (world == null)
            {
                return;
            }
            var octree = *(byte**)(world + 0x130);
            if (octree == null || *(uint*)octree != (uint)((byte*)MemUtil.GetBaseAddress() + OctreeVtableOffset))
            {
                s_octreeText = "octree not found";
                return;
            }
            int nodeCount = *(ushort*)(octree + 0x84);
            int entryCount = *(ushort*)(octree + 0x8A);
            var nodes = *(byte**)(octree + 0x4);
            var entries = *(byte**)(octree + 0x8);
            var freeNodes = CountFree(*(ushort*)(octree + 0x88), nodes, 0xE, nodeCount);
            var freeEntries = CountFree(*(ushort*)(octree + 0x8E), entries, 0x1C, entryCount);
            s_octreeEntriesFree = freeEntries;
            // Index 0 is never used, so a pool of N has N - 1 usable slots
            s_octreeText = $"octree nodes used {nodeCount - 1 - freeNodes} of {nodeCount - 1}, entries used {entryCount - 1 - freeEntries} of {entryCount - 1}";
            if (freeNodes == 0 && !s_octreeNodesFullLogged)
            {
                s_octreeNodesFullLogged = true;
                Debug.Log($"AO_Streaming: {Stamp(Environment.TickCount64)} octree nodes all in use ({s_octreeText}); harmless, the game then keeps new entries in existing nodes");
            }
        }
        catch (Exception e)
        {
            s_octreeText = $"octree read failed ({e.Message})";
        }
    }

    static unsafe int CountFree(int first, byte* array, int nextOffset, int count)
    {
        var free = 0;
        var index = first;
        while (index != 0 && index < count && free < count)
        {
            free++;
            index = *(ushort*)(array + index * 32 + nextOffset);
        }
        return free;
    }

    // Borders are copied out at once: the game array behind a FVisibleLevelInfo read from a box is
    // only valid while that copy is in use, and requests are kept for later
    readonly record struct Request(FName LevelName, RGameRI.FBorderInfo[] Borders, float RoadHeight);

    static void AddDesired(Dictionary<string, Request> desired, FName levelName, TArray<RGameRI.FBorderInfo>? borders, float roadHeight)
    {
        var key = levelName.ToString();
        if (string.IsNullOrWhiteSpace(key) || key.Equals("None", StringComparison.OrdinalIgnoreCase) || desired.ContainsKey(key))
        {
            return;
        }
        var copy = new List<RGameRI.FBorderInfo>();
        if (borders is not null)
        {
            for (var i = 0; i < borders.Count; i++)
            {
                copy.Add(borders[i]);
            }
        }
        desired[key] = new Request(levelName, copy.ToArray(), roadHeight);
    }

    static Dictionary<string, FName> CollectOurs(TArray<RGameRI.FStreamingLevelInfo> list, WorldInfo originator)
    {
        var ours = new Dictionary<string, FName>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (info.Originator is not null && info.Originator.Ptr == originator.Ptr)
            {
                var key = info.Level.ToString();
                if (!string.IsNullOrEmpty(key))
                {
                    ours[key] = info.Level;
                }
            }
        }
        return ours;
    }

    static bool IsOurs(RGameRI.FStreamingLevelInfo info, WorldInfo originator) =>
        info.Originator is not null && info.Originator.Ptr == originator.Ptr;

    static bool HasOurEntry(TArray<RGameRI.FStreamingLevelInfo> list, FName levelName, WorldInfo originator)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (SameName(info.Level, levelName) && IsOurs(info, originator))
            {
                return true;
            }
        }
        return false;
    }

    static int CountOurs(TArray<RGameRI.FStreamingLevelInfo> list, WorldInfo originator)
    {
        var count = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (IsOurs(list[i], originator))
            {
                count++;
            }
        }
        return count;
    }

    // Removes second and later entries of ours for the same level (keeps the first)
    static int RemoveDuplicates(TArray<RGameRI.FStreamingLevelInfo> list, WorldInfo originator)
    {
        var seen = new HashSet<long>();
        var removed = 0;
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (!IsOurs(info, originator))
            {
                continue;
            }
            var key = ((long)info.Level.Index << 32) | (uint)info.Level.Number;
            if (!seen.Add(key))
            {
                list.RemoveAt(i);
                i--;
                removed++;
            }
        }
        return removed;
    }

    static void Sync(RGameRI gri, WorldInfo originator, Dictionary<string, FName> ours, Dictionary<string, Request> desired, bool lod)
    {
        var kind = lod ? "low-detail" : "full";
        var list = lod ? gri.StreamingLevelsLODs : gri.StreamingLevels;

        foreach (var (key, levelName) in ours)
        {
            if (desired.ContainsKey(key))
            {
                continue;
            }
            if (SomeoneElseWants(list, levelName, originator))
            {
                // Someone else (the game, for player 1) still asks for it: remove only our entry
                // and leave the level loaded. (The game's RemoveStreamingLevelRequest with
                // UnloadLevel can mark the level for unloading even if others still want it.)
                RemoveOurEntry(list, levelName, originator);
                LogRequest($"stopped asking for {kind} level {key} (still wanted for player 1, stays loaded)");
                continue;
            }
            // No one else wants it: let the game drop our request and unload the level
            if (lod)
            {
                gri.RemoveStreamingLevelLODRequest(levelName, originator, true);
            }
            else
            {
                gri.RemoveStreamingLevelRequest(levelName, originator, true);
            }
            // (RemoveStreamingLevelLODRequest unloads the level but leaves our entry in the list)
            var leftOver = RemoveOurEntry(list, levelName, originator);
            if (leftOver && !lod && s_fallbackLogs < 20)
            {
                s_fallbackLogs++;
                Debug.Log($"AO_Streaming: note: the game's remove function left our full entry for {key}; removed it directly");
            }
            LogRequest($"stopped asking for {kind} level {key} (unloading it: no one else needs it)");
        }

        foreach (var (key, request) in desired)
        {
            if (ours.ContainsKey(key) || HasOurEntry(list, request.LevelName, originator))
            {
                continue; // already asked for (checked in the game's own list as well)
            }
            if (s_holdNewRequests)
            {
                continue; // memory high: keep what is loaded, add nothing new
            }
            // The game keeps the border list it is given, so it gets its own copy (allocated by the
            // game's allocator and never freed by this script)
            var borders = new TArray<RGameRI.FBorderInfo>(Math.Max(1, request.Borders.Length));
            foreach (var b in request.Borders)
            {
                borders.Add(b);
            }
            if (lod)
            {
                gri.AddStreamingLevelLODRequest(request.LevelName, originator, false, Vector3.Zero, borders);
            }
            else
            {
                gri.AddStreamingLevelRequest(request.LevelName, originator, false, Vector3.Zero, borders, request.RoadHeight);
            }
            LogRequest($"asked for {kind} level {key} (for the extra players)");
        }
    }

    // True if an entry for this level from anyone other than us is in the list
    static bool SomeoneElseWants(TArray<RGameRI.FStreamingLevelInfo> list, FName levelName, WorldInfo originator)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (SameName(info.Level, levelName) && !IsOurs(info, originator))
            {
                return true;
            }
        }
        return false;
    }

    // Removes our entry for the level, if there is one; returns whether one was found
    static bool RemoveOurEntry(TArray<RGameRI.FStreamingLevelInfo> list, FName levelName, WorldInfo originator)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var info = list[i];
            if (SameName(info.Level, levelName) && IsOurs(info, originator))
            {
                list.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    static void LogRequest(string text)
    {
        var now = Environment.TickCount64;
        s_lastRequestNote = text;
        s_lastRequestAt = now;
        AddEvent(text);
        s_requestLogs++;
        if (s_requestLogs <= LogLimit)
        {
            Debug.Log($"AO_Streaming: {Stamp(now)} {text}");
        }
        else if (s_requestLogs == LogLimit + 1)
        {
            Debug.Log("AO_Streaming: (further request changes not logged)");
        }
    }

    // The level box a character is in: of the boxes used for level loading that contain it, the
    // one with the highest priority, preferring the box the game currently has active
    static RLevelVolume? FindVolume(RGameRI gri, Pawn pawn)
    {
        RLevelVolume? best = null;
        var bestPriority = float.MinValue;
        var location = pawn.Location;
        var volumes = gri.LevelVolumeList;
        for (var i = 0; i < volumes.Count; i++)
        {
            var volume = volumes[i];
            if (volume is null || !volume.bUsedByLevelVisibilityVolume)
            {
                continue;
            }
            if (!volume.EncompassesPoint(location))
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

    static bool SameName(FName a, FName b) => a.Index == b.Index && a.Number == b.Number;

    // Version 10: whether a level box is still in the game's list (it may be gone after a map change)
    static bool StillListed(RGameRI gri, RLevelVolume volume)
    {
        var volumes = gri.LevelVolumeList;
        for (var i = 0; i < volumes.Count; i++)
        {
            if (volumes[i] is { } listed && listed.Ptr == volume.Ptr)
            {
                return true;
            }
        }
        return false;
    }

    static string Describe(RLevelVolume? volume) =>
        volume is null
            ? "no level box"
            : $"{volume.Level} (overworld={volume.TreatAsOw}, interior={volume.TreatAsInterior}, active={volume.bIsLevelActive})";

    // ---------------------------------------------------------------- player 2 doesn't switch level boxes

    [Redirect(typeof(RLevelVolume), nameof(RLevelVolume.Touch))]
    public static void TouchRedirect(RLevelVolume self, Actor Other, PrimitiveComponent OtherComp, Vector3 HitLocation, Vector3 HitNormal)
    {
        var previous = s_stage;
        s_stage = 10;
        var skip = IsExtraPlayerPawn(Other);
        if (skip)
        {
            LogTouchSkip("entering", self);
        }
        s_stage = previous;
        if (!skip)
        {
            self.Touch(Other, OtherComp, HitLocation, HitNormal);
        }
    }

    [Redirect(typeof(RLevelVolume), nameof(RLevelVolume.UnTouch))]
    public static void UnTouchRedirect(RLevelVolume self, Actor Other)
    {
        var previous = s_stage;
        s_stage = 10;
        var skip = IsExtraPlayerPawn(Other);
        if (skip)
        {
            LogTouchSkip("leaving", self);
        }
        s_stage = previous;
        if (!skip)
        {
            self.UnTouch(Other);
        }
    }

    static void LogTouchSkip(string what, RLevelVolume volume)
    {
        s_touchSkipsLogged++;
        if (s_touchSkipsLogged <= LogLimit)
        {
            Debug.Log($"AO_Streaming: {Stamp(Environment.TickCount64)} an extra player {what} level box {volume.Level} - not passed to the game (only player 1 switches boxes)");
        }
    }

    static bool IsExtraPlayerPawn(Actor? other)
    {
        if (other is not Pawn pawn || pawn.Controller is not PlayerController controller)
        {
            return false;
        }
        var players = Game.GetEngine().GamePlayers;
        for (var i = 1; i < players.Count; i++)
        {
            if (players[i].Actor is not null && players[i].Actor.Ptr == controller.Ptr)
            {
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- hang report (version 5)

    // Looks at the game's own threads when the game has stopped running frames. Each thread is
    // paused for a moment (SuspendThread), its registers and the used part of its stack are copied
    // into memory set aside at start-up, and it is let go again (ResumeThread); nothing in the game
    // is changed. Only threads that BatmanOrigins.exe itself started are looked at (the main game
    // thread, its rendering, loading and sound threads), never .NET's own threads. The copies are
    // then searched for addresses inside the game's code that come straight after a call
    // instruction (return addresses), which shows which game functions the thread is inside.
    static unsafe class HangReport
    {
        const int StackCopyMax = 64 * 1024;
        const uint ThreadSuspendResume = 0x2;
        const uint ThreadGetContext = 0x8;
        const uint ThreadQueryInformation = 0x40;
        const uint ContextControlAndInteger = 0x10003; // CONTEXT_i386 | CONTEXT_CONTROL | CONTEXT_INTEGER

        static delegate* unmanaged[Stdcall]<uint> s_getCurrentThreadId;
        static delegate* unmanaged[Stdcall]<uint> s_getCurrentProcessId;
        static delegate* unmanaged[Stdcall]<uint, int, uint, IntPtr> s_openThread;
        static delegate* unmanaged[Stdcall]<IntPtr, int> s_closeHandle;
        static delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, uint> s_suspendThread;
        static delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, uint> s_resumeThread;
        static delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, void*, int> s_getThreadContext;
        static delegate* unmanaged[Stdcall, SuppressGCTransition]<void*, void*, nuint, nuint> s_virtualQuery;
        static delegate* unmanaged[Stdcall]<uint, uint, IntPtr> s_createSnapshot;
        static delegate* unmanaged[Stdcall]<IntPtr, void*, int> s_thread32First;
        static delegate* unmanaged[Stdcall]<IntPtr, void*, int> s_thread32Next;
        static delegate* unmanaged[Stdcall]<IntPtr, int, void*, uint, uint*, int> s_ntQueryInformationThread;
        static delegate* unmanaged[Stdcall]<uint, void*, IntPtr*, int> s_getModuleHandleEx;
        static delegate* unmanaged[Stdcall]<IntPtr, char*, uint, uint> s_getModuleFileName;

        static byte* s_context; // CONTEXT (x86) at +0, MEMORY_BASIC_INFORMATION at +0x300
        static byte* s_stack;
        static uint s_imageBase;
        static uint s_imageEnd;
        static uint s_textStart;
        static uint s_textEnd;
        static uint s_gameThreadId;
        static bool s_ready;

        public static string Init()
        {
            var kernel32 = NativeLibrary.Load("kernel32.dll");
            var ntdll = NativeLibrary.Load("ntdll.dll");
            s_getCurrentThreadId = (delegate* unmanaged[Stdcall]<uint>)NativeLibrary.GetExport(kernel32, "GetCurrentThreadId");
            s_getCurrentProcessId = (delegate* unmanaged[Stdcall]<uint>)NativeLibrary.GetExport(kernel32, "GetCurrentProcessId");
            s_openThread = (delegate* unmanaged[Stdcall]<uint, int, uint, IntPtr>)NativeLibrary.GetExport(kernel32, "OpenThread");
            s_closeHandle = (delegate* unmanaged[Stdcall]<IntPtr, int>)NativeLibrary.GetExport(kernel32, "CloseHandle");
            s_suspendThread = (delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, uint>)NativeLibrary.GetExport(kernel32, "SuspendThread");
            s_resumeThread = (delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, uint>)NativeLibrary.GetExport(kernel32, "ResumeThread");
            s_getThreadContext = (delegate* unmanaged[Stdcall, SuppressGCTransition]<IntPtr, void*, int>)NativeLibrary.GetExport(kernel32, "GetThreadContext");
            s_virtualQuery = (delegate* unmanaged[Stdcall, SuppressGCTransition]<void*, void*, nuint, nuint>)NativeLibrary.GetExport(kernel32, "VirtualQuery");
            s_createSnapshot = (delegate* unmanaged[Stdcall]<uint, uint, IntPtr>)NativeLibrary.GetExport(kernel32, "CreateToolhelp32Snapshot");
            s_thread32First = (delegate* unmanaged[Stdcall]<IntPtr, void*, int>)NativeLibrary.GetExport(kernel32, "Thread32First");
            s_thread32Next = (delegate* unmanaged[Stdcall]<IntPtr, void*, int>)NativeLibrary.GetExport(kernel32, "Thread32Next");
            s_getModuleHandleEx = (delegate* unmanaged[Stdcall]<uint, void*, IntPtr*, int>)NativeLibrary.GetExport(kernel32, "GetModuleHandleExW");
            s_getModuleFileName = (delegate* unmanaged[Stdcall]<IntPtr, char*, uint, uint>)NativeLibrary.GetExport(kernel32, "GetModuleFileNameW");
            s_ntQueryInformationThread = (delegate* unmanaged[Stdcall]<IntPtr, int, void*, uint, uint*, int>)NativeLibrary.GetExport(ntdll, "NtQueryInformationThread");

            s_context = (byte*)NativeMemory.AlignedAlloc(1024, 16);
            s_stack = (byte*)NativeMemory.AlignedAlloc(StackCopyMax, 16);

            // The game's code section, from its PE header
            var image = (byte*)MemUtil.GetBaseAddress();
            s_imageBase = (uint)image;
            var nt = image + *(int*)(image + 0x3C);
            s_imageEnd = s_imageBase + *(uint*)(nt + 0x50);
            var sectionCount = *(ushort*)(nt + 6);
            var section = nt + 0x18 + *(ushort*)(nt + 0x14);
            for (var i = 0; i < sectionCount; i++, section += 40)
            {
                if ((*(uint*)(section + 0x24) & 0x20000000) != 0)
                {
                    s_textStart = s_imageBase + *(uint*)(section + 0xC);
                    s_textEnd = s_textStart + *(uint*)(section + 8);
                    break;
                }
            }
            if (s_textEnd == 0)
            {
                return "game code section not found - not available";
            }
            s_ready = true;
            return $"ready (game code {Where(s_textStart)} to {Where(s_textEnd)})";
        }

        // Called once from the game thread
        public static void NoteGameThread()
        {
            if (s_ready && s_gameThreadId == 0)
            {
                s_gameThreadId = s_getCurrentThreadId();
            }
        }

        public static void Write(string path)
        {
            if (!s_ready || s_gameThreadId == 0)
            {
                Append(path, "  thread report: not available");
                return;
            }
            for (var sample = 1; sample <= 3; sample++)
            {
                if (sample > 1)
                {
                    Thread.Sleep(1500);
                }
                Append(path, $"  sample {sample}: {DescribeThread(s_gameThreadId, $"game thread {s_gameThreadId}", 40)}");
            }
            var running = new List<(uint ThreadId, uint Start)>();
            foreach (var (threadId, start) in GameThreads())
            {
                if (threadId == s_gameThreadId)
                {
                    continue;
                }
                Append(path, $"  {DescribeThread(threadId, $"game thread {threadId} (started at {Where(start)})", 12)}");
                if (Capture(threadId, out var eip, out _, out _) && !InWindowsWait(eip))
                {
                    running.Add((threadId, start));
                }
            }
            // Threads that were running code: two more samples, to tell busy from stuck
            for (var again = 2; again <= 3 && running.Count > 0; again++)
            {
                Thread.Sleep(1500);
                foreach (var (threadId, start) in running)
                {
                    Append(path, $"  running thread, sample {again}: {DescribeThread(threadId, $"game thread {threadId} (started at {Where(start)})", 16)}");
                }
            }
        }

        static bool InWindowsWait(uint eip)
        {
            var where = Where(eip);
            return where.StartsWith("ntdll.dll", StringComparison.OrdinalIgnoreCase)
                || where.StartsWith("KERNELBASE.dll", StringComparison.OrdinalIgnoreCase)
                || where.StartsWith("win32u.dll", StringComparison.OrdinalIgnoreCase);
        }

        static string DescribeThread(uint threadId, string label, int maxFrames)
        {
            if (!Capture(threadId, out var eip, out var esp, out var bytes))
            {
                return $"{label}: could not be read";
            }
            return $"{label}: now at {Where(eip)}; nearest calls on its stack: {TopFrames(bytes, 8)}; game code on its stack: {GameFrames(bytes, maxFrames)}";
        }

        // Pauses one thread, copies its position and stack, and lets it run again. Between pause and
        // release this only calls Windows functions and copies memory: no allocation, no managed calls.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        static bool Capture(uint threadId, out uint eip, out uint esp, out int stackBytes)
        {
            eip = 0;
            esp = 0;
            stackBytes = 0;
            var openThread = s_openThread;
            var closeHandle = s_closeHandle;
            var suspend = s_suspendThread;
            var resume = s_resumeThread;
            var getContext = s_getThreadContext;
            var virtualQuery = s_virtualQuery;
            var context = s_context;
            var stack = s_stack;
            var info = context + 0x300;

            var handle = openThread(ThreadSuspendResume | ThreadGetContext | ThreadQueryInformation, 0, threadId);
            if (handle == IntPtr.Zero)
            {
                return false;
            }
            var ok = false;
            uint copied = 0;
            uint ip = 0;
            uint sp = 0;
            if (suspend(handle) != 0xFFFFFFFF)
            {
                *(uint*)context = ContextControlAndInteger;
                if (getContext(handle, context) != 0)
                {
                    ip = *(uint*)(context + 0xB8);
                    sp = *(uint*)(context + 0xC4);
                    if (virtualQuery((void*)sp, info, 28) != 0)
                    {
                        var regionEnd = *(uint*)info + *(uint*)(info + 12);
                        var count = regionEnd > sp ? regionEnd - sp : 0;
                        if (count > StackCopyMax)
                        {
                            count = StackCopyMax;
                        }
                        count &= ~3u;
                        for (uint i = 0; i < count; i += 4)
                        {
                            *(uint*)(stack + i) = *(uint*)(sp + i);
                        }
                        copied = count;
                    }
                    ok = true;
                }
                resume(handle);
            }
            closeHandle(handle);
            eip = ip;
            esp = sp;
            stackBytes = (int)copied;
            return ok;
        }

        // Threads of this process that the game itself started
        static List<(uint ThreadId, uint Start)> GameThreads()
        {
            var result = new List<(uint, uint)>();
            var snapshot = s_createSnapshot(0x4, 0); // TH32CS_SNAPTHREAD
            if (snapshot == IntPtr.Zero || snapshot == (IntPtr)(-1))
            {
                return result;
            }
            byte* entry = stackalloc byte[28]; // THREADENTRY32
            *(uint*)entry = 28;
            var processId = s_getCurrentProcessId();
            for (var more = s_thread32First(snapshot, entry); more != 0; more = s_thread32Next(snapshot, entry))
            {
                if (*(uint*)(entry + 12) == processId)
                {
                    var threadId = *(uint*)(entry + 8);
                    var start = StartAddress(threadId);
                    if (start >= s_imageBase && start < s_imageEnd)
                    {
                        result.Add((threadId, start));
                    }
                }
                *(uint*)entry = 28;
            }
            s_closeHandle(snapshot);
            return result;
        }

        static uint StartAddress(uint threadId)
        {
            var handle = s_openThread(ThreadQueryInformation, 0, threadId);
            if (handle == IntPtr.Zero)
            {
                return 0;
            }
            uint start = 0;
            uint length = 0;
            s_ntQueryInformationThread(handle, 9, &start, 4, &length); // ThreadQuerySetWin32StartAddress
            s_closeHandle(handle);
            return start;
        }

        // Return addresses into the game's own code, from the top of the stack down
        static string GameFrames(int stackBytes, int max)
        {
            var text = new StringBuilder();
            var found = 0;
            for (var i = 0; i + 4 <= stackBytes && found < max; i += 4)
            {
                var value = *(uint*)(s_stack + i);
                if (value >= s_textStart && value < s_textEnd && FollowsCall(value))
                {
                    text.Append(found == 0 ? "" : ", ").Append($"+0x{value - s_imageBase:X}");
                    found++;
                }
            }
            return found == 0 ? "none found" : text.ToString();
        }

        // The first few return addresses into any module (Windows, drivers, the game)
        static string TopFrames(int stackBytes, int max)
        {
            var text = new StringBuilder();
            var found = 0;
            var limit = Math.Min(stackBytes, 16 * 1024);
            for (var i = 0; i + 4 <= limit && found < max; i += 4)
            {
                var value = *(uint*)(s_stack + i);
                if (value < 0x10000 || !IsExecutable(value) || !FollowsCall(value))
                {
                    continue;
                }
                text.Append(found == 0 ? "" : " <- ").Append(Where(value));
                found++;
            }
            return found == 0 ? "none found" : text.ToString();
        }

        static bool IsExecutable(uint address)
        {
            byte* info = stackalloc byte[28];
            if (s_virtualQuery((void*)address, info, 28) == 0)
            {
                return false;
            }
            var regionStart = *(uint*)info;
            var state = *(uint*)(info + 16);
            var protect = *(uint*)(info + 20);
            return state == 0x1000 && (protect & 0xF0) != 0 && address - regionStart >= 8; // committed, executable
        }

        // True if the bytes just before the address are a call instruction
        static bool FollowsCall(uint address)
        {
            var p = (byte*)address;
            if (p[-5] == 0xE8)
            {
                var target = address + *(uint*)(p - 4);
                return target >= 0x10000;
            }
            if (p[-2] == 0xFF && ((p[-1] & 0xF8) == 0xD0 || ((p[-1] & 0xF8) == 0x10 && (p[-1] & 7) != 4 && (p[-1] & 7) != 5)))
            {
                return true; // call reg / call [reg]
            }
            if (p[-3] == 0xFF && (((p[-2] & 0xF8) == 0x50 && (p[-2] & 7) != 4) || p[-2] == 0x14))
            {
                return true; // call [reg+disp8] / call [sib]
            }
            if (p[-4] == 0xFF && p[-3] == 0x54)
            {
                return true; // call [sib+disp8]
            }
            if (p[-6] == 0xFF && (p[-5] == 0x15 || ((p[-5] & 0xF8) == 0x90 && (p[-5] & 7) != 4)))
            {
                return true; // call [abs32] / call [reg+disp32]
            }
            return p[-7] == 0xFF && p[-6] == 0x94; // call [sib+disp32]
        }

        static string Where(uint address)
        {
            if (address >= s_imageBase && address < s_imageEnd)
            {
                return $"BatmanOrigins.exe+0x{address - s_imageBase:X}";
            }
            IntPtr module;
            if (s_getModuleHandleEx(0x4 | 0x2, (void*)address, &module) != 0 && module != IntPtr.Zero)
            {
                char* name = stackalloc char[300];
                var length = s_getModuleFileName(module, name, 300);
                return $"{Path.GetFileName(new string(name, 0, (int)length))}+0x{address - (uint)module:X}";
            }
            return $"0x{address:X8} (outside any DLL: .NET generated code)";
        }
    }
}
