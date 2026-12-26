using System.Numerics;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - the knockout effect (bats, or the Joker's cards) belongs to the player who
// knocked the enemy out (version 1, for 2.0).
//
// What happened (2.0 test 13, player 4 as the Joker of DarkSheep's Play As The Joker mod): every knocked-out thug
// got the Joker's playing cards instead of the bats, whoever knocked him out.
//
// How the game does it (read in its compiled script, BmGame.upk, and the Joker mod's Playable_Cash2_SF.upk):
//   - a knocked-out enemy reports the knockout (RPawnVillain.Died -> AwardXP -> DelayedAwardXP ->
//     RPlayerController.RegisterGameAction -> MExperienceSystem.RegisterCombatKO), which ends in
//     MExperienceSystem.SpawnXPSequence(XP, the enemy, action, bat multiplier);
//   - SpawnXPSequence asks ONE player's character which effect to use: mPlayerController.CombatPawn
//     .GetXpSequenceClass(...). Batman's own class answers RXPSequence (the bats); the Joker's class
//     (MPawnPlayerJokerChallenge) answers MJkXpSequence (the cards) and its own sound (Play_Joker_XP_Loop);
//   - that one player (mPlayerController) is set by every player controller when it starts
//     (RPlayerController.PostBeginPlay -> MExperienceSystem.SetPlayerController(self)), so it is the LAST player
//     to join: player 4 (the Joker) in that test. So every knockout used the Joker's effect.
//   - the enemy keeps who knocked him out: RPawnVillain.SavedKiller (set in Died from the killer the game passes).
//
// What this does: for the time of each SpawnXPSequence call only, the experience system's player is the player
// who earned it, and then it is put back exactly as it was:
//   1. the enemy's SavedKiller, if it is one of the players' controllers;
//   2. else the enemy's LastHitBy (the last player who hit him without knocking him out), if it is a player's;
//   3. else, when the XP is for a player's own character, that player;
//   4. else the player whose character is nearest to the target (a pick-up, a scripted award) - with one player
//      nothing changes.
// So Batman, Robin, Deathstroke and Bruce Wayne get the effect their own character's class chooses (the bats for
// the classes that use the game's own), and only the Joker's knockouts get the cards. Nothing else about the
// award changes: the XP amount, the bar and the shared XP total are the game's.
[Script]
public class AO_KnockoutFX : Script
{
    const int MaxLogLines = 30;
    static int s_logLines;
    static int s_errors;

    public override void Main()
    {
        Debug.Log("AO_KnockoutFX v1: loaded (each knockout's bats or cards come from the player who knocked the enemy out)");
    }

    [Redirect(typeof(MExperienceSystem), nameof(MExperienceSystem.SpawnXPSequence))]
    public static void SpawnXPSequenceRedirect(MExperienceSystem self, int XPAwarded, Actor XPTarget, RGameInfo.EGameAction Type, float BatMultiplier)
    {
        // The script's own default for a bat multiplier that was not given (defaultparm(0.01))
        var multiplier = BatMultiplier == 0f ? 0.01f : BatMultiplier;
        RPlayerController? earner = null;
        RPlayerController? saved = null;
        var why = "";
        try
        {
            saved = self.mPlayerController;
            earner = Earner(XPTarget, out why);
        }
        catch (Exception e)
        {
            earner = null;
            if (s_errors++ < 5)
            {
                Debug.Log($"AO_KnockoutFX: check failed ({e.Message}); the game's own choice is used");
            }
        }
        if (earner is null || saved is null || earner.Ptr == saved.Ptr)
        {
            self.SpawnXPSequence(XPAwarded, XPTarget, Type, multiplier);
            return;
        }
        try
        {
            self.mPlayerController = earner;
            if (s_logLines < MaxLogLines)
            {
                s_logLines++;
                Debug.Log($"AO_KnockoutFX: {XPAwarded} XP for {Describe(XPTarget)}: effect of {PlayerName(earner)} ({why}; the game would have used {PlayerName(saved)})");
            }
            self.SpawnXPSequence(XPAwarded, XPTarget, Type, multiplier);
        }
        finally
        {
            self.mPlayerController = saved;
        }
    }

    // The player who earned this XP, or null (then the game's own choice stays)
    static RPlayerController? Earner(Actor? target, out string why)
    {
        why = "";
        var players = PlayerControllers();
        if (players.Count < 2)
        {
            return null;
        }
        if (target is RPawnVillain enemy)
        {
            if (Find(players, enemy.SavedKiller) is { } killer)
            {
                why = "knocked him out";
                return killer;
            }
            if (Find(players, enemy.LastHitBy) is { } hitter)
            {
                why = "last hit him";
                return hitter;
            }
        }
        if (target is Pawn pawn && Find(players, pawn.Controller) is { } own)
        {
            why = "his own character";
            return own;
        }
        if (target is null)
        {
            return null;
        }
        RPlayerController? nearest = null;
        var best = float.MaxValue;
        var at = target.Location;
        foreach (var pc in players)
        {
            if (pc.CombatPawn is not { } character)
            {
                continue;
            }
            var d = Vector3.DistanceSquared(character.Location, at);
            if (d < best)
            {
                best = d;
                nearest = pc;
            }
        }
        why = "nearest to it";
        return nearest;
    }

    static List<RPlayerController> PlayerControllers()
    {
        var list = new List<RPlayerController>();
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count && i < 4; i++)
        {
            if (players[i]?.Actor is RPlayerController pc && pc.CombatPawn is not null)
            {
                list.Add(pc);
            }
        }
        return list;
    }

    static RPlayerController? Find(List<RPlayerController> players, Controller? controller)
    {
        if (controller is null)
        {
            return null;
        }
        foreach (var pc in players)
        {
            if (pc.Ptr == controller.Ptr)
            {
                return pc;
            }
        }
        return null;
    }

    static string PlayerName(RPlayerController pc)
    {
        try
        {
            var players = Game.GetEngine().GamePlayers;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i]?.Actor is { } actor && actor.Ptr == pc.Ptr)
                {
                    return $"player {i + 1} ({pc.CombatPawn?.Class?.Name})";
                }
            }
        }
        catch (Exception)
        {
        }
        return "a player";
    }

    static string Describe(Actor? target)
    {
        try
        {
            return target is null ? "nothing" : $"{target.Name} ({target.Class?.Name})";
        }
        catch (Exception)
        {
            return "?";
        }
    }
}
