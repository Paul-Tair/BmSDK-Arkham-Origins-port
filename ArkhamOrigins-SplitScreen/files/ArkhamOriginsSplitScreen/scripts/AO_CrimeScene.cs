using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - the crime-scene scanner with two players (version 2, written for Origins,
// for 2.0).
//
// The problem (story play-through after 1.0): at a crime scene, player 1 switched to detective mode to scan it and
// the scanner never appeared. The Arkham City mod had the same bug and fixed it in its SplitScreenInvestigation
// script by rewriting RPlayerController.StartInvestigateMovie without the game's split-screen check.
//
// Origins has the same function and the same check (read from the game's own compiled script, BmGame.upk):
// RForensicsDevice.StartupScan (scan mode starting at a crime scene) and RForensicsDevice.ChangeFilterSettings
// (detective mode switched on) call RPlayerController.StartInvestigateMovie, which, after the case of a forensics
// device with its own HUD, says "if (IsSplitscreenPlayer()) return".
// Engine.PlayerController.IsSplitscreenPlayer() is true for every local player as soon as the game has two, so the
// detective-mode screen (RHudExtensionInvestigate) was never made for anyone - and the crime-scene scanner is
// opened from that screen (RHudExtensionInvestigate.SetScannerVisible makes the RHudExtensionScanner), so it never
// appeared either. Turning detective mode off closes the screen as usual (StopInvestigateMovie has no such check).
//
// What this does: the game's own StartInvestigateMovie runs first, unchanged. Then, only with two or more local
// players, and only in the case where the game stops at that check (the player is a local player, and there is no
// forensics device with its own HUD - that case is handled before the check), it does the steps the game skipped,
// in the game's order:
//   - if the player's HUD has no detective-mode screen: make one (RHudExtensionInvestigate), Init(player, "", ""), then
//     the HUD's SetInvestigateModeAuto();
//   - the forensics device's SetInvestigateMovieInfo();
//   - the challenge HUD and the pause menu lose focus (SetFocus(false, false));
//   - UpdateCrimeSceneInfo().
// With one player the game's function does all of this itself and nothing is added. F1 = on/off (on at start).
//
// Version 2 (test 2 of 2.0: version 1's scanner worked for player 1, but when player 2 had detective mode on inside
// the crime scene, player 2's camera did what player 1's did during the scan and reconstruction): a crime-scene
// volume (RCrimeSceneBase) puts every player who walks in "in the crime scene" (SetIsInCrimeScene: bIsInCrimeScene,
// mCurrentCrimeSceneVolume), and with detective mode on that switches on his scan mode
// (RPlayerController.SetScanModeActive), which starts the VOLUME's one case-file move, mCaseFileMove, for him
// (mCurrentCrimeSceneVolume.mCaseFileMove.TriggerSpecialMove(self, ...)). With two players in, both used that single
// move and its camera. Now, with two or more players, only player 1 is put in a crime scene: SetIsInCrimeScene(PC,
// true) for any other player is skipped (leaving one is always passed on). Player 2 can stand in the crime scene with
// detective mode on as anywhere else; scanning and reconstruction are player 1's. F1 switches this off too.
[Script]
public class AO_CrimeScene : Script
{
    const int MaxLogLines = 40;

    static bool s_on = true;
    static int s_logLines;
    static int s_errors;
    static readonly HashSet<IntPtr> s_keptOut = new();

    public override void Main()
    {
        Debug.Log("AO_CrimeScene v2: loaded (detective-mode screen and crime-scene scanner with two players; only player 1 is put in a crime scene, so only his camera does the scanning; F1 = on/off, on at start)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.F1)
        {
            s_on = !s_on;
            Debug.Log($"AO_CrimeScene: F1: {(s_on ? "ON" : "OFF (the game's own behaviour: no detective-mode screen with two players)")}");
        }
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.StartInvestigateMovie))]
    public static void StartInvestigateMovieRedirect(RPlayerController self)
    {
        self.StartInvestigateMovie();
        try
        {
            DoSkippedSteps(self);
        }
        catch (Exception e)
        {
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_CrimeScene: error: {e}");
            }
        }
    }

    // Version 2: with two or more players, only player 1 is put in a crime scene
    [Redirect(typeof(RCrimeSceneBase), nameof(RCrimeSceneBase.SetIsInCrimeScene))]
    public static void SetIsInCrimeSceneRedirect(RCrimeSceneBase self, RPlayerController PC, bool isInside)
    {
        try
        {
            if (s_on && isInside && PC is not null && IsExtraPlayer(PC, out var number))
            {
                if (s_keptOut.Add(self.Ptr) && s_logLines < MaxLogLines)
                {
                    s_logLines++;
                    Debug.Log($"AO_CrimeScene: player {number} walked into crime scene {self.Name} (case file: {self.mIsCaseFile}); not put in it - scanning is player 1's");
                }
                return;
            }
        }
        catch (Exception e)
        {
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_CrimeScene: error: {e}");
            }
        }
        self.SetIsInCrimeScene(PC, isInside);
    }

    // True for a local player other than player 1, with two or more players (number = his place, 2 and up)
    static bool IsExtraPlayer(RPlayerController pc, out int number)
    {
        number = 0;
        var players = Game.GetEngine().GamePlayers;
        if (players.Count < 2 || players[0]?.Actor is not { } p1 || p1.Ptr == pc.Ptr)
        {
            return false;
        }
        for (var i = 1; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } other && other.Ptr == pc.Ptr)
            {
                number = i + 1;
                return true;
            }
        }
        return false;
    }

    static void DoSkippedSteps(RPlayerController self)
    {
        var players = Game.GetEngine().GamePlayers;
        if (!s_on || players.Count < 2 || self.Player is not LocalPlayer)
        {
            return; // the game's split-screen check was false: it did everything itself
        }

        var device = self.CurrentForensicsDevice;
        if (device is not null && device.bDisableForensicHUDMovie)
        {
            return; // handled by the game before its split-screen check
        }

        var hud = self.HudMovieNew;
        if (hud is null)
        {
            Log(self, players, "no HUD, nothing done");
            return;
        }

        var made = false;
        if (hud.InvestigateMovie is null)
        {
            var movie = GameObject.ConstructObject<RHudExtensionInvestigate>(self);
            hud.InvestigateMovie = movie;
            if (movie is not null)
            {
                using var extensionName = new FString("");
                using var extensionPath = new FString("");
                movie.Init(self, extensionName, extensionPath);
            }
            hud.SetInvestigateModeAuto();
            made = movie is not null;
        }

        device?.SetInvestigateMovieInfo();
        self.HudMovieChallenge?.SetFocus(false, false);
        self.PauseMenuMovie?.SetFocus(false, false);
        self.UpdateCrimeSceneInfo();

        Log(self, players, made ? "made and shown (the game skips this with two players)" : "already there, updated");
    }

    static void Log(RPlayerController self, TArray<LocalPlayer> players, string what)
    {
        if (s_logLines >= MaxLogLines)
        {
            return;
        }
        s_logLines++;
        var number = 0;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } pc && pc.Ptr == self.Ptr)
            {
                number = i + 1;
            }
        }
        var who = number > 0 ? $"player {number}" : "a player";
        Debug.Log($"AO_CrimeScene: detective-mode screen asked for by {who} (in a crime scene: {self.bIsInCrimeScene}): {what}");
    }
}
