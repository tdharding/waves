using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Structure Spheres — a lollipop tower's orb on its own, no stem or base, sunk into the landscape
/// (Add ▾ > Structure Spheres). Placed like a spike: it stands on the landscape surface under its
/// centre, sunk by its Sink, and is re-seated whenever the hills change.
///
/// Its orb comes from lollipop tower settings — its own, or a linked Lollipop Tower preset — and its
/// Damage tick says whether it is broken with that orb's holes. The preset's own Destruction tick
/// is not read: Damage decides, sphere by sphere.
///
/// Shaded as river run stone, with its own parts in the NomKabar Structure Material Tuner (Structure Spheres).
/// </summary>
public partial class LevelDesigner
{
    private const string StructureSpheresParent = "STRUCTURESPHERES";

    private string  _selectedStructureSphereId;
    private bool    _isDraggingStructureSphere;
    private Vector2 _structureSphereDragOffset;

    private LevelSelectDesignerData.DesignerStructureSphere SelectedStructureSphere =>
        _data?.structureSpheres?.Find(s => s.sphereId == _selectedStructureSphereId);

    /// <summary>The sphere's orb as it is built: Damage in place of Destruction, at its Placement Scale.</summary>
    private static LollipopTower PlacedStructureSphere(LevelSelectDesignerData.DesignerStructureSphere sphere)
    {
        var tower = (sphere.tower ?? new LollipopTower()).Clone();
        tower.destruction = sphere.damage;
        return tower.Scaled(sphere.scale);
    }

