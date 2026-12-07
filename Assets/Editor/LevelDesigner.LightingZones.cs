using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lighting Zones on the map (Add ▾ > Lighting Zones) — a light bulb on the canvas. While the boat
/// is in one, the Level Select Light's Strength and Shadow Darkness become the zone's: in full inside
/// its Fade Radius, blending back to the light's own out to its Outer Radius.
///
/// Picked in this tool or with Select; picked, its two radii show on the map and its settings show
/// alone in the left panel. Built as a LevelSelectLightingZone each under LIGHTINGZONES, which the
/// light reads in play (LevelSelectLight.Push).
/// </summary>
public partial class LevelDesigner
{
    private const string LightingZonesParent  = "LIGHTINGZONES";
    private const string LightingZoneKindName = "Lighting Zone";

    private string  _selectedLightingZoneId;
    private bool    _isDraggingLightingZone;
    private Vector2 _lightingZoneDragOffset;

    private LevelSelectDesignerData.DesignerLightingZone SelectedLightingZone =>
        _data?.lightingZones?.Find(z => z != null && z.zoneId == _selectedLightingZoneId);

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleLightingZoneMode(Event e)
    {
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            DeleteSelectedLightingZone();
            e.Use();
            return;
        }

        if (HandleLightingZoneDrag(e)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // A click on one already there picks it up rather than stacking another on it, and
        // holding the button carries it with the mouse.
        if (TryPickLightingZone(e)) return;

        AddLightingZone(e.mousePosition);
        e.Use();
    }

    /// <summary>Removes the selected zone, from the data and the scene. Shared with Select mode.</summary>
    private void DeleteSelectedLightingZone()
    {
        var selected = SelectedLightingZone;
        if (selected == null) return;

        Undo.RecordObject(_data, "Delete Lighting Zone");
        _data.lightingZones.Remove(selected);
        _selectedLightingZoneId = null;
        _isDraggingLightingZone = false;
        MarkDirty();
        RebuildLightingZones();
        Repaint();
    }

    private bool TryPickLightingZone(Event e)
    {
        string hit = LightingZonesAtCanvas(e.mousePosition).FirstOrDefault();
        if (hit == null) return false;

        _selectedLightingZoneId = hit;
        var picked = SelectedLightingZone;
        _lightingZoneDragOffset = e.mousePosition -
                                  WorldToCanvas(new Vector3(picked.positionXZ.x, 0f, picked.positionXZ.y));
        _isDraggingLightingZone = true;
        e.Use();
        Repaint();
        return true;
    }

    /// <summary>Moves the carried zone and lets it go. True when it took the event.</summary>
    private bool HandleLightingZoneDrag(Event e)
    {
        if (!_isDraggingLightingZone) return false;

        if (e.type == EventType.MouseDrag)
        {
            var dragged = SelectedLightingZone;
            if (dragged != null)
            {
                Undo.RecordObject(_data, "Move Lighting Zone");
                dragged.positionXZ = CanvasToWorld2D(e.mousePosition - _lightingZoneDragOffset);
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            // Built once on release rather than on every step of the drag.
            _isDraggingLightingZone = false;
            RebuildLightingZones();
            e.Use();
            return true;
        }

        return false;
    }

    private void AddLightingZone(Vector2 canvas)
    {
        Undo.RecordObject(_data, "Add Lighting Zone");

        int    number = _data.lightingZones.Count + 1;
        string id     = $"zone{number}";
        while (_data.lightingZones.Any(z => z != null && z.zoneId == id)) id = $"zone{++number}";

        // Starts on the light's own values, so a new zone changes nothing until it is tuned.
        var light = LevelSelectLight.Current;
        var zone  = new LevelSelectDesignerData.DesignerLightingZone
        {
            zoneId     = id,
            positionXZ = CanvasToWorld2D(canvas),
        };
        if (light != null)
        {
            zone.lightStrength  = light.strength;
            zone.shadowDarkness = light.shadowDarkness;
        }
        _data.lightingZones.Add(zone);

        _selectedLightingZoneId = id;
        MarkDirty();
        RebuildLightingZones();
        Repaint();
    }

    /// <summary>Every zone whose bulb is under the cursor, nearest first.</summary>
    private List<string> LightingZonesAtCanvas(Vector2 canvas)
    {
        var hits = new List<(float, string)>();
        if (_data?.lightingZones == null) return NearestFirst(hits);

        const float grabPixels = 10f;

        foreach (var zone in _data.lightingZones)
        {
            if (zone == null) continue;
            Vector2 at = WorldToCanvas(new Vector3(zone.positionXZ.x, 0f, zone.positionXZ.y));
            float   d  = Vector2.Distance(at, canvas);
            if (d <= grabPixels) hits.Add((d, zone.zoneId));
        }
        return NearestFirst(hits);
    }

    // ── Select ──

    private SelectKind LightingZoneSelectKind()
    {
        var kind = PieceSelectKind(LightingZoneKindName, () => _data.lightingZones, z => z.zoneId,
                                   z => z.positionXZ, (z, p) => z.positionXZ = p,
                                   LightingZonesAtCanvas,
                                   () => _selectedLightingZoneId,
                                   id => ShowFreestanding(() => _selectedLightingZoneId = id),
                                   null, DeleteSelectedLightingZone, null);
        kind.Moved  = _ => RebuildLightingZones();   // every zone is built in one go
        kind.Edited = _ => RebuildLightingZones();
        return kind;
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every zone as a light bulb — the selected one larger, with its Fade Radius and Outer Radius
    /// drawn round it. Drawn inside Gizmo Visibility > Lighting Zones' layer.
    /// </summary>
    private void DrawLightingZones()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.lightingZones == null) return;

        foreach (var zone in _data.lightingZones)
        {
            if (zone == null) continue;

            Vector2 at       = WorldToCanvas(new Vector3(zone.positionXZ.x, 0f, zone.positionXZ.y));
            bool    selected = zone.zoneId == _selectedLightingZoneId || IsPicked(LightingZoneKindName, zone.zoneId);

            if (selected)
            {
                float scale = PerchCanvasScale;
                float outer = Mathf.Max(0f, zone.outerRadius);
                float fade  = Mathf.Min(Mathf.Max(0f, zone.fadeRadius), outer);

                Handles.color = Faded(Color.white, 0.9f);
                DrawThickCircle(at, outer * scale, 3f);
                Handles.color = Faded(Color.white, 0.5f);
                DrawThickCircle(at, fade * scale, 2f);
            }

            DrawLightBulb(at, selected ? 7f : 5f, selected);
        }
    }

