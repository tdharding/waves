using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Fog zones — square fog sheets at their own heights, each shown only while the boat is inside
/// its own authored bounds. Used when the Fog section's Plane Mode is Zones; Single (the default)
/// keeps the one landscape-wide sheet exactly as it was.
///
/// Every sheet shows the SAME fog. FogFieldManager paints one field and the sheet material looks
/// it up by world X and Z, so a zone adds one flat mesh, not another simulation. What a zone owns
/// is where its sheet is, how high, how soft its edge is, and the box that switches it — see
/// <see cref="FogZone"/> for the runtime side.
///
/// On the canvas a zone is two squares: the sheet (a fill) and its bounds (a line); in the Scene
/// view, while in Fog Zones mode, the sheet's mesh as a wireframe and the bounds' box. Click inside a sheet to carry the whole zone, sheet and bounds together; click inside
/// bounds but outside the sheet to carry only the bounds.
/// </summary>
public partial class LevelDesigner
{
    private const string FogZonesParent = "FOG_ZONES";

    private string  _selectedFogZoneId;
    private bool    _isDraggingFogZone;
    private bool    _fogZoneDragBoundsOnly;
    private Vector2 _fogZoneDragOffset;       // world XZ, from the mouse to what is being carried
    private Vector2 _fogZoneListScroll;

