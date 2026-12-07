using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.Reflection;
using System;
using UnityEngine.Rendering;

public class GizmoManagerWindow : EditorWindow
{
    struct GizmoEntry
    {
        public Type type;
        public bool hasDrawGizmos;
        public bool hasDrawGizmosSelected;
        public int  instanceCount;
        public bool gizmoEnabled;
        public int  classID;
    }

    // Built-in collider classIDs (stable across Unity versions: Box, Sphere, Capsule, Mesh, Terrain, Wheel)
    static readonly int[] ColliderClassIDs = { 65, 135, 136, 64, 39, 146 };

    List<GizmoEntry> entries              = new List<GizmoEntry>();
    Vector2          scroll;
    bool             annotationsAvailable;
    bool             showColliders        = true;
    bool             showCanvases         = true;

    // Filter and opacity. Both exist for the same reason: when a dozen scripts draw into the same
    // patch of scene, the listing is too long to find the one you care about and the drawing is
    // too crowded to read. Narrowing the list and thinning everything else is how you get one
    // system visible on its own without turning the others off and losing the comparison.
    string           filter               = "";
    bool             onlyActive           = false;
    bool             onlyInScene          = false;
    float            gizmoOpacity         = 1f;

    enum SortOrder { Name, InScene, Enabled }

    // Serialized so the choice survives a recompile while the window stays open.
    [SerializeField] SortOrder sortOrder  = SortOrder.Name;

    const string OpacityKey = "FogTools.GizmoManager.Opacity";

    /// <summary>
    /// Read by gizmo drawing code that opts in, so a system can thin itself without every script
    /// needing its own slider. Stored in EditorPrefs so it survives a domain reload, which happens
    /// on every recompile and would otherwise reset it mid-session.
    /// </summary>
    public static float GizmoOpacity =>
        Mathf.Clamp01(EditorPrefs.GetFloat(OpacityKey, 1f));

    // AnnotationUtility reflection handles
    MethodInfo mGetAnnotations;
    MethodInfo mSetGizmoEnabled;
    FieldInfo  fClassID;
    FieldInfo  fScriptClass;
    FieldInfo  fGizmoEnabled;

    [MenuItem("Tools/Scene and Assets/Gizmo Manager", false, 1000)]
    static void Open() => GetWindow<GizmoManagerWindow>("Gizmo Manager");

    void OnEnable()
    {
        gizmoOpacity = EditorPrefs.GetFloat(OpacityKey, 1f);
        OnEnableInner();
    }

    void OnSelectionChange()
    {
        SortEntries();
        Repaint();
    }

    void OnEnableInner()
    {
        InitAnnotations();
        Refresh();
    }

    // -------------------------------------------------------------------------
    // AnnotationUtility reflection setup
    // -------------------------------------------------------------------------

    void InitAnnotations()
    {
        var annType = typeof(Editor).Assembly.GetType("UnityEditor.AnnotationUtility");
        if (annType == null) return;

        mGetAnnotations  = annType.GetMethod("GetAnnotations",  BindingFlags.Static | BindingFlags.NonPublic);
        mSetGizmoEnabled = annType.GetMethod("SetGizmoEnabled", BindingFlags.Static | BindingFlags.NonPublic);

        if (mGetAnnotations == null) return;

        var arr = mGetAnnotations.Invoke(null, null) as Array;
        if (arr == null || arr.Length == 0) return;

        var elemType  = arr.GetValue(0).GetType();
        fClassID      = elemType.GetField("classID");
        fScriptClass  = elemType.GetField("scriptClass");
        fGizmoEnabled = elemType.GetField("gizmoEnabled");

        annotationsAvailable = fClassID != null && fScriptClass != null && fGizmoEnabled != null;
    }

    Dictionary<string, (int classID, bool enabled)> GetAnnotationMap()
    {
        var map = new Dictionary<string, (int, bool)>(StringComparer.Ordinal);
        if (!annotationsAvailable) return map;

        var arr = mGetAnnotations.Invoke(null, null) as Array;
        if (arr == null) return map;

        foreach (var ann in arr)
        {
            string sc = fScriptClass.GetValue(ann) as string;
            if (string.IsNullOrEmpty(sc)) continue;
            map[sc] = ((int)fClassID.GetValue(ann), (int)fGizmoEnabled.GetValue(ann) != 0);
        }

        return map;
    }

