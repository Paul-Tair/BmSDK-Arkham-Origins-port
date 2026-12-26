using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - interrogations by player 2 (test 34). Replaces
// AO_InterrogationProbe.cs (delete that file: both would redirect the same functions).
//
// Test 33 (AO_InterrogationProbe): player 2 grabbed and intimidated a Riddler informant normally,
// and the interrogation's conversation started (bConversationPlaying). Then player 1's controller went
// into DialogueMode and player 1 was moved next to the thug (2262 -> 100 units), while player 2's
// interrogation never got a line (NewLineStarted) or its end (DialogueFinished) and waited for ever.
// When player 1 interrogated the same thug afterwards, everything ran to the end (DialogueFinished,
// KnockOut, FinishSpecialMove, TryUnlockRiddlerSecrets) and nobody was put into DialogueMode.
//
// How the game plays the conversation (bytecode from test 33's dump): every frame,
// RSpecialMoveInstance_Interrogation.UpdateSpecialMove hands its conversation to the thug's own
// speech action (Victim.InterrogationAction, an RSeqAct_PlaySpeechCombined in the level script) and
// fires the thug's InterrogationEvent with the interrogating character. The speech action then plays
// the lines for "Batman" through its PC (player controller) field, which evidently ends up as player
// 1, the game's main player (RGameInfo.CachedPC), whoever is interrogating.
//
// What this script does:
//   - remembers, for every interrogation, which speech action plays its conversation and which
//     player is interrogating;
//   - while that speech action runs any of its script functions, if the interrogating player is not
//     player 1: the game's main player (RGameInfo.CachedPC) is player 2 for the duration of the call,
//     and the action's PC is set to player 2 before and after the call (both logged when they change);
//     other speech actions are passed through untouched;
//   - logs the interrogation's steps, which player each speech function sees, and who is put into
//     dialogue mode (RPlayerController.SetDialogueMode), plus the players' controller states while an
//     interrogation is in progress;
//   - U = rescue: for each interrogation still in progress, the game's CancelSpecialMove and then its
//     FinishSpecialMove (test 33: CancelSpecialMove alone left player 2 holding the thug,
//     FinishSpecialMove freed him).
//
// Version 1.1 (2.0, players 3 and 4): the interrogation fix already works for whichever player interrogates; the
// controller-state lines while an interrogation is in progress now cover all four players, not two.
[Script]
public class AO_Interrogation : Script
{
    const int LogLimit = 500;
    static int s_logs;
    static long s_nextPoll;
    static long s_watchStatesUntil;
    static bool s_reported;

    // speech action -> the controller of the player whose interrogation it plays
    static readonly Dictionary<IntPtr, RPlayerController> s_speechOwner = new();
    // interrogation -> its speech action
    static readonly Dictionary<IntPtr, IntPtr> s_moveSpeech = new();
    static readonly Dictionary<string, int> s_seen = new();
    static readonly Dictionary<IntPtr, long> s_firstSeen = new();
    static readonly Dictionary<IntPtr, string> s_lastState = new();
    static readonly Dictionary<IntPtr, bool> s_lastCamera = new();
    static readonly Dictionary<IntPtr, int> s_actions = new();
    static readonly string[] s_lastPlayerState = { "", "", "", "" };

