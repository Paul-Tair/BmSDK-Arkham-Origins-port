using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - boss fights belong to player 1 (version 1, written for Origins, for 2.0).
//
// The problems (story play-through with 2.0 test builds):
//   - Copperhead: once her copies were beaten she did not vanish and come back with new copies.
//   - Deathstroke: when both players hit him a lot he went down early, on the floor with health left on his bar,
//     and the fight could not go on.
//
// What the game's fight scripts do (read from the game's own compiled script: BmGame.upk, and the level packages
// SteelMill_S2_Ch4 for Copperhead and CargoShip_S1_Ch2b for Deathstroke). Every boss is written for one Batman:
//   - a boss registers itself with player 1 only: WorldInfo.Game.GetPC().SetCurrentBoss(self) (Copperhead, Bane),
//     BatmanRPC.SetCurrentBoss(self) (Deathstroke), giving RPlayerController.CurrentBossPawn on player 1's controller;
//     its moves use GetPlayerPawn() / GetPC() - player 1 - as "Batman";
//   - Copperhead's vanish (MCombatMove_CopperheadBossSpecialAttack) poisons her target, GetTargetPawn() =
//     RBMPawnAI.TargetPlayer, and her level script then works with that player and with "Batman". In co-op this
//     mod's "nearest player" rule (AO_P2World) gave bosses whichever player was nearer, so in the log she was often
//     targeting player 2;
//   - Deathstroke's beatdown (MBMBehaviour_DeathStroke.SpawnSpecialAttack): when he is beaten down, player 1's
//     movement is frozen (BatmanPC.IgnoreMoveInput(true)), every hit from either player counts, and when his health
//     reaches the threshold the finishing move is started for player 1 (Batman.Spawn(MCombatMove_BatmanDSFinalBeatdown))
//     - also when player 2 did the beating. With player 1 frozen elsewhere the finisher cannot land, and Deathstroke
//     stays on the floor with health left.
//
// What this does, while two or more players are in a map and player 1 has a current boss:
//   1. The boss targets player 1: its RBMPawnAI.TargetPlayer is set to player 1's character every frame if it is
//      anything else (unless the game set an override target), and AO_P2World's "nearest player" rule and sight help
//      leave it alone (they read BossPawn below).
//   2. Player 2's strikes skip the boss: during player 2's RPlayerControllerCombat.TryStrike, the boss's
//      CannotBeTargettedByPlayer is set to player 2's controller - the game's own "this player cannot pick this
//      enemy" field, which makes RPawnCombat.GetTargetPriority answer -1 for him - and cleared again as soon as
//      TryStrike returns (left set, RPawnVillain.DamagedBy would cancel everyone's damage). Player 2 still fights the
//      boss's henchmen and Copperhead's copies; the boss's scripted moments (vanish, beatdown, finisher) stay with
//      player 1 as the game expects.
// Bosses that never register (no CurrentBossPawn) are not affected. With one player nothing changes.
[Script]
public class AO_Bosses : Script
{
    const int MaxLogLines = 60;

    /// <summary>Player 1's current boss in this map (zero if none); read by AO_P2World.</summary>
    public static IntPtr BossPawn;

    static int s_logLines;
    static int s_errors;
    static long s_retargets;
    static long s_strikesSkipped;
    static IntPtr s_loggedBoss;

    public override void Main()
    {
        Debug.Log("AO_Bosses v1: loaded (with two players a boss fight belongs to player 1: the boss targets player 1, and player 2's strikes skip the boss)");
    }

    public static bool IsBoss(IntPtr pawn) => pawn != IntPtr.Zero && pawn == BossPawn;

    public override void OnTick()
    {
        try
        {
            Tick();
        }
        catch (Exception e)
        {
            BossPawn = IntPtr.Zero;
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_Bosses: error: {e.Message}");
            }
        }
    }

    static void Tick()
    {
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 2 || Game.GetGameInfo().IsFrontend() || players[0]?.Actor is not RPlayerController c1)
        {
            BossPawn = IntPtr.Zero;
            return;
        }

        var boss = c1.CurrentBossPawn;
        BossPawn = boss?.Ptr ?? IntPtr.Zero;
        if (BossPawn != s_loggedBoss)
        {
            s_loggedBoss = BossPawn;
            Log(boss is null
                ? $"player 1 has no current boss now ({s_retargets} boss retargets so far; player 2 struck {s_strikesSkipped} times with the boss excluded)"
                : $"player 1's current boss: {boss.Name} ({boss.Class?.Name}); the boss targets player 1, player 2's strikes skip it");
        }

        if (boss is RBMPawnAI ai && ai.Health > 0 && c1.Pawn is RPawnCombat p1 && p1.Health > 0 && ai.OverrideTargetPawn is null)
        {
            var target = ai.TargetPlayer;
            if (target is null || target.Ptr != p1.Ptr)
            {
                ai.TargetPlayer = p1;
                s_retargets++;
                if (s_retargets <= 10 || s_retargets % 100 == 0)
                {
                    Log($"{boss.Name} was targeting {(target is null ? "nobody" : Who(players, target.Ptr))}; set to player 1 ({s_retargets} so far)");
                }
            }
        }
    }

    [Redirect(typeof(RPlayerControllerCombat), nameof(RPlayerControllerCombat.TryStrike))]
    public static bool TryStrikeRedirect(RPlayerControllerCombat self, float TimeInitiatedByPlayer)
    {
        RPawnCombat? boss = null;
        try
        {
            if (BossPawn != IntPtr.Zero && IsExtraPlayer(self))
            {
                var players = Game.GetEngine().GamePlayers;
                if (players[0]?.Actor is RPlayerController c1 && c1.CurrentBossPawn is { } b && b.Ptr == BossPawn
                    && b.CannotBeTargettedByPlayer is null)
                {
                    boss = b;
                    b.CannotBeTargettedByPlayer = self;
                }
            }
        }
        catch (Exception e)
        {
            boss = null;
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_Bosses: error: {e.Message}");
            }
        }

        if (boss is null)
        {
            return self.TryStrike(TimeInitiatedByPlayer);
        }
        try
        {
            s_strikesSkipped++;
            return self.TryStrike(TimeInitiatedByPlayer);
        }
        finally
        {
            boss.CannotBeTargettedByPlayer = null;
        }
    }

    static bool IsExtraPlayer(PlayerController pc)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 1; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } other && other.Ptr == pc.Ptr)
            {
                return true;
            }
        }
        return false;
    }

    static string Who(TArray<LocalPlayer> players, IntPtr pawn)
    {
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor?.Pawn is { } p && p.Ptr == pawn)
            {
                return $"player {i + 1}";
            }
        }
        return "someone else";
    }

    static void Log(string text)
    {
        if (s_logLines >= MaxLogLines)
        {
            return;
        }
        s_logLines++;
        Debug.Log($"AO_Bosses: {text}");
    }
}
