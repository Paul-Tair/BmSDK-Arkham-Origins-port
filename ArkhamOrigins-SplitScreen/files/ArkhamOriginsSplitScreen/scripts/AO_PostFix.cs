using BmSDK;
using BmSDK.Engine;

// Arkham Origins split-screen project - the blurred "ghost" on player 2's half (version 6, written for Origins).
//
// The problem: with two players, player 2's half showed a large, blurred, misaligned copy of player 2's own
// picture (also at the main menu). It comes from the game's main effect pass ("UberEffect", class RockOn),
// which does depth of field, bloom, motion blur and colour grading: its blur lands in the wrong place on the
// second half of the screen. The Arkham City mod met the same engine bug and fixed it inside the game's blur
// code; in Origins those functions were found (bloom blur 0x9E36B0 / 0x9E3280, depth of field 0x9E3730) but
// their arguments changed, so that route was not taken.
//
// Tests (22-23 December): bloom/depth-of-field values in the map's settings never reached the players (v1);
// light shafts (v2) and fog (v3) were not the cause. v4 tried four variants: hiding player 2's main effect
// pass, or keeping it with its own depth of field and bloom at 0 (variant 3), both removed the ghost; with
// variant 3 the two halves looked the same (user's screenshots). Hiding player 1's pass broke player 2's half.
//
// What it does, while two or more players are present (F10 = on/off, on at start): in the main effect pass of
// every player (up to version 5: every player after player 1), the pass stops taking its values from the map
// (bUseWorldSettings = false) and its own depth of field, bloom and motion blur are set to 0. The values are
// remembered and put back when player 2 leaves or after F10. Only effects in the players' current chains are
// touched; nothing is saved to any file.
//
// Known limit: with two players, the halves no longer follow the map's own colour changes for that pass, and have
// no depth of field, bloom or motion blur.
//
// Version 6 (for 2.0; the user wants both halves to look the same): while two or more players are present, player
// 1's main effect pass gets the same change (own values, depth of field, bloom and motion blur at 0), so both
// halves look alike. This is not the v4 variant that broke player 2's half: that one hid player 1's pass
// (bShowInGame = false); here the pass stays on. With one player, player 1's values are put back as before, so solo
// play looks as in the normal game.
[Script]
public class AO_PostFix : Script
{
    sealed class Original
    {
        public bool UseWorld;
        public float Bloom, Near, Far, Min, Motion;
    }

    static bool s_fixOn = true;
    static bool s_applied;
    static bool s_reported;
    static int s_errors;
    static IntPtr s_world;

    static readonly Dictionary<IntPtr, bool> s_isMain = new();
    static readonly Dictionary<IntPtr, Original> s_original = new();

    public override void Main()
    {
        Debug.Log("AO_PostFix v6: loaded (with two players: every player's main effect pass without depth of field, bloom and motion blur - on player 2's half these drew a misplaced blurred copy, and player 1's half is made to match; F10 = on/off, on at start)");
    }