    static readonly string[] Watched =
    {
        "BmGame.RSpecialMoveInstance_Interrogation.UpdateSpecialMove",
        "BmGame.RSpecialMoveInstance_Interrogation.DialogueFinished",
        "BmGame.RSpecialMoveInstance_Interrogation.NewLineStarted",
        "BmGame.RSpecialMoveInstance_Interrogation.CanSetDialogueMode",
        "BmGame.RSeqAct_PlaySpeechCombined.Activated",
        "BmGame.RSeqAct_PlaySpeechCombined.Deactivated",
        "BmGame.RSeqAct_PlaySpeechCombined.Update",
        "BmGame.RSeqAct_PlaySpeechCombined.ActivatedFromDialogueManager",
        "BmGame.RSeqAct_PlaySpeechCombined.ExitSpeech",
        "BmGame.RSeqAct_PlaySpeechCombined.CueFinished",
        "BmGame.RSeqAct_PlaySpeechCombined.CueAborted",
        "BmGame.RSeqAct_PlaySpeechCombined.ActivatedCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.TryToBeginCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.UpdateCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.CueFinishedCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.CueAbortedCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.ExitSpeechCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.DeactivatedCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.IsBatmanToStart",
        "BmGame.RSeqAct_PlaySpeechCombined.PlaySpeechLineCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.CheckForNewLineCutscene",
        "BmGame.RSeqAct_PlaySpeechCombined.SetPlayerInDialogue",
        "BmGame.RSeqAct_PlaySpeechCombined.SetPlayerOutOfDialogue",
        "BmGame.RSeqAct_PlaySpeechCombined.UnlockPlayerInCinematic",
        "BmGame.RSeqAct_PlaySpeechCombined.TryToBegin",
        "BmGame.RSeqAct_PlaySpeechCombined.PlaySpeechLine",
        "BmGame.RSeqAct_PlaySpeechCombined.CheckForNewLine",
        "BmGame.RSeqAct_PlaySpeechCombined.ActivatedNormalConversation",
        "BmGame.RSeqAct_PlaySpeechCombined.UpdateNormalConversation",
        "BmGame.RSeqAct_PlaySpeechCombined.ExitSpeechNormalConversation",
        "BmGame.RSeqAct_PlaySpeechCombined.CueFinishedNormalConversation",
        "BmGame.RSeqAct_PlaySpeechCombined.CueAbortedNormalConversation",
        "BmGame.RPlayerController.SetDialogueMode",
        "BmGame.RPlayerController.CanSetDialogueMode",
        "BmGame.RPlayerController.StopDialogueCamera",
    };

    public override void Main()
    {
        Debug.Log("AO_Interrogation v1.1: loaded (an interrogation's conversation is played for the player who is interrogating, not always player 1; logging of interrogations and dialogue mode; U = rescue a player stuck in an interrogation)");
        WarnIfProbeInstalled();
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_Interrogation: {text}");
    }

    // Logs a line only the first 'times' times for this key
    static void LogSome(string key, int times, string text)
    {
        var count = s_seen.TryGetValue(key, out var n) ? n + 1 : 1;
        s_seen[key] = count;
        if (count <= times)
        {
            Log(text);
        }
    }

