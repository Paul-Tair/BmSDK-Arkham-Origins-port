using System.Numerics;
using System.Runtime.InteropServices;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - enemies around player 2 (test 21).
//
// Test 16: around player 2, far from player 1, enemies only played idle animations and never
// walked, and in player 2's detective vision they vanished.
//
// What the game does (from its code): every enemy (RBMPawnAI) is regularly asked "should you be
// in stasis?" by a native function (BatmanOrigins.exe + 0x9B5D10, the same in every enemy class's
// vtable). Stasis means the enemy's AI stops and only idle animations play. The answer is "yes"
// if the enemy is farther from THE player (the game info's player, i.e. player 1) than the game's
// FullStasisRange; otherwise "no" if it is within its own small range (OverrideStasisDist if set,
// else 1,000 or 1,500 units) or one of its meshes was drawn in the last 0.15-0.5 s, or a few flags
// keep it awake. Player 2 is never considered, so every enemy far from player 1 is in stasis.
//
// What this does:
//   1. Detours that native function. When the game's answer is "yes, stasis", the same test is
//      repeated with player 2 as the player: within FullStasisRange of player 2 and either within
//      the enemy's own range of player 2 or drawn recently (the game's "drawn" time also counts
//      player 2's view). If that passes, the answer becomes "no". Enemies the game forces into
//      stasis (bICForceStasis) are left alone. Player 1's side is unchanged.
//   2. Detective vision: enemies near player 2 and far from player 1 get the game's own
//      bDisallowXraySkinDistanceFading flag (no distance fading in detective vision), and get their
//      original value back once that no longer holds. A test of whether the fading is what hides
//      them.
//   3. Every 2 s while player 2 is far from player 1, logs how many enemies are near player 2 and
//      how many of those are in stasis, and how often the detour kept one awake.
//   F6 switches 1 and 2 off and on (on at start).
//
// Version 2 (after test 17: enemies near player 2 now walked around, but were still invisible in
// player 2's detective vision; F6 off froze them completely and F6 on again did not wake them):
//   - detective vision: bDisallowXraySkinDistanceFading made no difference. The game's x-ray
//     visibility check (+0x9B60D0) returns "visible" at once if the enemy's bBypassXrayCheck is set,
//     and otherwise hides enemies that are farther than XRayVisibilityMaxDistance from the first
//     local player's pawn and not drawn recently. Enemies near player 2 and far from player 1 now
//     get bBypassXrayCheck as well (both flags restored to their original values afterwards);
//   - the game's Actor.bStasis read "in stasis" for every enemy near player 2 even while they
//     walked, so it is not the flag that stops them; the report now counts how many of those
//     enemies the detour kept awake in the last 2 s instead.
//
// Version 3 (after test 18: a group of enemies player 1 had met and then left stayed frozen when
// player 2 came to it, though the detour was answering "awake" for other enemies; the new
// detective-vision flag made no difference; enemies near player 1 saw him but did not attack, as if
// he were out of reach):
//   - why they stayed frozen (from the game's code): the idle behaviours that watch for Batman
//     (RBMBehaviour_MoveToBase and its children, + 0x9F8C10) set the enemy's bICForceStasis when
//     their Batman (the player they watch; most likely player 1 - the report below will show) is
//     farther than ICStasisRange (6,000) from the enemy.
//     The stasis check clears that flag again only when the game's player (player 1) comes back
//     within ICStasisRange, and while it is set the answer is always "stasis". The detour respected
//     the flag, so for player 2 these enemies never woke. The detour now applies the game's own rule
//     for player 2 too: if player 2 is within ICStasisRange, the flag is cleared, as the game does
//     for player 1. The rest of the detour now follows the game's check step by step (it also keeps
//     knocked-out enemies and enemies linked to another pawn in stasis, and counts
//     bSuspendCombatStasisUntilBeenInView and the detective-vision skeleton as the game does);
//   - the stasis manager the game runs every frame (+0x9415B0) switches an enemy's bTickIsDisabled
//     (Actor flags +0xA0, 0x40) to the answer; that flag, not bStasis, is "asleep";
//   - detective vision: bBypassXrayCheck made no difference either, so both x-ray flags are no
//     longer changed (detective vision near player 2 waits until the enemies work);
//   - enemy report: every 0.5 s, enemies within 3,000 units of a player are checked, and a line is
//     logged when an enemy's state changes: asleep, forced into stasis, target player, in combat,
//     its behaviours and which player each one watches, plus distances, speed, when it was last
//     drawn and the last stasis answer (the game's and ours). Lines are limited to 20 per check;
//   - F8 (experimental, off at start): "nearest player". Every 0.5 s, for enemies clearly closer
//     to one player (by 1,000 units or more), their target player and the Batman their idle
//     behaviours watch are set to that player, if they were set to the other player. F8 again puts
//     back the values it changed (for enemies and behaviours that still exist). A test of whether
//     this makes enemies react to player 2, and attack player 1 again.
//
// Version 4 (after test 19):
//   - the game's player list (RGameRI.PlayerList) was [P2, P1], and every enemy's TargetPlayer was
//     player 2, while their idle behaviours watched player 1. Enemies near player 1 looked towards
//     player 2 and only fought player 1 after he hit them. With F8 on they behaved normally with
//     player 1. So "nearest player" is now ON at the start (F8 switches it off and back on);
//   - near player 2 (help on) enemies kept falling asleep and waking: asleep ones had last been drawn
//     0.2 s or more ago (awake ones 0.0 s), so the game's "drawn in the last 0.15 s" test kept failing
//     for them. For player 2 the test is now: awake within 4,000 units of player 2 (or the enemy's own
//     range if larger), or drawn in the last 1 s. Beyond that, the game's rules are unchanged;
//   - F6 was pressed at about t=284 s in test 19 and the help stayed off for the rest of it, so the
//     F8 part ran without it; the F6 message now says so more plainly;
//   - the report also counts how often enemies near player 2 fell asleep or woke up between checks.
//
// Version 5 (after test 20: enemies near player 1 fought him normally; enemies near player 2 stayed
// awake and watched player 2, but only noticed him once he hit one of them; when both players came to
// the same group, they noticed both once player 1 arrived and fought both):
//   - the idle behaviour's script check RBM2Behaviour_IdleConfig.CheckForCloseProximity does use
//     its Batman (now player 2) for distance and sight, but starting combat on sight
//     (CSOptions.bStartCombatOnLOS) is not in that script; it seems to happen in the game's own
//     code and only for player 1. So, after the game's own check, for an idle enemy that watches
//     player 2 and targets player 2, is not in combat, has bStartCombatOnLOS and has not yet
//     triggered combat, this script asks the AI manager whether it may do a sight check now
//     (RBMAIManager.CanDoIdleConfigLOSCheck, the game's own budget for these checks); if so and the
//     enemy can see its target (RBMPawnAI.CanSeeTargetCombatPawn, the game's own sight test), it
//     calls the behaviour's TriggerCombat(false), the same function the game uses. The rest of the
//     group then joins as it did in test 20 when player 2 hit one of them;
//   - if the game's budget keeps refusing an enemy for more than 1 s, one check every 0.5 s is
//     allowed anyway; if the game does not call CheckForCloseProximity for an enemy watching
//     player 2 for 2 s, the same check runs from this script's own update (within 3,000 units);
//   - F4 switches this "noticed by sight" help off and on (on at start); the report counts the
//     checks and logs each enemy that started combat because it saw player 2.
//
// Version 6 (test 23: player 2 fought a group, then stood out of their reach while they could
// still see him; player 1 came right up to them and they ignored him until player 2 came back):
//   - the "nearest player" rule switched an enemy to the other player only if he was 1,000 units
//     nearer. In the log a rifleman stayed on player 2 at 880 units while player 1 was 136 units
//     away (744 nearer). Now the distance counts height twice (someone above or below the enemy is
//     harder to reach), and an enemy switches when the other player is nearer by 300 units or by
//     30% of the distance to his current target, whichever is more. The same rule is used for the
//     idle behaviours' Batman;
//   - the enemy report (the [enemy] lines and the 2-second summaries) is off at start, because it
//     builds a text for every enemy within 3,000 units every 0.5 s; F9 switches it on and off;
//   - every 30 s one line says how much time this script used (its update, the stasis question,
//     the idle sight check), to tell its share of the frame time.
//
// Version 7 (test 25: the enemy fix from version 6 worked - player 1 was no longer ignored - but a
// group player 2 landed next to, far from player 1, did not react until player 2 hit one of them.
// Other groups did see him ([seen] lines). With the report off there was nothing to say why):
//   - [near P2] lines, on automatically: for each living enemy within 2,500 units of player 2 and
//     nearer to him than to player 1, one line when its state changes (at most one per enemy every
//     3 s): asleep, target player, in a fight, its behaviours (class, which player each watches)
//     and, for the idle behaviour this script helps, whether it starts a fight on sight, whether
//     its fight was already triggered, and the last result of the sight check for player 2 (why
//     it did not start a fight). Only reads; at most 12 lines a check, 400 a session;
//   - the game's stasis ranges are logged whenever they change (they were logged once, in the
//     Batcave, where they are 0).
//
// Version 10 (test 51, third try: player 2 was still not noticed while walking, even right in front of
// enemies, only once he ran; no [seen] line at all. The [near P2] lines show why: in view at 246 to 1,319
// units, 0 to 38 degrees off, and still "no line of sight". RBMPawnAI.CanSeeTargetCombatPawn tests the
// enemy's fight target, not player 2, so it says no while the enemy is idle. The [fight start] lines show
// the game noticing player 1 at 1,084 to 2,914 units, 4 to 60 degrees off the enemy's view, walking or
// gliding 9 to 25 degrees up; the fights against player 2 it started itself came when he ran, 292 to
// 913 units away):
//   - the sight test is now the one the game's own idle check uses, RBMPawnAI.CanSeeActor(player 2):
//     the share of him the enemy can see must be 0.5 or more;
//   - sight range 3,000 units (was 2,500); the rest of version 9's rule is unchanged.
//
// Version 9 (test 51: with version 8 idle enemies noticed player 2 only when he stood right in front of
// them, while player 1 was noticed anywhere near a group. The enemies' own perception answered None for
// player 2 at 528 to 2,471 units and QuickSpot only at 85 to 147 units; it seems to work from the game's own
// alerts, which follow player 1):
//   - player 2 is noticed when he is in the enemy's field of view (60 degrees to either side of where it
//     looks, about 49 degrees up or down: the cone the game's own idle check uses, so not while gliding
//     high overhead) and within 2,500 units; nearer than 1,200 units at once, farther once he has stayed in
//     view for 1 s; or when he is within 350 units and not crouching (from any side); or when the
//     perception says QuickSpot or better. The enemy must still be able to see him
//     (CanSeeTargetCombatPawn). The [seen] line gives the reason, distance and angles;
//   - [fight start] lines (80 at most): when an enemy's fight starts, which player it targets and its
//     distance and angles to each player, each player's movement and crouch, and whether this script
//     started it. The fights the game starts for player 1 show where the game itself notices him, to
//     check the numbers above against.
//
// Version 8 (story play-through after test 50: idle enemies noticed player 2 more easily than they
// should, for example while he glided overhead or crept around outside their line of sight):
//   - the sight help started a fight as soon as RBMPawnAI.CanSeeTargetCombatPawn said yes. That is
//     the game's in-fight test (can this enemy see the player it is fighting); it has no field of
//     view, distance or stealth rules. The help now first asks the enemy's own perception,
//     RBMAIController.CalcVisibilityFor(player 2), the function the game's alerts are built on. It
//     answers with a category (AlertInstance.VisibilityCategory): None, Suspect, SlowSpot,
//     QuickSpot, InstantSpot. QuickSpot or InstantSpot: as before (the sight test, then the fight);
//     SlowSpot: only once the enemy has kept player 2 in that category or better for 1.5 s (a check
//     with less in between starts the count again); Suspect or None: no fight. CanSeeTargetCombatPawn
//     is still asked last;
//   - the [seen] line says which category started the fight, the distance and whether player 2 was
//     on the ground or in the air; the 2 s summary counts the answers per category.
//
// Version 11 (for 2.0; story play-through: Copperhead's vanish did not come and Deathstroke could be left on the floor
// with health left; both fights are written for one Batman, see AO_Bosses): the boss that player 1 is fighting (his
// RPlayerController.CurrentBossPawn, published by AO_Bosses as AO_Bosses.BossPawn) is left out of the "nearest
// player" rule and of the sight help, so it keeps player 1 as its target (AO_Bosses also sets that every frame).
// Everything else is unchanged; enemies that are not the current boss (Copperhead's copies, henchmen) still go for
// the nearest player.
//
// Version 12 (2.0, players 3 and 4): everything this script did for player 2 is done for each extra player
// (players 2, 3 and 4), each on his own:
//   - the stasis question: if the game says "stasis", the same test is repeated from each extra player's side
//     (the first one that keeps the enemy awake wins; his ICStasisRange clears bICForceStasis, as for player 2);
//   - noticed by sight: an idle enemy whose idle behaviour watches an extra player and whose target is that
//     player is checked with that player's character and position (field of view, range, close by, CanSeeActor);
//     the fallback check runs for enemies nearer to some extra player than to player 1;
//   - nearest player: an enemy's target and its idle behaviours' Batman become the player who is clearly easiest to
//     reach among all players (the same margin as before: 300 units or 30% of the distance to the current one);
//   - the [near P2] lines are for enemies nearer to any extra player than to player 1 (the line names the player);
//     the [fight start] lines give the distance to player 1 and to the nearest other player; the player names in
//     every line are P1 to P4.
// With two players the rules are exactly version 11's.
[Script]
public class AO_P2World : Script
{
    const int StasisFunctionOffset = 0x9B5D10;
    static readonly byte[] StasisExpectedBytes = new byte[]
    {
        0x6A, 0xFF, 0x68, 0x2E, 0x5D, 0x2B, 0x01, 0x64, 0xA1, 0x00, 0x00, 0x00, 0x00, 0x50, 0x83, 0xEC, 0x18,
    };

