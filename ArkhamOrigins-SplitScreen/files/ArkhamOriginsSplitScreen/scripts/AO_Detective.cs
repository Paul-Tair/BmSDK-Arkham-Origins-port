using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using BmSDK;
using BmSDK.BmGame;
using BmSDK.Engine;
using Mat4 = System.Numerics.Matrix4x4;
using Vec3 = System.Numerics.Vector3;

// Arkham Origins split-screen project - detective mode, step 8 (test 37): highlights with two players.
//
// Test 36 found why nothing is highlighted with two players. The script function
// RForensicsInvestigator.DrawHUD (test 36 dump) is:
//     if (class'Engine'.static.IsSplitScreen()) return;
//     if (!RPC.IsDetectiveModeJammed()) DrawHUDNative(H, RPC);
// so in split screen the game never runs its highlight update (counted: 0 calls with two players,
// 404 in 5 s alone, with every one of its own conditions met). The vantage point's own answer was
// "highlight" for each player. And RPlayerController.DrawHUD (same dump) calls, every frame, for a
// player NOT in detective mode (his forensics device not in filter mode):
//     ForensicsInvestigator.TurnOffInvestigateHighlight(self)
// which (C++, + 0x8C10A0) switches off the highlight of every actor in the shared list.
//
// What version 7 changes (part 5):
//   - RForensicsInvestigator.DrawHUD is replaced, with two players, by the same code without the
//     split-screen test: DrawHUDNative(H, RPC) unless that player's detective mode is jammed;
//   - TurnOffInvestigateHighlight is skipped (a hook on + 0x8C10A0) while another player's forensics
//     device is in filter mode, so a player outside detective mode no longer switches off, every
//     frame, what the other player's update switched on; when nobody is in detective mode it runs as
//     the game's own;
//   - when both players are in detective mode, the actors' own answers for each player are compared
//     once a second; if any actor answers differently for the two players, only player 1's update
//     runs (otherwise the two updates would switch that actor on and off every frame); logged;
//   - logged every 5 s while a player is in detective mode: the updates run and skipped, the
//     switch-offs run and skipped, the answers that differ, how many listed actors are highlighted,
//     and how often the nearest vantage point's highlight changed.
//
// Test 35: both players looked right in detective mode. Vantage points: alone, the nearest vantage
// point was highlighted (its materials swapped to xrayHighlight_Gargoyle_INST) and 81 of the 186
// actors in the game's highlight list (RGameRI.XRayActorList) were; with two players, 0 of 196, for
// either player, although both conditions logged so far were met. So with two players the game's
// highlight update does not highlight anything at all, not only vantage points.
//
// The highlight update is a C++ function of RForensicsInvestigator (one per player controller,
// RPlayerController.ForensicsInvestigator): BatmanOrigins.exe + 0x8CD9B0, thiscall (this, HUD, player
// controller), "ret 8"; probably reached through the C++ function DrawHUDNative (an exec thunk next to
// the class's other functions, + 0x88DBB0, calls this slot), which script calls while the HUD is drawn. It returns at once if: the controller has no pawn
// or the pawn no inventory manager (+0x3C0); the forensics device (+0x990) has bit 0x800 of +0x1D4
// (bDisableForensicHUDText); the HUD movie (+0x6B4) has a RobotScanMovie (+0x288); or the HUD's
// Canvas (+0x410) has no canvas to draw on (+0x64). Then, for each actor of the list, it asks the
// actor (its C++ function at vtable +0x1D4, given the controller) and calls the script event
// SetInvestigateHighlighted(highlight material, On) to switch its highlight on or off.
//
// What version 6 adds (part 5, logging only; nothing in the game is changed):
//   - a hook on the highlight update that counts its calls for each player and notes, for each
//     player, which of the conditions above hold the first time in each 5 s;
//   - counts of the script functions on the way there (RHUD.PostRender, RHUD.DrawHUD,
//     RHUD.ShouldDrawHUD and its answers, RPlayerController.DrawHUD, RForensicsInvestigator.DrawHUD),
//     for each player, logged every 5 s while a player is in detective mode;
//   - once a second while a player is in detective mode near a vantage point: the vantage point's own
//     answer (vtable +0x1D4) for that player, which the highlight update uses.
//
// Test 34: the per-player hiding list (PlayerController.HiddenActors) did not keep a player's own
// overlay out of his view: both players saw both overlays. The game deletes its x-ray mask meshes when a
// player leaves detective mode and makes new ones each time he enters it; version 4 then read the
// deleted ones, which failed every frame, and that stopped all overlay parts from following the
// body (the dark silhouette floated above the body, the green parts were left at the crouching or
// standing height). Standing, the green skin sat exactly on the real body, which is drawn in
// detective mode too, and the two flickered over each other (green speckles on a dark body).
//
// What version 5 changes in part 1 (decided with the user: each player sees both overlays):
//   - no per-player hiding any more (no HiddenActors, no silhouette copies);
//   - the game's x-ray mask meshes (the dark silhouettes) are hidden while two players play: checked
//     every frame, as the game makes new ones each time a player enters detective mode;
//   - each character's own skeletal parts (head and body, cape, zip line) get bXrayNoSee, so the
//     engine leaves them out of detective-mode views only (as it does for x-ray-no-see objects) and
//     draws them normally in the other views; bUpdateSkelWhenNotRendered is set on them so their
//     animation goes on when both players are in detective mode (the overlay copies their bones);
//     both are set back when the overlay is removed; the component is re-registered (ForceUpdate) so
//     the engine takes the flag over;
//   - the cape gets a green skin copy too, following the cape's own bones;
//   - each overlay part is shown or hidden with the part it copies (and hidden with the character);
//   - one part failing no longer stops the others from following the body.
//
// Test 33: the overlays (version 3, drawn in the foreground group) were not seen in detective mode,
// except as a green body while a player glided or grappled (then the game draws its detective view
// differently: the log shows that player's LocalPlayer x-ray off, detective on, filter
// DPPE_Distortion). The foreground group is evidently not drawn in the normal detective-mode view.
// In test 32 the skeleton in the x-ray group (SDPG_HighlightXray) was drawn, but hidden inside the
// dark x-ray mask meshes, which the game adds to each player in the same group (bOnlyXraySee,
// SDPG_HighlightXray, material V2_Batman_Xray_Mask_Mat; the log lists them).
//
// What version 4 changes in part 1:
//   - the overlay parts are drawn in the x-ray group again (SDPG_HighlightXray);
//   - each player's x-ray mask meshes are copied onto a second helper actor of his (same meshes, same
//     materials, same group, following the same body parts), which is put in the OTHER player's
//     PlayerController.HiddenActors, and the game's own mask meshes are hidden (SetHidden, checked
//     every frame). So a player still sees himself as the dark silhouette, as in the game, while the
//     other player sees him without it: his normal body with the green skeleton and see-through green
//     skin over it. The game's mask meshes are shown again when the overlays are removed (F1, player 2
//     leaving, a new character);
//   - logging: each mask copied (and its parent for the animation); the nearest vantage point's
//     investigate-highlight flag (bCurrentInvestigateHightlighted), how many actors of the game's
//     highlight list are highlighted, and the two conditions of the game's highlight update that can
//     be read (the forensics device's bDisableForensicHUDText, the HUD's RobotScanMovie).
//
// Version 3 notes:
// Test 32: the green skeletons sat exactly on each player (the engine's transforms of skeleton and
// body matched to 0.0 units and degrees, and all 86 bones matched), the switch-off fix worked, and
// enemies near player 2 no longer vanished (the x-ray fade was worked out from player 2 tens of
// thousands of times a minute). But the skeletons were hard to see: in detective mode the game
// draws each player as a dark silhouette (its x-ray mask meshes) in the same draw group as the
// skeleton, so the skeleton was hidden inside the body except at the head and feet. An enemy also
// shows a see-through coloured skin around its skeleton (its body parts are drawn in the x-ray group
// only in detective-mode views, bHighlightXrayDepthPriorityGroupInXray, with their normal
// materials), which the players do not have.
//
// What this version changes in part 1 (parts 2 to 4 as in version 2):
//   - each player's green overlay sits on a small helper actor of its own (an empty
//     DynamicSMActor_Spawnable spawned at the character, without collision, hard-attached to it), not
//     on the character itself;
//   - that helper actor is put in the player's own PlayerController.HiddenActors, so a player does not
//     see his own overlay: the game leaves out, in each player's view, the parts of the actors in
//     his HiddenActors list (LocalPlayer view set-up, BatmanOrigins.exe + 0x3D4C34);
//   - the overlay is the green skeleton plus a green see-through skin: a copy of each visible body
//     part of the character (cape left out, as it may be cloth) with every material slot set to a
//     green copy of the game's x-ray skin material (VFX_Forensics.xray.xraySkin_general_INST, or its
//     parent xraySkin_MASTER), following the part's animation;
//   - all overlay parts are drawn in the foreground group (SDPG_Foreground), after the x-ray group,
//     so the dark silhouettes no longer cover them; they show only in detective-mode views
//     (bOnlyXraySee), probably through walls too, which helps to find each other;
//   - placement: each overlay part is lined up with its body part from the engine's world transforms
//     (overlay placement = R x P x Lo^-1 x Lb x P^-1, P = the overlay's parent transform), then
//     follows changes in the placement of the character's main mesh (crouching moves it by 40
//     units); checked once and logged; the bones are compared once when the part has been drawn.
//   - the logging adds every part of each character the first time a player uses detective mode,
//     and the vantage point nearest each player in detective mode, with all its parts, whenever its
//     parts change.
// Version 8 (after test 49): the F1 on/off switch is removed. It was for comparing detective mode with and
// without this script (tests 31-33); after test 49 it was pressed by mistake at the main menu and left the
// script off for a whole session (no green player skeletons, enemies near player 2 not shown). The script is
// now always on; nothing else changed. (The note on F1 above describes versions up to 7.)
//
// Version 9 (2.0, players 3 and 4): every part above that was written for "both players" now covers all local
// players (up to 4): each player gets the green skeleton and see-through skin (everyone sees everyone's); the
// game's dark x-ray silhouettes are hidden on all of them; an enemy's x-ray fade is worked out from whichever
// player is nearest to it (the game's main controller, RGameInfo.CachedPC, is that player's for the one call);
// an enemy counts as visible for x-ray when any extra player is within its visibility distance; a player outside
// detective mode does not switch off the highlights while any other player is in detective mode; when player 1
// and another player are both in detective mode and some listed actor answers differently for them, only player
// 1's highlight update runs (as with two). In the counts that are logged every 5 s, "P2" now means players 2-4.
//
// Version 10 (test 13: in Deathstroke's detective mode the enemies glowed but had no skeleton): see
// SetForensicsRenderTypeRedirect. Deathstroke's own device switches the enemies' skeletons off for everyone
// (GRI.bIsDeathStrokePlayer); with two or more players that flag is cleared again, so the skeletons stay.
[Script]
public class AO_Detective : Script
{
    const int PollMs = 250;
    const int LogLimit = 700;
    const int MaxPlayers = 4;
    const string SkeletonMeshPath = "Skeletons.Mesh.Joker_Thug_Skeleton_Skin";
    const string SkinMaterialPath = "VFX_Forensics.xray.xraySkin_general_INST";
    const string SkinMasterPath = "VFX_Forensics.xray.xraySkin_MASTER";
    const Scene.ESceneDepthPriorityGroup OverlayGroup = Scene.ESceneDepthPriorityGroup.SDPG_HighlightXray;

