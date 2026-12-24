using System.Numerics;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;
using ESplitScreenType = BmSDK.Engine.GameViewportClient.ESplitScreenType;

// Arkham Origins split-screen project - two-player test, version 2 (written for Origins).
//   At the MAIN MENU:  G = add a player for the next controller
//   Anywhere:          O = remove the last added player (inside a map this is an experiment)
//   Anywhere:          J (from AO_Hello) = status of every player
// With two players the screen is split top/bottom. Each half keeps the game's 16:9 shape with black
// bars at the sides: the game draws every view at the window's shape, so a wide half looked stretched.
// Version 2 also logs each step of "quit to main menu", to find where that crashed.
// Version 3 removed player 2 before a Challenge map exits; that crashed inside RemovePlayer, so
// version 4 leaves the exit as the game does it and only logs it (the host's crash logger now records
// where the crash happens).
[Script]
public class AO_SplitTest : Script
{
    const float ViewAspect = 16f / 9f;

    static bool s_loggedLayout;

    public override void Main()
    {
        // The game normally allows a single local player
        Game.GetGameInfo().MaxPlayers = 4;
        RGameInfo.DefaultObject.MaxPlayers = 4;
        Debug.Log("AO_SplitTest v4: loaded (G = add player at the main menu, O = remove player)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.G)
        {
            AddPlayer();
        }
        else if (key == Keys.O)
        {
            RemoveLastPlayer();
        }
    }

    static void AddPlayer()
    {
        if (!Game.GetGameInfo().IsFrontend())
        {
            Debug.Log("AO_SplitTest: add players from the main menu only");
            return;
        }

        var engine = Game.GetEngine();
        var error = new FString();
        var controllerId = engine.GamePlayers.Count;
        var newPlayer = Game.GetGameViewportClient().CreatePlayer(controllerId, out error, true);
        s_loggedLayout = false;
        Debug.Log(
            $"AO_SplitTest: CreatePlayer(pad {controllerId}) -> {(newPlayer is null ? "null" : "ok")}, "
                + $"error='{error}', players now {engine.GamePlayers.Count}"
        );
    }

    static void RemoveLastPlayer()
    {
        var engine = Game.GetEngine();
        if (engine.GamePlayers.Count < 2)
        {
            Debug.Log("AO_SplitTest: no extra player to remove");
            return;
        }

        var where = Game.GetGameInfo().IsFrontend() ? "at the main menu" : "inside a map (experiment)";
        RemovePlayersDownTo(engine.GamePlayers.Count - 1, where);
    }

    // Removes the most recently added players until `count` are left (never player 1)
    static void RemovePlayersDownTo(int count, string why)
    {
        var engine = Game.GetEngine();
        var viewport = Game.GetGameViewportClient();
        count = Math.Max(count, 1);
        while (engine.GamePlayers.Count > count)
        {
            var number = engine.GamePlayers.Count;
            Debug.Log($"AO_SplitTest: removing player {number} ({why})...");
            var removed = viewport.RemovePlayer(engine.GamePlayers[number - 1]);
            Debug.Log($"AO_SplitTest: RemovePlayer -> {removed}, players now {engine.GamePlayers.Count}");
            if (!removed || engine.GamePlayers.Count >= number)
            {
                break;
            }
        }
        s_loggedLayout = false;
    }

    // Choose the split layout from the number of local players (the game would otherwise keep one view)
    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.UpdateActiveSplitscreenType))]
    public static void UpdateActiveSplitscreenTypeRedirect(GameViewportClient self)
    {
        var players = Game.GetEngine().GamePlayers.Count;
        self.ActiveSplitscreenType = players >= 2 ? ESplitScreenType.eSST_2P_HORIZONTAL : ESplitScreenType.eSST_NONE;
    }

    // After the game places the two views (full width, half height each), narrow them to 16:9 and centre them
    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.LayoutPlayers))]
    public static void LayoutPlayersRedirect(GameViewportClient self)
    {
        self.LayoutPlayers();

        var players = Game.GetEngine().GamePlayers;
        if (players.Count != 2)
        {
            return;
        }

        self.GetViewportSize(out var screen);
        if (!(screen.X > 0f && screen.Y > 0f))
        {
            return;
        }

        // Width (as a fraction of the screen) that gives a half-height view the 16:9 shape
        var width = Math.Clamp(ViewAspect * 0.5f * screen.Y / screen.X, 0.1f, 1f);
        for (var i = 0; i < 2; i++)
        {
            players[i].Size = new Vector2(width, 0.5f);
            players[i].Origin = new Vector2((1f - width) / 2f, i * 0.5f);
        }

        if (!s_loggedLayout)
        {
            s_loggedLayout = true;
            Debug.Log(
                $"AO_SplitTest: layout for a {screen.X:0}x{screen.Y:0} screen: two views of "
                    + $"{screen.X * width:0}x{screen.Y * 0.5f:0}, centred"
            );
        }
    }

    // --- Log lines around "quit to main menu" (each calls the game's own function unchanged) ---

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.FE_PauseExitToFrontend))]
    public static void PauseExitRedirect(RPlayerController self)
    {
        Debug.Log($"AO_SplitTest: [quit] pause menu: exit to main menu chosen, players {Game.GetEngine().GamePlayers.Count}");
        self.FE_PauseExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] pause-menu exit handled");
    }

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.Game_PauseExitToFrontend))]
    public static void GamePauseExitRedirect(RGameInfo self)
    {
        Debug.Log($"AO_SplitTest: [quit] game info: pause exit starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_PauseExitToFrontend();
        Debug.Log($"AO_SplitTest: [quit] game info: pause exit done, players {Game.GetEngine().GamePlayers.Count}");
    }

    [Redirect(typeof(RGIChallenge), nameof(RGIChallenge.Game_PauseExitToFrontend))]
    public static void ChallengePauseExitRedirect(RGIChallenge self)
    {
        Debug.Log($"AO_SplitTest: [quit] challenge: pause exit starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_PauseExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] challenge: pause exit done");
    }

    [Redirect(typeof(RGIChallenge), nameof(RGIChallenge.Game_ExitToFrontend))]
    public static void ChallengeExitRedirect(RGIChallenge self)
    {
        Debug.Log($"AO_SplitTest: [quit] challenge: exit to main menu starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_ExitToFrontend();
        Debug.Log("AO_SplitTest: [quit] challenge: exit to main menu done");
    }

    [Redirect(typeof(RGameInfo), nameof(RGameInfo.Game_ExitToFrontend))]
    public static void GameExitRedirect(RGameInfo self)
    {
        Debug.Log($"AO_SplitTest: [quit] game info: exit to main menu starting, players {Game.GetEngine().GamePlayers.Count}");
        self.Game_ExitToFrontend();
        Debug.Log($"AO_SplitTest: [quit] game info: exit to main menu done, players {Game.GetEngine().GamePlayers.Count}");
    }

    [Redirect(typeof(GameViewportClient), nameof(GameViewportClient.GameSessionEnded))]
    public static void GameSessionEndedRedirect(GameViewportClient self)
    {
        Debug.Log($"AO_SplitTest: [quit] game session ending, players {Game.GetEngine().GamePlayers.Count}");
        self.GameSessionEnded();
        Debug.Log("AO_SplitTest: [quit] game session ended");
    }
}