    // Offsets used by the game's stasis function and stasis manager (from their code)
    const int ObjectNameOffset = 28;
    const int ObjectClassOffset = 36;
    const int StructSuper = 56;
    const int ActorLocation = 0x48;
    const int ActorPhysics = 0x84;
    const int ActorFlagsA0 = 0xA0; // 0x40 = bTickIsDisabled ("asleep"), 0x80 = bStasis (allowed to sleep)
    const int ActorWorldInfo = 0xC0;
    const int ActorVelocity = 0x10C;
    const int WorldInfoGame = 0x4CC;
    const int WorldInfoTimeSeconds = 0x43C;
    const int GameStasisLevel = 0x40A;
    const int GameICStasisRange = 0x598;
    const int GameFullStasisRange = 0x59C;
    const int PawnController = 0x1E4;
    const int PawnHealth = 0x2DC;
    const int PawnFlags918 = 0x918; // 0x100 bICSuspendStasis, 0x200 bICForceStasis, 0x10000000 bSuspendCombatStasis
    const int PawnSkeletonMesh = 0x8A8;
    const int PawnFirstSkeletonRenderTime = 0x8AC;
    const int PawnStasisLinkPawn = 0xAB0;
    const int PawnOverrideStasisDist = 0xAB4;
    const int PawnTargetPlayer = 3132; // RBMPawnAI.TargetPlayer
    const int VillainFlagsD00 = 0xD00; // 0x2000000 = bSuspendCombatStasisUntilBeenInView
    const int VillainFlagsD08 = 0xD08; // 0x80 = bFinalizedIncapacitated
    const int VillainGettingUpTimer = 0xF74;
    const int ComponentLastRenderTime = 0x184;
    const int ComponentFlags190 = 0x190;
    const int ControllerFlags = 920; // RBMAIController: 0x8 = bInCombat
    const int ControllerBehaviourList = 896; // RBMAIController.BehaviourList (data, count, capacity)
    const int BehaviourBatman = 416; // RBMBehaviour_MoveToBase.Batman
    const int GameRIPlayerList = 1004; // RGameRI.PlayerList
    static readonly int[] MeshOffsets = { 0x384, 0x470, 0x474, 0x478 };

    const int UpdateIntervalMs = 500;
    const int ReportIntervalMs = 2000;
    const float ReportRange = 3000f;
    const int MaxLinesPerUpdate = 20;
    const float MinRetargetMargin = 300f; // version 6
    const float RetargetShare = 0.3f;     // version 6
    const float ReachHeightFactor = 2f;   // version 6: height counts twice
    const int PerfIntervalMs = 30000;     // version 6
    const float P2AwakeRange = 4000f;
    const float P2DrawnWithin = 1.0f;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate int ShouldStasisDelegate(IntPtr pawn);

