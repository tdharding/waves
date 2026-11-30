using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// What the Level Designer keeps of the landscape maps now they are painted in the
/// <see cref="LandscapeMapsTuner"/>, straight onto the tiles in the Scene view (since 2026-11-25;
/// the old canvas painting is in Archive/DesignerLandscapeMaps/):
///   • the Landscape button's arrow, whose Landscape Maps item opens the tuner on the level's preset;
///   • the level's Landscape Maps Preset row, in ScenePresets;
///   • standing the spikes and structures back on the painted ground when the tuner moves it;
///   • keeping the scene's painted grids over the tile area as the tiles move or grow.
/// </summary>
public partial class LevelDesigner
{
    private static readonly List<LevelSelectDesignerData.LandscapeHillPoint> NoHillPoints = new();

    /// <summary>The hill points the ground is shaped by: all of them, or none while the switch is off.</summary>
    private List<LevelSelectDesignerData.LandscapeHillPoint> ActiveHillPoints
        => _data.hillPointsOn ? _data.hillPoints : NoHillPoints;

    /// <summary>The tile area the painted maps are laid over: x/y the min world X/Z, width/height its extent.</summary>
    private Rect LandscapeTileArea
        => new Rect(_data.landscapeOffset.x, _data.landscapeOffset.y,
                    _data.landscapeTilesX * _data.landscapeTileSize, _data.landscapeTilesZ * _data.landscapeTileSize);

    private bool InLandscapeMode => _mode == DesignerMode.Landscape;

    // ── Mode bar ──

