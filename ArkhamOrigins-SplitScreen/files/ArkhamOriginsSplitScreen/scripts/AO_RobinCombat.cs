using System.Runtime.InteropServices;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;

// Arkham Origins split-screen project - Robin's own combat animations for player 2 (version 5, test 51).
//
// Version 5 (test 51: the game crashed right after the Batwing fast-travel scene from the Batcave, as the
// open world loaded; the story play-through before it had crashes at the end of about half the
// pre-rendered cutscenes, which also load a new area): the crash report shows the game's package loading
// (UObject::LoadPackage, +0x92210) called from inside a game call (ProcessEvent, +0x428A0), then a call to
// a destroyed object (executing 0xE8908B06). The log's last lines are this script loading
// Anim_Robin_TGPipe_Com, then Anim_Robin_TGKnife_Com, then Anim_Robin_TG_Com, all "needed by ..., while the
// map loads", with only the last one finishing: version 4's load inside a game call during the first 20 s
// of a map ran while the game was itself loading, and the loads nested inside each other. Now:
//   - this script never loads a package inside a game call: a package an enemy type needs is queued, and
//     that enemy type keeps Batman's sets until its package is in (it is read again later, as version 4
//     already did after the first 20 s);
//   - queued packages are loaded from this script's own update, between frames, one per frame, and never
//     while another load of this script is running.
//
// Version 4: the game froze (no crash report; closed in Task Manager) when a crime in progress appeared.
// The watchdog showed the game thread inside the game's package loading (UObject::LoadPackage, +0x92210),
// finishing all pending loads and pumping Windows messages over and over (+0xA2190, ticking linkers at
// +0x424F90). Until then this script loaded a Robin package the first time an enemy type that needs one
// registered, inside the game's own set-up of that enemy; a crime brings new enemy types (the Robin mod
// has a knife-thug package, Anim_Robin_TGKnife_Com, which Challenge mode loaded in test 38), and no "loaded
// from" line followed, so that load very likely never returned. Version 4 loads inside a game call only in
// the first 20 s of a map (while the map itself loads; every load in tests 44-46 happened then and worked);
//   - early in each map where player 2 is Robin, it queues every Anim_Robin_TG*_Com_SF.upk file of the Robin
//     mod (under SinglePlayer\DLC) and loads them one at a time from its own update, between frames, so the
//     enemy types a crime brings later (knife thugs) find Robin's sets already in memory;
//   - after the first 20 s, an enemy type whose Robin package is not in yet keeps Batman's sets for now
//     (logged), the package is queued for the next update, and the enemy type is read again later;
//   - every load is logged before it starts and after it ends, so a freeze would name the file.
//
// Version 3 (test 46):
// Version 3 (logging only; nothing changed in what version 2 does): in test 45 Robin's aerial attack still
// looked like Batman's, although the log showed every set of the move as Robin's at the moment its attack
// part started: the move's list (player RB_TG_Aerial, enemy TG_RB_Aerial, for the jump and the attack) and
// the enemy's own aerial properties. So version 3 logs what is actually queued: on every frame of an aerial
// attack (any player, also in a Challenge map), when the animation queued on the attacker's or the
// enemy's pose changes, it logs the animation's name and the exact animation object (with the set it
// belongs to, its length, frame count and data size), up to 40 lines per player; the same check runs right
// after each step of the move (TryToStartAerialJump, JumpOnAnimStarted, JumpAnimStarted, JumpedOffThug,
// QueueAttackJumpAnim, GotoAttackState, TryToStartAerialAttack, AttackAnimStarted), each calling the
// game's own function first, unchanged. And once per map, the
// first time Robin's aerial sets are swapped in, it compares each animation of Robin's aerial sets with
// Batman's animation of the same name (length, frames, data size, and the first 512 bytes of data), to see
// whether the Robin mod's aerial animations differ from Batman's at all.
//
// Version 2: test 44 worked for every move but the aerial attack: Robin's counters, takedowns, ground
// takedown, special combo takedown and beatdown finisher are his own (the log shows his lists built from
// his sets, and his finisher Beatdown_End_01/02 from RB_TG_Beatdown against TG_RB_Beatdown), but the
// aerial attack still looked like Batman's although the move's target list was given Robin's sets
// (RB_TG_Aerial / TG_RB_Aerial). So part of the aerial attack reads the sets from the enemy itself (its
// PlayerAerialAttackAnimset / VillainAerialAttackAnimset), not from the move's list. Version 2 does for the
// aerial attack what version 1 does for the beatdown: while player 2's Robin attacks an enemy from the
// air, that enemy's (and its weapon's) aerial properties hold Robin's sets, set before the game fills the
// move's list; when player 1 attacks it, Batman's come back. Every set this script holds is kept out of the
// game's clean-up. It also logs (first 10 each) what player 2's aerial attack has when its attack part
// starts (TryToStartAerialAttack, AttackAnimStarted), and the animation names in Batman's aerial sets.
//
// Version 1 (test 44):
//
// What tests 42 and 43 showed (AO_AnimProbe, logging only):
//   - Every enemy (and every enemy weapon) carries a list PlayerPairedAnimsetPackageDefs with one
//     entry per playable character: the package that holds that character's "paired" animations
//     (the player's half and the enemy's half of counters, takedowns, beatdowns), which of those sets
//     belong together, and which set goes into which of the enemy's properties
//     (PlayerFloorTakedownAnimset, PlayerAerialAttackAnimset, BeatdownHitReactionAnimset, ...).
//     The thugs' list has a Robin entry: package Anim_Robin_TG_Com, player sets RB_TG_Counter,
//     RB_TG_Takedown, RB_TG_Beatdown with the enemy sets TG_RB_Counter, TG_RB_Takedown, TG_RB_Beatdown,
//     and the properties PlayerFloorTakedownAnimset=RB_TG_Takedown, VillainFloorTakedownAnimset=
//     TG_RB_Takedown, PlayerAerialAttackAnimset=RB_TG_Aerial, VillainAerialAttackAnimset=TG_RB_Aerial,
//     BeatdownHitReactionAnimset=TG_RB_Beatdown (this is what Challenge mode uses when you play Robin).
//   - In story mode every enemy loads only the Batman entry and registers Batman's pairs
//     (RPawnVillain.RegisterPairedAnimsets -> RGameRI.AddPairedAnimset -> every player's
//     RPawnPlayerCombat.AddPairedAnimset), so player 2's Robin gets Batman's pairs. AddPairedAnimset
//     (script, read in the code dump) runs the game's own DetectCounters / DetectTakedowns /
//     DetectThrows / DetectWeaponDestroy / DetectStrikes on each new set once; those build the
//     player's CounterList, TakedownList, ... from which counters and combo takedowns are chosen.
//   - The ground takedown takes the attacker's and the enemy's sets from the enemy's
//     PlayerFloorTakedownAnimset / VillainFloorTakedownAnimset (GetBatmanAnimSet / GetTargetAnimSet),
//     and the aerial attack from the enemy's (or its weapon's) PlayerAerialAttackAnimset /
//     VillainAerialAttackAnimset (SetAnimsetsForTarget fills the move's TargetInfo list). Those hold
//     Batman's sets.
//   - Robin's pair sets are not in memory in story mode (only his throw and shield sets are, from his
//     character package).
//
// What this script does (only while player 2 is the Robin of AO_Robin.cs and player 1 is not Robin;
// player 1's Batman is never changed):
//   1. The first time an enemy (or weapon) class registers its pairs, reads its list (raw memory,
//      every pointer and count checked first, as AO_AnimProbe v3 does), takes its Robin entry and
//      loads that package's file from your install if its sets are not in memory yet (for the thugs:
//      Anim_Robin_TG_Com_SF.upk, looked for under SinglePlayer\DLC and BMGame\CookedPCConsole and
//      loaded by full path, as AO_Robin.cs loads Robin's character). Robin's sets are then kept for
//      the whole session (taken out of the game's clean-up, so they cannot disappear while in use;
//      later maps reuse them). Every step and its time are logged, with the animation names in each
//      of Robin's sets and in Batman's matching sets.
//   2. When the game hands one of Batman's paired sets to player 2's Robin (AddPairedAnimset), and that
//      enemy's list has a Robin set for the same move, Robin's pair (player set + enemy set) is handed
//      over instead, so the game builds Robin's own counter, takedown and beatdown lists. Sets with no
//      Robin version (for example the weapon-break pairs and, unless the weapons' lists have one, the
//      pipe and bat pairs) stay Batman's, as before.
//   3. Robin's ground takedown: GetBatmanAnimSet / GetTargetAnimSet answer Robin's sets for player 2
//      (not with shock gloves; only when the game's answer is the enemy's normal set).
//   4. Robin's aerial attack: after the game fills the target list, player 2's entries get Robin's
//      attack and enemy sets, where the game had put the enemy's (or its weapon's) Batman set.
//   5. Robin's beatdown: while player 2 beats an enemy down, that enemy's BeatdownHitReactionAnimset
//      is Robin's (as in Challenge mode); when player 1 beats it down, Batman's comes back.
//   6. Logging: each change (first 20 of each kind), player 2's beatdown final hit and combo takedown
//      (which animation, from which set) and player 1's for comparison, and 20 s into each map (and
//      3 s after player 2's first changed move) both players' paired lists (counters, takedowns, throws,
//      weapon breaks, automatic strikes), counted by set.
// If Robin's package is not found, or anything fails, the game's own answer is kept and the log says
// why. Nothing is copied from the Robin mod: its file is loaded from your install, as Challenge mode
// loads it. Remove this file to switch it all off.
[Script]
public class AO_RobinCombat : Script
{
    const int LogLimit = 600;
    const int PerKind = 20;