    static ShouldStasisDelegate? s_original;
    static bool s_enabled = true;
    static bool s_installed;
    static bool s_nearestPlayer = true;
    static bool s_report;                 // version 6: enemy report off at start (F9)

    // Version 6: time used by this script (Stopwatch ticks) and calls, per 30 s
    static long s_perfUpdateTicks, s_perfDetourTicks, s_perfIdleTicks, s_perfDetourCalls, s_perfIdleCalls, s_perfFrames;
    static long s_nextPerf;

    // Version 12: each player's character and position (index = player number - 1; index 0, player 1, is not used
    // by the stasis and sight help), refreshed every frame on the game thread (the detour runs there too)
    const int MaxPlayers = 4;
    static readonly bool[] s_xValid = new bool[MaxPlayers];
    static readonly float[] s_xX = new float[MaxPlayers], s_xY = new float[MaxPlayers], s_xZ = new float[MaxPlayers];
    static readonly IntPtr[] s_xPtr = new IntPtr[MaxPlayers];
    static readonly Pawn?[] s_xPawn = new Pawn?[MaxPlayers];
    static bool s_anyExtra;
    // Version 12: every player's character for the names in log lines (P1 to P4), set at each update
    static readonly IntPtr[] s_whoPlayers = new IntPtr[MaxPlayers];
    static long s_frame;

    static long s_keptAwake;
    static long s_unforced;
    static long s_detourErrors;
    static long s_updateErrors;
    static long s_nextUpdate;
    static long s_nextReport;
    static string s_lastReport = "";
    static long s_keptAwakeAtLastReport;
    static long s_unforcedAtLastReport;
    static long s_retargets;
    static long s_retargetsAtLastReport;
    static string s_lastPlayerList = "";
    static readonly Dictionary<IntPtr, bool> s_lastAsleep = new();
    static int s_wokeNearP2;
    static int s_sleptNearP2;

    // The last stasis question for each enemy: frame, the game's answer, ours, whether we cleared bICForceStasis
    readonly record struct Ask(long Frame, int GameAnswer, int OurAnswer, bool Unforced);
    static readonly Dictionary<IntPtr, Ask> s_asks = new();

    // Enemy report: last logged state and time per enemy
    static readonly Dictionary<IntPtr, (string Signature, long Time)> s_reported = new();

    // F8 changes, with the original value: enemy -> target player, behaviour -> Batman
    static readonly Dictionary<IntPtr, IntPtr> s_targetChanged = new();
    static readonly Dictionary<IntPtr, IntPtr> s_batmanChanged = new();

    static IntPtr s_moveToClass;
    static IntPtr s_aiControllerClass;

    // "Noticed by sight" for the extra players (version 5; version 12: players 2 to 4, in s_xPtr / s_xPawn)
    static bool s_sightHelp = true;
    const long SlowSpotGapMs = 1000;
    // Version 9: the sight rule for player 2
    const float ConeHorizontal = 0.5f;  // cos of the angle left/right of where the enemy looks (60 degrees), as the game's idle check
    const float ConeVertical = 0.65f;   // cos of the angle above/below (about 49 degrees), as the game's idle check
    const float SightRange = 3000f;     // version 10: the game noticed player 1 at up to 2,914 units in test 51
    const float SeenShareNeeded = 0.5f; // version 10: CanSeeActor share, as the game's idle check
    const float InstantRange = 1200f;   // nearer than this in view: noticed at once
    const long NoticeFarMs = 1000;      // farther: kept in view this long first
    const float HearRange = 350f;       // this close and not crouching: noticed from any side
    static readonly Dictionary<IntPtr, long> s_ourStarts = new();   // enemy controller -> when this script started its fight
    static readonly Dictionary<IntPtr, bool> s_wasInFight = new();  // enemy -> in a fight at the last update
    static int s_fightLines;
    const int MaxFightLines = 80;
    const float FightLogRange = 4000f;
    static readonly Dictionary<IntPtr, (long Since, long Last)> s_slowSpot = new(); // behaviour -> SlowSpot run
    static readonly long[] s_visCounts = new long[6];
    const float SightFallbackRange = 3000f;
    static readonly Dictionary<IntPtr, long> s_lastIdleCall = new();     // behaviour -> frame of the game's last CheckForCloseProximity
    static readonly Dictionary<IntPtr, long> s_lastLosAllowed = new();   // behaviour -> frame the game last allowed a sight check
    static readonly Dictionary<IntPtr, long> s_lastLosForced = new();    // behaviour -> frame of our last check without the game's allowance
    static long s_idleChecksP2, s_idleCloseP2, s_losAllowed, s_losRefused, s_losForced, s_losSeen, s_sightStarts, s_fallbackChecks;
    static int s_sightErrors;

    // Version 7: [near P2] lines and the last sight-check result per idle behaviour
    const float NearP2Range = 2500f;
    const int MaxNearLinesPerUpdate = 12;
    const int MaxNearLines = 400;
    const int NearLineIntervalMs = 3000;
    static int s_nearLines;
    static readonly Dictionary<IntPtr, (string Signature, long Time)> s_nearLogged = new();
    static readonly Dictionary<IntPtr, string> s_sightReason = new();
    static string s_lastRanges = "";

