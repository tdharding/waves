using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// BlobStructures — natural features in the landscape: a rounded slab shaped like a hill seen side
/// on, with holes straight through it (see <see cref="BlobStructure"/>).
///
/// Placed like a NomKabarTree (Add ▾ > Blob Structures): standing on the landscape surface under
/// its centre, raised or sunk by its Vertical Offset, re-seated whenever the hills change. Sunk, the
/// ground hides its base and cuts its lowest holes into arches.
///
/// They wear the landscape's material, shaded by the Level Select Landscape Tuner, with the
/// landscape's rocky noise written into UV1 where they stand — the same as a NomKabarTree.
///
/// Every new one starts as a copy of the "Default BlobStructure" preset. Linked to a preset of
/// their own, they change with it.
/// </summary>
public partial class LevelDesigner
{
    private const string BlobStructuresParent = "BLOBSTRUCTURES";

    internal const string BlobStructurePresetFolder = "Assets/ScriptsData/DataScripts/BlobStructurePresets";
    private  const string DefaultBlobStructureName  = "Default BlobStructure";
    private  static string DefaultBlobStructurePath => $"{BlobStructurePresetFolder}/{DefaultBlobStructureName}.asset";

    private string  _selectedBlobStructureId;
    private bool    _isDraggingBlobStructure;
    private Vector2 _blobStructureDragOffset;

    private LevelSelectDesignerData.DesignerBlobStructure SelectedBlobStructure =>
        _data?.blobStructures?.Find(b => b.blobId == _selectedBlobStructureId);

    // ─────────────────────────────────────────────
    // THE DEFAULT
    // ─────────────────────────────────────────────

