using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Right-click on a node path in the map — a wall, a pipe, or a designer's own (the Level Select
/// Designer's rivers) — for a menu of what can be done there:
///
///   on a node:            Add Node Before · Add Node After · Delete Node (+ the designer's own)
///   on a pipe support:    Delete Support
///   on the line between:  Add Node Here, where it was clicked
///   on anything wearing presets (any tool): Edit Preset — opens the preset where it is edited
///
/// Anything that can't be done there is greyed with the reason. It works in the Select tools
/// (every path) and in each path's own tool (only that path). Items are carried out after the
/// menu closes, so each finds its piece again by ID first.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>Which node paths a tool's right-click menu answers for.</summary>
    [Flags]
    protected enum NodeMenuPaths
    {
        Walls = 1,
        Pipes = 2,
        Own   = 4,   // the designer's own, through AddOwnNodeMenuItems
        All   = Walls | Pipes | Own,
    }

    /// <summary>
    /// The designer's own node paths on the right-click menu. <paramref name="lines"/> false: a
    /// node of its own under <paramref name="canvas"/>; true: the line between two. Adds its
    /// items and returns true when something of its own is there.
    /// </summary>
    protected virtual bool AddOwnNodeMenuItems(GenericMenu menu, Vector2 canvas, bool lines) => false;

    /// <summary>
    /// Right-click on the map: the menu for the node, support or line under the mouse, among
    /// <paramref name="paths"/>. True when a menu opened (the event is used).
    /// </summary>
    protected bool HandleNodeMenu(Event e, NodeMenuPaths paths)
    {
        if (e.type != EventType.MouseDown || e.button != 1) return false;

        var     menu  = new GenericMenu();
        Vector2 mouse = e.mousePosition;
        bool walls = (paths & NodeMenuPaths.Walls) != 0;
        bool pipes = (paths & NodeMenuPaths.Pipes) != 0;
        bool own   = (paths & NodeMenuPaths.Own)   != 0;

        bool found =
            // Nodes first — they sit on the lines.
            (walls && FindWallNodeAtCanvas(mouse, out string nodeWall, out int wallNode) &&
                AddWallNodeMenuItems(menu, nodeWall, wallNode)) ||
            (pipes && FindPipeNodeAtCanvas(mouse, out string nodePipe, out int pipeNode) &&
                AddPipeNodeMenuItems(menu, nodePipe, pipeNode)) ||
            (pipes && FindPipeSupportAtCanvas(mouse, out string supportPipe, out int support) &&
                AddPipeSupportMenuItems(menu, supportPipe, support)) ||
            (own && AddOwnNodeMenuItems(menu, mouse, lines: false)) ||
            // Then the lines between.
            (walls && FindWallStretchAtCanvas(mouse, out string lineWall, out int stretch, out float t) &&
                AddWallLineMenuItems(menu, lineWall, stretch, t)) ||
            (pipes && FindPipeAtCanvas(mouse, out string linePipe, out int leg, out float along) &&
                AddPipeLineMenuItems(menu, linePipe, leg, along)) ||
            (own && AddOwnNodeMenuItems(menu, mouse, lines: true));

        // Whatever is under the mouse wears presets: Edit Preset on the same menu.
        bool presets = AddEditPresetMenuItems(menu, mouse, separate: found);

        if (!found && !presets) return false;
        menu.ShowAsContext();
        e.Use();
        return true;
    }

    // ─────────────────────────────────────────────
    // EDIT PRESET
    // ─────────────────────────────────────────────

    /// <summary>
    /// Right-click on the map, in any tool: when what's under the mouse wears presets, a menu of
    /// Edit Preset items, each opening its preset wherever it is edited (<see cref="PresetEditing.Open"/>,
    /// the same as the panel's Edit button). Call it for a right-click no tool took. True when a menu opened.
    /// </summary>
    protected bool HandleEditPresetMenu(Event e)
    {
        if (e.type != EventType.MouseDown || e.button != 1) return false;
        var menu = new GenericMenu();
        if (!AddEditPresetMenuItems(menu, e.mousePosition, separate: false)) return false;
        menu.ShowAsContext();
        e.Use();
        return true;
    }

    // The presets of everything under the mouse that plain Select can pick — each piece's own
    // records (its panel's Data), top-most first. One preset: "Edit Preset — Name"; several: an
    // Edit Preset submenu, each named by its slot (and by its piece when more than one piece has some).
    private bool AddEditPresetMenuItems(GenericMenu menu, Vector2 canvas, bool separate)
    {
        var found = PresetsUnderCanvas(canvas);
        if (found.Count == 0) return false;

        if (separate) menu.AddSeparator("");
        if (found.Count == 1)
        {
            var only = found[0].preset;
            menu.AddItem(new GUIContent($"Edit Preset — {MenuSafe(only.name)}"), false, () => OpenPresetFromMenu(only));
            return true;
        }

        bool byPiece = found.Select(f => f.piece).Distinct().Count() > 1;
        foreach (var (piece, slot, preset) in found)
        {
            var    open  = preset;
            string label = byPiece ? $"{piece}: {slot}" : slot;
            menu.AddItem(new GUIContent($"Edit Preset/{MenuSafe(label)} — {MenuSafe(preset.name)}"), false,
                         () => OpenPresetFromMenu(open));
        }
        return true;
    }

    private static void OpenPresetFromMenu(ScriptableObject preset)
    {
        if (preset == null) return;
        Debug.Log($"[EditPresetMenu] Opening '{preset.name}' ({preset.GetType().Name}) {PresetEditing.WhereEdited(preset.GetType())}");
        PresetEditing.Open(preset);
    }

    // A slash in a menu label opens a submenu.
    private static string MenuSafe(string text) => (text ?? "").Replace('/', '∕');

    private List<(string piece, string slot, ScriptableObject preset)> PresetsUnderCanvas(Vector2 canvas)
    {
        var found = new List<(string piece, string slot, ScriptableObject preset)>();
        var tool  = SelectVariants?.FirstOrDefault();
        if (tool?.Kinds == null) return found;

        foreach (var kind in tool.Kinds)
        {
            if (kind?.Data == null) continue;
            try
            {
                IEnumerable<string> ids = kind.FindAll != null ? kind.FindAll(canvas)
                                        : kind.Find    != null ? new[] { kind.Find(canvas) } : null;
                if (ids == null) continue;
                foreach (string id in ids)
                {
                    if (id == null) continue;
                    var records = kind.Data(id);
                    if (records == null) continue;
                    foreach (var record in records) CollectPresets(record, kind.Name, 0, found);
                }
            }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        return found;
    }

    // Every preset slot on a record (and on the plain records inside it, two deep) holding a preset
    // some window edits — each preset once.
    private static void CollectPresets(object record, string piece, int depth,
                                       List<(string piece, string slot, ScriptableObject preset)> into)
    {
        if (record == null) return;
        foreach (var field in record.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!field.IsPublic && field.GetCustomAttribute<SerializeField>() == null) continue;
            var type = field.FieldType;

            if (typeof(ScriptableObject).IsAssignableFrom(type))
            {
                if (field.GetValue(record) is ScriptableObject preset && preset != null &&
                    PresetEditing.CanEdit(preset) && !into.Exists(f => f.preset == preset))
                    into.Add((piece, PresetSlotName(record.GetType(), field.Name), preset));
            }
            else if (depth < 2 && type.IsClass && type.IsSerializable && type != typeof(string) &&
                     !typeof(UnityEngine.Object).IsAssignableFrom(type) && !typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
                CollectPresets(field.GetValue(record), piece, depth + 1, into);
        }
    }

    // "towerPreset" → "Tower Preset"; a slot named just "preset" takes its record's name
    // (DesignerRimNode → "Rim Node Preset").
    private static string PresetSlotName(Type recordType, string fieldName)
    {
        if (fieldName != "preset") return ObjectNames.NicifyVariableName(fieldName);
        string owner = recordType.Name.StartsWith("Designer") ? recordType.Name.Substring("Designer".Length) : recordType.Name;
        return ObjectNames.NicifyVariableName(owner) + " Preset";
    }

    /// <summary>A menu item, or greyed with <paramref name="whyNot"/> in brackets when that isn't null.</summary>
    protected static void NodeMenuItem(GenericMenu menu, string label, string whyNot, GenericMenu.MenuFunction act)
    {
        if (whyNot == null) menu.AddItem(new GUIContent(label), false, act);
        else                menu.AddDisabledItem(new GUIContent($"{label} ({whyNot})"));
    }

    // ─────────────────────────────────────────────
    // WALLS
    // ─────────────────────────────────────────────

    private bool AddWallNodeMenuItems(GenericMenu menu, string wallId, int node)
    {
        var wall = WallById(wallId);
        if (wall == null) return false;
        string whyNot = wall.nodes.Count < 2 ? "needs two nodes" : null;

        NodeMenuItem(menu, "Add Node Before", whyNot, () => InsertWallNodeFromMenu(wallId, node, node));
        NodeMenuItem(menu, "Add Node After",  whyNot, () => InsertWallNodeFromMenu(wallId, node, node + 1));
        menu.AddSeparator("");
        NodeMenuItem(menu, "Delete Node", null, () =>
        {
            var w = WallById(wallId);
            if (w == null || node >= w.nodes.Count) return;
            SelectWall(wallId, node);
            DeleteSelectedWallPart();
            SelectWall(SelectedWall != null ? _selectedWallId : null, -1);
        });
        return true;
    }

    private bool AddWallLineMenuItems(GenericMenu menu, string wallId, int stretch, float t)
    {
        NodeMenuItem(menu, "Add Node Here", null, () => InsertWallNodeOnStretch(wallId, stretch, t));
        return true;
    }

    // `node` is the node the menu was opened on, so the item can tell the wall changed meanwhile.
    private void InsertWallNodeFromMenu(string wallId, int node, int at)
    {
        var wall = WallById(wallId);
        if (wall == null || wall.nodes.Count < 2 || node >= wall.nodes.Count) return;

        Undo.RecordObject(DesignData, "Add Wall Node");
        int added = InsertWallNode(wall, at);
        SelectWall(wallId, added);
        MarkDirty();
        RebuildWall(wall);
        Repaint();
    }

    /// <summary>A node on the wall's line, <paramref name="t"/> of the way along the stretch on from node <paramref name="stretch"/>.</summary>
    private void InsertWallNodeOnStretch(string wallId, int stretch, float t)
    {
        var wall = WallById(wallId);
        if (wall == null || stretch < 0 || stretch >= wall.nodes.Count) return;
        int n = wall.nodes.Count;
        if (!wall.closed && stretch >= n - 1) return;

        // Where it goes and how high, taken before the new node shifts the numbering.
        var line = new System.Collections.Generic.List<Vector2>();
        AddWallSlideStretch(wall, stretch, line, t, t);
        int   next   = (stretch + 1) % n;
        float height = Mathf.Lerp(wall.HeightAt(stretch), wall.HeightAt(next), t);

        Undo.RecordObject(DesignData, "Add Wall Node");
        int added = InsertWallNode(wall, stretch + 1);
        var fresh = wall.nodes[added];
        fresh.positionXZ = line[0];
        if (fresh.overrideHeight) fresh.height = height;

        SelectWall(wallId, added);
        MarkDirty();
        RebuildWall(wall);
        Repaint();
    }

    /// Samples taken along each stretch when finding where on a wall's line the mouse is.
    private const int WallMenuSteps = 32;

    /// <summary>
    /// The wall line under the cursor — the stretch it's on (counted from the node it starts at)
    /// and how far along it, as each stretch is built, curved or straight. Gaps aren't hit.
    /// </summary>
    protected bool FindWallStretchAtCanvas(Vector2 canvas, out string wallId, out int stretch, out float t)
    {
        wallId = null; stretch = -1; t = 0f;
        var walls = DesignerWalls;
        if (walls == null) return false;

        var line = new System.Collections.Generic.List<Vector2>();
        for (int w = walls.Count - 1; w >= 0; w--)
        {
            var wall = walls[w];
            if (wall == null || wall.nodes.Count < 2) continue;

            float reach     = Mathf.Max(WallHitReach, wall.thickness * _zoom * 0.5f + 3f);
            float best      = reach;
            int   stretches = wall.closed ? wall.nodes.Count : wall.nodes.Count - 1;
            for (int s = 0; s < stretches; s++)
            {
                if (wall.nodes[s].gapToNext) continue;
                line.Clear();
                AddWallSlideStretch(wall, s, line, 0f, 1f);
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    Vector2 a  = WorldToCanvas(new Vector3(line[i].x, 0f, line[i].y));
                    Vector2 b  = WorldToCanvas(new Vector3(line[i + 1].x, 0f, line[i + 1].y));
                    Vector2 ab = b - a;
                    float   u  = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(canvas - a, ab) / ab.sqrMagnitude) : 0f;
                    float   d  = (canvas - (a + ab * u)).magnitude;
                    if (d >= best) continue;
                    best    = d;
                    wallId  = wall.wallId;
                    stretch = s;
                    t       = (i + u) / (line.Count - 1);
                }
            }
            if (wallId != null) return true;
        }
        return false;
    }

    // ─────────────────────────────────────────────
    // PIPES
    // ─────────────────────────────────────────────

    private bool AddPipeNodeMenuItems(GenericMenu menu, string pipeId, int node)
    {
        var pipe = PipeById(pipeId);
        if (pipe == null) return false;
        string whyNot = pipe.nodes.Count < 2 ? "needs two nodes" : null;

        NodeMenuItem(menu, "Add Node Before", whyNot, () => InsertPipeNodeFromMenu(pipeId, node, node));
        NodeMenuItem(menu, "Add Node After",  whyNot, () => InsertPipeNodeFromMenu(pipeId, node, node + 1));
        menu.AddSeparator("");
        NodeMenuItem(menu, "Delete Node", null, () =>
        {
            var p = PipeById(pipeId);
            if (p == null || node >= p.nodes.Count) return;
            SelectPipe(pipeId, node, -1);
            DeleteSelectedPipePart();
            SelectPipe(SelectedPipe != null ? _selectedPipeId : null, -1, -1);
        });
        return true;
    }

    private bool AddPipeSupportMenuItems(GenericMenu menu, string pipeId, int support)
    {
        NodeMenuItem(menu, "Delete Support", null, () =>
        {
            var p = PipeById(pipeId);
            if (p == null || support >= p.supports.Count) return;
            SelectPipe(pipeId, -1, support);
            DeleteSelectedPipePart();
            SelectPipe(SelectedPipe != null ? _selectedPipeId : null, -1, -1);
        });
        return true;
    }

    private bool AddPipeLineMenuItems(GenericMenu menu, string pipeId, int leg, float along)
    {
        NodeMenuItem(menu, "Add Node Here", null, () => InsertPipeNodeOnLeg(pipeId, leg, along));
        return true;
    }

    private void InsertPipeNodeFromMenu(string pipeId, int node, int at)
    {
        var pipe = PipeById(pipeId);
        if (pipe == null || pipe.nodes.Count < 2 || node >= pipe.nodes.Count) return;

        Undo.RecordObject(DesignData, "Add Pipe Node");
        InsertPipeNode(pipe, at);
        SelectPipe(pipeId, Mathf.Clamp(at, 0, pipe.nodes.Count - 1), -1);
        MarkDirty();
        RebuildPipe(pipe);
        Repaint();
    }

    /// <summary>
    /// A node on the pipe, <paramref name="along"/> of the way down leg <paramref name="leg"/>.
    /// Its height and thickness fall between the two nodes' the same way, and the supports on
    /// that leg stay where they stand, handed to whichever half they're on.
    /// </summary>
    private void InsertPipeNodeOnLeg(string pipeId, int leg, float along)
    {
        var pipe = PipeById(pipeId);
        if (pipe == null || leg < 0 || leg >= pipe.nodes.Count - 1) return;
        along = Mathf.Clamp(along, 0.01f, 0.99f);

        var a = pipe.nodes[leg];
        var b = pipe.nodes[leg + 1];
        var fresh = new LevelSelectDesignerData.PipeNode
            { positionXZ = Vector2.Lerp(a.positionXZ, b.positionXZ, along) };
        if (a.overrideHeight || b.overrideHeight)
        {
            fresh.overrideHeight = true;
            fresh.height         = Mathf.Lerp(pipe.HeightAt(leg), pipe.HeightAt(leg + 1), along);
        }
        if (a.overrideHeightAboveWater || b.overrideHeightAboveWater)
        {
            fresh.overrideHeightAboveWater = true;
            fresh.heightAboveWater         = Mathf.Lerp(pipe.HeightAboveWaterAt(leg), pipe.HeightAboveWaterAt(leg + 1), along);
        }
        if (a.overrideThickness || b.overrideThickness)
        {
            fresh.overrideThickness = true;
            fresh.thickness         = Mathf.Lerp(pipe.ThicknessAt(leg), pipe.ThicknessAt(leg + 1), along);
        }

        Undo.RecordObject(DesignData, "Add Pipe Node");
        foreach (var s in pipe.supports)
        {
            if (s.leg > leg) s.leg++;
            else if (s.leg == leg)
            {
                if (s.along < along) s.along /= along;
                else { s.leg++; s.along = (s.along - along) / (1f - along); }
            }
        }
        pipe.nodes.Insert(leg + 1, fresh);

        SelectPipe(pipeId, leg + 1, -1);
        MarkDirty();
        RebuildPipe(pipe);
        Repaint();
    }
}

#endif