    static readonly bool s_enabled = true; // version 8: always on (the F1 switch is gone)
    static bool s_inMap;
    static int s_logs;
    static long s_nextPoll;
    static IntPtr s_world;

    public override void Main()
    {
        Debug.Log("AO_Detective v10: loaded (up to 4 players; enemies keep their x-ray skeletons when Deathstroke or Bruce Wayne uses detective mode; detective-mode highlights such as vantage points with several players; detective mode with several players: every player is shown as a green skeleton with a see-through green skin in detective-mode views, the characters themselves and their dark silhouettes left out there; one player leaving detective mode does not switch off the other's; enemies' x-ray fade and visibility worked out from the nearer player; vantage-point and component logging)");
        InstallHooks();
    }

    static void Log(string text)
    {
        if (s_logs >= LogLimit)
        {
            return;
        }
        s_logs++;
        Debug.Log($"AO_Detective: {text}");
    }

    public override void OnTick()
    {
        // every frame: the two players for the hooks (part 3), and the overlays following the bodies
        UpdateHookPlayers();
        FollowBodies();
        CountVantageChanges();

        var now = Environment.TickCount64;
        if (now < s_nextPoll)
        {
            return;
        }
        s_nextPoll = now + PollMs;
        try
        {
            if (Game.GetGameInfo() is not RGameInfo gi || gi.IsFrontend())
            {
                s_inMap = false;
                ForgetMap();
                return;
            }
            s_inMap = true;
            var world = Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero;
            if (world != s_world)
            {
                ForgetMap();
                s_world = world;
            }
            WatchFlags(now);
            if (!s_enabled)
            {
                return;
            }
            UpdateOverlays(now);
        }
        catch (Exception e)
        {
            Log($"update failed: {e.Message}");
        }
    }

    // A new map: the old pawns, helper actors and components are gone; nothing of them is touched again
    static void ForgetMap()
    {
        s_world = IntPtr.Zero;
        s_overlays.Clear();
        s_failedPawns.Clear();
        s_skeletonMesh = null;
        s_skinParent = null; // the green materials are kept (rooted) for the next map
    }

    // ---------------------------------------------------------------- 1. green overlays on both players

    sealed class OverlayPart
    {
        public SkeletalMeshComponent Component = null!;
        public SkeletalMeshComponent Reference = null!; // the body part it copies
        public string Label = "";
        public int Stage = -1;     // -1 = wait one update, 0 = place it, 1 = check the placement, 2 = placed
        public int Placements;
        public int Waits;
        public bool BonesChecked;
        public Mat4? Offset;       // K: overlay placement = K x placement of the character's main mesh
    }

    sealed class PlayerOverlay
    {
        public Pawn Pawn = null!;
        public PlayerController Controller = null!;
        public int Player;
        public Actor Holder = null!;
        public readonly List<OverlayPart> Parts = new();
        public readonly List<BodyFlags> Bodies = new();       // the character's own parts, left out of detective-mode views
        public readonly HashSet<IntPtr> HiddenMasks = new();  // the game's x-ray mask meshes this script hid
        public int Failures;
        public Vec3 MeshTranslation;
        public Rotator MeshRotation;
        public int Follows;
    }

    sealed class BodyFlags
    {
        public SkeletalMeshComponent Component = null!;
        public string Name = "";
        public bool OldXrayNoSee;
        public bool OldUpdateWhenNotRendered;
    }

    static readonly Dictionary<IntPtr, PlayerOverlay> s_overlays = new(); // pawn -> its overlay
    static readonly HashSet<IntPtr> s_failedPawns = new();
    static SkeletalMesh? s_skeletonMesh;
    static MaterialInterface? s_skinParent;
    static MaterialInstanceConstant? s_boneGreen, s_skinGreen;
    static long s_nextMeshSearch;
    static bool s_reportedNoMesh;
    static readonly long[] s_xraySince = new long[MaxPlayers]; // when each player last turned x-ray on (0 = off)