    /// <summary>
    /// The Default BlobStructure preset — what every new one starts as. Made from the code's own
    /// defaults the first time it is asked for with <paramref name="create"/>.
    /// </summary>
    internal static BlobStructurePreset DefaultBlobStructurePreset(bool create)
    {
        var preset = AssetDatabase.LoadAssetAtPath<BlobStructurePreset>(DefaultBlobStructurePath);
        if (preset != null || !create) return preset;

        LevelSelectRiverPresetLibrary.EnsureFolder(BlobStructurePresetFolder);
        preset = CreateInstance<BlobStructurePreset>();
        preset.CopyFrom(BlobStructure.CodeDefault());
        AssetDatabase.CreateAsset(preset, DefaultBlobStructurePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[LevelSelectDesigner] Made {DefaultBlobStructurePath} — every new BlobStructure starts as it.");
        return preset;
    }

    /// <summary>A fresh copy of the Default BlobStructure, made if it isn't there yet.</summary>
    internal static BlobStructure DefaultBlobStructure()
    {
        var preset = DefaultBlobStructurePreset(create: true);
        return preset != null ? preset.Build() : BlobStructure.CodeDefault();
    }

    // ─────────────────────────────────────────────
    // FIELDS — shared by the designer and the preset editor
    // ─────────────────────────────────────────────

    /// <summary>
    /// A blob's hill fields and its list of holes, each hole in a dropdown of its own.
    /// <paramref name="context"/> tells one blob's dropdowns from another's. Hands back an edited
    /// copy, so the caller writes it only inside its own change check.
    /// </summary>
    internal static BlobStructure DrawBlobStructureFields(BlobStructure blob, string context)
    {
        var edited = (blob ?? BlobStructure.CodeDefault()).Clone();
        EditorGUI.BeginChangeCheck();

        EditorGUILayout.LabelField("Hill", EditorStyles.miniBoldLabel);
        edited.structureHillHeight = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Structure Hill Height", "How tall the hill is, from its base to its top."),
            edited.structureHillHeight));
        edited.structureHillWidth = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Structure Hill Width", "How wide the hill is across its base."),
            edited.structureHillWidth));
        edited.structureHillSmoothness = EditorGUILayout.Slider(
            new GUIContent("Structure Hill Smoothness", "The shape of the hill's top. 0 is a pointed peak with " +
                                                        "straight sides, 0.5 a round dome, 1 a full dome with " +
                                                        "square shoulders."),
            edited.structureHillSmoothness, 0f, 1f);
        edited.stretchHorizontal = Mathf.Max(0.05f, EditorGUILayout.FloatField(
            new GUIContent("Stretch Horizontal", "The whole structure stretched across — hill, holes and spherical " +
                                                 "blobs together. 1 is as built; the Thickness is not changed."),
            edited.stretchHorizontal));
        edited.stretchVertical = Mathf.Max(0.05f, EditorGUILayout.FloatField(
            new GUIContent("Stretch Vertical", "The whole structure stretched upward — hill, holes and spherical " +
                                               "blobs together. 1 is as built; the Thickness is not changed."),
            edited.stretchVertical));
        edited.thickness = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "How thick the slab is, front to back. Every edge rounds off over half " +
                                        "of it, so a trunk narrower than this comes out round and thinner."),
            edited.thickness));
        edited.verticalOffset = EditorGUILayout.FloatField(
            new GUIContent("Vertical Offset", "How far it is raised off the landscape surface; below 0 it is sunk " +
                                              "into it. Sunk, the ground hides the base and cuts the lowest " +
                                              "holes into arches."),
            edited.verticalOffset);

        EditorGUILayout.LabelField("Holes", EditorStyles.miniBoldLabel);
        int remove = -1;
        for (int i = 0; i < edited.holes.Count; i++)
        {
            var    hole = edited.holes[i];
            string key  = $"{context}:{i}";
            bool   open = s_openBlobHoles.Contains(key);

            bool now;
            using (new EditorGUILayout.HorizontalScope())
            {
                // Opening a dropdown is not an edit, so it never counts as a change.
                bool changed = GUI.changed;
                now = EditorGUILayout.Foldout(open, $"Hole {i + 1}", true);
                GUI.changed = changed;
                if (GUILayout.Button(new GUIContent("×", "Remove this hole."), EditorStyles.miniButton,
                                     GUILayout.Width(22f)))
                    remove = i;
            }
            if (now != open)
            {
                if (now) s_openBlobHoles.Add(key); else s_openBlobHoles.Remove(key);
            }
            if (!now) continue;

            EditorGUI.indentLevel++;
            hole.offset = EditorGUILayout.Vector2Field(
                new GUIContent("Offset", "Where the hole's centre is on the face: X across from the structure's " +
                                         "centre, Y up from its base. Low enough to be under the ground, the " +
                                         "ground cuts it into an arch."),
                hole.offset);
            hole.size = Mathf.Max(0.005f, EditorGUILayout.FloatField(
                new GUIContent("Size", "How wide the hole is when it is round. A stretched hole keeps the same area."),
                hole.size));
            hole.stretch = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Stretch", "1 is round, 2 twice as wide as it is tall, 0.5 twice as tall as it " +
                                          "is wide."),
                hole.stretch));
            hole.rotation = EditorGUILayout.Slider(
                new GUIContent("Rotation", "How far the hole is turned round in the structure's face, in degrees."),
                hole.rotation, -90f, 90f);
            EditorGUI.indentLevel--;
        }

        if (remove >= 0)
        {
            edited.holes.RemoveAt(remove);
            GUI.changed = true;
        }

        if (GUILayout.Button(new GUIContent("Add Hole", "A round hole halfway up the middle of the face."),
                             EditorStyles.miniButton))
        {
            edited.holes.Add(new BlobHole { offset = new Vector2(0f, edited.structureHillHeight * 0.5f) });
            s_openBlobHoles.Add($"{context}:{edited.holes.Count - 1}");
            GUI.changed = true;
        }

        EditorGUILayout.LabelField("Spherical Blobs", EditorStyles.miniBoldLabel);
        edited.sphericalBlobs ??= new List<SphericalBlob>();
        int removeBall = -1;
        for (int i = 0; i < edited.sphericalBlobs.Count; i++)
        {
            var    ball = edited.sphericalBlobs[i];
            string key  = $"{context}:ball:{i}";
            bool   open = s_openBlobHoles.Contains(key);

            bool now;
            using (new EditorGUILayout.HorizontalScope())
            {
                // Opening a dropdown is not an edit, so it never counts as a change.
                bool changed = GUI.changed;
                now = EditorGUILayout.Foldout(open, $"Spherical Blob {i + 1}", true);
                GUI.changed = changed;
                if (GUILayout.Button(new GUIContent("×", "Remove this spherical blob."), EditorStyles.miniButton,
                                     GUILayout.Width(22f)))
                    removeBall = i;
            }
            if (now != open)
            {
                if (now) s_openBlobHoles.Add(key); else s_openBlobHoles.Remove(key);
            }
            if (!now) continue;

            EditorGUI.indentLevel++;
            ball.position = EditorGUILayout.Vector2Field(
                new GUIContent("Position", "Where the ball's centre is on the face: X across from the structure's " +
                                           "centre, Y up from its base. Past the hill's edge it bulges out of the " +
                                           "outline too."),
                ball.position);
            ball.radius = Mathf.Max(0.005f, EditorGUILayout.FloatField(
                new GUIContent("Radius", "The ball's radius. Under half the Thickness, it is hidden inside the slab."),
                ball.radius));
            ball.stretchHorizontal = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Stretch Horizontal", "Stretches the ball across: 2 is twice as wide as its Radius. " +
                                                     "Front to back it stays the Radius."),
                ball.stretchHorizontal));
            ball.stretchVertical = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Stretch Vertical", "Stretches the ball upward: 2 is twice as tall as its Radius. " +
                                                   "Front to back it stays the Radius."),
                ball.stretchVertical));
            EditorGUI.indentLevel--;
        }

        if (removeBall >= 0)
        {
            edited.sphericalBlobs.RemoveAt(removeBall);
            GUI.changed = true;
        }

        if (GUILayout.Button(new GUIContent("Add Spherical Blob", "A ball halfway up the middle of the face, " +
                                                                  "twice as deep as the slab is thick."),
                             EditorStyles.miniButton))
        {
            edited.sphericalBlobs.Add(new SphericalBlob
            {
                position = new Vector2(0f, edited.structureHillHeight * 0.5f),
                radius   = Mathf.Max(0.005f, edited.thickness),
            });
            s_openBlobHoles.Add($"{context}:ball:{edited.sphericalBlobs.Count - 1}");
            GUI.changed = true;
        }

        EditorGUILayout.LabelField("Undulation", EditorStyles.miniBoldLabel);
        edited.undulationAmount = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Undulation Amount", "A last pass making the whole surface lumpy: how far it is " +
                                                "pushed in or out, at most. 0 = smooth."),
            edited.undulationAmount));
        edited.undulationScale = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Undulation Scale", "How big each lump is, across. Small gives many little lumps, " +
                                               "large a few broad swells."),
            edited.undulationScale));

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    // Which hole dropdowns are open, by the blob they belong to and the hole's number.
    private static readonly HashSet<string> s_openBlobHoles = new();

    /// <summary>The same preset row as a lollipop's, for a BlobStructure.</summary>
    private bool DrawBlobStructurePresetRow(BlobStructurePreset current, BlobStructure blob,
                                            System.Action<BlobStructurePreset> setPreset,
                                            System.Action<BlobStructure> setBlob)
        => DrawTowerPresetRow(current, blob, setPreset, setBlob,
                              BlobStructurePresetFolder, "Blob Preset", "Blob Structure",
                              p => p.Build(), (p, b) => p.CopyFrom(b),
                              b => (b ?? BlobStructure.CodeDefault()).Clone());

    /// <summary>
    /// A placed blob's own settings: edited here when it has no preset. Linked to one, they live in
    /// that preset — its Edit is where they change, for every blob using it.
    /// </summary>
    private static BlobStructure DrawPlacedBlobStructureFields(BlobStructure blob, BlobStructurePreset preset,
                                                               string context)
    {
        if (preset == null) return DrawBlobStructureFields(blob, context);

        EditorGUILayout.LabelField($"Its settings come from {preset.name} — Edit changes them, for every blob using it.",
                                   EditorStyles.wordWrappedMiniLabel);
        return blob;
    }

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleBlobStructureMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteSelectedBlobStructure();
            e.Use();
            return;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.D && SelectedBlobStructure != null)
        {
            DuplicateSelectedBlobStructure();
            e.Use();
            return;
        }

        if (HandleBlobStructureDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // A click on one already there picks it up rather than stacking another on it.
        if (TryPickBlobStructure(e)) return;

        AddBlobStructure(e.mousePosition);
        e.Use();
    }

    /// <summary>Removes the selected blob, from the data and the scene. Shared with Select mode.</summary>
    private void DeleteSelectedBlobStructure()
    {
        var selected = SelectedBlobStructure;
        if (selected == null) return;

        Undo.RecordObject(_data, "Delete Blob Structure");
        _data.blobStructures.Remove(selected);
        _selectedBlobStructureId = null;
        _isDraggingBlobStructure = false;
        MarkDirty();
        RemoveBlobStructureObject(selected.blobId);
        Repaint();
    }

    /// <summary>Copies the selected blob, stood just beside it, and selects the copy. Shared with Select mode.</summary>
    private void DuplicateSelectedBlobStructure()
    {
        var selected = SelectedBlobStructure;
        if (selected == null) return;

        Undo.RecordObject(_data, "Duplicate Blob Structure");

        var dupe = selected.Clone();
        dupe.blobId      = System.Guid.NewGuid().ToString();
        dupe.positionXZ += new Vector2(0f, BlobStructureFootprint(selected));

        _data.blobStructures.Insert(_data.blobStructures.IndexOf(selected) + 1, dupe);
        _selectedBlobStructureId = dupe.blobId;
        _isDraggingBlobStructure = false;
        MarkDirty();
        RebuildBlobStructure(dupe);
        Repaint();
    }

    /// <summary>Selects the blob under the mouse and starts carrying it. Shared with Select mode.</summary>
    private bool TryPickBlobStructure(Event e)
    {
        if (!FindBlobStructureAtCanvas(e.mousePosition, out string hit)) return false;

        _selectedBlobStructureId = hit;
        var picked = SelectedBlobStructure;
        _blobStructureDragOffset = e.mousePosition -
                                   WorldToCanvas(new Vector3(picked.positionXZ.x, 0f, picked.positionXZ.y));
        _isDraggingBlobStructure = true;
        e.Use();
        Repaint();
        return true;
    }

    /// <summary>Moves the carried blob and lets it go. True when it took the event.</summary>
    private bool HandleBlobStructureDrag(Event e)
    {
        if (!_isDraggingBlobStructure) return false;

        if (e.type == EventType.MouseDrag)
        {
            var dragged = SelectedBlobStructure;
            if (dragged != null)
            {
                Undo.RecordObject(_data, "Move Blob Structure");
                dragged.positionXZ = CanvasToWorld2D(e.mousePosition - _blobStructureDragOffset);
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Rebuilt once on release, not on every step: the landscape noise it wears is read
            // where it now stands.
            _isDraggingBlobStructure = false;
            var moved = SelectedBlobStructure;
            if (moved != null) RebuildBlobStructure(moved);
            e.Use();
            return true;
        }

        return false;
    }

    private void AddBlobStructure(Vector2 canvas)
    {
        Undo.RecordObject(_data, "Add Blob Structure");

        // A GUID, not a count: the mesh asset is named off it, and the Generated folder is shared
        // by every world.
        string id = System.Guid.NewGuid().ToString();

        var blob = new LevelSelectDesignerData.DesignerBlobStructure
        {
            blobId     = id,
            positionXZ = CanvasToWorld2D(canvas),
            blob       = DefaultBlobStructure(),
        };
        _data.blobStructures.Add(blob);

        _selectedBlobStructureId = id;
        MarkDirty();
        RebuildBlobStructure(blob);
        Repaint();
    }

    // Picked anywhere along the slab as it is drawn from above, not only near its centre.
    private bool FindBlobStructureAtCanvas(Vector2 canvas, out string blobId)
    {
        blobId = BlobStructuresAtCanvas(canvas).FirstOrDefault();
        return blobId != null;
    }

    /// <summary>Every blob structure under the cursor, nearest first — the first is <see cref="FindBlobStructureAtCanvas"/>'s.</summary>
    private List<string> BlobStructuresAtCanvas(Vector2 canvas)
    {
        var hits = new List<(float, string)>();
        if (_data?.blobStructures == null) return NearestFirst(hits);

        foreach (var blob in _data.blobStructures)
        {
            if (blob == null) continue;

            BlobStructureCanvasEnds(blob, out Vector2 a, out Vector2 b, out float width);
            float reach = Mathf.Max(8f, width * 0.5f + 4f);
            float d     = HandleUtility.DistancePointLine(canvas, a, b);
            if (d <= reach) hits.Add((d, blob.blobId));
        }
        return NearestFirst(hits);
    }

    /// <summary>How far the blob reaches out from its centre, seen from above, in world units.</summary>
    private static float BlobStructureFootprint(LevelSelectDesignerData.DesignerBlobStructure blob)
        => Mathf.Max(0.01f, PlacedBlobStructure(blob.blob, blob.scale).FootprintRadius);

    // The blob as it is built at a placement's scale.
    private static BlobStructure PlacedBlobStructure(BlobStructure blob, float scale)
        => (blob ?? BlobStructure.CodeDefault()).Scaled(scale);

    // The slab seen from above: a bar across its width, turned, as wide as it is thick.
    private void BlobStructureCanvasEnds(LevelSelectDesignerData.DesignerBlobStructure blob,
                                         out Vector2 a, out Vector2 b, out float width)
    {
        var placed = PlacedBlobStructure(blob.blob, blob.scale);
        var centre = new Vector3(blob.positionXZ.x, 0f, blob.positionXZ.y);
        var across = Quaternion.Euler(0f, blob.turn, 0f) * Vector3.right *
                     (placed.structureHillWidth * 0.5f * placed.Stretch.x);

        a     = WorldToCanvas(centre - across);
        b     = WorldToCanvas(centre + across);
        width = Mathf.Max(3f, placed.thickness * PerchCanvasScale);
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    /// <summary>Every blob, seen from above: a rounded grey bar across its width — the selected one lighter.</summary>
    private void DrawBlobStructures()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.blobStructures == null) return;

        foreach (var blob in _data.blobStructures)
        {
            if (blob == null) continue;
            bool selected = blob.blobId == _selectedBlobStructureId || IsPicked(BlobKindName, blob.blobId);

            BlobStructureCanvasEnds(blob, out Vector2 a, out Vector2 b, out float width);
            Handles.color = Faded(selected ? new Color(0.82f, 0.82f, 0.82f, 1f) : new Color(0.55f, 0.55f, 0.55f, 1f));
            Handles.DrawAAPolyLine(width, new Vector3(a.x, a.y, 0f), new Vector3(b.x, b.y, 0f));
            Handles.DrawSolidDisc(a, Vector3.forward, width * 0.5f);
            Handles.DrawSolidDisc(b, Vector3.forward, width * 0.5f);

            // Its centre, where it is carried from.
            Handles.color = Faded(selected ? new Color(0.3f, 0.3f, 0.3f, 1f) : new Color(0.12f, 0.12f, 0.12f, 1f));
            Handles.DrawSolidDisc((a + b) * 0.5f, Vector3.forward, Mathf.Max(2f, width * 0.3f));
        }
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private Vector2 _blobStructureListScroll;

    /// <summary>The blobs, listed with the selected one opened up. Shown in Blob Structures mode.</summary>
    private void DrawBlobStructurePanel()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Blob Structures", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Click the canvas to drop one. Each stands on the landscape surface under it, " +
                                   "raised or sunk by its Vertical Offset, and follows the hills as they are " +
                                   "edited. They wear the landscape's material — their look is the Level Select " +
                                   "Landscape Tuner's.",
                                   EditorStyles.wordWrappedMiniLabel);

        // The blob every new one starts as.
        using (new EditorGUILayout.HorizontalScope())
        {
            var preset = DefaultBlobStructurePreset(create: false);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField(new GUIContent("Default", "What every new blob starts as."),
                                            preset, typeof(BlobStructurePreset), false, GUILayout.MinWidth(60f));
            if (GUILayout.Button(new GUIContent("Edit", "Open the Default BlobStructure in its own window. Blobs " +
                                                        "already placed keep their own settings."),
                                 EditorStyles.miniButton, GUILayout.Width(38f)))
            {
                // Made outside this GUI pass, so the asset write never lands inside the layout.
                EditorApplication.delayCall += () => PresetEditing.Open(DefaultBlobStructurePreset(create: true));
            }
        }

        EditorGUILayout.Space(4);

        if (_data.blobStructures.Count == 0)
        {
            EditorGUILayout.LabelField("None yet.", EditorStyles.miniLabel);
            return;
        }

        _blobStructureListScroll = EditorGUILayout.BeginScrollView(_blobStructureListScroll, GUILayout.MaxHeight(520f));

        LevelSelectDesignerData.DesignerBlobStructure toDelete = null;

        foreach (var blob in _data.blobStructures)
        {
            if (blob == null) continue;

            bool   open  = blob.blobId == _selectedBlobStructureId;
            string label = BlobStructureLabel(blob);

            using (var row = BeginPanelRow())
            {
                if (row.FillButton(open ? $"▾ {label}" : $"▸ {label}", EditorStyles.miniButton, reserve: 26))
                {
                    _selectedBlobStructureId = open ? null : blob.blobId;
                    Repaint();
                }
                if (row.Button("×", EditorStyles.miniButton, width: 22))
                    toDelete = blob;
            }

            if (!open) continue;

            EditorGUI.indentLevel++;
            DrawBlobStructureItemFields(blob);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndScrollView();

        if (toDelete != null)
        {
            Undo.RecordObject(_data, "Delete Blob Structure");
            _data.blobStructures.Remove(toDelete);
            if (_selectedBlobStructureId == toDelete.blobId) _selectedBlobStructureId = null;
            MarkDirty();
            RemoveBlobStructureObject(toDelete.blobId);
            Repaint();
        }

        EditorGUILayout.Space(2);
        if (GUILayout.Button("Rebuild Blob Structures", EditorStyles.miniButton))
            RebuildBlobStructures();
    }

    /// <summary>"Blob 2 — Default BlobStructure": its place in the list and the preset it wears.</summary>
    private string BlobStructureLabel(LevelSelectDesignerData.DesignerBlobStructure blob) =>
        $"Blob {_data.blobStructures.IndexOf(blob) + 1} — " +
        $"{(blob.blobPreset != null ? blob.blobPreset.name : "own settings")}";

    /// <summary>One blob's own fields — where, its turn and scale, its preset, and the blob itself.</summary>
    private void DrawBlobStructureItemFields(LevelSelectDesignerData.DesignerBlobStructure blob)
    {
        if (blob.blob == null)
        {
            Undo.RecordObject(_data, "Fill Blob Structure");
            blob.blob = DefaultBlobStructure();
            MarkDirty();
        }

        EditorGUI.BeginChangeCheck();

        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where it stands on the map, in world X and Z."), blob.positionXZ);
        float turn = EditorGUILayout.Slider(
            new GUIContent("Turn", "How far the whole structure is turned about its centre, in degrees."),
            blob.turn, 0f, 360f);
        float scale = DrawLollipopScaleField(blob.scale);

        DrawBlobStructurePresetRow(blob.blobPreset, blob.blob,
                                   p => blob.blobPreset = p, b => blob.blob = b);
        var built = DrawPlacedBlobStructureFields(blob.blob, blob.blobPreset, "Blob:" + blob.blobId);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Blob Structure");
            blob.positionXZ = at;
            blob.turn       = turn;
            blob.scale      = scale;
            blob.blob       = built;
            MarkDirty();
            RebuildAfterEdit(blob, () => RebuildBlobStructure(blob));
        }

        if (FogRepelToggle(ref blob.fogRepel)) RebuildBlobStructure(blob);
    }

    /// <summary>The blob picked in Select mode, shown on its own. Blob Structures mode lists them all instead.</summary>
    private void DrawSelectedBlobStructureProps()
    {
        if (_mode == DesignerMode.BlobStructure) return;

        var blob = SelectedBlobStructure;
        if (blob == null) return;

        EditorGUILayout.Space(4);
        SelectionHeading(BlobStructureLabel(blob));
        DrawBlobStructureItemFields(blob);
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    private static string BlobStructureObjectName(string blobId) => $"BlobStructure_{SanitiseAssetName(blobId)}";

    private GameObject FindBlobStructureObject(string blobId)
    {
        var parent = GameObject.Find(BlobStructuresParent);
        if (parent == null) return null;
        var child = parent.transform.Find(BlobStructureObjectName(blobId));
        return child != null ? child.gameObject : null;
    }

    private void RemoveBlobStructureObject(string blobId)
    {
        var go = FindBlobStructureObject(blobId);
        if (go != null) Undo.DestroyObjectImmediate(go);
    }

    /// <summary>
    /// Builds every blob afresh. Anything under the BLOBSTRUCTURES parent that no longer has a blob
    /// in the data is cleared, so one deleted in the panel leaves the scene too.
    /// </summary>
    private void RebuildBlobStructures()
    {
        if (HeldByGenerateLock("RebuildBlobStructures")) return;
        var parent = FindOrCreateParent(BlobStructuresParent);

        var wanted = new HashSet<string>(
            _data.blobStructures.Where(b => b != null).Select(b => BlobStructureObjectName(b.blobId)));

        for (int i = parent.transform.childCount - 1; i >= 0; i--)
        {
            var child = parent.transform.GetChild(i).gameObject;
            if (!wanted.Contains(child.name)) Undo.DestroyObjectImmediate(child);
        }

        foreach (var blob in _data.blobStructures)
            if (blob != null) BuildBlobStructure(blob, parent);

        AssetDatabase.SaveAssets();
    }

    /// <summary>Rebuilds one blob — its mesh and its place.</summary>
    private void RebuildBlobStructure(LevelSelectDesignerData.DesignerBlobStructure blob)
    {
        if (HeldByGenerateLock("RebuildBlobStructure", blob?.blobId)) return;
        if (blob == null) return;
        BuildBlobStructure(blob, FindOrCreateParent(BlobStructuresParent));
        AssetDatabase.SaveAssets();
    }

    private void BuildBlobStructure(LevelSelectDesignerData.DesignerBlobStructure blob, GameObject parent)
    {
        string name = BlobStructureObjectName(blob.blobId);

        var go = FindBlobStructureObject(blob.blobId);
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Blob Structure");
            go.transform.SetParent(parent.transform, false);
        }

        // Placed first: the landscape noise is read where it stands.
        PlaceBlobStructureObject(blob, go);

        var built = PlacedBlobStructure(blob.blob, blob.scale).Build();
        ApplyLandscapeNoise(built, go.transform.localToWorldMatrix);
        var mesh = SaveGeneratedMesh(name, built, blob.blobPreset);
        if (mesh == null) return;

        SetTurretPiece(go, mesh, BlobStructureMaterial());
        ApplyFogRepel(go, blob.fogRepel);
    }

    /// <summary>
    /// Stands the blob where it belongs — its base on the landscape under its centre, moved up or
    /// down by its Vertical Offset, turned.
    /// </summary>
    private void PlaceBlobStructureObject(LevelSelectDesignerData.DesignerBlobStructure blob, GameObject go = null,
                                          bool recordUndo = true)
    {
        if (go == null) go = FindBlobStructureObject(blob.blobId);
        if (go == null) return;

        float offset = PlacedBlobStructure(blob.blob, blob.scale).verticalOffset;

        if (recordUndo) Undo.RecordObject(go.transform, "Place Blob Structure");
        go.transform.localPosition = new Vector3(blob.positionXZ.x, LandscapeGroundY(blob.positionXZ) + offset,
                                                 blob.positionXZ.y);
        go.transform.localRotation = Quaternion.Euler(0f, blob.turn, 0f);
        go.transform.localScale    = Vector3.one;
    }

    /// <summary>
    /// Re-seats every blob on the landscape as it now stands — called wherever the spikes are, so a
    /// blob rides the hill it stands on. Only moved, never rebuilt; no undo record, since it
    /// follows the hill edit that gets undone.
    /// </summary>
    private void PlaceAllBlobStructures()
    {
        if (_data?.blobStructures == null || _data.blobStructures.Count == 0) return;
        if (GameObject.Find(BlobStructuresParent) == null) return;

        foreach (var blob in _data.blobStructures)
            if (blob != null) PlaceBlobStructureObject(blob, recordUndo: false);
    }

    /// <summary>The landscape's material, or the Run Material (with a warning) when there is none.</summary>
    private Material BlobStructureMaterial()
    {
        var landscape = LandscapeMaterial();
        if (landscape != null) return landscape;

        Debug.LogWarning("[LevelSelectDesigner] BlobStructure: no landscape material found (LandscapeTool's, " +
                         "or 'LevelSelectLandscape'), so it wears the Run Material.");
        return _data.riverMaterial;
    }

    /// <summary>
    /// Every placed blob wearing <paramref name="preset"/>, in any open designer: its scene object
    /// and its placement scale. Where the preset editor draws its hole handles.
    /// </summary>
    internal static List<(Transform frame, float scale)> PlacedBlobStructuresUsing(BlobStructurePreset preset)
    {
        var placed = new List<(Transform, float)>();
        if (preset == null) return placed;

        foreach (var designer in Resources.FindObjectsOfTypeAll<LevelDesigner>())
        {
            if (designer._data?.blobStructures == null) continue;
            foreach (var blob in designer._data.blobStructures)
            {
                if (blob == null || blob.blobPreset != preset) continue;
                var go = designer.FindBlobStructureObject(blob.blobId);
                if (go != null) placed.Add((go.transform, blob.scale > 0f ? blob.scale : 1f));
            }
        }
        return placed;
    }

    /// <summary>A BlobStructure preset was just edited: every blob using it takes its settings again.</summary>
    private void TakeBlobStructurePreset(BlobStructurePreset preset,
                                         Dictionary<object, System.Action> rebuilds)
    {
        if (preset == null || _data?.blobStructures == null) return;

        foreach (var blob in _data.blobStructures)
        {
            if (blob == null || blob.blobPreset != preset) continue;
            var b = blob;
            b.blob = preset.Build();
            rebuilds[b] = () => RebuildBlobStructure(b);
        }
    }
}

#endif
