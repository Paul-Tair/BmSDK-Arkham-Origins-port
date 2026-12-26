using System.Numerics;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - health and armour refill after fights for both players.
//
// Version 1 (test 22) gave the other player the game's refill flag (RPawnPlayer.bReplenishHealth)
// after a fight and filled his health itself when nothing happened. Test 22: both players' health
// refilled, but player 1's combat and ballistic armour did not. What the log and AO_ScriptDump.txt
// showed:
//   - the refill flag is not how the game refills after a fight: ReplenishRate and
//     TimeBeforeReplenish are 0 in story mode, player 2's flag never came on, and setting it for
//     player 1 did nothing (version 1 then filled his health itself);
//   - the game calls RPlayerController.NotifyCombatFinished for both players' controllers at the
//     same moment; it only records the result, registers a game action and tells the shock gloves;
//   - player 2's health went from 82 to 100 in one step about 4 s after a fight;
//     RPawnPlayer.RestoreHealthAndArmour(HealthToRecover) adds health up to MaxHealth and gives what
//     is left over to both armour bars (RestoreArmour -> SetArmourCurrent, each capped at
//     CurrentArmourMaxima; index 0 = melee/combat armour, 1 = ballistic). The game most likely calls
//     it only for its own player, who is player 2 in this mod.
//
// What version 2 does:
//   1. RestoreHealthAndArmour is redirected: the game's call runs unchanged and is logged (which
//      player, the amount, health and armour before and after). Then the OTHER player gets the same
//      call with the same amount, so his health and armour are refilled by the game's own code, if
//      he is alive, missing something and not fighting (no enemy in combat within 3,000 units).
//      If he is still fighting, it waits until no enemy near him has been in combat for 3 s.
//   2. Fallback: after a won fight (NotifyCombatFinished with BatmanWasVictorious), a player who has
//      had no refill 10 s later, whose own fight is over and who is missing health or armour gets
//      RestoreHealthAndArmour with what he is missing (missing health plus the larger armour gap),
//      so both bars fill.
//   3. Logs NotifyCombatStarted/Finished and both players' health and armour when they change.
//   F2 switches 1 and 2 off and on (on at start). Logging goes on either way.
//
// Version 3 (test 23: both players' health and armour refilled, but once player 1's ballistic armour
// stayed at 91 of 100): the game's amount fits its own player. After that fight it refilled player 2
// with 75 (he was missing 60), and player 1, missing 84, got the same 75. The other player now gets
// the game's amount or what he is missing himself, whichever is larger, so he ends up full too
// (the game's amounts filled its own player completely every time in tests 22 and 23).
//
// Version 4 (test 48): player 2's armour. After test 47 player 2's Robin had health but no armour in story
// mode ("combat armour none, ballistic armour none" in every AO_Health line: both armour maxima -1), while
// Robin had 100/100 of each in a Challenge map. The game sets the armour maxima in
// RPawnPlayer.UpdateMaximumHealthAndArmour (read in test 23's code dump): for each kind it asks the
// character class for its unlocked level (GetUnlockedMeleeArmourLevel / GetUnlockedBallisticArmourLevel;
// RPawnPlayer's own answer is -1, Batman's class answers from the story upgrades) and takes that entry of
// the class's MeleeArmourUpgrades / BallisticArmourUpgrades, or -1 (no armour) for level -1. Robin's
// class (from the Robin mod) answers -1 in story mode. So version 4, once a second, while player 1 has
// armour of a kind: player 2's maximum of that kind becomes player 1's (which comes from Batman's unlocked
// upgrades), so Robin's armour follows Batman's upgrades. Player 2's armour is filled when he gets armour,
// and goes up with the maximum when it rises. (The bindings call the function object they name, here
// RPawnPlayer's own GetUnlocked...Level, which answers -1, so the classes' own answers are not asked.) The level is written directly and the maximum through the game's SetArmourMaximum (which also
// shows the armour bar): the game's SetArmourCurrent also saves the value as the character's saved armour,
// and what Robin's class does with that is not known yet. Each change is logged, and once per character
// both players' levels, maxima and upgrade lists. F2 switches this off and on together with the refills.
//
// Version 5 (test 49): test 48 showed player 2's armour MAXIMA were already 100/100 (Robin's own upgrade lists,
// 25/50/75/100, at the same WayneTech upgrade level as Batman's), so version 4 changed nothing; his armour
// LEVELS were -1. The code dump of test 48 explains it: UpdateMaximumHealthAndArmour sets the level to
// Min(saved armour, maximum) outside Challenge mode (and unless the maximum just changed), the saved armour
// comes from GetPersistentMeleeArmour / ...Ballistic..., which Batman's class reads from the save
// (RPersistentData.MeleeArmour / BallisticArmour) and Robin's class does not override (RPawnPlayer's answer:
// -1). So Robin's level is Min(-1, 100) = -1, "no armour"; and RestoreArmour (the refill after a fight)
// skips a level of -1. Robin's class does not override SetPersistentMeleeArmour / ...Ballistic... either
// (RPawnPlayer's are empty), so the game's SetArmourCurrent is safe for him: it does not touch Batman's
// saved armour. Version 5: while player 2's maximum of a kind is above 0 and his level is -1, his level is
// set to the maximum with SetArmourCurrent (once a second check, logged); a level of 0 or more is the game's
// and is left alone. The version 4 rule stays: if player 2's maximum differs from player 1's (above 0), it
// becomes player 1's (SetArmourMaximum), and his level is set with SetArmourCurrent.
//
// Version 6 (2.0, players 3 and 4): everything above, written for "the other player", now covers every player
// (up to 4): when the game refills one player, every other player gets the same refill (or what he is missing,
// whichever is larger), each waiting for his own fight to end; the fallback after a won fight is per player; and
// the armour rules for player 2 apply to players 3 and 4 too (their maximum follows player 1's, a level of -1 is
// filled). With two players it does exactly what version 5 did.
[Script]
public class AO_Health : Script
{
    const int CheckIntervalMs = 250;
    const float FightRange = 3000f;
    const long FightQuietMs = 3000;
    const long PendingLimitMs = 600000;
    const long FallbackDelayMs = 10000;
    const long FallbackRetryMs = 3000;
    const int MaxLogLines = 400;
    const int MaxPlayers = 4;

