using UnityEditor;
using UnityEngine;

/// <summary>
/// Drives how the level select's landscape hills are shaded — four stone variants and which
/// designation wears each — and saves what you land on to a
/// <see cref="LevelSelectLandscapePreset"/> for the designer to hold.
///
/// The same arrangement as the NomKabar Structure Material Tuner: the numbers are bare $Globals, so
/// sliders push straight into the shader, and while Apply Live is on this window hands its numbers
/// to <see cref="LandscapeShadingSettings.Live"/>, which the push prefers over any preset. Turning
/// the toggle off, or closing the window, gives the world back to its own preset.
/// </summary>
public class LevelSelectLandscapeTuner : EditorWindow, ITunerFollowsLevel
{
    [MenuItem("Tools/Tuners/Level Select Landscape Tuner", false, 221)]
    public static void Open() =>
        GetWindow<LevelSelectLandscapeTuner>("Level Select Landscape");

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(LevelSelectLandscapePreset preset)
    {
        var w = GetWindow<LevelSelectLandscapeTuner>("Level Select Landscape");
        bool other = preset != w.activePreset;
        if (preset != null && (other || !TunerLoadedPreset.IsLoaded(w.activePreset, w.loadedPreset))
            && (!other || PresetEditing.ConfirmLeave(w)))
        {
            w.activePreset = preset;
            w.RememberPreset();
            w.LoadFromPreset();
        }
        w.Show();
        w.Focus();
    }

    private const string PrefPreset = "LevelSelectLandscapeTuner_PresetGUID";

    [SerializeField] private LevelSelectLandscapePreset activePreset;
    // The preset the values below came from; Save is held until it matches activePreset.
    [SerializeField] private LevelSelectLandscapePreset loadedPreset;
    [SerializeField] private bool                       applyLive        = true;
    [SerializeField] private LandscapeShadingSettings   landscapeShading = new LandscapeShadingSettings();
    // Which designation's settings are shown — an index into Designations.
    [SerializeField] private int                        designation;

    private SerializedObject _window;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(LevelSelectLandscapeTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        _window = new SerializedObject(this);
        CloseAllFoldOuts();

        if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
            if (!string.IsNullOrEmpty(path))
                activePreset = AssetDatabase.LoadAssetAtPath<LevelSelectLandscapePreset>(path);
        }