    static void UpdateOverlays(long now)
    {
        var players = Game.GetEngine().GamePlayers;
        for (var i = 0; i < MaxPlayers; i++)
        {
            var on = i < players.Count && players[i].IsXrayEnabled;
            if (!on)
            {
                s_xraySince[i] = 0;
            }
            else if (s_xraySince[i] == 0)
            {
                s_xraySince[i] = now;
            }
        }
        if (players.Count < 2)
        {
            if (s_overlays.Count > 0)
            {
                RemoveAllOverlays(); // the other players left
            }
            return; // alone: nothing to find
        }
        if (s_skeletonMesh is null)
        {
            if (now < s_nextMeshSearch)
            {
                return;
            }
            s_nextMeshSearch = now + 5000;
            s_skeletonMesh = Game.FindObject<SkeletalMesh>(SkeletonMeshPath);
            if (s_skeletonMesh is null)
            {
                if (!s_reportedNoMesh)
                {
                    s_reportedNoMesh = true;
                    Log($"overlays: {SkeletonMeshPath} is not loaded here; looking again every 5 s");
                }
                return;
            }
            s_skinParent = Game.FindObject<MaterialInterface>(SkinMaterialPath) ?? Game.FindObject<MaterialInterface>(SkinMasterPath);
            Log($"overlays: skeleton {SkeletonMeshPath} ({DescribeMaterials(s_skeletonMesh)}); skin material {(s_skinParent is null ? "NOT FOUND (no see-through skin)" : s_skinParent.GetPathName())}");
        }

        // pawns that are no longer a player's (a respawn makes a new pawn): their helper actor goes
        foreach (var key in s_overlays.Keys.ToList())
        {
            var stillPlayer = false;
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i].Actor?.Pawn is { } pawn && pawn.Ptr == key)
                {
                    stillPlayer = true;
                }
            }
            if (!stillPlayer)
            {
                RemoveOverlay(s_overlays[key], "the character is no longer a player's");
                s_overlays.Remove(key);
            }
        }

        for (var i = 0; i < players.Count && i < MaxPlayers; i++)
        {
            var controller = players[i].Actor;
            var pawn = controller?.Pawn;
            if (controller is null || pawn is null || pawn.Mesh is null || s_overlays.ContainsKey(pawn.Ptr) || s_failedPawns.Contains(pawn.Ptr))
            {
                continue;
            }
            var overlay = AddOverlay(pawn, controller, i);
            if (overlay is not null)
            {
                s_overlays[pawn.Ptr] = overlay;
            }
            else
            {
                s_failedPawns.Add(pawn.Ptr); // not tried again for this character
            }
        }

        foreach (var overlay in s_overlays.Values)
        {
            foreach (var part in overlay.Parts)
            {
                try
                {
                    Place(overlay, part, now);
                }
                catch (Exception e)
                {
                    part.Stage = 2;
                    part.BonesChecked = true;
                    Log($"overlays: placing P{overlay.Player + 1}'s {part.Label} failed: {e.Message}");
                }
            }
        }
    }

    static PlayerOverlay? AddOverlay(Pawn pawn, PlayerController controller, int playerIndex)
    {
        Actor? holder = null;
        try
        {
            holder = pawn.Spawn(DynamicSMActor_Spawnable.StaticClass(), pawn, default, pawn.Location, pawn.Rotation, null, true);
            if (holder is null)
            {
                Log($"overlays: the helper actor for P{playerIndex + 1} could not be spawned; no overlay");
                return null;
            }
            holder.SetCollision(false, false, false);
            holder.SetHardAttach(true);
            holder.SetBase(pawn);
            var overlay = new PlayerOverlay { Pawn = pawn, Controller = controller, Player = playerIndex, Holder = holder };

            // the skeleton, following the main mesh
            var skeleton = NewPart(holder, s_skeletonMesh!, pawn.Mesh);
            GreenBones(skeleton);
            overlay.Parts.Add(new OverlayPart { Component = skeleton, Reference = pawn.Mesh, Label = "skeleton" });

            // a see-through green skin over each visible body part
            var partsText = new StringBuilder();
            var player = pawn as RPawnPlayer;
            var components = pawn.AllComponents;
            for (var c = 0; c < components.Count; c++)
            {
                if (components[c] is not SkeletalMeshComponent part || part.SkeletalMesh is null)
                {
                    continue;
                }
                var meshName = Name(part.SkeletalMesh);
                var reason = part.bOnlyXraySee ? "detective-mode only"
                    : IsMask(part, player) ? "x-ray mask"
                    : s_skinParent is null ? "no skin material"
                    : "";
                partsText.Append(partsText.Length > 0 ? ", " : "").Append(reason.Length == 0 ? meshName : $"{meshName} (left out: {reason})");
                if (reason.Length > 0)
                {
                    continue;
                }
                // the cape follows its own (simulated) bones, as the game's own x-ray mask of the cape does
                var animParent = part is RCapeSkeletalMeshComponent ? part : (part.ParentAnimComponent ?? part);
                var skin = NewPart(holder, part.SkeletalMesh, animParent);
                var slots = Math.Max(part.SkeletalMesh.Materials.Count, part.Materials.Count);
                var green = s_skinGreen ??= MakeGreen(s_skinParent, "SkinColour", 0.05f, 0.9f, 0.15f, 0.6f);
                for (var slot = 0; slot < slots && green is not null; slot++)
                {
                    skin.SetMaterial(slot, green);
                }
                skin.Translation = part.Translation;
                skin.Rotation = part.Rotation;
                skin.Scale = part.Scale;
                skin.Scale3D = part.Scale3D;
                overlay.Parts.Add(new OverlayPart { Component = skin, Reference = part, Label = $"skin of {meshName}" });
                skin.SetHidden(part.HiddenGame);
            }
            overlay.MeshTranslation = pawn.Mesh.Translation;
            overlay.MeshRotation = pawn.Mesh.Rotation;
            var bodies = LeaveBodyOutOfXray(overlay, player);
            Log($"overlays: P{playerIndex + 1} ({pawn.GetPathName()}): helper actor {Name(holder)}, {overlay.Parts.Count} overlay parts, group {OverlayGroup}, shown to both players; character's parts: {partsText}; left out of detective-mode views: {bodies}");
            return overlay;
        }
        catch (Exception e)
        {
            Log($"overlays: adding P{playerIndex + 1}'s failed: {e.Message}");
            try
            {
                if (holder is not null)
                {
                    holder.Destroy();
                }
            }
            catch (Exception)
            {
            }
            return null;
        }
    }

    // A component on the helper actor that copies the bones of 'animParent'
    static SkeletalMeshComponent NewPart(Actor holder, SkeletalMesh mesh, SkeletalMeshComponent animParent, Scene.ESceneDepthPriorityGroup group = OverlayGroup)
    {
        var component = GameObject.ConstructObject<SkeletalMeshComponent>(holder);
        component.SetSkeletalMesh(mesh);
        component.bOnlyXraySee = true;
        component.DepthPriorityGroup = group;
        component.CastShadow = false;
        component.bCastDynamicShadow = false;
        component.bUpdateSkelWhenNotRendered = false;
        component.bTransformFromAnimParent = 0; // its own placement is used; Place() lines it up
        component.Translation = animParent.Translation;
        component.Rotation = animParent.Rotation;
        component.Scale = animParent.Scale;
        component.Scale3D = animParent.Scale3D;
        holder.AttachComponent(component);
        component.SetParentAnimComponent(animParent);
        return component;
    }

    static bool IsMask(SkeletalMeshComponent part, RPawnPlayer? player)
    {
        if (player is null)
        {
            return false;
        }
        var mask = player.XrayMaskMaterial;
        var maskCape = player.XrayMaskMaterialCape;
        var materials = part.Materials;
        for (var i = 0; i < materials.Count; i++)
        {
            var material = materials[i];
            if (material is not null && ((mask is not null && material.Ptr == mask.Ptr) || (maskCape is not null && material.Ptr == maskCape.Ptr)))
            {
                return true;
            }
        }
        return false;
    }

    // Lines an overlay part up with its body part from the engine's world transforms:
    //   LocalToWorld = (mesh part) x R x P   (row vectors; R = Translation/Rotation/Scale, P = parent)
    // so the overlay matches the body part when  R' = R x P x Lo^-1 x Lb x P^-1.
    // K = R' x Rm^-1 (Rm = the character's main mesh placement) lets it follow changes of Rm.
    static void Place(PlayerOverlay overlay, OverlayPart part, long now)
    {
        var component = part.Component;
        var reference = part.Reference;
        var mesh = overlay.Pawn.Mesh;
        if (mesh is null)
        {
            return;
        }
        if (part.Stage < 0)
        {
            part.Stage = 0;
            return;
        }
        var who = $"P{overlay.Player + 1}'s {part.Label}";
        if (part.Stage == 0)
        {
            if (!WorldAndParent(component, out var lo, out var parent, out var parentNote) || !WorldAndParent(reference, out var lb, out _, out _))
            {
                if (part.Waits++ < 8)
                {
                    return; // not worked out yet: tried again at the next update (2 s at most)
                }
                part.Stage = 2;
                Log($"overlays: {who}: the engine's transforms are not usable ({parentNote}); placement left as it is");
                return;
            }
            if (!Mat4.Invert(lo, out var loInverse) || !Mat4.Invert(parent, out var parentInverse) || !Mat4.Invert(RelativeMatrix(mesh), out var meshInverse))
            {
                part.Stage = 2;
                Log($"overlays: {who}: a transform cannot be inverted; placement left as it is");
                return;
            }
            var correction = parent * loInverse * lb * parentInverse; // in the parent's space
            var wanted = RelativeMatrix(component) * correction;
            var applied = ApplyRelative(component, wanted, out var applyNote);
            part.Placements++;
            part.Stage = 1;
            if (applied)
            {
                part.Offset = wanted * meshInverse;
            }
            Log($"overlays: {who}: placement correction {Describe(correction)}{(parentNote.Length > 0 ? $" ({parentNote})" : "")}; "
                + (applied ? $"placed at {component.Translation} / {component.Rotation}; {applyNote}" : $"not applied: {applyNote}"));
            return;
        }
        if (part.Stage == 1)
        {
            if (WorldAndParent(component, out var lo, out _, out _) && WorldAndParent(reference, out var lb, out _, out _))
            {
                var offset = Vec3.Distance(lo.Translation, lb.Translation);
                var angle = AxisAngle(lo, lb);
                var good = offset < 2f && angle < 2f;
                Log($"overlays: {who}: placement check: {offset:0.0} units and {angle:0.0} degrees from the body ({(good ? "lined up" : "not lined up")})");
                if (!good && part.Placements < 2)
                {
                    part.Stage = 0;
                    return;
                }
            }
            part.Stage = 2;
            return;
        }
        // Stage 2: compare the bones once, the first time the part has just been drawn (its bones
        // are updated only when it is drawn, in the other player's detective-mode view)
        if (part.BonesChecked)
        {
            return;
        }
        var world = Game.GetWorldInfo();
        if (world is null || world.TimeSeconds - component.LastRenderTime > 0.3f)
        {
            return;
        }
        part.BonesChecked = true;
        var pairs = BonePairs(component, reference, out var mapped, out var total);
        if (pairs.Count == 0)
        {
            Log($"overlays: {who}: bone check: no bones in common ({total} bones)");
            return;
        }
        var worst = 0f;
        var worstName = "";
        var sum = 0f;
        foreach (var (name, a, b) in pairs)
        {
            var d = Vec3.Distance(a, b);
            sum += d;
            if (d > worst)
            {
                worst = d;
                worstName = name;
            }
        }
        Log($"overlays: {who}: bone check (drawn): {mapped} of {total} bones in common; apart by {sum / pairs.Count:0.0} units on average, at most {worst:0.0}{(worstName.Length > 0 ? $" ({worstName})" : "")}");
    }

    // Every frame, for each overlay: the game's x-ray masks stay hidden, each overlay part is shown or
    // hidden with the part it copies, and if the game changed the main mesh's placement (crouching),
    // the overlay follows. A failure stops only that overlay's work for this frame.
    static void FollowBodies()
    {
        if (!s_enabled || !s_inMap || s_overlays.Count == 0)
        {
            return;
        }
        if ((Game.GetWorldInfo()?.Ptr ?? IntPtr.Zero) != s_world)
        {
            return; // a new map: the 250 ms update forgets the old overlays first
        }
        foreach (var overlay in s_overlays.Values)
        {
            if (overlay.Player >= MaxPlayers || s_playerPawns[overlay.Player] != overlay.Pawn.Ptr || !overlay.Pawn.IsValid)
            {
                continue;
            }
            try
            {
                KeepMasksHidden(overlay);
                var characterHidden = overlay.Pawn.bHidden;
                foreach (var part in overlay.Parts)
                {
                    if (!part.Reference.IsValid || !part.Component.IsValid)
                    {
                        continue;
                    }
                    var hide = characterHidden || part.Reference.HiddenGame;
                    if (part.Component.HiddenGame != hide)
                    {
                        part.Component.SetHidden(hide);
                    }
                }
                var mesh = overlay.Pawn.Mesh;
                if (mesh is null)
                {
                    continue;
                }
                var translation = mesh.Translation;
                var rotation = mesh.Rotation;
                if (translation == overlay.MeshTranslation && rotation == overlay.MeshRotation)
                {
                    continue;
                }
                overlay.MeshTranslation = translation;
                overlay.MeshRotation = rotation;
                var meshRelative = RelativeMatrix(mesh);
                foreach (var part in overlay.Parts)
                {
                    if (part.Offset is { } offset && part.Component.IsValid)
                    {
                        ApplyRelative(part.Component, offset * meshRelative, out _);
                    }
                }
                if (overlay.Follows++ < 3)
                {
                    Log($"overlays: P{overlay.Player + 1}: the main mesh's placement changed ({translation} / {rotation}); the overlay followed");
                }
            }
            catch (Exception e)
            {
                if (overlay.Failures++ < 5)
                {
                    Log($"overlays: P{overlay.Player + 1}'s overlay update failed this frame: {e.Message}");
                }
            }
        }
    }

    // The game's x-ray mask meshes (dark silhouettes; it makes new ones each time a player enters
    // detective mode): hidden as soon as they appear
    static void KeepMasksHidden(PlayerOverlay overlay)
    {
        var components = overlay.Pawn.AllComponents;
        for (var c = 0; c < components.Count; c++)
        {
            if (components[c] is SkeletalMeshComponent mask && mask.bOnlyXraySee && !mask.HiddenGame)
            {
                mask.SetHidden(true);
                if (overlay.HiddenMasks.Add(mask.Ptr) && s_masksHidden++ < 12)
                {
                    Log($"overlays: P{overlay.Player + 1}'s x-ray mask {Name(mask.SkeletalMesh)} (material {Name(mask.GetMaterial(0))}) hidden");
                }
            }
        }
    }

    static int s_masksHidden;

    // The character's own skeletal parts are left out of detective-mode views (bXrayNoSee) and keep
    // animating when nobody draws them; the overlay copies their bones
    static string LeaveBodyOutOfXray(PlayerOverlay overlay, RPawnPlayer? player)
    {
        var text = new StringBuilder();
        var components = overlay.Pawn.AllComponents;
        for (var c = 0; c < components.Count; c++)
        {
            if (components[c] is not SkeletalMeshComponent part || part.SkeletalMesh is null || part.bOnlyXraySee || IsMask(part, player))
            {
                continue;
            }
            var body = new BodyFlags { Component = part, Name = Name(part.SkeletalMesh), OldXrayNoSee = part.bXrayNoSee, OldUpdateWhenNotRendered = part.bUpdateSkelWhenNotRendered };
            overlay.Bodies.Add(body);
            part.bXrayNoSee = true;
            part.bUpdateSkelWhenNotRendered = true;
            part.ForceUpdate(false); // re-registered: the engine copies the flag when it re-creates the part's render data
            text.Append(text.Length > 0 ? ", " : "").Append(body.OldXrayNoSee ? $"{body.Name} (already)" : body.Name);
        }
        return text.Length > 0 ? text.ToString() : "nothing";
    }

    static void RestoreBody(PlayerOverlay overlay)
    {
        foreach (var body in overlay.Bodies)
        {
            try
            {
                if (!body.Component.IsValid)
                {
                    continue;
                }
                body.Component.bXrayNoSee = body.OldXrayNoSee;
                body.Component.bUpdateSkelWhenNotRendered = body.OldUpdateWhenNotRendered;
                body.Component.ForceUpdate(false);
            }
            catch (Exception)
            {
            }
        }
        overlay.Bodies.Clear();
        if (overlay.HiddenMasks.Count == 0 || !overlay.Pawn.IsValid)
        {
            overlay.HiddenMasks.Clear();
            return;
        }
        try
        {
            var components = overlay.Pawn.AllComponents;
            for (var c = 0; c < components.Count; c++)
            {
                if (components[c] is SkeletalMeshComponent mask && overlay.HiddenMasks.Contains(mask.Ptr) && mask.HiddenGame)
                {
                    mask.SetHidden(false);
                }
            }
        }
        catch (Exception)
        {
        }
        overlay.HiddenMasks.Clear();
    }

    // A component's world transform (LocalToWorld) and its parent's (CachedParentToWorld)
    static unsafe bool WorldAndParent(PrimitiveComponent component, out Mat4 world, out Mat4 parent, out string note)
    {
        note = "";
        world = *(Mat4*)(component.Ptr + LocalToWorldOffset);
        parent = *(Mat4*)(component.Ptr + CachedParentToWorldOffset);
        if (MathF.Abs(parent.GetDeterminant()) < 1e-6f && component.Owner is Actor owner)
        {
            parent = ActorMatrix(owner);
            note = "parent transform taken from its actor";
        }
        return MathF.Abs(world.GetDeterminant()) > 1e-6f && MathF.Abs(parent.GetDeterminant()) > 1e-6f;
    }

    const int LocalToWorldOffset = 112;        // PrimitiveComponent.LocalToWorld
    const int CachedParentToWorldOffset = 176; // PrimitiveComponent.CachedParentToWorld

    // The relative transform the engine builds from Translation, Rotation, Scale and Scale3D
    static Mat4 RelativeMatrix(PrimitiveComponent component)
    {
        var scale = component.Scale * component.Scale3D;
        return Mat4.CreateScale(scale) * RotationMatrix(component.Rotation) * Mat4.CreateTranslation(component.Translation);
    }

    // The actor's own transform (used only if the component's cached parent transform is empty)
    static Mat4 ActorMatrix(Actor actor)
    {
        var scale = actor.DrawScale * actor.DrawScale3D;
        return Mat4.CreateTranslation(-actor.PrePivot) * Mat4.CreateScale(scale) * RotationMatrix(actor.Rotation) * Mat4.CreateTranslation(actor.Location);
    }

    // Sets Translation and Rotation from a relative transform; the scale is left as it is
    static bool ApplyRelative(PrimitiveComponent component, Mat4 relative, out string note)
    {
        var x = new Vec3(relative.M11, relative.M12, relative.M13);
        var y = new Vec3(relative.M21, relative.M22, relative.M23);
        var z = new Vec3(relative.M31, relative.M32, relative.M33);
        var sx = x.Length();
        var sy = y.Length();
        var sz = z.Length();
        if (sx < 1e-4f || sy < 1e-4f || sz < 1e-4f || float.IsNaN(sx + sy + sz))
        {
            note = "the result has no usable scale";
            return false;
        }
        var rotation = new Mat4(
            x.X / sx, x.Y / sx, x.Z / sx, 0,
            y.X / sy, y.Y / sy, y.Z / sy, 0,
            z.X / sz, z.Y / sz, z.Z / sz, 0,
            0, 0, 0, 1);
        var rotator = ToRotator(rotation);
        var translation = new Vec3(relative.M41, relative.M42, relative.M43);
        var expected = component.Scale * component.Scale3D;
        note = $"scale {sx:0.###} {sy:0.###} {sz:0.###} (set {expected.X:0.###} {expected.Y:0.###} {expected.Z:0.###})";
        component.SetRotation(rotator);
        component.SetTranslation(translation);
        return true;
    }

    // Unreal's FRotationMatrix (row vectors)
    static Mat4 RotationMatrix(Rotator rotator)
    {
        var p = rotator.Pitch * MathF.PI / 180f;
        var yw = rotator.Yaw * MathF.PI / 180f;
        var r = rotator.Roll * MathF.PI / 180f;
        float sp = MathF.Sin(p), cp = MathF.Cos(p);
        float sy = MathF.Sin(yw), cy = MathF.Cos(yw);
        float sr = MathF.Sin(r), cr = MathF.Cos(r);
        return new Mat4(
            cp * cy, cp * sy, sp, 0,
            sr * sp * cy - cr * sy, sr * sp * sy + cr * cy, -sr * cp, 0,
            -(cr * sp * cy + sr * sy), cy * sr - cr * sp * sy, cr * cp, 0,
            0, 0, 0, 1);
    }

    // Unreal's FMatrix::Rotator()
    static Rotator ToRotator(Mat4 m)
    {
        var x = new Vec3(m.M11, m.M12, m.M13);
        var y = new Vec3(m.M21, m.M22, m.M23);
        var z = new Vec3(m.M31, m.M32, m.M33);
        var pitch = Ruu(MathF.Atan2(x.Z, MathF.Sqrt(x.X * x.X + x.Y * x.Y)));
        var yaw = Ruu(MathF.Atan2(x.Y, x.X));
        var withoutRoll = RotationMatrix(Rotator.FromRuu(pitch, yaw, 0));
        var syAxis = new Vec3(withoutRoll.M21, withoutRoll.M22, withoutRoll.M23);
        var roll = Ruu(MathF.Atan2(Vec3.Dot(z, syAxis), Vec3.Dot(y, syAxis)));
        return Rotator.FromRuu(pitch, yaw, roll);
    }

    static int Ruu(float radians) => (int)MathF.Round(radians * 32768f / MathF.PI);

    // Size of a correction: its rotation angle and how far it moves the origin
    static string Describe(Mat4 m)
    {
        var x = Vec3.Normalize(new Vec3(m.M11, m.M12, m.M13));
        var y = Vec3.Normalize(new Vec3(m.M21, m.M22, m.M23));
        var z = Vec3.Normalize(new Vec3(m.M31, m.M32, m.M33));
        var cos = Math.Clamp((x.X + y.Y + z.Z - 1f) / 2f, -1f, 1f);
        return $"turn {MathF.Acos(cos) * 180f / MathF.PI:0.0} degrees, move {m.Translation.Length():0.0} units";
    }

    // Largest angle between the matching axes of two transforms, in degrees
    static float AxisAngle(Mat4 a, Mat4 b)
    {
        var worst = 0f;
        var rows = new (Vec3, Vec3)[]
        {
            (new Vec3(a.M11, a.M12, a.M13), new Vec3(b.M11, b.M12, b.M13)),
            (new Vec3(a.M21, a.M22, a.M23), new Vec3(b.M21, b.M22, b.M23)),
            (new Vec3(a.M31, a.M32, a.M33), new Vec3(b.M31, b.M32, b.M33)),
        };
        foreach (var (u, v) in rows)
        {
            var cos = Math.Clamp(Vec3.Dot(Vec3.Normalize(u), Vec3.Normalize(v)), -1f, 1f);
            worst = MathF.Max(worst, MathF.Acos(cos) * 180f / MathF.PI);
        }
        return worst;
    }

    // World positions of the bones both meshes have (by name)
    static List<(string Name, Vec3 Overlay, Vec3 Body)> BonePairs(SkeletalMeshComponent overlay, SkeletalMeshComponent body, out int mapped, out int total)
    {
        var pairs = new List<(string, Vec3, Vec3)>();
        mapped = 0;
        total = Math.Min(overlay.SpaceBases.Count, 200);
        for (var i = 0; i < total; i++)
        {
            var name = overlay.GetBoneName(i);
            if (body.MatchRefBone(name) < 0)
            {
                continue;
            }
            mapped++;
            pairs.Add((name.ToString(), overlay.GetBoneLocation(name, 0), body.GetBoneLocation(name, 0)));
        }
        return pairs;
    }

    static void RemoveOverlay(PlayerOverlay overlay, string why)
    {
        RestoreBody(overlay);
        try
        {
            overlay.Holder.Destroy();
        }
        catch (Exception e)
        {
            Log($"overlays: removing P{overlay.Player + 1}'s helper actor failed: {e.Message}");
            return;
        }
        Log($"overlays: P{overlay.Player + 1}'s overlay removed ({why}); the character drawn in detective mode again");
    }

    static void RemoveAllOverlays()
    {
        foreach (var overlay in s_overlays.Values)
        {
            RemoveOverlay(overlay, "switched off or player 2 left");
        }
        s_overlays.Clear();
    }

    // The skeleton's material slots get green copies of their x-ray bone material
    static void GreenBones(SkeletalMeshComponent skeleton)
    {
        var materials = s_skeletonMesh!.Materials;
        for (var slot = 0; slot < materials.Count; slot++)
        {
            var original = materials[slot];
            MaterialInstanceConstant? green;
            if (Family(original) == "skin")
            {
                green = s_skinGreen ??= MakeGreen(original, "SkinColour", 0.05f, 0.9f, 0.15f, 0.6f);
            }
            else
            {
                green = s_boneGreen ??= MakeGreen(original, "BoneColour", 0.4f, 4.5f, 0.6f, 1f);
            }
            if (green is not null)
            {
                skeleton.SetMaterial(slot, green);
            }
        }
    }

    // "skin" or "bone", from the material's parents
    static string Family(MaterialInterface? material)
    {
        for (var depth = 0; material is not null && depth < 6; depth++)
        {
            var path = material.GetPathName();
            if (path.Contains("xraySkin", StringComparison.OrdinalIgnoreCase))
            {
                return "skin";
            }
            if (path.Contains("xrayBone", StringComparison.OrdinalIgnoreCase))
            {
                return "bone";
            }
            material = material is MaterialInstance instance ? instance.Parent : null;
        }
        return "bone";
    }

    static MaterialInstanceConstant? MakeGreen(MaterialInterface? parent, string colourName, float r, float g, float b, float alpha)
    {
        if (parent is null)
        {
            return null;
        }
        try
        {
            var mic = GameObject.ConstructObject<MaterialInstanceConstant>();
            mic.AddToRoot(); // kept for the whole session (used again on later maps)
            mic.SetParent(parent);
            var coloured = SetColour(mic, colourName, r, g, b, 1f);
            mic.SetScalarParameterValue("Alpha", alpha);
            Log($"overlays: green material made from {parent.GetPathName()} ({colourName} {(coloured ? "set" : "NOT set")})");
            return mic;
        }
        catch (Exception e)
        {
            Log($"overlays: green material from {parent.GetPathName()} failed: {e.Message}");
            return null;
        }
    }

    // MaterialInstanceConstant.SetVectorParameterValue with the colour passed in. The binding treats the
    // colour as an output and never sends it, so the call is made here the way the binding makes it,
    // with the colour written into the parameters.
    static Delegate? s_processEvent;

    static unsafe bool SetColour(MaterialInstanceConstant mic, string name, float r, float g, float b, float a)
    {
        if (s_processEvent is null)
        {
            var type = typeof(GameObject).Assembly.GetType("BmSDK.Framework.GameFunctions");
            s_processEvent = type?.GetProperty("ProcessEvent", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as Delegate;
            if (s_processEvent is null)
            {
                return false;
            }
        }
        var function = GameObject.StaticFindObjectChecked<Function>(Function.StaticClass(), null, "Engine.MaterialInstanceConstant.SetVectorParameterValue", true);
        byte* parms = stackalloc byte[24];
        MarshalUtil.ToUnmanaged((FName)name, parms);
        var colour = (float*)(parms + 8);
        colour[0] = r;
        colour[1] = g;
        colour[2] = b;
        colour[3] = a;
        var oldFlags = function.FunctionFlags;
        var oldNative = function.iNative;
        function.FunctionFlags &= ~Function.EFunctionFlags.FUNC_Native;
        function.FunctionFlags |= Function.EFunctionFlags.FUNC_Defined;
        function.iNative = 0;
        try
        {
            s_processEvent.DynamicInvoke(mic.Ptr, function.Ptr, (IntPtr)parms, IntPtr.Zero);
        }
        finally
        {
            function.iNative = oldNative;
            function.FunctionFlags = oldFlags;
        }
        return true;
    }

    static string DescribeMaterials(SkeletalMesh mesh)
    {
        var text = new StringBuilder();
        var materials = mesh.Materials;
        for (var i = 0; i < materials.Count; i++)
        {
            text.Append(text.Length > 0 ? ", " : "").Append($"slot {i} {(materials[i] is null ? "none" : materials[i].GetPathName())}");
        }
        return text.Length > 0 ? text.ToString() : "no material slots";
    }

    // ---------------------------------------------------------------- 2. one player switching off

    static readonly string[] KeptFlags = { "Batman_InXrayMode", "Batman_InFilterMode" };
    static readonly Dictionary<string, bool> s_flagsBefore = new(); // the flags at the previous poll
    static readonly HashSet<string> s_flagsToKeep = new();
    static long s_keepFlagsUntil;
    static int s_flagFixes;

    // Version 10: enemies' x-ray skeletons with Deathstroke (and the Initiation DLC's Bruce Wayne) in the game.
    // Read in the game's code: when an enemy is switched into the x-ray look (RBMPawnAIAnim.SetInXrayMode, C++,
    // BatmanOrigins.exe + 0x9D3950), its see-through skeleton (SkeletonMesh, made from XraySkeleton) is made only
    // if neither GRI.bIsDeathStrokePlayer nor GRI.bIsNinjaBrucePlayer is set (+ 0x9D3FEE: test GRI+0x22C,
    // 0xC00000). Deathstroke's forensics device (MDeathStrokeForensicsDevice, in Playable_DeathStroke_SF.upk) sets
    // bIsDeathStrokePlayer in its SetForensicsRenderType whenever his detective mode goes on, before the enemies
    // are switched: his own Challenge-mode vision has no skeletons. With several players the skeleton is one
    // object per enemy, seen in every player's detective-mode view, so Deathstroke entering detective mode first
    // also took the skeletons away from Batman, Robin and the Joker (test 13: "skeleton none" whenever player 3's
    // Deathstroke was in detective mode, "skeleton shown" for player 1's Batman and player 4's Joker). Now, with
    // two or more players, both flags are cleared right after the game's SetForensicsRenderType (Deathstroke's own
    // version calls it after setting his flag), so every enemy gets its skeleton. Nothing else reads the flags
    // (BmGame and the Deathstroke and Joker packages checked). With one player nothing changes.
    [Redirect(typeof(RForensicsDevice), nameof(RForensicsDevice.SetForensicsRenderType))]
    public static void SetForensicsRenderTypeRedirect(RForensicsDevice self, bool On)
    {
        self.SetForensicsRenderType(On);
        try
        {
            if (!On || Game.GetEngine().GamePlayers.Count < 2 || Game.GetGameRI() is not { } gri)
            {
                return;
            }
            if (gri.bIsDeathStrokePlayer || gri.bIsNinjaBrucePlayer)
            {
                var which = gri.bIsDeathStrokePlayer ? "bIsDeathStrokePlayer" : "bIsNinjaBrucePlayer";
                gri.bIsDeathStrokePlayer = false;
                gri.bIsNinjaBrucePlayer = false;
                if (s_skeletonFlagFixes++ < 10)
                {
                    Log($"skeletons: P{OwnerOf(self)}'s detective mode set {which}, which stops enemies' x-ray skeletons for every player; cleared ({s_skeletonFlagFixes} so far)");
                }
            }
        }
        catch (Exception e)
        {
            Log($"skeletons: check failed: {e.Message}");
        }
    }

    static int s_skeletonFlagFixes;

    [Redirect(typeof(RForensicsDevice), nameof(RForensicsDevice.RestoreMaterialsForXray))]
    public static void RestoreMaterialsRedirect(RForensicsDevice self, bool force_swap)
    {
        var other = s_enabled ? OtherPlayerInXray(self) : 0;
        if (other > 0)
        {
            // Only this player's own x-ray view goes off (his LocalPlayer.IsXrayEnabled, the game's
            // count of players in detective mode, his dynamic shadows); the shared look stays.
            self.SetForensicsRenderType(false);
            s_flagsToKeep.Clear();
            foreach (var name in KeptFlags)
            {
                if (s_flagsBefore.TryGetValue(name, out var was) && was)
                {
                    s_flagsToKeep.Add(name);
                }
            }
            s_keepFlagsUntil = Environment.TickCount64 + 1500;
            Log($"switch-off: P{OwnerOf(self)} left detective mode while P{other} is still in it; only P{OwnerOf(self)}'s own x-ray view was switched off, the x-ray look is kept for P{other}");
            return;
        }
        self.RestoreMaterialsForXray(force_swap);
    }

    static int OtherPlayerInXray(RForensicsDevice device)
    {
        var players = Game.GetEngine().GamePlayers;
        var owner = device.RPC?.Ptr ?? IntPtr.Zero;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Actor is not null && players[i].Actor.Ptr != owner && players[i].IsXrayEnabled)
            {
                return i + 1;
            }
        }
        return 0;
    }

    static int OwnerOf(RForensicsDevice device)
    {
        var players = Game.GetEngine().GamePlayers;
        var owner = device.RPC?.Ptr ?? IntPtr.Zero;
        for (var i = 0; i < players.Count; i++)
        {
            if (players[i].Actor is not null && players[i].Actor.Ptr == owner)
            {
                return i + 1;
            }
        }
        return 0;
    }

    // ---------------------------------------------------------------- 3. enemies near either player (hooks)

    // BatmanOrigins.exe offsets (Steam build 0x53597942) and their first 16 bytes
    const int XrayFadeOffset = 0x9BA790;  // enemy x-ray fade, every frame (virtual, one float argument)
    const int CanBeSeenOffset = 0x9B60D0; // CanBeSeenByBatsForXray (virtual, no argument)

    static readonly byte[] XrayFadeBytes = { 0x6A, 0xFF, 0x68, 0xFE, 0x5D, 0x2B, 0x01, 0x64, 0xA1, 0x00, 0x00, 0x00, 0x00, 0x50, 0x83, 0xEC };
    static readonly byte[] CanBeSeenBytes = { 0x56, 0x8B, 0xF1, 0x8B, 0x96, 0x60, 0x08, 0x00, 0x00, 0x84, 0xD2, 0x79, 0x07, 0xB8, 0x01, 0x00 };

    // Layout facts (from the generated SDK): Actor.WorldInfo +0xC0, Actor.Location +0x48,
    // WorldInfo.Game +0x4CC, RGameInfo.CachedPC +0x470, Controller.Pawn +0x1C8,
    // RBMPawnAIAnim flags +0x860 (0x40 = bFadeOutXrayForDelete), XRayVisibilityMaxDistance +0x8A0
    const int ActorWorldInfoOffset = 0xC0;
    const int ActorLocationOffset = 0x48;
    const int WorldGameOffset = 0x4CC;
    const int GameCachedPCOffset = 0x470;
    const int ControllerPawnOffset = 0x1C8;
    const int EnemyFlagsOffset = 0x860;
    const int EnemyMaxDistanceOffset = 0x8A0;

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void XrayFadeDelegate(IntPtr self, float deltaTime);

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate int CanBeSeenDelegate(IntPtr self);

    static XrayFadeDelegate? s_xrayFade;
    static CanBeSeenDelegate? s_canBeSeen;

    // Set on the game thread every frame (OnTick); the hooked functions run on the same thread
    static bool s_hooksActive;
    static IntPtr s_p1Controller;
    // Version 9: every local player's controller (index = player number - 1) and how many there are, for the hooks
    static readonly IntPtr[] s_hookControllers = new IntPtr[MaxPlayers];
    static int s_hookCount;
    static long s_fadeSwaps, s_extraSeen;

    static unsafe void InstallHooks()
    {
        if (CodeMatches(XrayFadeOffset, XrayFadeBytes))
        {
            s_xrayFade = DetourUtil.NewDetour<XrayFadeDelegate>(XrayFadeOffset, XrayFadeDetour);
            Debug.Log("AO_Detective: hook installed: enemies' x-ray fade (+0x9BA790)");
        }
        else
        {
            Debug.Log("AO_Detective: code at +0x9BA790 is not what this script expects (different game build?) - x-ray fade hook not installed");
        }
        if (CodeMatches(HighlightUpdateOffset, HighlightUpdateBytes))
        {
            s_highlightUpdate = DetourUtil.NewDetour<HighlightUpdateDelegate>(HighlightUpdateOffset, HighlightUpdateDetour);
            Debug.Log("AO_Detective: hook installed: the highlight update (+0x8CD9B0), counting only");
        }
        else
        {
            Debug.Log("AO_Detective: code at +0x8CD9B0 is not what this script expects (different game build?) - highlight update not counted");
        }
        if (CodeMatches(TurnOffOffset, TurnOffBytes))
        {
            s_turnOff = DetourUtil.NewDetour<TurnOffDelegate>(TurnOffOffset, TurnOffDetour);
            Debug.Log("AO_Detective: hook installed: switching off highlights (+0x8C10A0)");
        }
        else
        {
            Debug.Log("AO_Detective: code at +0x8C10A0 is not what this script expects (different game build?) - highlights may be switched off by the player outside detective mode");
        }
        if (CodeMatches(CanBeSeenOffset, CanBeSeenBytes))
        {
            s_canBeSeen = DetourUtil.NewDetour<CanBeSeenDelegate>(CanBeSeenOffset, CanBeSeenDetour);
            Debug.Log("AO_Detective: hook installed: CanBeSeenByBatsForXray (+0x9B60D0)");
        }
        else
        {
            Debug.Log("AO_Detective: code at +0x9B60D0 is not what this script expects (different game build?) - visibility hook not installed");
        }
    }

    static unsafe bool CodeMatches(int offset, byte[] expected)
    {
        var code = (byte*)MemUtil.GetPointer(offset);
        for (var i = 0; i < expected.Length; i++)
        {
            if (code[i] != expected[i])
            {
                return false;
            }
        }
        return true;
    }

    static readonly IntPtr[] s_playerPawns = new IntPtr[MaxPlayers]; // each player's current pawn (for part 1)
    static readonly IntPtr[] s_playerControllers = new IntPtr[MaxPlayers]; // each player's controller (for part 5)

    static void UpdateHookPlayers()
    {
        var active = false;
        var count = 0;
        Array.Clear(s_playerPawns);
        Array.Clear(s_playerControllers);
        Array.Clear(s_hookControllers);
        try
        {
            if (s_enabled && s_inMap)
            {
                var players = Game.GetEngine().GamePlayers;
                count = Math.Min(players.Count, MaxPlayers);
                for (var i = 0; i < count; i++)
                {
                    s_playerPawns[i] = players[i].Actor?.Pawn?.Ptr ?? IntPtr.Zero;
                    s_playerControllers[i] = players[i].Actor?.Ptr ?? IntPtr.Zero;
                    s_hookControllers[i] = s_playerControllers[i];
                }
                if (count >= 2 && (s_xrayFade is not null || s_canBeSeen is not null))
                {
                    active = true;
                    for (var i = 0; i < count; i++)
                    {
                        active &= s_hookControllers[i] != IntPtr.Zero;
                    }
                }
            }
        }
        catch (Exception)
        {
            active = false;
        }
        s_p1Controller = active ? s_hookControllers[0] : IntPtr.Zero;
        s_hookCount = active ? count : 0;
        s_hooksActive = active;
    }

    // The enemy's x-ray fade is worked out from the game's controller (player 1). For the length of
    // this one call, the controller is the nearest player's when that is not player 1 (version 9: any player).
    static unsafe void XrayFadeDetour(IntPtr self, float deltaTime)
    {
        var game = IntPtr.Zero;
        var saved = IntPtr.Zero;
        var swapped = false;
        try
        {
            if (s_hooksActive && self != IntPtr.Zero)
            {
                var world = *(IntPtr*)(self + ActorWorldInfoOffset);
                game = world != IntPtr.Zero ? *(IntPtr*)(world + WorldGameOffset) : IntPtr.Zero;
                if (game != IntPtr.Zero)
                {
                    saved = *(IntPtr*)(game + GameCachedPCOffset);
                    // only when the game's controller is player 1, as AO_MapFix sets it
                    var nearest = saved == s_p1Controller ? NearestPlayer(self) : 0;
                    if (nearest > 0)
                    {
                        *(IntPtr*)(game + GameCachedPCOffset) = s_hookControllers[nearest];
                        swapped = true;
                    }
                }
            }
        }
        catch (Exception)
        {
            swapped = false;
        }
        try
        {
            s_xrayFade!(self, deltaTime);
        }
        finally
        {
            if (swapped)
            {
                *(IntPtr*)(game + GameCachedPCOffset) = saved;
                s_fadeSwaps++;
            }
        }
    }

    // The game's answer, or yes when an extra player is within the enemy's own visibility distance
    static unsafe int CanBeSeenDetour(IntPtr self)
    {
        var result = s_canBeSeen!(self);
        if (result != 0 || !s_hooksActive || self == IntPtr.Zero)
        {
            return result;
        }
        try
        {
            if ((*(int*)(self + EnemyFlagsOffset) & 0x40) != 0)
            {
                return result; // fading out to be deleted
            }
            var max = *(float*)(self + EnemyMaxDistanceOffset);
            if (max <= 0)
            {
                return result;
            }
            for (var k = 1; k < s_hookCount; k++)
            {
                var other = s_hookControllers[k];
                var pawn = other == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)(other + ControllerPawnOffset);
                if (pawn != IntPtr.Zero && DistanceSquared(self, pawn) <= max * max)
                {
                    s_extraSeen++;
                    return 1;
                }
            }
        }
        catch (Exception)
        {
        }
        return result;
    }

    // Version 9: the number (0 = player 1) of the player nearest to this enemy; 0 if player 1 has no character
    static unsafe int NearestPlayer(IntPtr enemy)
    {
        var pawn1 = *(IntPtr*)(s_p1Controller + ControllerPawnOffset);
        if (pawn1 == IntPtr.Zero)
        {
            return 0;
        }
        var best = 0;
        var bestDistance = DistanceSquared(enemy, pawn1);
        for (var k = 1; k < s_hookCount; k++)
        {
            var other = s_hookControllers[k];
            var pawn = other == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)(other + ControllerPawnOffset);
            if (pawn == IntPtr.Zero)
            {
                continue;
            }
            var distance = DistanceSquared(enemy, pawn);
            if (distance < bestDistance)
            {
                best = k;
                bestDistance = distance;
            }
        }
        return best;
    }

    static unsafe float DistanceSquared(IntPtr a, IntPtr b)
    {
        var pa = (float*)(a + ActorLocationOffset);
        var pb = (float*)(b + ActorLocationOffset);
        var dx = pa[0] - pb[0];
        var dy = pa[1] - pb[1];
        var dz = pa[2] - pb[2];
        return dx * dx + dy * dy + dz * dz;
    }

    // ---------------------------------------------------------------- 4. state and logging

    static readonly string[] FlagNames = { "Batman_InXrayMode", "Batman_InFilterMode", "Batman_InScanMode" };
    static string s_lastFlags = "";
    static string s_lastXray = "";
    static int s_surveys;
    static long s_surveyAt;
    static long s_lastSwaps, s_lastExtraSeen;

    static void WatchFlags(long now)
    {
        var players = Game.GetEngine().GamePlayers;
        var xray = new StringBuilder();
        var anyOn = false;
        for (var i = 0; i < players.Count; i++)
        {
            anyOn |= players[i].IsXrayEnabled;
            xray.Append(xray.Length > 0 ? ", " : "").Append($"P{i + 1} {(players[i].IsXrayEnabled ? "on" : "off")}");
        }
        var manager = Game.GetGameRI()?.FlagManager;

        // part 2: flags the game cleared when one player left while the other is still in detective mode
        if (manager is not null && s_keepFlagsUntil != 0)
        {
            if (now > s_keepFlagsUntil || !anyOn || players.Count < 2 || !s_enabled)
            {
                s_keepFlagsUntil = 0;
            }
            else
            {
                foreach (var name in s_flagsToKeep)
                {
                    using var flag = new FString(name);
                    if (!manager.GetGlobalFlag(flag))
                    {
                        manager.SetGlobalFlag(flag, true);
                        if (s_flagFixes++ < 20)
                        {
                            Log($"switch-off: global flag {name} set back on (a player is still in detective mode)");
                        }
                    }
                }
            }
        }

        var flags = new StringBuilder();
        if (manager is not null)
        {
            foreach (var name in FlagNames)
            {
                using var flag = new FString(name);
                var value = manager.GetGlobalFlag(flag);
                s_flagsBefore[name] = value;
                flags.Append(flags.Length > 0 ? ", " : "").Append($"{name} {value}");
            }
        }
        var xrayText = xray.ToString();
        var flagText = flags.ToString();
        if (xrayText != s_lastXray || flagText != s_lastFlags)
        {
            if (xrayText != s_lastXray && s_surveys < 20)
            {
                s_surveyAt = now + 1000;
            }
            s_lastXray = xrayText;
            s_lastFlags = flagText;
            Log($"detective mode {xrayText}; global flags {flagText}");
        }
        if (s_surveyAt != 0 && now >= s_surveyAt)
        {
            s_surveyAt = 0;
            s_surveys++;
            Survey();
        }
        WatchVantagePoints(now);
        WatchHighlightUpdate(now);
    }

    static void Survey()
    {
        var players = Game.GetEngine().GamePlayers;
        var swaps = s_fadeSwaps - s_lastSwaps;
        var extra = s_extraSeen - s_lastExtraSeen;
        s_lastSwaps = s_fadeSwaps;
        s_lastExtraSeen = s_extraSeen;
        Log($"survey {s_surveys}: hooks {(s_hooksActive ? "active" : "not active")}; since the last survey the x-ray fade was worked out from another player than P1 {swaps} times and an extra player made an enemy visible {extra} times");

        var pawns = new List<Pawn>();
        for (var i = 0; i < players.Count && i < MaxPlayers; i++)
        {
            pawns.Add(players[i].Actor?.Pawn!);
        }
        var enemies = new List<RBMPawnAIAnim>();
        for (var pawn = Game.GetWorldInfo().PawnList; pawn is not null; pawn = pawn.NextPawn)
        {
            if (pawn is RBMPawnAIAnim enemy && pawn.Health > 0)
            {
                enemies.Add(enemy);
            }
        }
        for (var i = 0; i < pawns.Count; i++)
        {
            var pawn = pawns[i];
            if (pawn is null)
            {
                continue;
            }
            foreach (var enemy in enemies.Where(e => Distance(e, pawn) < 6000).OrderBy(e => Distance(e, pawn)).Take(2))
            {
                Log($"  enemy near P{i + 1}: {Name(enemy)} {DistanceText(enemy, pawns)}; {Fade(enemy)}");
            }
        }

        // the first time each player is in detective mode: every part of both characters (the x-ray
        // mask meshes the game adds, and what the overlay copied)
        for (var i = 0; i < pawns.Count; i++)
        {
            if (i < MaxPlayers && players[i].IsXrayEnabled && !s_charactersListed[i])
            {
                s_charactersListed[i] = true;
                for (var j = 0; j < pawns.Count; j++)
                {
                    if (pawns[j] is { } character)
                    {
                        Log($"  parts of P{j + 1}'s character while P{i + 1} is in detective mode:{Components(character)}");
                    }
                }
            }
        }
    }

    static readonly bool[] s_charactersListed = new bool[MaxPlayers];
    static readonly string[] s_lastVantage = { "", "", "", "" };
    static long s_nextVantageCheck;
    static int s_vantageLogs;

    // Once a second while a player is in detective mode: the vantage point nearest him, with all its
    // parts, logged whenever what it shows changes (to find what lights vantage points up)
    static void WatchVantagePoints(long now)
    {
        if (now < s_nextVantageCheck || s_vantageLogs >= 60)
        {
            return;
        }
        s_nextVantageCheck = now + 1000;
        var players = Game.GetEngine().GamePlayers;
        List<RHidePoint>? hidePoints = null;
        for (var i = 0; i < players.Count && i < MaxPlayers; i++)
        {
            if (!players[i].IsXrayEnabled || players[i].Actor?.Pawn is not { } pawn)
            {
                continue;
            }
            hidePoints ??= Game.FindObjects<RHidePoint>().Where(h => h.IsValid && !h.IsClassDefaultObject).ToList();
            var point = hidePoints.OrderBy(h => Distance(h, pawn)).FirstOrDefault();
            if (point is null)
            {
                continue;
            }
            var distance = Distance(point, pawn);
            if (s_watchedPoint is null || s_watchedPoint.Ptr != point.Ptr)
            {
                s_watchedPoint = point;
                s_watchedLast = point.bCurrentInvestigateHightlighted;
            }
            var text = $"{Name(point)} ({Name(point.Class)}), range {point.VantagePointRange:F0}, highlighted {point.bCurrentInvestigateHightlighted}, old materials {point.OldMaterials.Count}; its own answer for P{i + 1} (vtable +0x1D4): {ActorAnswer(point, players[i].Actor)}; {HighlightConditions(players[i].Actor as RPlayerController)}";
            var inRange = distance <= point.VantagePointRange;
            var key = (inRange ? "in range " : "out of range ") + text;
            if (key == s_lastVantage[i])
            {
                continue;
            }
            s_lastVantage[i] = key;
            s_vantageLogs++;
            Log($"vantage point nearest P{i + 1} ({players.Count} players, {distance:F0} away, {(inRange ? "within" : "beyond")} its range): {text}");
        }
    }

    // The game's highlight update (for one player controller) skips everything if the forensics device
    // has bDisableForensicHUDText or the HUD has a RobotScanMovie; then it asks each actor of the
    // highlight list (RGameRI.XRayActorList) whether to highlight it (BatmanOrigins.exe + 0x8CD9B0)
    static string HighlightConditions(RPlayerController? controller)
    {
        if (controller is null)
        {
            return "no controller";
        }
        var device = controller.CurrentForensicsDevice;
        var hud = controller.HudMovieNew;
        var highlighted = 0;
        var listed = 0;
        try
        {
            var list = Game.GetGameRI()?.XRayActorList;
            if (list is not null)
            {
                listed = list.Count;
                for (var a = 0; a < list.Count; a++)
                {
                    if (list[a] is { } actor && actor.bCurrentInvestigateHightlighted)
                    {
                        highlighted++;
                    }
                }
            }
        }
        catch (Exception)
        {
        }
        return $"highlight conditions: device {(device is null ? "none" : $"{Name(device)}, bDisableForensicHUDText {device.bDisableForensicHUDText}")}, HUD {(hud is null ? "none" : $"{Name(hud)}, robot scan movie {(hud.RobotScanMovie is null ? "none" : Name(hud.RobotScanMovie))}")}; highlight list {listed} actors, {highlighted} highlighted";
    }

    // ---------------------------------------------------------------- part 5: the highlight update (logging)

    const int HighlightUpdateOffset = 0x8CD9B0;
    static readonly byte[] HighlightUpdateBytes = { 0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x83, 0xEC, 0x74, 0x53, 0x8B, 0x5D, 0x0C, 0x56, 0x8B, 0xF1 };
    const int ActorQuerySlot = 0x1D4;           // the actor's answer for a controller (used by the update)
    const int PawnInventoryOffset = 0x3C0;      // Pawn.InvManager
    const int ControllerDeviceOffset = 0x990;   // RPlayerController.CurrentForensicsDevice
    const int DeviceFlagsOffset = 0x1D4;        // bit 0x800 = bDisableForensicHUDText
    const int ControllerHudMovieOffset = 0x6B4; // RPlayerController.HudMovieNew
    const int HudRobotScanOffset = 0x288;       // RGFxMovieHudExtendable.RobotScanMovie
    const int HudCanvasOffset = 0x410;          // HUD.Canvas
    const int CanvasNativeOffset = 0x64;        // the canvas's native drawing target

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void HighlightUpdateDelegate(IntPtr self, IntPtr hud, IntPtr controller);

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate int ActorQueryDelegate(IntPtr self, IntPtr controller);

    static HighlightUpdateDelegate? s_highlightUpdate;
    static readonly int[] s_updateCalls = new int[3];        // P1, players 2-4, another controller
    const bool HighlightsForTwo = true;
    const int TurnOffOffset = 0x8C10A0;
    static readonly byte[] TurnOffBytes = { 0x8B, 0x44, 0x24, 0x04, 0x83, 0xEC, 0x08, 0x55, 0x8B, 0xE9, 0x85, 0xC0, 0x74, 0x71, 0x83, 0xB8 };
    const int DeviceFilterFlagsOffset = 468;   // RForensicsDevice: bit 2 = bIsInFilterMode

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
    public delegate void TurnOffDelegate(IntPtr self, IntPtr controller);

    static TurnOffDelegate? s_turnOff;
    static readonly int[] s_turnOffsRun = new int[3];
    static readonly int[] s_turnOffsSkipped = new int[3];
    static readonly int[] s_updatesSkipped = new int[3];
    static bool s_leaderOnly;          // both in detective mode and some answer differs: only P1's update runs
    static int s_differing = -1;       // listed actors whose answers differ between the players (-1 = not compared)
    static string s_differingExample = "";
    static long s_nextCompare;
    static RHidePoint? s_watchedPoint;
    static bool s_watchedLast;
    static int s_watchedChanges;

    // Player 'controller' outside detective mode would switch off every highlight; not while another
    // player's forensics device is in filter mode (his update decides then)
    static unsafe void TurnOffDetour(IntPtr self, IntPtr controller)
    {
        var slot = 2;
        try
        {
            slot = Slot(controller);
            if (s_enabled && HighlightsForTwo && s_playerControllers[1] != IntPtr.Zero && OtherInFilterMode(controller))
            {
                s_turnOffsSkipped[slot]++;
                return;
            }
        }
        catch (Exception)
        {
        }
        s_turnOffsRun[slot]++;
        s_turnOff!(self, controller);
    }

    static unsafe bool InFilterMode(IntPtr controller)
    {
        if (controller == IntPtr.Zero)
        {
            return false;
        }
        var device = *(IntPtr*)(controller + ControllerDeviceOffset);
        return device != IntPtr.Zero && (*(int*)(device + DeviceFilterFlagsOffset) & 2) != 0;
    }

    static bool OtherInFilterMode(IntPtr controller)
    {
        for (var i = 0; i < MaxPlayers; i++)
        {
            var other = s_playerControllers[i];
            if (other != IntPtr.Zero && other != controller && InFilterMode(other))
            {
                return true;
            }
        }
        return false;
    }

    // Every frame: how often the nearest vantage point's highlight changes (flicker check)
    static void CountVantageChanges()
    {
        try
        {
            if (s_watchedPoint is { } point && point.IsValid)
            {
                var now = point.bCurrentInvestigateHightlighted;
                if (now != s_watchedLast)
                {
                    s_watchedLast = now;
                    s_watchedChanges++;
                }
            }
        }
        catch (Exception)
        {
        }
    }

    // Once a second while player 1 and another player are in detective mode: do the listed actors answer the same
    // for them? If not, only player 1's update runs (version 9: player 1 against each other player in detective mode)
    static unsafe void ComparePlayers(long now)
    {
        var p1 = s_playerControllers[0];
        var others = new List<IntPtr>();
        for (var k = 1; k < MaxPlayers; k++)
        {
            if (s_playerControllers[k] != IntPtr.Zero && InFilterMode(s_playerControllers[k]))
            {
                others.Add(s_playerControllers[k]);
            }
        }
        var both = s_enabled && HighlightsForTwo && p1 != IntPtr.Zero && others.Count > 0 && InFilterMode(p1);
        if (!both)
        {
            if (s_leaderOnly)
            {
                Log("highlights: both players' updates run again (not both in detective mode)");
            }
            s_leaderOnly = false;
            s_differing = -1;
            return;
        }
        if (now < s_nextCompare)
        {
            return;
        }
        s_nextCompare = now + 1000;
        var list = Game.GetGameRI()?.XRayActorList;
        if (list is null)
        {
            return;
        }
        var differing = 0;
        var example = "";
        for (var a = 0; a < list.Count; a++)
        {
            var actor = list[a];
            if (actor is null || !actor.IsValid)
            {
                continue;
            }
            var table = *(IntPtr*)actor.Ptr;
            var query = Marshal.GetDelegateForFunctionPointer<ActorQueryDelegate>(*(IntPtr*)(table + ActorQuerySlot));
            var one = query(actor.Ptr, p1) == 0;
            foreach (var other in others)
            {
                var two = query(actor.Ptr, other) == 0;
                if (one != two)
                {
                    differing++;
                    if (example.Length == 0)
                    {
                        example = $"{Name(actor)} (P1 {(one ? "highlight" : "no")}, P{Array.IndexOf(s_playerControllers, other) + 1} {(two ? "highlight" : "no")})";
                    }
                    break;
                }
            }
        }
        var leader = differing > 0;
        if (leader != s_leaderOnly || (s_differing < 0))
        {
            Log($"highlights: both players in detective mode; {differing} of {list.Count} listed actors answer differently for the two players{(example.Length > 0 ? $", e.g. {example}" : "")}; {(leader ? "only player 1's update runs" : "both players' updates run")}");
        }
        s_leaderOnly = leader;
        s_differing = differing;
        s_differingExample = example;
    }

    static readonly string[] s_updateConditions = { "", "", "" };
    static readonly int[,] s_scriptCalls = new int[6, 3];    // function x (P1, P2, other)
    static readonly int[,] s_shouldDrawFalse = new int[1, 3];
    static readonly string[] ScriptNames = { "RHUD.PostRender", "RHUD.DrawHUD", "RHUD.ShouldDrawHUD", "RPlayerController.DrawHUD", "RForensicsInvestigator.DrawHUD", "(spare)" };
    static long s_nextUpdateReport;
    static int s_updateReports;
    static bool s_reportedFunctions;

    // 0 = player 1, 1 = any other local player (version 9: players 2-4), 2 = another controller
    static int Slot(IntPtr controller) =>
        controller == IntPtr.Zero ? 2 : controller == s_playerControllers[0] ? 0 : Array.IndexOf(s_playerControllers, controller, 1) > 0 ? 1 : 2;

    static unsafe void HighlightUpdateDetour(IntPtr self, IntPtr hud, IntPtr controller)
    {
        try
        {
            var slot = Slot(controller);
            s_updateCalls[slot]++;
            if (s_updateConditions[slot].Length == 0)
            {
                s_updateConditions[slot] = UpdateConditions(hud, controller);
            }
        }
        catch (Exception)
        {
        }
        s_highlightUpdate!(self, hud, controller);
    }

    // Which of the update's early-return conditions hold (read the way the update reads them)
    static unsafe string UpdateConditions(IntPtr hud, IntPtr controller)
    {
        if (controller == IntPtr.Zero)
        {
            return "no controller";
        }
        var pawn = *(IntPtr*)(controller + ControllerPawnOffset);
        var inventory = pawn == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)(pawn + PawnInventoryOffset);
        var device = *(IntPtr*)(controller + ControllerDeviceOffset);
        var deviceOff = device != IntPtr.Zero && (*(int*)(device + DeviceFlagsOffset) & 0x800) != 0;
        var movie = *(IntPtr*)(controller + ControllerHudMovieOffset);
        var robot = movie != IntPtr.Zero && *(int*)(movie + HudRobotScanOffset) != 0;
        var canvas = hud == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)(hud + HudCanvasOffset);
        var target = canvas == IntPtr.Zero ? 0 : *(int*)(canvas + CanvasNativeOffset);
        var passes = pawn != IntPtr.Zero && inventory != IntPtr.Zero && !deviceOff && !robot && target != 0;
        return $"pawn {(pawn != IntPtr.Zero ? "yes" : "NO")}, inventory {(inventory != IntPtr.Zero ? "yes" : "NO")}, device text off {(deviceOff ? "YES" : "no")}, robot scan {(robot ? "YES" : "no")}, HUD canvas {(canvas == IntPtr.Zero ? "NONE" : target != 0 ? "drawing" : "NOT DRAWING")} -> {(passes ? "goes on to the list" : "returns early")}";
    }

    // The actor's own answer for a controller (the update asks this of every listed actor)
    static unsafe string ActorAnswer(Actor actor, PlayerController? controller)
    {
        if (controller is null || !actor.IsValid)
        {
            return "-";
        }
        try
        {
            var table = *(IntPtr*)actor.Ptr;
            var function = *(IntPtr*)(table + ActorQuerySlot);
            var query = Marshal.GetDelegateForFunctionPointer<ActorQueryDelegate>(function);
            var answer = query(actor.Ptr, controller.Ptr);
            return answer == 0 ? "0 (highlight)" : $"{answer} (no highlight)";
        }
        catch (Exception e)
        {
            return $"failed ({e.Message})";
        }
    }

    // Every 5 s while a player is in detective mode: how often each function ran for each player
    static void WatchHighlightUpdate(long now)
    {
        ReportScriptFunctionsOnce();
        try
        {
            ComparePlayers(now);
        }
        catch (Exception e)
        {
            Log($"highlights: comparing the players' answers failed: {e.Message}");
            s_leaderOnly = true; // the safe choice: one update
        }
        if (now < s_nextUpdateReport)
        {
            return;
        }
        s_nextUpdateReport = now + 5000;
        var players = Game.GetEngine().GamePlayers;
        var anyXray = false;
        for (var i = 0; i < players.Count && i < MaxPlayers; i++)
        {
            anyXray |= players[i].IsXrayEnabled;
        }
        if (anyXray && s_updateReports < 40)
        {
            s_updateReports++;
            var text = new StringBuilder($"highlight update, last 5 s ({players.Count} players):");
            for (var slot = 0; slot < 3; slot++)
            {
                if (slot == 2 && s_updateCalls[2] == 0 && Enumerable.Range(0, 5).All(f => s_scriptCalls[f, 2] == 0))
                {
                    continue;
                }
                text.Append(slot == 0 ? " | P1" : slot == 1 ? (players.Count > 2 ? $" | P2-P{players.Count}" : " | P2") : " | another controller")
                    .Append(slot < 2 && slot < players.Count ? $" (detective {players[slot].IsXrayEnabled})" : "")
                    .Append($": update {s_updateCalls[slot]}x{(s_updateConditions[slot].Length > 0 ? $" ({s_updateConditions[slot]})" : "")}, skipped {s_updatesSkipped[slot]}, switch-off run {s_turnOffsRun[slot]} / skipped {s_turnOffsSkipped[slot]}");
                for (var f = 0; f < 5; f++)
                {
                    text.Append($", {ScriptNames[f]} {s_scriptCalls[f, slot]}");
                    if (f == 2)
                    {
                        text.Append($" (false {s_shouldDrawFalse[0, slot]})");
                    }
                }
            }
            text.Append($" | answers differing {(s_differing < 0 ? "-" : s_differing.ToString())}, nearest vantage point {(s_watchedPoint is { } wp && wp.IsValid ? $"{Name(wp)} highlighted {wp.bCurrentInvestigateHightlighted}, changed {s_watchedChanges}x" : "none")}");
            Log(text.ToString());
        }
        Array.Clear(s_updatesSkipped);
        Array.Clear(s_turnOffsRun);
        Array.Clear(s_turnOffsSkipped);
        s_watchedChanges = 0;
        Array.Clear(s_updateCalls);
        Array.Clear(s_scriptCalls);
        Array.Clear(s_shouldDrawFalse);
        for (var slot = 0; slot < 3; slot++)
        {
            s_updateConditions[slot] = "";
        }
    }

    static void ReportScriptFunctionsOnce()
    {
        if (s_reportedFunctions)
        {
            return;
        }
        s_reportedFunctions = true;
        var paths = new[]
        {
            "BmGame.RHUD.PostRender", "BmGame.RHUD.DrawHUD", "BmGame.RHUD.ShouldDrawHUD", "BmGame.RPlayerController.DrawHUD",
            "BmGame.RForensicsInvestigator.DrawHUD", "BmGame.RForensicsInvestigator.DrawHUDNative",
        };
        var text = new StringBuilder();
        foreach (var path in paths)
        {
            var function = Game.FindObject<Function>(path);
            var kind = function is null ? "not found" : (function.FunctionFlags & Function.EFunctionFlags.FUNC_Native) != 0 ? "C++" : "script";
            text.Append(text.Length > 0 ? ", " : "").Append($"{path[(path.IndexOf('.') + 1)..]} {kind}");
        }
        Log($"highlight path functions: {text} (script functions are counted; C++ ones are not seen)");
    }

    static int HudSlot(HUD hud)
    {
        try
        {
            return Slot(hud.PlayerOwner?.Ptr ?? IntPtr.Zero);
        }
        catch (Exception)
        {
            return 2;
        }
    }

    [Redirect(typeof(RHUD), nameof(RHUD.PostRender))]
    public static void HudPostRenderRedirect(RHUD self)
    {
        s_scriptCalls[0, HudSlot(self)]++;
        self.PostRender();
    }

    [Redirect(typeof(RHUD), nameof(RHUD.DrawHUD))]
    public static void HudDrawRedirect(RHUD self)
    {
        s_scriptCalls[1, HudSlot(self)]++;
        self.DrawHUD();
    }

    [Redirect(typeof(RHUD), nameof(RHUD.ShouldDrawHUD))]
    public static bool HudShouldDrawRedirect(RHUD self)
    {
        var answer = self.ShouldDrawHUD();
        var slot = HudSlot(self);
        s_scriptCalls[2, slot]++;
        if (!answer)
        {
            s_shouldDrawFalse[0, slot]++;
        }
        return answer;
    }

    [Redirect(typeof(RPlayerController), nameof(RPlayerController.DrawHUD))]
    public static void ControllerDrawHudRedirect(RPlayerController self, HUD H)
    {
        s_scriptCalls[3, Slot(self.Ptr)]++;
        self.DrawHUD(H);
    }

    // The game's RForensicsInvestigator.DrawHUD without its split-screen test (see the header)
    [Redirect(typeof(RForensicsInvestigator), nameof(RForensicsInvestigator.DrawHUD))]
    public static void InvestigatorDrawHudRedirect(RForensicsInvestigator self, HUD H, RPlayerController RPC)
    {
        var slot = Slot(RPC?.Ptr ?? IntPtr.Zero);
        s_scriptCalls[4, slot]++;
        if (!s_enabled || !HighlightsForTwo || RPC is null || s_playerControllers[1] == IntPtr.Zero)
        {
            self.DrawHUD(H, RPC!); // alone (or switched off): the game's own function
            return;
        }
        if (RPC.IsDetectiveModeJammed())
        {
            return;
        }
        if (s_leaderOnly && slot != 0)
        {
            s_updatesSkipped[slot]++;
            return;
        }
        self.DrawHUDNative(H, RPC);
    }

    static string DistanceText(Actor actor, List<Pawn> pawns)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pawns.Count; i++)
        {
            if (pawns[i] is not null)
            {
                text.Append(text.Length > 0 ? ", " : "").Append($"{Distance(actor, pawns[i]):F0} from P{i + 1}");
            }
        }
        return text.ToString();
    }

    // The x-ray materials' fade of an enemy (the game sets Alpha on its own copies)
    static string Fade(RBMPawnAIAnim enemy)
    {
        try
        {
            var skeleton = enemy.SkeletonMesh;
            var body = enemy.Mesh;
            return $"x-ray set up {enemy.XRaySet}, skin Alpha {Alpha(enemy.XRayMaterialMIC)}, bone Alpha {Alpha(enemy.XRayBoneMaterialMIC)}, "
                + $"skeleton {(skeleton is null ? "none" : skeleton.HiddenGame ? "hidden" : "shown")}, body {(body is null ? "none" : body.HiddenGame ? "hidden" : "shown")}, body material 0 {Name(body?.GetMaterial(0))}";
        }
        catch (Exception e)
        {
            return $"not readable ({e.Message})";
        }
    }

    static string Alpha(MaterialInstanceConstant? mic)
    {
        if (mic is null)
        {
            return "none";
        }
        foreach (var value in mic.ScalarParameterValues)
        {
            if (value.ParameterName.ToString() == "Alpha")
            {
                return value.ParameterValue.ToString("0.##");
            }
        }
        return "not set";
    }

    static string Components(Actor actor)
    {
        var text = new StringBuilder();
        try
        {
            var components = actor.AllComponents;
            for (var i = 0; i < components.Count && i < 24; i++)
            {
                var component = components[i];
                if (component is null)
                {
                    continue;
                }
                text.Append($" [{Name(component.Class)}");
                if (component is PrimitiveComponent primitive)
                {
                    text.Append($": {ComponentText(primitive)}");
                }
                text.Append(']');
            }
            if (components.Count > 24)
            {
                text.Append($" and {components.Count - 24} more");
            }
        }
        catch (Exception e)
        {
            text.Append($" not readable ({e.Message})");
        }
        return text.ToString();
    }

    static string ComponentText(PrimitiveComponent? component)
    {
        if (component is null)
        {
            return "none";
        }
        try
        {
            var mesh = component switch
            {
                StaticMeshComponent s => Name(s.StaticMesh),
                SkeletalMeshComponent k => Name(k.SkeletalMesh),
                _ => "-",
            };
            var material = component is MeshComponent m ? Name(m.GetMaterial(0)) : "-";
            return $"mesh {mesh}, material 0 {material}, hidden {component.HiddenGame}, x-ray only {component.bOnlyXraySee}, x-ray-no-see {component.bXrayNoSee}, "
                + $"group {component.DepthPriorityGroup}, highlight in x-ray {component.bHighlightDepthPriorityGroupInXray}/{component.bHighlightXrayDepthPriorityGroupInXray}";
        }
        catch (Exception e)
        {
            return $"not readable ({e.Message})";
        }
    }

    // ---------------------------------------------------------------- helpers

    static float Distance(Actor a, Actor b) => Vec3.Distance(a.Location, b.Location);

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
