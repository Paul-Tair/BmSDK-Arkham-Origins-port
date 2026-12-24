using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// BmSDK-AO example script: proves that BmSDK runs inside Arkham Origins and can read game state.
// Changes nothing in the game. Put it in SinglePlayer\BMGame\Scripts to try it.
// Output goes to SinglePlayer\Binaries\Win32\BmSDK.log.
//   J = write a status line for every local player (works at the menu and in game)
[Script]
public class AO_Hello : Script
{
    public override void Main()
    {
        Debug.Log("AO_Hello: Main() ran - BmSDK is running inside Arkham Origins");
    }

    public override void OnEnterMenu()
    {
        Debug.Log("AO_Hello: main menu reached");
    }

    public override void OnEnterGame()
    {
        Debug.Log("AO_Hello: entered gameplay");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key != Keys.J)
        {
            return;
        }

        var engine = Game.GetEngine();
        var viewport = Game.GetGameViewportClient();
        Debug.Log(
            $"AO_Hello: frontend={Game.GetGameInfo().IsFrontend()} players={engine.GamePlayers.Count} "
                + $"split active={viewport.ActiveSplitscreenType} desired={viewport.DesiredSplitscreenType}"
        );

        for (var i = 0; i < engine.GamePlayers.Count; i++)
        {
            var localPlayer = engine.GamePlayers[i];
            var controller = localPlayer.Actor as RPlayerController;
            var pawn = controller?.CombatPawn;
            var pawnText = pawn is null ? "no pawn" : $"{pawn.GetPathName()} at {pawn.Location}";
            Debug.Log(
                $"AO_Hello: P{i + 1} pad={localPlayer.ControllerId} origin={localPlayer.Origin} "
                    + $"size={localPlayer.Size} controller={(controller is null ? "none" : controller.GetPathName())} {pawnText}"
            );
        }
    }
}
