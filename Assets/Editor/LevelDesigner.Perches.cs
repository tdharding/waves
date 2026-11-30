using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Angel perches on the map — somewhere for her to land.
///
/// She flies above the boat and comes down onto the nearest perch the BOAT has sailed into, so
/// every perch carries its own radii rather than there being one range on her. The tip she stands
/// on is not authored: whatever she lands on hands over its own top as it is generated, so a
/// tower resized in the panel moves her feet with it and nothing has to be dialled in twice.
///
/// Two ways one gets onto the map:
///
///   on a tower ..... a perch block on a rim node topper, a pool island tower or an outpost
///                    tower. The tip is the top of its orb. A NomKabar tree — freestanding or on
///                    a pool island — carries one too, its tip the top of its highest TreeNodeEnd.
///   a marker ....... dropped anywhere in Perch mode, standing at its own height on nothing at
///                    all. This is what covers everything with no block of its own — park one
///                    over a pipe, a wall or a hill and she lands there just the same.
///
/// The components this writes are the same ones the Grid Designer puts on a marked spike, so a
/// perch behaves identically in a level and on the map.
/// </summary>
public partial class LevelDesigner
{
    private const string PerchMarkersParent = "ANGELPERCHES";

    // ─────────────────────────────────────────────
    // FREE MARKERS
    // ─────────────────────────────────────────────

    private string  _selectedPerchId;
    private bool    _isDraggingPerch;
    private Vector2 _perchDragOffset;

    private LevelSelectDesignerData.DesignerPerchMarker SelectedPerchMarker =>
        _data?.perchMarkers?.Find(m => m.perchId == _selectedPerchId);