    /// <summary>A light bulb of glass <paramref name="r"/> pixels round, its cap below, on a dark backing.</summary>
    private static void DrawLightBulb(Vector2 at, float r, bool selected)
    {
        Vector2 glass  = at - new Vector2(0f, r * 0.35f);
        float   capTop = glass.y + r * 0.75f;
        float   capBot = capTop + r * 0.8f;
        float   capW   = r * 0.55f;

        Vector3[] Cap(float grow) => new[]
        {
            new Vector3(at.x - capW - grow, capTop - grow, 0f),
            new Vector3(at.x + capW + grow, capTop - grow, 0f),
            new Vector3(at.x + capW + grow, capBot + grow, 0f),
            new Vector3(at.x - capW - grow, capBot + grow, 0f),
        };

        // Dark backing, so it reads on light and dark map alike.
        Handles.color = Faded(new Color(0.08f, 0.08f, 0.08f, 1f));
        Handles.DrawSolidDisc(glass, Vector3.forward, r + 1.5f);
        Handles.DrawAAConvexPolygon(Cap(1.5f));

        Handles.color = Faded(selected ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f));
        Handles.DrawSolidDisc(glass, Vector3.forward, r);

        Handles.color = Faded(new Color(0.5f, 0.5f, 0.5f, 1f));
        Handles.DrawAAConvexPolygon(Cap(0f));
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// The left panel while Lighting Zones is the mode, or a zone is picked with Select — shown on
    /// its own. True when it drew (the caller then draws nothing else).
    /// </summary>
    private bool DrawLightingZonePanelExclusive()
    {
        if (_mode == DesignerMode.LightingZone)
        {
            DrawLightingZonesPanel();
            return true;
        }

        if (_mode == DesignerMode.Select && SelectedLightingZone is { } zone)
        {
            EditorGUILayout.Space(4);
            SelectionHeading($"Lighting Zone — {zone.zoneId}");
            DrawLightingZoneFields(zone);
            return true;
        }

        return false;
    }

