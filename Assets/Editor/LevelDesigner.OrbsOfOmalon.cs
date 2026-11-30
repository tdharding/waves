using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Orbs of Omalon on the map (Add ▾ > Orbs of Omalon) — the collectable, dropped where you click.
///
/// Each one is the Orb of Omalon prefab (the same one the Grid Designer puts in a level), sat on
/// the water: its PrefabBaselineAlignment, where it has one, meets the waterline. The orbs show
/// on the canvas only while this tool is the mode, and its panel shows on its own.
/// </summary>
public partial class LevelDesigner
{
    private const string OrbsOfOmalonParent = "ORBSOFOMALON";

    private string  _selectedOrbOfOmalonId;
    private bool    _isDraggingOrbOfOmalon;
    private Vector2 _orbOfOmalonDragOffset;

    private LevelSelectDesignerData.DesignerOrbOfOmalon SelectedOrbOfOmalon =>
        _data?.orbsOfOmalon?.Find(o => o.orbId == _selectedOrbOfOmalonId);

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleOrbOfOmalonMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteSelectedOrbOfOmalon();
            e.Use();
            return;
        }

        if (HandleOrbOfOmalonDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // A click on one already there picks it up rather than stacking another on it, and
        // holding the button carries it with the mouse.
        if (TryPickOrbOfOmalon(e)) return;

        AddOrbOfOmalon(e.mousePosition);
        e.Use();
    }

    private void DeleteSelectedOrbOfOmalon()
    {
        var selected = SelectedOrbOfOmalon;
        if (selected == null) return;

        Undo.RecordObject(_data, "Delete Orb of Omalon");
        _data.orbsOfOmalon.Remove(selected);
        _selectedOrbOfOmalonId = null;
        _isDraggingOrbOfOmalon = false;
        MarkDirty();
        RebuildOrbsOfOmalon();
        Repaint();
    }

    private bool TryPickOrbOfOmalon(Event e)
    {
        if (!FindOrbOfOmalonAtCanvas(e.mousePosition, out string hit)) return false;

        _selectedOrbOfOmalonId = hit;
        var picked = SelectedOrbOfOmalon;
        _orbOfOmalonDragOffset = e.mousePosition -
                                 WorldToCanvas(new Vector3(picked.positionXZ.x, 0f, picked.positionXZ.y));
        _isDraggingOrbOfOmalon = true;
        e.Use();
        Repaint();
        return true;
    }

    /// <summary>Moves the carried orb and lets it go. True when it took the event.</summary>
    private bool HandleOrbOfOmalonDrag(Event e)
    {
        if (!_isDraggingOrbOfOmalon) return false;

        if (e.type == EventType.MouseDrag)
        {
            var dragged = SelectedOrbOfOmalon;
            if (dragged != null)
            {
                Undo.RecordObject(_data, "Move Orb of Omalon");
                dragged.positionXZ = CanvasToWorld2D(e.mousePosition - _orbOfOmalonDragOffset);
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Built once on release rather than on every step of the drag.
            _isDraggingOrbOfOmalon = false;
            RebuildOrbsOfOmalon();
            e.Use();
            return true;
        }

        return false;
    }

    private void AddOrbOfOmalon(Vector2 canvas)
    {
        Undo.RecordObject(_data, "Add Orb of Omalon");

        int    number = _data.orbsOfOmalon.Count + 1;
        string id     = $"orb{number}";
        while (_data.orbsOfOmalon.Any(o => o.orbId == id)) id = $"orb{++number}";

        _data.orbsOfOmalon.Add(new LevelSelectDesignerData.DesignerOrbOfOmalon
        {
            orbId      = id,
            positionXZ = CanvasToWorld2D(canvas),
        });

        _selectedOrbOfOmalonId = id;
        MarkDirty();
        RebuildOrbsOfOmalon();
        Repaint();
    }

    private bool FindOrbOfOmalonAtCanvas(Vector2 canvas, out string orbId)
    {
        orbId = null;
        if (_data?.orbsOfOmalon == null) return false;

        const float grabPixels = 10f;
        float       best       = grabPixels;

        foreach (var orb in _data.orbsOfOmalon)
        {
            if (orb == null) continue;

            Vector2 at = WorldToCanvas(new Vector3(orb.positionXZ.x, 0f, orb.positionXZ.y));
            float   d  = Vector2.Distance(at, canvas);
            if (d > best) continue;

            best  = d;
            orbId = orb.orbId;
        }

        return orbId != null;
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every orb as a solid white dot on a dark one — the selected one larger. Drawn only while
    /// Orbs of Omalon is the mode (the caller checks).
    /// </summary>
    private void DrawOrbsOfOmalon()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.orbsOfOmalon == null) return;

        foreach (var orb in _data.orbsOfOmalon)
        {
            if (orb == null) continue;

            Vector2 at       = WorldToCanvas(new Vector3(orb.positionXZ.x, 0f, orb.positionXZ.y));
            bool    selected = orb.orbId == _selectedOrbOfOmalonId;
            float   radius   = selected ? 7f : 5f;

            Handles.color = new Color(0.08f, 0.08f, 0.08f, 1f);
            Handles.DrawSolidDisc(at, Vector3.forward, radius + 1.5f);
            Handles.color = selected ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
            Handles.DrawSolidDisc(at, Vector3.forward, radius);
        }
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The Orbs of Omalon panel — shown on its own while this tool is the mode.</summary>
    private void DrawOrbsOfOmalonPanel()
    {
        EditorGUILayout.Space(4);
        SelectionHeading("Orbs of Omalon");
        EditorGUILayout.LabelField("Click the canvas to drop one — click one to pick it, drag to move it, " +
                                   "Delete to remove it. Each sits on the water.",
                                   EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var prefab = (GameObject)EditorGUILayout.ObjectField(
            new GUIContent("Orb Prefab", "What each orb is built from — the OrbOfOmalon collectable prefab."),
            _data.orbOfOmalonPrefab, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Set Orb of Omalon Prefab");
            _data.orbOfOmalonPrefab = prefab;
            MarkDirty();
            RebuildOrbsOfOmalon();
        }

        if (_data.orbOfOmalonPrefab == null)
            EditorGUILayout.HelpBox("No Orb Prefab — orbs can be placed, but nothing is built in the " +
                                    "scene until one is set.", MessageType.Info);

        EditorGUILayout.LabelField($"{_data.orbsOfOmalon.Count} on the map.", EditorStyles.miniLabel);

        var orb = SelectedOrbOfOmalon;
        if (orb == null) return;

        EditorGUILayout.Space(4);
        AdditionHeading($"Orb of Omalon — {orb.orbId}", "Remove this orb", DeleteSelectedOrbOfOmalon);

        EditorGUI.BeginChangeCheck();
        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where it sits on the map, in world X and Z."), orb.positionXZ);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Move Orb of Omalon");
            orb.positionXZ = at;
            MarkDirty();
            RebuildAfterEdit("OrbsOfOmalon", RebuildOrbsOfOmalon);
        }
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>
    /// Builds every orb afresh under the ORBSOFOMALON parent: the prefab, linked, with its
    /// PrefabBaselineAlignment (if it has one) on the waterline. Cleared first, so an orb deleted
    /// on the canvas leaves the scene too.
    /// </summary>
    private void RebuildOrbsOfOmalon()
    {
        if (HeldByGenerateLock("RebuildOrbsOfOmalon")) return;
        if (_data == null) return;

        var parent = FindOrCreateParent(OrbsOfOmalonParent);

        for (int i = parent.transform.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(parent.transform.GetChild(i).gameObject);

        var prefab = _data.orbOfOmalonPrefab;
        if (prefab == null || _data.orbsOfOmalon == null) return;

        var   align    = prefab.GetComponentInChildren<PrefabBaselineAlignment>();
        float contactY = align != null ? align.transform.position.y - prefab.transform.position.y : 0f;
        float waterY   = -BoatSplineDrop;

        foreach (var orb in _data.orbsOfOmalon)
        {
            if (orb == null) continue;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            if (go == null) continue;
            Undo.RegisterCreatedObjectUndo(go, "Generate Orb of Omalon");
            go.name = $"OrbOfOmalon_{SanitiseAssetName(orb.orbId)}";
            go.transform.localPosition = new Vector3(orb.positionXZ.x, waterY - contactY, orb.positionXZ.y);
            go.transform.localRotation = Quaternion.identity;
        }
    }
}

#endif