    public override unsafe void Main()
    {
        var code = (byte*)MemUtil.GetPointer(StasisFunctionOffset);
        for (var i = 0; i < StasisExpectedBytes.Length; i++)
        {
            if (code[i] != StasisExpectedBytes[i])
            {
                Debug.Log("AO_P2World: the stasis function at +0x9B5D10 is not what this script expects (different build, or already detoured) - enemies near player 2 not changed");
                return;
            }
        }
        s_original = DetourUtil.NewDetour<ShouldStasisDelegate>(StasisFunctionOffset, ShouldStasisDetour);
        s_installed = true;
        Debug.Log("AO_P2World v12: loaded (up to 4 players; the current boss is left with player 1; enemies near each extra player out of stasis and noticing him by sight (field of view, range, close by), [fight start] lines, nearest reachable player, [near P2] lines; F4 = sight help, F6 = stasis help, F8 = nearest player (all on at start); F9 = enemy report (off at start))");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.F4)
        {
            s_sightHelp = !s_sightHelp;
            Debug.Log($"AO_P2World: sight help for player 2 switched {(s_sightHelp ? "ON" : "OFF")} (F4)");
            return;
        }
        if (key == Keys.F6)
        {
            s_enabled = !s_enabled;
            Debug.Log($"AO_P2World: stasis help for player 2 switched {(s_enabled ? "ON" : "OFF - enemies near player 2 will sleep until F6 is pressed again")} (F6)");
            return;
        }
        if (key == Keys.F9)
        {
            s_report = !s_report;
            s_reported.Clear();
            Debug.Log($"AO_P2World: enemy report switched {(s_report ? "ON" : "OFF")} (F9)");
            return;
        }
        if (key == Keys.F8)
        {
            s_nearestPlayer = !s_nearestPlayer;
            Debug.Log($"AO_P2World: nearest player switched {(s_nearestPlayer ? "ON" : "OFF")} (F8)");
            if (!s_nearestPlayer)
            {
                try
                {
                    RestoreTargets();
                }
                catch (Exception e)
                {
                    Debug.Log($"AO_P2World: putting back the targets failed: {e.Message}");
                }
            }
            s_nextUpdate = 0;
        }
    }

    public override void OnTick()
    {
        s_frame++;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            RefreshPlayers();
            var now = Environment.TickCount64;
            if (now >= s_nextUpdate)
            {
                s_nextUpdate = now + UpdateIntervalMs;
                Update(now);
            }
            s_perfUpdateTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            s_perfFrames++;
            if (now >= s_nextPerf)
            {
                if (s_nextPerf != 0)
                {
                    LogPerf();
                }
                s_nextPerf = now + PerfIntervalMs;
            }
        }
        catch (Exception e)
        {
            Array.Clear(s_xValid);
            Array.Clear(s_xPtr);
            s_anyExtra = false;
            if (s_updateErrors < 5)
            {
                s_updateErrors++;
                Debug.Log($"AO_P2World: update failed: {e}");
            }
        }
    }

    // Version 12: players 2 to 4 (each one valid while he has a living character in a map)
    static void RefreshPlayers()
    {
        var players = Game.GetEngine().GamePlayers;
        var frontend = Game.GetGameInfo().IsFrontend();
        var any = false;
        for (var k = 1; k < MaxPlayers; k++)
        {
            var pawn = !frontend && k < players.Count ? players[k]?.Actor?.Pawn : null;
            if (pawn is null || pawn.Health <= 0)
            {
                s_xValid[k] = false;
                s_xPtr[k] = IntPtr.Zero;
                s_xPawn[k] = null;
                continue;
            }
            s_xPtr[k] = pawn.Ptr;
            s_xPawn[k] = pawn;
            var location = pawn.Location;
            s_xX[k] = location.X;
            s_xY[k] = location.Y;
            s_xZ[k] = location.Z;
            s_xValid[k] = true;
            any = true;
        }
        s_anyExtra = any;
    }

    // Version 12: the extra player (1 to 3) whose character this is, or -1
    static int ExtraIndex(IntPtr pawn)
    {
        if (pawn == IntPtr.Zero)
        {
            return -1;
        }
        for (var k = 1; k < MaxPlayers; k++)
        {
            if (s_xValid[k] && s_xPtr[k] == pawn)
            {
                return k;
            }
        }
        return -1;
    }

    // ---------------------------------------------------------------- the stasis question

    // The game's answer, then the same test from each extra player's side if the answer was "stasis"
    static unsafe int ShouldStasisDetour(IntPtr pawn)
    {
        var result = s_original!(pawn);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        s_perfDetourCalls++;
        try
        {
            var ours = result;
            var unforced = false;
            if (result != 0 && s_enabled && s_anyExtra)
            {
                for (var k = 1; k < MaxPlayers; k++)
                {
                    if (!s_xValid[k])
                    {
                        continue;
                    }
                    var awake = AwakeForPlayer((byte*)pawn, k, out var cleared);
                    unforced |= cleared;
                    if (awake)
                    {
                        s_keptAwake++;
                        ours = 0;
                        break;
                    }
                }
            }
            s_asks[pawn] = new Ask(s_frame, result, ours, unforced);
            s_perfDetourTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            return ours;
        }
        catch (Exception)
        {
            s_detourErrors++;
            return result;
        }
    }

    // The game's stasis check (+0x9B5D10), step by step, with extra player k as the player (version 12; was player 2)
    static unsafe bool AwakeForPlayer(byte* pawn, int k, out bool unforced)
    {
        unforced = false;
        if (*(IntPtr*)(pawn + PawnStasisLinkPawn) != IntPtr.Zero)
        {
            return false; // follows the pawn it is linked to, as in the game
        }
        var worldInfo = *(byte**)(pawn + ActorWorldInfo);
        if (worldInfo == null)
        {
            return false;
        }
        var game = *(byte**)(worldInfo + WorldInfoGame);
        if (game == null)
        {
            return false;
        }
        var dx = *(float*)(pawn + ActorLocation) - s_xX[k];
        var dy = *(float*)(pawn + ActorLocation + 4) - s_xY[k];
        var dz = *(float*)(pawn + ActorLocation + 8) - s_xZ[k];
        var distanceSq = dx * dx + dy * dy + dz * dz;

        var flags = *(int*)(pawn + PawnFlags918);
        if ((flags & 0x200) != 0)
        {
            // bICForceStasis: the game clears it when its player comes within ICStasisRange
            var icRange = *(float*)(game + GameICStasisRange);
            if (!(distanceSq < icRange * icRange))
            {
                return false;
            }
            flags &= ~0x200;
            *(int*)(pawn + PawnFlags918) = flags;
            unforced = true;
            s_unforced++;
        }
        var fullRange = *(float*)(game + GameFullStasisRange);
        if (distanceSq > fullRange * fullRange)
        {
            return false;
        }
        // Knocked out for good: stays in stasis (the game makes a few more exceptions here; this keeps them asleep)
        if (*(int*)(pawn + PawnHealth) <= 0
            && *(float*)(pawn + VillainGettingUpTimer) <= 0f
            && *(pawn + ActorPhysics) != 2
            && (*(int*)(pawn + VillainFlagsD08) & 0x80) != 0)
        {
            return false;
        }
        if ((flags & 0x10000100) != 0)
        {
            return true; // bICSuspendStasis / bSuspendCombatStasis
        }
        if ((*(int*)(pawn + VillainFlagsD00) & 0x2000000) != 0)
        {
            return true; // bSuspendCombatStasisUntilBeenInView
        }
        var stasisLevel = *(game + GameStasisLevel);
        var ownRange = *(float*)(pawn + PawnOverrideStasisDist);
        if (!(ownRange > 0f))
        {
            ownRange = stasisLevel == 2 ? 1000f : 1500f;
        }
        // For player 2: at least P2AwakeRange (the game's "drawn in the last 0.15 s" test kept failing
        // for enemies seen only by player 2 once they were asleep)
        ownRange = Math.Max(ownRange, P2AwakeRange);
        if (distanceSq <= ownRange * ownRange)
        {
            return true;
        }
        var drawnWithin = P2DrawnWithin;
        var time = *(float*)(worldInfo + WorldInfoTimeSeconds);
        foreach (var offset in MeshOffsets)
        {
            var component = *(byte**)(pawn + offset);
            if (component == null)
            {
                continue;
            }
            if (time - *(float*)(component + ComponentLastRenderTime) <= drawnWithin && (*(component + ComponentFlags190) & 0x40) == 0)
            {
                return true;
            }
        }
        var skeleton = *(byte**)(pawn + PawnSkeletonMesh);
        if (skeleton != null)
        {
            var lastRender = *(float*)(skeleton + ComponentLastRenderTime);
            if (time - lastRender <= drawnWithin
                && lastRender != *(float*)(pawn + PawnFirstSkeletonRenderTime)
                && (*(skeleton + ComponentFlags190) & 0x40) == 0)
            {
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- noticed by sight (player 2)

    // The game's own idle check, then the sight check for enemies that watch player 2
    [Redirect(typeof(RBM2Behaviour_IdleConfig), nameof(RBM2Behaviour_IdleConfig.CheckForCloseProximity))]
    public static bool IdleCheckRedirect(RBM2Behaviour_IdleConfig self, float DeltaTime)
    {
        var result = self.CheckForCloseProximity(DeltaTime);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        s_perfIdleCalls++;
        try
        {
            if (s_sightHelp && s_anyExtra)
            {
                SightCheck(self, result, fromGame: true);
            }
            s_perfIdleTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }
        catch (Exception e)
        {
            if (s_sightErrors < 5)
            {
                s_sightErrors++;
                Debug.Log($"AO_P2World: sight check failed: {e}");
            }
        }
        return result;
    }

    static unsafe void SightCheck(RBM2Behaviour_IdleConfig self, bool closeResult, bool fromGame)
    {
        if (AO_Bosses.IsBoss(self.HostPawn?.Ptr ?? IntPtr.Zero))
        {
            return; // version 11: the current boss stays with player 1
        }
        var behaviour = self.Ptr;
        var source = fromGame ? "game's check" : "this script's check";
        // Version 12: the extra player this behaviour watches (player 1, or nobody: the game handles it)
        var k = ExtraIndex(*(IntPtr*)((byte*)behaviour + BehaviourBatman));
        if (k < 0)
        {
            SetReason(behaviour, $"watches player 1 or nobody ({source})");
            return;
        }
        var watchedPtr = s_xPtr[k];
        var name = $"player {k + 1}";
        if (fromGame)
        {
            s_lastIdleCall[behaviour] = s_frame;
            s_idleChecksP2++;
            if (closeResult)
            {
                s_idleCloseP2++;
            }
        }
        else
        {
            s_fallbackChecks++;
        }
        ref var options = ref self.CSOptions;
        if (!options.bStartCombatOnLOS || options.bCombatTriggered)
        {
            SetReason(behaviour, (options.bCombatTriggered ? "its fight was already triggered" : "does not start a fight on sight") + $" ({source})");
            return;
        }
        var controller = self.HostController;
        if (controller is null || controller.bInCombat)
        {
            SetReason(behaviour, $"{(controller is null ? "no controller" : "already in a fight")} ({source})");
            return;
        }
        var villain = self.Villain;
        if (villain is null || *(IntPtr*)((byte*)villain.Ptr + PawnTargetPlayer) != watchedPtr || villain.Health <= 0)
        {
            SetReason(behaviour, $"{(villain is null ? "no enemy" : villain.Health <= 0 ? "down" : "targets another player")} ({source})");
            return;
        }
        var allowed = false;
        if (Game.GetGameInfo() is RGameInfo game && game.AIManager is RBMAIManager ai)
        {
            allowed = ai.CanDoIdleConfigLOSCheck(controller);
        }
        if (allowed)
        {
            s_losAllowed++;
            s_lastLosAllowed[behaviour] = s_frame;
        }
        else
        {
            s_losRefused++;
            // The game's budget has refused this enemy for over about 1 s: one check every 0.5 s anyway
            var lastAllowed = s_lastLosAllowed.TryGetValue(behaviour, out var la) ? la : 0;
            var lastForced = s_lastLosForced.TryGetValue(behaviour, out var lf) ? lf : 0;
            if (s_frame - lastAllowed < 60 || s_frame - lastForced < 30)
            {
                SetReason(behaviour, $"sight check refused by the game's budget ({source})");
                return;
            }
            s_lastLosForced[behaviour] = s_frame;
            s_losForced++;
        }
        // Version 9: the enemy notices player 2 when he is in its field of view (the cone the game's own idle
        // check uses) within sight range, or close by and not crouching; its own perception's QuickSpot or
        // better also counts. Far in the cone (beyond InstantRange) it takes NoticeFarMs.
        var p2Pawn = s_xPawn[k];
        if (p2Pawn is null || p2Pawn.Ptr != watchedPtr)
        {
            SetReason(behaviour, $"{name}'s character not known ({source})");
            return;
        }
        var enemyLocation = villain.Location;
        var p2Location = new Vector3(s_xX[k], s_xY[k], s_xZ[k]);
        var view = controller.GetViewDir(false);
        var geo = Geometry(enemyLocation, view, p2Location);
        var crouched = p2Pawn.bIsCrouched;
        var visibility = controller.CalcVisibilityFor(p2Pawn);
        var category = (int)visibility;
        s_visCounts[Math.Clamp(category, 0, s_visCounts.Length - 1)]++;
        var inCone = geo.Horizontal >= ConeHorizontal && geo.Vertical >= ConeVertical && geo.Distance <= SightRange;
        var heard = geo.Distance <= HearRange && !crouched;
        var perceived = visibility >= AlertInstance.VisibilityCategory.VISCat_QuickSpot;
        var nowMs = Environment.TickCount64;
        var why = perceived ? VisName(category) : heard ? "close by" : inCone ? "in view" : "";
        if (why.Length == 0)
        {
            s_slowSpot.Remove(behaviour);
            SetReason(behaviour, $"{name} not in view: {geo.Text}{(crouched ? ", crouching" : "")}, perception {VisName(category)} ({source})");
            return;
        }
        var slowFor = 0L;
        if (!perceived && !heard && geo.Distance > InstantRange)
        {
            var since = nowMs;
            if (s_slowSpot.TryGetValue(behaviour, out var run) && nowMs - run.Last <= SlowSpotGapMs)
            {
                since = run.Since;
            }
            if (s_slowSpot.Count > 4000)
            {
                s_slowSpot.Clear();
            }
            s_slowSpot[behaviour] = (since, nowMs);
            slowFor = nowMs - since;
            if (slowFor < NoticeFarMs)
            {
                SetReason(behaviour, $"noticing {name} far away ({slowFor} ms of {NoticeFarMs}): {geo.Text} ({source})");
                return;
            }
        }
        // Version 10: the game's idle sight test (CanSeeActor, the share of the character it can see, used
        // with 0.5 by the game's own idle check); CanSeeTargetCombatPawn tests the enemy's fight target, not player 2
        var seenShare = villain.CanSeeActor(p2Pawn, false, false, false);
        if (seenShare < SeenShareNeeded)
        {
            SetReason(behaviour, $"cannot see {name} ({why}, but only {seenShare:0.00} of him visible): {geo.Text} ({source})");
            return;
        }
        s_slowSpot.Remove(behaviour);
        SetReason(behaviour, $"saw {name} ({why}): {geo.Text} ({source})");
        s_losSeen++;
        s_sightStarts++;
        s_ourStarts[controller.Ptr] = nowMs;
        Debug.Log($"AO_P2World: [seen] {ObjectName(villain.Ptr)} noticed {name} ({why}{(slowFor > 0 ? $" for {slowFor} ms" : "")}): {geo.Text}, {seenShare:0.00} of him visible; {name} {p2Pawn.Physics}{(crouched ? ", crouching" : "")}; perception {VisName(category)} ({(fromGame ? "game's idle check" : "this script's update")}): starting combat");
        self.TriggerCombat(false);
    }

    static float Sq(float value) => value * value;

    // Version 9: logs where each enemy's fight starts (to compare the extra players' sight rule with the game's own for
    // player 1). Version 12: "P2" here is the nearest extra player (p2Ptr, p2Location), named by his number.
    static unsafe void TrackFight(RBMPawnAI enemy, byte* ptr, Vector3 location, Vector3 p1Location, Vector3 p2Location, IntPtr p1Ptr, IntPtr p2Ptr)
    {
        var controller = *(byte**)(ptr + PawnController);
        var inFight = controller != null && IsA((IntPtr)controller, s_aiControllerClass) && (*(int*)(controller + ControllerFlags) & 0x8) != 0;
        var known = s_wasInFight.TryGetValue(enemy.Ptr, out var before);
        s_wasInFight[enemy.Ptr] = inFight;
        if (!known || before || !inFight || s_fightLines >= MaxFightLines)
        {
            return;
        }
        s_fightLines++;
        var target = *(IntPtr*)(ptr + PawnTargetPlayer);
        var look = enemy.Controller is RBMAIController ai ? ai.GetViewDir(false) : Vector3.Zero;
        var ours = s_ourStarts.TryGetValue((IntPtr)controller, out var at) && Environment.TickCount64 - at < 3000;
        var players = Game.GetEngine().GamePlayers;
        var pawn1 = players.Count > 0 ? players[0]?.Actor?.Pawn : null;
        var k2 = ExtraIndex(p2Ptr);
        var pawn2 = k2 > 0 ? s_xPawn[k2] : null;
        var name2 = k2 > 0 ? $"P{k2 + 1}" : "P2";
        var to1 = Geometry(location, look, p1Location).Text;
        var to2 = p2Ptr != IntPtr.Zero ? Geometry(location, look, p2Location).Text : "no other player";
        var who = Who(target);
        if (who == "other")
        {
            who = "no player";
        }
        Debug.Log($"AO_P2World: [fight start] {ObjectName(enemy.Ptr)} targets {who}{(ours ? ", started by this script's sight help" : ", started by the game")}: to P1 {to1} ({MoveText(pawn1)}); to {name2} (nearest other player) {to2} ({MoveText(pawn2)}){(s_fightLines == MaxFightLines ? " (no more [fight start] lines)" : "")}");
    }

    static string MoveText(Pawn? pawn) => pawn is null ? "none" : $"{pawn.Physics}{(pawn.bIsCrouched ? ", crouching" : "")}";

    // Distance, and the cosines of the angles left/right and above/below between where an enemy looks and a point
    readonly record struct Geo(float Distance, float Horizontal, float Vertical, string Text);

    static Geo Geometry(Vector3 from, Vector3 look, Vector3 to)
    {
        var delta = to - from;
        var distance = delta.Length();
        var flat = new Vector2(delta.X, delta.Y);
        var flatLength = flat.Length();
        var lookFlat = new Vector2(look.X, look.Y);
        var horizontal = flatLength > 1f && lookFlat.Length() > 0.001f ? Vector2.Dot(Vector2.Normalize(lookFlat), flat / flatLength) : 1f;
        var vertical = distance > 1f ? flatLength / distance : 1f;
        var side = MathF.Acos(Math.Clamp(horizontal, -1f, 1f)) * 180f / MathF.PI;
        var up = MathF.Atan2(delta.Z, MathF.Max(flatLength, 0.001f)) * 180f / MathF.PI;
        return new Geo(distance, horizontal, vertical, $"{distance:F0} units, {side:F0} degrees off its view, {up:F0} degrees {(up >= 0 ? "up" : "down")}");
    }

    static string VisName(int category) => category switch
    {
        0 => "None",
        1 => "Suspect",
        2 => "SlowSpot",
        3 => "QuickSpot",
        4 => "InstantSpot",
        _ => $"category {category}",
    };

    static void SetReason(IntPtr behaviour, string reason)
    {
        if (s_sightReason.Count > 4000)
        {
            s_sightReason.Clear();
        }
        s_sightReason[behaviour] = reason;
    }

    // For enemies watching an extra player whose idle check the game has not run for 2 s
    static unsafe void SightFallback(RBMPawnAI enemy, byte* ptr)
    {
        var controller = *(byte**)(ptr + PawnController);
        if (controller == null || !IsA((IntPtr)controller, s_aiControllerClass) || (*(int*)(controller + ControllerFlags) & 0x8) != 0)
        {
            return;
        }
        if (enemy.Controller is not RBMAIController ai)
        {
            return;
        }
        var list = ai.BehaviourList;
        for (var i = 0; i < list.Count && i < 8; i++)
        {
            if (list[i] is not RBM2Behaviour_IdleConfig idle)
            {
                continue;
            }
            var last = s_lastIdleCall.TryGetValue(idle.Ptr, out var f) ? f : 0;
            if (s_frame - last < 120)
            {
                continue; // the game runs its own check for this one
            }
            SightCheck(idle, false, fromGame: false);
        }
    }

    // ---------------------------------------------------------------- report and the F8 test

    static unsafe void Update(long now)
    {
        if (!s_installed)
        {
            return;
        }
        var gi = Game.GetGameInfo();
        if (gi.IsFrontend() || gi is not RGameInfo game)
        {
            s_asks.Clear();
            s_reported.Clear();
            s_targetChanged.Clear();
            s_batmanChanged.Clear();
            s_lastAsleep.Clear();
            s_lastIdleCall.Clear();
            s_lastLosAllowed.Clear();
            s_lastLosForced.Clear();
            s_nearLogged.Clear();
            s_sightReason.Clear();
            return;
        }
        var ranges = $"full {game.FullStasisRange}, IC {game.ICStasisRange}, level {game.StasisLevel}";
        if (ranges != s_lastRanges)
        {
            s_lastRanges = ranges;
            Debug.Log($"AO_P2World: the game's stasis ranges: {ranges}");
        }
        if (s_moveToClass == IntPtr.Zero)
        {
            s_moveToClass = RBMBehaviour_MoveToBase.StaticClass().Ptr;
            s_aiControllerClass = RBMAIController.StaticClass().Ptr;
        }

        var players = Game.GetEngine().GamePlayers;
        var p1 = players.Count > 0 ? players[0].Actor?.Pawn : null;
        var p1Ptr = p1?.Ptr ?? IntPtr.Zero;
        var fullRange = game.FullStasisRange;
        var p1Location = p1?.Location ?? Vector3.Zero;
        // Version 12: the extra players (2 to 4) with a living character, and every player for the names in the log
        s_whoPlayers[0] = p1Ptr;
        var extras = new List<int>();
        var extraLocations = new Vector3[MaxPlayers];
        for (var k = 1; k < MaxPlayers; k++)
        {
            s_whoPlayers[k] = k < players.Count ? players[k]?.Actor?.Pawn?.Ptr ?? IntPtr.Zero : IntPtr.Zero;
            if (s_xValid[k] && s_xPtr[k] != IntPtr.Zero)
            {
                extras.Add(k);
                extraLocations[k] = new Vector3(s_xX[k], s_xY[k], s_xZ[k]);
            }
        }
        // Some extra player far from player 1 (the near-player report is about enemies near such players)
        var farExtras = extras.Where(k => p1Ptr != IntPtr.Zero && Vector3.Distance(p1Location, extraLocations[k]) > fullRange).ToList();
        var p2Far = farExtras.Count > 0;

        LogPlayerList();

        // Forget stasis answers older than about 20 s (enemies that are gone or no longer asked)
        if (s_asks.Count > 0)
        {
            foreach (var old in s_asks.Where(kv => s_frame - kv.Value.Frame > 1200).Select(kv => kv.Key).ToList())
            {
                s_asks.Remove(old);
            }
        }

        var time = Game.GetWorldInfo().TimeSeconds;
        var seen = new HashSet<IntPtr>();
        var lines = 0;
        var nearLines = 0;
        int nearP2 = 0, asleepNearP2 = 0, forcedNearP2 = 0;
        for (var pawn = Game.GetWorldInfo().PawnList; pawn is not null; pawn = pawn.NextPawn)
        {
            if (pawn is not RBMPawnAI enemy)
            {
                continue;
            }
            var ptr = (byte*)enemy.Ptr;
            seen.Add(enemy.Ptr);
            var location = *(Vector3*)(ptr + ActorLocation);
            var d1 = p1Ptr != IntPtr.Zero ? Vector3.Distance(location, p1Location) : float.MaxValue;
            // Version 12: d2 is the distance to the nearest extra player (k2, p2Ptr, p2Location)
            var d2 = float.MaxValue;
            var k2 = -1;
            foreach (var k in extras)
            {
                var dk = Vector3.Distance(location, extraLocations[k]);
                if (dk < d2)
                {
                    d2 = dk;
                    k2 = k;
                }
            }
            var p2Ptr = k2 > 0 ? s_xPtr[k2] : IntPtr.Zero;
            var p2Location = k2 > 0 ? extraLocations[k2] : Vector3.Zero;
            var alive = *(int*)(ptr + PawnHealth) > 0;

            if (alive && p1Ptr != IntPtr.Zero && Math.Min(d1, d2) <= FightLogRange)
            {
                try
                {
                    TrackFight(enemy, ptr, location, p1Location, p2Location, p1Ptr, p2Ptr);
                }
                catch (Exception e)
                {
                    if (s_sightErrors < 5)
                    {
                        s_sightErrors++;
                        Debug.Log($"AO_P2World: [fight start] check failed: {e.Message}");
                    }
                }
            }

            if (p2Far && alive && farExtras.Any(k => Vector3.Distance(location, extraLocations[k]) <= fullRange))
            {
                nearP2++;
                var asleepNow = (*(int*)(ptr + ActorFlagsA0) & 0x40) != 0;
                if (asleepNow)
                {
                    asleepNearP2++;
                }
                if (s_lastAsleep.TryGetValue(enemy.Ptr, out var asleepBefore) && asleepBefore != asleepNow)
                {
                    if (asleepNow)
                    {
                        s_sleptNearP2++;
                    }
                    else
                    {
                        s_wokeNearP2++;
                    }
                }
                s_lastAsleep[enemy.Ptr] = asleepNow;
                if ((*(int*)(ptr + PawnFlags918) & 0x200) != 0)
                {
                    forcedNearP2++;
                }
            }

            if (s_nearestPlayer && alive && p1Ptr != IntPtr.Zero && p2Ptr != IntPtr.Zero && Math.Min(d1, d2) <= fullRange && !AO_Bosses.IsBoss(enemy.Ptr))
            {
                // Version 12: every player with his distance to reach (player 1 first)
                var candidates = new List<(IntPtr Pawn, float Reach)> { (p1Ptr, Reach(location, p1Location)) };
                foreach (var k in extras)
                {
                    candidates.Add((s_xPtr[k], Reach(location, extraLocations[k])));
                }
                Retarget(ptr, candidates);
            }

            if (s_sightHelp && alive && p2Ptr != IntPtr.Zero && d2 <= SightFallbackRange && d2 < d1 && !AO_Bosses.IsBoss(enemy.Ptr))
            {
                try
                {
                    SightFallback(enemy, ptr);
                }
                catch (Exception e)
                {
                    if (s_sightErrors < 5)
                    {
                        s_sightErrors++;
                        Debug.Log($"AO_P2World: sight fallback failed: {e}");
                    }
                }
            }

            if (alive && p2Ptr != IntPtr.Zero && d2 <= NearP2Range && d2 < d1 && s_nearLines < MaxNearLines)
            {
                try
                {
                    NearP2Line(enemy, ptr, k2, d1, d2, now, ref nearLines);
                }
                catch (Exception e)
                {
                    if (s_sightErrors < 5)
                    {
                        s_sightErrors++;
                        Debug.Log($"AO_P2World: [near P2] line failed: {e}");
                    }
                }
            }

            if (s_report && Math.Min(d1, d2) <= ReportRange)
            {
                var line = Describe(enemy, ptr, d1, d2, time, out var signature);
                var known = s_reported.TryGetValue(enemy.Ptr, out var last);
                if ((!known || last.Signature != signature) && lines < MaxLinesPerUpdate)
                {
                    lines++;
                    s_reported[enemy.Ptr] = (signature, now);
                    Debug.Log($"AO_P2World: [enemy] {line}");
                }
            }
        }
        foreach (var gone in s_reported.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            s_reported.Remove(gone);
        }
        foreach (var gone in s_lastAsleep.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            s_lastAsleep.Remove(gone);
        }
        foreach (var gone in s_wasInFight.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            s_wasInFight.Remove(gone);
        }
        if (s_ourStarts.Count > 2000)
        {
            s_ourStarts.Clear();
        }
        foreach (var gone in s_nearLogged.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            s_nearLogged.Remove(gone);
        }
        foreach (var dict in new[] { s_lastIdleCall, s_lastLosAllowed, s_lastLosForced })
        {
            if (dict.Count > 0)
            {
                foreach (var old in dict.Where(kv => s_frame - kv.Value > 2400).Select(kv => kv.Key).ToList())
                {
                    dict.Remove(old);
                }
            }
        }

        if (now >= s_nextReport)
        {
            s_nextReport = now + ReportIntervalMs;
            var keptRecently = s_keptAwake - s_keptAwakeAtLastReport;
            var unforcedRecently = s_unforced - s_unforcedAtLastReport;
            var retargetsRecently = s_retargets - s_retargetsAtLastReport;
            s_keptAwakeAtLastReport = s_keptAwake;
            s_unforcedAtLastReport = s_unforced;
            s_retargetsAtLastReport = s_retargets;
            if (p2Far && s_report)
            {
                var report = $"near the extra players far from player 1 ({string.Join(", ", farExtras.Select(k => $"P{k + 1}"))}): {nearP2} enemies, {asleepNearP2} asleep, {forcedNearP2} forced into stasis; help {(s_enabled ? "on" : "OFF")}, nearest player {(s_nearestPlayer ? "on" : "OFF")}";
                if (report != s_lastReport || unforcedRecently > 0 || s_wokeNearP2 + s_sleptNearP2 > 0)
                {
                    s_lastReport = report;
                    Debug.Log($"AO_P2World: {report}; last 2 s: 'awake' answers for the extra players {keptRecently}, forced-stasis flags cleared for them {unforcedRecently}, woke {s_wokeNearP2}, fell asleep {s_sleptNearP2}");
                }
            }
            s_wokeNearP2 = 0;
            s_sleptNearP2 = 0;
            if (s_report && s_idleChecksP2 + s_fallbackChecks > 0)
            {
                Debug.Log($"AO_P2World: sight of the extra players, last 2 s: game's idle checks for enemies watching one of them {s_idleChecksP2} (said 'close' {s_idleCloseP2}), this script's own checks {s_fallbackChecks}, sight checks allowed by the game {s_losAllowed}, refused {s_losRefused}, done anyway {s_losForced}, saw one of them {s_losSeen}; the enemies' own perception said None {s_visCounts[0]}, Suspect {s_visCounts[1]}, SlowSpot {s_visCounts[2]}, QuickSpot {s_visCounts[3]}, InstantSpot {s_visCounts[4]}; help {(s_sightHelp ? "on" : "OFF")}");
            }
            s_idleChecksP2 = s_idleCloseP2 = s_losAllowed = s_losRefused = s_losForced = s_losSeen = s_fallbackChecks = 0;
            Array.Clear(s_visCounts);
            if (s_report && retargetsRecently > 0)
            {
                Debug.Log($"AO_P2World: nearest player: {retargetsRecently} target/Batman changes in the last 2 s");
            }
            if (s_detourErrors > 0)
            {
                Debug.Log($"AO_P2World: {s_detourErrors} errors in the stasis detour so far");
            }
        }
    }

    // Version 6: time used by this script in the last 30 s
    static void LogPerf()
    {
        var ms = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var frames = Math.Max(1, s_perfFrames);
        Debug.Log(
            $"AO_P2World: [time] last 30 s, {s_perfFrames} frames: update {s_perfUpdateTicks * ms:F0} ms ({s_perfUpdateTicks * ms / frames:F3} ms per frame); "
                + $"stasis question {s_perfDetourCalls} calls, this script's part {s_perfDetourTicks * ms:F0} ms; "
                + $"idle sight check {s_perfIdleCalls} calls, this script's part {s_perfIdleTicks * ms:F0} ms"
        );
        s_perfUpdateTicks = s_perfDetourTicks = s_perfIdleTicks = s_perfDetourCalls = s_perfIdleCalls = s_perfFrames = 0;
    }

    // Version 7: one line when an enemy near player 2 (and nearer to him than to player 1) changes state.
    // Version 12: near extra player k (the nearest one), named in the line.
    static unsafe void NearP2Line(RBMPawnAI enemy, byte* ptr, int k, float d1, float d2, long now, ref int lines)
    {
        var asleep = (*(int*)(ptr + ActorFlagsA0) & 0x40) != 0;
        var target = Who(*(IntPtr*)(ptr + PawnTargetPlayer));
        var inCombat = false;
        var parts = new System.Text.StringBuilder();
        var controller = *(byte**)(ptr + PawnController);
        if (controller != null && IsA((IntPtr)controller, s_aiControllerClass))
        {
            inCombat = (*(int*)(controller + ControllerFlags) & 0x8) != 0;
            if (enemy.Controller is RBMAIController ai)
            {
                var list = ai.BehaviourList;
                for (var i = 0; i < list.Count && i < 6; i++)
                {
                    var behaviour = list[i];
                    if (behaviour is null)
                    {
                        continue;
                    }
                    parts.Append(parts.Length > 0 ? "; " : "").Append(ClassName(behaviour.Ptr));
                    if (IsA(behaviour.Ptr, s_moveToClass))
                    {
                        parts.Append($" watching {Who(*(IntPtr*)((byte*)behaviour.Ptr + BehaviourBatman))}");
                    }
                    if (behaviour is RBM2Behaviour_IdleConfig idle)
                    {
                        ref var options = ref idle.CSOptions;
                        parts.Append($" (fight on sight {YesNo(options.bStartCombatOnLOS)}, fight already triggered {YesNo(options.bCombatTriggered)}");
                        if (s_sightReason.TryGetValue(behaviour.Ptr, out var why))
                        {
                            parts.Append($", last sight check: {why}");
                        }
                        parts.Append(')');
                    }
                }
            }
        }
        else
        {
            parts.Append(controller == null ? "no controller" : $"controller {ClassName((IntPtr)controller)}");
        }
        var signature = $"{asleep}|{target}|{inCombat}|{parts}";
        if (s_nearLogged.TryGetValue(enemy.Ptr, out var last) && (last.Signature == signature || now - last.Time < NearLineIntervalMs))
        {
            return;
        }
        if (lines >= MaxNearLinesPerUpdate)
        {
            return;
        }
        s_nearLogged[enemy.Ptr] = (signature, now);
        lines++;
        s_nearLines++;
        Debug.Log($"AO_P2World: [near P{k + 1}] {ObjectName(enemy.Ptr)} {d2:F0} units from P{k + 1}, {Distance(d1)} from P1: asleep {YesNo(asleep)}, target {target}, in a fight {YesNo(inCombat)}; behaviours: {parts}");
        if (s_nearLines == MaxNearLines)
        {
            Debug.Log("AO_P2World: [near P2] line limit reached for this session");
        }
    }

    static unsafe string Describe(RBMPawnAI enemy, byte* ptr, float d1, float d2, float time, out string signature)
    {
        var asleep = (*(int*)(ptr + ActorFlagsA0) & 0x40) != 0;
        var flags = *(int*)(ptr + PawnFlags918);
        var forced = (flags & 0x200) != 0;
        var suspended = (flags & 0x10000100) != 0;
        var target = Who(*(IntPtr*)(ptr + PawnTargetPlayer));
        var health = *(int*)(ptr + PawnHealth);

        var inCombat = false;
        var behaviours = new System.Text.StringBuilder();
        var controller = *(byte**)(ptr + PawnController);
        if (controller != null && IsA((IntPtr)controller, s_aiControllerClass))
        {
            inCombat = (*(int*)(controller + ControllerFlags) & 0x8) != 0;
            var data = *(IntPtr**)(controller + ControllerBehaviourList);
            var count = *(int*)(controller + ControllerBehaviourList + 4);
            for (var i = 0; data != null && i < count && i < 8; i++)
            {
                var behaviour = data[i];
                if (behaviour == IntPtr.Zero)
                {
                    continue;
                }
                behaviours.Append(behaviours.Length > 0 ? ", " : "").Append(ClassName(behaviour));
                if (IsA(behaviour, s_moveToClass))
                {
                    behaviours.Append($"(Batman={Who(*(IntPtr*)((byte*)behaviour + BehaviourBatman))})");
                }
            }
        }
        else
        {
            behaviours.Append(controller == null ? "no controller" : $"controller {ClassName((IntPtr)controller)}");
        }

        var drawnAgo = float.MaxValue;
        foreach (var offset in MeshOffsets)
        {
            var component = *(byte**)(ptr + offset);
            if (component != null)
            {
                drawnAgo = Math.Min(drawnAgo, time - *(float*)(component + ComponentLastRenderTime));
            }
        }
        var velocity = *(Vector3*)(ptr + ActorVelocity);
        var check = "not asked recently";
        if (s_asks.TryGetValue(enemy.Ptr, out var ask) && s_frame - ask.Frame < 120)
        {
            check = $"game {(ask.GameAnswer != 0 ? "stasis" : "awake")}, ours {(ask.OurAnswer != 0 ? "stasis" : "awake")}{(ask.Unforced ? ", forced flag cleared" : "")}";
        }

        signature = $"{asleep}|{forced}|{suspended}|{target}|{inCombat}|{health > 0}|{behaviours}";
        return $"{ObjectName(enemy.Ptr)} d1={Distance(d1)} d2={Distance(d2)} health={health} asleep={YesNo(asleep)} forced={YesNo(forced)} "
            + $"suspended={YesNo(suspended)} target={target} combat={YesNo(inCombat)} speed={velocity.Length():F0} "
            + $"drawn={(drawnAgo == float.MaxValue ? "no mesh" : $"{drawnAgo:F1}s ago")} check=[{check}] behaviours=[{behaviours}]";
    }

    // Version 6: distance with height counted twice (harder to reach someone above or below)
    static float Reach(Vector3 from, Vector3 to)
    {
        var d = to - from;
        return MathF.Sqrt(d.X * d.X + d.Y * d.Y + ReachHeightFactor * ReachHeightFactor * d.Z * d.Z);
    }

    // Version 6: keep the current player unless another is clearly easier to reach.
    // Version 12: among all players: the easiest to reach, if he beats the current one by the margin
    static IntPtr Choose(IntPtr current, List<(IntPtr Pawn, float Reach)> players)
    {
        var index = players.FindIndex(p => p.Pawn == current);
        if (index < 0)
        {
            return current; // not one of the players: the game's choice stays
        }
        var currentReach = players[index].Reach;
        var best = index;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Reach < players[best].Reach)
            {
                best = i;
            }
        }
        if (best != index && players[best].Reach + Math.Max(MinRetargetMargin, currentReach * RetargetShare) < currentReach)
        {
            return players[best].Pawn;
        }
        return current;
    }

    // F8: the enemy's target player and its behaviours' Batman become the clearly easiest-to-reach player
    static unsafe void Retarget(byte* enemy, List<(IntPtr Pawn, float Reach)> players)
    {
        var target = (IntPtr*)(enemy + PawnTargetPlayer);
        var chosen = Choose(*target, players);
        if (chosen != *target)
        {
            s_targetChanged.TryAdd((IntPtr)enemy, *target);
            *target = chosen;
            s_retargets++;
        }
        var controller = *(byte**)(enemy + PawnController);
        if (controller == null || !IsA((IntPtr)controller, s_aiControllerClass))
        {
            return;
        }
        var data = *(IntPtr**)(controller + ControllerBehaviourList);
        var count = *(int*)(controller + ControllerBehaviourList + 4);
        for (var i = 0; data != null && i < count && i < 32; i++)
        {
            var behaviour = data[i];
            if (behaviour == IntPtr.Zero || !IsA(behaviour, s_moveToClass))
            {
                continue;
            }
            var batman = (IntPtr*)((byte*)behaviour + BehaviourBatman);
            var chosenBatman = Choose(*batman, players);
            if (chosenBatman != *batman)
            {
                s_batmanChanged.TryAdd(behaviour, *batman);
                *batman = chosenBatman;
                s_retargets++;
            }
        }
    }

    // F8 off: put back what the test changed, for enemies and behaviours that still exist
    static unsafe void RestoreTargets()
    {
        var players = Game.GetEngine().GamePlayers;
        // Version 12: every player's character
        var playerPawns = new HashSet<IntPtr>();
        for (var k = 0; k < players.Count && k < MaxPlayers; k++)
        {
            if (players[k]?.Actor?.Pawn?.Ptr is { } own && own != IntPtr.Zero)
            {
                playerPawns.Add(own);
            }
        }
        int targets = 0, batmen = 0;
        if (!Game.GetGameInfo().IsFrontend() && s_aiControllerClass != IntPtr.Zero)
        {
            for (var pawn = Game.GetWorldInfo().PawnList; pawn is not null; pawn = pawn.NextPawn)
            {
                if (pawn is not RBMPawnAI enemy)
                {
                    continue;
                }
                var ptr = (byte*)enemy.Ptr;
                var target = (IntPtr*)(ptr + PawnTargetPlayer);
                if (s_targetChanged.TryGetValue(enemy.Ptr, out var originalTarget) && playerPawns.Contains(*target))
                {
                    *target = originalTarget;
                    targets++;
                }
                var controller = *(byte**)(ptr + PawnController);
                if (controller == null || !IsA((IntPtr)controller, s_aiControllerClass))
                {
                    continue;
                }
                var data = *(IntPtr**)(controller + ControllerBehaviourList);
                var count = *(int*)(controller + ControllerBehaviourList + 4);
                for (var i = 0; data != null && i < count && i < 32; i++)
                {
                    var behaviour = data[i];
                    if (behaviour != IntPtr.Zero && s_batmanChanged.TryGetValue(behaviour, out var originalBatman))
                    {
                        var batman = (IntPtr*)((byte*)behaviour + BehaviourBatman);
                        if (playerPawns.Contains(*batman))
                        {
                            *batman = originalBatman;
                            batmen++;
                        }
                    }
                }
            }
        }
        s_targetChanged.Clear();
        s_batmanChanged.Clear();
        Debug.Log($"AO_P2World: nearest player: put back {targets} target players and {batmen} behaviour Batmen");
    }

    static unsafe void LogPlayerList()
    {
        var gri = Game.GetGameRI();
        if (gri is null)
        {
            return;
        }
        var array = (byte*)gri.Ptr + GameRIPlayerList;
        var data = *(IntPtr**)array;
        var count = *(int*)(array + 4);
        var text = new System.Text.StringBuilder();
        for (var i = 0; data != null && i < count && i < 8; i++)
        {
            text.Append(i > 0 ? ", " : "").Append(Who(data[i]));
        }
        var list = text.ToString();
        if (list != s_lastPlayerList)
        {
            s_lastPlayerList = list;
            Debug.Log($"AO_P2World: the game's player list (RGameRI.PlayerList): [{list}]");
        }
    }

    // ---------------------------------------------------------------- helpers

    // Version 12: "P1" to "P4" for a player's character (s_whoPlayers, set at each update), "none" or "other"
    static string Who(IntPtr pawn)
    {
        if (pawn == IntPtr.Zero)
        {
            return "none";
        }
        for (var k = 0; k < MaxPlayers; k++)
        {
            if (s_whoPlayers[k] == pawn)
            {
                return $"P{k + 1}";
            }
        }
        return "other";
    }

    static string YesNo(bool value) => value ? "yes" : "no";

    static string Distance(float value) => value == float.MaxValue ? "-" : $"{value:F0}";

    static unsafe bool IsA(IntPtr obj, IntPtr cls)
    {
        if (obj == IntPtr.Zero || cls == IntPtr.Zero)
        {
            return false;
        }
        var current = *(IntPtr*)((byte*)obj + ObjectClassOffset);
        for (var i = 0; current != IntPtr.Zero && i < 64; i++)
        {
            if (current == cls)
            {
                return true;
            }
            current = *(IntPtr*)((byte*)current + StructSuper);
        }
        return false;
    }

    static unsafe string ObjectName(IntPtr obj)
    {
        try
        {
            var p = (byte*)obj;
            return new FName(*(int*)(p + ObjectNameOffset)) { Number = *(int*)(p + ObjectNameOffset + 4) }.ToString();
        }
        catch (Exception)
        {
            return $"0x{obj:X8}";
        }
    }

    static unsafe string ClassName(IntPtr obj)
    {
        var cls = *(IntPtr*)((byte*)obj + ObjectClassOffset);
        return cls == IntPtr.Zero ? "?" : ObjectName(cls);
    }
}