        // A pump of its own, so the window still drives a scene with no designer data in it.
        EditorApplication.update += Drive;
        EditorApplication.update += RemindToSave;
        TakeOver();
    }

    /// <summary>
    /// Shuts the Variant, decal group and normal map group fold outs, so the tuner opens with
    /// them all closed.
    /// </summary>
    private void CloseAllFoldOuts()
    {
        var shading = _window.FindProperty(nameof(landscapeShading));
        foreach (string listName in new[]
                 {
                     nameof(LandscapeShadingSettings.variants),
                     nameof(LandscapeShadingSettings.decalGroups),
                     nameof(LandscapeShadingSettings.normalDecalGroups),
                 })
        {
            var list = shading.FindPropertyRelative(listName);
            for (int i = 0; i < list.arraySize; i++)
                list.GetArrayElementAtIndex(i).isExpanded = false;
        }
    }

    private void OnDisable()
    {
        EditorApplication.update -= Drive;
        EditorApplication.update -= RemindToSave;
        HandBack();
    }

    private void TakeOver()
    {
        LandscapeShadingSettings.Live = applyLive ? landscapeShading : null;
        SceneView.RepaintAll();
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

    private void HandBack()
    {
        if (LandscapeShadingSettings.Live == landscapeShading) LandscapeShadingSettings.Live = null;
        SceneView.RepaintAll();
    }

    private void Drive()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!applyLive) return;

        LandscapeShadingSettings.Push(landscapeShading);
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
        // A preset from before the variant list or the variant ticks shows them straight away,
        // Apply Live or not — in this order, as the push does them.
        landscapeShading.EnsureVariants();
        landscapeShading.SeedPaintDesignations();
        landscapeShading.SeedVariantTicks();
        landscapeShading.SeedTreeBlobDesignations();
        landscapeShading.SeedBasinDesignation();
        landscapeShading.SeedNaturalRunOuterFaces();
        landscapeShading.SeedLakeBasins();

        if (_window == null) _window = new SerializedObject(this);
        _window.Update();

        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.FlexibleSpace();
            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live",
                                         EditorStyles.toolbarButton, GUILayout.Width(80));
        }

        DrawPresetRow();

        EditorGUILayout.Space();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        DrawMaterials();

        // The groups come first, so they are there to tick by the time the variants list them.
        EditorGUILayout.Space();
        DrawDecals();

        EditorGUILayout.Space();
        DrawNormalDecals();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Landscape Shading", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "Stone variants — A to D always, more with Add Variant — each a colour with its own " +
            "grain and the decal and normal map groups it ticks, and designations that each wear " +
            "one. The Designation dropdown picks " +
            "whose settings are shown: Landscape is unpainted ground; Red, Blue " +
            "and Yellow are the ground painted those colours on the " +
            "Texture tab of the Landscape Maps Tuner, blended into each other by that tab's " +
            "Soften Edges; Spikes are the procedural spikes; Natural Runs are the Landscape Natural " +
            "River Runs, their pools and pool rim walls — Landscape there follows the ground " +
            "underneath (they need one Rebuild Runs to be told apart from the trees); NomKabar Trees " +
            "and Blob Structures are never painted (Blob Structures need one Rebuild Blob Structures " +
            "to be told apart from the trees). Natural Runs also holds the Outer Faces and the Basin " +
            "— under the water and up the bank to Basin Reach, fading over Basin Fade (both need " +
            "one GENERATE ALL in the designer). Lakes and Lake Islands each hold a Basin of their " +
            "own the same way (their lakes and islands need regenerating once). " +
            "All live — nothing to rebuild. The light is in the Level Select Lighting window, " +
            "shared with the river runs.",
            EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();

        var shading = _window.FindProperty("landscapeShading");
        var end     = shading.GetEndProperty();
        var field   = shading.Copy();
        int section = -1;   // -1 = the settings every designation shares
        bool open   = true; // whether the fold out this setting sits in is open
        field.NextVisible(true);
        while (!SerializedProperty.EqualContents(field, end))
        {
            // The designations' settings run from the first one's Variant to the end of the
            // visible fields; only the picked designation's are drawn.
            int starts = System.Array.FindIndex(Designations, d => d.firstField == field.name);
            if (starts >= 0)
            {
                if (section < 0)
                {
                    EditorGUILayout.Space();
                    open = SectionFoldOut("Designation");
                    if (open) DrawDesignationPicker();
                }
                section = starts;
            }

            if (section >= 0)
            {
                if (open && section == designation)
                    EditorGUILayout.PropertyField(field, new GUIContent(PartLabel(field.name), field.tooltip), true);
            }
            else
            {
                // Each [Header] among the shared settings starts a fold out of its own.
                var header = SectionHeader(field);
                if (header != null)
                {
                    EditorGUILayout.Space();
                    open = SectionFoldOut(header.header);
                    if (open) DrawWithoutHeader(field);
                }
                else if (open) EditorGUILayout.PropertyField(field, true);

                // The variants sit under the Base Colour they are laid over — a fold out of their
                // own, shown whether or not Base is open.
                if (field.name == nameof(LandscapeShadingSettings.baseColour))
                    DrawVariants(shading.FindPropertyRelative(nameof(LandscapeShadingSettings.variants)));
            }
            if (!field.NextVisible(false)) break;
        }

        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }

        EditorGUILayout.EndScrollView();
        _window.ApplyModifiedProperties();

        ApplyVariantListChange();
        ApplyDecalGroupChange();
        ApplyNormalDecalGroupChange();
    }

    // ─────────────────────────────────────────────────────────────
    // FOLD OUTS — as the NomKabar Structure Material Tuner's
    // ─────────────────────────────────────────────────────────────

    // Which of the tuner's sections are open. Not saved, so the tuner opens with them all closed.
    private readonly System.Collections.Generic.Dictionary<string, bool> _sectionOpen =
        new System.Collections.Generic.Dictionary<string, bool>();

    /// <summary>
    /// One of the tuner's sections, as a fold out headed with its name. True while it is open.
    /// Opening or closing one is not an edit, so it never marks the preset changed.
    /// </summary>
    private bool SectionFoldOut(string label)
    {
        bool changed = GUI.changed;
        _sectionOpen.TryGetValue(label, out bool open);
        open = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
        _sectionOpen[label] = open;
        GUI.changed = changed;
        return open;
    }

    /// <summary>
    /// One fold out of a list: opening it closes every other fold out in the same list, so only
    /// one is ever open at a time.
    /// </summary>
    private static void FoldOutOneAtATime(SerializedProperty list, int index, string label,
                                          System.Collections.Generic.List<string> usedBy = null)
    {
        var  item = list.GetArrayElementAtIndex(index);
        bool was  = item.isExpanded;

        if (usedBy == null)
            item.isExpanded = EditorGUILayout.Foldout(was, label, true, EditorStyles.foldoutHeader);
        else
        {
            // The name keeps one width on every row, so each row's Used By starts in line.
            var nameRect = GUILayoutUtility.GetRect(new GUIContent(label), EditorStyles.foldoutHeader,
                                                    GUILayout.Width(UsedByNameWidth));
            item.isExpanded = EditorGUI.Foldout(nameRect, was, label, true, EditorStyles.foldoutHeader);
            UsedByBesideName(usedBy);
        }

        if (item.isExpanded && !was)
            for (int j = 0; j < list.arraySize; j++)
                if (j != index) list.GetArrayElementAtIndex(j).isExpanded = false;
    }

    private const float UsedByNameWidth = 100f;
    private static GUIStyle _usedByBesideName;

    /// <summary>
    /// A variant's Used By on its name row: the list on one line, cut off where the row ends, the
    /// whole list in its tooltip.
    /// </summary>
    private static void UsedByBesideName(System.Collections.Generic.List<string> users)
    {
        if (_usedByBesideName == null)
            _usedByBesideName = new GUIStyle(EditorStyles.miniLabel)
                { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, wordWrap = false };

        var content = users.Count == 0
            ? new GUIContent("Used by nothing")
            : new GUIContent("Used by " + string.Join(", ", users), string.Join("\n", users));
        var rect = GUILayoutUtility.GetRect(content, _usedByBesideName,
                                            GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
        GUI.Label(rect, content, _usedByBesideName);
    }

    /// <summary>The [Header] a setting starts its section with, or null.</summary>
    private static HeaderAttribute SectionHeader(SerializedProperty field)
    {
        var info = typeof(LandscapeShadingSettings).GetField(field.name);
        return info != null
            ? (HeaderAttribute)System.Attribute.GetCustomAttribute(info, typeof(HeaderAttribute))
            : null;
    }

    /// <summary>
    /// The first setting of a section, drawn without its [Header] — the section's fold out
    /// already carries that name above it.
    /// </summary>
    private static void DrawWithoutHeader(SerializedProperty field)
    {
        var kind = field.propertyType;
        if (kind != SerializedPropertyType.Color && kind != SerializedPropertyType.Boolean &&
            kind != SerializedPropertyType.Float)
        {
            EditorGUILayout.PropertyField(field, true);
            return;
        }

        var info  = typeof(LandscapeShadingSettings).GetField(field.name);
        var rect  = EditorGUILayout.GetControlRect();
        var label = EditorGUI.BeginProperty(rect, new GUIContent(field.displayName, field.tooltip), field);

        EditorGUI.BeginChangeCheck();
        switch (kind)
        {
            case SerializedPropertyType.Color:
            {
                var v = EditorGUI.ColorField(rect, label, field.colorValue);
                if (EditorGUI.EndChangeCheck()) field.colorValue = v;
                break;
            }
            case SerializedPropertyType.Boolean:
            {
                bool v = EditorGUI.Toggle(rect, label, field.boolValue);
                if (EditorGUI.EndChangeCheck()) field.boolValue = v;
                break;
            }
            case SerializedPropertyType.Float:
            {
                var range = info != null ? (RangeAttribute)System.Attribute.GetCustomAttribute(info, typeof(RangeAttribute)) : null;
                var least = info != null ? (MinAttribute)System.Attribute.GetCustomAttribute(info, typeof(MinAttribute)) : null;
                float v = range != null
                    ? EditorGUI.Slider(rect, label, field.floatValue, range.min, range.max)
                    : EditorGUI.FloatField(rect, label, field.floatValue);
                if (least != null) v = Mathf.Max(least.min, v);
                if (EditorGUI.EndChangeCheck()) field.floatValue = v;
                break;
            }
        }
        EditorGUI.EndProperty();
    }

    // ─────────────────────────────────────────────────────────────
    // VARIANTS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The variants, each a foldout like the NomKabar Structure Material Tuner's stone types: its colour, its
    /// grain and the groups it ticks. A–D are always there; one added after can be removed, last
    /// first, so no designation's letter ever moves onto another variant.
    /// </summary>
    private void DrawVariants(SerializedProperty list)
    {
        EditorGUILayout.Space();
        if (!SectionFoldOut("Variants")) return;

        bool removeLast = false;

        for (int i = 0; i < list.arraySize; i++)
        {
            var variant = list.GetArrayElementAtIndex(i);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    FoldOutOneAtATime(list, i, "Variant " + LandscapeShadingSettings.VariantLetter(i), Wearers(i));

                    if (i == list.arraySize - 1 && i >= LandscapeShadingSettings.FixedVariants &&
                        GUILayout.Button("Remove", GUILayout.Width(70f)))
                        removeLast = true;
                }

                if (!variant.isExpanded) continue;

                EditorGUI.indentLevel++;
                DrawVariantUsage(i);
                EditorGUILayout.PropertyField(variant.FindPropertyRelative(nameof(LandscapeVariantSettings.colour)));
                EditorGUILayout.PropertyField(variant.FindPropertyRelative(nameof(LandscapeVariantSettings.grainSize)));
                EditorGUILayout.PropertyField(variant.FindPropertyRelative(nameof(LandscapeVariantSettings.grainStrength)));
                EditorGUILayout.PropertyField(variant.FindPropertyRelative(nameof(LandscapeVariantSettings.shadowGradient)));
                EditorGUILayout.PropertyField(variant.FindPropertyRelative(nameof(LandscapeVariantSettings.lightGradient)));
                DrawVariantTicks(i);
                EditorGUI.indentLevel--;
            }
        }

        using (new EditorGUI.DisabledScope(list.arraySize >= LandscapeShadingSettings.MaxVariants))
        {
            if (GUILayout.Button("Add Variant " + LandscapeShadingSettings.VariantLetter(list.arraySize)))
                _variantListChange = +1;
        }

        if (removeLast) _variantListChange = -1;

        EditorGUILayout.Space();
    }

    // Which variants have their Used By list open. Only for this window's session — a view, not a setting.
    private readonly System.Collections.Generic.HashSet<int> _variantUsageOpen =
        new System.Collections.Generic.HashSet<int>();

    /// <summary>
    /// The designations wearing a variant — the NomKabar Structure Material Tuner's stone Used By. A designation
    /// set to a variant since removed wears A, so it is listed there.
    /// </summary>
    private void DrawVariantUsage(int variant)
    {
        var users = Wearers(variant);

        bool open = _variantUsageOpen.Contains(variant);
        bool now  = EditorGUILayout.Foldout(open, users.Count == 0 ? "Used By — nothing" : "Used By", true);
        if (now != open)
        {
            if (now) _variantUsageOpen.Add(variant);
            else     _variantUsageOpen.Remove(variant);
        }
        if (!now) return;

        EditorGUI.indentLevel++;
        if (users.Count == 0)
            EditorGUILayout.LabelField("No designation wears this variant — pick it in the Designation dropdown, below.",
                                       EditorStyles.wordWrappedMiniLabel);
        foreach (var user in users)
            EditorGUILayout.LabelField(user, EditorStyles.wordWrappedMiniLabel);
        EditorGUI.indentLevel--;
    }

    // An Add or Remove pressed this repaint, carried out once the window has finished drawing —
    // changing the list's length mid-draw would pull it out from under the fields still to come.
    private int _variantListChange;

    private void ApplyVariantListChange()
    {
        if (_variantListChange == 0) return;

        var variants = landscapeShading.variants;
        Undo.RecordObject(this, _variantListChange > 0 ? "Add Variant" : "Remove Variant");

        if (_variantListChange > 0 && variants.Count < LandscapeShadingSettings.MaxVariants)
            variants.Add(new LandscapeVariantSettings());
        else if (_variantListChange < 0 && variants.Count > LandscapeShadingSettings.FixedVariants)
        {
            // Its ticks go with it, so a variant added again later starts with none.
            int gone = variants.Count - 1;
            variants.RemoveAt(gone);
            foreach (var g in landscapeShading.decalGroups)       g?.SetVariant(gone, false);
            foreach (var g in landscapeShading.normalDecalGroups) g?.SetVariant(gone, false);
        }

        _variantListChange = 0;
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    // ─────────────────────────────────────────────────────────────
    // DESIGNATIONS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Whose settings each wear a variant, in the order their fields sit in
    /// <see cref="LandscapeShadingSettings"/> — each named with its variant field, which its
    /// settings start at, and the word its fields start with. Only the one picked in the
    /// Designation dropdown is shown.
    /// </summary>
    private static readonly (string label, string firstField, string prefix)[] Designations =
    {
        ("Landscape", nameof(LandscapeShadingSettings.landscapeVariant), "landscape"),
        ("Red",       nameof(LandscapeShadingSettings.redVariant),       "red"),
        ("Blue",      nameof(LandscapeShadingSettings.blueVariant),      "blue"),
        ("Yellow",    nameof(LandscapeShadingSettings.yellowVariant),    "yellow"),
        ("Spikes",    nameof(LandscapeShadingSettings.spikes),           "spike"),
        ("Natural Runs", nameof(LandscapeShadingSettings.naturalRunVariant), "naturalRun"),
        ("NomKabar Trees",  nameof(LandscapeShadingSettings.treeVariant),          "tree"),
        ("Blob Structures", nameof(LandscapeShadingSettings.blobStructureVariant), "blobStructure"),
        ("Lakes",           nameof(LandscapeShadingSettings.lakeVariant),          "lake"),
        ("Lake Islands",    nameof(LandscapeShadingSettings.lakeIslandVariant),    "lakeIsland"),
    };

    /// <summary>
    /// The variant a designation wears as the shader takes it, or -1 for Natural Runs following
    /// the ground — which wears no one variant, so is under none in Used By.
    /// </summary>
    private int WornVariant(int designation) => Worn(landscapeShading.DesignationVariant(designation));

    private int Worn(LandscapeVariant picked) =>
        picked == LandscapeVariant.FollowLandscape ? -1 : landscapeShading.VariantIndex(picked);

    /// <summary>
    /// Everything wearing a variant, by name: the designations, then the Natural Runs' own Outer
    /// Faces and Basin, and the Lakes' and Lake Islands' Basins.
    /// </summary>
    private System.Collections.Generic.List<string> Wearers(int variant)
    {
        var wearers = new System.Collections.Generic.List<string>();
        for (int d = 0; d < Designations.Length; d++)
            if (WornVariant(d) == variant) wearers.Add(Designations[d].label);
        if (Worn(landscapeShading.naturalRunOuterFacesVariant) == variant) wearers.Add("Natural Runs Outer Faces");
        if (Worn(landscapeShading.basinVariant) == variant)                wearers.Add("Natural Runs Basin");
        if (Worn(landscapeShading.lakeBasinVariant) == variant)            wearers.Add("Lakes Basin");
        if (Worn(landscapeShading.lakeIslandBasinVariant) == variant)      wearers.Add("Lake Islands Basin");
        return wearers;
    }

    /// <summary>
    /// A row name without its designation's word: "spikeGrooveDarkness" shows as "Groove Darkness",
    /// and each designation's variant field as just "Variant". The longest word wins, so a Lake
    /// Islands row loses "lakeIsland" rather than just "lake".
    /// </summary>
    private static string PartLabel(string fieldName)
    {
        string prefix = "";
        foreach (var d in Designations)
        {
            if (d.firstField == fieldName) return "Variant";
            if (d.prefix.Length > prefix.Length && fieldName.StartsWith(d.prefix)) prefix = d.prefix;
        }
        return ObjectNames.NicifyVariableName(fieldName.Substring(prefix.Length));
    }

    // ─────────────────────────────────────────────────────────────
    // VARIANT TICKS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// A variant's ticks: one per decal group and one per normal map group, in the groups' order —
    /// the NomKabar Structure Material Tuner's stone ticks. The tick itself is kept on the group.
    /// </summary>
    private void DrawVariantTicks(int variant)
    {
        var shading = _window.FindProperty("landscapeShading");
        DrawVariantTickList(shading.FindPropertyRelative(nameof(LandscapeShadingSettings.decalGroups)),
                            variant, "Decal Groups", "Stamp this group on everything wearing this variant.");
        DrawVariantTickList(shading.FindPropertyRelative(nameof(LandscapeShadingSettings.normalDecalGroups)),
                            variant, "Normal Map Groups", "Bend the light on everything wearing this variant with this group.");
    }

    private static void DrawVariantTickList(SerializedProperty groups, int variant, string heading, string tooltip)
    {
        EditorGUILayout.LabelField(heading, EditorStyles.miniBoldLabel);
        EditorGUI.indentLevel++;

        if (groups.arraySize == 0)
            EditorGUILayout.LabelField("No groups yet — make one above.", EditorStyles.wordWrappedMiniLabel);

        int bit = 1 << variant;
        for (int i = 0; i < groups.arraySize; i++)
        {
            var group = groups.GetArrayElementAtIndex(i);
            var ticks = group.FindPropertyRelative(nameof(LandscapeDecalGroup.variantTicks));
            string name = group.FindPropertyRelative("name").stringValue;

            bool was = (ticks.intValue & bit) != 0;
            bool now = EditorGUILayout.ToggleLeft(new GUIContent(name, tooltip), was);
            if (now != was) ticks.intValue = now ? ticks.intValue | bit : ticks.intValue & ~bit;
        }

        EditorGUI.indentLevel--;
    }

    // Which groups have their Used By list open — "d" decal or "n" normal map, then the index.
    // Only for this window's session — a view, not a setting.
    private readonly System.Collections.Generic.HashSet<string> _usedByOpen =
        new System.Collections.Generic.HashSet<string>();

    /// <summary>
    /// The variants that tick a group, each with what wears it — so a group shows where it lands.
    /// </summary>
    private void DrawUsedBy(string key, SerializedProperty group)
    {
        var users = new System.Collections.Generic.List<string>();
        int ticks = group.FindPropertyRelative(nameof(LandscapeDecalGroup.variantTicks)).intValue;
        for (int v = 0; v < landscapeShading.variants.Count; v++)
        {
            if ((ticks & (1 << v)) == 0) continue;

            var wearers = Wearers(v);

            users.Add("Variant " + LandscapeShadingSettings.VariantLetter(v) + " — " +
                      (wearers.Count == 0 ? "worn by nothing" : string.Join(", ", wearers)));
        }

        bool open = _usedByOpen.Contains(key);
        bool now  = EditorGUILayout.Foldout(open, users.Count == 0 ? "Used By — nothing" : "Used By", true);
        if (now != open)
        {
            if (now) _usedByOpen.Add(key);
            else     _usedByOpen.Remove(key);
        }
        if (!now) return;

        EditorGUI.indentLevel++;
        if (users.Count == 0)
            EditorGUILayout.LabelField("No variant ticks this group — tick it under a variant, below.",
                                       EditorStyles.wordWrappedMiniLabel);
        foreach (var user in users)
            EditorGUILayout.LabelField(user, EditorStyles.wordWrappedMiniLabel);
        EditorGUI.indentLevel--;
    }

    private static GUIStyle _designationPopup;

    // The NomKabar Structure Material Tuner's dropdown, as it looks there — under the Designation
    // fold out, which carries the name.
    private void DrawDesignationPicker()
    {
        if (_designationPopup == null)
        {
            _designationPopup = new GUIStyle(EditorStyles.popup)
                { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold, fixedHeight = 30f };
        }

        var labels = System.Array.ConvertAll(Designations, d => d.label);
        designation = EditorGUILayout.Popup(Mathf.Clamp(designation, 0, labels.Length - 1), labels,
                                            _designationPopup, GUILayout.Height(30f));
        EditorGUILayout.Space();
    }

    // ─────────────────────────────────────────────────────────────
    // DECALS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The decal folder, the sheet built from it, and the decal groups — a simpler copy of the
    /// NomKabar Structure Material Tuner's. The sheet is never rebuilt on its own: a window that writes assets
    /// while it draws writes them every repaint, so it is said and left to a button.
    /// </summary>
    private void DrawDecals()
    {
        if (!SectionFoldOut("Decals")) return;

        var decals = LandscapeDecalLibrary.All();

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(
                new GUIContent("Folder",
                               "Every drawing dropped in here can be ticked into a group once " +
                               "the sheet is rebuilt."),
                new GUIContent(LandscapeDecalLibrary.Folder));

            if (GUILayout.Button("Show", GUILayout.Width(50f)))
            {
                var folder = AssetDatabase.LoadAssetAtPath<Object>(
                    LevelSelectRiverPresetLibrary.EnsureFolder(LandscapeDecalLibrary.Folder));

                if (folder != null)
                {
                    Selection.activeObject = folder;
                    EditorGUIUtility.PingObject(folder);
                }
            }
        }

        if (decals.Count > 0) NomKabarStructureMaterialTuner.DrawDecalStrip(decals);

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField(
                new GUIContent("Sheet", "All of the drawings on one texture, in equal cells."),
                landscapeShading.decalSheet, typeof(Texture2D), false);
        }

        string behind = LandscapeDecalLibrary.Behind(landscapeShading);

        if (behind != null)
        {
            EditorGUILayout.HelpBox(
                behind + " Rebuild the sheet, then Save, so the world keeps it — the sheet is " +
                "held on the preset like every other setting here.",
                MessageType.Warning);
        }
        else if (decals.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "No drawings in the folder yet. Drop one in — anything drawn on transparency — " +
                "and rebuild the sheet.",
                MessageType.None);
        }

        if (GUILayout.Button("Rebuild Sheet")) RebuildDecalSheet();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Decal Groups", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "Each group is a selection of the drawings — click a thumbnail to tick it in or out — " +
            "scattered or tiled, and drawn on whatever wears a variant that ticks it — the ticks " +
            "are under each variant, below. " +
            "Groups stack, the later in this list on top. Trees placed before decals existed " +
            "count as Landscape until they are generated again.",
            EditorStyles.wordWrappedMiniLabel);

        var list = _window.FindProperty("landscapeShading")
                          .FindPropertyRelative(nameof(LandscapeShadingSettings.decalGroups));

        EditorGUI.BeginChangeCheck();

        for (int i = 0; i < list.arraySize; i++)
        {
            var group = list.GetArrayElementAtIndex(i);
            var name  = group.FindPropertyRelative(nameof(LandscapeDecalGroup.name));

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    FoldOutOneAtATime(list, i, name.stringValue);

                    if (GUILayout.Button("Remove", GUILayout.Width(70f))) _decalGroupRemove = i;
                }

                if (!group.isExpanded) continue;

                EditorGUI.indentLevel++;

                EditorGUILayout.PropertyField(name);

                DrawUsedBy("d" + i, group);

                // Tiled fills every place at exactly Spacing across, so Amount and Scale go unread.
                var tiled = group.FindPropertyRelative(nameof(LandscapeDecalGroup.tiled));

                using (new EditorGUI.DisabledScope(tiled.boolValue))
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.amount)));
                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.opacity)));
                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.blendMode)),
                                              new GUIContent("Blend Mode"));
                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.spacing)));
                EditorGUILayout.PropertyField(tiled, new GUIContent("Tiled"));

                // Blend Tiles only means anything while Tiled is on; its two settings only while it is.
                EditorGUI.indentLevel++;
                var blendTiles = group.FindPropertyRelative(nameof(LandscapeDecalGroup.blendTiles));
                using (new EditorGUI.DisabledScope(!tiled.boolValue))
                {
                    EditorGUILayout.PropertyField(blendTiles, new GUIContent("Blend Tiles"));
                    EditorGUI.indentLevel++;
                    using (new EditorGUI.DisabledScope(!blendTiles.boolValue))
                    {
                        EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.blendNoiseScale)),
                                                      new GUIContent("Gradient Noise Scale"));
                        EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.blendNoiseSoftness)),
                                                      new GUIContent("Gradient Noise Softness"));
                    }
                    EditorGUI.indentLevel--;
                }
                EditorGUI.indentLevel--;

                using (new EditorGUI.DisabledScope(tiled.boolValue))
                {
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.scaleMin)),
                                                  new GUIContent("Scale Min"));
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.scaleMax)),
                                                  new GUIContent("Scale Max"));
                }
                var rotate = group.FindPropertyRelative(nameof(LandscapeDecalGroup.rotate));
                EditorGUILayout.PropertyField(rotate, new GUIContent("Random 90° Rotation"));
                using (new EditorGUI.DisabledScope(!rotate.boolValue))
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeDecalGroup.rotateAmount)),
                                                  new GUIContent("Rotation Amount"));

                EditorGUILayout.LabelField("Drawings", EditorStyles.miniBoldLabel);
                var drawings = group.FindPropertyRelative(nameof(LandscapeDecalGroup.drawings));

                if (decals.Count == 0)
                {
                    EditorGUILayout.LabelField("No drawings in the folder yet.",
                                               EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    NomKabarStructureMaterialTuner.DrawDrawingTicks(drawings, decals);
                    if (drawings.arraySize == 0)
                        EditorGUILayout.LabelField("Nothing ticked, so this group draws nothing.",
                                                   EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUI.indentLevel--;
            }
        }

        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }

        using (new EditorGUI.DisabledScope(list.arraySize >= LandscapeShadingSettings.MaxDecalGroups))
        {
            if (GUILayout.Button("Add Decal Group")) _decalGroupAdd = true;
        }
    }

    // An Add or Remove pressed on the decal groups this repaint, carried out once the window has
    // finished drawing, so the list is not changed under the loop drawing it.
    private bool _decalGroupAdd;
    private int  _decalGroupRemove = -1;

    private void ApplyDecalGroupChange()
    {
        if (!_decalGroupAdd && _decalGroupRemove < 0) return;

        var groups = landscapeShading.decalGroups;
        Undo.RecordObject(this, _decalGroupAdd ? "Add Decal Group" : "Remove Decal Group");

        if (_decalGroupAdd && groups.Count < LandscapeShadingSettings.MaxDecalGroups)
            groups.Add(landscapeShading.NewDecalGroup("Decal Group " + (groups.Count + 1)));

        if (_decalGroupRemove >= 0 && _decalGroupRemove < groups.Count)
            groups.RemoveAt(_decalGroupRemove);

        _decalGroupAdd    = false;
        _decalGroupRemove = -1;
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    /// <summary>
    /// Gathers the folder onto the sheet and takes it into this window's numbers, so the scene
    /// shows it straight away. Saving is still separate: until Save the sheet is only here.
    /// </summary>
    private void RebuildDecalSheet()
    {
        bool built = LandscapeDecalLibrary.Build(landscapeShading, out string said);

        // The numbers changed underneath the SerializedObject, which would otherwise draw the old
        // ones back over them on the next repaint.
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();

        if (built) Debug.Log("[LevelSelectLandscapeTuner] " + said);
        else       Debug.LogWarning("[LevelSelectLandscapeTuner] " + said);
    }

    // ─────────────────────────────────────────────────────────────
    // NORMAL MAP DECALS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The normal map decal groups: real normal maps from their own folder, on a sheet of their
    /// own, tiled over the ground — the NomKabar Structure Material Tuner's, for the landscape. They paint nothing:
    /// they bend the light, the boat's light and the River Glow, so all of it is live.
    /// </summary>
    private void DrawNormalDecals()
    {
        if (!SectionFoldOut("Normal Map Decal Groups")) return;
        EditorGUILayout.LabelField(
            "Normal maps tiled over the ground. They paint no colour: they bend which way the " +
            "ground faces, so the light, the boat's light and the River Glow fall across the " +
            "relief. All live — no rebake. Each group bends whatever wears a variant that ticks " +
            "it — the ticks are under each variant, below.",
            EditorStyles.wordWrappedMiniLabel);

        var maps = LandscapeDecalLibrary.AllNormals();

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(
                new GUIContent("Folder", "Every normal map dropped in here can be ticked into a " +
                                         "group once the normal sheet is rebuilt."),
                new GUIContent(LandscapeDecalLibrary.NormalFolder));

            if (GUILayout.Button("Show", GUILayout.Width(50f)))
            {
                var folder = AssetDatabase.LoadAssetAtPath<Object>(
                    LevelSelectRiverPresetLibrary.EnsureFolder(LandscapeDecalLibrary.NormalFolder));

                if (folder != null)
                {
                    Selection.activeObject = folder;
                    EditorGUIUtility.PingObject(folder);
                }
            }
        }

        if (maps.Count > 0) NomKabarStructureMaterialTuner.DrawDecalStrip(maps);

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField(
                new GUIContent("Normal Sheet", "All of the normal maps on one linear texture, in " +
                                               "equal cells. Built from the folder."),
                landscapeShading.normalDecalSheet, typeof(Texture2D), false);
        }

        string behind = LandscapeDecalLibrary.BehindNormals(landscapeShading);

        if (behind != null)
        {
            EditorGUILayout.HelpBox(
                behind + " Rebuild the normal sheet, then Save, so the world keeps it.",
                MessageType.Warning);
        }
        else if (maps.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "No normal maps in the folder yet. Drop one in and rebuild the normal sheet.",
                MessageType.None);
        }

        if (GUILayout.Button("Rebuild Normal Sheet")) RebuildNormalDecalSheet();

        var list = _window.FindProperty("landscapeShading")
                          .FindPropertyRelative(nameof(LandscapeShadingSettings.normalDecalGroups));

        EditorGUI.BeginChangeCheck();

        for (int i = 0; i < list.arraySize; i++)
        {
            var group = list.GetArrayElementAtIndex(i);
            var name  = group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.name));

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    FoldOutOneAtATime(list, i, name.stringValue);

                    if (GUILayout.Button("Remove", GUILayout.Width(70f))) _normalGroupRemove = i;
                }

                if (!group.isExpanded) continue;

                EditorGUI.indentLevel++;

                EditorGUILayout.PropertyField(name);

                DrawUsedBy("n" + i, group);

                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.strength)));
                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.spacing)));
                EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.seed)));

                var blendTiles = group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.blendTiles));
                EditorGUILayout.PropertyField(blendTiles, new GUIContent("Blend Tiles"));
                EditorGUI.indentLevel++;
                using (new EditorGUI.DisabledScope(!blendTiles.boolValue))
                {
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.blendNoiseScale)),
                                                  new GUIContent("Gradient Noise Scale"));
                    EditorGUILayout.PropertyField(group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.blendNoiseSoftness)),
                                                  new GUIContent("Gradient Noise Softness"));
                }
                EditorGUI.indentLevel--;

                EditorGUILayout.LabelField("Normal Maps", EditorStyles.miniBoldLabel);
                var drawings = group.FindPropertyRelative(nameof(LandscapeNormalDecalGroup.drawings));

                if (maps.Count == 0)
                {
                    EditorGUILayout.LabelField("No normal maps in the folder yet.",
                                               EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    NomKabarStructureMaterialTuner.DrawDrawingTicks(drawings, maps);
                    if (drawings.arraySize == 0)
                        EditorGUILayout.LabelField("Nothing ticked, so this group bends nothing.",
                                                   EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUI.indentLevel--;
            }
        }

        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }

        using (new EditorGUI.DisabledScope(list.arraySize >= LandscapeShadingSettings.MaxNormalDecalGroups))
        {
            if (GUILayout.Button("Add Normal Map Decal Group")) _normalGroupAdd = true;
        }
    }

    // An Add or Remove pressed on the normal map groups this repaint, carried out once the window
    // has finished drawing.
    private bool _normalGroupAdd;
    private int  _normalGroupRemove = -1;

    private void ApplyNormalDecalGroupChange()
    {
        if (!_normalGroupAdd && _normalGroupRemove < 0) return;

        Undo.RecordObject(this, _normalGroupAdd ? "Add Normal Map Decal Group" : "Remove Normal Map Decal Group");

        if (landscapeShading.normalDecalGroups == null)
            landscapeShading.normalDecalGroups = new System.Collections.Generic.List<LandscapeNormalDecalGroup>();
        var groups = landscapeShading.normalDecalGroups;

        if (_normalGroupAdd && groups.Count < LandscapeShadingSettings.MaxNormalDecalGroups)
            groups.Add(landscapeShading.NewNormalDecalGroup("Normal Map Group " + (groups.Count + 1)));

        if (_normalGroupRemove >= 0 && _normalGroupRemove < groups.Count)
            groups.RemoveAt(_normalGroupRemove);

        _normalGroupAdd    = false;
        _normalGroupRemove = -1;
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    /// <summary>The normal maps onto their sheet, taken into this window's numbers like Rebuild Sheet.</summary>
    private void RebuildNormalDecalSheet()
    {
        bool built = LandscapeDecalLibrary.BuildNormals(landscapeShading, out string said);

        _window = new SerializedObject(this);
        TakeOver();
        Repaint();

        if (built) Debug.Log("[LevelSelectLandscapeTuner] " + said);
        else       Debug.LogWarning("[LevelSelectLandscapeTuner] " + said);
    }

    private const string DefaultSpikeMatPath =
        "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectSpikeMat.mat";

    /// <summary>The landscape's material and the spikes' — both shaded by this window.</summary>
    private static void DrawMaterials()
    {
        var data  = TunerMaterialLinks.WorldData();
        var spike = data != null && data.spikeMaterial != null
                  ? data.spikeMaterial
                  : AssetDatabase.LoadAssetAtPath<Material>(DefaultSpikeMatPath);

        TunerMaterialLinks.Draw("LevelSelectLandscapeTuner_MaterialsOpen",
            new[] { "Landscape", "Spikes" },
            new[] { TunerMaterialLinks.LandscapeMaterial(), spike });
    }

    private void DrawPresetRow()
    {
        var tint = TunerLoadedPreset.TintRow(activePreset, loadedPreset);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset",
                               "The landscape presets kept in " + LevelSelectRiverPresetLibrary.Folder +
                               ". The world wears whichever the Level Designer holds."),
                activePreset);

            var chosen = (LevelSelectLandscapePreset)EditorGUILayout.ObjectField(
                picked, typeof(LevelSelectLandscapePreset), false, GUILayout.Width(150f));

            if (chosen != activePreset)
            {
                activePreset = chosen;
                RememberPreset();
                if (activePreset != null) LoadFromPreset();
            }
        }
        GUI.backgroundColor = tint;

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(activePreset == null))
            {
                if (GUILayout.Button("Load")) LoadFromPreset();
                using (new EditorGUI.DisabledScope(!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)))
                    if (GUILayout.Button("Save")) SaveToPreset();
            }
            if (GUILayout.Button("Save as New")) SaveAsNewPreset();
        }

        TunerLoadedPreset.DrawNotLoaded(activePreset, loadedPreset);

        if (activePreset == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or tune first and Save as New. The " +
                "world reads whichever landscape preset the Level Designer holds, not " +
                "this one.",
                MessageType.Info);
        }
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

    // Unity just opened: throw away the values the window carried over and load them fresh — the
    // designer's landscape preset when it names one, otherwise the one in the Active Preset row.
    // The level picked in the Level Designer: its landscape preset.
    public Object PresetFor(LevelSelectDesignerData level) => level != null ? level.landscapePreset : null;
    public Object LoadedPreset => loadedPreset;

    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = designer != null ? designer.landscapePreset : null;
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LevelSelectLandscapeTuner), activePreset, fromDesigner != null);
        if (activePreset == null) return;

        RememberPreset();
        LoadFromPreset();
    }

    private void LoadFromPreset()
    {
        if (activePreset == null) return;

        landscapeShading.CopyFrom(activePreset.landscapeShading);
        loadedPreset = activePreset;
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        TunerSave.Save(nameof(LevelSelectLandscapeTuner), "Save Landscape Shading",
            $"Overwrite the landscape shading on '{activePreset.name}' with the current " +
            "tuner values?",
            activePreset, p => p.landscapeShading.CopyFrom(landscapeShading),
            reminder != null ? TunerSave.Route.Reminder
                : ask ? TunerSave.Route.SaveButton : TunerSave.Route.ClosePrompt,
            reminder, ask);
    }

    // Ten minutes of changes the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave() => _saveReminder.Tick(this, activePreset,
        () => TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)
            ? TunerSaveChanges.List(activePreset, p => p.landscapeShading.CopyFrom(landscapeShading))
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
            "Save Level Select Landscape Preset", "NewLevelSelectLandscapePreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(LevelSelectRiverPresetLibrary.LandscapeFolder));
        if (string.IsNullOrEmpty(path)) return;

        var preset = CreateInstance<LevelSelectLandscapePreset>();
        preset.landscapeShading.CopyFrom(landscapeShading);

        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();

        TunerSave.RecordNew(preset, nameof(LevelSelectLandscapeTuner));
        Debug.Log($"[LevelSelectLandscapeTuner] Saved new preset at {path}");
    }
}