    private void DrawLightingZonesPanel()
    {
        EditorGUILayout.Space(4);
        SelectionHeading("Lighting Zones");
        EditorGUILayout.LabelField("Click the canvas to drop one — click one to pick it, drag to move it, " +
                                   "Delete to remove it. While the boat is in a zone, the light takes on " +
                                   "its Light Strength and Shadow Darkness (in play).",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.LabelField($"{_data.lightingZones.Count} on the map.", EditorStyles.miniLabel);

        var zone = SelectedLightingZone;
        if (zone == null) return;

        EditorGUILayout.Space(4);
        AdditionHeading($"Lighting Zone — {zone.zoneId}", "Remove this lighting zone", DeleteSelectedLightingZone);
        DrawLightingZoneFields(zone);
    }

    /// <summary>One zone's own fields — where, its two radii, and the light it sets.</summary>
    private void DrawLightingZoneFields(LevelSelectDesignerData.DesignerLightingZone zone)
    {
        EditorGUI.BeginChangeCheck();

        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where its centre sits on the map, in world X and Z."), zone.positionXZ);
        float fade = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Fade Radius", "Inside this distance from the centre the zone's values hold in full. " +
                                          "From here out to the Outer Radius they blend back into the light's own."),
            zone.fadeRadius));
        float outer = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Outer Radius", "The zone's edge — past it the zone does nothing."),
            zone.outerRadius));
        bool placeChanged = EditorGUI.EndChangeCheck();

        // The effects: a linked preset, or the zone's own two.
        EditorGUILayout.Space(4);
        DrawLightingZonePresetRow(zone);

        var   preset   = zone.preset;
        float strength = zone.lightStrength;
        float darkness = zone.shadowDarkness;
        EditorGUI.BeginChangeCheck();
        using (new EditorGUI.DisabledScope(preset != null))
        {
            strength = EditorGUILayout.Slider(
                new GUIContent("Light Strength", "The Level Select Light's Strength while the boat is inside the Fade Radius." +
                                                 (preset != null ? " From the preset — Edit changes it." : "")),
                preset != null ? LightingZonePreset.Showing(preset).lightStrength : zone.lightStrength, 0f, 10f);
            darkness = EditorGUILayout.Slider(
                new GUIContent("Shadow Darkness", "The Level Select Light's Shadow Darkness while the boat is inside the Fade Radius." +
                                                  (preset != null ? " From the preset — Edit changes it." : "")),
                preset != null ? LightingZonePreset.Showing(preset).shadowDarkness : zone.shadowDarkness, 0f, 1f);
        }
        bool effectsChanged = EditorGUI.EndChangeCheck() && preset == null;
        if (preset != null) { strength = zone.lightStrength; darkness = zone.shadowDarkness; }

        if (placeChanged || effectsChanged)
        {
            // The Fade Radius stays inside the Outer Radius: whichever was just moved pushes the other.
            if (fade != zone.fadeRadius && fade > outer) outer = fade;
            else if (outer < fade)                       fade  = outer;

            Undo.RecordObject(_data, "Edit Lighting Zone");
            zone.positionXZ     = at;
            zone.fadeRadius     = fade;
            zone.outerRadius    = outer;
            zone.lightStrength  = strength;
            zone.shadowDarkness = darkness;
            MarkDirty();
            RebuildAfterEdit("LightingZones", RebuildLightingZones);
            Repaint();
        }
    }

    internal const string LightingZonePresetFolder = "Assets/ScriptsData/DataScripts/LightingZonePresets";

    /// <summary>
    /// The zone's Lighting Zone Preset — its effects, linked: picking one puts its values on the zone
    /// (kept if it is later unlinked), Edit opens it in the Preset Editor, New saves the zone's own
    /// values as one. The zones read it every frame in play, so Apply Live shows as the game runs.
    /// </summary>
    private void DrawLightingZonePresetRow(LevelSelectDesignerData.DesignerLightingZone zone)
    {
        string zoneId = zone.zoneId;
        var picked = DrawPresetRow(
            new GUIContent("Effects Preset", "The lighting zone presets kept in " + LightingZonePresetFolder +
                                             " — Light Strength and Shadow Darkness. Every zone using one changes " +
                                             "with it; the radii stay with each zone. None = the zone's own values."),
            zone.preset, LightingZonePresetFolder, "Lighting Zone",
            () =>
            {
                var made = CreateInstance<LightingZonePreset>();
                made.lightStrength  = zone.lightStrength;
                made.shadowDarkness = zone.shadowDarkness;
                return made;
            },
            made =>
            {
                var z = _data?.lightingZones?.Find(x => x != null && x.zoneId == zoneId);
                if (z == null) return;
                Undo.RecordObject(_data, "New Lighting Zone Preset");
                z.preset = made;
                MarkDirty();
                RebuildLightingZones();
                Repaint();
            });

        if (picked == zone.preset) return;

        Undo.RecordObject(_data, "Set Lighting Zone Preset");
        // Linked: the zone takes the preset's values. Unlinked: it keeps the ones it was showing.
        var from = picked != null ? picked : zone.preset;
        zone.preset = picked;
        if (from != null)
        {
            zone.lightStrength  = from.lightStrength;
            zone.shadowDarkness = from.shadowDarkness;
        }
        MarkDirty();
        GUI.FocusControl(null);
        RebuildLightingZones();
        Repaint();
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>
    /// Builds every zone afresh under the LIGHTINGZONES parent: an empty object at its centre on
    /// the water, carrying a LevelSelectLightingZone with its numbers. Cleared first, so a zone
    /// deleted on the canvas leaves the scene too.
    /// </summary>
    private void RebuildLightingZones()
    {
        if (_data == null) return;

        var parent = FindOrCreateParent(LightingZonesParent);

        for (int i = parent.transform.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(parent.transform.GetChild(i).gameObject);

        if (_data.lightingZones == null) return;

        float waterY = -BoatSplineDrop;

        foreach (var zone in _data.lightingZones)
        {
            if (zone == null) continue;

            var go = new GameObject($"LightingZone_{SanitiseAssetName(zone.zoneId)}");
            Undo.RegisterCreatedObjectUndo(go, "Generate Lighting Zone");
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = new Vector3(zone.positionXZ.x, waterY, zone.positionXZ.y);

            var built = go.AddComponent<LevelSelectLightingZone>();
            built.fadeRadius     = zone.fadeRadius;
            built.outerRadius    = zone.outerRadius;
            built.lightStrength  = zone.lightStrength;
            built.shadowDarkness = zone.shadowDarkness;
            built.preset         = zone.preset;
        }
    }
}

#endif