    void ApplyToggle(GizmoEntry entry, bool enabled)
    {
        if (!annotationsAvailable || mSetGizmoEnabled == null) return;
        mSetGizmoEnabled.Invoke(null, new object[] { entry.classID, entry.type.Name, enabled ? 1 : 0, false });
    }

    // -------------------------------------------------------------------------
    // Refresh
    // -------------------------------------------------------------------------

    void Refresh()
    {
        entries.Clear();
        var annMap = GetAnnotationMap();

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (IsSystemAssembly(assembly)) continue;

            Type[] types;
            try   { types = assembly.GetTypes(); }
            catch { continue; }

            foreach (var type in types)
            {
                if (!typeof(MonoBehaviour).IsAssignableFrom(type) || type.IsAbstract) continue;

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public
                                         | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

                bool hasGizmos    = type.GetMethod("OnDrawGizmos",         flags) != null;
                bool hasSelected  = type.GetMethod("OnDrawGizmosSelected", flags) != null;
                if (!hasGizmos && !hasSelected) continue;

                bool enabled = true;
                int  classID = 114; // MonoBehaviour persistent type ID

                if (annMap.TryGetValue(type.Name, out var ann))
                {
                    enabled = ann.enabled;
                    classID = ann.classID;
                }

                entries.Add(new GizmoEntry
                {
                    type                  = type,
                    hasDrawGizmos         = hasGizmos,
                    hasDrawGizmosSelected = hasSelected,
                    instanceCount         = FindObjectsOfType(type).Length,
                    gizmoEnabled          = enabled,
                    classID               = classID,
                });
            }
        }

