using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lake Ripple Areas — circles of a lake's water where waves rise and fall, Radial (rings out from
/// the middle) or Linear (straight waves one way across, like the Wave Bands). Full strength out to
/// the Fade Radius, easing away to nothing at the Radius.
///
/// Nothing is built: the water's shader draws them and the boat rides them, both off the lake's
/// list (RippleAreas.cs, pushed every frame by ApplyAesthetics), so an edit shows at once. Each
/// area's look — Up/Down Brightness, spacing, speed, distortion, Wave Height and Normal Strength —
/// is its linked Ripple Area Preset, picked on the core preset row in its panel and edited in the
/// Preset Editor. A new area, and any area with none, wears the Default RippleArea.
///
/// Lake mode: Add Ripple Area (or Add ▾ > Ripple Area), then click in a lake to drop one there. Each
/// shows on the map as a point marker at its middle; picked, its Radius and Fade Radius show round
/// it, and a Linear one an arrow the way its waves travel. While its preset is open in the Preset
/// Editor, its wave crests are drawn too, from the window's copy — a Radial area's standing still,
/// a Linear area's travelling across it at the Speed. Drag the marker to move it (its middle is held inside the lake).
/// The Select tool picks them by the marker too. Delete removes the picked one.
/// </summary>
public partial class LevelDesigner
{
    private const string RippleAreaKindName = "Ripple Area";

    internal const string RippleAreaPresetFolder      = "Assets/ScriptsData/DataScripts/RippleAreaPresets";
    internal const string DefaultRippleAreaPresetPath = RippleAreaPresetFolder + "/Default RippleArea.asset";

