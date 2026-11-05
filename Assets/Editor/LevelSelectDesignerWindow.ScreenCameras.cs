using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR

/// <summary>
/// What a rim node screen does when the key is pressed: its poster fades in on the screen itself
/// (a picture quad just in front of the glow) and, with Screen Camera on, the view cuts to a camera
/// standing in front of it. See <see cref="LevelSelectScreenInteract"/> and
/// <see cref="LevelSelectScreenCamera"/> for the runtime.
///
/// Screen Camera follows Camera Influence: switching it on spawns ScreenCamera_&lt;node&gt;_&lt;L/R&gt;
/// under SCREENCAMERAS, at the hand-set puzzle screen angle and far enough back to frame it; Tweak in
/// Cinemachine View opens it there to set by hand. SCREENCAMERAS is never cleared — the cameras are
/// set by hand — so switching it off only switches the camera off. It is pinned to its screen: each
/// time the screen is rebuilt somewhere else the camera is moved and turned with it. It is removed
/// when the screen is.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    private const string ScreenCamerasParent = "SCREENCAMERAS";
    private const string ScreenPictureChild  = "Picture";

    // How much of the view's height (or width, whichever is tighter) a fresh camera gives the screen.
    private const float ScreenCameraFill = 0.8f;

    // Where a fresh camera stands and how it is turned: the angle set by hand on World2's first fish
    // pool puzzle screen (2026-11-04). The place is in the screen's own frame, as shares of the
    // straight-on distance above: out along its facing, along its right (Cross(up, facing)) and up.
    private const float ScreenCameraOut   =  0.7104804f;
    private const float ScreenCameraRight = -0.4973279f;
    private const float ScreenCameraUp    =  0.0234717f;
    // Turned round from looking straight at the screen, and tipped (Unity's x: negative looks up).
    private const float ScreenCameraYaw   = -37.574047f;
    private const float ScreenCameraPitch = -0.21f;

    private const string RimNodeScreenPictureMaterialPath =
        "Assets/TextureMatShader/LevelSelectMaterials/RimNodeScreenPictureMat.mat";

    private static string ScreenCameraName(string nodeId, int side) =>
        $"ScreenCamera_{SanitiseAssetName(nodeId)}_{(side > 0 ? "R" : "L")}";

    /// <summary>A screen's camera, switched on or not.</summary>
    private static LevelSelectScreenCamera FindScreenCamera(string nodeId, int side)
    {
        var parent = FindParent(ScreenCamerasParent);
        var t      = parent != null ? parent.transform.Find(ScreenCameraName(nodeId, side)) : null;
        return t != null ? t.GetComponent<LevelSelectScreenCamera>() : null;
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// The screen's own part of the Interact block — the fade, and the Screen Camera toggle with its
    /// tweak button. Drawn into the topping copy, written back by the caller's change check.
    /// </summary>
    private void DrawScreenInteractExtras(LevelSelectDesignerData.RimNodeTopping edited, string nodeId, int side)
    {
        if (edited.interact == null || !edited.interact.enabled) return;

        EditorGUI.indentLevel++;
        edited.screenShows = (LevelSelectDesignerData.ScreenShows)EditorGUILayout.EnumPopup(
            new GUIContent("Shows", "Poster: the poster above fades in on the screen. Gate Puzzle: drag the " +
                                    "sphere N → S → W → E to open a Soul Fish Area pool's gate."),
            edited.screenShows);

        if (edited.screenShows == LevelSelectDesignerData.ScreenShows.GatePuzzle)
            DrawGatePuzzleFields(edited);

        if (edited.screenShows == LevelSelectDesignerData.ScreenShows.Poster)
            edited.screenFadeTime = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Fade Time", "How long the picture takes to fade in on the screen once the " +
                                            "key is pressed, in seconds. Pressing it again takes it straight down."),
                edited.screenFadeTime));

        edited.screenCamera = EditorGUILayout.ToggleLeft(new GUIContent("Screen Camera",
            "A camera standing in front of this screen. While its picture is up the view cuts to it, and " +
            "cuts straight back when the picture is put away."),
            edited.screenCamera, EditorStyles.boldLabel);

        if (edited.screenCamera)
        {
            var camera = FindScreenCamera(nodeId, side);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUI.indentLevel * 15f);
                using (new EditorGUI.DisabledScope(camera == null))
                    if (GUILayout.Button(new GUIContent("Tweak in Cinemachine View",
                            "Selects this screen's camera and shows its view, with its settings, in the Cinemachine View window.")))
                    {
                        Selection.activeGameObject = camera.gameObject;
                        CinemachineViewWindow.Watch(camera.GetComponent<CinemachineCamera>());
                        GUIUtility.ExitGUI();
                    }
            }
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// The gate puzzle's preset, with a button into the Gate Puzzle Tuner, and which pool's gate it
    /// opens — every Soul Fish Area pool, or the nearest gate.
    /// </summary>
    private void DrawGatePuzzleFields(LevelSelectDesignerData.RimNodeTopping edited)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(new GUIContent("Preset",
                "How the puzzle looks, plays and sounds. Presets are kept in " + GatePuzzleTuner.Folder +
                " and tuned in the Gate Puzzle Tuner. None: the defaults."), edited.gatePuzzlePreset,
                GatePuzzleTuner.Folder);
            edited.gatePuzzlePreset = (GatePuzzlePreset)EditorGUILayout.ObjectField(
                picked, typeof(GatePuzzlePreset), false, GUILayout.Width(120f));

            if (GUILayout.Button(new GUIContent("Tuner", "Opens this preset in the Gate Puzzle Tuner."),
                                 GUILayout.Width(50f)))
            {
                GatePuzzleTuner.Open(edited.gatePuzzlePreset);
                GUIUtility.ExitGUI();
            }
        }

        var pools  = _data.pools.FindAll(p => p != null && p.soulFishArea);
        var ids    = new List<string> { "" };
        var labels = new List<GUIContent> { new GUIContent("Nearest gate") };
        foreach (var pool in pools)
        {
            ids.Add(pool.nodeId);
            labels.Add(new GUIContent(NodeLabel(pool.nodeId).Replace('/', '-')));
        }

        string current = edited.opensGate ?? "";
        int    index   = ids.IndexOf(current);
        if (index < 0)
        {
            ids.Add(current);
            labels.Add(new GUIContent("(pool no longer a Soul Fish Area)"));
            index = ids.Count - 1;
        }

        int chosen = EditorGUILayout.Popup(new GUIContent("Opens Gate",
            "Which Soul Fish Area pool's gate solving the puzzle opens. Nearest gate: whichever stands " +
            "closest to this screen."), index, labels.ToArray());
        edited.opensGate = ids[chosen];
    }

    // ─────────────────────────────────────────────
    // BUILDING
    // ─────────────────────────────────────────────

    private const string GatePuzzleChild = "Puzzle";

    /// <summary>
    /// The Gate Puzzle Tuner moved the shape of <paramref name="preset"/>: every rim node with a
    /// screen showing a gate puzzle in it is rebuilt after the Rebuild Delay, so the tuner's edits
    /// show without a Generate.
    /// </summary>
    private void OnGatePuzzleShapeChanged(GatePuzzlePreset preset)
    {
        if (_data?.rimNodes == null || preset == null) return;
        foreach (var rim in _data.rimNodes)
        {
            if (rim == null) continue;
            if (!WearsGatePuzzle(rim.ToppingOn(1), preset) &&
                !(rim.side == LevelSelectDesignerData.RimNodeSide.Both && WearsGatePuzzle(rim.ToppingOn(-1), preset)))
                continue;

            string nodeId = rim.nodeId;
            s_towerFieldsEdited = true;   // the paused rebuild — the tuner's fields are dragged
            RebuildAfterTowerEdit("RimNode:" + nodeId, () => RebuildRimNodesAt(nodeId));
        }
        Repaint();
    }

    private static bool WearsGatePuzzle(LevelSelectDesignerData.RimNodeTopping topping, GatePuzzlePreset preset)
        => topping != null && topping.screen
           && topping.screenShows == LevelSelectDesignerData.ScreenShows.GatePuzzle
           && topping.gatePuzzlePreset == preset;

    // How far in front of the screen's glow the puzzle's slab stands, in metres.
    private const float GatePuzzleOffset = 0.001f;

    /// <summary>
    /// The gate puzzle on a screen, built as river run stone like every other generated piece and
    /// drawn in the river material: the slab with its grooves and cups, and the sphere on its rod
    /// resting in the middle, under a frame that undoes the screen's stretch so it is all in metres. The
    /// shape comes from the screen's preset (the Gate Puzzle Tuner's while it is live on it), the
    /// stones from the Run Shading Tuner's Gate Puzzles Designation. What the puzzle was built to
    /// is handed to <paramref name="puzzle"/>, which plays by it.
    /// </summary>
    private void BuildGatePuzzle(GameObject screen, LevelSelectGatePuzzleInteract puzzle, string nodeId, int side,
                                 float rimTopWorldY)
    {
        string label = $"{SanitiseAssetName(nodeId)}_{(side > 0 ? "R" : "L")}";

        Vector3 s      = screen.transform.lossyScale;
        float   width  = Mathf.Max(Mathf.Abs(s.x), 1e-4f);
        float   height = Mathf.Max(Mathf.Abs(s.y), 1e-4f);

        var frame = new GameObject(GatePuzzleChild);
        Undo.RegisterCreatedObjectUndo(frame, "Place Gate Puzzle");
        frame.transform.SetParent(screen.transform, false);
        frame.transform.localPosition = new Vector3(0f, 0f, -GatePuzzleOffset);
        frame.transform.localScale    = new Vector3(1f / width, 1f / height, 1f / Mathf.Max(Mathf.Abs(s.z), 1e-4f));

        // The rim top in the frame's own height, which the waterline is placed off — measured up
        // the screen's lean, so a leaning screen's frame reads it as it stands.
        float rimTopY = (rimTopWorldY - frame.transform.position.y) / Mathf.Max(frame.transform.up.y, 0.1f);

        var built = GatePuzzleMesh.Build(GatePuzzlePreset.Resolve(puzzle.preset), width, height,
                                         StoneShadingForBuild, rimTopY);

        var backdrop = SaveGeneratedMesh($"GatePuzzle_{label}", built.backdrop);
        var handle   = SaveGeneratedMesh($"GatePuzzleHandle_{label}", built.handle);
        if (backdrop != null) NewMeshChild(frame, "Backdrop", backdrop);
        if (handle != null)
        {
            var go = NewMeshChild(frame, "Handle", handle);
            go.transform.localPosition = Vector3.zero;
            puzzle.handle = go.transform;
        }

        puzzle.armX         = built.armX;
        puzzle.armY         = built.armY;
        puzzle.nodeRadius   = built.nodeRadius;
        puzzle.sphereRadius = built.sphereRadius;
        puzzle.sphereZ      = built.sphereZ;
    }

    /// <summary>
    /// The one material every screen's picture shares — plain unlit, see-through, so the picture is
    /// its art and fades over the glow behind it. Made the first time it is asked for.
    /// </summary>
    private static Material RimNodeScreenPictureMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(RimNodeScreenPictureMaterialPath);
        if (mat != null) return mat;

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            Debug.LogWarning("[LevelSelectDesigner] URP Unlit shader not found — rim node screen " +
                             "pictures are left without a material.");
            return null;
        }

        mat = new Material(shader) { name = "RimNodeScreenPictureMat" };
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 1f);   // transparent
        mat.SetFloat("_Blend", 0f);     // alpha
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;

        AssetDatabase.CreateAsset(mat, RimNodeScreenPictureMaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    /// <summary>
    /// Everything a screen carries once it is placed: the picture quad just in front of it (or the
    /// gate puzzle on it), the point that notices the boat, the interaction, and its camera brought
    /// up to date. With Interact off none of it is left on the screen, so generating again takes it
    /// away. <paramref name="rimTopWorldY"/> is the rim top beside the screen, in the world.
    /// </summary>
    private void ApplyScreenInteract(GameObject screen, LevelSelectDesignerData.RimNodeTopping topping,
                                     string nodeId, int side, float width, float height, float rimTopWorldY)
    {
        var interact = topping.interact;

        // The camera first — it is there or not by the toggle, whatever Interact is.
        var camera = RefreshScreenCamera(screen.transform, topping, nodeId, side, width, height);

        if (interact == null || !interact.enabled) return;

        if (topping.screenShows == LevelSelectDesignerData.ScreenShows.GatePuzzle)
        {
            var puzzlePoint = Undo.AddComponent<LevelSelectInteractPoint>(screen);
            var puzzle      = Undo.AddComponent<LevelSelectGatePuzzleInteract>(screen);

            puzzlePoint.prompt  = interact.prompt;
            puzzlePoint.radius  = interact.radius;
            puzzle.preset       = topping.gatePuzzlePreset;
            puzzle.opensGate    = topping.opensGate ?? "";
            puzzle.screenCamera = camera;
            BuildGatePuzzle(screen, puzzle, nodeId, side, rimTopWorldY);

            EditorUtility.SetDirty(puzzlePoint);
            EditorUtility.SetDirty(puzzle);
            return;
        }

        // Just in front of the glow, the size of the screen (the parent's scale), hidden until pressed.
        var picture = new GameObject(ScreenPictureChild);
        Undo.RegisterCreatedObjectUndo(picture, "Place Rim Node Screen");
        picture.transform.SetParent(screen.transform, false);
        picture.transform.localPosition = new Vector3(0f, 0f, -0.001f);
        picture.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var renderer = picture.AddComponent<MeshRenderer>();
        renderer.sharedMaterial    = RimNodeScreenPictureMaterial();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.enabled           = false;

        var point  = Undo.AddComponent<LevelSelectInteractPoint>(screen);
        var action = Undo.AddComponent<LevelSelectScreenInteract>(screen);

        point.prompt = interact.prompt;
        point.radius = interact.radius;

        // The library is a real asset, so this reference survives the designer's workspace copy.
        action.library      = _data.posterLibrary;
        action.posterName   = interact.posterName;
        action.picture      = renderer;
        action.fadeTime     = topping.screenFadeTime;
        action.screenCamera = camera;

        EditorUtility.SetDirty(point);
        EditorUtility.SetDirty(action);
    }

    /// <summary>
    /// A screen's camera, just after the screen was placed: spawned when the toggle is on and it has
    /// none, moved and turned with the screen when the screen now stands somewhere else, and
    /// switched on or off with the toggle.
    /// </summary>
    private LevelSelectScreenCamera RefreshScreenCamera(Transform screen, LevelSelectDesignerData.RimNodeTopping topping,
                                                        string nodeId, int side, float width, float height)
    {
        Vector3 centre = screen.position;
        Vector3 facing = -screen.forward;   // the screen looks out into the river, its back to the wall
        facing.y = 0f;
        if (facing.sqrMagnitude < 1e-8f) facing = Vector3.forward;
        facing.Normalize();

        var camera = FindScreenCamera(nodeId, side);
        if (camera == null)
        {
            if (!topping.screenCamera) return null;
            return SpawnScreenCamera(nodeId, side, centre, facing, width, height);
        }

        // Pinned: the screen moved or turned, the camera goes with it, keeping how it was set by hand.
        Vector3    pinnedFacing = camera.screenFacing.sqrMagnitude > 1e-8f ? camera.screenFacing.normalized : facing;
        Quaternion turn         = Quaternion.FromToRotation(pinnedFacing, facing);
        bool moved  = (centre - camera.screenCentre).sqrMagnitude > 1e-10f;
        bool turned = Quaternion.Angle(turn, Quaternion.identity) > 0.01f;
        if (moved || turned)
        {
            Undo.RecordObject(camera.transform, "Move Screen Camera");
            camera.transform.SetPositionAndRotation(
                centre + turn * (camera.transform.position - camera.screenCentre),
                turn * camera.transform.rotation);

            Undo.RecordObject(camera, "Move Screen Camera");
            camera.screenCentre = centre;
            camera.screenFacing = facing;
            EditorUtility.SetDirty(camera);
        }

        if (camera.gameObject.activeSelf != topping.screenCamera)
        {
            Undo.RecordObject(camera.gameObject, "Screen Camera");
            camera.gameObject.SetActive(topping.screenCamera);
        }
        return camera;
    }

    /// <summary>
    /// A new camera for a screen: at the angle set by hand on World2's first fish pool puzzle screen,
    /// sized to the screen (the straight-on distance at which it would fill most of the view, scaled
    /// by that angle's place), with the follow camera's lens and a near clip
    /// close enough not to cut into it. Kept switched off — the follow camera stands where it does.
    /// </summary>
    private LevelSelectScreenCamera SpawnScreenCamera(string nodeId, int side, Vector3 centre, Vector3 facing,
                                                      float width, float height)
    {
        var follow = Object.FindAnyObjectByType<LevelSelectCameraController>();

        var lens = LensSettings.Default;
        if (follow != null && follow.cam != null) lens = follow.cam.Lens;
        if (follow != null && follow.defaultVerticalFOV > 0f) lens.FieldOfView = follow.defaultVerticalFOV;

        float aspect  = Camera.main != null && Camera.main.aspect > 0f ? Camera.main.aspect : 16f / 9f;
        float tanHalf = Mathf.Tan(0.5f * lens.FieldOfView * Mathf.Deg2Rad);
        float back    = Mathf.Max(0.5f * height / tanHalf, 0.5f * width / (tanHalf * aspect)) / ScreenCameraFill;
        lens.NearClipPlane = Mathf.Min(lens.NearClipPlane, back * 0.25f);

        Vector3 right = Vector3.Cross(Vector3.up, facing);
        Vector3 at    = centre + back * (facing * ScreenCameraOut + right * ScreenCameraRight
                                         + Vector3.up * ScreenCameraUp);
        Quaternion look = Quaternion.AngleAxis(ScreenCameraYaw, Vector3.up)
                        * Quaternion.LookRotation(-facing, Vector3.up)
                        * Quaternion.Euler(ScreenCameraPitch, 0f, 0f);

        var parent = FindOrCreateParent(ScreenCamerasParent);
        var go     = new GameObject(ScreenCameraName(nodeId, side));
        Undo.RegisterCreatedObjectUndo(go, "Screen Camera");
        go.transform.SetParent(parent.transform, false);
        go.transform.SetPositionAndRotation(at, look);

        var cam = go.AddComponent<CinemachineCamera>();
        cam.Lens    = lens;
        cam.enabled = false;

        var screenCamera = go.AddComponent<LevelSelectScreenCamera>();
        screenCamera.nodeId       = nodeId;
        screenCamera.side         = side;
        screenCamera.screenCentre = centre;
        screenCamera.screenFacing = facing;
        return screenCamera;
    }

    /// <summary>
    /// Every screen camera switched on or off with its toggle, and removed once its screen is gone —
    /// its rim node taken away, that side no longer a screen. Called from MarkDirty, in the same undo
    /// step as the edit, and from Generate. Spawning and pinning happen where the screen is placed.
    /// </summary>
    private void SyncScreenCameras()
    {
        if (_data == null) return;
        var parent = FindParent(ScreenCamerasParent);
        if (parent == null) return;

        foreach (var camera in parent.GetComponentsInChildren<LevelSelectScreenCamera>(true).ToList())
        {
            var rim = _data.RimNodeAt(camera.nodeId);
            bool screenThere = rim != null && CanHoldRimNode(camera.nodeId, out _) &&
                               RimSides(rim.side).Contains(camera.side) &&
                               rim.ToppingOn(camera.side).HasScreen;
            if (!screenThere)
            {
                Undo.DestroyObjectImmediate(camera.gameObject);
                continue;
            }

            bool on = rim.ToppingOn(camera.side).screenCamera;
            if (camera.gameObject.activeSelf != on)
            {
                Undo.RecordObject(camera.gameObject, "Screen Camera");
                camera.gameObject.SetActive(on);
            }
        }
    }
}

#endif