    public override void OnKeyDown(Keys key)
    {
        if (key == Keys.F10)
        {
            s_fixOn = !s_fixOn;
            Debug.Log($"AO_PostFix: F10: fix {(s_fixOn ? "ON" : "OFF (the game's own effects)")}");
        }
    }

    public override void OnTick()
    {
        try
        {
            Tick();
        }
        catch (Exception e)
        {
            if (s_errors++ < 10)
            {
                Debug.Log($"AO_PostFix: error: {e.Message}");
            }
        }
    }

    static void Tick()
    {
        IntPtr worldPtr;
        try
        {
            worldPtr = Game.GetWorldInfo().Ptr;
        }
        catch (Exception)
        {
            return; // no map yet (loading)
        }
        if (worldPtr != s_world)
        {
            s_world = worldPtr;
            s_isMain.Clear();
            s_reported = false;
        }

        var players = Game.GetEngine().GamePlayers;
        var active = s_fixOn && players.Count >= 2;

        if (!active)
        {
            if (s_original.Count > 0)
            {
                var restored = Restore(players);
                Debug.Log($"AO_PostFix: {(players.Count >= 2 ? "F10" : "one player")}: main effect pass back to the game's own values ({restored} effect(s))");
            }
            s_applied = false;
            return;
        }

        if (!s_reported)
        {
            s_reported = true;
            Report(players);
        }
        var changed = Apply(players);
        if (!s_applied)
        {
            s_applied = true;
            Debug.Log($"AO_PostFix: two players: both players' main effect passes without depth of field, bloom and motion blur ({changed} effect(s))");
        }
    }

    static bool IsMain(PostProcessEffect effect)
    {
        if (s_isMain.TryGetValue(effect.Ptr, out var known))
        {
            return known;
        }
        var className = effect.Class is { } cls ? cls.Name.ToString() : "";
        var main = className == "RockOn" || effect.EffectName.ToString() == "UberEffect";
        s_isMain[effect.Ptr] = main;
        return main;
    }

    // Every player (version 6: player 1 too): the main effect pass on its own values, with depth of field, bloom
    // and motion blur at 0
    static int Apply(TArray<LocalPlayer> players)
    {
        var count = 0;
        for (var i = 0; i < players.Count; i++)
        {
            var effects = players[i]?.PlayerPostProcess?.Effects;
            if (effects is null)
            {
                continue;
            }
            for (var e = 0; e < effects.Count; e++)
            {
                var effect = effects[e];
                if (effect is null || !IsMain(effect) || effect is not DOFBloomMotionBlurEffect d)
                {
                    continue;
                }
                if (!s_original.ContainsKey(effect.Ptr))
                {
                    s_original[effect.Ptr] = new Original
                    {
                        UseWorld = effect.bUseWorldSettings,
                        Bloom = d.BloomScale,
                        Near = d.MaxNearBlurAmount,
                        Far = d.MaxFarBlurAmount,
                        Min = d.MinBlurAmount,
                        Motion = d.MotionBlurAmount,
                    };
                }
                count++;
                if (effect.bUseWorldSettings) effect.bUseWorldSettings = false;
                if (d.BloomScale != 0f) d.BloomScale = 0f;
                if (d.MaxNearBlurAmount != 0f) d.MaxNearBlurAmount = 0f;
                if (d.MaxFarBlurAmount != 0f) d.MaxFarBlurAmount = 0f;
                if (d.MinBlurAmount != 0f) d.MinBlurAmount = 0f;
                if (d.MotionBlurAmount != 0f) d.MotionBlurAmount = 0f;
            }
        }
        return count;
    }

    // Puts back the remembered values, for effects still in a player's chain
    static int Restore(TArray<LocalPlayer> players)
    {
        var count = 0;
        for (var i = 0; i < players.Count; i++)
        {
            var effects = players[i]?.PlayerPostProcess?.Effects;
            if (effects is null)
            {
                continue;
            }
            for (var e = 0; e < effects.Count; e++)
            {
                var effect = effects[e];
                if (effect is null || !s_original.TryGetValue(effect.Ptr, out var o) || effect is not DOFBloomMotionBlurEffect d)
                {
                    continue;
                }
                effect.bUseWorldSettings = o.UseWorld;
                d.BloomScale = o.Bloom;
                d.MaxNearBlurAmount = o.Near;
                d.MaxFarBlurAmount = o.Far;
                d.MinBlurAmount = o.Min;
                d.MotionBlurAmount = o.Motion;
                count++;
            }
        }
        s_original.Clear();
        return count;
    }

    static void Report(TArray<LocalPlayer> players)
    {
        for (var i = 0; i < players.Count; i++)
        {
            var effects = players[i]?.PlayerPostProcess?.Effects;
            if (effects is null)
            {
                Debug.Log($"AO_PostFix: report: player {i + 1}: no post-process chain");
                continue;
            }
            var found = false;
            for (var e = 0; e < effects.Count; e++)
            {
                var effect = effects[e];
                if (effect is null || !IsMain(effect))
                {
                    continue;
                }
                found = true;
                var values = effect is DOFBloomMotionBlurEffect d
                    ? $"bloom {d.BloomScale:0.##}, depth of field near {d.MaxNearBlurAmount:0.##} far {d.MaxFarBlurAmount:0.##} min {d.MinBlurAmount:0.##}, motion blur {d.MotionBlurAmount:0.##}"
                    : "no blur values";
                Debug.Log($"AO_PostFix: report: player {i + 1}: main effect pass '{effect.EffectName}' at 0x{(long)effect.Ptr:X}: uses the map's settings {effect.bUseWorldSettings}; own values: {values}");
            }
            if (!found)
            {
                Debug.Log($"AO_PostFix: report: player {i + 1}: no main effect pass in the chain");
            }
        }
    }
}