    /// <summary>The Default RippleArea — what a new area, or one with no preset, wears. Made from the
    /// preset's own defaults when it isn't there and <paramref name="create"/> is set.</summary>
    internal static RippleAreaPreset DefaultRippleAreaPreset(bool create)
    {
        var preset = AssetDatabase.LoadAssetAtPath<RippleAreaPreset>(DefaultRippleAreaPresetPath);
        if (preset != null || !create) return preset;

        // On disk but not loaded (not imported yet): never write over it — it holds the numbers
        // the River Tuner had.
        if (System.IO.File.Exists(DefaultRippleAreaPresetPath))
        {
            Debug.Log($"[LevelSelectDesigner] {DefaultRippleAreaPresetPath} isn't imported yet — left as it is.");
            return null;
        }

        LevelSelectRiverPresetLibrary.EnsureFolder(RippleAreaPresetFolder);
        preset = CreateInstance<RippleAreaPreset>();
        AssetDatabase.CreateAsset(preset, DefaultRippleAreaPresetPath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[LevelSelectDesigner] Made {DefaultRippleAreaPresetPath} — every new Ripple Area wears it.");
        return preset;
    }

    /// <summary>
    /// Every Ripple Area with no preset is given the Default RippleArea — on the world's asset as
    /// well as the workspace copy, so play reads it too. Areas placed before the presets had their
    /// look in the River Tuner; the Default RippleArea was made from those numbers.
    /// </summary>
    private void GiveRippleAreasPresets()
    {
        if (!Needs(_data) && !Needs(_sourceData)) return;
        var fallback = DefaultRippleAreaPreset(create: true);
        if (fallback == null) return;

        int given = Give(_data, fallback);
        if (_sourceData != null && Give(_sourceData, fallback) > 0)
        {
            EditorUtility.SetDirty(_sourceData);
            AssetDatabase.SaveAssetIfDirty(_sourceData);
        }
        Debug.Log($"[LevelSelectDesigner] {given} Ripple Area(s) with no preset now wear '{fallback.name}'.");

        static bool Needs(LevelSelectDesignerData data)
            => data?.lakes != null && data.lakes.Exists(l => l?.rippleAreas != null && l.rippleAreas.Exists(a => a != null && a.preset == null));

        static int Give(LevelSelectDesignerData data, RippleAreaPreset preset)
        {
            int n = 0;
            if (data?.lakes == null) return 0;
            foreach (var lake in data.lakes)
                if (lake?.rippleAreas != null)
                    foreach (var area in lake.rippleAreas)
                        if (area != null && area.preset == null) { area.preset = preset; n++; }
            return n;
        }
    }

    private string  _selectedRippleAreaId;
    private bool    _addingRippleArea;
    private bool    _pendingAddRippleArea;
    private bool    _dragRippleArea;
    private Vector2 _rippleDragOffset;
    private bool    _foldLakeRippleAreas = true;

    private static readonly Color RippleAreaColour = new Color(0.45f, 0.9f, 0.95f);

    private LevelSelectDesignerData.DesignerRippleArea SelectedRippleArea
        => SelectedLake?.rippleAreas?.Find(a => a != null && a.id == _selectedRippleAreaId);

    private void SelectRippleArea(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area)
    {
        _selectedLakeId       = lake.id;
        _selectedIslandId     = null;
        _selectedRippleAreaId = area.id;
        _selectedNodeId       = null;
    }

    private (LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area) RippleAreaById(string id)
    {
        if (_data?.lakes == null) return (null, null);
        foreach (var lake in _data.lakes)
        {
            var area = lake?.rippleAreas?.Find(a => a != null && a.id == id);
            if (area != null) return (lake, area);
        }
        return (null, null);
    }

    /// <summary>The area whose middle marker is under the mouse (canvas position).</summary>
    private bool FindRippleAreaAtCanvas(Vector2 mouse, out LevelSelectDesignerData.DesignerLake lake,
                                        out LevelSelectDesignerData.DesignerRippleArea area)
    {
        lake = null; area = null;
        if (_data?.lakes == null) return false;
        float best = NODE_RADIUS * NODE_RADIUS;
        foreach (var l in _data.lakes)
        {
            if (l?.rippleAreas == null) continue;
            foreach (var a in l.rippleAreas)
            {
                if (a == null) continue;
                float d = (WorldToCanvas(new Vector3(a.positionXZ.x, l.height, a.positionXZ.y)) - mouse).sqrMagnitude;
                if (d <= best) { best = d; lake = l; area = a; }
            }
        }
        return area != null;
    }

    /// <summary>Moves an area's middle, held inside its lake's shoreline. False when it would leave the lake.</summary>
    private bool MoveRippleArea(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area, Vector2 to)
    {
        var shore = _data.LakeOutlineXZ(lake, CanvasLakeSpacing);
        if (shore.Count >= 3 && !LakeShape.Contains(shore, to)) return false;
        area.positionXZ = to;
        return true;
    }

    private void AddRippleAreaAt(LevelSelectDesignerData.DesignerLake lake, Vector2 at)
    {
        Undo.RecordObject(_data, "Add Ripple Area");
        var area = new LevelSelectDesignerData.DesignerRippleArea
        {
            preset = DefaultRippleAreaPreset(create: true),
            id         = System.Guid.NewGuid().ToString(),
            positionXZ = at,
        };
        lake.rippleAreas ??= new System.Collections.Generic.List<LevelSelectDesignerData.DesignerRippleArea>();
        lake.rippleAreas.Add(area);
        SelectRippleArea(lake, area);
        _addingRippleArea = false;
        _consoleStatusMsg = "Ripple Area added — its waves show on the water now.";
        MarkDirty();
    }

    private void RemoveRippleArea(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area)
    {
        lake.rippleAreas.Remove(area);
        if (_selectedRippleAreaId == area.id) _selectedRippleAreaId = null;
        MarkDirty();
    }

    /// <summary>Delete in Lake mode, with an area picked.</summary>
    private bool DeleteSelectedRippleArea()
    {
        var lake = SelectedLake;
        var area = SelectedRippleArea;
        if (lake == null || area == null) return false;
        Undo.RecordObject(_data, "Delete Ripple Area");
        RemoveRippleArea(lake, area);
        Repaint();
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // THE MAP
    // ══════════════════════════════════════════════════════════════

    /// <summary>Lake mode's ripple area handling, before the islands'. True when the event was an area's.</summary>
    private bool HandleRippleAreaMouse(Event e)
    {
        if (e.type == EventType.MouseDown && e.button == 0)
        {
            Vector3 world = CanvasToWorldPos(e.mousePosition);

            // Armed (the lake panel's Add Ripple Area, or Add ▾ > Ripple Area): it goes in the lake clicked.
            if (_addingRippleArea)
            {
                var into = _data.LakeAt(world, CanvasLakeSpacing);
                if (into != null) AddRippleAreaAt(into, XZ(world));
                else _consoleStatusMsg = "A Ripple Area goes inside a lake — click in one.";
                Repaint(); e.Use(); return true;
            }

            // On an area's marker: pick it, and drag it.
            if (FindRippleAreaAtCanvas(e.mousePosition, out var lake, out var area))
            {
                SelectRippleArea(lake, area);
                Undo.RecordObject(_data, "Move Ripple Area");
                _dragRippleArea   = true;
                _rippleDragOffset = area.positionXZ - XZ(world);
                Repaint(); e.Use(); return true;
            }
            return false;
        }

        if (e.type == EventType.MouseDrag && e.button == 0 && _dragRippleArea)
        {
            var lake = SelectedLake; var area = SelectedRippleArea;
            if (lake != null && area != null)
                MoveRippleArea(lake, area, XZ(CanvasToWorldPos(e.mousePosition)) + _rippleDragOffset);
            MarkDirty(); Repaint(); e.Use(); return true;
        }

        if (e.type == EventType.MouseUp && e.button == 0 && _dragRippleArea)
        {
            _dragRippleArea = false;
            Repaint(); e.Use(); return true;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && _addingRippleArea)
        {
            _addingRippleArea = false;
            Repaint(); e.Use(); return true;
        }
        return false;
    }

    /// <summary>Each area's middle as a point marker; the picked one with its Radius and Fade Radius
    /// round it, and a Linear one's direction arrow.</summary>
    private void DrawRippleAreas(LevelSelectDesignerData.DesignerLake lake)
    {
        if (lake.rippleAreas == null) return;

        foreach (var area in lake.rippleAreas)
        {
            if (area == null) continue;
            bool    picked = area.id == _selectedRippleAreaId;
            Color   col    = Faded(new Color(RippleAreaColour.r, RippleAreaColour.g, RippleAreaColour.b, picked ? 1f : 0.7f));
            Vector2 middle = WorldToCanvas(new Vector3(area.positionXZ.x, lake.height, area.positionXZ.y));

            // Picked, with its preset open in the Preset Editor: the crests, from the window's copy.
            var edited = picked ? LevelSelectPresetEditorWindow.EditedRippleAreaPreset(area.preset) : null;
            if (edited != null)
                DrawRippleAreaCrests(lake, area, edited, new Color(col.r, col.g, col.b, col.a * 0.85f));

            if (picked)
            {
                float radius = Mathf.Max(0.01f, area.radius);
                DrawRippleAreaCircle(lake, area.positionXZ, radius, col, 2.5f);
                DrawRippleAreaCircle(lake, area.positionXZ, Mathf.Clamp(area.fadeRadius, 0f, radius),
                                     new Color(col.r, col.g, col.b, col.a * 0.6f), 1.5f);
                if (area.type == LevelSelectDesignerData.RippleAreaType.Linear)
                    DrawRippleAreaDirection(lake, area, edited ?? RippleAreaPreset.Showing(area.preset), col);
            }

            Handles.color = picked ? Color.white : col;
            DrawThickCircle(middle, NODE_RADIUS * 0.55f, 3f);
            Handles.DrawSolidDisc(middle, Vector3.forward, NODE_RADIUS * 0.2f);
        }
    }

    // A world circle on the map, as a thick line.
    private void DrawRippleAreaCircle(LevelSelectDesignerData.DesignerLake lake, Vector2 middle, float radius, Color colour, float width)
    {
        if (radius <= 0f) return;
        const int Steps = 72;
        var pts = new Vector3[Steps + 1];
        for (int i = 0; i <= Steps; i++)
        {
            float   a = i * (Mathf.PI * 2f / Steps);
            Vector2 p = middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            pts[i] = WorldToCanvas(new Vector3(p.x, lake.height, p.y));
        }
        Handles.color = colour;
        DrawSolidLine(width, pts);
    }

    /// <summary>
    /// A picked Linear area's direction: an arrow from its middle out to the Radius, the way its
    /// waves travel — along the Angle, or back the other way when the preset's Speed is below 0.
    /// </summary>
    private void DrawRippleAreaDirection(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area,
                                         RippleAreaPreset look, Color colour)
    {
        float   radius = Mathf.Max(0.01f, area.radius);
        float   a      = area.angle * Mathf.Deg2Rad;
        Vector2 way    = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (look != null && look.speed < 0f ? -1f : 1f);

        Vector2 from = WorldToCanvas(new Vector3(area.positionXZ.x, lake.height, area.positionXZ.y));
        Vector2 end  = area.positionXZ + way * radius;
        Vector2 tip  = WorldToCanvas(new Vector3(end.x, lake.height, end.y));
        float   len  = (tip - from).magnitude;
        if (len < 1f) return;

        Vector2 dir  = (tip - from) / len;
        Vector2 side = new Vector2(-dir.y, dir.x);
        float   head = Mathf.Clamp(len * 0.2f, 8f, 18f);
        Vector2 back = tip - dir * head;

        Handles.color = colour;
        float start = NODE_RADIUS * 0.55f;   // clear of the middle marker
        if (len - head > start)
            DrawSolidLine(2.5f, (Vector3)(from + dir * start), (Vector3)back);
        Handles.DrawAAConvexPolygon((Vector3)tip, (Vector3)(back + side * head * 0.55f), (Vector3)(back - side * head * 0.55f));
    }

    // Past this many crests across an area only every so many is drawn — packed that close they'd
    // fill the area solid anyway.
    private const int RippleCrestMaxLines = 300;

    // How finely a crest is followed, in canvas pixels per point.
    private const float RippleCrestPixelsPerPoint = 6f;

    // How often the map redraws while a Linear area's crests are travelling.
    private const double RippleCrestRepaintSeconds = 1.0 / 30.0;

    private bool   _rippleCrestRepaintQueued;
    private double _rippleCrestRepaintAt;

    // One redraw, a moment from now, for the travelling crests — held to RippleCrestRepaintSeconds
    // rather than redrawing the whole map as fast as the editor can.
    private void QueueRippleCrestRepaint()
    {
        if (_rippleCrestRepaintQueued) return;
        _rippleCrestRepaintQueued = true;
        _rippleCrestRepaintAt     = EditorApplication.timeSinceStartup + RippleCrestRepaintSeconds;
        EditorApplication.update += RippleCrestRepaintTick;
    }

    private void RippleCrestRepaintTick()
    {
        if (this != null && EditorApplication.timeSinceStartup < _rippleCrestRepaintAt) return;
        EditorApplication.update -= RippleCrestRepaintTick;
        _rippleCrestRepaintQueued = false;
        if (this != null) Repaint();
    }

    /// <summary>
    /// The area's wave crests on the map — where the wave is at its top, from <paramref name="look"/>'s
    /// Spacing and Distort Strength/Scale: rings round the middle on a Radial area, standing still
    /// (time 0); straight lines across its Angle on a Linear one, travelling across the area at the
    /// preset's Speed, as the water's do. Out to the Radius. The same bending the shader does
    /// (RippleAreas.Wander), so the shapes match the water's.
    /// </summary>
    private void DrawRippleAreaCrests(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area,
                                      RippleAreaPreset look, Color colour)
    {
        float   radius  = Mathf.Max(0.01f, area.radius);
        float   spacing = Mathf.Max(look.spacing, 1e-3f);
        float   bend    = Mathf.Abs(look.distortStrength);
        Vector2 mid     = area.positionXZ;
        bool    linear  = area.type == LevelSelectDesignerData.RippleAreaType.Linear;

        // A crest is where the wave's phase — distance (or distance along the Angle) in spacings,
        // plus the bend — is a whole number. The bend reaches Distort Strength either way.
        int first = linear ? Mathf.FloorToInt(-radius / spacing - bend) : Mathf.FloorToInt(-bend);
        int last  = Mathf.CeilToInt(radius / spacing + bend);
        int stride = Mathf.Max(1, Mathf.CeilToInt((last - first + 1) / (float)RippleCrestMaxLines));

        // A Linear area's crests travel: the wave's phase falls by Speed / Spacing a second (the
        // shader's travel), so crest k sits that far further along. Only the part past a whole
        // stride matters — a whole stride on is the next drawn crest. On the water's clock in play
        // (_Time.y = Time.time), so the map's crests sit on the water's; the editor's out of play.
        float shift = 0f;
        if (linear && Mathf.Abs(look.speed) > 1e-6f)
        {
            double clock  = Application.isPlaying ? Time.timeAsDouble : EditorApplication.timeSinceStartup;
            double travel = clock * look.speed / spacing;
            shift  = (float)(travel - System.Math.Floor(travel / stride) * stride);
            first -= stride;
            QueueRippleCrestRepaint();
        }

        float a = area.angle * Mathf.Deg2Rad;
        Vector2 along  = new Vector2(Mathf.Cos(a), Mathf.Sin(a));   // the way a Linear area's waves travel
        Vector2 across = new Vector2(-along.y, along.x);

        // Where on a line out from the middle (or along the Angle) crest k lies: the bend moves
        // with the point, so it is settled over a few passes.
        Vector2 Settle(int k, Vector2 origin, Vector2 dir)
        {
            float t = (k + shift) * spacing;
            for (int pass = 0; pass < 4; pass++)
                t = (k + shift - RippleAreas.Wander(origin + dir * t, look.distortStrength, look.distortScale)) * spacing;
            return origin + dir * t;
        }

        Handles.color = colour;
        var line = new System.Collections.Generic.List<Vector3>(258);
        void Flush()
        {
            if (line.Count >= 2) DrawSolidLine(1.5f, line.ToArray());
            line.Clear();
        }

        for (int k = first; k <= last; k += stride)
        {
            int steps;
            if (linear) steps = Mathf.Clamp(Mathf.CeilToInt(2f * radius * _zoom / RippleCrestPixelsPerPoint), 8, 256);
            else
            {
                float ring = Mathf.Max(0f, k * spacing);
                steps = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * ring * _zoom / RippleCrestPixelsPerPoint), 24, 256);
            }

            for (int i = 0; i <= steps; i++)
            {
                Vector2 p;
                if (linear)
                {
                    float t = Mathf.Lerp(-radius, radius, i / (float)steps);
                    p = Settle(k, mid + across * t, along);
                }
                else
                {
                    float   ang = i * (Mathf.PI * 2f / steps);
                    Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    p = Settle(k, mid, dir);
                    if (Vector2.Dot(p - mid, dir) < 0f) { Flush(); continue; }   // bent back past the middle
                }

                if ((p - mid).sqrMagnitude >= radius * radius) { Flush(); continue; }
                line.Add(WorldToCanvas(new Vector3(p.x, lake.height, p.y)));
            }
            Flush();
        }
    }

