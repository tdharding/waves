using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Live rebuilds for what only GENERATE used to build: the freestanding structures, outposts,
/// whirlpools and fish bowl towers, the level's own settings (water, boat start, camera,
/// whirlpool depth and swirl — what the InteriorLevel on INTERIOR carries), and every wall and
/// pipe when the water they stand in moves.
///
/// A few times a second each piece is read off the data (with the presets it is built from), and
/// a piece that is new, changed or gone is built again on its own once the edits have settled for
/// Settings &gt; Editing &gt; Rebuild Delay — wherever the edit was made: placing, dragging, the
/// panel, group edits, Delete, undo and redo. Under Lock Generate it goes on the Changes list
/// instead, as walls and pipes do.
///
/// Only once the interior has been generated into its own scene (INTERIOR is there). The scene
/// just follows the data, so these rebuilds put nothing on the undo list.
/// </summary>
public partial class InternalEnvironmentDesigner
{
    private const string StructureKind = "RebuildStructure";
    private const string OutpostKind   = "RebuildOutpost";
    private const string WhirlpoolKind = "RebuildWhirlpool";
    private const string FishBowlKind  = "RebuildFishBowl";
    private const string LevelKind     = "ApplyLevel";
    private const string WaterKey      = "Water|";   // the walls' and pipes' frame

    // "<kind>|<id>" → what it was last built from. Null until the first look.
    private Dictionary<string, string> _liveBuiltFrom;
    private Object                     _liveBuiltOf;
    private Dictionary<string, string> _liveLastSeen;
    private double                     _liveNextCheckAt, _liveDueAt;

    /// <summary>The end of GENERATE: everything is as built — taken at the next look.</summary>
    private void RememberLiveBuilt()
    {
        _liveBuiltFrom = null;
        _liveLastSeen  = null;
    }

    /// <summary>A few times a second: builds again whatever changed since it was built.</summary>
    private void CheckLiveRebuilds()
    {
        if (_data == null || EditorApplication.isPlaying || !LinkedSceneIsOpen) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _liveNextCheckAt) return;
        _liveNextCheckAt = now + 0.25;

        var root = GameObject.Find(RootName);
        if (root == null) return;   // not generated yet: GENERATE builds it all first

        var sigs = ReadLiveSignatures();
        if (_liveBuiltFrom == null || _liveBuiltOf != _data)
        {
            // First look (or another interior): the scene is taken as built from the data as it is.
            _liveBuiltFrom = sigs;
            _liveBuiltOf   = _data;
            _liveLastSeen  = null;
            return;
        }

        var changed = new List<string>();
        foreach (var kv in sigs)
            if (!_liveBuiltFrom.TryGetValue(kv.Key, out string was) || was != kv.Value) changed.Add(kv.Key);
        foreach (var key in _liveBuiltFrom.Keys)
            if (!sigs.ContainsKey(key)) changed.Add(key);
        if (changed.Count == 0) { _liveLastSeen = null; return; }

        // Wait for the edits to settle, so a drag or a slider doesn't rebuild every step.
        if (_liveLastSeen == null || !SameSignatures(_liveLastSeen, sigs))
        {
            _liveLastSeen = sigs;
            _liveDueAt    = now + Mathf.Max(0.05f, LevelSelectDesignerSettings.RebuildDelay);
            return;
        }
        if (now < _liveDueAt || IsSelectDragging || GUIUtility.hotControl != 0) return;

        Debug.Log($"[Interior Designer] [LiveRebuildDbg] rebuilding {changed.Count}: {string.Join(", ", changed)}");
        foreach (string key in changed)
        {
            try { RebuildLive(key); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            if (sigs.TryGetValue(key, out string sig)) _liveBuiltFrom[key] = sig;
            else                                       _liveBuiltFrom.Remove(key);
        }
        _liveLastSeen = null;
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(root.scene);
        SceneView.RepaintAll();
        Repaint();
    }