        SortEntries();
        showColliders = ReadColliderVisibility();
        showCanvases  = ReadCanvasVisibility();
    }

    // The order is a snapshot taken when sorted, not a live order: re-sorting every frame
    // would make a row jump out from under the cursor the moment you toggle it.
    void SortEntries()
    {
        // Scripts on the selected objects go above everything else, so the gizmo you're looking
        // at in the scene is the first row rather than somewhere down an alphabetical list.
        var onSelection = new HashSet<Type>();
        foreach (var go in Selection.gameObjects)
            foreach (var mb in go.GetComponents<MonoBehaviour>())
                if (mb != null) onSelection.Add(mb.GetType());

        entries.Sort((a, b) =>
        {
            bool aSel = onSelection.Contains(a.type), bSel = onSelection.Contains(b.type);
            if (aSel != bSel)
                return aSel ? -1 : 1;
            if (sortOrder == SortOrder.Enabled && a.gizmoEnabled != b.gizmoEnabled)
                return a.gizmoEnabled ? -1 : 1;
            if (sortOrder == SortOrder.InScene && a.instanceCount != b.instanceCount)
                return b.instanceCount.CompareTo(a.instanceCount);
            return string.Compare(a.type.Name, b.type.Name, StringComparison.Ordinal);
        });
    }

    static bool IsSystemAssembly(Assembly asm)
    {
        string n = asm.GetName().Name;
        return n.StartsWith("Unity",       StringComparison.Ordinal)
            || n.StartsWith("System",      StringComparison.Ordinal)
            || n.StartsWith("Mono.",       StringComparison.Ordinal)
            || n.StartsWith("mscorlib",    StringComparison.Ordinal)
            || n.StartsWith("netstandard", StringComparison.Ordinal)
            || n.StartsWith("Microsoft.",  StringComparison.Ordinal)
            || n.StartsWith("nunit.",      StringComparison.Ordinal);
    }

    // -------------------------------------------------------------------------
    // GUI
    // -------------------------------------------------------------------------

    void OnGUI()
    {
        // Toolbar
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Gizmo Manager", EditorStyles.boldLabel);
        GUILayout.Space(6);
        GUILayout.Label("Sort", EditorStyles.miniLabel, GUILayout.Width(28));
        var newSort = (SortOrder)EditorGUILayout.Popup((int)sortOrder,
            new[] { "Name", "In Scene", "Enabled" }, EditorStyles.toolbarDropDown, GUILayout.Width(72));
        if (newSort != sortOrder)
        {
            sortOrder = newSort;
            SortEntries();
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("All On",  EditorStyles.toolbarButton, GUILayout.Width(52))) SetAll(true);
        if (GUILayout.Button("All Off", EditorStyles.toolbarButton, GUILayout.Width(52))) SetAll(false);
        GUILayout.Space(6);
        bool newShowColliders = GUILayout.Toggle(showColliders, "Colliders", EditorStyles.toolbarButton, GUILayout.Width(65));
        if (newShowColliders != showColliders)
        {
            showColliders = newShowColliders;
            SetCollidersVisible(showColliders);
        }
        bool newShowCanvases = GUILayout.Toggle(showCanvases, "Canvases", EditorStyles.toolbarButton, GUILayout.Width(65));
        if (newShowCanvases != showCanvases)
        {
            showCanvases = newShowCanvases;
            SetCanvasesVisible(showCanvases);
        }
        bool newDistantFade = GUILayout.Toggle(SceneViewDistantFade.Shown, new GUIContent("Distant Fade",
            "Show the level select's Distant Fade Planes in the Scene view. Off clears both from " +
            "Scene view cameras only — the Game view and play mode keep them."),
            EditorStyles.toolbarButton, GUILayout.Width(84));
        if (newDistantFade != SceneViewDistantFade.Shown) SceneViewDistantFade.Shown = newDistantFade;
        bool newFog = GUILayout.Toggle(SceneViewFogGizmos.Shown, new GUIContent("Fog",
            "Show the fog's gizmos in the Scene view — every fog repeller, and whichever other " +
            "layers are ticked in the ▾ beside this."),
            EditorStyles.toolbarButton, GUILayout.Width(36));
        if (newFog != SceneViewFogGizmos.Shown) SceneViewFogGizmos.Shown = newFog;
        Rect fogMenuRect = GUILayoutUtility.GetRect(new GUIContent("▾"), EditorStyles.toolbarDropDown,
                                                    GUILayout.Width(18));
        if (GUI.Button(fogMenuRect, new GUIContent("", "Which fog gizmos the Fog button shows."),
                       EditorStyles.toolbarDropDown))
            SceneViewFogGizmos.ShowLayerMenu(fogMenuRect);
        bool newDesignerOverlay = GUILayout.Toggle(LevelSelectDesignerOverlay.Shown, new GUIContent("Designer Overlay",
            "Select a piece the Level Designer generated to see the name of each of its bits " +
            "written on it. A piece generated before this existed shows nothing until it is generated again. " +
            "Whatever is picked on a designer's map with the Select tool gets a white line round it. " +
            "Also shows the Lighting window's Lit Areas — their circles and lines to the light — and, for whatever " +
            "is selected in a designer, where the features on it will go before GENERATE: a wall node's archway, " +
            "porthole, Destruction hole, column, tower base, face and carving (all of a selected wall's nodes), " +
            "and a river node's carving."),
            EditorStyles.toolbarButton, GUILayout.Width(104));
        if (newDesignerOverlay != LevelSelectDesignerOverlay.Shown) LevelSelectDesignerOverlay.Shown = newDesignerOverlay;
        bool newInfluence = GUILayout.Toggle(SceneViewCameraInfluenceGizmos.Shown, new GUIContent("Camera Influence",
            "Show every Camera Influence box in the Scene view at once. The node selected in the External " +
            "Environment Designer is drawn brighter, with its label."),
            EditorStyles.toolbarButton, GUILayout.Width(104));
        if (newInfluence != SceneViewCameraInfluenceGizmos.Shown) SceneViewCameraInfluenceGizmos.Shown = newInfluence;
        // TEMP — Show Fill (2026-12-06): the boat light's Reflection Fill on the water, red where it
        // is laid on, blue the pool; logs [ReflFill]. Remove once Reflection Fill shows.
        bool newShowFill = GUILayout.Toggle(RiverReflectionSettings.ShowFill, new GUIContent("Show Fill",
            "TEMP — paints the water by the boat light's Reflection Fill: red where it is laid on, blue the " +
            "pool it would fill. Logs [ReflFill] every 2 s while on."),
            EditorStyles.toolbarButton, GUILayout.Width(62));
        if (newShowFill != RiverReflectionSettings.ShowFill)
        {
            RiverReflectionSettings.ShowFill = newShowFill;
            RiverReflectionSettings.PushDebug();
            SceneView.RepaintAll();
        }
        // TEMP — Boat Light view (2026-12-06): what the LS boat's stone gets of the scene's light.
        // Remove once the boat's missing scene lighting is found.
        int newBoatView = EditorGUILayout.Popup(BoatMaterialPreset.DebugView,
            new[] { "Boat View: Off", "Boat View: Baked Shadow", "Boat View: Stone", "Boat View: Light" },
            EditorStyles.toolbarDropDown, GUILayout.Width(150));
        if (newBoatView != BoatMaterialPreset.DebugView)
        {
            BoatMaterialPreset.DebugView = newBoatView;
            BoatMaterialPreset.PushDebugView();
            SceneView.RepaintAll();
        }
        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(55))) Refresh();
        EditorGUILayout.EndHorizontal();

        // ── Filter ───────────────────────────────────────────────────────────
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Find", EditorStyles.miniLabel, GUILayout.Width(30));
        string newFilter = GUILayout.TextField(filter, EditorStyles.toolbarSearchField,
                                               GUILayout.MinWidth(120));
        if (newFilter != filter) filter = newFilter;
        if (GUILayout.Button("×", EditorStyles.toolbarButton, GUILayout.Width(20))) filter = "";

        GUILayout.Space(6);
        onlyActive  = GUILayout.Toggle(onlyActive,  "Active",   EditorStyles.toolbarButton,
                                       GUILayout.Width(52));
        onlyInScene = GUILayout.Toggle(onlyInScene, "In Scene", EditorStyles.toolbarButton,
                                       GUILayout.Width(62));
        EditorGUILayout.EndHorizontal();

        // ── Opacity ──────────────────────────────────────────────────────────
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Opacity", EditorStyles.miniLabel, GUILayout.Width(48));
        float newOpacity = GUILayout.HorizontalSlider(gizmoOpacity, 0.05f, 1f,
                                                      GUILayout.MinWidth(100));
        GUILayout.Label($"{newOpacity:0.00}", EditorStyles.miniLabel, GUILayout.Width(34));
        if (!Mathf.Approximately(newOpacity, gizmoOpacity))
        {
            gizmoOpacity = newOpacity;
            EditorPrefs.SetFloat(OpacityKey, gizmoOpacity);
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        if (!annotationsAvailable)
            EditorGUILayout.HelpBox("AnnotationUtility unavailable — toggles disabled.", MessageType.Warning);

        if (entries.Count == 0)
        {
            EditorGUILayout.HelpBox("No scripts with OnDrawGizmos or OnDrawGizmosSelected found.", MessageType.Info);
            return;
        }

        // Column headers
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("",           GUILayout.Width(20));  // toggle
        GUILayout.Label("Script",     GUILayout.Width(190));
        GUILayout.Label("Gizmos",     GUILayout.Width(52));
        GUILayout.Label("Selected",   GUILayout.Width(62));
        GUILayout.Label("In Scene",   GUILayout.Width(58));
        EditorGUILayout.EndHorizontal();

        scroll = EditorGUILayout.BeginScrollView(scroll);

        int shown = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var  entry   = entries[i];
            bool inScene = entry.instanceCount > 0;

            if (filter.Length > 0 &&
                entry.type.Name.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            if (onlyActive  && !entry.gizmoEnabled) continue;
            if (onlyInScene && !inScene)            continue;
            shown++;

            EditorGUILayout.BeginHorizontal();

            // Visibility toggle
            EditorGUI.BeginDisabledGroup(!annotationsAvailable);
            bool newEnabled = EditorGUILayout.Toggle(entry.gizmoEnabled, GUILayout.Width(20));
            EditorGUI.EndDisabledGroup();

            if (newEnabled != entry.gizmoEnabled)
            {
                ApplyToggle(entry, newEnabled);
                entry.gizmoEnabled = newEnabled;
                entries[i] = entry;
                SceneView.RepaintAll();
            }

            // Dim row if gizmo is disabled
            if (!entry.gizmoEnabled) GUI.color = new Color(1f, 1f, 1f, 0.45f);

            if (GUILayout.Button(entry.type.Name, EditorStyles.linkLabel, GUILayout.Width(190)))
                PingScript(entry.type);

            GUILayout.Label(entry.hasDrawGizmos        ? "✓" : "–", GUILayout.Width(52));
            GUILayout.Label(entry.hasDrawGizmosSelected ? "✓" : "–", GUILayout.Width(62));

            if (inScene)
                GUI.color = new Color(0.5f, 1f, 0.5f);

            GUILayout.Label(inScene ? entry.instanceCount.ToString() : "–", GUILayout.Width(58));

            GUI.color = Color.white;

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();

        GUILayout.Space(2);
        bool filtering = filter.Length > 0 || onlyActive || onlyInScene;
        EditorGUILayout.LabelField(
            filtering ? $"{shown} of {entries.Count} script(s)" : $"{entries.Count} script(s)",
            EditorStyles.centeredGreyMiniLabel);
    }

    void SetAll(bool enabled)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            ApplyToggle(e, enabled);
            e.gizmoEnabled = enabled;
            entries[i] = e;
        }
        SceneView.RepaintAll();
    }

    bool ReadColliderVisibility()
    {
        if (!annotationsAvailable) return true;
        var arr = mGetAnnotations.Invoke(null, null) as Array;
        if (arr == null) return true;
        foreach (var ann in arr)
        {
            int cid = (int)fClassID.GetValue(ann);
            if (Array.IndexOf(ColliderClassIDs, cid) >= 0)
                if ((int)fGizmoEnabled.GetValue(ann) == 0) return false;
        }
        return true;
    }

    void SetCollidersVisible(bool visible)
    {
        if (mSetGizmoEnabled == null) return;
        foreach (int id in ColliderClassIDs)
            mSetGizmoEnabled.Invoke(null, new object[] { id, "", visible ? 1 : 0, false });
        SceneView.RepaintAll();
    }

    // Canvases are hidden with the Scene view's own visibility (the eye in the Hierarchy), so the
    // Game view and play mode still draw them and nothing is written into the scene file.
    static List<GameObject> RootCanvasObjects()
    {
        var list = new List<GameObject>();
        foreach (var canvas in FindObjectsOfType<Canvas>(true))
            if (canvas.isRootCanvas && !EditorUtility.IsPersistent(canvas))
                list.Add(canvas.gameObject);
        return list;
    }

    static bool ReadCanvasVisibility()
    {
        foreach (var go in RootCanvasObjects())
            if (!SceneVisibilityManager.instance.IsHidden(go, true)) return true;
        return RootCanvasObjects().Count == 0;
    }

    static void SetCanvasesVisible(bool visible)
    {
        var objects = RootCanvasObjects().ToArray();
        if (visible) SceneVisibilityManager.instance.Show(objects, true);
        else         SceneVisibilityManager.instance.Hide(objects, true);
        SceneView.RepaintAll();
    }

    static void PingScript(Type type)
    {
        foreach (var guid in AssetDatabase.FindAssets($"t:MonoScript {type.Name}"))
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (script != null && script.GetClass() == type)
            {
                EditorGUIUtility.PingObject(script);
                Selection.activeObject = script;
                return;
            }
        }
    }
}