    // ══════════════════════════════════════════════════════════════
    // THE LEFT PANEL
    // ══════════════════════════════════════════════════════════════

    /// <summary>The lake panel's Ripple Areas: Add Ripple Area, and a row each that picks it.</summary>
    private void DrawLakeRippleAreas(LevelSelectDesignerData.DesignerLake lake)
    {
        lake.rippleAreas ??= new System.Collections.Generic.List<LevelSelectDesignerData.DesignerRippleArea>();
        EditorGUI.indentLevel++;

        var prev = GUI.backgroundColor;
        if (_addingRippleArea) GUI.backgroundColor = RippleAreaColour;
        bool arm = GUILayout.Toggle(_addingRippleArea,
                                    new GUIContent("Add Ripple Area", "Then click in the lake to drop one there."),
                                    GUI.skin.button);
        if (arm != _addingRippleArea)
        {
            if (arm && _mode != DesignerMode.Lake) SetMode(DesignerMode.Lake);   // lets go of any arming
            _addingRippleArea = arm;
            if (arm) _addingIsland = false;
        }
        GUI.backgroundColor = prev;
        if (_addingRippleArea)
            EditorGUILayout.HelpBox("Click in the lake where the Ripple Area goes. Esc cancels.", MessageType.Info);

        LevelSelectDesignerData.DesignerRippleArea remove = null;
        for (int k = 0; k < lake.rippleAreas.Count; k++)
        {
            var area = lake.rippleAreas[k];
            if (area == null) continue;
            var row = BeginPanelRow();
            if (row.FillButton($"Ripple Area {k + 1} ({area.type})", EditorStyles.miniButton, reserve: 26))
                SelectRippleArea(lake, area);
            if (row.Button("✕", EditorStyles.miniButton, width: 22)) remove = area;
            row.Dispose();
        }

        if (remove != null)
        {
            Undo.RecordObject(_data, "Delete Ripple Area");
            RemoveRippleArea(lake, remove);
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>A picked Ripple Area, alone in the left panel (Lake mode, or picked with Select).</summary>
    private void DrawRippleAreaPanel(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerRippleArea area)
    {
        EditorGUILayout.Space(6);
        SelectionHeading($"Ripple Area {lake.rippleAreas.IndexOf(area) + 1}");
        EditorGUILayout.LabelField($"In {lake.name}", EditorStyles.miniLabel);

        bool groupEdit = _mode == DesignerMode.Select;   // several picked: a change goes to them all
        if (groupEdit) DrawPickedNote();
        if (groupEdit) BeginGroupEdit();
        Undo.RecordObject(_data, "Edit Ripple Area");

        EditorGUI.BeginChangeCheck();
        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where the area's middle is on the map, in world X and Z. Held inside the lake."),
            area.positionXZ);
        var type = (LevelSelectDesignerData.RippleAreaType)EditorGUILayout.EnumPopup(
            new GUIContent("Type", "Radial: rings travelling out from the middle. Linear: straight waves " +
                                   "travelling one way across the area, like the Wave Bands."), area.type);
        float angle = area.angle;
        if (type == LevelSelectDesignerData.RippleAreaType.Linear)
            angle = EditorGUILayout.Slider(
                new GUIContent("Angle", "Which way the waves travel across the map, in degrees — 0 along world X, " +
                                        "90 along world Z."), area.angle, 0f, 360f);
        float radius = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Radius", "How far out the waves reach from the middle. They're gone at this distance."),
            area.radius));
        float fade = Mathf.Clamp(EditorGUILayout.FloatField(
            new GUIContent("Fade Radius", "Where the waves begin to fade out: full strength inside it, easing " +
                                          "away to nothing at the Radius."), area.fadeRadius), 0f, radius);
        if (EditorGUI.EndChangeCheck())
        {
            area.type       = type;
            area.angle      = angle;
            area.radius     = radius;
            area.fadeRadius = fade;
            if (at != area.positionXZ && !MoveRippleArea(lake, area, at))
                _consoleStatusMsg = "A Ripple Area's middle stays inside its lake.";
            MarkDirty();
        }

