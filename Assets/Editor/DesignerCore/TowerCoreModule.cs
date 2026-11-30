using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — what any piece with a tower on it uses: the tower's preset row,
/// Kind, Placement Scale and Texture Scale Override; building a turret; the angel's perch block;
/// and the stone the pieces are built in.
///
/// Moved out of the Level Select Designer (its Towers and Perches partials) with the same names,
/// so its code goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // THE STONE
    // ─────────────────────────────────────────────

    /// <summary>The material the stone pieces are built in.</summary>
    protected abstract Material StoneMaterial { get; }

    /// <summary>The designer's structure preset's Run Shading — the stone's look — or null.</summary>
    protected abstract RiverRunShadingSettings StructureShading { get; }

    /// <summary>
    /// The stone shading the pieces are built with: the NomKabar Structure Material Tuner's while it is driving,
    /// the designer's structure preset otherwise.
    /// </summary>
    protected RiverRunShadingSettings StoneShadingForBuild => RiverRunShadingSettings.ForBuild(StructureShading);

    /// <summary>
    /// The stone a lollipop tower is built with: the Power Warp Lollipops parts and Designation in
    /// the NomKabar Structure Material Tuner while its Power Warp Effect is ticked, the ordinary
    /// stone otherwise.
    /// </summary>
    protected RiverRunShadingSettings LollipopShadingForBuild(bool powerWarp) =>
        powerWarp ? RiverRunShadingSettings.ForPowerWarp(StoneShadingForBuild) : StoneShadingForBuild;

    /// <summary>The Designation a lollipop is built as — what its Texture Scale Override acts on.</summary>
    protected static StoneDesignation LollipopDesignation(bool powerWarp) =>
        powerWarp ? StoneDesignation.PowerWarpLollipops : StoneDesignation.LollipopTowers;

    /// <summary>Saves a built mesh as an asset (an asset already there is refilled in place) and hands back the saved one.</summary>
    protected abstract Mesh SaveGeneratedMesh(string name, Mesh mesh);

    /// <summary>
    /// <see cref="SaveGeneratedMesh(string, Mesh)"/>, noting the presets the piece was built from
    /// (nulls skipped) for the Designer Overlay's "Preset:" line.
    /// </summary>
    protected Mesh SaveGeneratedMesh(string name, Mesh mesh, params UnityEngine.Object[] presets)
    {
        var saved = SaveGeneratedMesh(name, mesh);
        LevelSelectDesignerOverlay.NotePresets(saved, presets);
        return saved;
    }

    /// <summary>
    /// The presets a lollipop tower is built from, for <see cref="SaveGeneratedMesh(string, Mesh, UnityEngine.Object[])"/>:
    /// its own, then the Top Lollipop and Inner Lollipop presets while those are ticked.
    /// </summary>
    protected static UnityEngine.Object[] LollipopPresets(LollipopTowerPreset preset, LollipopTower tower) =>
        new UnityEngine.Object[]
        {
            preset,
            tower != null && tower.topLollipop   ? tower.topLollipopPreset   : null,
            tower != null && tower.innerLollipop ? tower.innerLollipopPreset : null,
        };

    /// <summary>Where <see cref="SaveGeneratedMesh"/> keeps the mesh named <paramref name="name"/>.</summary>
    protected abstract string GeneratedMeshPath(string name);

    // Hangs a generated mesh off the parent as its own renderer child, in the stone.
    protected GameObject NewMeshChild(GameObject parent, string name, Mesh mesh)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Generate River Run");
        go.transform.SetParent(parent.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = StoneMaterial;
        return go;
    }

    protected static string SanitiseAssetName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "Unnamed";
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char c in raw)
            sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
        return sb.ToString();
    }

    // ─────────────────────────────────────────────
    // TOWER FIELDS
    // ─────────────────────────────────────────────

    internal const string LollipopPresetFolder = "Assets/ScriptsData/DataScripts/LollipopTowerPresets";
    internal const string TurretPresetFolder   = "Assets/ScriptsData/DataScripts/TurretTowerPresets";

    /// <summary>
    /// A tower's preset: pick one from the dropdown to put its sizes on this tower, Edit to open it
    /// in the preset editor (every tower using it changes with it), or New to make one from this
    /// tower's sizes and open that. <paramref name="setPreset"/> writes which preset the tower
    /// uses, and <paramref name="setTower"/> puts a loaded tower on it — both called inside an Undo
    /// record of the designer data. Returns true when a preset was loaded.
    /// </summary>
    protected bool DrawLollipopPresetRow(LollipopTowerPreset current, LollipopTower tower,
                                         System.Action<LollipopTowerPreset> setPreset,
                                         System.Action<LollipopTower> setTower,
                                         string key = null)
        => DrawTowerPresetRow(current, tower, setPreset, setTower,
                              LollipopPresetFolder, "Tower Preset", "Lollipop Tower",
                              p => p.Build(), (p, t) => p.CopyFrom(t),
                              t => (t ?? new LollipopTower()).Clone(), key);

    /// <summary>The same preset row as a lollipop's, for a turret — its sizes.</summary>
    protected bool DrawTurretPresetRow(TurretTowerPreset current, TurretTower turret,
                                       System.Action<TurretTowerPreset> setPreset,
                                       System.Action<TurretTower> setTurret,
                                       string key = null)
        => DrawTowerPresetRow(current, turret, setPreset, setTurret,
                              TurretPresetFolder, "Turret Preset", "Turret Tower",
                              p => p.Build(), (p, t) => p.CopyFrom(t),
                              t => (t ?? new TurretTower()).Clone(), key);

    // The preset row itself, for any kind of tower — the core preset row. `what` names the kind in
    // dialogs and undo. With a `key`, New's preset comes back as this row's pick on a later pass
    // (for a row drawn onto a copy, a preset's page) instead of being written by setPreset.
    protected bool DrawTowerPresetRow<TPreset, TTower>(TPreset current, TTower tower,
                                                       System.Action<TPreset> setPreset,
                                                       System.Action<TTower> setTower,
                                                       string folder, string label, string what,
                                                       System.Func<TPreset, TTower> build,
                                                       System.Action<TPreset, TTower> copyInto,
                                                       System.Func<TTower, TTower> snapshotOf,
                                                       string key = null)
        where TPreset : ScriptableObject
    {
        bool loaded = false;

        System.Action<TPreset> onCreated = null;
        if (key == null)
            onCreated = made =>
            {
                if (DesignData == null) return;
                Undo.RecordObject(DesignData, $"New {what} Preset");
                setPreset(made);
                MarkDirty();
                Repaint();
            };

        var picked = DrawPresetRow(
            new GUIContent(label, $"The {what.ToLowerInvariant()} presets kept in " + folder +
                                  ". Picking one puts its settings on this tower; Edit changes them."),
            current, folder, what,
            () =>
            {
                var made = CreateInstance<TPreset>();
                copyInto(made, snapshotOf(tower));
                return made;
            },
            onCreated, key: key);

        if (picked != current)
        {
            // On a preset's page the copy is the Preset Editor's to keep — the map's data is untouched.
            if (!DrawingPresetPage) Undo.RecordObject(DesignData, $"Load {what} Preset");
            setPreset(picked);
            if (picked != null)
            {
                setTower(build(picked));
                loaded = true;
            }
            if (!DrawingPresetPage) MarkDirty();
            GUI.FocusControl(null);
        }

        if (current == null && picked == null)
            EditorGUILayout.LabelField("No preset — New saves this tower's sizes as one to edit.",
                                       EditorStyles.wordWrappedMiniLabel);

        return loaded;
    }

    /// <summary>
    /// The Lollipop / Turret choice for a place a tower stands. A pool island passes
    /// <paramref name="allowSoulJuiceTank"/> to offer the Soul Juice Tank and the Soul Fish Bowl
    /// too — nowhere else can — and a natural pool's island <paramref name="allowNomKabarTree"/>
    /// for a NomKabarTree as well.
    /// </summary>
    internal static LevelSelectDesignerData.TowerKind DrawTowerKindField(LevelSelectDesignerData.TowerKind kind,
                                                                        bool allowSoulJuiceTank = false,
                                                                        bool allowNomKabarTree = false)
    {
        var label = new GUIContent("Kind", allowSoulJuiceTank
            ? "A lollipop tower, a turret whose head turns and whose nose tilts, a soul juice tank — " +
              "a lollipop with an intake and a tap, where a soul route begins — or a soul fish bowl, " +
              "a bowl of water on a column." +
              (allowNomKabarTree ? " A natural pool's island can stand a NomKabarTree instead." : "")
            : "A lollipop tower, or a turret whose head turns and whose nose tilts.");

        var kinds = new System.Collections.Generic.List<LevelSelectDesignerData.TowerKind>
            { LevelSelectDesignerData.TowerKind.Lollipop, LevelSelectDesignerData.TowerKind.Turret };
        var names = new System.Collections.Generic.List<string> { "Lollipop", "Turret" };
        if (allowSoulJuiceTank)
        {
            kinds.Add(LevelSelectDesignerData.TowerKind.SoulJuiceTank); names.Add("Soul Juice Tank");
            kinds.Add(LevelSelectDesignerData.TowerKind.SoulFishBowl);  names.Add("Soul Fish Bowl");
        }
        if (allowSoulJuiceTank && allowNomKabarTree)
        {
            kinds.Add(LevelSelectDesignerData.TowerKind.NomKabarTree);  names.Add("NomKabar Tree");
        }

        int index = Mathf.Max(0, kinds.IndexOf(kind));
        index = EditorGUILayout.Popup(label, index, names.ConvertAll(n => new GUIContent(n)).ToArray());
        return kinds[Mathf.Clamp(index, 0, kinds.Count - 1)];
    }

    /// <summary>
    /// The placement's own scale for its tower — every size multiplied by it where the tower is
    /// built. It stays with the placement: presets neither save nor load it.
    /// </summary>
    protected static float DrawLollipopScaleField(float scale)
    {
        EditorGUI.BeginChangeCheck();
        float edited = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Placement Scale", "Scales the whole tower where it stands here. Kept with " +
                                              "this placement, not saved into the tower preset."),
            scale));
        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    protected static float TowerOrbRadius(LevelSelectDesignerData.TowerKind kind, LollipopTower tower,
                                          TurretTower turret, float scale)
        => kind == LevelSelectDesignerData.TowerKind.Turret
            ? (turret ?? new TurretTower()).Scaled(scale).body.orbRadius
            : (tower  ?? new LollipopTower()).Scaled(scale).orbRadius;

    protected static float TowerBaseRadius(LevelSelectDesignerData.TowerKind kind, LollipopTower tower,
                                           TurretTower turret, float scale)
        => kind == LevelSelectDesignerData.TowerKind.Turret
            ? (turret ?? new TurretTower()).Scaled(scale).body.FootRadius
            : (tower  ?? new LollipopTower()).Scaled(scale).FootRadius;

    /// <summary>
    /// True when <paramref name="tower"/> has an inner lollipop — or a top lollipop — built from
    /// <paramref name="preset"/>. Those are read from their preset when the tower is built, so
    /// nothing is copied — the tower only needs rebuilding.
    /// </summary>
    protected static bool HoldsInner(LollipopTower tower, ScriptableObject preset)
        => preset is LollipopTowerPreset lp && tower != null
           && ((tower.destruction && tower.innerLollipop && tower.innerLollipopPreset == lp)
               || (tower.topLollipop && tower.topLollipopPreset == lp));

    /// <summary>
    /// Marks <paramref name="go"/> as carrying lollipops built from <paramref name="preset"/> at
    /// Placement Scale <paramref name="scale"/>, their bases at <paramref name="bases"/> in its frame
    /// (just its origin when none are given), so the Preset Editor can put hole handles on their
    /// orbs. No preset takes the mark off.
    /// </summary>
    protected static void MarkLollipopHoles(GameObject go, LollipopTowerPreset preset, float scale,
                                            System.Collections.Generic.List<Vector3> bases = null)
    {
        if (go == null) return;
        var mark = go.GetComponent<LollipopHoleHandles>();
        if (preset == null)
        {
            if (mark != null) Undo.DestroyObjectImmediate(mark);
            return;
        }

        if (mark == null) mark = Undo.AddComponent<LollipopHoleHandles>(go);
        else              Undo.RecordObject(mark, "Mark Lollipop Holes");
        mark.preset = preset;
        mark.scale  = scale;
        mark.bases  = bases != null ? new System.Collections.Generic.List<Vector3>(bases)
                                    : new System.Collections.Generic.List<Vector3> { Vector3.zero };
        EditorUtility.SetDirty(mark);
    }

    // ─────────────────────────────────────────────
    // PIPE CONNECTOR SOCKETS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Puts the <see cref="PipeSockets"/> marker on a lollipop as it is built, listing every Pipe
    /// Connector socket of <paramref name="placed"/> (as built, at its Placement Scale) standing at
    /// each of <paramref name="bases"/> in <paramref name="go"/>'s own space (just its origin when
    /// none). <paramref name="key"/> is the name the lollipop is built under — a socket's key adds
    /// which base and which connector, so it survives every rebuild. No lollipop or no connectors
    /// takes the marker off. Any pipe linked to one of its sockets is laid again to meet it.
    /// </summary>
    protected void MarkPipeSockets(GameObject go, string key, LollipopTower placed,
                                   System.Collections.Generic.List<Vector3> bases = null)
    {
        if (go == null) return;
        var mark = go.GetComponent<PipeSockets>();
        bool any = placed != null && placed.pipeConnectors != null && placed.pipeConnectors.Count > 0;
        if (!any)
        {
            if (mark != null) { Undo.DestroyObjectImmediate(mark); ForgetPipeGround(); }
            return;
        }

        if (mark == null) mark = Undo.AddComponent<PipeSockets>(go);
        else              Undo.RecordObject(mark, "Mark Pipe Sockets");

        bases ??= new System.Collections.Generic.List<Vector3> { Vector3.zero };
        mark.sockets = new System.Collections.Generic.List<PipeSockets.Socket>();
        for (int b = 0; b < bases.Count; b++)
            for (int i = 0; i < placed.pipeConnectors.Count; i++)
            {
                int count = placed.pipeConnectors[i]?.SocketCount ?? 0;
                for (int s = 0; s < count; s++)
                {
                    if (!placed.PipeSocket(i, s, out Vector3 mouth, out Vector3 facing, out float radius)) continue;
                    string socketName = count > 1 ? $" · Socket {s + 1}" : "";
                    mark.sockets.Add(new PipeSockets.Socket
                    {
                        key    = PipeSocketKey(key, b, i, s),
                        label  = (bases.Count > 1 ? $"{key} · Tower {b + 1} · Connector {i + 1}"
                                                  : $"{key} · Connector {i + 1}") + socketName,
                        mouth  = bases[b] + mouth,
                        facing = facing,
                        radius = radius,
                    });
                }
            }
        EditorUtility.SetDirty(mark);

        PipesFollowSockets(mark);
    }

    /// <summary>What a pipe's end node stores to link to connector <paramref name="connector"/> of lollipop <paramref name="tower"/> built as <paramref name="key"/>.</summary>
    /// The first socket keeps the key it always had, so pipes linked before a sleeve had more sockets stay linked.
    protected static string PipeSocketKey(string key, int tower, int connector, int socket = 0) =>
        socket <= 0 ? $"{key}|{tower}|{connector}" : $"{key}|{tower}|{connector}|{socket}";

    /// <summary>
    /// Texture Scale Override, under a lollipop's Tower Preset: ticked, this one placement's stone
    /// takes the Scale beside it in place of its Designation's Scale in the NomKabar Structure Material Tuner — so
    /// the same preset placed big or small can carry stone that suits its size. Unticked, the
    /// field shows (greyed) the Designation's Scale, and ticking it starts from there. Live: it
    /// never rebuilds, and never sets off the change check of the tower fields round it. True
    /// when it changed; the caller writes it, then hands it to
    /// <see cref="ApplyTextureScaleOverrideLive"/>.
    /// </summary>
    protected bool DrawTextureScaleOverrideField(ref bool on, ref float scale,
                                                 StoneDesignation designation = StoneDesignation.LollipopTowers)
    {
        bool outer = GUI.changed;
        EditorGUI.BeginChangeCheck();

        var   shading          = RiverRunShadingSettings.Live ?? StructureShading;
        float designationScale = shading != null ? shading.DesignationScale(designation) : 1f;

        var label = new GUIContent("Texture Scale Override",
            "Ticked, this one placement's stone takes the Scale beside it in place of its Designation's Scale " +
            "in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam extent alike. Unticked, the " +
            "Designation's Scale is shown. Live — no rebuild. Kept with this placement, not saved into the preset.");
        Rect rest   = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label);
        int  indent = EditorGUI.indentLevel;
        EditorGUI.indentLevel = 0;

        bool  editedOn = EditorGUI.Toggle(new Rect(rest.x, rest.y, 16f, rest.height), on);
        float edited;
        using (new EditorGUI.DisabledScope(!editedOn))
            edited = EditorGUI.FloatField(new Rect(rest.x + 20f, rest.y, rest.width - 20f, rest.height),
                                          on && editedOn ? scale : designationScale);

        EditorGUI.indentLevel = indent;
        bool changed = EditorGUI.EndChangeCheck();
        GUI.changed = outer;   // its own business: the tower fields round it must not rebuild for it
        if (!changed) return false;

        on = editedOn;
        if (editedOn) scale = Mathf.Max(0.01f, edited);
        return true;
    }

    /// <summary>
    /// Puts a placement's Texture Scale Override straight onto what was built for it, found by
    /// <paramref name="key"/>, without rebuilding it. A piece built before overrides existed has
    /// nothing to find, and takes its override on its next rebuild.
    /// </summary>
    protected static void ApplyTextureScaleOverrideLive(string key, bool on, float scale)
    {
        if (string.IsNullOrEmpty(key)) return;
        foreach (var o in FindObjectsOfType<TextureScaleOverride>(true))
        {
            if (o == null || o.key != key) continue;
            Undo.RecordObject(o, "Edit Texture Scale Override");
            o.overrideOn = on;
            o.scale      = scale;
            EditorUtility.SetDirty(o);
            o.Apply();
        }
    }

    /// <summary>
    /// Puts the Texture Scale Override on a piece as it is built — on every lollipop, ticked or
    /// not, so <see cref="ApplyTextureScaleOverrideLive"/> can find it by <paramref name="key"/>
    /// when the field changes. <paramref name="on"/> false for a piece with no lollipop on it.
    /// </summary>
    protected static void MarkTextureScaleOverride(GameObject go, string key, bool on, float scale,
                                                   StoneDesignation designation = StoneDesignation.LollipopTowers)
    {
        if (go == null) return;
        var o = go.GetComponent<TextureScaleOverride>();
        if (o == null) o = Undo.AddComponent<TextureScaleOverride>(go);
        else           Undo.RecordObject(o, "Mark Texture Scale Override");
        o.key         = key;
        o.designation = designation;
        o.overrideOn  = on;
        o.scale       = Mathf.Max(0.01f, scale);
        EditorUtility.SetDirty(o);
        o.Apply();
    }

    // ─────────────────────────────────────────────
    // POWER WARP EFFECT
    // ─────────────────────────────────────────────

    /// <summary>Where Power Warp Presets are kept — the folder their preset rows pick from.</summary>
    internal const string PowerWarpPresetFolder = "Assets/ScriptsData/DataScripts/PowerWarpPresets";

    /// <summary>
    /// Power Warp Effect, under a lollipop's Texture Scale Override: ticked, the screen pinches or
    /// bulges round this tower's orb, and under the tick its Power Warp Preset row (the core preset
    /// row: pick, Edit in the Preset Editor, New) says how. Its own business, like the override
    /// above it — it never sets off the change check of the tower fields round it. True when the
    /// tick or the preset changed; the caller writes both. <paramref name="towerKey"/> is the name
    /// the tower is built under. Not on a preset's page: both are kept with the placement.
    /// </summary>
    protected bool DrawPowerWarpTick(string towerKey, ref bool on, ref PowerWarpPreset preset)
        => DrawPowerWarpTick("Power Warp Effect", towerKey, ref on, ref preset);

    /// <summary>The same tick and preset row, under its own <paramref name="label"/> — a row of the Power Warp list.</summary>
    protected bool DrawPowerWarpTick(string label, string towerKey, ref bool on, ref PowerWarpPreset preset)
    {
        if (DrawingPresetPage) return false;

        bool outer = GUI.changed;
        EditorGUI.BeginChangeCheck();
        bool editedOn = EditorGUILayout.Toggle(
            new GUIContent(label,
                           "Ticked, the screen pinches or bulges round this tower's orb — the tower itself, the " +
                           "boat and the angel left unbent. How is its Power Warp Preset, just under. Kept with " +
                           "this placement, not saved into the preset."),
            on);

        var editedPreset = preset;
        if (editedOn)
        {
            var current = preset;
            EditorGUI.indentLevel++;
            editedPreset = DrawPresetRow(
                new GUIContent("Power Warp Preset",
                               "How this tower's warp bends the screen — pinch or bulge, radius, feather, strength, " +
                               "brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                               "warp. Kept with this placement, not saved into the preset."),
                current, PowerWarpPresetFolder, "Power Warp",
                () => NewPowerWarpPreset(current, towerKey),
                key: "PowerWarp|" + (towerKey ?? label));
            EditorGUI.indentLevel--;
        }
        EditorGUI.EndChangeCheck();
        GUI.changed = outer;
        if (editedOn == on && editedPreset == preset) return false;

        on     = editedOn;
        preset = editedPreset;
        return true;
    }

    // New's snapshot: a copy of the preset worn now — or, wearing none, a fresh one reaching from
    // the orb down to halfway along the stem of the tower built as towerKey.
    static PowerWarpPreset NewPowerWarpPreset(PowerWarpPreset current, string towerKey)
    {
        var made = CopyOfPreset(current);
        if (current != null || string.IsNullOrEmpty(towerKey)) return made;

        foreach (var s in FindObjectsByType<PowerWarpSource>(FindObjectsInactive.Include))
        {
            if (s == null || s.key != towerKey || EditorUtility.IsPersistent(s)) continue;
            made.radius = Mathf.Max(0.001f, s.suggestedRadius);
            break;
        }
        return made;
    }

    /// <summary>
    /// One lollipop a picked piece builds through its preset (or its preset's presets), for the
    /// Power Warp list: what it is called there, the name it is built under, whether it is ticked
    /// and the Power Warp Preset it wears, and what writes a new tick and preset onto the placement
    /// (and rebuilds or updates it).
    /// </summary>
    protected readonly struct PowerWarpRow
    {
        public readonly string label;
        public readonly string towerKey;
        public readonly bool on;
        public readonly PowerWarpPreset preset;
        public readonly System.Action<bool, PowerWarpPreset> set;

        public PowerWarpRow(string label, string towerKey, bool on, PowerWarpPreset preset,
                            System.Action<bool, PowerWarpPreset> set)
        {
            this.label    = label;
            this.towerKey = towerKey;
            this.on       = on;
            this.preset   = preset;
            this.set      = set;
        }
    }

    /// <summary>
    /// The lollipops a piece builds through its presets — none here. Each designer hands back its
    /// own kinds' (a structure wearing a Freestanding Structure preset, a linked rim node, an
    /// island's placement points), so every piece wearing a lollipop-holding preset can show
    /// their ticks in its own panel through <see cref="DrawPowerWarpList(object)"/>.
    /// </summary>
    protected virtual void CollectPowerWarpRows(object piece, System.Collections.Generic.List<PowerWarpRow> rows) { }

    /// <summary>
    /// The Power Warp list for a picked piece: one Power Warp Effect tick (and its Power Warp
    /// Preset row) per lollipop it builds through its presets, however deep — set right here, kept
    /// with the placement, never in the preset. Draws nothing when the piece builds none, or on a
    /// preset's page.
    /// </summary>
    protected void DrawPowerWarpList(object piece)
    {
        var rows = new System.Collections.Generic.List<PowerWarpRow>();
        CollectPowerWarpRows(piece, rows);
        DrawPowerWarpList(rows);
    }

    /// <summary>Draws a Power Warp list from rows already gathered (a piece made of several pieces).</summary>
    protected void DrawPowerWarpList(System.Collections.Generic.List<PowerWarpRow> rows)
    {
        if (DrawingPresetPage || rows == null || rows.Count == 0) return;

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Power Warp", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("The lollipops its presets put here — ticked for this placement only.",
                                   EditorStyles.wordWrappedMiniLabel);
        foreach (var row in rows)
        {
            bool on     = row.on;
            var  preset = row.preset;
            if (DrawPowerWarpTick(row.label, row.towerKey, ref on, ref preset)) row.set?.Invoke(on, preset);
        }
    }

    /// <summary>
    /// Puts a placement's Power Warp Effect tick and Power Warp Preset straight onto its built
    /// tower, found by <paramref name="key"/>, without rebuilding it. A tower built before Power
    /// Warp existed has nothing to find, and takes them on its next rebuild.
    /// </summary>
    protected static void ApplyPowerWarpLive(string key, bool on, PowerWarpPreset preset)
    {
        if (string.IsNullOrEmpty(key)) return;
        foreach (var s in FindObjectsByType<PowerWarpSource>(FindObjectsInactive.Include))
        {
            if (s == null || s.key != key) continue;
            Undo.RecordObject(s, "Edit Power Warp Effect");
            s.ticked = on;
            s.preset = preset;
            EditorUtility.SetDirty(s);
        }
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    /// <summary>
    /// Puts the Power Warp marker on a lollipop as it is built — on every one, ticked or not, so
    /// <see cref="ApplyPowerWarpLive"/> can find it by <paramref name="key"/>. It carries the
    /// placement's tick and Power Warp Preset. Its orb centres are <paramref name="bases"/> (in
    /// <paramref name="go"/>'s own space; just its origin when none) raised to
    /// <paramref name="placed"/>'s orb. <paramref name="maskMesh"/> is the tower alone, for a tower
    /// built into a bigger mesh. A null <paramref name="placed"/> (a turret, or no tower) takes the
    /// marker off.
    /// </summary>
    protected static void MarkPowerWarp(GameObject go, string key, bool ticked, PowerWarpPreset preset,
                                        LollipopTower placed,
                                        System.Collections.Generic.List<Vector3> bases = null,
                                        Mesh maskMesh = null)
    {
        if (go == null) return;
        var s = go.GetComponent<PowerWarpSource>();
        if (placed == null)
        {
            if (s != null) Undo.DestroyObjectImmediate(s);
            return;
        }

        if (s == null) s = Undo.AddComponent<PowerWarpSource>(go);
        else           Undo.RecordObject(s, "Mark Power Warp");

        s.key    = key;
        s.label  = key;
        s.ticked = ticked;
        s.preset = preset;

        float orbY = placed.OrbCentreY;
        s.orbCentres = new System.Collections.Generic.List<Vector3>();
        foreach (var b in bases ?? new System.Collections.Generic.List<Vector3> { Vector3.zero })
            s.orbCentres.Add(b + Vector3.up * orbY);

        s.maskMesh = maskMesh;

        // A new entry's starting radius: from the orb's centre down to halfway along the stem.
        float tiers = Mathf.Max(0f, placed.lowerRampHeight) + Mathf.Max(0f, placed.baseHeight) +
                      Mathf.Max(0f, placed.rampHeight) + Mathf.Max(0f, placed.base2Height);
        s.suggestedRadius = Mathf.Max(placed.orbRadius, orbY - tiers - Mathf.Max(0f, placed.stemHeight) * 0.5f);

        EditorUtility.SetDirty(s);
    }

    /// <summary>
    /// The tower alone, at each of <paramref name="bases"/>, for a tower built into a bigger mesh (an
    /// outpost or structure) — so only the tower is masked from the warp, not what it stands on.
    /// Saved as <paramref name="name"/>_WarpMask.
    /// </summary>
    protected Mesh PowerWarpMaskMesh(string name, LollipopTower placed,
                                     System.Collections.Generic.List<Vector3> bases)
    {
        if (placed == null || bases == null || bases.Count == 0) return null;

        var verts = new System.Collections.Generic.List<Vector3>();
        var norms = new System.Collections.Generic.List<Vector3>();
        var uvs   = new System.Collections.Generic.List<Vector2>();
        var tris  = new System.Collections.Generic.List<int>();
        foreach (var b in bases)
            placed.Append(verts, norms, uvs, tris, b);

        var mesh = new Mesh { name = name + "_WarpMask" };
        if (verts.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return SaveGeneratedMesh(name + "_WarpMask", mesh);
    }

    // ─────────────────────────────────────────────
    // TURRETS
    // ─────────────────────────────────────────────

    protected const string TurretHeadChild = "Head";
    protected const string TurretNoseChild = "Nose";

    /// <summary>
    /// Builds a turret under <paramref name="parent"/>, base at its origin: the body (base and
    /// stem) on the root, a "Head" child on the orb's centre carrying the orb, and a "Nose" child
    /// of the head on the same centre, tilted up by the rest pitch. The root carries a
    /// <see cref="TurretTowerController"/> wired to both, with the rest pitch it was built at.
    ///
    /// <paramref name="reuse"/>, when given, is a turret built before — its pieces are refilled
    /// rather than made again. Meshes are saved as <paramref name="name"/>, name_Head and
    /// name_Nose. The caller places the root.
    /// </summary>
    protected GameObject PlaceTurret(Transform parent, string name, TurretTower placed, Material material,
                                     GameObject reuse = null, TurretTowerPreset preset = null)
    {
        var bodyMesh = SaveGeneratedMesh(name,           placed.BuildBody(StoneShadingForBuild), preset);
        var headMesh = SaveGeneratedMesh(name + "_Head", placed.BuildHead(StoneShadingForBuild));
        var noseMesh = SaveGeneratedMesh(name + "_Nose", placed.BuildNose(StoneShadingForBuild));
        if (bodyMesh == null || headMesh == null || noseMesh == null) return null;

        GameObject go = reuse;
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Turret Tower");
            go.transform.SetParent(parent, false);
        }
        SetTurretPiece(go, bodyMesh, material);

        Transform head = TurretChild(go.transform, TurretHeadChild);
        head.localPosition = Vector3.up * placed.OrbCentreY;
        head.localRotation = Quaternion.identity;
        head.localScale    = Vector3.one;
        SetTurretPiece(head.gameObject, headMesh, material);

        Transform nose = TurretChild(head, TurretNoseChild);
        nose.localPosition = Vector3.zero;
        nose.localRotation = Quaternion.Euler(-placed.restPitch, 0f, 0f);   // up is a negative turn about x
        nose.localScale    = Vector3.one;
        SetTurretPiece(nose.gameObject, noseMesh, material);

        var controller = go.GetComponent<TurretTowerController>();
        if (controller == null) controller = Undo.AddComponent<TurretTowerController>(go);
        controller.head = head;
        controller.nose = nose;
        controller.restPitch = placed.restPitch;
        EditorUtility.SetDirty(controller);

        return go;
    }

    protected static Transform TurretChild(Transform parent, string name)
    {
        Transform child = parent.Find(name);
        if (child != null) return child;

        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Generate Turret Tower");
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    protected static void SetTurretPiece(GameObject go, Mesh mesh, Material material)
    {
        var filter = go.GetComponent<MeshFilter>();
        if (filter == null) filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        EditorUtility.SetDirty(filter);

        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        EditorUtility.SetDirty(renderer);
    }

    // ─────────────────────────────────────────────
    // ANGEL PERCHES
    // ─────────────────────────────────────────────

    /// <summary>
    /// The perch fields for whatever she would stand on here. Hands back an edited copy, so the
    /// caller writes it only inside its own change check — the same shape as the interact block.
    /// </summary>
    protected LevelSelectDesignerData.DesignerPerch DrawPerchBlock(
        LevelSelectDesignerData.DesignerPerch perch)
    {
        var edited = perch?.Clone() ?? new LevelSelectDesignerData.DesignerPerch();

        edited.enabled = EditorGUILayout.Toggle(
            new GUIContent("Angel Perch", "Whether the angel can land on top of this."),
            edited.enabled);

        if (!edited.enabled) return edited;

        EditorGUI.indentLevel++;

        edited.perchRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Perch Radius", "Sail inside this and she comes down here; back " +
                                           "outside it and she leaves."),
            edited.perchRadius));

        edited.priority = EditorGUILayout.Toggle(
            new GUIContent("Priority", "Always come down the moment the boat arrives. Left off " +
                                       "she settles here only when she happens to be looking for " +
                                       "somewhere to land."),
            edited.priority);

        edited.startPerch = EditorGUILayout.Toggle(
            new GUIContent("Start Here", "She begins the map stood here, and holds it until the " +
                                         "boat first sails inside the perch radius. Only one " +
                                         "perch on the map should have this."),
            edited.startPerch);

        edited.landingCurveSize = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Landing Curve", "Radius of the curve she lands along. 0 = straight " +
                                            "at it. A perch hemmed in wants a tight curve, one " +
                                            "in the open a wide one."),
            edited.landingCurveSize));

        edited.chain = EditorGUILayout.Toggle(
            new GUIContent("Perch Chain", "One step of a chain. Perched on a step, she flies to " +
                                          "any step of it the moment the boat enters its " +
                                          "radius, and stays with the chain until the boat " +
                                          "enters a perch outside the group."),
            edited.chain);

        if (edited.chain)
        {
            EditorGUI.indentLevel++;

            edited.chainGroup = EditorGUILayout.TextField(
                new GUIContent("Group", "Which chain this is. Steps sharing a group are one chain."),
                edited.chainGroup ?? "");

            if (string.IsNullOrWhiteSpace(edited.chainGroup))
                EditorGUILayout.LabelField(" ", "no group — not part of any chain",
                                           EditorStyles.miniLabel);

            EditorGUI.indentLevel--;
        }

        edited.talkEnabled = EditorGUILayout.Toggle(
            new GUIContent("Talk", "Let her be talked to here, using the map's own key and prompt."),
            edited.talkEnabled);

        if (edited.talkEnabled)
        {
            EditorGUI.indentLevel++;

            // Kept inside the perch radius: a talk range reaching further than the range that
            // brought her here would prompt for an angel who is already leaving.
            edited.talkRadius = Mathf.Clamp(EditorGUILayout.FloatField(
                new GUIContent("Talk Radius", "How near the boat has to be to talk to her here. " +
                                              "Held inside the perch radius."),
                edited.talkRadius), 0f, edited.perchRadius);

            edited.talkPrompt = EditorGUILayout.TextField(
                new GUIContent("Prompt", "What the prompt reads. The key is added by the prompt " +
                                         "itself, so this is just the doing."),
                edited.talkPrompt);

            EditorGUILayout.LabelField(new GUIContent("Says",
                "What she says here. Split on / into one line per press."));
            EditorGUILayout.LabelField("Type / to start a new line — each press shows the next one.",
                                       EditorStyles.wordWrappedMiniLabel);
            edited.talkText = EditorGUILayout.TextArea(edited.talkText ?? "", GUILayout.Height(40f));

            int lines = SplitTalkPreview(edited.talkText).Length;
            EditorGUILayout.LabelField(" ",
                lines == 0 ? "nothing to say" : $"{lines} line{(lines == 1 ? "" : "s")}",
                EditorStyles.miniLabel);

            // The talk branch: once the Event has been triggered she says the other lines.
            edited.talkBranchEvent = DrawEventPicker(new GUIContent("If Event",
                "Talk branch. Once this Event has been triggered she says the lines below instead " +
                "of the ones above. None = no branch."), edited.talkBranchEvent);
            if (!string.IsNullOrEmpty(edited.talkBranchEvent))
            {
                EditorGUILayout.LabelField(new GUIContent("Says If Triggered",
                    "What she says here once the If Event has been triggered. Split on / into one line per press."));
                edited.talkTextIfTriggered = EditorGUILayout.TextArea(edited.talkTextIfTriggered ?? "",
                                                                      GUILayout.Height(40f));
                int branchLines = SplitTalkPreview(edited.talkTextIfTriggered).Length;
                EditorGUILayout.LabelField(" ",
                    branchLines == 0 ? "nothing to say" : $"{branchLines} line{(branchLines == 1 ? "" : "s")}",
                    EditorStyles.miniLabel);
            }

            edited.talkTriggersEvent = DrawTriggersEvent(edited.talkTriggersEvent, "talking to her here");

            edited.talkCameraDistance = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Camera Distance", "How far her camera sits from her while she " +
                                                  "talks here, along its own view — smaller is " +
                                                  "closer up. 0 = the angel prefab's own."),
                edited.talkCameraDistance));

            // The default is read off the angel actually in the scene, so it is the number her
            // camera really uses rather than one remembered here.
            var angel = FindFirstObjectByType<AngelCompanion>();
            string fallback = angel == null
                ? "no angel in the scene to read it from"
                : $"{angel.DefaultTalkCameraDistance:0.###}";
            EditorGUILayout.LabelField(" ",
                edited.talkCameraDistance > 0f ? $"default {fallback}" : $"using default: {fallback}",
                EditorStyles.miniLabel);

            EditorGUI.indentLevel--;
        }

        EditorGUI.indentLevel--;
        return edited;
    }

    /// <summary>
    /// Mirrors AngelPerchPoint.SplitTalkLines so the panel counts exactly what will play — blank
    /// pieces dropped, so a trailing slash is a typo rather than an empty beat.
    /// </summary>
    protected static string[] SplitTalkPreview(string say)
    {
        if (string.IsNullOrWhiteSpace(say)) return System.Array.Empty<string>();
        return say.Split('/').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
    }

    /// <summary>
    /// Puts a perch onto something just generated, standing her at <paramref name="tipLocal"/> in
    /// that object's own space — so a scaled or turned piece carries her tip with it. Nothing is
    /// left behind when the block is off, so turning it off and generating again takes the perch
    /// away.
    /// </summary>
    protected void ApplyPerch(GameObject placed, LevelSelectDesignerData.DesignerPerch perch,
                              Vector3 tipLocal)
    {
        if (placed == null) return;

        var point = placed.GetComponent<AngelPerchPoint>();
        var talk  = placed.GetComponent<LevelSelectAngelTalk>();
        var reach = placed.GetComponent<LevelSelectInteractPoint>();

        if (perch == null || !perch.enabled)
        {
            // Order matters: the talk requires the perch, so Unity refuses to take the perch away
            // while it is still sitting there.
            if (talk  != null) Undo.DestroyObjectImmediate(talk);
            if (point != null) Undo.DestroyObjectImmediate(point);
            return;
        }

        if (point == null) point = Undo.AddComponent<AngelPerchPoint>(placed);

        point.Configure(tipLocal, perch.perchRadius, perch.talkRadius, perch.priority,
                        perch.talkEnabled, perch.talkText, perch.landingCurveSize,
                        perch.startPerch, perch.talkPrompt, perch.talkCameraDistance);
        point.ConfigureChain(perch.chain, perch.chainGroup, perch.chainStep);
        point.ConfigureTalkBranch(perch.talkBranchEvent, perch.talkTextIfTriggered);
        EditorUtility.SetDirty(point);

        // Talking runs through the map's own interact system, so a talking perch needs the point
        // that notices the boat as well — the same pair a poster gets.
        if (!perch.talkEnabled)
        {
            if (talk != null) Undo.DestroyObjectImmediate(talk);
            return;
        }

        if (talk  == null) talk  = Undo.AddComponent<LevelSelectAngelTalk>(placed);
        if (reach == null) reach = Undo.AddComponent<LevelSelectInteractPoint>(placed);

        reach.prompt = string.IsNullOrWhiteSpace(perch.talkPrompt) ? "Talk" : perch.talkPrompt;
        reach.radius = perch.talkRadius;
        reach.triggersEvent = perch.talkTriggersEvent ?? "";

        EditorUtility.SetDirty(talk);
        EditorUtility.SetDirty(reach);
    }

    // Only one perch should start the map with the angel stood on it.
    protected static void NotStartPerch(LevelSelectDesignerData.DesignerPerch perch)
    {
        if (perch != null) perch.startPerch = false;
    }
}

#endif