    private static float StructureSphereRadius(LevelSelectDesignerData.DesignerStructureSphere sphere)
        => Mathf.Max(0.001f, PlacedStructureSphere(sphere).orbRadius);

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleStructureSphereMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteSelectedStructureSphere();
            e.Use();
            return;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.D && SelectedStructureSphere != null)
        {
            DuplicateSelectedStructureSphere();
            e.Use();
            return;
        }

        if (HandleStructureSphereDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // A click on one already there picks it up rather than stacking another on it.
        if (TryPickStructureSphere(e)) return;

        AddStructureSphere(e.mousePosition);
        e.Use();
    }

    /// <summary>Removes the selected sphere, from the data and the scene. Shared with Select mode.</summary>
    private void DeleteSelectedStructureSphere()
    {
        var selected = SelectedStructureSphere;
        if (selected == null) return;

        Undo.RecordObject(_data, "Delete Structure Sphere");
        _data.structureSpheres.Remove(selected);
        _selectedStructureSphereId = null;
        _isDraggingStructureSphere = false;
        MarkDirty();
        RemoveStructureSphereObject(selected.sphereId);
        Repaint();
    }

    /// <summary>Copies the selected sphere, stood just beside it, and selects the copy. Shared with Select mode.</summary>
    private void DuplicateSelectedStructureSphere()
    {
        var selected = SelectedStructureSphere;
        if (selected == null) return;

        Undo.RecordObject(_data, "Duplicate Structure Sphere");

        var dupe = selected.Clone();
        dupe.sphereId    = System.Guid.NewGuid().ToString();
        dupe.positionXZ += new Vector2(0f, StructureSphereRadius(selected) * 2.2f);

        _data.structureSpheres.Insert(_data.structureSpheres.IndexOf(selected) + 1, dupe);
        _selectedStructureSphereId = dupe.sphereId;
        _isDraggingStructureSphere = false;
        MarkDirty();
        RebuildStructureSphere(dupe);
        Repaint();
    }

    /// <summary>Selects the sphere under the mouse and starts carrying it. Shared with Select mode.</summary>
    private bool TryPickStructureSphere(Event e)
    {
        if (!FindStructureSphereAtCanvas(e.mousePosition, out string hit)) return false;

        _selectedStructureSphereId = hit;
        var picked = SelectedStructureSphere;
        _structureSphereDragOffset = e.mousePosition -
                                     WorldToCanvas(new Vector3(picked.positionXZ.x, 0f, picked.positionXZ.y));
        _isDraggingStructureSphere = true;
        e.Use();
        Repaint();
        return true;
    }

    /// <summary>Moves the carried sphere and lets it go. True when it took the event.</summary>
    private bool HandleStructureSphereDrag(Event e)
    {
        if (!_isDraggingStructureSphere) return false;

        if (e.type == EventType.MouseDrag)
        {
            var dragged = SelectedStructureSphere;
            if (dragged != null)
            {
                Undo.RecordObject(_data, "Move Structure Sphere");
                dragged.positionXZ = CanvasToWorld2D(e.mousePosition - _structureSphereDragOffset);
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Rebuilt once on release: its waterline shading is read off where it now stands.
            _isDraggingStructureSphere = false;
            var moved = SelectedStructureSphere;
            if (moved != null) RebuildStructureSphere(moved);
            e.Use();
            return true;
        }

        return false;
    }

    private void AddStructureSphere(Vector2 canvas)
    {
        Undo.RecordObject(_data, "Add Structure Sphere");

        // A GUID, not a count: the mesh asset is named off it, and the Generated folder is shared
        // by every world.
        string id = System.Guid.NewGuid().ToString();

        var sphere = new LevelSelectDesignerData.DesignerStructureSphere
        {
            sphereId   = id,
            positionXZ = CanvasToWorld2D(canvas),
            tower      = new LollipopTower(),
        };
        _data.structureSpheres.Add(sphere);

        _selectedStructureSphereId = id;
        MarkDirty();
        RebuildStructureSphere(sphere);
        Repaint();
    }

    private bool FindStructureSphereAtCanvas(Vector2 canvas, out string sphereId)
    {
        sphereId = StructureSpheresAtCanvas(canvas).FirstOrDefault();
        return sphereId != null;
    }

    /// <summary>Every structure sphere under the cursor, nearest first — the first is <see cref="FindStructureSphereAtCanvas"/>'s.</summary>
    private List<string> StructureSpheresAtCanvas(Vector2 canvas)
    {
        var hits = new List<(float, string)>();
        if (_data?.structureSpheres == null) return NearestFirst(hits);

        foreach (var sphere in _data.structureSpheres)
        {
            if (sphere == null) continue;

            Vector2 at    = WorldToCanvas(new Vector3(sphere.positionXZ.x, 0f, sphere.positionXZ.y));
            float   reach = Mathf.Max(8f, StructureSphereRadius(sphere) * PerchCanvasScale + 4f);
            float   d     = Vector2.Distance(canvas, at);
            if (d <= reach) hits.Add((d, sphere.sphereId));
        }
        return NearestFirst(hits);
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    /// <summary>Every sphere, seen from above: a grey disc as wide as the orb — the selected one lighter.</summary>
    private void DrawStructureSpheres()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.structureSpheres == null) return;

        foreach (var sphere in _data.structureSpheres)
        {
            if (sphere == null) continue;
            bool selected = sphere.sphereId == _selectedStructureSphereId || IsPicked(SphereKindName, sphere.sphereId);

            Vector2 at     = WorldToCanvas(new Vector3(sphere.positionXZ.x, 0f, sphere.positionXZ.y));
            float   radius = Mathf.Max(3f, StructureSphereRadius(sphere) * PerchCanvasScale);

            Handles.color = Faded(selected ? new Color(0.82f, 0.82f, 0.82f, 1f) : new Color(0.55f, 0.55f, 0.55f, 1f));
            Handles.DrawSolidDisc(at, Vector3.forward, radius);

            // Its centre, where it is carried from.
            Handles.color = Faded(selected ? new Color(0.3f, 0.3f, 0.3f, 1f) : new Color(0.12f, 0.12f, 0.12f, 1f));
            Handles.DrawSolidDisc(at, Vector3.forward, Mathf.Max(2f, radius * 0.25f));
        }
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private Vector2 _structureSphereListScroll;

    /// <summary>The spheres, listed with the selected one opened up. Shown in Structure Spheres mode.</summary>
    private void DrawStructureSpherePanel()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Structure Spheres", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Click the canvas to drop one. Each is a lollipop orb on its own, sunk into the " +
                                   "landscape under it by its Sink, and follows the hills as they are edited. " +
                                   "Damage breaks it with its orb's holes. Its look is the NomKabar Structure Material Tuner's " +
                                   "Structure Spheres designation.",
                                   EditorStyles.wordWrappedMiniLabel);

        EditorGUILayout.Space(4);

        if (_data.structureSpheres.Count == 0)
        {
            EditorGUILayout.LabelField("None yet.", EditorStyles.miniLabel);
            return;
        }

        _structureSphereListScroll = EditorGUILayout.BeginScrollView(_structureSphereListScroll, GUILayout.MaxHeight(520f));

        LevelSelectDesignerData.DesignerStructureSphere toDelete = null;

        foreach (var sphere in _data.structureSpheres)
        {
            if (sphere == null) continue;

            bool   open  = sphere.sphereId == _selectedStructureSphereId;
            string label = StructureSphereLabel(sphere);

            using (var row = BeginPanelRow())
            {
                if (row.FillButton(open ? $"▾ {label}" : $"▸ {label}", EditorStyles.miniButton, reserve: 26))
                {
                    _selectedStructureSphereId = open ? null : sphere.sphereId;
                    Repaint();
                }
                if (row.Button("×", EditorStyles.miniButton, width: 22))
                    toDelete = sphere;
            }

            if (!open) continue;

            EditorGUI.indentLevel++;
            DrawStructureSphereItemFields(sphere);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndScrollView();

        if (toDelete != null)
        {
            Undo.RecordObject(_data, "Delete Structure Sphere");
            _data.structureSpheres.Remove(toDelete);
            if (_selectedStructureSphereId == toDelete.sphereId) _selectedStructureSphereId = null;
            MarkDirty();
            RemoveStructureSphereObject(toDelete.sphereId);
            Repaint();
        }

        EditorGUILayout.Space(2);
        if (GUILayout.Button("Rebuild Structure Spheres", EditorStyles.miniButton))
            RebuildStructureSpheres();
    }

    /// <summary>"Sphere 2 — Damaged — Big Orb": its place in the list, whether it is damaged, and its preset.</summary>
    private string StructureSphereLabel(LevelSelectDesignerData.DesignerStructureSphere sphere) =>
        $"Sphere {_data.structureSpheres.IndexOf(sphere) + 1}{(sphere.damage ? " — Damaged" : "")} — " +
        $"{(sphere.towerPreset != null ? sphere.towerPreset.name : "own settings")}";

    /// <summary>One sphere's own fields — where, its turn, sink and scale, Damage, its preset, and its orb.</summary>
    private void DrawStructureSphereItemFields(LevelSelectDesignerData.DesignerStructureSphere sphere)
    {
        if (sphere.tower == null)
        {
            Undo.RecordObject(_data, "Fill Structure Sphere");
            sphere.tower = new LollipopTower();
            MarkDirty();
        }

        EditorGUI.BeginChangeCheck();

        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where it stands on the map, in world X and Z."), sphere.positionXZ);
        float turn = EditorGUILayout.Slider(
            new GUIContent("Turn", "How far the sphere is turned about its centre, in degrees — which way its " +
                                   "holes face."),
            sphere.turn, 0f, 360f);
        float sink = EditorGUILayout.Slider(
            new GUIContent("Sink", "How far the sphere is sunk into the landscape, as a share of its height: 0 " +
                                   "rests on the ground, 0.5 is half buried, 1 is under it."),
            sphere.sink, 0f, 1f);
        float scale = DrawLollipopScaleField(sphere.scale);
        bool damage = EditorGUILayout.Toggle(
            new GUIContent("Damage", "Breaks the sphere with its orb's holes. Off, it is whole — whatever the " +
                                     "preset's own Destruction tick says."),
            sphere.damage);

        DrawLollipopPresetRow(sphere.towerPreset, sphere.tower,
                              p => sphere.towerPreset = p, t => sphere.tower = t);
        bool  texOn    = sphere.textureScaleOverride;
        float texScale = sphere.textureScale;
        if (DrawTextureScaleOverrideField(ref texOn, ref texScale, StoneDesignation.StructureSpheres))
        {
            Undo.RecordObject(_data, "Edit Texture Scale Override");
            sphere.textureScaleOverride = texOn;
            sphere.textureScale         = texScale;
            MarkDirty();
            ApplyTextureScaleOverrideLive(StructureSphereObjectName(sphere.sphereId), texOn, texScale);
        }
        var built = DrawStructureSphereOrbFields(sphere, damage);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Structure Sphere");
            sphere.positionXZ = at;
            sphere.turn       = turn;
            sphere.sink       = sink;
            sphere.scale      = scale;
            sphere.damage     = damage;
            sphere.tower      = built;
            MarkDirty();
            RebuildAfterEdit(sphere, () => RebuildStructureSphere(sphere));
        }

        if (FogRepelToggle(ref sphere.fogRepel)) RebuildStructureSphere(sphere);
    }

    /// <summary>
    /// The sphere's orb: its radius, and — with Damage on — its holes, shell thickness and inner
    /// lollipop. Linked to a preset, they live in that preset, and its Edit is where they change.
    /// Hands back an edited copy, so the caller writes it only inside its own change check.
    /// </summary>
    private LollipopTower DrawStructureSphereOrbFields(LevelSelectDesignerData.DesignerStructureSphere sphere,
                                                       bool damage)
    {
        if (sphere.towerPreset != null)
        {
            EditorGUILayout.LabelField($"Its orb comes from {sphere.towerPreset.name} — Edit changes it, for every " +
                                       "sphere and lollipop using it. Its stem and base are not built here.",
                                       EditorStyles.wordWrappedMiniLabel);
            return sphere.tower;
        }

        var edited = sphere.tower.Clone();
        EditorGUI.BeginChangeCheck();

        edited.orbRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Orb Radius", "The sphere's radius."), edited.orbRadius));

        if (damage)
        {
            EditorGUI.indentLevel++;
            string id = sphere.sphereId;
            DrawOrbDamageFields(edited, sphere.tower, "Sphere:" + id, made =>
            {
                var s = _data?.structureSpheres?.Find(x => x.sphereId == id);
                if (s?.tower == null) return;
                Undo.RecordObject(_data, "New Inner Lollipop Preset");
                s.tower.innerLollipopPreset = made;
                MarkDirty();
                RebuildStructureSphere(s);
                Repaint();
            });
            EditorGUI.indentLevel--;
        }

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    /// <summary>The sphere picked in Select mode, shown on its own. Structure Spheres mode lists them all instead.</summary>
    private void DrawSelectedStructureSphereProps()
    {
        if (_mode == DesignerMode.StructureSphere) return;

        var sphere = SelectedStructureSphere;
        if (sphere == null) return;

        EditorGUILayout.Space(4);
        SelectionHeading(StructureSphereLabel(sphere));
        DrawStructureSphereItemFields(sphere);
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    private static string StructureSphereObjectName(string sphereId) => $"StructureSphere_{SanitiseAssetName(sphereId)}";

    private GameObject FindStructureSphereObject(string sphereId)
    {
        var parent = GameObject.Find(StructureSpheresParent);
        if (parent == null) return null;
        var child = parent.transform.Find(StructureSphereObjectName(sphereId));
        return child != null ? child.gameObject : null;
    }

    private void RemoveStructureSphereObject(string sphereId)
    {
        var go = FindStructureSphereObject(sphereId);
        if (go != null) Undo.DestroyObjectImmediate(go);
    }

    /// <summary>
    /// Builds every sphere afresh. Anything under the STRUCTURESPHERES parent that no longer has a
    /// sphere in the data is cleared, so one deleted in the panel leaves the scene too.
    /// </summary>
    private void RebuildStructureSpheres()
    {
        if (HeldByGenerateLock("RebuildStructureSpheres")) return;
        var parent = FindOrCreateParent(StructureSpheresParent);

        var wanted = new HashSet<string>(
            _data.structureSpheres.Where(s => s != null).Select(s => StructureSphereObjectName(s.sphereId)));

        for (int i = parent.transform.childCount - 1; i >= 0; i--)
        {
            var child = parent.transform.GetChild(i).gameObject;
            if (!wanted.Contains(child.name)) Undo.DestroyObjectImmediate(child);
        }

        foreach (var sphere in _data.structureSpheres)
            if (sphere != null) BuildStructureSphere(sphere, parent);

        AssetDatabase.SaveAssets();
    }

    /// <summary>Rebuilds one sphere — its mesh and its place.</summary>
    private void RebuildStructureSphere(LevelSelectDesignerData.DesignerStructureSphere sphere)
    {
        if (HeldByGenerateLock("RebuildStructureSphere", sphere?.sphereId)) return;
        if (sphere == null) return;
        BuildStructureSphere(sphere, FindOrCreateParent(StructureSpheresParent));
        AssetDatabase.SaveAssets();
    }

    private void BuildStructureSphere(LevelSelectDesignerData.DesignerStructureSphere sphere, GameObject parent)
    {
        string name = StructureSphereObjectName(sphere.sphereId);

        var go = FindStructureSphereObject(sphere.sphereId);
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Structure Sphere");
            go.transform.SetParent(parent.transform, false);
        }

        // Placed first: the waterline shading is read off the rivers' rim top above its centre.
        PlaceStructureSphereObject(sphere, go);

        var   placed  = PlacedStructureSphere(sphere);
        float rimTop  = WallRimTopY - go.transform.position.y;
        var   shading = RiverRunShadingSettings.ForStructureSphere(StoneShadingForBuild);
        var   mesh    = SaveGeneratedMesh(name, placed.BuildOrbAlone(shading, rimTop), sphere.towerPreset);
        if (mesh == null) return;

        SetTurretPiece(go, mesh, _data.riverMaterial);

        // The Preset Editor's hole handles find an orb from its tower's base, so the base is put
        // where a whole tower's would be, under the orb's centre.
        MarkLollipopHoles(go, sphere.damage ? sphere.towerPreset : null, sphere.scale,
                          new List<Vector3> { Vector3.down * placed.OrbCentreY });
        MarkTextureScaleOverride(go, name, sphere.textureScaleOverride, sphere.textureScale,
                                 StoneDesignation.StructureSpheres);
        ApplyFogRepel(go, sphere.fogRepel);
    }

    /// <summary>
    /// Stands the sphere where it belongs — its centre above the landscape under it by its radius,
    /// less Sink of its height — turned.
    /// </summary>
    private void PlaceStructureSphereObject(LevelSelectDesignerData.DesignerStructureSphere sphere, GameObject go = null,
                                            bool recordUndo = true)
    {
        if (go == null) go = FindStructureSphereObject(sphere.sphereId);
        if (go == null) return;

        float R    = StructureSphereRadius(sphere);
        float lift = R - Mathf.Clamp01(sphere.sink) * 2f * R;

        if (recordUndo) Undo.RecordObject(go.transform, "Place Structure Sphere");
        go.transform.localPosition = new Vector3(sphere.positionXZ.x, LandscapeGroundY(sphere.positionXZ) + lift,
                                                 sphere.positionXZ.y);
        go.transform.localRotation = Quaternion.Euler(0f, sphere.turn, 0f);
        go.transform.localScale    = Vector3.one;
    }

    /// <summary>
    /// Re-seats every sphere on the landscape as it now stands — called wherever the spikes are, so
    /// a sphere rides the hill it sits in. Only moved, never rebuilt; no undo record, since it
    /// follows the hill edit that gets undone.
    /// </summary>
    private void PlaceAllStructureSpheres()
    {
        if (_data?.structureSpheres == null || _data.structureSpheres.Count == 0) return;
        if (GameObject.Find(StructureSpheresParent) == null) return;

        foreach (var sphere in _data.structureSpheres)
            if (sphere != null) PlaceStructureSphereObject(sphere, recordUndo: false);
    }

    /// <summary>
    /// A preset was just edited: every sphere linked to it (a Lollipop Tower preset) takes its
    /// settings again, and every damaged one whose inner lollipop is built from it rebuilds.
    /// </summary>
    private void TakeStructureSpherePreset(ScriptableObject preset, Dictionary<object, System.Action> rebuilds)
    {
        if (!(preset is LollipopTowerPreset lp) || _data?.structureSpheres == null) return;

        foreach (var sphere in _data.structureSpheres)
        {
            if (sphere == null) continue;
            var s = sphere;
            bool changed = false;
            if (s.towerPreset == lp) { s.tower = lp.Build(); changed = true; }
            if (s.damage && s.tower != null && s.tower.innerLollipop && s.tower.innerLollipopPreset == lp) changed = true;
            if (changed) rebuilds[s] = () => RebuildStructureSphere(s);
        }
    }
}

#endif
