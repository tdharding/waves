using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Edits a <see cref="RendererPreset"/>: the renderer's feature list, one entry per pass, drawn
/// by <see cref="RendererPresetFeature"/> on the URP renderer in list order.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — the Game and Scene views follow
/// straight away. Nothing reaches the preset asset until Save. Turning the toggle off, loading,
/// or closing the window hands the renderer back to the preset's saved settings.
///
/// The SSAO entry is Unity's own SSAO feature on each renderer using this preset; the tuner
/// writes its tick and values onto that feature.
/// </summary>
public class RendererTuner : EditorWindow, ITunerFreshLoad
{
    public const string Folder = "Assets/Settings/RendererPresets";

    [MenuItem("Tools/Rendering/Renderer Tuner", false, 200)]
    public static void Open() => GetWindow<RendererTuner>("Renderer Tuner").Show();

    public static void Open(RendererPreset preset)
    {
        var w = GetWindow<RendererTuner>("Renderer Tuner");
        if (preset != null && preset != w.activePreset && PresetEditing.ConfirmLeave(w)) w.SetActivePreset(preset);
        w.Show();
    }

    private const string PrefPreset = "RendererTuner_PresetGUID";

    [SerializeField] private RendererPreset activePreset;
    [SerializeField] private RendererPreset loadedPreset;
    [SerializeField] private bool           applyLive = true;
    [SerializeField] private RendererPreset working;
    [SerializeField] private List<bool>     _open = new List<bool>();

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(RendererTuner));
    private Vector2          _scroll;
    private System.Action    _afterDraw;   // list edits (add / move / remove), made once the list is drawn

    static readonly string[] SsaoMethods  = { "Blue Noise", "Interleaved Gradient" };
    static readonly string[] SsaoSources  = { "Depth", "Depth Normals" };
    static readonly string[] SsaoNormals  = { "Low", "Medium", "High" };
    static readonly string[] SsaoSamples  = { "High (12)", "Medium (8)", "Low (4)" };
    static readonly string[] SsaoBlur     = { "High (Bilateral)", "Medium (Gaussian)", "Low (Kawase)" };

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<RendererPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<RendererPreset>(path);
            }
        }

        // DontSave, not HideAndDontSave — that one carries NotEditable, which greys out every
        // field drawn from this copy.
        working.hideFlags = HideFlags.DontSave;

        _so = new SerializedObject(working);
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.update += RemindToSave;
        TakeOver();
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        EditorApplication.update -= RemindToSave;
        HandBack();
    }

    private void OnDestroy()
    {
        if (working != null) DestroyImmediate(working);
    }

    // Only once the row's preset was really loaded: before that the fields may hold defaults,
    // which would stand in for the preset on the renderer.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
        {
            RendererPreset.SetLive(activePreset, working);
            WriteSsao(activePreset, working);
        }
        else
        {
            RendererPreset.EndLive();
            WriteSsao(activePreset, activePreset);
        }
        Refresh();
    }

    private void HandBack()
    {
        RendererPreset.EndLive();
        WriteSsao(activePreset, activePreset);
        Refresh();
    }

    private static void Refresh()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        InternalEditorUtility.RepaintAllViews();
    }

    /// <summary>The Apply Live switch — also flipped by the Editor Load Monitor.</summary>
    public bool ApplyLive
    {
        get => applyLive;
        set
        {
            if (value == applyLive) return;
            applyLive = value;
            if (applyLive) TakeOver(); else HandBack();
            Repaint();
        }
    }

    private void OnUndoRedo()
    {
        _so?.Update();
        working.MarkChanged();
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) WriteSsao(activePreset, working);
        Refresh();
        Repaint();
    }

    // ─────────────────────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        // An edit, Load or Save brings the "unsaved changes?" check forward, so closing straight
        // after asks right. In a finally, so a button that ends in ExitGUI still counts.
        EditorGUI.BeginChangeCheck();
        try     { DrawTuner(); }
        finally { if (EditorGUI.EndChangeCheck()) _saveReminder.Edited(); }
    }

    private void DrawTuner()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.FlexibleSpace();
            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live",
                                         EditorStyles.toolbarButton, GUILayout.Width(80));
        }

        DrawPresetRow();
        DrawUsedBy();

        if (_so == null || _so.targetObject != working) _so = new SerializedObject(working);
        _so.Update();

        var entries = _so.FindProperty(nameof(RendererPreset.entries));
        while (_open.Count < entries.arraySize) _open.Add(false);

        EditorGUILayout.Space();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        for (int i = 0; i < entries.arraySize; i++)
            DrawEntry(entries, i);

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            if (EditorGUILayout.DropdownButton(new GUIContent("Add ▾"), FocusType.Passive, GUILayout.Width(80)))
                ShowAddMenu();
        }

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties())
            Edited();

        if (_afterDraw != null)
        {
            var act = _afterDraw;
            _afterDraw = null;
            Undo.RecordObject(working, "Renderer Tuner");
            act();
            _so.Update();
            Edited();
            GUIUtility.ExitGUI();
        }
    }

    private void Edited()
    {
        working.MarkChanged();
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) WriteSsao(activePreset, working);
        Refresh();
    }

    // One entry: a fold-out row (tick, name, kind, ▲ ▼ ✕), and its settings under it.
    private void DrawEntry(SerializedProperty entries, int i)
    {
        var e    = entries.GetArrayElementAtIndex(i);
        var kind = (RendererPresetKind)e.FindPropertyRelative(nameof(RendererPresetEntry.kind)).enumValueIndex;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _open[i] = GUILayout.Toggle(_open[i], _open[i] ? "▾" : "▸", EditorStyles.label, GUILayout.Width(14));
                var on = e.FindPropertyRelative(nameof(RendererPresetEntry.on));
                on.boolValue = EditorGUILayout.Toggle(on.boolValue, GUILayout.Width(16));
                var name = e.FindPropertyRelative(nameof(RendererPresetEntry.name));
                name.stringValue = EditorGUILayout.TextField(name.stringValue);
                GUILayout.Label(RendererPresetMigration.Label(kind), EditorStyles.miniLabel, GUILayout.Width(100));

                int at = i;
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(22)))
                        _afterDraw = () => Move(at, at - 1);
                using (new EditorGUI.DisabledScope(i == entries.arraySize - 1))
                    if (GUILayout.Button("▼", EditorStyles.miniButtonMid, GUILayout.Width(22)))
                        _afterDraw = () => Move(at, at + 1);
                if (GUILayout.Button("✕", EditorStyles.miniButtonRight, GUILayout.Width(22)))
                    _afterDraw = () => Remove(at);
            }

            if (!_open[i]) return;

            EditorGUI.indentLevel++;
            if (kind == RendererPresetKind.Ssao) DrawSsao(e);
            else
            {
                Rel(e, nameof(RendererPresetEntry.cameras), "Cameras");
                Rel(e, nameof(RendererPresetEntry.timing),  "Timing");

                switch (kind)
                {
                    case RendererPresetKind.DrawObjects:
                        DrawDrawObjects(e);
                        break;
                    case RendererPresetKind.GlowFX:
                        Rel(e, nameof(RendererPresetEntry.material),         "Material");
                        Rel(e, nameof(RendererPresetEntry.glowLayer),        "Angel Glow Layer");
                        Rel(e, nameof(RendererPresetEntry.boatGlowLayer),    "Boat Glow Layer");
                        Rel(e, nameof(RendererPresetEntry.soulFishGlowLayer), "Soul Fish Glow Layer");
                        Rel(e, nameof(RendererPresetEntry.silhouetteShader), "Silhouette Shader");
                        break;
                    default:
                        Rel(e, nameof(RendererPresetEntry.material), "Material");
                        break;
                }
            }
            EditorGUI.indentLevel--;
        }
    }

    private static void DrawDrawObjects(SerializedProperty e)
    {
        Rel(e, nameof(RendererPresetEntry.queue),     "Queue");
        Rel(e, nameof(RendererPresetEntry.layers),    "Layers");
        Rel(e, nameof(RendererPresetEntry.passNames), "Shader Pass Names");

        var mode = e.FindPropertyRelative(nameof(RendererPresetEntry.overrideMode));
        EditorGUILayout.PropertyField(mode, new GUIContent("Override"));
        switch ((RenderObjects.RenderObjectsSettings.OverrideMaterialMode)mode.enumValueIndex)
        {
            case RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Material:
                Rel(e, nameof(RendererPresetEntry.overrideMaterial),     "Material");
                Rel(e, nameof(RendererPresetEntry.overrideMaterialPass), "Pass Index");
                break;
            case RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Shader:
                Rel(e, nameof(RendererPresetEntry.overrideShader),     "Shader");
                Rel(e, nameof(RendererPresetEntry.overrideShaderPass), "Pass Index");
                break;
        }

        var depth = e.FindPropertyRelative(nameof(RendererPresetEntry.overrideDepth));
        EditorGUILayout.PropertyField(depth, new GUIContent("Override Depth"));
        if (depth.boolValue)
        {
            EditorGUI.indentLevel++;
            Rel(e, nameof(RendererPresetEntry.depthTest),  "Depth Test");
            Rel(e, nameof(RendererPresetEntry.depthWrite), "Write Depth");
            EditorGUI.indentLevel--;
        }

        Rel(e, nameof(RendererPresetEntry.stencil),        "Stencil");
        Rel(e, nameof(RendererPresetEntry.cameraSettings), "Camera");
    }

    private static void DrawSsao(SerializedProperty e)
    {
        EditorGUILayout.LabelField("Unity's SSAO feature on the renderer: the tick and these values are written onto it.",
                                   EditorStyles.wordWrappedMiniLabel);
        var s = e.FindPropertyRelative(nameof(RendererPresetEntry.ssao));

        Popup(s, nameof(RendererPresetSsao.method), "Method", SsaoMethods);
        Rel(s, nameof(RendererPresetSsao.intensity),              "Intensity");
        Rel(s, nameof(RendererPresetSsao.radius),                 "Radius");
        Rel(s, nameof(RendererPresetSsao.falloff),                "Falloff Distance");
        Rel(s, nameof(RendererPresetSsao.directLightingStrength), "Direct Lighting Strength");
        Popup(s, nameof(RendererPresetSsao.source), "Source", SsaoSources);
        if (s.FindPropertyRelative(nameof(RendererPresetSsao.source)).intValue == 1)
            Popup(s, nameof(RendererPresetSsao.normalQuality), "Normal Quality", SsaoNormals);
        Popup(s, nameof(RendererPresetSsao.samples),     "Samples", SsaoSamples);
        Popup(s, nameof(RendererPresetSsao.blurQuality), "Blur Quality", SsaoBlur);
        Rel(s, nameof(RendererPresetSsao.downsample),  "Downsample");
        Rel(s, nameof(RendererPresetSsao.afterOpaque), "After Opaque");
    }

    private static void Rel(SerializedProperty parent, string property, string label)
    {
        var p = parent.FindPropertyRelative(property);
        EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
    }

    private static void Popup(SerializedProperty parent, string property, string label, string[] options)
    {
        var p = parent.FindPropertyRelative(property);
        p.intValue = EditorGUILayout.Popup(label, Mathf.Clamp(p.intValue, 0, options.Length - 1), options);
    }

    private void ShowAddMenu()
    {
        var menu = new GenericMenu();
        foreach (RendererPresetKind kind in System.Enum.GetValues(typeof(RendererPresetKind)))
        {
            var k = kind;
            bool oneSsao = k == RendererPresetKind.Ssao && working.entries.Any(x => x != null && x.kind == k);
            var label = new GUIContent(RendererPresetMigration.Label(k));
            if (oneSsao) menu.AddDisabledItem(label);
            else menu.AddItem(label, false, () => _afterDraw = () => Add(k));
        }
        menu.ShowAsContext();
    }

    private void Add(RendererPresetKind kind)
    {
        working.entries.Add(new RendererPresetEntry { kind = kind, name = RendererPresetMigration.Label(kind) });
        _open.Add(true);
        Repaint();
    }

    private void Move(int from, int to)
    {
        (working.entries[from], working.entries[to]) = (working.entries[to], working.entries[from]);
        while (_open.Count < working.entries.Count) _open.Add(false);
        (_open[from], _open[to]) = (_open[to], _open[from]);
    }

    private void Remove(int at)
    {
        working.entries.RemoveAt(at);
        if (at < _open.Count) _open.RemoveAt(at);
    }

    // Which renderers draw the active preset, so it is plain whether editing it changes anything.
    private void DrawUsedBy()
    {
        if (activePreset == null) return;
        var users = RenderersUsing(activePreset).Select(d => d.name).ToList();
        if (users.Count == 0)
            EditorGUILayout.HelpBox("No renderer draws this preset yet: put a RendererPreset feature on a URP " +
                                    "renderer and give it this preset.", MessageType.Warning);
        else
            EditorGUILayout.LabelField("Drawn by: " + string.Join(", ", users), EditorStyles.miniLabel);
    }

    private void DrawPresetRow()
    {
        var before = TunerLoadedPreset.TintRow(activePreset, loadedPreset);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset", "The renderer presets kept in " + Folder + "."),
                activePreset, Folder);

            var chosen = (RendererPreset)EditorGUILayout.ObjectField(
                picked, typeof(RendererPreset), false, GUILayout.Width(150f));

            if (chosen != activePreset) SetActivePreset(chosen);
        }
        GUI.backgroundColor = before;

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(activePreset == null))
                if (GUILayout.Button("Load")) LoadFromPreset();
            using (new EditorGUI.DisabledScope(!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)))
                if (GUILayout.Button("Save")) SaveToPreset();
            if (GUILayout.Button("Save as New")) SaveAsNewPreset();
        }

        TunerLoadedPreset.DrawNotLoaded(activePreset, loadedPreset);

        if (activePreset == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or build a list and Save as New. Apply Live " +
                "drives the renderers whose RendererPreset feature holds the active preset.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(RendererPreset preset)
    {
        HandBack();
        activePreset = preset;
        RememberPreset();
        if (activePreset != null) LoadFromPreset();
    }

    private void RememberPreset()
    {
        if (activePreset == null)
        {
            EditorPrefs.DeleteKey(PrefPreset);
            return;
        }

        EditorPrefs.SetString(
            PrefPreset,
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(activePreset)));
    }

    // Unity just opened: throw away the values the window carried over and load them fresh from
    // the preset in the Active Preset row (the designer names none for this tuner).
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        TunerFreshLoad.Logged(nameof(RendererTuner), activePreset, false);
        if (activePreset == null) return;

        LoadFromPreset();
    }

    private void LoadFromPreset()
    {
        if (activePreset == null) return;

        working.CopySettingsFrom(activePreset);
        loadedPreset = activePreset;
        _so = new SerializedObject(working);
        _open.Clear();
        TakeOver();
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (activePreset == null || !TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        if (ask && !EditorUtility.DisplayDialog(
                "Save Renderer Preset",
                reminder +
                $"Overwrite '{activePreset.name}' with the current tuner values?\n\n" +
                TunerSaveChanges.Describe(activePreset, p => p.CopySettingsFrom(working)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(activePreset, "Save Renderer Preset");
        activePreset.CopySettingsFrom(working);
        EditorUtility.SetDirty(activePreset);
        AssetDatabase.SaveAssetIfDirty(activePreset);
        TakeOver();

        Debug.Log($"[RendererTuner] Saved to {activePreset.name}");
    }

    // Ten minutes of changes the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave() => _saveReminder.Tick(this, activePreset,
        () => working != null && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)
            ? TunerSaveChanges.List(activePreset, p => p.CopySettingsFrom(working))
            : null,
        (unsaved, message) => (hasUnsavedChanges, saveChangesMessage) = (unsaved, message),
        reminder => SaveToPreset(reminder));

    // Save on the "unsaved changes" prompt when closing — that prompt has listed them already.
    public override void SaveChanges()
    {
        SaveToPreset(ask: false);
        base.SaveChanges();
    }

    private void SaveAsNewPreset()
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Renderer Preset", "NewRendererPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<RendererPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        Debug.Log($"[RendererTuner] Saved new preset at {path}");
    }

    // ─────────────────────────────────────────────────────────────
    // RENDERERS AND SSAO
    // ─────────────────────────────────────────────────────────────

    /// <summary>Every URP renderer with a RendererPreset feature holding <paramref name="preset"/>.</summary>
    public static IEnumerable<UniversalRendererData> RenderersUsing(RendererPreset preset)
    {
        if (preset == null) yield break;
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data != null && data.rendererFeatures.Any(f => f is RendererPresetFeature r && r.preset == preset))
                yield return data;
        }
    }

    /// <summary>
    /// Writes <paramref name="values"/>' SSAO entry (its tick and settings) onto Unity's SSAO
    /// feature on every renderer drawing <paramref name="preset"/>. No SSAO entry: left alone.
    /// </summary>
    public static void WriteSsao(RendererPreset preset, RendererPreset values)
    {
        if (preset == null || values == null) return;
        var entry = values.entries.FirstOrDefault(x => x != null && x.kind == RendererPresetKind.Ssao);
        if (entry == null) return;

        foreach (var data in RenderersUsing(preset))
        {
            var ssao = data.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().FirstOrDefault();
            if (ssao == null) continue;

            var so = new SerializedObject(ssao);
            var a  = entry.ssao;
            SetBool(so,  "m_Active",                          entry.on);
            SetInt(so,   "m_Settings.AOMethod",               a.method);
            SetInt(so,   "m_Settings.Source",                 a.source);
            SetInt(so,   "m_Settings.NormalSamples",          a.normalQuality);
            SetFloat(so, "m_Settings.Intensity",              a.intensity);
            SetFloat(so, "m_Settings.DirectLightingStrength", a.directLightingStrength);
            SetFloat(so, "m_Settings.Radius",                 a.radius);
            SetInt(so,   "m_Settings.Samples",                a.samples);
            SetInt(so,   "m_Settings.BlurQuality",            a.blurQuality);
            SetFloat(so, "m_Settings.Falloff",                a.falloff);
            SetBool(so,  "m_Settings.Downsample",             a.downsample);
            SetBool(so,  "m_Settings.AfterOpaque",            a.afterOpaque);

            if (so.ApplyModifiedPropertiesWithoutUndo())
            {
                data.SetDirty();
                EditorUtility.SetDirty(data);
            }
        }
    }

    static void SetInt(SerializedObject so, string path, int v)     { var p = so.FindProperty(path); if (p != null) p.intValue = v; }
    static void SetFloat(SerializedObject so, string path, float v) { var p = so.FindProperty(path); if (p != null) p.floatValue = v; }
    static void SetBool(SerializedObject so, string path, bool v)   { var p = so.FindProperty(path); if (p != null) p.boolValue = v; }
}
