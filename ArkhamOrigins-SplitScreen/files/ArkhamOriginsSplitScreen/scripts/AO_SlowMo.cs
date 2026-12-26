using BmSDK;
using BmSDK.BmGame;

// Arkham Origins split-screen project - no slow motion with two players (version 1, written for Origins, for 2.0).
//
// Why: in combat the game slows everything down for a moment (last hit of a fight, counters, takedowns, aerial
// attacks, the batclaw slam, line-launcher and zip-line kills, a player's death, and more). With two players this
// slows both halves of the screen for one player's move, which gets in the way (user, after 1.0).
//
// How the game does it (read from its compiled script, BmGame.upk): every one of those moves goes through
// RGameInfoBase.SetGameSpeed(T) - directly, through GameInfo.SetGameSpeedWithSFX(T), or through
// ChangeGameSpeedOverTime, whose fade calls SetGameSpeed every frame. SetGameSpeed sets GameSpeed and
// WorldInfo.TimeDilation. No other script code writes TimeDilation. The Arkham City mod blocks the same function
// (its RemoveSlowMo script) for the same reason.
//
// What this does, while two or more players are present (F11 = on/off, on at start): every SetGameSpeed request is
// passed to the game as normal speed (1). The game's own code still runs, so its timers, sounds and camera moves
// are unchanged; only the speed stays normal. With one player nothing changes. Not touched: the debug speed
// (SetDebugGameSpeed) and pausing.
[Script]
public class AO_SlowMo : Script
{
    const int MaxLogLines = 40;
    const long NewEpisodeMs = 1000;

    static bool s_on = true;
    static volatile bool s_resetRequest;
    static long s_kept;
    static long s_lastKept;
    static int s_logLines;
    static int s_errors;

    public override void Main()
    {
        Debug.Log("AO_SlowMo v1: loaded (with two players the game keeps normal speed: no slow motion; F11 = on/off, on at start)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.F11)
        {
            s_on = !s_on;
            s_resetRequest = s_on;
            Debug.Log($"AO_SlowMo: F11: {(s_on ? "ON (normal speed with two players)" : "OFF (the game's own slow motion)")}");
        }
    }

    public override void OnTick()
    {
        if (!s_resetRequest)
        {
            return;
        }
        s_resetRequest = false;
        try
        {
            // Turned back on: if the game was slowed when F11 was pressed, back to normal speed now
            if (Game.GetEngine().GamePlayers.Count >= 2 && Game.GetGameInfo() is { } gi && gi.GameSpeed != 1f)
            {
                gi.SetGameSpeed(1f);
            }
        }
        catch (Exception e)
        {
            if (s_errors < 5)
            {
                s_errors++;
                Debug.Log($"AO_SlowMo: error: {e.Message}");
            }
        }
    }

    [Redirect(typeof(RGameInfoBase), nameof(RGameInfoBase.SetGameSpeed))]
    public static void SetGameSpeedRedirect(RGameInfoBase self, float T)
    {
        if (s_on && T != 1f && Game.GetEngine().GamePlayers.Count >= 2)
        {
            var now = Environment.TickCount64;
            s_kept++;
            if (now - s_lastKept > NewEpisodeMs && s_logLines < MaxLogLines)
            {
                s_logLines++;
                Debug.Log($"AO_SlowMo: the game asked for speed x{T:0.###}; kept at normal speed (two players; {s_kept} request(s) so far)");
            }
            s_lastKept = now;
            T = 1f;
        }
        self.SetGameSpeed(T);
    }
}
