using System.Numerics;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;
using BmSDK.GFxUI;

// Arkham Origins split-screen project - HUD step 1 (written for Origins).
// 1. With two players, keeps each player's HUD movies (main HUD, challenge timer, score) inside that
//    player's half of the screen. The game draws player 1's HUD over the whole screen, which put its
//    grapple and target icons in the wrong place.
// 2. About 8 seconds after a map starts, and whenever K is pressed, writes a description of each
//    player's HUD to BmSDK.log. Player 2 has no HUD yet; this tells us exactly which parts player 1's
//    HUD is built from in Origins, so player 2's can be built the same way next.
[Script]
public class AO_HudFix : Script
{
    static bool s_confined;
    static long s_describeAt;

    public override void OnEnterGame()
    {
        s_describeAt = Environment.TickCount64 + 8000;
    }

    public override void OnEnterMenu()
    {
        s_describeAt = 0;
        s_confined = false;
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.K)
        {
            DescribeHuds();
        }
    }

    public override void OnTick()
    {
        if (s_describeAt != 0 && Environment.TickCount64 >= s_describeAt)
        {
            s_describeAt = 0;
            DescribeHuds();
        }

        try
        {
            ConfineHuds();
        }
        catch (Exception e)
        {
            Debug.Log($"AO_HudFix: could not place HUDs: {e.Message}");
        }
    }

    // Gives each player's HUD movies that player's part of the screen (or the whole screen again
    // once only one player is left)
    static void ConfineHuds()
    {
        var players = Game.GetEngine().GamePlayers;
        var split = players.Count >= 2;
        if (!split && !s_confined)
        {
            return;
        }

        Game.GetGameViewportClient().GetViewportSize(out var screen);
        if (!(screen.X > 0f && screen.Y > 0f))
        {
            return;
        }

        for (var i = 0; i < players.Count; i++)
        {
            var localPlayer = players[i];
            if (localPlayer.Actor is not RPlayerController controller)
            {
                continue;
            }

            var origin = split ? localPlayer.Origin * screen : Vector2.Zero;
            var size = split ? localPlayer.Size * screen : screen;
            var x = (int)MathF.Round(origin.X);
            var y = (int)MathF.Round(origin.Y);
            var w = (int)MathF.Round(size.X);
            var h = (int)MathF.Round(size.Y);

            controller.HudMovieNew?.SetViewport(x, y, w, h);
            controller.HudMovieChallenge?.SetViewport(x, y, w, h);
            controller.HudMovieScore?.SetViewport(x, y, w, h);
        }

        s_confined = split;
    }

    static void DescribeHuds()
    {
        var players = Game.GetEngine().GamePlayers;
        Debug.Log($"AO_HudFix: --- HUD description, {players.Count} players ---");
        for (var i = 0; i < players.Count; i++)
        {
            try
            {
                DescribeHud(i, players[i]);
            }
            catch (Exception e)
            {
                Debug.Log($"AO_HudFix: P{i + 1}: could not describe HUD: {e.Message}");
            }
        }
    }

    static void DescribeHud(int index, LocalPlayer localPlayer)
    {
        var p = $"AO_HudFix: P{index + 1}";
        if (localPlayer.Actor is not RPlayerController controller)
        {
            Debug.Log($"{p}: no player controller");
            return;
        }

        var hud = controller.HudMovieNew;
        Debug.Log(
            $"{p}: controller={controller.GetPathName()} HudMovieSide={controller.HudMovieSide} "
                + $"HudMovieNew={Name(hud)} movie={Name(hud?.MovieInfo)}"
        );
        Debug.Log(
            $"{p}: challenge HUD={Name(controller.HudMovieChallenge)} movie={Name(controller.HudMovieChallenge?.MovieInfo)}; "
                + $"score HUD={Name(controller.HudMovieScore)} movie={Name(controller.HudMovieScore?.MovieInfo)}"
        );
        if (hud is null)
        {
            return;
        }

        var acronyms = string.Join(", ", hud.CharacterAcronyms.Select(a => $"'{a}'"));
        Debug.Log($"{p}: commonElementsInitialised={hud.bCommonElementsInitialised} acronyms=[{acronyms}]");
        Debug.Log($"{p}: general: {Extension(hud.GeneralMovie)}");
        foreach (var e in hud.HealthBars)
        {
            Debug.Log($"{p}: health bar: {Extension(e)}");
        }
        foreach (var e in hud.GadgetSelects)
        {
            Debug.Log($"{p}: gadget select: {Extension(e)}");
        }
        foreach (var e in hud.HudTargets)
        {
            Debug.Log($"{p}: targets: {Extension(e)}");
        }
    }

    static string Name(GameObject? obj) => obj is null ? "none" : obj.GetPathName();

    static string Extension(RHudExtension? e) =>
        e is null
            ? "none"
            : $"{e.GetType().Name} name='{e.ExtensionName}' path='{e.ExtensionPath}' side={e.PlayerSideIndex} owner={Name(e.RPC)}";
}