    // RPawnVillain.PlayerPairedAnimsetPackageDefs (+3628) and RBMWeapon.PlayerPairedAnimsetPackageDefs
    // (+888), both TArray<FPairedAnimsetPackageDef>; entry layout from the bindings: PlayerName FName +0,
    // PackageName FString +8, VillainAnimsetNames TArray<FString> +20, PlayerAnimsetNames +32,
    // DynamicallyLoadedAnimsets +44 (entries of 21 bytes, 24 apart in memory: PropertyName FName +0,
    // AnimsetString FString +8, ArrayOp byte +20), flags +56; 60 bytes per entry.
    const int VillainDefsOffset = 3628;
    const int WeaponDefsOffset = 888;
    const int DefStride = 60;
    const int DynamicStride = 24;
    const int GNamesOffset = 0x14B1A98;

    sealed class PairDef
    {
        public string Character = "";
        public string Package = "";
        public List<string> PlayerSets = new();
        public List<string> VillainSets = new();
        public List<(string Property, string Set, int Op)> Properties = new();
        public int Flags;
    }

    sealed class Source
    {
        public bool HasRobin;
        public readonly Dictionary<string, AnimSet> RobinProperties = new();
    }

    static int s_logs;
    static readonly Dictionary<string, int> s_counts = new();
    static readonly Dictionary<string, Source> s_sources = new();                               // by enemy or weapon class
    static readonly Dictionary<string, (AnimSet Player, AnimSet Villain)> s_pairs = new();      // Batman's player set path -> Robin's pair
    static readonly Dictionary<string, bool> s_packages = new(StringComparer.OrdinalIgnoreCase); // Robin package -> its sets are available
    static readonly HashSet<IntPtr> s_rooted = new();
    static readonly HashSet<string> s_keptLogged = new();
    static readonly HashSet<string> s_namesLogged = new();
    static readonly Dictionary<(IntPtr Source, string Property), (AnimSet? Original, AnimSet Robin)> s_swapped = new(); // enemy or weapon property -> its own set and Robin's
    static long s_nextPoll;
    static long s_reportAt;
    static bool s_reportedAfterMove;
    static IntPtr s_world;
    static IntPtr s_scannedWorld;
    static readonly Dictionary<IntPtr, IntPtr> s_lastQueued = new();                             // pawn -> animation last seen queued during an aerial attack
    static readonly HashSet<(IntPtr, IntPtr)> s_compared = new();                                // (Robin set, Batman set) compared
    static readonly Queue<(AnimSet Robin, AnimSet Batman)> s_toCompare = new();
    static readonly Queue<(string Package, string Why)> s_loadQueue = new();                     // version 4: loaded in OnTick, one at a time
    static readonly HashSet<string> s_queuedPackages = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> s_loadedThisMap = new(StringComparer.OrdinalIgnoreCase);
    static IntPtr s_preloadWorld;
    static IntPtr s_mapWorld;            // the map the per-map load state belongs to
    static long s_mapSince;              // when this script first saw that map
    const int QueuedLinesPerPlayer = 40;

    public override void Main()
    {
        Debug.Log("AO_RobinCombat v5: loaded (player 2's Robin gets Robin's paired combat animations: counters, takedowns, beatdown, ground takedown, aerial attack; the enemy's aerial and beatdown sets follow the attacker; logs the animations an aerial attack queues; Robin's packages are loaded between frames, never inside a game call)");
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_RobinCombat: {text}");
    }

    static bool Count(string key, int limit = PerKind)
    {
        s_counts.TryGetValue(key, out var n);
        s_counts[key] = n + 1;
        return n < limit;
    }

    // ---------------------------------------------------------------- who is Robin

