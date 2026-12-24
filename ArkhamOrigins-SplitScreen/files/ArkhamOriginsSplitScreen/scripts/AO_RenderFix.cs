using System.Runtime.InteropServices;
using BmSDK;

// Arkham Origins split-screen project - milestone C2: draw the world in player 2's view (written for Origins).
//
// Why player 2's half is black: Origins' renderer decides which objects are visible in a function
// (FSceneRenderer primitive culling, at BatmanOrigins.exe + 0x5E8880) that only ever handles view 0.
// Nothing is marked visible for any other view, so those views draw nothing.
//
// What this does: after the game runs that function for view 0, it runs it once more for each extra
// view, with that view temporarily presented as the only view. Everything is put back right after.
//
// Safety:
// - The hook is only installed if the first 16 bytes at that address match the Origins Steam build.
// - Before changing anything, each frame it checks that the renderer's view list looks exactly as
//   expected (counts match and the view family points at the renderer's views). If not, it does
//   nothing, so player 2's view stays black but nothing else changes.
// - The hook runs on the game's rendering thread, so it never logs from there; OnTick reports.
//
// Layout facts used (read from the Origins code, see the project doc):
//   renderer + 0x04  view family's view-pointer list (data), + 0x08 its count
//   renderer + 0x58  renderer's own views (FViewInfo array), + 0x5C their count
//   one FViewInfo is 0x1870 bytes
//
// Version 2 (test 28: with two players the game ran at 14 to 44 fps, against 106 to 141 in test 27,
// and three of the hang reports caught the rendering thread inside the .NET runtime, never seen
// before; with one player it was normal). Measuring only, nothing else changed: every 30 s it logs
// how often this hook runs per frame (it is entered once for every level of the game's culling, as
// the function calls itself), how long the game's culling takes per frame on the rendering thread
// with and without the extra views, and what .NET's garbage collector did (collections, time all
// .NET code was stopped, memory allocated). When the collector stops .NET code, the rendering thread
// has to wait the next time it enters this hook, so long or frequent collections slow every frame.
[Script]
public class AO_RenderFix : Script
{
    const int CullingOffset = 0x5E8880;

    static readonly byte[] ExpectedBytes = new byte[]
    {
        0x6A, 0xFF, 0x68, 0x40, 0xBE, 0x28, 0x01, 0x64, 0xA1, 0x00, 0x00, 0x00, 0x00, 0x50, 0x83, 0xEC,
    };

    const int FamilyViewsDataOffset = 0x04;
    const int FamilyViewsNumOffset = 0x08;
    const int ViewsDataOffset = 0x58;
    const int ViewsNumOffset = 0x5C;
    const int ViewInfoSize = 0x1870;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void CullingDelegate(IntPtr renderer, IntPtr primitives, int numPrimitives, byte validViews, int depth);

    static CullingDelegate? s_original;

    // Written on the rendering thread, reported from OnTick on the game thread
    static long s_extraViewPasses;
    static long s_layoutMismatches;
    static int s_lastViewCount;
    static int s_lastFamilyCount;
    static long s_reportedPasses;
    static long s_reportedMismatches;

    // Version 2: measurements. s_entries is written only by the rendering thread (a 32-bit counter,
    // read as a difference); the timing totals use Interlocked (64-bit values on a 32-bit process).
    static int s_entries;
    static long s_topCalls;
    static long s_topTicks;
    static long s_extraTicks;
    static long s_maxTopTicks;
    const int ReportMs = 30000;
    static long s_nextReport;
    static int s_frames;
    static int s_lastEntries;
    static long s_lastTopCalls, s_lastTopTicks, s_lastExtraTicks;
    static int s_lastGen0, s_lastGen1, s_lastGen2;
    static TimeSpan s_lastPause;
    static long s_lastAllocated;

    public override unsafe void Main()
    {
        var code = (byte*)MemUtil.GetPointer(CullingOffset);
        for (var i = 0; i < ExpectedBytes.Length; i++)
        {
            if (code[i] != ExpectedBytes[i])
            {
                Debug.Log(
                    "AO_RenderFix: code at +0x5E8880 is not what this fix expects "
                        + "(different game build, or the hook is already installed) - not installed"
                );
                return;
            }
        }

        s_original = DetourUtil.NewDetour<CullingDelegate>(CullingOffset, CullingDetour);
        Debug.Log($"AO_RenderFix v2: installed (draws the world for players 2+; every 30 s logs the culling time per frame and .NET's garbage collections; .NET GC: {(System.Runtime.GCSettings.IsServerGC ? "server" : "workstation")}, latency mode {System.Runtime.GCSettings.LatencyMode})");
    }