    static bool s_enabled = true;
    static bool s_mirroring;
    static long s_nextCheck;
    static int s_logLines;
    static bool s_errorLogged;

    static readonly string[] s_lastSignature = { "", "", "", "" };
    static readonly IntPtr[] s_lastPawn = new IntPtr[MaxPlayers];

    // A refill waiting for that player's own fight to end
    static readonly int[] s_pendingAmount = new int[MaxPlayers];
    static readonly long[] s_pendingSince = new long[MaxPlayers];
    static readonly string[] s_pendingReason = { "", "", "", "" };
    static readonly long[] s_quietSince = new long[MaxPlayers];

    // Fallback after a won fight: when it is due (0 = not due)
    static readonly long[] s_fallbackDue = new long[MaxPlayers];
    static readonly long[] s_fallbackSet = new long[MaxPlayers];

    // Version 4: the extra players' armour follows player 1's unlocked armour level
    const long ArmourCheckMs = 1000;
    static long s_nextArmourCheck;
    static readonly IntPtr[] s_armourReportedFor = new IntPtr[MaxPlayers];
    static int s_armourLogs;

    public override void Main()
    {
        Debug.Log("AO_Health v6: loaded (the game's health-and-armour refill for every player, up to 4, each filled completely; the extra players' armour follows player 1's unlocked armour level and is filled when the game leaves it at -1; F2 = on/off, on at start)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key != Keys.F2)
        {
            return;
        }
        s_enabled = !s_enabled;
        if (!s_enabled)
        {
            for (var i = 0; i < MaxPlayers; i++)
            {
                s_pendingSince[i] = 0;
                s_pendingAmount[i] = 0;
                s_fallbackDue[i] = 0;
            }
        }
        Debug.Log($"AO_Health: refill help switched {(s_enabled ? "ON" : "OFF")} (F2)");
    }

    // ---------------------------------------------------------------- the game's calls

    [Redirect(typeof(RPawnPlayer), nameof(RPawnPlayer.RestoreHealthAndArmour))]
    public static void RestoreRedirect(RPawnPlayer self, int HealthToRecover)
    {
        if (s_mirroring)
        {
            // This script's own call for the other player: just run the game's code
            self.RestoreHealthAndArmour(HealthToRecover);
            return;
        }
        var player = -1;
        var before = "";
        try
        {
            player = PawnIndex(self);
            before = State(self);
        }
        catch (Exception)
        {
        }
        self.RestoreHealthAndArmour(HealthToRecover);
        try
        {
            var now = Environment.TickCount64;
            if (player >= 0)
            {
                s_fallbackDue[player] = 0;
            }
            Log($"the game refills {PlayerName(player)} (RestoreHealthAndArmour({HealthToRecover})): {before} -> {State(self)}");
            if (s_enabled && player >= 0 && PlayerCount() > 1 && HealthToRecover > 0)
            {
                // Version 6: every other player, not only "the other one"
                for (var j = 0; j < PlayerCount() && j < MaxPlayers; j++)
                {
                    if (j != player)
                    {
                        Mirror(j, HealthToRecover, $"the game refilled {PlayerName(player)}", now);
                    }
                }
            }
        }
        catch (Exception e)
        {
            LogError(e);
        }
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.NotifyCombatFinished))]
    public static void NotifyCombatFinishedRedirect(RPlayerController self, bool BatmanWasVictorious)
    {
        self.NotifyCombatFinished(BatmanWasVictorious);
        try
        {
            var player = ControllerIndex(self);
            Log($"the game says a fight is over for {PlayerName(player)} (won={BatmanWasVictorious}). {BothStates()}");
            if (s_enabled && BatmanWasVictorious && player >= 0 && player < MaxPlayers)
            {
                var now = Environment.TickCount64;
                if (s_fallbackDue[player] == 0)
                {
                    s_fallbackDue[player] = now + FallbackDelayMs;
                    s_fallbackSet[player] = now;
                }
            }
        }
        catch (Exception e)
        {
            LogError(e);
        }
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.NotifyCombatStarted))]
    public static void NotifyCombatStartedRedirect(RPlayerController self)
    {
        self.NotifyCombatStarted();
        try
        {
            Log($"the game says a fight started for {PlayerName(ControllerIndex(self))}");
        }
        catch (Exception e)
        {
            LogError(e);
        }
    }

    // ---------------------------------------------------------------- every 0.25 s

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (now < s_nextCheck)
        {
            return;
        }
        s_nextCheck = now + CheckIntervalMs;
        try
        {
            if (Game.GetGameInfo().IsFrontend())
            {
                Reset();
                return;
            }
            for (var i = 0; i < PlayerCount() && i < MaxPlayers; i++)
            {
                Check(i, now);
            }
            if (s_enabled && now >= s_nextArmourCheck)
            {
                s_nextArmourCheck = now + ArmourCheckMs;
                SyncArmour();
            }
        }
        catch (Exception e)
        {
            LogError(e);
        }
    }

    // Version 4: the extra players' armour maxima from player 1's unlocked levels (their own values for that level).
    // Version 6: players 2 to 4, each in turn.
    static void SyncArmour()
    {
        for (var k = 1; k < PlayerCount() && k < MaxPlayers; k++)
        {
            SyncArmour(k);
        }
    }

    static void SyncArmour(int k)
    {
        var p1 = PlayerPawn(0);
        var p2 = PlayerPawn(k);
        var name = PlayerName(k);
        if (p1 is null || p2 is null || p1.Health <= 0 || p2.Health <= 0)
        {
            return;
        }
        var p1Maxima = p1.CurrentArmourMaxima;
        if (s_armourReportedFor[k] != p2.Ptr)
        {
            s_armourReportedFor[k] = p2.Ptr;
            Log($"armour: P1 {ClassOf(p1)}: levels [{Ints(p1.CurrentArmourLevels)}], maxima [{Ints(p1Maxima)}], upgrade lists combat [{Ints(p1.MeleeArmourUpgrades)}] ballistic [{Ints(p1.BallisticArmourUpgrades)}], health {p1.Health}/{p1.MaxHealth} (list [{Ints(p1.HealthUpgrades)}]); "
                + $"{name} {ClassOf(p2)}: levels [{Ints(p2.CurrentArmourLevels)}], maxima [{Ints(p2.CurrentArmourMaxima)}], upgrade lists combat [{Ints(p2.MeleeArmourUpgrades)}] ballistic [{Ints(p2.BallisticArmourUpgrades)}], health {p2.Health}/{p2.MaxHealth} (list [{Ints(p2.HealthUpgrades)}])");
        }
        for (var t = 0; t < 2; t++)
        {
            if (t >= p1Maxima.Count || p1Maxima[t] <= 0)
            {
                continue; // player 1 has no armour of this kind: this player gets none either
            }
            var want = p1Maxima[t];
            var maxima = p2.CurrentArmourMaxima;
            var levels = p2.CurrentArmourLevels;
            var have = t < maxima.Count ? maxima[t] : -1;
            var current = t < levels.Count ? levels[t] : -1;
            var type = (RPawnPlayer.EArmourType)t;
            var kind = t == 0 ? "combat" : "ballistic";
            int next;
            if (have != want)
            {
                // version 4: player 2's maximum follows player 1's
                next = have <= 0 || current < 0 ? want : Math.Clamp(current + Math.Max(0, want - have), 0, want);
                p2.SetArmourMaximum(type, want);
            }
            else if (current < 0)
            {
                // version 5: the game left the level at -1 (Robin has no saved armour): fill it
                next = want;
            }
            else
            {
                continue;
            }
            p2.SetArmourCurrent(type, next);
            levels = p2.CurrentArmourLevels;
            var after = t < levels.Count ? levels[t].ToString() : "not stored";
            if (s_armourLogs++ < 20)
            {
                Log($"armour: {name}'s {kind} armour {current}/{have} -> {after}/{want} (P1's maximum {want})");
            }
        }
    }

    static string Ints(TArray<int> list)
    {
        var parts = new List<string>();
        for (var k = 0; k < list.Count && k < 12; k++)
        {
            parts.Add(list[k].ToString());
        }
        return string.Join(", ", parts);
    }

    static string ClassOf(GameObject obj) => obj.Class?.Name.ToString() ?? "?";

    static void Reset()
    {
        for (var i = 0; i < MaxPlayers; i++)
        {
            s_pendingSince[i] = 0;
            s_pendingAmount[i] = 0;
            s_fallbackDue[i] = 0;
            s_lastPawn[i] = IntPtr.Zero;
            s_lastSignature[i] = "";
        }
    }

    static void Check(int i, long now)
    {
        var pawn = PlayerPawn(i);
        var ptr = pawn?.Ptr ?? IntPtr.Zero;
        if (ptr != s_lastPawn[i])
        {
            // New character (map change, respawn): forget what was waiting for this player
            s_lastPawn[i] = ptr;
            s_pendingSince[i] = 0;
            s_pendingAmount[i] = 0;
            s_fallbackDue[i] = 0;
        }
        if (pawn is null)
        {
            return;
        }

        var signature = Signature(pawn);
        if (signature != s_lastSignature[i])
        {
            s_lastSignature[i] = signature;
            Log($"{PlayerName(i)}: {State(pawn)}");
        }
        if (!s_enabled)
        {
            return;
        }

        // A refill waiting for this player's own fight to end
        if (s_pendingSince[i] != 0)
        {
            if (now - s_pendingSince[i] > PendingLimitMs || pawn.Health <= 0)
            {
                Log($"{PlayerName(i)}'s waiting refill dropped ({(pawn.Health <= 0 ? "not alive" : $"{PendingLimitMs / 60000} minutes passed")})");
                s_pendingSince[i] = 0;
                s_pendingAmount[i] = 0;
            }
            else if (InFight(pawn.Location))
            {
                s_quietSince[i] = 0;
            }
            else if (s_quietSince[i] == 0)
            {
                s_quietSince[i] = now;
            }
            else if (now - s_quietSince[i] >= FightQuietMs)
            {
                var amount = s_pendingAmount[i];
                var reason = s_pendingReason[i];
                s_pendingSince[i] = 0;
                s_pendingAmount[i] = 0;
                Refill(i, pawn, Math.Max(amount, Missing(pawn)), $"{reason} (and {PlayerName(i)}'s own fight is over)");
            }
        }

        // Fallback after a won fight
        if (s_fallbackDue[i] != 0 && now >= s_fallbackDue[i] && s_pendingSince[i] == 0)
        {
            if (pawn.Health <= 0 || now - s_fallbackSet[i] > PendingLimitMs)
            {
                s_fallbackDue[i] = 0;
                return;
            }
            var need = Missing(pawn);
            if (need <= 0)
            {
                s_fallbackDue[i] = 0;
                return;
            }
            if (InFight(pawn.Location))
            {
                s_fallbackDue[i] = now + FallbackRetryMs;
                return;
            }
            Refill(i, pawn, need, $"no refill from the game {(now - s_fallbackSet[i]) / 1000.0:0.0} s after a won fight (fallback)");
        }
    }

    // ---------------------------------------------------------------- refilling

    // Give player j the same refill the game just gave the other player
    static void Mirror(int j, int amount, string reason, long now)
    {
        var pawn = PlayerPawn(j);
        if (pawn is null || pawn.Health <= 0)
        {
            Log($"{reason}: {PlayerName(j)} is not alive, no refill");
            return;
        }
        var missing = Missing(pawn);
        if (missing <= 0)
        {
            s_fallbackDue[j] = 0;
            Log($"{reason}: {PlayerName(j)} has full health and armour, no refill needed");
            return;
        }
        // Version 3: at least what this player is missing himself
        amount = Math.Max(amount, missing);
        if (InFight(pawn.Location))
        {
            s_pendingAmount[j] = Math.Max(s_pendingAmount[j], amount);
            if (s_pendingSince[j] == 0)
            {
                s_pendingSince[j] = now;
            }
            s_pendingReason[j] = reason;
            s_quietSince[j] = 0;
            Log($"{reason}: {PlayerName(j)} is still fighting; his refill ({amount}) waits until no enemy within {FightRange:F0} units has been in combat for {FightQuietMs / 1000} s");
            return;
        }
        Refill(j, pawn, amount, reason);
    }

    // RestoreHealthAndArmour on a player's character, through the game's own code
    static void Refill(int i, RPawnPlayer pawn, int amount, string reason)
    {
        var before = State(pawn);
        s_mirroring = true;
        try
        {
            pawn.RestoreHealthAndArmour(amount);
        }
        finally
        {
            s_mirroring = false;
        }
        s_fallbackDue[i] = 0;
        Log($"{reason}: {PlayerName(i)} gets RestoreHealthAndArmour({amount}): {before} -> {State(pawn)}");
    }

    // Missing health plus the larger armour gap (0 = nothing missing)
    static int Missing(RPawnPlayer pawn)
    {
        var missing = Math.Max(0, pawn.MaxHealth - pawn.Health);
        var levels = pawn.CurrentArmourLevels;
        var maxima = pawn.CurrentArmourMaxima;
        var gap = 0;
        for (var t = 0; t < 2 && t < levels.Count && t < maxima.Count; t++)
        {
            if (levels[t] != -1 && maxima[t] != -1)
            {
                gap = Math.Max(gap, maxima[t] - levels[t]);
            }
        }
        return missing + gap;
    }

    // ---------------------------------------------------------------- helpers

    // An enemy (alive, its AI in combat) within FightRange of this spot
    static bool InFight(Vector3 location)
    {
        var rangeSq = FightRange * FightRange;
        for (var pawn = Game.GetWorldInfo().PawnList; pawn is not null; pawn = pawn.NextPawn)
        {
            if (pawn is not RBMPawnAI enemy || enemy.Health <= 0)
            {
                continue;
            }
            if (Vector3.DistanceSquared(enemy.Location, location) > rangeSq)
            {
                continue;
            }
            if (enemy.Controller is RBMAIController controller && controller.bInCombat)
            {
                return true;
            }
        }
        return false;
    }

    static RPawnPlayer? PlayerPawn(int i)
    {
        var players = Game.GetEngine().GamePlayers;
        return i >= 0 && i < players.Count ? players[i]?.Actor?.Pawn as RPawnPlayer : null;
    }

    static int PlayerCount() => Game.GetEngine().GamePlayers.Count;

    static int PawnIndex(Pawn pawn)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor?.Pawn is { } own && own.Ptr == pawn.Ptr)
            {
                return i;
            }
        }
        return -1;
    }

    static int ControllerIndex(Controller controller)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } actor && actor.Ptr == controller.Ptr)
            {
                return i;
            }
        }
        return -1;
    }

    static string PlayerName(int i) => i >= 0 ? $"P{i + 1}" : "a character that is not a local player";

    static string Armour(RPawnPlayer pawn, int t)
    {
        var levels = pawn.CurrentArmourLevels;
        var maxima = pawn.CurrentArmourMaxima;
        if (t >= levels.Count || t >= maxima.Count)
        {
            return "none";
        }
        return levels[t] == -1 || maxima[t] == -1 ? "none" : $"{levels[t]}/{maxima[t]}";
    }

    static string Signature(RPawnPlayer pawn) => $"{pawn.Health}/{pawn.MaxHealth}/{Armour(pawn, 0)}/{Armour(pawn, 1)}";

    static string State(RPawnPlayer pawn) =>
        $"health {pawn.Health}/{pawn.MaxHealth}, combat armour {Armour(pawn, 0)}, ballistic armour {Armour(pawn, 1)}";

    // Version 6: every player's state (the name is from version 1, when there were two)
    static string BothStates()
    {
        var parts = new List<string>();
        for (var i = 0; i < Math.Max(2, PlayerCount()) && i < MaxPlayers; i++)
        {
            var pawn = PlayerPawn(i);
            parts.Add($"{PlayerName(i)} {(pawn is null ? "none" : State(pawn))}");
        }
        return string.Join("; ", parts);
    }

    static void Log(string text)
    {
        if (s_logLines >= MaxLogLines)
        {
            return;
        }
        s_logLines++;
        var time = Game.GetWorldInfo()?.TimeSeconds ?? 0f;
        Debug.Log($"AO_Health: t={time:0.0} {text}{(s_logLines == MaxLogLines ? " (log limit reached; no more AO_Health lines)" : "")}");
    }

    static void LogError(Exception e)
    {
        if (s_errorLogged)
        {
            return;
        }
        s_errorLogged = true;
        Debug.Log($"AO_Health: error (only the first is logged): {e}");
    }
}