    private static bool SameSignatures(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var kv in a)
            if (!b.TryGetValue(kv.Key, out string v) || v != kv.Value) return false;
        return true;
    }

    // ─────────────────────────────────────────────
    // WHAT EACH IS BUILT FROM
    // ─────────────────────────────────────────────

    private static string Json(Object o) => o != null ? EditorJsonUtility.ToJson(o) : "";
    private static string Ref(Object o)  => o != null ? AssetDatabase.GetAssetPath(o) + "#" + o.name : "";

    private Dictionary<string, string> ReadLiveSignatures()
    {
        var sigs = new Dictionary<string, string>();

        // What every piece stands in and is shaded by.
        string pieces = $"{_data.waterlineY:F4}|{_data.depthBelowWater:F4}|{Ref(_data.stoneMaterial)}|" +
                        $"{Ref(_data.outpostMaterial)}|{Json(_data.structurePreset)}";

        foreach (var s in _data.structures)
            if (s != null && !string.IsNullOrEmpty(s.structureId))
                sigs[StructureKind + "|" + s.structureId] = pieces + JsonUtility.ToJson(s) + Json(s.towerPreset);

        foreach (var o in _data.outposts)
            if (o != null && !string.IsNullOrEmpty(o.outpostId))
                sigs[OutpostKind + "|" + o.outpostId] = pieces + JsonUtility.ToJson(o) + Json(o.preset)
                                                      + (o.preset != null ? Json(o.preset.towerPreset) : "");

        // Only the first ones the water shows are built.
        int count = Mathf.Min(_data.whirlpools.Count, InteriorDesignerData.MaxWhirlpools);
        for (int i = 0; i < count; i++)
        {
            var w = _data.whirlpools[i];
            if (w != null && !string.IsNullOrEmpty(w.whirlpoolId))
                sigs[WhirlpoolKind + "|" + w.whirlpoolId] = $"{_data.waterlineY:F4}" + JsonUtility.ToJson(w);
        }

        foreach (var f in _data.fishBowls)
            if (f != null && !string.IsNullOrEmpty(f.fishBowlId))
                sigs[FishBowlKind + "|" + f.fishBowlId] = pieces + JsonUtility.ToJson(f) + Json(f.preset);

        // The level's own settings, and the outer wall the water is sized to.
        var outer = _data.OuterWall;
        sigs[LevelKind + "|"] = $"{_data.waterlineY:F4}|{Ref(_data.wavePreset)}|{Ref(_data.structurePreset)}|" +
                                $"{Ref(_data.cameraProfile)}|{_data.boatStart:F4}|{_data.boatHeading:F4}|" +
                                $"{_data.whirlpoolDepth:F4}|{_data.whirlpoolSwirl:F4}|" +
                                (outer != null ? JsonUtility.ToJson(outer) : "");

        // The walls' and pipes' frame: their own edits rebuild them already.
        sigs[WaterKey] = $"{_data.waterlineY:F4}|{_data.depthBelowWater:F4}|{Ref(_data.stoneMaterial)}";

        return sigs;
    }

    // ─────────────────────────────────────────────
    // BUILDING ONE
    // ─────────────────────────────────────────────

    /// <summary>Builds one piece again from the data as it stands — or takes it away when it is gone.</summary>
    private void RebuildLive(string key)
    {
        if (key == WaterKey)
        {
            // Each goes through Lock Generate on its own.
            foreach (var wall in _data.walls) if (wall != null) RebuildWall(wall);
            foreach (var pipe in _data.pipes) if (pipe != null) RebuildPipe(pipe);
            return;
        }

        int    bar  = key.IndexOf('|');
        string kind = key.Substring(0, bar);
        string id   = key.Substring(bar + 1);
        RebuildPiece(kind, id);
    }

    /// <summary>One piece built again on its own (also Generate Ticked's, for an entry held by the lock).</summary>
    private void RebuildPiece(string kind, string id)
    {
        if (!CanBuildWallsLive) return;
        if (HeldByGenerateLock(kind, id)) return;

        var root = GameObject.Find(RootName);
        if (root == null) return;

        _buildingLive = true;
        try
        {
            switch (kind)
            {
                case StructureKind:
                {
                    var    s    = _data.structures.Find(x => x != null && x.structureId == id);
                    string name = $"Structure_{Sanitise(id)}";
                    var    parent = ClearPiece(root, StructuresChild, name);
                    if (s != null) BuildStructure(s, parent);
                    else           DeletePieceMeshes(name);
                    break;
                }
                case OutpostKind:
                {
                    var    o    = _data.outposts.Find(x => x != null && x.outpostId == id);
                    string name = $"Outpost_{Sanitise(id)}";
                    var    parent = ClearPiece(root, OutpostsChild, name);
                    if (o != null && o.preset != null) BuildOutpost(o, parent);
                    else                               DeletePieceMeshes(name);
                    break;
                }
                case WhirlpoolKind:
                {
                    int    i    = _data.whirlpools.FindIndex(x => x != null && x.whirlpoolId == id);
                    var    parent = ClearPiece(root, WhirlpoolsChild, $"Whirlpool_{Sanitise(id)}");
                    if (i >= 0 && i < InteriorDesignerData.MaxWhirlpools) BuildWhirlpool(_data.whirlpools[i], parent);
                    break;
                }
                case FishBowlKind:
                {
                    var    f    = _data.fishBowls.Find(x => x != null && x.fishBowlId == id);
                    string name = $"FishBowlTower_{Sanitise(id)}";
                    var    parent = ClearPiece(root, FishBowlsChild, name);
                    if (f != null && f.preset != null) BuildFishBowl(f, parent);
                    else                               DeletePieceMeshes(name, name + "_Bowl");
                    break;
                }
                case LevelKind:
                    ApplyLevelLive(root);
                    break;
            }
        }
        finally { _buildingLive = false; }

        EditorSceneManager.MarkSceneDirty(root.scene);
    }

    /// <summary>The piece's group under INTERIOR (made if missing), with the piece's old object taken out of it.</summary>
    private GameObject ClearPiece(GameObject root, string group, string name)
    {
        var parent = Group(root, group);
        for (int i = parent.transform.childCount - 1; i >= 0; i--)
        {
            var child = parent.transform.GetChild(i);
            if (child.name == name) DestroyImmediate(child.gameObject);
        }
        return parent;
    }

    // A piece deleted: its meshes leave the interior's folder too, as GENERATE's clean-up would.
    private void DeletePieceMeshes(params string[] names)
    {
        foreach (string name in names)
        {
            string path = $"{MeshFolder}/{Sanitise(name)}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        }
    }

    /// <summary>The InteriorLevel on INTERIOR filled again, and the water laid out to it.</summary>
    private void ApplyLevelLive(GameObject root)
    {
        var level = root.GetComponent<InteriorLevel>();
        if (level == null) return;   // GENERATE puts it there

        FillLevel(level, Group(root, WhirlpoolsChild).transform);
        EditorUtility.SetDirty(level);

        var wavePlane = FindWavePlane();
        if (wavePlane != null)
        {
            level.ApplyWater(wavePlane);
            EditorUtility.SetDirty(wavePlane.transform);
        }
    }

    // The group under INTERIOR as it stands (made if missing).
    private static GameObject Group(GameObject root, string name)
    {
        var t = root.transform.Find(name);
        if (t != null) return t.gameObject;
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        return go;
    }

    /// <summary>
    /// Complexity counts changed (DesignerCore/ComplexityCoreModule.cs): the structures and
    /// outposts — and for lollipop towers the fish bowl towers — are built again one by one, each
    /// through Lock Generate on its own. Walls and pipes are the core's own.
    /// </summary>
    protected override bool RebuildForComplexity(ComplexityKind kind)
    {
        switch (kind)
        {
            case ComplexityKind.Walls:
            case ComplexityKind.Pipes:
                return true;

            case ComplexityKind.LollipopTowers:
            case ComplexityKind.RoundStructures:
            case ComplexityKind.Outposts:
                foreach (var s in _data.structures.ToArray())
                    if (s != null && !string.IsNullOrEmpty(s.structureId)) RebuildPiece(StructureKind, s.structureId);
                foreach (var o in _data.outposts.ToArray())
                    if (o != null && !string.IsNullOrEmpty(o.outpostId)) RebuildPiece(OutpostKind, o.outpostId);
                if (kind == ComplexityKind.LollipopTowers)
                    foreach (var f in _data.fishBowls.ToArray())
                        if (f != null && !string.IsNullOrEmpty(f.fishBowlId)) RebuildPiece(FishBowlKind, f.fishBowlId);
                AssetDatabase.SaveAssets();
                return true;

            case ComplexityKind.SoulFishBowls:
                foreach (var f in _data.fishBowls.ToArray())
                    if (f != null && !string.IsNullOrEmpty(f.fishBowlId)) RebuildPiece(FishBowlKind, f.fishBowlId);
                AssetDatabase.SaveAssets();
                return true;
        }
        return false;
    }

    // ─────────────────────────────────────────────
    // THE CHANGES LIST (Lock Generate)
    // ─────────────────────────────────────────────

    private static readonly Dictionary<string, (string group, int order)> LiveHeldKinds = new()
    {
        { StructureKind, ("Structures",       9) },
        { OutpostKind,   ("Outposts",         9) },
        { WhirlpoolKind, ("Whirlpools",       9) },
        { FishBowlKind,  ("Fish Bowl Towers", 9) },
        { LevelKind,     ("Level",           10) },
    };

    private string LiveHeldLabel(string kind, string id)
    {
        switch (kind)
        {
            case StructureKind: return "Structure " + id + (_data.structures.Exists(x => x != null && x.structureId == id) ? "" : " (deleted)");
            case OutpostKind:   return "Outpost "   + id + (_data.outposts.Exists(x => x != null && x.outpostId == id)     ? "" : " (deleted)");
            case WhirlpoolKind: return "Whirlpool " + id + (_data.whirlpools.Exists(x => x != null && x.whirlpoolId == id) ? "" : " (deleted)");
            case FishBowlKind:  return "Fish Bowl Tower " + id + (_data.fishBowls.Exists(x => x != null && x.fishBowlId == id) ? "" : " (deleted)");
            case LevelKind:     return "Water, boat start and camera";
        }
        return kind;
    }
}

#endif