    private void HandlePerchMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteSelectedPerchMarker();
            e.Use();
            return;
        }

        if (HandlePerchDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // A click on one that is already there picks it up rather than stacking another on it,
        // and holding the button carries it with the mouse.
        if (TryPickPerchMarker(e)) return;

        AddPerchMarker(e.mousePosition);
        e.Use();
    }

    /// <summary>
    /// Removes the selected marker, from the data and from the scene. Shared by Perch and Select
    /// mode.
    /// </summary>
    private void DeleteSelectedPerchMarker()
    {
        var selected = SelectedPerchMarker;
        if (selected == null) return;

        Undo.RecordObject(_data, "Delete Perch Marker");
        _data.perchMarkers.Remove(selected);
        _selectedPerchId = null;
        _isDraggingPerch = false;
        MarkDirty();
        RebuildPerchMarkers();
        Repaint();
    }

    /// <summary>
    /// Selects the marker under the mouse and starts carrying it. Shared by Perch and Select
    /// mode, so a marker can be picked up from either without switching over.
    /// </summary>
    private bool TryPickPerchMarker(Event e)
    {
        if (!FindPerchMarkerAtCanvas(e.mousePosition, out string hit)) return false;

        _selectedPerchId = hit;
        var picked = SelectedPerchMarker;
        _perchDragOffset = e.mousePosition -
                           WorldToCanvas(new Vector3(picked.positionXZ.x, 0f, picked.positionXZ.y));
        _isDraggingPerch = true;
        e.Use();
        Repaint();
        return true;
    }

    /// <summary>Moves the carried marker and lets it go. True when it took the event.</summary>
    private bool HandlePerchDrag(Event e)
    {
        if (!_isDraggingPerch) return false;

        if (e.type == EventType.MouseDrag)
        {
            var dragged = SelectedPerchMarker;
            if (dragged != null)
            {
                Undo.RecordObject(_data, "Move Perch Marker");
                dragged.positionXZ = CanvasToWorld2D(e.mousePosition - _perchDragOffset);
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Built once on release rather than on every step of the drag.
            _isDraggingPerch = false;
            RebuildPerchMarkers();
            e.Use();
            return true;
        }

        return false;
    }

    private void AddPerchMarker(Vector2 canvas)
    {
        Undo.RecordObject(_data, "Add Perch Marker");

        int    number = _data.perchMarkers.Count + 1;
        string id     = $"perch{number}";
        while (_data.perchMarkers.Any(m => m.perchId == id)) id = $"perch{++number}";

        _data.perchMarkers.Add(new LevelSelectDesignerData.DesignerPerchMarker
        {
            perchId    = id,
            positionXZ = CanvasToWorld2D(canvas),
        });

        _selectedPerchId = id;
        MarkDirty();
        Repaint();
    }

    private bool FindPerchMarkerAtCanvas(Vector2 canvas, out string perchId)
    {
        perchId = PerchMarkersAtCanvas(canvas).FirstOrDefault();
        return perchId != null;
    }

    /// <summary>Every perch marker under the cursor, nearest first — the first is <see cref="FindPerchMarkerAtCanvas"/>'s.</summary>
    private System.Collections.Generic.List<string> PerchMarkersAtCanvas(Vector2 canvas)
    {
        var hits = new System.Collections.Generic.List<(float, string)>();
        if (_data?.perchMarkers == null) return NearestFirst(hits);

        const float grabPixels = 10f;

        foreach (var marker in _data.perchMarkers)
        {
            if (marker == null) continue;

            Vector2 at = WorldToCanvas(new Vector3(marker.positionXZ.x, 0f, marker.positionXZ.y));
            float   d  = Vector2.Distance(at, canvas);
            if (d <= grabPixels) hits.Add((d, marker.perchId));
        }

        // Of two the same distance away, the one met last — as it always was.
        return NearestFirst(hits, lastOnTie: true);
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A solid dot where each marker stands, with its perch range washed around it — the selected
    /// one drawn larger. Solid throughout: a ring here would read as one of the map's own pieces.
    /// </summary>
    private void DrawPerchMarkers()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.perchMarkers == null) return;

        foreach (var marker in _data.perchMarkers)
        {
            if (marker == null) continue;

            Vector2 at       = WorldToCanvas(new Vector3(marker.positionXZ.x, 0f, marker.positionXZ.y));
            bool    selected = marker.perchId == _selectedPerchId || IsPicked(PerchKindName, marker.perchId);
            bool    on       = marker.perch != null && marker.perch.enabled;

            if (on && marker.perch.perchRadius > 0f && LevelSelectDesignerSettings.ShowPerchRadius)
            {
                Handles.color = PerchRadiusColour(selected);
                Handles.DrawSolidDisc(at, Vector3.forward, marker.perch.perchRadius * PerchCanvasScale);
            }

            Handles.color = Faded(!on                       ? new Color(0.55f, 0.55f, 0.55f, 0.9f)
                                : marker.perch.startPerch   ? new Color(1f, 0.75f, 0.20f, 1f)
                                : marker.perch.priority     ? new Color(1f, 0.85f, 0.35f, 1f)
                                                            : new Color(1f, 0.95f, 0.65f, 1f));
            Handles.DrawSolidDisc(at, Vector3.forward, selected ? 6f : 4f);

            if (on && marker.perch.startPerch)
                Handles.Label(at + new Vector2(8f, -8f), "start", EditorStyles.miniLabel);
        }
    }

    // The perch range washed under a perch, at Gizmo Visibility > Perch Radius' slider for the
    // selected one and half of it for the rest (their old 0.16 and 0.08), in the layer it belongs to.
    private static Color PerchRadiusColour(bool selected)
        => Faded(new Color(1f, 0.93f, 0.55f), LevelSelectDesignerSettings.PerchRadiusOpacity * (selected ? 1f : 0.5f));

    // How many canvas pixels one world unit covers, read off the canvas itself rather than kept
    // in step with a zoom field by hand.
    private float PerchCanvasScale
    {
        get
        {
            Vector2 origin = WorldToCanvas(Vector3.zero);
            Vector2 unit   = WorldToCanvas(new Vector3(1f, 0f, 0f));
            return Mathf.Max(0.0001f, Vector2.Distance(origin, unit));
        }
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private Vector2 _perchListScroll;

    /// <summary>
    /// The free markers, listed with the selected one opened up. Shown in Perch mode; the perches
    /// that ride on towers are authored in those towers' own panels instead, where the thing she
    /// would be standing on is in front of you.
    /// </summary>
    private void DrawPerchPanel()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Angel Perches", EditorStyles.boldLabel);

        if (FindFirstObjectByType<AngelCompanion>() == null)
            EditorGUILayout.HelpBox("No angel in the scene — perches will be built, but there is " +
                                    "nobody to land on them. Drop the angel prefab into the map.",
                                    MessageType.Info);

        int starts = _data.perchMarkers.Count(m => m?.perch != null && m.perch.enabled && m.perch.startPerch)
                   + CountTowerStartPerches();
        if (starts > 1)
            EditorGUILayout.HelpBox($"{starts} perches are set to Start Here. She can only open on " +
                                    "one, and the first found wins — untick the others.",
                                    MessageType.Warning);

        EditorGUILayout.LabelField("Click the canvas to drop one. She lands on the tip, so Height " +
                                   "is how far her feet stand above the water.",
                                   EditorStyles.miniLabel);

        if (_data.perchMarkers.Count == 0)
        {
            EditorGUILayout.LabelField("None yet.", EditorStyles.miniLabel);
            return;
        }

        _perchListScroll = EditorGUILayout.BeginScrollView(_perchListScroll, GUILayout.MaxHeight(360f));

        LevelSelectDesignerData.DesignerPerchMarker toDelete = null;

        foreach (var marker in _data.perchMarkers)
        {
            if (marker == null) continue;

            bool open = marker.perchId == _selectedPerchId;

            using (var row = BeginPanelRow())
            {
                if (row.FillButton(open ? $"▾ {marker.perchId}" : $"▸ {marker.perchId}", EditorStyles.miniButton, reserve: 26))
                {
                    _selectedPerchId = open ? null : marker.perchId;
                    Repaint();
                }
                if (row.Button("×", EditorStyles.miniButton, width: 22))
                    toDelete = marker;
            }

            if (!open) continue;

            EditorGUI.indentLevel++;
            DrawPerchMarkerFields(marker);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndScrollView();

        if (toDelete != null)
        {
            Undo.RecordObject(_data, "Delete Perch Marker");
            _data.perchMarkers.Remove(toDelete);
            if (_selectedPerchId == toDelete.perchId) _selectedPerchId = null;
            MarkDirty();
            RebuildPerchMarkers();
            Repaint();
        }

        EditorGUILayout.Space(2);
        if (GUILayout.Button("Rebuild Perch Markers", EditorStyles.miniButton))
            RebuildPerchMarkers();
    }

    /// <summary>One marker's own fields — where it stands, how high, and its perch block.</summary>
    private void DrawPerchMarkerFields(LevelSelectDesignerData.DesignerPerchMarker marker)
    {
        EditorGUI.BeginChangeCheck();

        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where it stands on the map, in world X and Z."),
            marker.positionXZ);

        float height = EditorGUILayout.FloatField(
            new GUIContent("Height", "How far her feet stand above the water here. Put it on " +
                                     "top of whatever she should look to be standing on."),
            marker.height);

        var perch = DrawPerchBlock(marker.perch);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Perch Marker");
            marker.positionXZ = at;
            marker.height     = height;
            marker.perch      = perch;
            MarkDirty();
            RebuildAfterEdit("PerchMarkers", RebuildPerchMarkers);
        }
    }

    /// <summary>
    /// The marker picked in Select mode, shown on its own. Perch mode lists every marker instead,
    /// so this stays out of the way there.
    /// </summary>
    private void DrawSelectedPerchProps()
    {
        if (_mode == DesignerMode.Perch) return;

        var marker = SelectedPerchMarker;
        if (marker == null) return;

        EditorGUILayout.Space(4);
        SelectionHeading($"Angel Perch — {marker.perchId}");
        DrawPerchMarkerFields(marker);
    }

    /// <summary>
    /// How many perches riding on towers are set to open the map. Counted so the warning covers
    /// every perch there is, not only the markers listed above it.
    /// </summary>
    private int CountTowerStartPerches()
    {
        int count = 0;

        bool Starts(LevelSelectDesignerData.DesignerPerch p) => p != null && p.enabled && p.startPerch;

        foreach (var pool in _data.pools)
            if (pool != null && pool.hasTower &&
                pool.towerKind != LevelSelectDesignerData.TowerKind.SoulFishBowl &&    // no perch on a soul fish bowl
                Starts(pool.towerPerch)) count++;

        foreach (var tree in _data.nomKabarTrees)
            if (tree != null && Starts(tree.perch)) count++;

        foreach (var outpost in _data.outposts)
            if (outpost != null)
                foreach (var bank in OutpostBanks(outpost.side))
                    if (Starts(outpost.OnBank(bank).towerPerch)) count++;

        foreach (var rim in _data.rimNodes)
        {
            if (rim == null) continue;
            foreach (var side in new[] { -1, 1 })
            {
                var topping = rim.ToppingOn(side);
                if (topping != null &&
                    (topping.topper == LevelSelectDesignerData.RimNodeTopper.LollipopTower ||
                     topping.topper == LevelSelectDesignerData.RimNodeTopper.TurretTower) &&
                    Starts(topping.perch)) count++;
            }
        }

        foreach (var wall in _data.walls)
        {
            if (wall == null) continue;
            foreach (var node in wall.nodes)
                if (node != null && node.hasTower && Starts(node.towerPerch)) count++;
        }

        return count;
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>
    /// Builds the free markers: one empty object each, under a parent of their own, carrying the
    /// perch and — where she can be talked to — the pair that prompts for it. They stand on the
    /// water, and the authored height takes her feet up off it.
    /// </summary>
    private void RebuildPerchMarkers()
    {
        var parent = FindOrCreateParent(PerchMarkersParent);

        // Cleared and built afresh, the way every other generated piece is: a marker deleted in
        // the panel has to leave the scene too.
        for (int i = parent.transform.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(parent.transform.GetChild(i).gameObject);

        if (_data?.perchMarkers == null) return;

        float waterY = -(_data.waterFilled ? _data.waterLevel : 0f);

        foreach (var marker in _data.perchMarkers)
        {
            if (marker?.perch == null || !marker.perch.enabled) continue;

            var go = new GameObject($"AngelPerch_{SanitiseAssetName(marker.perchId)}");
            Undo.RegisterCreatedObjectUndo(go, "Generate Perch Marker");
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = new Vector3(marker.positionXZ.x, waterY, marker.positionXZ.y);

            ApplyPerch(go, marker.perch, Vector3.up * marker.height);
        }
    }

    // ─────────────────────────────────────────────
    // THE ANGEL ON HER START PERCH
    // ─────────────────────────────────────────────

    /// <summary>
    /// Stands the angel already in the scene on the perch marked Start Here, in her perched pose,
    /// so the map in the editor shows her where the first frame of play puts her. Run at the end
    /// of Generate, once everything she could stand on is built and settled on the landscape. No
    /// start perch, or no angel in the scene, and nothing is touched.
    /// </summary>
    private void PlaceAngelOnStartPerch(bool recordUndo = true)
    {
        var angel = FindAnyObjectByType<AngelCompanion>();
        if (angel == null) return;

        // Searched for rather than read off AngelPerchPoint.All: that list fills in OnEnable, and
        // a perch's OnEnable never runs outside play mode.
        var start = FindObjectsByType<AngelPerchPoint>()
            .FirstOrDefault(p => p.enabled && p.gameObject.activeInHierarchy && p.IsStartPerch);
        if (start == null) return;

        // Every transform in her, not only the root — the pose moves her bones. Recorded, so it
        // all goes back on Generate's one undo and is kept as the scene's overrides on her prefab.
        // Off the undo list (following her perch live), they are kept as overrides by hand below.
        var bones = angel.GetComponentsInChildren<Transform>(true);
        if (recordUndo) Undo.RecordObjects(bones, "Place Angel On Start Perch");

        var boat = FindAnyObjectByType<LevelSelectBoatControl>();
        angel.StandOn(start, boat != null ? boat.BoatTransform : null);

        var body = angel.BodyAnimator;
        var clip = body != null ? ClipForState(body, angel.PerchedState) : null;
        if (clip == null)
        {
            Debug.LogWarning($"[LevelSelectDesigner] Stood the angel on '{start.name}', but found no " +
                             $"'{angel.PerchedState}' clip on her animator to pose her with.", angel);
        }
        else
        {
            // Its first frame: CrossFadeInFixedTime starts the state from 0, so this is the pose play
            // opens on.
            clip.SampleAnimation(body.gameObject, 0f);
        }

        if (!recordUndo)
        {
            foreach (var bone in bones) PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
            EditorSceneManager.MarkSceneDirty(angel.gameObject.scene);
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// The clip a state plays, by the state's name — the name AngelCompanion plays it by, which
    /// need not be the clip's. Null when there is no such state or it holds no plain clip.
    /// </summary>
    private static AnimationClip ClipForState(Animator animator, string state)
    {
        var controller = animator.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
        if (controller == null || string.IsNullOrEmpty(state)) return null;

        foreach (var layer in controller.layers)
            foreach (var child in layer.stateMachine.states)
                if (child.state != null && child.state.name == state)
                    return child.state.motion as AnimationClip;

        return null;
    }
}

#endif