    private LevelSelectDesignerData.DesignerFogZone SelectedFogZone =>
        _data?.fogZones?.Find(z => z.zoneId == _selectedFogZoneId);

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleFogZoneMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteFogZone(SelectedFogZone);
            e.Use();
            return;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.D && SelectedFogZone != null)
        {
            DuplicateSelectedFogZone();
            e.Use();
            return;
        }

        if (HandleFogZoneDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        if (TryPickFogZone(e)) return;

        AddFogZone(CanvasToWorld2D(e.mousePosition));
        e.Use();
    }

    /// <summary>
    /// Picks the zone under the mouse and starts carrying it: a handle under the mouse carries
    /// its whole zone, ahead of anything else; then the smallest sheet containing the point
    /// carries the whole zone; failing that, the smallest bounds carries only the bounds.
    /// </summary>
    private bool TryPickFogZone(Event e)
    {
        if (_data?.fogZones == null) return false;

        Vector2 p = CanvasToWorld2D(e.mousePosition);

        var handleHit = _data.fogZones
            .Where(z => z != null && Vector2.Distance(FogZoneHandleCanvas(z), e.mousePosition) <=
                                     FogZoneHandleRadius(z) + 2f)
            .OrderBy(z => Vector2.Distance(FogZoneHandleCanvas(z), e.mousePosition))
            .FirstOrDefault();

        var sheetHit = handleHit ?? _data.fogZones
            .Where(z => z != null && SheetContains(z, p))
            .OrderBy(z => z.size)
            .FirstOrDefault();

        var boundsHit = sheetHit != null ? null : _data.fogZones
            .Where(z => z != null && SquareContains(z.boundsCentreXZ, z.boundsSizeXZ, p))
            .OrderBy(z => z.boundsSizeXZ.x * z.boundsSizeXZ.y)
            .FirstOrDefault();

        var hit = sheetHit ?? boundsHit;
        if (hit == null) return false;

        _selectedFogZoneId     = hit.zoneId;
        _fogZoneDragBoundsOnly = sheetHit == null;
        _fogZoneDragOffset     = (_fogZoneDragBoundsOnly ? hit.boundsCentreXZ : hit.centreXZ) - p;
        _isDraggingFogZone     = true;
        e.Use();
        Repaint();
        SceneView.RepaintAll();
        return true;
    }

    private static bool SheetContains(LevelSelectDesignerData.DesignerFogZone zone, Vector2 p) =>
        zone.shape == FogZoneShape.Circle
            ? Vector2.Distance(zone.centreXZ, p) <= zone.size * 0.5f
            : SquareContains(zone.centreXZ, new Vector2(zone.size, zone.size), p, zone.rotation);

    private static bool SquareContains(Vector2 centre, Vector2 size, Vector2 p, float rotation = 0f)
    {
        // Into the square's own unturned frame.
        Vector3 o = Quaternion.Euler(0f, -rotation, 0f) * new Vector3(p.x - centre.x, 0f, p.y - centre.y);
        return Mathf.Abs(o.x) <= size.x * 0.5f && Mathf.Abs(o.z) <= size.y * 0.5f;
    }

    /// <summary>Moves the carried zone (or its bounds) and lets it go. True when it took the event.</summary>
    private bool HandleFogZoneDrag(Event e)
    {
        if (!_isDraggingFogZone) return false;

        if (e.type == EventType.MouseDrag)
        {
            var zone = SelectedFogZone;
            if (zone != null)
            {
                Undo.RecordObject(_data, "Move Fog Zone");
                Vector2 to = CanvasToWorld2D(e.mousePosition) + _fogZoneDragOffset;
                if (_fogZoneDragBoundsOnly)
                {
                    zone.boundsCentreXZ = to;
                }
                else
                {
                    // The bounds keep where they sit relative to the sheet.
                    zone.boundsCentreXZ += to - zone.centreXZ;
                    zone.centreXZ        = to;
                }
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Built once on release rather than on every step of the drag.
            _isDraggingFogZone = false;
            var moved = SelectedFogZone;
            if (moved != null) RebuildFogZone(moved);
            e.Use();
            return true;
        }

        return false;
    }

    private void AddFogZone(Vector2 at)
    {
        Undo.RecordObject(_data, "Add Fog Zone");

        var zone = new LevelSelectDesignerData.DesignerFogZone
        {
            zoneId         = System.Guid.NewGuid().ToString(),
            centreXZ       = at,
            height         = _data.fogHeightOffset,
            boundsCentreXZ = at,
            blobCount      = _data.fogMap != null ? _data.fogMap.blobCount : 0,
        };
        zone.boundsSizeXZ = new Vector2(zone.size, zone.size);
        _data.fogZones.Add(zone);

        _selectedFogZoneId = zone.zoneId;
        MarkDirty();
        RebuildFogZone(zone);
        Repaint();
    }

    /// <summary>Copies the selected zone, sheet and bounds, set one sheet-width beside it, and selects the copy.</summary>
    private void DuplicateSelectedFogZone()
    {
        var selected = SelectedFogZone;
        if (selected == null) return;

        Undo.RecordObject(_data, "Duplicate Fog Zone");

        var     dupe  = selected.Clone();
        Vector2 shift = new Vector2(selected.size, 0f);
        dupe.zoneId          = System.Guid.NewGuid().ToString();
        dupe.centreXZ       += shift;
        dupe.boundsCentreXZ += shift;

        _data.fogZones.Insert(_data.fogZones.IndexOf(selected) + 1, dupe);
        _selectedFogZoneId = dupe.zoneId;
        _isDraggingFogZone = false;
        MarkDirty();
        RebuildFogZone(dupe);
        Repaint();
        SceneView.RepaintAll();
    }

    private void DeleteFogZone(LevelSelectDesignerData.DesignerFogZone zone)
    {
        if (zone == null) return;

        Undo.RecordObject(_data, "Delete Fog Zone");
        _data.fogZones.Remove(zone);
        if (_selectedFogZoneId == zone.zoneId) _selectedFogZoneId = null;
        _isDraggingFogZone = false;
        MarkDirty();

        var go = FindFogZoneObject(zone.zoneId);
        if (go != null) Undo.DestroyObjectImmediate(go);
        Repaint();
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    /// <summary>
    /// Each zone's sheet as a fill and its trigger bounds as a line, the selected zone in its
    /// own colours; both styled in Level Select Settings > Fog Zones. Drawn only in Fog Zones mode.
    /// </summary>
    private void DrawFogZones()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_mode != DesignerMode.FogZone) return;

        // The structures' repel circles go over the sheets, so the zones don't wash them out.
        if (_data?.fogZones == null || _data.fogZones.Count == 0)
        {
            DrawStructureFogRepelCircles();
            return;
        }

        // Gizmo Visibility > Fog Zones' slider sets the handles; the sheets and bounds keep their old
        // faintness under it (fill 0.2, selected 0.35; bounds 0.5, selected 0.9). Taken here rather
        // than as a layer, so the structures' repel circles drawn among them keep only their own.
        float opacity = LevelSelectDesignerSettings.FogZonesOpacity;

        foreach (var zone in _data.fogZones)
        {
            if (zone == null) continue;
            bool selected = zone.zoneId == _selectedFogZoneId;

            Color fill = selected ? Faded(LevelSelectDesignerSettings.FogZoneSelFillColour, opacity * 0.35f)
                                  : Faded(LevelSelectDesignerSettings.FogZoneFillColour,    opacity * 0.2f);
            if (zone.shape == FogZoneShape.Circle)
            {
                Handles.color = fill;
                Handles.DrawSolidDisc(FogZoneHandleCanvas(zone), Vector3.forward, zone.size * 0.5f * _zoom);
            }
            else
            {
                Handles.DrawSolidRectangleWithOutline(
                    CanvasSquareCorners(zone.centreXZ, new Vector2(zone.size, zone.size), zone.rotation),
                    fill, Color.clear);
            }

            var trigger = CanvasSquareCorners(zone.boundsCentreXZ, zone.boundsSizeXZ);
            Handles.color = selected ? Faded(LevelSelectDesignerSettings.FogTriggerSelColour, opacity * 0.9f)
                                     : Faded(LevelSelectDesignerSettings.FogTriggerColour,    opacity * 0.5f);
            Handles.DrawAAPolyLine(LevelSelectDesignerSettings.FogTriggerWidth,
                                   trigger[0], trigger[1], trigger[2], trigger[3], trigger[0]);
            Handles.color = Color.white;
        }

        DrawStructureFogRepelCircles();

        // Handles last, over every sheet and bounds, so an overlapped zone can still be grabbed.
        var prevGui = GUI.color;
        GUI.color = new Color(prevGui.r, prevGui.g, prevGui.b, prevGui.a * opacity);   // the labels too
        foreach (var zone in _data.fogZones)
        {
            if (zone == null) continue;
            bool    selected = zone.zoneId == _selectedFogZoneId;
            Vector2 at       = FogZoneHandleCanvas(zone);
            float   radius   = FogZoneHandleRadius(zone);

            Handles.color = Faded(selected ? LevelSelectDesignerSettings.FogZoneHandleSelColour
                                           : LevelSelectDesignerSettings.FogZoneHandleColour, opacity);
            Handles.DrawSolidDisc(at, Vector3.forward, radius);
            Handles.color = Color.white;

            Handles.Label(at + new Vector2(radius + 3f, -7f), FogZoneLabel(zone), EditorStyles.miniLabel);
        }
        GUI.color = prevGui;
    }

    // The handle sits on the sheet's centre, a fixed size on screen whatever the zoom.
    private Vector2 FogZoneHandleCanvas(LevelSelectDesignerData.DesignerFogZone zone) =>
        WorldToCanvas(new Vector3(zone.centreXZ.x, 0f, zone.centreXZ.y));

    private float FogZoneHandleRadius(LevelSelectDesignerData.DesignerFogZone zone) =>
        zone.zoneId == _selectedFogZoneId ? LevelSelectDesignerSettings.FogZoneHandleSelSize
                                          : LevelSelectDesignerSettings.FogZoneHandleSize;

    private Vector3[] CanvasSquareCorners(Vector2 centre, Vector2 size, float rotation = 0f)
    {
        Vector2 h    = size * 0.5f;
        var     turn = Quaternion.Euler(0f, rotation, 0f);
        var     c    = new Vector3(centre.x, 0f, centre.y);
        return new Vector3[]
        {
            WorldToCanvas(c + turn * new Vector3(-h.x, 0f, -h.y)),
            WorldToCanvas(c + turn * new Vector3(-h.x, 0f,  h.y)),
            WorldToCanvas(c + turn * new Vector3( h.x, 0f,  h.y)),
            WorldToCanvas(c + turn * new Vector3( h.x, 0f, -h.y)),
        };
    }

    // ─────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────

    // Each sheet mesh's edges as index pairs, worked out once per mesh rather than every repaint;
    // the triangle count tells a re-baked mesh from the one the edges came from.
    private readonly System.Collections.Generic.Dictionary<Mesh, (int tris, int[] edges)> _fogSheetEdges =
        new System.Collections.Generic.Dictionary<Mesh, (int, int[])>();

    private void FogZoneSceneEnable()  => SceneView.duringSceneGui += DrawFogZonesInScene;
    private void FogZoneSceneDisable() => SceneView.duringSceneGui -= DrawFogZonesInScene;

    /// <summary>
    /// While in Fog Zones mode, every zone's sheet mesh as a wireframe in the Scene view, the
    /// selected zone's in its own colour and with its trigger box as lines. Styled in Level Select
    /// Settings > Fog Zones.
    /// </summary>
    private void DrawFogZonesInScene(SceneView view)
    {
        if (_mode != DesignerMode.FogZone || _data?.fogZones == null) return;

        DrawFogZoneHeightHandle();

        if (Event.current.type != EventType.Repaint) return;

        var prevMatrix = Handles.matrix;
        var prevColour = Handles.color;

        foreach (var zone in _data.fogZones)
        {
            if (zone == null) continue;
            var root = FindFogZoneObject(zone.zoneId);
            if (root == null) continue;
            bool selected = zone.zoneId == _selectedFogZoneId;

            var sheet = root.transform.Find("Sheet");
            var filter = sheet != null ? sheet.GetComponent<MeshFilter>() : null;
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh != null)
            {
                Handles.matrix = sheet.localToWorldMatrix;
                var verts = mesh.vertices;
                var edges = FogSheetEdges(mesh);
                DrawSeenAndHidden(selected ? LevelSelectDesignerSettings.FogSceneMeshSelColour
                                           : LevelSelectDesignerSettings.FogSceneMeshColour,
                                  () => Handles.DrawLines(verts, edges));
            }

            // The bounds' box only for the selected zone.
            var box = selected ? root.GetComponent<BoxCollider>() : null;
            if (box != null)
            {
                Handles.matrix = root.transform.localToWorldMatrix;
                // The canvas colour carries no alpha now; the Scene view keeps its old 0.9.
                Color boxColour = LevelSelectDesignerSettings.FogTriggerSelColour;
                boxColour.a = 0.9f;
                DrawSeenAndHidden(boxColour,
                                  () => DrawWireBox(box.center, box.size, LevelSelectDesignerSettings.FogTriggerWidth));
            }
        }

        Handles.matrix = prevMatrix;
        Handles.color  = prevColour;
    }

    // How strongly lines behind scene geometry still show, as a share of their colour's alpha.
    private const float FogHiddenLineAlpha = 0.25f;

    /// <summary>
    /// Draws lines twice: in full where nothing is in front of them, then faded where scene
    /// geometry is, so they still read on top but show where they pass into or behind things.
    /// </summary>
    private static void DrawSeenAndHidden(Color colour, System.Action draw)
    {
        var prevZTest = Handles.zTest;

        Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
        Handles.color = colour;
        draw();

        Handles.zTest = UnityEngine.Rendering.CompareFunction.Greater;
        Handles.color = new Color(colour.r, colour.g, colour.b, colour.a * FogHiddenLineAlpha);
        draw();

        Handles.zTest = prevZTest;
    }

    /// <summary>
    /// An up/down arrow at the selected zone's sheet centre. Dragging it sets the zone's Height
    /// (the same value as the panel field) and rebuilds the zone like that field does.
    /// </summary>
    private void DrawFogZoneHeightHandle()
    {
        var zone = _data.fogZones.Find(z => z != null && z.zoneId == _selectedFogZoneId);
        if (zone == null) return;

        float   surfaceY = _data.LandscapeCentre.y;
        Vector3 at       = new Vector3(zone.centreXZ.x, surfaceY + zone.height, zone.centreXZ.y);

        var prevMatrix = Handles.matrix;
        var prevColour = Handles.color;
        Handles.matrix = Matrix4x4.identity;
        Handles.color  = LevelSelectDesignerSettings.FogSceneMeshSelColour;

        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.Slider(at, Vector3.up, HandleUtility.GetHandleSize(at),
                                       Handles.ArrowHandleCap, 0f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Fog Zone Height");
            zone.height = moved.y - surfaceY;
            MarkDirty();
            RebuildAfterEdit(zone, () => RebuildFogZone(zone));
            Repaint();
        }

        Handles.matrix = prevMatrix;
        Handles.color  = prevColour;
    }

    private int[] FogSheetEdges(Mesh mesh)
    {
        int[] tris = mesh.triangles;
        if (_fogSheetEdges.TryGetValue(mesh, out var held) && held.tris == tris.Length) return held.edges;

        // Each shared edge once, however many triangles it borders.
        var seen  = new System.Collections.Generic.HashSet<long>();
        var edges = new System.Collections.Generic.List<int>(tris.Length * 2);
        for (int t = 0; t < tris.Length; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = tris[t + k], b = tris[t + (k + 1) % 3];
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (!seen.Add(key)) continue;
                edges.Add(a);
                edges.Add(b);
            }

        var result = edges.ToArray();
        _fogSheetEdges[mesh] = (tris.Length, result);
        return result;
    }

    private static void DrawWireBox(Vector3 centre, Vector3 size, float thickness)
    {
        Vector3 h = size * 0.5f;
        Vector3 C(float x, float y, float z) => centre + new Vector3(h.x * x, h.y * y, h.z * z);
        Vector3[] lo = { C(-1, -1, -1), C(-1, -1, 1), C(1, -1, 1), C(1, -1, -1) };
        Vector3[] hi = { C(-1,  1, -1), C(-1,  1, 1), C(1,  1, 1), C(1,  1, -1) };
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            Handles.DrawLine(lo[i], lo[j], thickness);
            Handles.DrawLine(hi[i], hi[j], thickness);
            Handles.DrawLine(lo[i], hi[i], thickness);
        }
    }

    private string FogZoneLabel(LevelSelectDesignerData.DesignerFogZone zone) =>
        $"Fog Zone {_data.fogZones.IndexOf(zone) + 1}";

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The fog zones, listed with the selected one opened up. Shown in Fog Zones mode.</summary>
    private void DrawFogZonePanel()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Fog Zones", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Click the canvas to drop one. The filled shape is the fog " +
                                   "sheet, the outlined square its bounds — the boat inside the bounds " +
                                   "shows the sheet. Drag a sheet's centre handle (or the sheet) to " +
                                   "carry the whole zone, drag bounds outside the sheet to move only " +
                                   "the bounds. D duplicates the selected zone. Every sheet " +
                                   "shows the same fog; the Fog Map and Fade Time are in Setup > Fog.",
                                   EditorStyles.wordWrappedMiniLabel);

        if (_data.fogPlaneMode != FogPlaneMode.Zones)
            EditorGUILayout.HelpBox(
                "This world's Fog Plane Mode is Single, so zones are not built into the scene. " +
                "Set it to Zones in Setup > Fog to use them.", MessageType.Info);

        EditorGUILayout.Space(4);

        if (_data.fogZones.Count == 0)
        {
            EditorGUILayout.LabelField("None yet.", EditorStyles.miniLabel);
            return;
        }

        _fogZoneListScroll = EditorGUILayout.BeginScrollView(_fogZoneListScroll, GUILayout.MaxHeight(360f));

        LevelSelectDesignerData.DesignerFogZone toDelete = null;

        foreach (var zone in _data.fogZones)
        {
            if (zone == null) continue;

            bool open = zone.zoneId == _selectedFogZoneId;

            using (var row = BeginPanelRow())
            {
                string label = FogZoneLabel(zone);
                if (row.FillButton(open ? $"▾ {label}" : $"▸ {label}", EditorStyles.miniButton, reserve: 26))
                {
                    _selectedFogZoneId = open ? null : zone.zoneId;
                    Repaint();
                    SceneView.RepaintAll();
                }
                if (row.Button("×", EditorStyles.miniButton, width: 22))
                    toDelete = zone;
            }

            if (!open) continue;

            EditorGUI.indentLevel++;
            DrawFogZoneFields(zone);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndScrollView();

        if (toDelete != null) DeleteFogZone(toDelete);

        EditorGUILayout.Space(2);
        if (GUILayout.Button("Rebuild Fog Zones", EditorStyles.miniButton))
            RebuildFogZones();
    }

    private void DrawFogZoneFields(LevelSelectDesignerData.DesignerFogZone zone)
    {
        EditorGUILayout.LabelField("Sheet", EditorStyles.miniBoldLabel);

        // A dropdown, so it rebuilds at once rather than after the Rebuild Delay.
        EditorGUI.BeginChangeCheck();
        var shape = (FogZoneShape)EditorGUILayout.EnumPopup(
            new GUIContent("Shape", "The fog sheet's outline: a circle or a square."), zone.shape);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Fog Zone Shape");
            zone.shape = shape;
            MarkDirty();
            RebuildFogZone(zone);
            Repaint();
            SceneView.RepaintAll();
        }

        bool round = zone.shape == FogZoneShape.Circle;

        EditorGUI.BeginChangeCheck();

        Vector2 centre = EditorGUILayout.Vector2Field(
            new GUIContent("Centre", "Centre of the fog sheet on the map, world X and Z."), zone.centreXZ);
        float size = Mathf.Max(0.1f, EditorGUILayout.FloatField(
            new GUIContent("Size", round ? "Diameter of the round fog sheet, in world units."
                                         : "Width of the square fog sheet, in world units."), zone.size));
        // A circle looks the same at any turn, so only a square shows it.
        float rotation = !round ? EditorGUILayout.Slider(
            new GUIContent("Rotation", "How far the sheet is turned round its centre, in degrees. " +
                                       "The bounds stay square to the map."),
            zone.rotation, -180f, 180f) : zone.rotation;
        float height = EditorGUILayout.FloatField(
            new GUIContent("Height", "How far this sheet hovers above the landscape surface."), zone.height);
        float edgeFade = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Edge Fade", "How far in from the sheet's edge the fog fades to nothing, " +
                                        "in world units. 0 = a hard edge."), zone.edgeFade));
        int subdivisions = EditorGUILayout.IntSlider(
            new GUIContent(round ? "Rings" : "Subdivisions",
                           round ? "How many rings this sheet is divided into from its centre out to " +
                                   "its rim. Only matters once Landscape or River Influence is above 0."
                                 : "How many squares this sheet is divided into along a side. " +
                                   "Only matters once Landscape or River Influence is above 0."),
            zone.subdivisions, 1, 64);
        float landscapeInfluence = EditorGUILayout.Slider(
            new GUIContent("Landscape Influence", "How much this sheet follows the landscape under it. " +
                                                  "0 = flat at its height; 1 = its height above the ground " +
                                                  "at every point, rising and falling with the hills."),
            zone.landscapeInfluence, 0f, 1f);
        float riverInfluence = EditorGUILayout.Slider(
            new GUIContent("River Influence", "How much this sheet follows the generated rivers under it " +
                                              "— rims, channels, pools and water. 0 = the rivers make no " +
                                              "difference; 1 = its height above the river geometry, dipping " +
                                              "into the channels and rising over the rims."),
            zone.riverInfluence, 0f, 1f);
        int smoothing = EditorGUILayout.IntSlider(
            new GUIContent("Smoothing", "Mesh smoothing passes, rounding off the creases between the " +
                                        "squares. 0 = none."),
            zone.smoothing, 0, 20);
        float fogLiftOffWater = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Fog Lift Off Water", "How far above the river water this sheet is held " +
                                                 "wherever water is under it, in world units. " +
                                                 "0 = right at the water's surface."),
            zone.fogLiftOffWater));

        // A zone from before this setting reads 0 and follows the Fog Map; it shows the map's count
        // until it is moved.
        int mapCount  = _data.fogMap != null ? _data.fogMap.blobCount : 12;
        int blobCount = EditorGUILayout.IntSlider(
            new GUIContent("Blob Count", "How many fog masses are kept alive round the boat while it " +
                                         "is in this zone, in place of the Fog Map's Blob Count."),
            zone.blobCount > 0 ? zone.blobCount : mapCount, 1, 80);

        EditorGUILayout.LabelField("Bounds", EditorStyles.miniBoldLabel);
        Vector2 boundsCentre = EditorGUILayout.Vector2Field(
            new GUIContent("Centre", "Centre of the zone's bounds, world X and Z."), zone.boundsCentreXZ);
        Vector2 boundsSize = EditorGUILayout.Vector2Field(
            new GUIContent("Size", "Width (X) and depth (Z) of the zone's bounds, in world units."),
            zone.boundsSizeXZ);
        boundsSize = new Vector2(Mathf.Max(0.1f, boundsSize.x), Mathf.Max(0.1f, boundsSize.y));

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Fog Zone");
            zone.centreXZ       = centre;
            zone.size           = size;
            zone.rotation       = rotation;
            zone.height         = height;
            zone.edgeFade       = edgeFade;
            zone.subdivisions       = subdivisions;
            zone.landscapeInfluence = landscapeInfluence;
            zone.riverInfluence     = riverInfluence;
            zone.smoothing         = smoothing;
            zone.fogLiftOffWater   = fogLiftOffWater;
            if (blobCount != (zone.blobCount > 0 ? zone.blobCount : mapCount)) zone.blobCount = blobCount;
            zone.boundsCentreXZ = boundsCentre;
            zone.boundsSizeXZ   = boundsSize;
            MarkDirty();
            RebuildAfterEdit(zone, () => RebuildFogZone(zone));
            Repaint();
        }
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    private static string FogZoneObjectName(string zoneId) => $"FogZone_{SanitiseAssetName(zoneId)}";

    /// <summary>
    /// FOG_ZONES, found even while Single mode has it switched off — GameObject.Find does not see
    /// inactive objects, and a second parent made beside a hidden one would split the zones.
    /// </summary>
    private static GameObject FogZonesRoot(bool create)
    {
        var found = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .FirstOrDefault(g => g.name == FogZonesParent);
        if (found != null || !create) return found;
        return FindOrCreateParent(FogZonesParent);
    }

    private GameObject FindFogZoneObject(string zoneId)
    {
        var parent = FogZonesRoot(false);
        if (parent == null) return null;
        var child = parent.transform.Find(FogZoneObjectName(zoneId));
        return child != null ? child.gameObject : null;
    }

    /// <summary>
    /// Builds every zone afresh and applies the plane mode: in Zones the zones are on and the
    /// single landscape sheet is switched off, in Single the other way round. Nothing is deleted
    /// by switching, so going back is lossless. A world with no zones and no FOG_ZONES parent is
    /// left alone rather than given an empty one.
    /// </summary>
    private void RebuildFogZones()
    {
        if (HeldByGenerateLock("RebuildFogZones")) return;
        if (_data == null) return;

        bool anyZones = _data.fogZones != null && _data.fogZones.Count > 0;
        var  parent   = FogZonesRoot(false);

        if (anyZones || parent != null)
        {
            if (parent == null) parent = FogZonesRoot(true);

            var wanted = new System.Collections.Generic.HashSet<string>(
                _data.fogZones.Where(z => z != null).Select(z => FogZoneObjectName(z.zoneId)));

            for (int i = parent.transform.childCount - 1; i >= 0; i--)
            {
                var child = parent.transform.GetChild(i).gameObject;
                if (!wanted.Contains(child.name)) Undo.DestroyObjectImmediate(child);
            }

            foreach (var zone in _data.fogZones)
                if (zone != null) BuildFogZone(zone, parent);
        }

        ApplyFogPlaneMode();
    }

    /// <summary>Rebuilds one zone, in place.</summary>
    private void RebuildFogZone(LevelSelectDesignerData.DesignerFogZone zone)
    {
        if (HeldByGenerateLock("RebuildFogZone", zone?.zoneId)) return;
        if (zone == null) return;
        BuildFogZone(zone, FogZonesRoot(true));
        ApplyFogPlaneMode();
    }

    /// <summary>
    /// Zones mode switches the zones on and the single sheet off; Single the reverse. Both only
    /// SetActive, so either can be switched back without anything being rebuilt.
    /// </summary>
    private void ApplyFogPlaneMode()
    {
        bool zones = _data.fogPlaneMode == FogPlaneMode.Zones;

        var parent = FogZonesRoot(false);
        if (parent != null && parent.activeSelf != zones)
        {
            Undo.RecordObject(parent, "Fog Plane Mode");
            parent.SetActive(zones);
        }

        var single = FindSingleFogSheet();
        if (single != null && single.gameObject.activeSelf == zones)
        {
            Undo.RecordObject(single.gameObject, "Fog Plane Mode");
            single.gameObject.SetActive(!zones);
        }
    }

    /// <summary>The landscape-wide sheet, found even while switched off, and never a zone's.</summary>
    private static FogSheetMesh FindSingleFogSheet()
    {
        var scripts = FindParent("LEVELSELECT_SCRIPTS");
        if (scripts == null) return null;
        return scripts.GetComponentsInChildren<FogSheetMesh>(true)
                      .FirstOrDefault(s => s.GetComponentInParent<FogZone>(true) == null);
    }

    private void BuildFogZone(LevelSelectDesignerData.DesignerFogZone zone, GameObject parent)
    {
        string name    = FogZoneObjectName(zone.zoneId);
        float  surfaceY = _data.LandscapeCentre.y;

        var root = FindFogZoneObject(zone.zoneId);
        if (root == null)
        {
            root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Generate Fog Zone");
            root.transform.SetParent(parent.transform, false);
        }

        Undo.RecordObject(root.transform, "Place Fog Zone");
        root.transform.position   = new Vector3(zone.centreXZ.x, surfaceY, zone.centreXZ.y);
        root.transform.rotation   = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // Ignore Raycast, so the boat's water raycasts go straight through the bounds.
        root.layer = 2;

        // ── bounds ───────────────────────────────────────────────────────────
        // Only X and Z decide anything; the height is just tall enough to be visible round the
        // sheet in the scene view.
        var box = root.GetComponent<BoxCollider>();
        if (box == null) box = Undo.AddComponent<BoxCollider>(root);
        Undo.RecordObject(box, "Fog Zone Bounds");
        float boxH = Mathf.Max(Mathf.Abs(zone.height) + 1f, 1f);
        box.isTrigger = true;
        box.center    = new Vector3(zone.boundsCentreXZ.x - zone.centreXZ.x,
                                    zone.height * 0.5f,
                                    zone.boundsCentreXZ.y - zone.centreXZ.y);
        box.size      = new Vector3(zone.boundsSizeXZ.x, boxH, zone.boundsSizeXZ.y);

        // ── sheet ────────────────────────────────────────────────────────────
        var sheetTf = root.transform.Find("Sheet");
        GameObject sheetGo;
        if (sheetTf != null) sheetGo = sheetTf.gameObject;
        else
        {
            sheetGo = new GameObject("Sheet");
            Undo.RegisterCreatedObjectUndo(sheetGo, "Generate Fog Zone Sheet");
            sheetGo.transform.SetParent(root.transform, false);
        }
        sheetGo.layer = 2;
        sheetGo.transform.position = new Vector3(zone.centreXZ.x, surfaceY + zone.height, zone.centreXZ.y);

        var sheet = sheetGo.GetComponent<FogSheetMesh>();
        if (sheet == null) sheet = Undo.AddComponent<FogSheetMesh>(sheetGo);

        var mr = sheetGo.GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial == null)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(FOG_SHEET_MAT);
            if (mat != null) mr.sharedMaterial = mat;
            else Debug.LogWarning($"[LevelSelectDesigner] {FOG_SHEET_MAT} missing — fog zone sheets have no material and nothing will draw.");
        }

        // Its own size, not the landscape's, and its own spot rather than a wave plane's.
        var so = new SerializedObject(sheet);
        so.Update();
        so.FindProperty("matchFieldCoverage").boolValue   = false;
        so.FindProperty("size").floatValue                = zone.size;
        so.FindProperty("matchWavePlaneCentre").boolValue = false;
        so.FindProperty("waterlineY").floatValue          = surfaceY;
        so.FindProperty("heightOffset").floatValue        = zone.height;
        so.FindProperty("circular").boolValue             = zone.shape == FogZoneShape.Circle;
        so.FindProperty("bakedMesh").objectReferenceValue = BakeFogZoneSheetMesh(zone, surfaceY);
        so.ApplyModifiedProperties();
        sheet.Generate();
        EditorUtility.SetDirty(sheet);

        // ── the switch ───────────────────────────────────────────────────────
        var fz = root.GetComponent<FogZone>();
        if (fz == null) fz = Undo.AddComponent<FogZone>(root);
        Undo.RecordObject(fz, "Configure Fog Zone");
        fz.Configure(mr, box, zone.size, zone.edgeFade, _data.fogZoneFadeTime, zone.shape, zone.blobCount);
        EditorUtility.SetDirty(fz);
    }

    /// <summary>
    /// The zone's sheet, shaped by the zone's own settings and saved to Generated: a grid of
    /// Subdivisions squares (a square sheet) or that many rings out from the centre (a round one),
    /// bent by Landscape Influence to follow the ground's rise and fall from the zone's centre,
    /// then given Smoothing passes.
    ///
    /// The ground is the smooth landscape height — hills and the river lift, not the rocky noise,
    /// which sampled this coarsely would only come out as random spikes.
    /// </summary>
    private Mesh BakeFogZoneSheetMesh(LevelSelectDesignerData.DesignerFogZone zone, float surfaceY)
    {
        int     subs    = Mathf.Clamp(zone.subdivisions, 1, 64);
        int     rows    = subs + 1;
        bool    round   = zone.shape == FogZoneShape.Circle;
        int     segs    = FogSheetMesh.CircleSegments(subs);
        var     heights = new float[round ? 1 + subs * segs : rows * rows];
        float   pull    = Mathf.Clamp01(zone.landscapeInfluence);
        float   bend    = Mathf.Clamp01(zone.riverInfluence);
        var     points  = FogSheetPoints(zone, subs, segs, round);

        if (pull > 0f || bend > 0f)
        {
            // Found the same way the spikes find it: the Height Multiplier and the river edges
            // live on the scene's LandscapeTool, not in the data.
            var   container    = FindHillContainer();
            var   tool         = container != null ? container.parent.GetComponent<LandscapeTool>() : null;
            float globalHeight = tool != null ? tool.heightMultiplier : 1f;

            // Points marked Omit from Fog are left out, so the sheet doesn't rise or dip over them.
            var hills = ActiveHillPoints.FindAll(hp => !hp.omitFromFog);

            var ground = LandscapeHillHeight.BuildSurface(
                hills, globalHeight, _data.landscapeNoiseScale,
                tool != null ? tool.riverEdgePoints   : null,
                tool != null ? tool.riverEdgeReach    : null,
                tool != null ? tool.riverEdgeStrength : null,
                tool != null ? tool.riverEdgeShelf    : null,
                null, null,
                tool != null ? tool.maps              : null,
                tool != null ? tool.mapArea           : default);

            // Measured from the ground at the zone's centre, not from the landscape base: the
            // sheet stays at its Height where it was put and only bends with the ground round
            // that point. From the base, ground lifted across the whole zone (a broad hill, the
            // rise to a river rim) lifted the whole sheet off with it.
            //
            // River Influence pulls that ground towards the top of the river geometry under each
            // point (rims, channel floor, pools, water), by how far the river sits above or below
            // the landscape there — so it bends the sheet the same, landscape influence or not.
            var rivers = bend > 0f
                ? new FogRiverTops(FogRiverSurfaces(), zone.centreXZ, zone.size * 0.71f,
                                   zone.size / Mathf.Max(1, subs))
                : null;

            float Ground(Vector2 xz)
            {
                float land = ground.SmoothHeight(xz, surfaceY);
                float h    = pull * land;
                if (rivers != null && rivers.TryTop(xz, out float top)) h += bend * (top - land);
                return h;
            }

            float centreGround = Ground(zone.centreXZ);

            for (int i = 0; i < points.Length; i++) heights[i] = Ground(points[i]) - centreGround;

            if (round) SmoothRoundFogSheetHeights(heights, subs, segs, Mathf.Max(0, zone.smoothing));
            else       SmoothFogSheetHeights(heights, rows, Mathf.Max(0, zone.smoothing));
        }

        // Never under the river water: wherever water lies under a point (or within half a
        // square of it, so the sheet doesn't sag in across the bank between two points), the point
        // is lifted to the water's surface if the shaping above left it lower. Done after the
        // smoothing so the smoothing can't pull it back under.
        FloorFogSheetAtWater(points, heights, zone, surfaceY, zone.size / Mathf.Max(1, subs));

        var mesh = round ? FogSheetMesh.BuildCircleMesh(subs, zone.size, heights)
                         : FogSheetMesh.BuildMesh(subs, zone.size, heights, zone.rotation);
        return SaveGeneratedMesh($"FogZoneSheet_{SanitiseAssetName(zone.zoneId)}", mesh);
    }

    /// <summary>
    /// The world XZ of every point of a zone's sheet, in the order FogSheetMesh lays them: round —
    /// the same rings as BuildCircleMesh; square — the same grid and turn as BuildMesh.
    /// </summary>
    private static Vector2[] FogSheetPoints(LevelSelectDesignerData.DesignerFogZone zone,
                                            int subs, int segs, bool round)
    {
        if (round)
        {
            var ring = new Vector2[1 + subs * segs];
            for (int k = 0; k <= subs; k++)
            for (int s = 0; s < (k == 0 ? 1 : segs); s++)
                ring[k == 0 ? 0 : 1 + (k - 1) * segs + s] =
                    zone.centreXZ + FogSheetMesh.CirclePoint(k, s, subs, zone.size);
            return ring;
        }

        int   rows = subs + 1;
        var   grid = new Vector2[rows * rows];
        float step = zone.size / subs;
        float half = zone.size * 0.5f;
        var   turn = Quaternion.Euler(0f, zone.rotation, 0f);
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < rows; x++)
        {
            Vector3 o = turn * new Vector3(x * step - half, 0f, y * step - half);
            grid[y * rows + x] = zone.centreXZ + new Vector2(o.x, o.z);
        }
        return grid;
    }

    /// <summary>
    /// Lifts any sheet point that sits below the river water under it up to the water's surface.
    /// A point counts as over the water if the water is under it or under any point half a square
    /// away, so the sheet between a bank point and a water point doesn't dip in below the surface.
    /// The sheet's world height at a point is the zone's surface + Height + its lift.
    /// </summary>
    private static void FloorFogSheetAtWater(Vector2[] points, float[] heights,
        LevelSelectDesignerData.DesignerFogZone zone, float surfaceY, float square)
    {
        var   water = new FogRiverTops(FogRiverWater(), zone.centreXZ, zone.size * 0.71f + square, square);
        float reach = square * 0.5f;
        var   near  = new[] { Vector2.zero, new Vector2(reach, 0f), new Vector2(-reach, 0f),
                              new Vector2(0f, reach), new Vector2(0f, -reach) };

        int lifted = 0;
        for (int i = 0; i < points.Length; i++)
        {
            float top = float.MinValue;
            foreach (var d in near)
                if (water.TryTop(points[i] + d, out float t) && t > top) top = t;
            if (top == float.MinValue) continue;

            float floor = top + Mathf.Max(0f, zone.fogLiftOffWater) - surfaceY - zone.height;
            if (heights[i] < floor) { heights[i] = floor; lifted++; }
        }

        if (lifted > 0)
            Debug.Log($"[FogZones] Zone {zone.zoneId}: {lifted} sheet point(s) lifted up to the river water (+{zone.fogLiftOffWater:0.###}).");
    }

    /// <summary>Only the water of every run (hubs are runs too), pool and lake.</summary>
    private static System.Collections.Generic.IEnumerable<MeshFilter> FogRiverWater()
    {
        foreach (var r in FindObjectsOfType<RiverRunMesh>())
        {
            var f = WaterOf(r.transform, r.waterMeshAssetName);
            if (f != null) yield return f;
        }
        foreach (var p in FindObjectsOfType<RiverPoolMesh>())
        {
            var f = WaterOf(p.transform, p.waterMeshAssetName);
            if (f != null) yield return f;
        }
        // Lakes keep their own record, not a run's.
        foreach (var l in FindObjectsOfType<RiverLakeMesh>())
        {
            var f = WaterOf(l.transform, l.waterMeshAssetName);
            if (f != null) yield return f;
        }

        static MeshFilter WaterOf(Transform record, string waterName)
        {
            if (string.IsNullOrEmpty(waterName)) return null;
            var child = record.Find(waterName);
            return child != null ? child.GetComponent<MeshFilter>() : null;
        }
    }

    /// <summary>
    /// The generated river geometry a fog sheet bends over: every run (hubs and lakes are runs
    /// too) and pool's own stone mesh and its water — not what stands on them (rim nodes,
    /// walkways, bridges, archways), which would only throw spikes into the sheet.
    /// </summary>
    private static System.Collections.Generic.IEnumerable<MeshFilter> FogRiverSurfaces()
    {
        foreach (var r in FindObjectsOfType<RiverRunMesh>())
            foreach (var f in RecordSurfaces(r.transform, r.meshAssetName, r.waterMeshAssetName))
                yield return f;
        foreach (var p in FindObjectsOfType<RiverPoolMesh>())
            foreach (var f in RecordSurfaces(p.transform, p.meshAssetName, p.waterMeshAssetName))
                yield return f;

        // A run or pool carries its stone itself; a lake's stone is a child of the same name.
        // The water is always a child.
        static System.Collections.Generic.IEnumerable<MeshFilter> RecordSurfaces(
            Transform record, string stoneName, string waterName)
        {
            var own = record.GetComponent<MeshFilter>();
            if (own != null) yield return own;
            foreach (var name in new[] { stoneName, waterName })
            {
                if (string.IsNullOrEmpty(name)) continue;
                var child = record.Find(name);
                var f     = child != null ? child.GetComponent<MeshFilter>() : null;
                if (f != null && f != own) yield return f;
            }
        }
    }

    /// <summary>
    /// The highest river surface straight under a point: the triangles of the river meshes
    /// round a fog zone, in world space, binned on an XZ grid so each point only tests the few
    /// beside it. Walls (triangles standing on edge) have no top and are left out.
    /// </summary>
    private sealed class FogRiverTops
    {
        private readonly System.Collections.Generic.List<Vector3> _tris =
            new System.Collections.Generic.List<Vector3>();
        private readonly System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> _cells =
            new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
        private readonly float _cell;

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public FogRiverTops(System.Collections.Generic.IEnumerable<MeshFilter> filters,
                            Vector2 centre, float radius, float cell)
        {
            _cell = Mathf.Max(cell, 0.05f);
            float minX = centre.x - radius, maxX = centre.x + radius;
            float minZ = centre.y - radius, maxZ = centre.y + radius;

            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;

                var rend = mf.GetComponent<MeshRenderer>();
                if (rend != null)
                {
                    var b = rend.bounds;
                    if (b.max.x < minX || b.min.x > maxX || b.max.z < minZ || b.min.z > maxZ) continue;
                }

                var m     = mf.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                for (int v = 0; v < verts.Length; v++) verts[v] = m.MultiplyPoint3x4(verts[v]);

                var idx = mesh.triangles;
                for (int t = 0; t + 2 < idx.Length; t += 3)
                {
                    Vector3 a = verts[idx[t]], b = verts[idx[t + 1]], c = verts[idx[t + 2]];

                    float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    if (Mathf.Abs(area) < 1e-6f) continue;

                    float tMinX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), tMaxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                    float tMinZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), tMaxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                    if (tMaxX < minX || tMinX > maxX || tMaxZ < minZ || tMinZ > maxZ) continue;

                    int at = _tris.Count;
                    _tris.Add(a); _tris.Add(b); _tris.Add(c);

                    int x0 = Mathf.FloorToInt(Mathf.Max(tMinX, minX) / _cell), x1 = Mathf.FloorToInt(Mathf.Min(tMaxX, maxX) / _cell);
                    int z0 = Mathf.FloorToInt(Mathf.Max(tMinZ, minZ) / _cell), z1 = Mathf.FloorToInt(Mathf.Min(tMaxZ, maxZ) / _cell);
                    for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        if (!_cells.TryGetValue(Key(x, z), out var list))
                            _cells[Key(x, z)] = list = new System.Collections.Generic.List<int>();
                        list.Add(at);
                    }
                }
            }
        }

        public bool TryTop(Vector2 p, out float top)
        {
            top = float.MinValue;
            if (!_cells.TryGetValue(Key(Mathf.FloorToInt(p.x / _cell), Mathf.FloorToInt(p.y / _cell)), out var list))
                return false;

            const float eps = -1e-4f;
            foreach (int at in list)
            {
                Vector3 a = _tris[at], b = _tris[at + 1], c = _tris[at + 2];
                float d  = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                float w1 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.y - c.z)) / d;
                float w2 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.y - c.z)) / d;
                float w3 = 1f - w1 - w2;
                if (w1 < eps || w2 < eps || w3 < eps) continue;

                float y = w1 * a.y + w2 * b.y + w3 * c.y;
                if (y > top) top = y;
            }
            return top > float.MinValue;
        }
    }

    /// <summary>
    /// Mesh smoothing: each pass moves every point half way to the average of the points beside
    /// it (edge and corner points have fewer), rounding off the creases between squares.
    /// </summary>
    private static void SmoothFogSheetHeights(float[] heights, int rows, int passes)
    {
        var next = new float[heights.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < rows; x++)
            {
                float sum = 0f;
                int   n   = 0;
                if (x > 0)        { sum += heights[y * rows + x - 1];   n++; }
                if (x < rows - 1) { sum += heights[y * rows + x + 1];   n++; }
                if (y > 0)        { sum += heights[(y - 1) * rows + x]; n++; }
                if (y < rows - 1) { sum += heights[(y + 1) * rows + x]; n++; }

                float h = heights[y * rows + x];
                next[y * rows + x] = n > 0 ? h + 0.5f * (sum / n - h) : h;
            }
            System.Array.Copy(next, heights, heights.Length);
        }
    }

    /// <summary>
    /// The same mesh smoothing on a round sheet: a point's neighbours are the points either side
    /// round its ring and the ones in and out along its spoke. The centre's are the whole first
    /// ring; the rim has no ring outside it.
    /// </summary>
    private static void SmoothRoundFogSheetHeights(float[] heights, int rings, int segs, int passes)
    {
        int Index(int k, int s) => k == 0 ? 0 : 1 + (k - 1) * segs + (s + segs) % segs;

        var next = new float[heights.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            float ring1 = 0f;
            for (int s = 0; s < segs; s++) ring1 += heights[Index(1, s)];
            next[0] = heights[0] + 0.5f * (ring1 / segs - heights[0]);

            for (int k = 1; k <= rings; k++)
            for (int s = 0; s < segs; s++)
            {
                float sum = heights[Index(k, s - 1)] + heights[Index(k, s + 1)] + heights[Index(k - 1, s)];
                int   n   = 3;
                if (k < rings) { sum += heights[Index(k + 1, s)]; n++; }

                float h = heights[Index(k, s)];
                next[Index(k, s)] = h + 0.5f * (sum / n - h);
            }
            System.Array.Copy(next, heights, heights.Length);
        }
    }
}

#endif