    // A Robin-class character while slot 0 (player 1's) is not Robin: player 2's Robin in story mode.
    static bool IsOurRobin(GameObject? pawn)
    {
        if (pawn?.Class is not { } cls || !cls.Name.ToString().Contains("Robin", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return !Slot0IsRobin();
    }

    static bool Slot0IsRobin()
    {
        var slot0Class = Game.GetGameRI().PlayerCharacters_0.CharacterData?.PlayerClass;
        return slot0Class is not null && slot0Class.Name.ToString().Contains("Robin", StringComparison.OrdinalIgnoreCase);
    }

    // AO_Robin has put Robin in slot 1 (story mode): Robin's sets are worth preparing.
    static bool RobinComing()
    {
        var gri = Game.GetGameRI();
        var slot1Class = gri.PlayerCharacters_1.CharacterData?.PlayerClass;
        return slot1Class is not null && slot1Class.Name.ToString().Contains("Robin", StringComparison.OrdinalIgnoreCase) && !Slot0IsRobin();
    }

    static string Who(GameObject? pawn)
    {
        if (pawn is null)
        {
            return "nobody";
        }
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i]?.Actor?.Pawn is { } p && p.Ptr == pawn.Ptr)
            {
                return $"P{i + 1}";
            }
        }
        return IsOurRobin(pawn) ? "Robin (not possessed yet)" : $"{NameOf(pawn)} (not a player's)";
    }

    // ---------------------------------------------------------------- 1. reading an enemy's list and loading Robin's sets

    [Redirect(typeof(RPawnVillain), nameof(RPawnVillain.RegisterPairedAnimsets))]
    public static void VillainRegisterRedirect(RPawnVillain self, AnimSet PlayerAnimset, AnimSet VillainAnimSet)
    {
        try
        {
            if (RobinComing())
            {
                Prepare(self);
            }
        }
        catch (Exception e)
        {
            Log($"reading {ClassName(self)}'s list failed: {e.Message}");
        }
        self.RegisterPairedAnimsets(PlayerAnimset, VillainAnimSet);
    }

    [Redirect(typeof(RBMWeapon), nameof(RBMWeapon.RegisterPairedAnimsets))]
    public static void WeaponRegisterRedirect(RBMWeapon self, AnimSet PlayerAnimset, AnimSet VillainAnimSet)
    {
        try
        {
            if (RobinComing())
            {
                Prepare(self);
            }
        }
        catch (Exception e)
        {
            Log($"reading {ClassName(self)}'s list failed: {e.Message}");
        }
        self.RegisterPairedAnimsets(PlayerAnimset, VillainAnimSet);
    }

    static IntPtr DefsAddress(GameObject source) => source switch
    {
        RPawnVillain => source.Ptr + VillainDefsOffset,
        RBMWeapon => source.Ptr + WeaponDefsOffset,
        _ => IntPtr.Zero,
    };

    // Reads the source's list once per class (per session) and makes Robin's sets ready.
    static Source? Prepare(GameObject source)
    {
        var cls = ClassName(source);
        if (s_sources.TryGetValue(cls, out var known))
        {
            return known;
        }
        var result = new Source();
        s_sources[cls] = result;
        var address = DefsAddress(source);
        if (address == IntPtr.Zero)
        {
            return result;
        }
        var defs = ReadDefs(address);
        if (defs is null)
        {
            Log($"{cls}: its paired-animation list could not be read; Robin keeps the game's sets against it");
            return result;
        }
        var robin = defs.FirstOrDefault(d => d.Character == "Robin");
        if (robin is null)
        {
            Log($"{cls}: no Robin entry in its paired-animation list ({defs.Count} entries: {string.Join(", ", defs.Select(d => d.Character))}); Robin keeps the game's sets against it");
            return result;
        }
        if (!EnsureLoaded(robin, cls, out var pending))
        {
            if (pending)
            {
                s_sources.Remove(cls); // read again at its next registration or move, once the package is in
            }
            return result;
        }

        // the pairs: Batman's player set -> Robin's player set and enemy set for the same move
        var pairsText = new List<string>();
        foreach (var batman in defs.Where(d => d.Character == "Batman"))
        {
            for (var i = 0; i < batman.PlayerSets.Count; i++)
            {
                var role = Role(batman.PlayerSets[i], "BM");
                var j = robin.PlayerSets.FindIndex(r => Role(r, "RB") == role);
                if (j < 0 || j >= robin.VillainSets.Count)
                {
                    continue;
                }
                var key = $"{batman.Package}.Code.{batman.PlayerSets[i]}";
                if (s_pairs.ContainsKey(key))
                {
                    continue;
                }
                var player = FindSet(robin.Package, robin.PlayerSets[j]);
                var villain = FindSet(robin.Package, robin.VillainSets[j]);
                if (player is null || villain is null)
                {
                    pairsText.Add($"{batman.PlayerSets[i]} -> {robin.PlayerSets[j]} / {robin.VillainSets[j]} not found");
                    continue;
                }
                Keep(player);
                Keep(villain);
                s_pairs[key] = (player, villain);
                pairsText.Add($"{batman.PlayerSets[i]} -> {PathOf(player)} + {PathOf(villain)}");
                LogNames(player);
                LogNames(villain);
            }
        }

        // the properties (an ordinary assignment, op 0; a later one wins, as the list is applied in order)
        var propsText = new List<string>();
        foreach (var (property, set, op) in robin.Properties)
        {
            if (op != 0)
            {
                continue;
            }
            var found = FindSet(robin.Package, set);
            if (found is null)
            {
                propsText.Add($"{property}={set} not found");
                continue;
            }
            Keep(found);
            result.RobinProperties[property] = found;
        }
        foreach (var (property, set) in result.RobinProperties)
        {
            propsText.Add($"{property}={PathOf(set)}");
            LogNames(set);
            // Batman's set in the same property, for comparison of the animation names
            if (CurrentValue(source, property) is { } batmanSet)
            {
                LogNames(batmanSet);
            }
        }
        result.HasRobin = true;
        Log($"{cls}: Robin's pairs ready: {(pairsText.Count > 0 ? string.Join("; ", pairsText) : "none new")}; Robin's properties: {(propsText.Count > 0 ? string.Join("; ", propsText) : "none")}");
        return result;
    }

    // The enemy's or weapon's current set in one of the properties this script uses.
    static AnimSet? CurrentValue(GameObject source, string property) => (source, property) switch
    {
        (RPawnVillain v, "PlayerFloorTakedownAnimset") => v.PlayerFloorTakedownAnimset,
        (RPawnVillain v, "VillainFloorTakedownAnimset") => v.VillainFloorTakedownAnimset,
        (RPawnVillain v, "PlayerAerialAttackAnimset") => v.PlayerAerialAttackAnimset,
        (RPawnVillain v, "VillainAerialAttackAnimset") => v.VillainAerialAttackAnimset,
        (RPawnVillain v, "BeatdownHitReactionAnimset") => v.BeatdownHitReactionAnimset,
        (RBMWeapon w, "PlayerAerialAttackAnimset") => w.PlayerAerialAttackAnimset,
        (RBMWeapon w, "VillainAerialAttackAnimset") => w.VillainAerialAttackAnimset,
        _ => null,
    };

    // The set the enemy or weapon had before this script gave it Robin's (its current one if not changed).
    static AnimSet? OriginalValue(GameObject source, string property)
        => s_swapped.TryGetValue((source.Ptr, property), out var saved) ? saved.Original : CurrentValue(source, property);

    static bool SetValue(GameObject source, string property, AnimSet? value)
    {
        switch (source, property)
        {
            case (RPawnVillain v, "PlayerAerialAttackAnimset"): v.PlayerAerialAttackAnimset = value!; return true;
            case (RPawnVillain v, "VillainAerialAttackAnimset"): v.VillainAerialAttackAnimset = value!; return true;
            case (RPawnVillain v, "BeatdownHitReactionAnimset"): v.BeatdownHitReactionAnimset = value!; return true;
            case (RBMWeapon w, "PlayerAerialAttackAnimset"): w.PlayerAerialAttackAnimset = value!; return true;
            case (RBMWeapon w, "VillainAerialAttackAnimset"): w.VillainAerialAttackAnimset = value!; return true;
            default: return false;
        }
    }

    // One of the enemy's (or weapon's) sets follows the character attacking it: Robin's for player 2's Robin,
    // its own again for anyone else. Both sets are kept out of the game's clean-up while one is set aside.
    static void Follow(GameObject? source, string property, bool robin, GameObject? attacker, string what)
    {
        if (source is null)
        {
            return;
        }
        var current = CurrentValue(source, property);
        var key = (source.Ptr, property);
        if (robin)
        {
            if (RobinProperty(source, property) is not { } robinSet || Same(current, robinSet))
            {
                return;
            }
            if (current is not null)
            {
                Keep(current);
                LogNames(current);
            }
            if (!SetValue(source, property, robinSet))
            {
                return;
            }
            s_swapped[key] = (current, robinSet);
            if (current is not null && property.Contains("Aerial", StringComparison.OrdinalIgnoreCase) && !s_compared.Contains((robinSet.Ptr, current.Ptr)))
            {
                s_toCompare.Enqueue((robinSet, current)); // compared in OnTick, not in the middle of the move
            }
            if (Count($"{what} on"))
            {
                Log($"{Who(attacker)} (Robin): {what} on {NameOf(source)}: its {property} {PathOf(current)} -> {PathOf(robinSet)}");
            }
            AfterMove();
            return;
        }
        if (s_swapped.TryGetValue(key, out var saved) && Same(current, saved.Robin))
        {
            SetValue(source, property, saved.Original);
            s_swapped.Remove(key);
            if (Count($"{what} back"))
            {
                Log($"{Who(attacker)}: {what} on {NameOf(source)}: its {property} back to {PathOf(saved.Original)}");
            }
        }
    }

    static AnimSet? RobinProperty(GameObject? source, string property)
    {
        if (source is null || Prepare(source) is not { HasRobin: true } prepared)
        {
            return null;
        }
        return prepared.RobinProperties.TryGetValue(property, out var set) && set.IsValid ? set : null;
    }

    // "BM_TG_Counter" -> "TG_Counter", "RB_TG_Counter" -> "TG_Counter": the move a set is for.
    static string Role(string setName, string acronym)
    {
        var parts = setName.Split('_').ToList();
        var index = parts.FindIndex(p => p.Equals(acronym, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            parts.RemoveAt(index);
        }
        return string.Join("_", parts).ToUpperInvariant();
    }

    // Robin's sets of one entry are in memory. Version 4: never loads here (this runs inside the game's own calls);
    // a package that is not in yet is queued for OnTick, and `pending` tells the caller to try again later.
    static bool EnsureLoaded(PairDef robin, string forWhom, out bool pending)
    {
        pending = false;
        if (s_packages.TryGetValue(robin.Package, out var ready))
        {
            return ready;
        }
        var wanted = robin.PlayerSets.Concat(robin.VillainSets).Concat(robin.Properties.Select(p => p.Set)).Distinct().ToList();
        bool AllThere() => wanted.Count > 0 && wanted.All(name => FindSet(robin.Package, name, false) is not null);
        if (AllThere())
        {
            Log($"Robin's package {robin.Package}: its {wanted.Count} sets are in memory");
            s_packages[robin.Package] = true;
            return true;
        }
        NoteMap();
        // Version 5: no load here (it ran inside the game's own loading and crashed); only queued for OnTick
        if (s_loadedThisMap.Contains(robin.Package))
        {
            var missing = wanted.Where(name => FindSet(robin.Package, name) is null).ToList();
            if (missing.Count < wanted.Count)
            {
                s_packages[robin.Package] = true;
                return true;
            }
            Log($"Robin's package {robin.Package}: loaded, but none of its {wanted.Count} sets were found; Robin keeps Batman's pairs against {forWhom}");
            s_packages[robin.Package] = false;
            return false;
        }
        pending = true;
        if (Count($"pending {robin.Package}", 3))
        {
            Log($"Robin's package {robin.Package}: not in memory yet ({forWhom}); queued for the next update, Robin keeps Batman's sets against this one for now");
        }
        QueueLoad(robin.Package, $"needed by {forWhom}");
        return false;
    }

    // The per-map load state follows the map (called from game calls and from OnTick, whichever sees it first).
    static void NoteMap()
    {
        var world = Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero;
        if (world == s_mapWorld)
        {
            return;
        }
        s_mapWorld = world;
        s_mapSince = Environment.TickCount64;
        s_loadedThisMap.Clear();
        s_queuedPackages.Clear();
        s_loadQueue.Clear();
    }

    static void QueueLoad(string package, string why)
    {
        if (s_queuedPackages.Add(package))
        {
            s_loadQueue.Enqueue((package, why));
        }
    }

    // OnTick: one queued package, loaded between frames (outside any game call).
    static void LoadNextQueued()
    {
        if (s_loadQueue.Count == 0)
        {
            return;
        }
        var (package, why) = s_loadQueue.Dequeue();
        LoadNow(package, why);
    }

    // Loads one Robin package file (logged before and after), once per map. Version 5: only from OnTick,
    // and never while another of this script's loads is running.
    static bool s_inLoad;
    static void LoadNow(string package, string why)
    {
        if (s_loadedThisMap.Contains(package))
        {
            return;
        }
        if (s_inLoad)
        {
            QueueLoad(package, why);
            return;
        }
        var file = FindPackageFile($"{package}_SF.upk") ?? FindPackageFile($"{package}.upk");
        if (file is null)
        {
            Log($"Robin's package {package}: no file {package}_SF.upk or {package}.upk under the DLC or CookedPCConsole folders; Robin keeps Batman's pairs");
            s_packages[package] = false;
            s_loadedThisMap.Add(package);
            return;
        }
        Log($"Robin's package {package} ({why}, {(Environment.TickCount64 - s_mapSince) / 1000.0:0.0} s into the map): loading {file} ...");
        var started = Environment.TickCount64;
        GameObject? loaded;
        s_inLoad = true;
        try
        {
            loaded = Game.LoadPackage(file);
        }
        finally
        {
            s_inLoad = false;
        }
        s_loadedThisMap.Add(package);
        Log($"Robin's package {package}: loaded in {Environment.TickCount64 - started} ms (package {(loaded is null ? "none" : loaded.Name.ToString())})");
    }

    // OnTick, once per map where player 2 is Robin: every Robin enemy-animation package of the mod, queued.
    static void QueuePreloads()
    {
        var files = new List<string>();
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var singlePlayer = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", ".."));
            var dlc = System.IO.Path.Combine(singlePlayer, "DLC");
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            if (Directory.Exists(dlc))
            {
                files.AddRange(Directory.EnumerateFiles(dlc, "Anim_Robin_TG*_Com_SF.upk", options).Take(20));
            }
        }
        catch (Exception e)
        {
            Log($"looking for Robin's enemy-animation packages failed: {e.Message}");
            return;
        }
        var names = new List<string>();
        foreach (var file in files)
        {
            var name = System.IO.Path.GetFileName(file);
            name = name[..^"_SF.upk".Length];
            s_files.TryAdd($"{name}_SF.upk", file);
            names.Add(name);
            QueueLoad(name, "loaded early in the map");
        }
        Log($"Robin's enemy-animation packages in the Robin mod ({names.Count}): {string.Join(", ", names)}; loaded between frames");
    }

    static readonly Dictionary<string, AnimSet?> s_sets = new(StringComparer.OrdinalIgnoreCase);

    // <package>.Code.<name>, else any animation set of that name inside that package.
    static AnimSet? FindSet(string package, string name, bool search = true)
    {
        var path = $"{package}.Code.{name}";
        if (s_sets.TryGetValue(path, out var cached) && cached is not null && cached.IsValid)
        {
            return cached;
        }
        var found = Game.FindObject<AnimSet>(path);
        if ((found is null || !found.IsValid) && search)
        {
            found = Game.FindObjects<AnimSet>().FirstOrDefault(a => a.IsValid && a.Name.ToString() == name && OutermostName(a) == package);
        }
        found = found is not null && found.IsValid ? found : null;
        if (found is not null)
        {
            s_sets[path] = found;
        }
        return found;
    }

    static string OutermostName(GameObject obj)
    {
        var current = obj;
        for (var depth = 0; depth < 16 && current.Outer is { } outer; depth++)
        {
            current = outer;
        }
        return current.Name.ToString();
    }

    // Kept for the whole session: out of the game's clean-up (AddToRoot), so a set in use cannot be freed.
    static void Keep(AnimSet set)
    {
        if (s_rooted.Add(set.Ptr))
        {
            set.AddToRoot();
        }
    }

    static void LogNames(AnimSet set)
    {
        var path = PathOf(set);
        if (!s_namesLogged.Add(path))
        {
            return;
        }
        try
        {
            var sequences = set.Sequences;
            var names = new List<string>();
            for (var i = 0; i < sequences.Count && i < 60; i++)
            {
                names.Add(sequences[i]?.SequenceName.ToString() ?? "none");
            }
            Log($"  set {path}: {sequences.Count} animations: {string.Join(", ", names)}{(sequences.Count > 60 ? ", ..." : "")}");
        }
        catch (Exception e)
        {
            Log($"  set {path}: animations not listed: {e.Message}");
        }
    }

    static readonly Dictionary<string, string?> s_files = new(StringComparer.OrdinalIgnoreCase);

    // The full path of a package file under SinglePlayer\DLC (all subfolders) or SinglePlayer\BMGame\CookedPCConsole.
    static string? FindPackageFile(string fileName)
    {
        if (s_files.TryGetValue(fileName, out var known))
        {
            return known;
        }
        string? found = null;
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var singlePlayer = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe) ?? ".", "..", ".."));
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            var dlc = System.IO.Path.Combine(singlePlayer, "DLC");
            if (Directory.Exists(dlc))
            {
                found = Directory.EnumerateFiles(dlc, fileName, options).FirstOrDefault();
            }
            var cooked = System.IO.Path.Combine(singlePlayer, "BMGame", "CookedPCConsole", fileName);
            if (found is null && File.Exists(cooked))
            {
                found = cooked;
            }
        }
        catch (Exception e)
        {
            Log($"looking for {fileName} failed: {e.Message}");
        }
        s_files[fileName] = found;
        return found;
    }

    // Enemies that registered before Robin was in slot 1: read their lists now (once per map).
    static void ScanWorld()
    {
        var world = Game.GetWorldInfo();
        if (world.Ptr == s_scannedWorld)
        {
            return;
        }
        s_scannedWorld = world.Ptr;
        var n = 0;
        for (var pawn = world.PawnList; pawn is not null && n < 1000; pawn = pawn.NextPawn, n++)
        {
            if (pawn is RPawnVillain enemy)
            {
                Prepare(enemy);
                if (enemy.CurrWeapon is { } weapon)
                {
                    Prepare(weapon);
                }
            }
        }
    }

    // ---------------------------------------------------------------- 2. Robin's pairs instead of Batman's

    [Redirect(typeof(RPawnPlayerCombat), nameof(RPawnPlayerCombat.AddPairedAnimset))]
    public static void AddPairedAnimsetRedirect(RPawnPlayerCombat self, AnimSet NewAnimSet, AnimSet NewCounterAnimSet, AnimSet NewTakedownAnimSet)
    {
        AnimSet? player = null;
        AnimSet? villain = null;
        try
        {
            if (NewAnimSet is not null && IsOurRobin(self))
            {
                var path = PathOf(NewAnimSet);
                if (!s_pairs.TryGetValue(path, out var robin) && NewAnimSet.Name.ToString().StartsWith("BM_", StringComparison.OrdinalIgnoreCase))
                {
                    ScanWorld();
                    s_pairs.TryGetValue(path, out robin);
                }
                if (robin.Player is not null && robin.Player.IsValid && robin.Villain is not null && robin.Villain.IsValid)
                {
                    player = robin.Player;
                    villain = robin.Villain;
                    if (Count("pair"))
                    {
                        Log($"{Who(self)} (Robin): given {PathOf(player)} + {PathOf(villain)} instead of {path} + {PathOf(NewCounterAnimSet)}");
                    }
                }
                else if (NewAnimSet.Name.ToString().StartsWith("BM_", StringComparison.OrdinalIgnoreCase) && s_keptLogged.Add(path))
                {
                    Log($"{Who(self)} (Robin) keeps {path} + {PathOf(NewCounterAnimSet)}: no Robin version known");
                }
            }
        }
        catch (Exception e)
        {
            Log($"AddPairedAnimset check failed: {e.Message}");
            player = null;
        }
        if (player is not null)
        {
            // the game's own function, with Robin's pair (its third set defaults to the enemy set)
            self.AddPairedAnimset(player, villain, null);
            return;
        }
        self.AddPairedAnimset(NewAnimSet, NewCounterAnimSet, NewTakedownAnimSet);
    }

    // ---------------------------------------------------------------- 3. ground takedown

    [Redirect(typeof(RCombatMove_BatmanFloorTakedown), nameof(RCombatMove_BatmanFloorTakedown.GetBatmanAnimSet))]
    public static AnimSet FloorGetBatmanAnimSetRedirect(RCombatMove_BatmanFloorTakedown self)
    {
        var result = self.GetBatmanAnimSet();
        try
        {
            if (IsOurRobin(self.Batman) && !self.IsUsingShockGlove && self.Target is { } enemy && Same(result, enemy.PlayerFloorTakedownAnimset)
                && RobinProperty(enemy, "PlayerFloorTakedownAnimset") is { } robin)
            {
                Moved(self, "ground takedown, player set", result, robin);
                return robin;
            }
        }
        catch (Exception e)
        {
            Log($"ground takedown (player set) check failed: {e.Message}");
        }
        return result;
    }

    [Redirect(typeof(RCombatMove_BatmanFloorTakedown), nameof(RCombatMove_BatmanFloorTakedown.GetTargetAnimSet))]
    public static AnimSet FloorGetTargetAnimSetRedirect(RCombatMove_BatmanFloorTakedown self)
    {
        var result = self.GetTargetAnimSet();
        try
        {
            if (IsOurRobin(self.Batman) && !self.IsUsingShockGlove && self.Target is { } enemy && Same(result, enemy.VillainFloorTakedownAnimset)
                && RobinProperty(enemy, "VillainFloorTakedownAnimset") is { } robin)
            {
                Moved(self, "ground takedown, enemy set", result, robin);
                return robin;
            }
        }
        catch (Exception e)
        {
            Log($"ground takedown (enemy set) check failed: {e.Message}");
        }
        return result;
    }

    // ---------------------------------------------------------------- 4. aerial attack

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.SetAnimsetsForTarget))]
    public static void AerialSetAnimsetsForTargetRedirect(RCombatMove_BatmanAerial self)
    {
        var robin = false;
        try
        {
            // the enemies' own aerial sets follow the attacker before the game reads them
            robin = IsOurRobin(self.Batman);
            var enemies = new List<RPawnVillain>();
            if (self.GetTarget() is { } current)
            {
                enemies.Add(current);
            }
            var list = self.TargetInfo;
            for (var i = 0; i < list.Count && i < 16; i++)
            {
                if (list[i].Pawn is { } listed && !enemies.Any(e => e.Ptr == listed.Ptr))
                {
                    enemies.Add(listed);
                }
            }
            foreach (var enemy in enemies)
            {
                Follow(enemy, "PlayerAerialAttackAnimset", robin, self.Batman, "aerial attack");
                Follow(enemy, "VillainAerialAttackAnimset", robin, self.Batman, "aerial attack");
                if (enemy.CurrWeapon is { } weapon)
                {
                    Follow(weapon, "PlayerAerialAttackAnimset", robin, self.Batman, "aerial attack (weapon)");
                    Follow(weapon, "VillainAerialAttackAnimset", robin, self.Batman, "aerial attack (weapon)");
                }
            }
        }
        catch (Exception e)
        {
            Log($"aerial attack (enemy sets) check failed: {e.Message}");
        }
        self.SetAnimsetsForTarget();
        try
        {
            if (!robin)
            {
                return;
            }
            var targets = self.TargetInfo; // 36-byte entries: the framework's step is right
            for (var i = 0; i < targets.Count && i < 16; i++)
            {
                var info = targets[i];
                if (info.Pawn is not { } enemy)
                {
                    continue;
                }
                var weapon = enemy.CurrWeapon;
                var before = $"{PathOf(info.BatmanAttackAnimset)} / {PathOf(info.TargetAttackAnimset)}";
                var changed = false;
                var attack = Aerial(info.BatmanAttackAnimset, enemy, weapon, "PlayerAerialAttackAnimset");
                if (attack is not null) { info.BatmanAttackAnimset = attack; changed = true; }
                var stagger = Aerial(info.BatmanStaggerAnimset, enemy, weapon, "PlayerAerialAttackAnimset");
                if (stagger is not null) { info.BatmanStaggerAnimset = stagger; changed = true; }
                var enemyAttack = Aerial(info.TargetAttackAnimset, enemy, weapon, "VillainAerialAttackAnimset");
                if (enemyAttack is not null) { info.TargetAttackAnimset = enemyAttack; changed = true; }
                var enemyStagger = Aerial(info.TargetStaggerAnimset, enemy, weapon, "VillainAerialAttackAnimset");
                if (enemyStagger is not null) { info.TargetStaggerAnimset = enemyStagger; changed = true; }
                if (changed)
                {
                    targets[i] = info;
                    if (Count("aerial"))
                    {
                        Log($"{Who(self.Batman)} (Robin): aerial attack on {NameOf(enemy)} ({ClassName(enemy)}): {before} -> {PathOf(info.BatmanAttackAnimset)} / {PathOf(info.TargetAttackAnimset)}");
                    }
                    AfterMove();
                }
            }
        }
        catch (Exception e)
        {
            Log($"aerial attack check failed: {e.Message}");
        }
    }

    // Robin's set for one aerial field, if the game put the weapon's or the enemy's own (Batman's) set there.
    static AnimSet? Aerial(AnimSet? current, RPawnVillain enemy, RBMWeapon? weapon, string property)
    {
        if (current is null)
        {
            return null;
        }
        if (weapon is not null && Same(current, OriginalValue(weapon, property)) && RobinProperty(weapon, property) is { } fromWeapon)
        {
            return Same(current, fromWeapon) ? null : fromWeapon;
        }
        if (Same(current, OriginalValue(enemy, property)) && RobinProperty(enemy, property) is { } fromEnemy)
        {
            return Same(current, fromEnemy) ? null : fromEnemy;
        }
        return null;
    }

    // ---------------------------------------------------------------- 5. beatdown

    [Redirect(typeof(RCombatMove_BatmanBeatdown), nameof(RCombatMove_BatmanBeatdown.GetStrikeAnimSet))]
    public static AnimSet BeatdownGetStrikeAnimSetRedirect(RCombatMove_BatmanBeatdown self)
    {
        var result = self.GetStrikeAnimSet();
        try
        {
            if (self.Target is { } enemy)
            {
                Follow(enemy, "BeatdownHitReactionAnimset", IsOurRobin(self.Batman), self.Batman, "beatdown");
            }
        }
        catch (Exception e)
        {
            Log($"beatdown check failed: {e.Message}");
        }
        return result;
    }

    // ---------------------------------------------------------------- 6. what the game chose (logging only)

    [Redirect(typeof(RCombatMove_BatmanBeatdown), nameof(RCombatMove_BatmanBeatdown.GetStrikeAnim))]
    public static FName BeatdownGetStrikeAnimRedirect(RCombatMove_BatmanBeatdown self)
    {
        var result = self.GetStrikeAnim();
        try
        {
            if (self.bIsFinalHit)
            {
                var who = Who(self.Batman);
                if (Count($"final {who}", 10))
                {
                    Log($"{who}: beatdown final hit {result} (strike set {PathOf(self.StrikeInfo.StrikeAnimSet)}, strike {self.StrikeInfo.StrikeAnimName}, enemy reaction {self.StrikeInfo.HitReactionAnimName} from {PathOf(self.Target?.BeatdownHitReactionAnimset)})");
                }
            }
        }
        catch (Exception e)
        {
            Log($"beatdown final hit logging failed: {e.Message}");
        }
        return result;
    }

    [Redirect(typeof(RCombatMove_BatmanComboTakedown), nameof(RCombatMove_BatmanComboTakedown.SetTakedownInfo))]
    public static bool ComboSetTakedownInfoRedirect(RCombatMove_BatmanComboTakedown self)
    {
        var result = self.SetTakedownInfo();
        try
        {
            var who = Who(self.Batman);
            if (Count($"combo {who}", 10))
            {
                ref var info = ref self.TakedownInfo;
                Log($"{who}: combo takedown ({(result ? "found" : "none found")}): {info.TakedownAnimName} from {PathOf(info.TakedownAnimset)}, enemy side {PathOf(info.TakedownTargetAnimset)}");
            }
        }
        catch (Exception e)
        {
            Log($"combo takedown logging failed: {e.Message}");
        }
        return result;
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.TryToStartAerialAttack))]
    public static void AerialTryToStartAerialAttackRedirect(RCombatMove_BatmanAerial self)
    {
        AerialReport(self, "TryToStartAerialAttack");
        self.TryToStartAerialAttack();
        WatchMove(self, "after TryToStartAerialAttack");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.AttackAnimStarted))]
    public static void AerialAttackAnimStartedRedirect(RCombatMove_BatmanAerial self, RAnimUtil.FTransitionId QueuedID)
    {
        AerialReport(self, "AttackAnimStarted");
        self.AttackAnimStarted(QueuedID);
        WatchMove(self, "after AttackAnimStarted");
    }

    // Version 3: every frame of an aerial attack, the animation queued on the attacker's and the enemy's pose
    // (logging only; the game's own Tick runs first, unchanged).
    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.Tick))]
    public static void AerialTickRedirect(RCombatMove_BatmanAerial self, float DeltaTime)
    {
        self.Tick(DeltaTime);
        WatchMove(self, "tick");
    }

    // The same check right after each step of the move (in case a state of the move has its own Tick).
    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.TryToStartAerialJump))]
    public static void AerialTryToStartAerialJumpRedirect(RCombatMove_BatmanAerial self)
    {
        self.TryToStartAerialJump();
        WatchMove(self, "after TryToStartAerialJump");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.JumpOnAnimStarted))]
    public static void AerialJumpOnAnimStartedRedirect(RCombatMove_BatmanAerial self, RAnimUtil.FTransitionId QueuedID)
    {
        self.JumpOnAnimStarted(QueuedID);
        WatchMove(self, "after JumpOnAnimStarted");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.JumpAnimStarted))]
    public static void AerialJumpAnimStartedRedirect(RCombatMove_BatmanAerial self, RAnimUtil.FTransitionId QueuedID)
    {
        self.JumpAnimStarted(QueuedID);
        WatchMove(self, "after JumpAnimStarted");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.JumpedOffThug))]
    public static void AerialJumpedOffThugRedirect(RCombatMove_BatmanAerial self, RAnimUtil.FTransitionId QueuedAnimID)
    {
        self.JumpedOffThug(QueuedAnimID);
        WatchMove(self, "after JumpedOffThug");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.QueueAttackJumpAnim))]
    public static void AerialQueueAttackJumpAnimRedirect(RCombatMove_BatmanAerial self)
    {
        self.QueueAttackJumpAnim();
        WatchMove(self, "after QueueAttackJumpAnim");
    }

    [Redirect(typeof(RCombatMove_BatmanAerial), nameof(RCombatMove_BatmanAerial.GotoAttackState))]
    public static void AerialGotoAttackStateRedirect(RCombatMove_BatmanAerial self)
    {
        self.GotoAttackState();
        WatchMove(self, "after GotoAttackState");
    }

    static void WatchMove(RCombatMove_BatmanAerial self, string step)
    {
        try
        {
            if (self.Batman is not { } player)
            {
                return;
            }
            var who = Who(player);
            if (s_counts.GetValueOrDefault($"queued {who}") >= QueuedLinesPerPlayer)
            {
                return;
            }
            var moveText = $"{ClassName(self)}, {step}";
            WatchQueued(who, player, "attacker", moveText);
            if (self.GetTarget() is { } target)
            {
                WatchQueued(who, target, $"enemy {NameOf(target)}", moveText);
            }
        }
        catch (Exception e)
        {
            if (Count("queued failed", 3))
            {
                Log($"aerial attack animation logging failed ({step}): {e.Message}");
            }
        }
    }

    static void WatchQueued(string who, RPawnCharacter pawn, string role, string step)
    {
        var config = pawn.Pose.CustomTransition;
        var anim = config.CustomFullBodyAnim;
        var id = anim?.Ptr ?? IntPtr.Zero;
        if (s_lastQueued.TryGetValue(pawn.Ptr, out var last) && last == id)
        {
            return;
        }
        if (s_lastQueued.Count > 200)
        {
            s_lastQueued.Clear();
        }
        s_lastQueued[pawn.Ptr] = id;
        if (!Count($"queued {who}", QueuedLinesPerPlayer))
        {
            return;
        }
        Log($"{who}: aerial attack ({step}), {role}: queued '{config.FullBodyAnim}' = {DescribeAnim(anim)}; pose transition '{pawn.Pose.TransitionName}'");
    }

    static string DescribeAnim(AnimSequence? anim)
    {
        if (anim is null)
        {
            return "no animation object";
        }
        return $"{PathOf(anim)} ({anim.SequenceLength:0.00} s, {anim.NumFrames} frames, {anim.CompressedByteStream.Count} bytes)";
    }

    // Robin's aerial set against Batman's: same-named animations, their length, frames and data (first 512 bytes).
    static void CompareSets(AnimSet robin, AnimSet batman)
    {
        if (!s_compared.Add((robin.Ptr, batman.Ptr)))
        {
            return;
        }
        try
        {
            var theirs = new Dictionary<string, AnimSequence>(StringComparer.OrdinalIgnoreCase);
            var batmanSequences = batman.Sequences;
            for (var i = 0; i < batmanSequences.Count && i < 200; i++)
            {
                if (batmanSequences[i] is { } sequence)
                {
                    theirs[sequence.SequenceName.ToString()] = sequence;
                }
            }
            var parts = new List<string>();
            var sameStart = 0;
            var robinSequences = robin.Sequences;
            for (var i = 0; i < robinSequences.Count && i < 60; i++)
            {
                if (robinSequences[i] is not { } mine)
                {
                    continue;
                }
                var name = mine.SequenceName.ToString();
                if (!theirs.TryGetValue(name, out var other))
                {
                    parts.Add($"{name} {Size(mine)} (Batman has none of that name)");
                    continue;
                }
                var start = FirstDifference(mine, other);
                if (start == "same")
                {
                    sameStart++;
                }
                parts.Add($"{name} Robin {Size(mine)} / Batman {Size(other)}, first 512 bytes {start}{(mine.Ptr == other.Ptr ? " (the very same object)" : "")}");
            }
            Log($"compare {PathOf(robin)} with {PathOf(batman)}: {sameStart} of {robinSequences.Count} start with the same data; {string.Join("; ", parts)}");
        }
        catch (Exception e)
        {
            Log($"compare {PathOf(robin)} with {PathOf(batman)} failed: {e.Message}");
        }
    }

    static string Size(AnimSequence anim) => $"{anim.SequenceLength:0.00} s/{anim.NumFrames} frames/{anim.CompressedByteStream.Count} bytes";

    static string FirstDifference(AnimSequence a, AnimSequence b)
    {
        var x = a.CompressedByteStream;
        var y = b.CompressedByteStream;
        var n = Math.Min(512, Math.Min(x.Count, y.Count));
        if (n == 0)
        {
            return "not compared (no data)";
        }
        for (var i = 0; i < n; i++)
        {
            if (x[i] != y[i])
            {
                return $"differ at byte {i}";
            }
        }
        return "same";
    }

    // What an aerial attack holds when its attack part starts (logging only, 10 lines each).
    static void AerialReport(RCombatMove_BatmanAerial self, string when)
    {
        try
        {
            var who = Who(self.Batman);
            if (!Count($"{when} {who}", 10))
            {
                return;
            }
            var text = new List<string>();
            var list = self.TargetInfo;
            for (var i = 0; i < list.Count && i < 4; i++)
            {
                var info = list[i];
                text.Add($"[{NameOf(info.Pawn)}: player {NameOf(info.BatmanAttackAnimset)}/{NameOf(info.BatmanStaggerAnimset)}, enemy {NameOf(info.TargetAttackAnimset)}/{NameOf(info.TargetStaggerAnimset)}]");
            }
            var target = self.GetTarget();
            Log($"{who}: aerial attack, {when}: list {string.Join(" ", text)}; target {NameOf(target)} holds player {PathOf(target?.PlayerAerialAttackAnimset)}, enemy {PathOf(target?.VillainAerialAttackAnimset)}; attack {self.bTriggerAerialAttack}, single jump-and-attack animation {self.bUseSingleJumpAndAttackAnim}");
        }
        catch (Exception e)
        {
            Log($"aerial attack logging failed: {e.Message}");
        }
    }

    static void Moved(RCombatMove_BatmanAttack move, string what, AnimSet? before, AnimSet after)
    {
        if (Count(what))
        {
            Log($"{Who(move.Batman)} (Robin): {what} {PathOf(before)} -> {PathOf(after)} (enemy {NameOf(move.Target)} {ClassName(move.Target)})");
        }
        AfterMove();
    }

    static void AfterMove()
    {
        if (!s_reportedAfterMove)
        {
            s_reportedAfterMove = true;
            s_reportAt = Environment.TickCount64 + 3000;
        }
    }

    public override void OnTick()
    {
        var now = Environment.TickCount64;
        if (now < s_nextPoll)
        {
            return;
        }
        s_nextPoll = now + 500;
        try
        {
            if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_world = IntPtr.Zero;
                return;
            }
            var world = Game.GetWorldInfo().Ptr;
            if (world != s_world)
            {
                s_world = world;
                s_swapped.Clear();
                s_lastQueued.Clear();
                s_reportAt = now + 20000;
            }
            NoteMap();
            if (s_preloadWorld != world && RobinComing())
            {
                s_preloadWorld = world;
                QueuePreloads();
            }
            LoadNextQueued();
            while (s_toCompare.Count > 0)
            {
                var (robin, batman) = s_toCompare.Dequeue();
                if (robin.IsValid && batman.IsValid)
                {
                    CompareSets(robin, batman);
                }
            }
            if (s_reportAt != 0 && now >= s_reportAt)
            {
                s_reportAt = 0;
                ReportPlayers();
            }
        }
        catch (Exception e)
        {
            Log($"update failed: {e.Message}");
        }
    }

    // Both players' paired lists, counted by set (all entry sizes are multiples of 4: the framework's step is right).
    static void ReportPlayers()
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < players.Count && i < 2; i++)
        {
            if (players[i]?.Actor?.Pawn is not RPawnPlayerCombat pawn)
            {
                continue;
            }
            try
            {
                var paired = new List<string>();
                var list = pawn.PairedAnimsets;
                for (var s = 0; s < list.Count && s < 400; s++)
                {
                    var name = PathOf(list[s]);
                    if (!paired.Contains(name))
                    {
                        paired.Add(name);
                    }
                }
                Log($"P{i + 1} ({ClassName(pawn)}): paired sets ({paired.Count} different): {string.Join(", ", paired)}");
                var counters = pawn.CounterList;
                var takedowns = pawn.TakedownList;
                var throws = pawn.ThrowList;
                var breaks = pawn.WeaponDestroyList;
                var strikes = pawn.AutoStrikeList;
                Log($"P{i + 1}: counters {Tally(counters.Count, k => counters[k].CounterAnimset)}; takedowns {Tally(takedowns.Count, k => takedowns[k].TakedownAnimset)}; throws {Tally(throws.Count, k => throws[k].ThrowAnimset)}; weapon breaks {Tally(breaks.Count, k => breaks[k].WeaponDestroyAnimset)}; auto strikes {Tally(strikes.Count, k => strikes[k].StrikeAnimSet)}");
            }
            catch (Exception e)
            {
                Log($"P{i + 1}: lists not readable: {e.Message}");
            }
        }
    }

    static string Tally(int count, Func<int, AnimSet?> setOf)
    {
        var tally = new Dictionary<string, int>();
        for (var k = 0; k < count && k < 2000; k++)
        {
            var key = NameOf(setOf(k));
            tally.TryGetValue(key, out var n);
            tally[key] = n + 1;
        }
        return $"{count} ({string.Join(", ", tally.Select(t => $"{t.Key} {t.Value}"))})";
    }

    // ---------------------------------------------------------------- safe raw reads of the lists

    static unsafe List<PairDef>? ReadDefs(IntPtr array)
    {
        if (!Readable(array, 12))
        {
            return null;
        }
        var data = *(IntPtr*)array;
        var count = *(int*)(array + 4);
        if (count < 0 || count > 64 || (count > 0 && !Readable(data, count * DefStride)))
        {
            return null;
        }
        var result = new List<PairDef>();
        for (var d = 0; d < count; d++)
        {
            var def = data + d * DefStride;
            var entry = new PairDef
            {
                Character = ReadFName(def),
                Package = ReadFString(def + 8),
                VillainSets = ReadFStringArray(def + 20),
                PlayerSets = ReadFStringArray(def + 32),
                Flags = *(int*)(def + 56),
            };
            var dynData = *(IntPtr*)(def + 44);
            var dynCount = *(int*)(def + 48);
            if (dynCount > 0 && dynCount <= 64 && Readable(dynData, dynCount * DynamicStride))
            {
                for (var i = 0; i < dynCount; i++)
                {
                    var item = dynData + i * DynamicStride;
                    entry.Properties.Add((ReadFName(item), ReadFString(item + 8), *(byte*)(item + 20)));
                }
            }
            result.Add(entry);
        }
        return result;
    }

    static unsafe delegate* unmanaged[Stdcall]<void*, void*, nuint, nuint> s_virtualQuery;

    // VirtualQuery: the whole range is committed, readable memory (not a guard page)
    static unsafe bool Readable(IntPtr address, int size)
    {
        if ((nuint)address < 0x10000 || size < 0)
        {
            return false;
        }
        if (s_virtualQuery == null)
        {
            var kernel32 = NativeLibrary.Load("kernel32.dll");
            s_virtualQuery = (delegate* unmanaged[Stdcall]<void*, void*, nuint, nuint>)NativeLibrary.GetExport(kernel32, "VirtualQuery");
        }
        var info = stackalloc byte[28]; // MEMORY_BASIC_INFORMATION (32-bit)
        var current = (nuint)address;
        var end = current + (nuint)Math.Max(size, 1);
        for (var regions = 0; current < end && regions < 16; regions++)
        {
            if (s_virtualQuery((void*)current, info, 28) == 0)
            {
                return false;
            }
            var regionBase = *(nuint*)info;
            var regionSize = *(nuint*)(info + 12);
            var state = *(uint*)(info + 16);
            var protect = *(uint*)(info + 20);
            if (state != 0x1000 || (protect & 0xEE) == 0 || (protect & 0x100) != 0)
            {
                return false;
            }
            current = regionBase + regionSize;
        }
        return current >= end;
    }

    static unsafe string ReadFString(IntPtr p)
    {
        if (!Readable(p, 12))
        {
            return "?";
        }
        var data = *(IntPtr*)p;
        var num = *(int*)(p + 4);
        if (data == IntPtr.Zero || num <= 0)
        {
            return "";
        }
        if (num > 1024 || !Readable(data, num * 2))
        {
            return "?";
        }
        return Marshal.PtrToStringUni(data, num - 1);
    }

    static unsafe List<string> ReadFStringArray(IntPtr array)
    {
        var parts = new List<string>();
        if (!Readable(array, 12))
        {
            return parts;
        }
        var data = *(IntPtr*)array;
        var count = *(int*)(array + 4);
        if (count <= 0 || count > 64 || !Readable(data, count * 12))
        {
            return parts;
        }
        for (var i = 0; i < count; i++)
        {
            parts.Add(ReadFString(data + i * 12));
        }
        return parts;
    }

    // An FName (index, number), checked against the game's name table before it is turned into text
    static unsafe string ReadFName(IntPtr p)
    {
        if (!Readable(p, 8))
        {
            return "?";
        }
        var index = *(int*)p;
        var number = *(int*)(p + 4);
        var names = (int*)MemUtil.GetPointer(GNamesOffset);
        var nameData = (int*)names[0];
        var nameCount = names[1];
        if (index < 0 || index >= nameCount || number < 0 || number > 1000 || nameData[index] == 0)
        {
            return $"?({index})";
        }
        return new FName(index) { Number = number }.ToString();
    }

    // ---------------------------------------------------------------- names

    static bool Same(GameObject? a, GameObject? b) => a is not null && b is not null && a.Ptr == b.Ptr;

    static string ClassName(GameObject? obj) => obj?.Class is { } cls ? cls.Name.ToString() : "none";

    static string PathOf(GameObject? obj)
    {
        if (obj is null)
        {
            return "none";
        }
        try
        {
            return obj.GetPathName();
        }
        catch (Exception)
        {
            return "?";
        }
    }

    static string NameOf(GameObject? obj)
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