/// <summary>
/// The Gizmo Manager's Distant Fade toggle. Off, every Scene view camera renders with both Distant
/// Fade Planes switched off — each at no opacity and no saturation change, and the bottom gradient
/// pushed out of the world — and the real numbers go straight back after it, so the Game view,
/// play mode and builds never see the difference. Nothing is written to the preset or the scene;
/// the choice lives in EditorPrefs.
/// </summary>
[InitializeOnLoad]
static class SceneViewDistantFade
{
    // The old key, kept so the switch remembers where it was left before the rename.
    const string ShownKey = "FogTools.GizmoManager.SceneViewWhiteFade";

    static readonly int Opacity1Id       = Shader.PropertyToID("_DistantFadeOpacity1");
    static readonly int Opacity2Id       = Shader.PropertyToID("_DistantFadeOpacity2");
    static readonly int Overlay1Id       = Shader.PropertyToID("_DistantFadeOverlayOpacity1");
    static readonly int Overlay2Id       = Shader.PropertyToID("_DistantFadeOverlayOpacity2");
    static readonly int Saturation1Id    = Shader.PropertyToID("_DistantFadeSaturationShift1");
    static readonly int Saturation2Id    = Shader.PropertyToID("_DistantFadeSaturationShift2");
    static readonly int GradientBottomId = Shader.PropertyToID("_DistantFadeGradientBottom");

