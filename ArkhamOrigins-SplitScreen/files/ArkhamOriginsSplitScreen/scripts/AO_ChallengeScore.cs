using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - one team score in challenge maps (version 1, for 2.0).
//
// What the user saw (combat challenge maps, two players): the score was shown on player 2's part of the screen
// only, and only one player's moves seemed to count. The user chose one team score: every player's moves add to
// one score, shown to every player, and the medals use that total.
//
// How the game does it (read in its compiled script, BmGame.upk):
//   - every player controller (RPlayerControllerCombat) keeps its own score, CombatScore; a scored move
//     (AddScoreForMove) and every bonus (RSeqAct_CombatChallengeWave: variation, no-hit, endless combo) go
//     through that controller's AddScore(Amount), which adds to its CombatScore and its PlayerReplicationInfo.Score
//     and, if bAutomaticallyDisplayScore is set, shows it on that player's score display (SetScoreOnHud);
//   - the challenge screen (RSeqAct_GFxMovieChallengeHUD) is opened for every player whose IsPrimaryLocalPlayer()
//     is true - every player but player 2, who the game counts as its split-screen second player - and turns that
//     player's automatic score display off; medals and results read the screen owner's own CombatScore;
//   - so each player's moves only ever reached his own score, and the screens showed different scores.
//
// What this does, only in a challenge map (RGameInfo.GameMode = EGM_Challenge) with two or more local players:
//   - points scored by players 2, 3 and 4 are added to player 1's score instead (the game's own AddScore on
//     player 1's controller), so player 1's score is the team score;
//   - after every change, each other player's CombatScore and PlayerReplicationInfo.Score are set to the team
//     score, and his score display is refreshed the way the game does it (SetScoreOnHud, if his automatic display
//     is on). Also checked twice a second, in case the game set a score some other way;
//   - logged: the first 40 scores (who, how much, the team total), and in each challenge map, once at the start and
//     every 30 s, each player's score and score screens (for the next step: where the score is drawn).
// With one player, and in the story, nothing changes. Remove this file to switch it off.
[Script]
public class AO_ChallengeScore : Script
{
    const int LogLimit = 300;
    const int ScoreLogs = 40;
    static int s_logs;
    static int s_scoreLogs;
    static long s_nextCheck;
    static long s_nextReport;
    static IntPtr s_world;
    static int s_errors;

    public override void Main()
    {
        Debug.Log("AO_ChallengeScore v1: loaded (challenge maps with 2+ players: one team score - every player's points go to player 1's score, which every player's score shows)");
    }

    static void Log(string text)
    {
        if (s_logs < LogLimit)
        {
            s_logs++;
            Debug.Log($"AO_ChallengeScore: {text}");
        }
    }

    // Player 1's controller in a challenge map with two or more local players, else null
    static RPlayerControllerCombat? TeamController()
    {
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 2 || Game.GetGameInfo() is not RGameInfo { GameMode: RGameInfo.EGameModes.EGM_Challenge })
        {
            return null;
        }
        return players[0]?.Actor as RPlayerControllerCombat;
    }

    static int PlayerIndex(Controller controller)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } own && own.Ptr == controller.Ptr)
            {
                return i;
            }
        }
        return -1;
    }

    [Redirect(typeof(RPlayerControllerCombat), nameof(RPlayerControllerCombat.AddScore))]
    public static void AddScoreRedirect(RPlayerControllerCombat self, int Amount)
    {
        RPlayerControllerCombat? team = null;
        var index = -1;
        try
        {
            team = TeamController();
            index = team is null ? -1 : PlayerIndex(self);
        }
        catch (Exception e)
        {
            team = null;
            if (s_errors++ < 5)
            {
                Log($"check failed ({e.Message}); the game's own score is used");
            }
        }
        if (team is null || index < 0)
        {
            self.AddScore(Amount);
            return;
        }
        if (index > 0)
        {
            // a point of player 2, 3 or 4: added to player 1's score (that call comes back here for player 1)
            if (Amount > 0 && s_scoreLogs < ScoreLogs)
            {
                s_scoreLogs++;
                Log($"player {index + 1} scored {Amount}: added to the team score (player 1's), {team.CombatScore} before");
            }
            team.AddScore(Amount);
            Mirror(team);
            return;
        }
        self.AddScore(Amount);
        if (Amount > 0 && s_scoreLogs < ScoreLogs)
        {
            s_scoreLogs++;
            Log($"team score +{Amount} = {self.CombatScore}");
        }
        Mirror(self);
    }

    // Every other player's score = the team score, and his display refreshed as the game does it
    static void Mirror(RPlayerControllerCombat team)
    {
        try
        {
            var score = team.CombatScore;
            var players = Game.GetEngine().GamePlayers;
            for (var i = 1; i < players.Count && i < 4; i++)
            {
                if (players[i]?.Actor is not RPlayerControllerCombat other || other.CombatScore == score)
                {
                    continue;
                }
                other.CombatScore = score;
                if (other.PlayerReplicationInfo is { } info)
                {
                    info.Score = score;
                }
                if (other.bAutomaticallyDisplayScore)
                {
                    other.SetScoreOnHud();
                }
            }
        }
        catch (Exception e)
        {
            if (s_errors++ < 5)
            {
                Log($"copying the team score failed: {e.Message}");
            }
        }
    }

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (now < s_nextCheck)
        {
            return;
        }
        s_nextCheck = now + 500;
        try
        {
            if (TeamController() is not { } team)
            {
                s_world = IntPtr.Zero;
                return;
            }
            var world = Game.GetWorldInfo().Ptr;
            if (world != s_world)
            {
                s_world = world;
                s_nextReport = now + 3000; // once the challenge screens are up
            }
            Mirror(team);
            if (now >= s_nextReport)
            {
                s_nextReport = now + 30000;
                Report();
            }
        }
        catch (Exception e)
        {
            if (s_errors++ < 5)
            {
                Log($"update failed: {e.Message}");
            }
        }
    }

    // Logging only: each player's score and score screens
    static void Report()
    {
        var players = Game.GetEngine().GamePlayers;
        var parts = new List<string>();
        for (var i = 0; i < players.Count && i < 4; i++)
        {
            if (players[i]?.Actor is not RPlayerControllerCombat pc)
            {
                parts.Add($"P{i + 1}: no combat controller");
                continue;
            }
            parts.Add($"P{i + 1}: score {pc.CombatScore}, automatic display {pc.bAutomaticallyDisplayScore}, primary {pc.IsPrimaryLocalPlayer()}, HUD side {pc.HudMovieSide}, "
                + $"challenge screen {Movie(pc.HudMovieChallenge)}, score screen {Movie(pc.HudMovieScore)}");
        }
        Log($"challenge map: {string.Join(" | ", parts)}");
    }

    static string Movie(BmSDK.GFxUI.GFxMoviePlayer? movie)
    {
        if (movie is null)
        {
            return "none";
        }
        try
        {
            return $"{movie.Name} (player {movie.LocalPlayerOwnerIndex + 1}'s)";
        }
        catch (Exception)
        {
            return "?";
        }
    }
}