        // Its look: the linked Ripple Area Preset (the core preset row — Edit opens it in the
        // Preset Editor, and while it's open there the map draws this area's crests).
        EditorGUI.BeginChangeCheck();
        var preset = DrawPresetRow(
            new GUIContent("Preset", "How the waves move — Spacing, Speed, Distort Strength/Scale and Wave " +
                                     "Height — from " + RippleAreaPresetFolder + ". Linked: Edit changes it on every " +
                                     "area wearing it. None = no waves. How they're lit (Up/Down Brightness, Normal " +
                                     "Strength/Softness) is the same for every area: Level Select River Tuner ▸ " +
                                     "Water Lines ▸ Lake Ripple Areas."),
            area.preset, RippleAreaPresetFolder, "Ripple Area",
            () => CopyOfPreset(area.preset != null ? area.preset : DefaultRippleAreaPreset(create: false)),
            made =>
            {
                Undo.RecordObject(_data, "Ripple Area Preset");
                area.preset = made;
                MarkDirty();
                Repaint();
            });
        if (EditorGUI.EndChangeCheck() && preset != area.preset)
        {
            area.preset = preset;
            MarkDirty();
        }

        if (groupEdit) EndGroupEdit();
    }

    // ══════════════════════════════════════════════════════════════
    // THE SELECT TOOL
    // ══════════════════════════════════════════════════════════════

    /// <summary>A Ripple Area, picked by its middle marker, shown alone in the panel, dragged with everything picked.</summary>
    private SelectKind RippleAreaSelectKind() => new SelectKind(RippleAreaKindName)
    {
        Find  = m => FindRippleAreaAtCanvas(m, out _, out var area) ? area.id : null,
        All   = AllRippleAreaIds,
        Shown = () => SelectedRippleArea?.id,
        Show  = id =>
        {
            var (lake, area) = RippleAreaById(id);
            if (area != null) ShowFreestanding(() => SelectRippleArea(lake, area));
        },
        At     = id =>
        {
            var (lake, area) = RippleAreaById(id);
            return area != null ? new Vector3(area.positionXZ.x, lake?.height ?? WallWaterY, area.positionXZ.y) : (Vector3?)null;
        },
        Hold   = id => RippleAreaById(id).area is { } area ? (object)area.positionXZ : null,
        MoveBy = (id, start, offset) =>
        {
            var (lake, area) = RippleAreaById(id);
            if (area != null && start is Vector2 from) MoveRippleArea(lake, area, from + offset);
        },
        Moved  = _ => MarkDirty(),
        Delete = id =>
        {
            var (lake, area) = RippleAreaById(id);
            if (area == null) return;
            Undo.RecordObject(_data, "Delete Ripple Area");
            RemoveRippleArea(lake, area);
            Repaint();
        },
        Data = id => RippleAreaById(id).area is { } area ? new object[] { area } : null,
    };

    // Every lake's Ripple Areas — for a box dragged in Select.
    private System.Collections.Generic.IEnumerable<string> AllRippleAreaIds()
    {
        if (_data?.lakes == null) yield break;
        foreach (var lake in _data.lakes)
        {
            if (lake?.rippleAreas == null) continue;
            foreach (var area in lake.rippleAreas)
                if (area != null) yield return area.id;
        }
    }
}

#endif