    // A Gradient Bottom far above the gradient's top at Y = 1 turns the smoothstep round, so the
    // white it adds is all but zero at any height the world reaches.
    const float NoGradientBottom = 1e6f;

    static bool  _swapped;
    static float _savedOpacity1, _savedOpacity2, _savedOverlay1, _savedOverlay2, _savedSaturation1, _savedSaturation2, _savedBottom;

    static SceneViewDistantFade()
    {
        RenderPipelineManager.beginCameraRendering += SwapOut;
        RenderPipelineManager.endCameraRendering   += PutBack;
    }

    public static bool Shown
    {
        get => EditorPrefs.GetBool(ShownKey, true);
        set
        {
            EditorPrefs.SetBool(ShownKey, value);
            SceneView.RepaintAll();
        }
    }

    static void SwapOut(ScriptableRenderContext context, Camera cam)
    {
        if (_swapped || cam.cameraType != CameraType.SceneView || Shown) return;

        _savedOpacity1    = Shader.GetGlobalFloat(Opacity1Id);
        _savedOpacity2    = Shader.GetGlobalFloat(Opacity2Id);
        _savedOverlay1    = Shader.GetGlobalFloat(Overlay1Id);
        _savedOverlay2    = Shader.GetGlobalFloat(Overlay2Id);
        _savedSaturation1 = Shader.GetGlobalFloat(Saturation1Id);
        _savedSaturation2 = Shader.GetGlobalFloat(Saturation2Id);
        _savedBottom      = Shader.GetGlobalFloat(GradientBottomId);
        _swapped = true;

        Shader.SetGlobalFloat(Opacity1Id,       0f);
        Shader.SetGlobalFloat(Opacity2Id,       0f);
        Shader.SetGlobalFloat(Overlay1Id,       0f);
        Shader.SetGlobalFloat(Overlay2Id,       0f);
        Shader.SetGlobalFloat(Saturation1Id,    0f);
        Shader.SetGlobalFloat(Saturation2Id,    0f);
        Shader.SetGlobalFloat(GradientBottomId, NoGradientBottom);
    }

    static void PutBack(ScriptableRenderContext context, Camera cam)
    {
        if (!_swapped) return;
        Shader.SetGlobalFloat(Opacity1Id,       _savedOpacity1);
        Shader.SetGlobalFloat(Opacity2Id,       _savedOpacity2);
        Shader.SetGlobalFloat(Overlay1Id,       _savedOverlay1);
        Shader.SetGlobalFloat(Overlay2Id,       _savedOverlay2);
        Shader.SetGlobalFloat(Saturation1Id,    _savedSaturation1);
        Shader.SetGlobalFloat(Saturation2Id,    _savedSaturation2);
        Shader.SetGlobalFloat(GradientBottomId, _savedBottom);
        _swapped = false;
    }
}