    static void WarnIfProbeInstalled()
    {
        try
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetType("AO_InterrogationProbe", false) is not null)
                {
                    Debug.Log("AO_Interrogation: WARNING: AO_InterrogationProbe.cs is still installed; delete it (both redirect the same functions)");
                    return;
                }
            }
        }
        catch (Exception)
        {
        }
    }

    // ---------------------------------------------------------------- players

    static RPlayerController? ControllerOf(int index)
    {
        var players = Game.GetEngine().GamePlayers;
        return index < players.Count ? players[index]?.Actor as RPlayerController : null;
    }

    static string Who(PlayerController? controller)
    {
        if (controller is null)
        {
            return "nobody";
        }
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor is { } own && own.Ptr == controller.Ptr)
            {
                return $"P{i + 1}";
            }
        }
        return "another controller";
    }

    static string Step(RSpecialMoveInstance_Interrogation self, string what)
    {
        var age = s_firstSeen.TryGetValue(self.Ptr, out var since) ? $" (t+{(Environment.TickCount64 - since) / 1000.0:0.0} s)" : "";
        return $"{Who(self.PlayerController)}'s interrogation {Name(self)}{age}: {what}";
    }

    // ---------------------------------------------------------------- 1. which speech action plays which player's interrogation

    static void RememberSpeech(RSpecialMoveInstance_Interrogation move)
    {
        var controller = move.PlayerController;
        var action = move.Victim?.InterrogationAction;
        if (controller is null || action is null)
        {
            return;
        }
        if (s_speechOwner.TryGetValue(action.Ptr, out var known) && known.Ptr == controller.Ptr)
        {
            return;
        }
        s_speechOwner[action.Ptr] = controller;
        s_moveSpeech[move.Ptr] = action.Ptr;
        var main = ControllerOf(0);
        var other = main is not null && main.Ptr != controller.Ptr;
        Log(Step(move, $"its conversation is played by the speech action {Name(action)} (PC now {Who(action.PC)})"
            + (other ? "; the interrogating player is not player 1, so this speech action is pointed at him" : "")));
    }

    static void ForgetMove(RSpecialMoveInstance_Interrogation move)
    {
        if (s_moveSpeech.TryGetValue(move.Ptr, out var action))
        {
            s_moveSpeech.Remove(move.Ptr);
            if (!s_moveSpeech.ContainsValue(action))
            {
                s_speechOwner.Remove(action);
            }
        }
    }

    // ---------------------------------------------------------------- 2. the speech action, pointed at the interrogating player

    readonly struct Scope
    {
        public readonly RPlayerController? Owner;
        public readonly RGameInfo? Game;
        public readonly RPlayerController? SavedMain;

        public Scope(RPlayerController? owner, RGameInfo? game, RPlayerController? savedMain)
        {
            Owner = owner;
            Game = game;
            SavedMain = savedMain;
        }
    }

    static Scope Enter(RSeqAct_PlaySpeechCombined self, string function)
    {
        try
        {
            if (!s_speechOwner.TryGetValue(self.Ptr, out var owner) || !owner.IsValid)
            {
                return default;
            }
            var main = ControllerOf(0);
            if (main is null || main.Ptr == owner.Ptr)
            {
                LogSome($"{function}/P1", 2, $"speech {Name(self)}.{function} for P1's interrogation: PC {Who(self.PC)} (left as it is)");
                return default;
            }
            var game = BmSDK.Framework.Game.GetGameInfo();
            var savedMain = game.CachedPC;
            LogSome($"{function}/before", 3, $"speech {Name(self)}.{function} for {Who(owner)}'s interrogation: PC {Who(self.PC)}, game's main player {Who(savedMain)}");
            if (self.PC is not { } pc || pc.Ptr != owner.Ptr)
            {
                LogSome($"{function}/fixbefore", 5, $"speech {Name(self)}.{function}: PC was {Who(self.PC)}, set to {Who(owner)} before the call");
                self.PC = owner;
            }
            game.CachedPC = owner;
            return new Scope(owner, game, savedMain);
        }
        catch (Exception e)
        {
            LogSome("enter-failed", 5, $"speech {function}: pointing it at the interrogating player failed: {e.Message}");
            return default;
        }
    }

    static void Leave(RSeqAct_PlaySpeechCombined self, string function, Scope scope)
    {
        if (scope.Owner is null || scope.Game is null)
        {
            return;
        }
        try
        {
            scope.Game.CachedPC = scope.SavedMain!;
            if (self.PC is not { } pc || pc.Ptr != scope.Owner.Ptr)
            {
                LogSome($"{function}/fixafter", 5, $"speech {Name(self)}.{function}: the call set PC to {Who(self.PC)}; set back to {Who(scope.Owner)}");
                self.PC = scope.Owner;
            }
        }
        catch (Exception e)
        {
            LogSome("leave-failed", 5, $"speech {function}: restoring after the call failed: {e.Message}");
        }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.Activated))]
    public static void ActivatedRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "Activated");
        try { self.Activated(); } finally { Leave(self, "Activated", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.Deactivated))]
    public static void DeactivatedRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "Deactivated");
        try { self.Deactivated(); } finally { Leave(self, "Deactivated", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.Update))]
    public static bool UpdateRedirect(RSeqAct_PlaySpeechCombined self, float DeltaTime)
    {
        var scope = Enter(self, "Update");
        try { return self.Update(DeltaTime); } finally { Leave(self, "Update", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ActivatedFromDialogueManager))]
    public static void ActivatedFromDialogueManagerRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ActivatedFromDialogueManager");
        try { self.ActivatedFromDialogueManager(); } finally { Leave(self, "ActivatedFromDialogueManager", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ExitSpeech))]
    public static void ExitSpeechRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ExitSpeech");
        try { self.ExitSpeech(); } finally { Leave(self, "ExitSpeech", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueFinished))]
    public static void CueFinishedRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueFinished");
        try { self.CueFinished(); } finally { Leave(self, "CueFinished", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueAborted))]
    public static void CueAbortedRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueAborted");
        try { self.CueAborted(); } finally { Leave(self, "CueAborted", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ActivatedCutscene))]
    public static void ActivatedCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ActivatedCutscene");
        try { self.ActivatedCutscene(); } finally { Leave(self, "ActivatedCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.TryToBeginCutscene))]
    public static void TryToBeginCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "TryToBeginCutscene");
        try { self.TryToBeginCutscene(); } finally { Leave(self, "TryToBeginCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.UpdateCutscene))]
    public static void UpdateCutsceneRedirect(RSeqAct_PlaySpeechCombined self, float DeltaTime)
    {
        var scope = Enter(self, "UpdateCutscene");
        try { self.UpdateCutscene(DeltaTime); } finally { Leave(self, "UpdateCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueFinishedCutscene))]
    public static bool CueFinishedCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueFinishedCutscene");
        try { return self.CueFinishedCutscene(); } finally { Leave(self, "CueFinishedCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueAbortedCutscene))]
    public static void CueAbortedCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueAbortedCutscene");
        try { self.CueAbortedCutscene(); } finally { Leave(self, "CueAbortedCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ExitSpeechCutscene))]
    public static void ExitSpeechCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ExitSpeechCutscene");
        try { self.ExitSpeechCutscene(); } finally { Leave(self, "ExitSpeechCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.DeactivatedCutscene))]
    public static void DeactivatedCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "DeactivatedCutscene");
        try { self.DeactivatedCutscene(); } finally { Leave(self, "DeactivatedCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.IsBatmanToStart))]
    public static bool IsBatmanToStartRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "IsBatmanToStart");
        try { return self.IsBatmanToStart(); } finally { Leave(self, "IsBatmanToStart", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.PlaySpeechLineCutscene))]
    public static void PlaySpeechLineCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "PlaySpeechLineCutscene");
        try { self.PlaySpeechLineCutscene(); } finally { Leave(self, "PlaySpeechLineCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CheckForNewLineCutscene))]
    public static void CheckForNewLineCutsceneRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CheckForNewLineCutscene");
        try { self.CheckForNewLineCutscene(); } finally { Leave(self, "CheckForNewLineCutscene", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.SetPlayerInDialogue))]
    public static void SetPlayerInDialogueRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "SetPlayerInDialogue");
        try { self.SetPlayerInDialogue(); } finally { Leave(self, "SetPlayerInDialogue", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.SetPlayerOutOfDialogue))]
    public static void SetPlayerOutOfDialogueRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "SetPlayerOutOfDialogue");
        try { self.SetPlayerOutOfDialogue(); } finally { Leave(self, "SetPlayerOutOfDialogue", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.UnlockPlayerInCinematic))]
    public static void UnlockPlayerInCinematicRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "UnlockPlayerInCinematic");
        try { self.UnlockPlayerInCinematic(); } finally { Leave(self, "UnlockPlayerInCinematic", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.TryToBegin))]
    public static void TryToBeginRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "TryToBegin");
        try { self.TryToBegin(); } finally { Leave(self, "TryToBegin", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.PlaySpeechLine))]
    public static void PlaySpeechLineRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "PlaySpeechLine");
        try { self.PlaySpeechLine(); } finally { Leave(self, "PlaySpeechLine", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CheckForNewLine))]
    public static void CheckForNewLineRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CheckForNewLine");
        try { self.CheckForNewLine(); } finally { Leave(self, "CheckForNewLine", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ActivatedNormalConversation))]
    public static void ActivatedNormalConversationRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ActivatedNormalConversation");
        try { self.ActivatedNormalConversation(); } finally { Leave(self, "ActivatedNormalConversation", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.UpdateNormalConversation))]
    public static void UpdateNormalConversationRedirect(RSeqAct_PlaySpeechCombined self, float DeltaTime)
    {
        var scope = Enter(self, "UpdateNormalConversation");
        try { self.UpdateNormalConversation(DeltaTime); } finally { Leave(self, "UpdateNormalConversation", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.ExitSpeechNormalConversation))]
    public static void ExitSpeechNormalConversationRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "ExitSpeechNormalConversation");
        try { self.ExitSpeechNormalConversation(); } finally { Leave(self, "ExitSpeechNormalConversation", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueFinishedNormalConversation))]
    public static bool CueFinishedNormalConversationRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueFinishedNormalConversation");
        try { return self.CueFinishedNormalConversation(); } finally { Leave(self, "CueFinishedNormalConversation", scope); }
    }

    [Redirect(typeof(RSeqAct_PlaySpeechCombined), nameof(RSeqAct_PlaySpeechCombined.CueAbortedNormalConversation))]
    public static bool CueAbortedNormalConversationRedirect(RSeqAct_PlaySpeechCombined self)
    {
        var scope = Enter(self, "CueAbortedNormalConversation");
        try { return self.CueAbortedNormalConversation(); } finally { Leave(self, "CueAbortedNormalConversation", scope); }
    }

    // ---------------------------------------------------------------- 3. who is put into dialogue mode (logging only)

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.SetDialogueMode))]
    public static void SetDialogueModeRedirect(RPlayerController self, bool On)
    {
        if (s_moveSpeech.Count > 0)
        {
            LogSome($"SetDialogueMode/{Who(self)}/{On}", 6, $"{Who(self)}: SetDialogueMode({On}) during an interrogation; controller state {self.GetStateName()}");
        }
        self.SetDialogueMode(On);
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.CanSetDialogueMode))]
    public static bool ControllerCanSetDialogueModeRedirect(RPlayerController self, bool On, RSeqAct_PlaySpeechBase Act)
    {
        var result = self.CanSetDialogueMode(On, Act);
        if (s_moveSpeech.Count > 0)
        {
            LogSome($"CanSetDialogueMode/{Who(self)}/{On}/{result}", 4, $"{Who(self)}: CanSetDialogueMode(on {On}, speech {Name(Act)}) = {result}");
        }
        return result;
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.StopDialogueCamera))]
    public static void StopDialogueCameraRedirect(RPlayerController self, bool bRevertCamera, float BlendTime)
    {
        if (s_moveSpeech.Count > 0)
        {
            LogSome($"StopDialogueCamera/{Who(self)}", 4, $"{Who(self)}: StopDialogueCamera(revert {bRevertCamera}, blend {BlendTime:0.##})");
        }
        self.StopDialogueCamera(bRevertCamera, BlendTime);
    }

    // ---------------------------------------------------------------- 4. the interrogation's own steps (logging; the game's function always runs)

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.UpdateSpecialMove))]
    public static bool UpdateSpecialMoveRedirect(RSpecialMoveInstance_Interrogation self, float DeltaTime)
    {
        try
        {
            RememberSpeech(self);
        }
        catch (Exception)
        {
        }
        var result = self.UpdateSpecialMove(DeltaTime);
        try
        {
            RememberSpeech(self); // the conversation is handed to the speech action during this call
        }
        catch (Exception)
        {
        }
        return result;
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.HandleAction))]
    public static void HandleActionRedirect(RSpecialMoveInstance_Interrogation self, FName ActionName)
    {
        var count = s_actions.TryGetValue(self.Ptr, out var n) ? n + 1 : 1;
        s_actions[self.Ptr] = count;
        if (count <= 12)
        {
            Log(Step(self, $"HandleAction({ActionName})"));
        }
        self.HandleAction(ActionName);
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.CancelSpecialMove))]
    public static void CancelSpecialMoveRedirect(RSpecialMoveInstance_Interrogation self, RSpecialMoveConfig NextSpecialMove)
    {
        Log(Step(self, $"CancelSpecialMove(next {Name(NextSpecialMove)})"));
        self.CancelSpecialMove(NextSpecialMove);
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.FinishSpecialMove))]
    public static void FinishSpecialMoveRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "FinishSpecialMove"));
        self.FinishSpecialMove();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.CanSetDialogueMode))]
    public static bool CanSetDialogueModeRedirect(RSpecialMoveInstance_Interrogation self, bool On, RSeqAct_PlaySpeechBase Act)
    {
        var result = self.CanSetDialogueMode(On, Act);
        Log(Step(self, $"CanSetDialogueMode(on {On}, speech {Name(Act)}) = {result}"));
        return result;
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.StartConversation))]
    public static void StartConversationRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "StartConversation"));
        self.StartConversation();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.NewLineStarted))]
    public static void NewLineStartedRedirect(RSpecialMoveInstance_Interrogation self)
    {
        LogSome($"line/{self.Ptr}", 12, Step(self, "NewLineStarted"));
        self.NewLineStarted();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.DialogueFinished))]
    public static void DialogueFinishedRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "DialogueFinished"));
        self.DialogueFinished();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.TryUnlockRiddlerSecrets))]
    public static void TryUnlockRiddlerSecretsRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "TryUnlockRiddlerSecrets"));
        self.TryUnlockRiddlerSecrets();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.IsCinematicCameraFinished))]
    public static bool IsCinematicCameraFinishedRedirect(RSpecialMoveInstance_Interrogation self)
    {
        var result = self.IsCinematicCameraFinished();
        if (!s_lastCamera.TryGetValue(self.Ptr, out var last) || last != result)
        {
            s_lastCamera[self.Ptr] = result;
            Log(Step(self, $"IsCinematicCameraFinished now answers {result}"));
        }
        return result;
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.PlayInterrogationCameraAnim))]
    public static bool PlayInterrogationCameraAnimRedirect(RSpecialMoveInstance_Interrogation self, FName AnimName, bool bPlaying, bool bCamMirrored, float FOV, bool bLoop)
    {
        var result = self.PlayInterrogationCameraAnim(AnimName, bPlaying, bCamMirrored, FOV, bLoop);
        Log(Step(self, $"PlayInterrogationCameraAnim({AnimName}, loop {bLoop}) = {result}"));
        return result;
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.ResetCamera))]
    public static void ResetCameraRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "ResetCamera"));
        self.ResetCamera();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.StartIntimidate))]
    public static void StartIntimidateRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "StartIntimidate"));
        self.StartIntimidate();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.FinishVictim))]
    public static void FinishVictimRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "FinishVictim"));
        self.FinishVictim();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.KnockOut))]
    public static void KnockOutRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "KnockOut"));
        self.KnockOut();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.SkipConversationLine))]
    public static void SkipConversationLineRedirect(RSpecialMoveInstance_Interrogation self)
    {
        LogSome($"skip/{self.Ptr}", 6, Step(self, "SkipConversationLine"));
        self.SkipConversationLine();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.WaitedAndFinishedAfterLoadingError))]
    public static void WaitedAndFinishedAfterLoadingErrorRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "WaitedAndFinishedAfterLoadingError (the conversation did not load in time)"));
        self.WaitedAndFinishedAfterLoadingError();
    }

    [Redirect(typeof(RSpecialMoveInstance_Interrogation), nameof(RSpecialMoveInstance_Interrogation.Destroyed))]
    public static void DestroyedRedirect(RSpecialMoveInstance_Interrogation self)
    {
        Log(Step(self, "Destroyed (the interrogation is over)"));
        try
        {
            ForgetMove(self);
        }
        catch (Exception)
        {
        }
        self.Destroyed();
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.TryTriggerInterrogation))]
    public static bool TryTriggerInterrogationRedirect(RPlayerController self)
    {
        var result = self.TryTriggerInterrogation();
        if (result)
        {
            s_watchStatesUntil = Environment.TickCount64 + 60000;
            Log($"{Who(self)}: TryTriggerInterrogation = True (an interrogation starts)");
        }
        return result;
    }

    // ---------------------------------------------------------------- polling and the rescue key

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (now < s_nextPoll)
        {
            return;
        }
        s_nextPoll = now + 250;
        try
        {
            if (BmSDK.Framework.Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_speechOwner.Clear();
                s_moveSpeech.Clear();
                return;
            }
            ReportFunctionsOnce();
            var live = new HashSet<IntPtr>();
            foreach (var move in LiveInterrogations())
            {
                live.Add(move.Ptr);
                if (!s_firstSeen.ContainsKey(move.Ptr))
                {
                    s_firstSeen[move.Ptr] = now;
                }
                s_watchStatesUntil = now + 5000;
                var state = Describe(move);
                if (!s_lastState.TryGetValue(move.Ptr, out var last) || last != state)
                {
                    s_lastState[move.Ptr] = state;
                    Log(Step(move, state));
                }
            }
            foreach (var key in s_lastState.Keys.Where(k => !live.Contains(k)).ToList())
            {
                s_lastState.Remove(key);
                s_firstSeen.Remove(key);
                s_lastCamera.Remove(key);
                s_actions.Remove(key);
                if (s_moveSpeech.TryGetValue(key, out var action))
                {
                    s_moveSpeech.Remove(key);
                    if (!s_moveSpeech.ContainsValue(action))
                    {
                        s_speechOwner.Remove(action);
                    }
                }
                Log("an interrogation is no longer in progress");
            }
            if (now < s_watchStatesUntil)
            {
                WatchPlayerStates();
            }
        }
        catch (Exception e)
        {
            LogSome("update-failed", 10, $"update failed: {e.Message}");
        }
    }

    static List<RSpecialMoveInstance_Interrogation> LiveInterrogations() =>
        BmSDK.Framework.Game.FindObjects<RSpecialMoveInstance_Interrogation>().Where(m => m.IsValid && !m.IsClassDefaultObject && !m.bDeleteMe).ToList();

    static string Describe(RSpecialMoveInstance_Interrogation move)
    {
        var action = move.Victim?.InterrogationAction;
        return $"state: thug {Name(move.Victim)}, conversation found {move.bConversationFound}, can play {move.bCanPlayConversation}, playing {move.bConversationPlaying}, "
            + $"camera transition {move.bPlayingCamTransition}, thug finished {move.bFinishedVictim}, secrets unlocked {move.bAlreadyUnlockedSecrets}; "
            + $"speech action {Name(action)}: active {(action is null ? "-" : action.bActive.ToString())}, PC {Who(action?.PC)}";
    }

    static void WatchPlayerStates()
    {
        for (var i = 0; i < 4; i++)
        {
            var controller = ControllerOf(i);
            if (controller is null)
            {
                continue;
            }
            var pawn = controller.Pawn;
            var text = $"controller state {controller.GetStateName()}"
                + (pawn is null ? ", no character" : $", at {pawn.Location.X:F0} {pawn.Location.Y:F0} {pawn.Location.Z:F0}");
            var key = $"controller state {controller.GetStateName()}";
            if (key != s_lastPlayerState[i])
            {
                s_lastPlayerState[i] = key;
                Log($"P{i + 1}: {text}");
            }
        }
    }

    public override void OnKeyDown(Keys key)
    {
        if (key != Keys.U)
        {
            return;
        }
        try
        {
            var moves = LiveInterrogations();
            if (moves.Count == 0)
            {
                Debug.Log("AO_Interrogation: U pressed: no interrogation in progress");
                return;
            }
            foreach (var move in moves)
            {
                Debug.Log($"AO_Interrogation: U pressed: cancelling and finishing {Step(move, Describe(move))}");
                try
                {
                    move.CancelSpecialMove(null!);
                }
                catch (Exception e)
                {
                    Debug.Log($"AO_Interrogation: U: CancelSpecialMove failed: {e.Message}");
                }
                if (move.IsValid && !move.bDeleteMe)
                {
                    move.FinishSpecialMove();
                }
            }
        }
        catch (Exception e)
        {
            Debug.Log($"AO_Interrogation: U failed: {e.Message}");
        }
    }

    // Which of these functions exist, and which run in C++ (a redirect never sees those)
    static void ReportFunctionsOnce()
    {
        if (s_reported)
        {
            return;
        }
        s_reported = true;
        var native = new StringBuilder();
        var missing = new StringBuilder();
        var script = 0;
        foreach (var path in Watched)
        {
            var shortName = path[(path.IndexOf('.') + 1)..];
            var function = BmSDK.Framework.Game.FindObject<Function>(path);
            if (function is null)
            {
                missing.Append(missing.Length > 0 ? ", " : "").Append(shortName);
            }
            else if ((function.FunctionFlags & Function.EFunctionFlags.FUNC_Native) != 0)
            {
                native.Append(native.Length > 0 ? ", " : "").Append(shortName);
            }
            else
            {
                script++;
            }
        }
        Log($"{script} of {Watched.Length} checked functions are script functions (redirects work on them); run in C++ (not seen): {(native.Length > 0 ? native.ToString() : "none")}; not found: {(missing.Length > 0 ? missing.ToString() : "none")}");
    }

    static string Name(GameObject? obj)
    {
        if (obj is null)
        {
            return "none";
        }
        try
        {
            var path = obj.GetPathName();
            var dot = path.LastIndexOfAny(new[] { '.', ':' });
            return dot >= 0 ? path[(dot + 1)..] : path;
        }
        catch (Exception)
        {
            return "?";
        }
    }
}