    static unsafe void CullingDetour(IntPtr renderer, IntPtr primitives, int numPrimitives, byte validViews, int depth)
    {
        unchecked
        {
            s_entries++;
        }

        // Only the top-level call starts the extra passes; the function calls itself for child nodes
        if (depth > 0)
        {
            s_original!(renderer, primitives, numPrimitives, validViews, depth);
            return;
        }

        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            TopLevel(renderer, primitives, numPrimitives, validViews, depth);
        }
        finally
        {
            var spent = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            Interlocked.Increment(ref s_topCalls);
            Interlocked.Add(ref s_topTicks, spent);
            if (spent > Interlocked.Read(ref s_maxTopTicks))
            {
                Interlocked.Exchange(ref s_maxTopTicks, spent);
            }
        }
    }

    static unsafe void TopLevel(IntPtr renderer, IntPtr primitives, int numPrimitives, byte validViews, int depth)
    {
        // The game's own pass: view 0
        s_original!(renderer, primitives, numPrimitives, validViews, depth);

        var self = (byte*)renderer;
        var viewCount = *(int*)(self + ViewsNumOffset);
        s_lastViewCount = viewCount;
        if (viewCount <= 1)
        {
            return;
        }

        var viewData = *(byte**)(self + ViewsDataOffset);
        var familyData = *(byte***)(self + FamilyViewsDataOffset);
        var familyCount = *(int*)(self + FamilyViewsNumOffset);
        s_lastFamilyCount = familyCount;

        // Check the layout is what we expect before changing anything
        if (viewData == null || familyData == null || familyCount != viewCount)
        {
            Interlocked.Increment(ref s_layoutMismatches);
            return;
        }
        for (var v = 0; v < viewCount; v++)
        {
            if (familyData[v] != viewData + v * ViewInfoSize)
            {
                Interlocked.Increment(ref s_layoutMismatches);
                return;
            }
        }

        var extraStart = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var v = 1; v < viewCount; v++)
        {
            // Present view v as the only view
            *(byte**)(self + ViewsDataOffset) = viewData + v * ViewInfoSize;
            *(int*)(self + ViewsNumOffset) = 1;
            *(byte***)(self + FamilyViewsDataOffset) = familyData + v;
            *(int*)(self + FamilyViewsNumOffset) = 1;
            try
            {
                s_original!(renderer, primitives, numPrimitives, validViews, depth);
            }
            finally
            {
                *(byte**)(self + ViewsDataOffset) = viewData;
                *(int*)(self + ViewsNumOffset) = viewCount;
                *(byte***)(self + FamilyViewsDataOffset) = familyData;
                *(int*)(self + FamilyViewsNumOffset) = familyCount;
            }
        }
        Interlocked.Add(ref s_extraTicks, System.Diagnostics.Stopwatch.GetTimestamp() - extraStart);
        Interlocked.Increment(ref s_extraViewPasses);
    }

    public override void OnTick()
    {
        var passes = Interlocked.Read(ref s_extraViewPasses);
        if (passes > 0 && s_reportedPasses == 0)
        {
            Debug.Log($"AO_RenderFix: drawing {s_lastViewCount} views (extra view passes are running)");
        }
        s_reportedPasses = passes;

        var mismatches = Interlocked.Read(ref s_layoutMismatches);
        if (mismatches > 0 && s_reportedMismatches == 0)
        {
            Debug.Log(
                $"AO_RenderFix: renderer layout not as expected (views {s_lastViewCount}, family {s_lastFamilyCount}) - "
                    + "fix skipped, player 2's view will stay black"
            );
        }
        s_reportedMismatches = mismatches;

        try
        {
            Report();
        }
        catch (Exception e)
        {
            s_nextReport = long.MaxValue;
            Debug.Log($"AO_RenderFix: measurement report failed and is switched off: {e.Message}");
        }
    }

    // Version 2: one line every 30 s
    static void Report()
    {
        s_frames++;
        var now = Environment.TickCount64;
        if (s_nextReport == 0)
        {
            s_nextReport = now + ReportMs;
            TakeBaseline();
            return;
        }
        if (now < s_nextReport)
        {
            return;
        }
        var seconds = (now - s_nextReport + ReportMs) / 1000.0;
        s_nextReport = now + ReportMs;

        var frames = Math.Max(s_frames, 1);
        var entries = unchecked(Volatile.Read(ref s_entries) - s_lastEntries);
        var topCalls = Interlocked.Read(ref s_topCalls) - s_lastTopCalls;
        var topMs = (Interlocked.Read(ref s_topTicks) - s_lastTopTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var extraMs = (Interlocked.Read(ref s_extraTicks) - s_lastExtraTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var maxMs = Interlocked.Exchange(ref s_maxTopTicks, 0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var gen0 = GC.CollectionCount(0) - s_lastGen0;
        var gen1 = GC.CollectionCount(1) - s_lastGen1;
        var gen2 = GC.CollectionCount(2) - s_lastGen2;
        var pauseMs = (GC.GetTotalPauseDuration() - s_lastPause).TotalMilliseconds;
        var allocatedMb = (GC.GetTotalAllocatedBytes(false) - s_lastAllocated) / (1024.0 * 1024.0);
        var heapMb = GC.GetGCMemoryInfo().HeapSizeBytes / (1024.0 * 1024.0);

        Debug.Log(
            $"AO_RenderFix: [render] last {seconds:0} s, {frames} frames ({frames / seconds:0.0} a second), views {s_lastViewCount}: "
                + $"culling {topCalls / (double)frames:0.0} top-level calls and {entries / (double)frames:0} hook entries per frame, "
                + $"{topMs / frames:0.00} ms per frame (extra views {extraMs / frames:0.00} ms), longest single call {maxMs:0.0} ms; "
                + $".NET: collections gen0 {gen0}, gen1 {gen1}, gen2 {gen2}, .NET stopped for {pauseMs:0} ms in all, "
                + $"{allocatedMb:0} MB allocated ({allocatedMb / seconds:0.0} MB a second), heap {heapMb:0} MB"
        );
        TakeBaseline();
    }

    static void TakeBaseline()
    {
        s_frames = 0;
        s_lastEntries = Volatile.Read(ref s_entries);
        s_lastTopCalls = Interlocked.Read(ref s_topCalls);
        s_lastTopTicks = Interlocked.Read(ref s_topTicks);
        s_lastExtraTicks = Interlocked.Read(ref s_extraTicks);
        s_lastGen0 = GC.CollectionCount(0);
        s_lastGen1 = GC.CollectionCount(1);
        s_lastGen2 = GC.CollectionCount(2);
        s_lastPause = GC.GetTotalPauseDuration();
        s_lastAllocated = GC.GetTotalAllocatedBytes(false);
    }
}