    /// <summary>
    /// The Landscape button (the hill points), with an arrow beside it: Landscape, or Landscape
    /// Maps, which opens the Landscape Maps Tuner on this level's preset.
    /// </summary>
    private void DrawLandscapeButton()
    {
        bool on = InLandscapeMode;
        if (GUILayout.Toggle(on, "Landscape", EditorStyles.toolbarButton, GUILayout.Width(72f), GUILayout.Height(18)) && !on)
            SetMode(DesignerMode.Landscape);

        var  arrow = new GUIContent("", "Landscape for the hill points, or Landscape Maps to open the Landscape Maps Tuner " +
                                        "and paint the base height, rocky noise and texture designations onto the tiles in the Scene view.");
        Rect rect  = GUILayoutUtility.GetRect(arrow, EditorStyles.toolbarDropDown, GUILayout.Width(18f));
        if (!EditorGUI.DropdownButton(rect, arrow, FocusType.Passive, EditorStyles.toolbarDropDown)) return;

        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("Landscape"), _mode == DesignerMode.Landscape,
                     () => { _pendingMode = DesignerMode.Landscape; Repaint(); });
        menu.AddItem(new GUIContent("Landscape Maps"), false, OpenLandscapeMapsTuner);
        menu.DropDown(rect);
    }

    private void OpenLandscapeMapsTuner()
    {
        var preset = _data != null ? _data.landscapeMapsPreset : null;
        // After this GUI pass: the tuner may ask about unsaved changes first.
        EditorApplication.delayCall += () =>
        {
            if (preset != null) LandscapeMapsTuner.Open(preset);
            else                LandscapeMapsTuner.Open();
        };
    }

    // ── ScenePresets ──

    /// <summary>
    /// The level's Landscape Maps Preset: Edit opens it in the Landscape Maps Tuner, New makes a copy
    /// for this level. Picking one lays it on the scene's tiles — through the tuner when it is open
    /// (asking first if it holds unsaved painting), straight onto the ground when it isn't.
    /// </summary>
    private void DrawLandscapeMapsPresetRow()
    {
        var picked = DrawPresetRow(
            new GUIContent("Landscape Maps Preset",
                           "This world's painted landscape — the base height, the rocky noise and the Red / Blue / " +
                           "Yellow texture designations. Painted in the Landscape Maps Tuner, straight onto the " +
                           "tiles in the Scene view. None leaves the scene's painted ground as it is."),
            _data.landscapeMapsPreset, LevelSelectRiverPresetLibrary.LandscapeMapsFolder, "Landscape Maps",
            () => CopyOfPreset(_data.landscapeMapsPreset), key: "World|landscapeMapsPreset");

        if (picked == _data.landscapeMapsPreset) return;

        Undo.RecordObject(_data, "Set Landscape Maps Preset");
        _data.landscapeMapsPreset = picked;
        MarkDirty();
        if (picked == null) return;

        if (HasOpenLandscapeMapsTuner()) TunerFreshLoad.FollowLevel(_data);
        else                             HandLandscapeMapsPresetToScene(picked);
    }

    private static bool HasOpenLandscapeMapsTuner()
        => Resources.FindObjectsOfTypeAll<LandscapeMapsTuner>().Length > 0;

    /// <summary>Lays <paramref name="preset"/>'s saved maps on the scene's tiles and stands everything back on them.</summary>
    private void HandLandscapeMapsPresetToScene(LandscapeMapsPreset preset)
    {
        var tool = FindLandscapeTool();
        if (tool == null || preset == null) return;
        tool.SetMaps(preset.maps, LandscapeTileArea);
        if (tool.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(tool.gameObject.scene);
        SettleOnPaintedGround();
    }

    // ── The tuner's hooks ──

    private System.Func<LevelSelectDesignerData> _levelForMapsTuner;

    private void LandscapeMapsTunerEnable()
    {
        _levelForMapsTuner = () => _data;
        LandscapeMapsTuner.CurrentLevel = _levelForMapsTuner;
        LandscapeMapsTuner.GroundMoved += SettleOnPaintedGround;
    }

    private void LandscapeMapsTunerDisable()
    {
        if (LandscapeMapsTuner.CurrentLevel == _levelForMapsTuner) LandscapeMapsTuner.CurrentLevel = null;
        LandscapeMapsTuner.GroundMoved -= SettleOnPaintedGround;
    }

    /// <summary>The painted ground moved: the spikes and structures stand back on it.</summary>
    private void SettleOnPaintedGround()
    {
        if (_data == null) return;
        PlaceAllSpikes();
        PlaceAllNomKabarTrees();
        PlaceAllBlobStructures();
        PlaceAllStructureSpheres();
        PlaceAllStructures();
        Repaint();
    }

    // ── Keeping the painting over the tiles ──

    /// <summary>
    /// Keeps the scene's painting where it is in the world as the tiles' size, count or offset
    /// change: a grid without its own area is pinned to the tile area as it is now, and a grid grows
    /// (black cells at its edges) wherever the tiles reach past it. Tiles that shrink leave the
    /// painting as it was, ready for when they grow back. An open Landscape Maps Tuner does the same
    /// to its own copy.
    /// </summary>
    private void KeepLandscapeMapAreaInStep()
    {
        if (_mapTool == null) return;
        var tiles = LandscapeTileArea;
        if (tiles.width <= 0f || tiles.height <= 0f) return;

        if (_mapTool.maps != null && !LandscapeMapsTuner.IsPainting)
        {
            _mapTool.maps.UpgradeTexture();
            bool moved = PlaceMapGrid(_mapTool.maps.height, tiles);
            moved     |= PlaceMapGrid(_mapTool.maps.noise,  tiles);
            foreach (var g in _mapTool.maps.PaintGrids) moved |= PlaceMapGrid(g, tiles);
            if (moved) { EditorUtility.SetDirty(_mapTool); _mapTool.MarkDirty(); }
        }

        if (_mapTool.mapArea == tiles) return;
        _mapTool.mapArea = tiles;
        EditorUtility.SetDirty(_mapTool);
        _mapTool.MarkDirty();
    }

    private static bool PlaceMapGrid(LandscapeMapGrid grid, Rect tiles)
    {
        if (grid.IsEmpty) return false;
        bool moved = false;
        if (!grid.HasArea) { grid.area = tiles; moved = true; }
        return grid.GrowToCover(tiles) | moved;
    }
}

#endif
