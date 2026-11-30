using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// River archways — a pillar on the rim either side of the river, joined over the water by a
/// round arch (see <see cref="LevelSelectDesignerData.DesignerArchway"/>). Added with Add Archway
/// on a node; its arch height, thickness, pillar width, arch depth, offset along the river and
/// curved corners are set in the node's panel. It can stand on the nodes a rim node can, and on either end of a river.
///
/// Built by <see cref="RiverMeshBuilder.BuildWalkways"/> into the same piece as the walkways
/// beside each run, in the river material, so it is rebuilt whenever they are.
/// </summary>
public partial class LevelDesigner
{
    // ─────────────────────────────────────────────
    // WHERE ONE CAN GO
    // ─────────────────────────────────────────────

    /// <summary>
    /// Whether a river can carry an archway at a node: either end of it, or anywhere a rim node
    /// can go.
    /// </summary>
    private bool CanHoldArchway(LevelSelectDesignerData.DesignerPath path, string nodeId,
                                out string why)
    {
        why = null;
        if (path == null || path.nodeIds.Count < 2) { why = "Archways need a river."; return false; }

        int at = path.nodeIds.IndexOf(nodeId);
        if (at < 0) { why = "Node not found on this river."; return false; }
        if (at == 0 || at == path.nodeIds.Count - 1) return true;

        bool ok = CanHoldRimNode(nodeId, out why);
        if (!ok && why != null) why = why.Replace("Rim nodes", "Archways");
        return ok;
    }

    // ─────────────────────────────────────────────
    // ADDING
    // ─────────────────────────────────────────────

    // Add Archway / Remove Archway is in a node's Add ▾ menu (NodeAddMenu.cs).
    private void ToggleArchwayAt(LevelSelectDesignerData.DesignerPath path, string nodeId)
    {
        Undo.RecordObject(_data, "Toggle Archway");
        _data.archways ??= new List<LevelSelectDesignerData.DesignerArchway>();

        var archway = _data.ArchwayAt(nodeId, path.pathId);
        if (archway != null) _data.archways.Remove(archway);
        else _data.archways.Add(new LevelSelectDesignerData.DesignerArchway
                                { nodeId = nodeId, pathId = path.pathId });

        MarkDirty();
        string pathId = path.pathId;
        RebuildAfterTowerEdit("Archway:" + pathId, () => RebuildWalkwaysOnPath(pathId, false));
        Repaint();
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// The selected node's archways — one per river through it, which is only ever more than one
    /// at an end shared by several rivers.
    /// </summary>
    private void DrawSelectedArchwayProps()
    {
        if (string.IsNullOrEmpty(_selectedNodeId) || _data.archways == null) return;

        foreach (var archway in _data.archways.Where(a => a != null && a.nodeId == _selectedNodeId)
                                              .ToList())
        {
            var path = _data.paths.Find(p => p.pathId == archway.pathId);
            if (path == null) continue;

            EditorGUILayout.Space(6);
            bool shared = _data.paths.Count(p => p.nodeIds.Contains(_selectedNodeId)) > 1;
            string archNodeId = archway.nodeId, archPathId = archway.pathId;
            AdditionHeading(shared ? $"Archway — {path.segmentId}" : "Archway", "Remove this archway.", () =>
            {
                var onPath = _data.paths.Find(p => p.pathId == archPathId);
                if (onPath != null && _data.ArchwayAt(archNodeId, archPathId) != null)
                    ToggleArchwayAt(onPath, archNodeId);
            });

            if (!CanHoldArchway(path, _selectedNodeId, out string why))
            {
                EditorGUILayout.LabelField(why, EditorStyles.miniLabel);
                continue;
            }

            string pathId = path.pathId;
            DrawArchwayPresetRow(archway, pathId);

            EditorGUI.BeginChangeCheck();
            ArchwaySettings shape;
            if (archway.archwayPreset != null)
            {
                using (new EditorGUI.DisabledScope(true))
                    DrawArchwaySettingsFields(ArchwaySettings.Of(archway));
                EditorGUILayout.LabelField("Set in the preset — Edit changes every archway using it.",
                                           EditorStyles.wordWrappedMiniLabel);
                shape = null;
            }
            else
                shape = DrawArchwaySettingsFields(ArchwaySettings.Of(archway));

            float offsetAlong = EditorGUILayout.FloatField(
                new GUIContent("Offset Along", "Moves the archway along the river from its node — " +
                                               "the way the path was drawn when positive, back when " +
                                               "negative. It stays on the river."),
                archway.offsetAlong);
            bool occlusion = archway.occlusion;
            var  occlusionStyle = archway.occlusionStyle;
            OcclusionField(ref occlusion, ref occlusionStyle);

            bool gate = EditorGUILayout.Toggle(
                new GUIContent("Gate", "Fills the opening with a gate — the soul fish pools' white grid — " +
                                       "until a gate puzzle opens it. Pick it in a puzzle screen's Opens Gate."),
                archway.gate);
            float gateDrop        = archway.gateDrop;
            var   gatePreset      = archway.gatePreset;
            bool  gateBlocksBoat  = archway.gateBlocksBoat;
            bool  gateBlocksSouls = archway.gateBlocksSouls;
            if (gate)
            {
                EditorGUI.indentLevel++;
                var heldGate = gatePreset;
                gatePreset = DrawPresetRow(
                    new GUIContent("Gate Look", "The doorway preset whose Gate settings the gate wears, from " +
                                                DoorwayTuner.Folder + ". None: the gate material's own look."),
                    gatePreset, DoorwayTuner.Folder, "Doorway", () => CopyOfPreset(heldGate),
                    key: "ArchwayGate|" + archway.nodeId + "|" + archway.pathId);
                gateDrop = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Gate Drop", "How far below the water surface the gate's foot goes, so " +
                                                "nothing swims under it."),
                    gateDrop));
                gateBlocksBoat = EditorGUILayout.Toggle(
                    new GUIContent("Blocks Boat", "The gate stops the boat until it is opened."),
                    gateBlocksBoat);
                gateBlocksSouls = EditorGUILayout.Toggle(
                    new GUIContent("Blocks Souls", "The gate stops the soul juice and its fish on any soul " +
                                                   "path through the archway until it is opened."),
                    gateBlocksSouls);
                EditorGUI.indentLevel--;
            }
            if (!EditorGUI.EndChangeCheck()) continue;

            Undo.RecordObject(_data, "Edit Archway");
            shape?.ApplyTo(archway);
            archway.offsetAlong     = offsetAlong;
            archway.occlusion       = occlusion;
            archway.occlusionStyle  = occlusionStyle;
            archway.gate            = gate;
            archway.gateDrop        = gateDrop;
            archway.gatePreset      = gatePreset;
            archway.gateBlocksBoat  = gateBlocksBoat;
            archway.gateBlocksSouls = gateBlocksSouls;

            MarkDirty();
            RebuildAfterTowerEdit("Archway:" + pathId, () => RebuildWalkwaysOnPath(pathId, false));
            Repaint();
        }
    }

    internal const string ArchwayPresetFolder = "Assets/ScriptsData/DataScripts/ArchwayPresets";

    /// <summary>
    /// The archway's preset — pick one to put its shape on this archway, Edit to open it in the
    /// preset editor (every archway using it changes with it), or New to save this archway's shape
    /// as one. Offset Along and Occlusion stay with the archway.
    /// </summary>
    private void DrawArchwayPresetRow(LevelSelectDesignerData.DesignerArchway archway, string pathId)
    {
        var picked = LevelSelectPresetEditorWindow.DrawPresetLink(
            new GUIContent("Archway Preset", "The archway presets kept in " + ArchwayPresetFolder +
                                             ". Picking one puts its shape on this archway; Edit changes it."),
            archway.archwayPreset, ArchwayPresetFolder, "Archway",
            () =>
            {
                var made = CreateInstance<ArchwayPreset>();
                made.CopyFrom(ArchwaySettings.Of(archway));
                return made;
            },
            made =>
            {
                if (_data == null) return;
                Undo.RecordObject(_data, "New Archway Preset");
                archway.archwayPreset = made;
                MarkDirty();
                Repaint();
            });

        if (picked == archway.archwayPreset) return;

        Undo.RecordObject(_data, "Load Archway Preset");
        archway.archwayPreset = picked;
        if (picked != null) picked.Build().ApplyTo(archway);
        MarkDirty();
        GUI.FocusControl(null);
        RebuildAfterTowerEdit("Archway:" + pathId, () => RebuildWalkwaysOnPath(pathId, false));
    }

    /// <summary>
    /// An archway's shape fields. Hands back an edited copy, so the caller writes it only inside
    /// its own change check.
    /// </summary>
    internal static ArchwaySettings DrawArchwaySettingsFields(ArchwaySettings settings)
    {
        var edited = (settings ?? new ArchwaySettings()).Clone();
        edited.archHeight = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Arch Height", "How high the top of the opening is above the rim."),
            edited.archHeight));
        edited.thickness = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "How deep the archway is, along the river."),
            edited.thickness));
        edited.pillarWidth = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Pillar Width", "How far each pillar reaches out from the " +
                                           "channel's edge, over the rim."),
            edited.pillarWidth));
        edited.archDepth = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Arch Depth", "How much stone stands above the top of the opening."),
            edited.archDepth));
        edited.curvedCorners = EditorGUILayout.Toggle(
            new GUIContent("Curved Corners", "Rounds off the archway's two top outer corners."),
            edited.curvedCorners);
        if (edited.curvedCorners)
        {
            EditorGUI.indentLevel++;
            edited.cornerRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Corner Radius", "How far round each curved corner reaches — " +
                                                "kept within the stone beside and above the " +
                                                "opening."),
                edited.cornerRadius));
            EditorGUI.indentLevel--;
        }
        return edited;
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Each archway from above: the span over the drawn path at its node, and a pillar either
    /// side of it. Drawn against the drawn path, which is close to the run but not on it.
    /// </summary>
    private void DrawArchways()
    {
        if (Event.current.type != EventType.Repaint || _data.archways == null ||
            _data.archways.Count == 0)
            return;

        foreach (var archway in _data.archways)
        {
            if (archway == null) continue;
            var path = _data.paths.Find(p => p.pathId == archway.pathId);
            if (path == null || path.nodeIds.Count < 2) continue;

            int index = path.nodeIds.IndexOf(archway.nodeId);
            if (index < 0) continue;

            var     profile = _data.ProfileFor(path.riverName);
            Vector3 right   = DrawnRightAt(path, index);
            Vector3 along   = Vector3.Cross(right, Vector3.up);
            Vector3 at      = _data.NodeWorldPosition(archway.nodeId) + along * archway.offsetAlong;

            float hw    = Mathf.Max(archway.thickness, 0.005f) * 0.5f;
            float inner = InnerWidthAtNode(profile, archway.nodeId) * 0.5f;
            float reach = inner + Mathf.Max(archway.pillarWidth, 0.005f);

            void Band(float from, float to)
            {
                Handles.DrawAAConvexPolygon(
                    (Vector3)WorldToCanvas(at + right * from - along * hw),
                    (Vector3)WorldToCanvas(at + right * to   - along * hw),
                    (Vector3)WorldToCanvas(at + right * to   + along * hw),
                    (Vector3)WorldToCanvas(at + right * from + along * hw));
            }

            bool selected = archway.nodeId == _selectedNodeId;

            // The span over the water lighter than the pillars, so the opening reads at a glance.
            Handles.color = Faded(selected ? new Color(0.98f, 0.98f, 0.95f, 0.75f)
                                     : new Color(0.85f, 0.85f, 0.82f, 0.6f));
            Band(-inner, inner);

            Handles.color = Faded(selected ? new Color(0.8f, 0.8f, 0.77f, 0.9f)
                                     : new Color(0.62f, 0.62f, 0.6f, 0.85f));
            Band(-reach, -inner);
            Band(inner, reach);
        }
    }

    // ─────────────────────────────────────────────
    // BUILDING
    // ─────────────────────────────────────────────

    /// <summary>
    /// The archways across a run, as the builder takes them — in the run's own space. With
    /// <paramref name="occluded"/>, one entry per archway: a name for each ticked for Occlusion,
    /// null for the rest.
    /// </summary>
    private List<RiverMeshBuilder.Archway> ArchwaysFor(RiverRunMesh record, List<string> occluded = null,
        List<OcclusionStyle> occludedStyles = null, List<UnityEngine.Object> presets = null)
    {
        var archways = new List<RiverMeshBuilder.Archway>();
        if (record?.pathNodes == null || record.pathNodes.Count < 2 || _data.archways == null ||
            _data.archways.Count == 0)
            return archways;

        var path = _data.paths.Find(p => p.pathId == record.pathId);
        if (path == null) return archways;

        foreach (var node in record.pathNodes)
        {
            var archway = _data.ArchwayAt(node.nodeId, record.pathId);
            if (archway == null || !CanHoldArchway(path, node.nodeId, out _)) continue;

            archways.Add(new RiverMeshBuilder.Archway
            {
                at          = node.position,
                archHeight  = archway.archHeight,
                thickness   = archway.thickness,
                pillarWidth = archway.pillarWidth,
                archDepth   = archway.archDepth,
                offsetAlong = archway.offsetAlong,
                cornerRadius = archway.curvedCorners ? archway.cornerRadius : 0f,
            });
            occluded?.Add(archway.occlusion ? $"Archway_{SanitiseAssetName(node.nodeId)}" : null);
            occludedStyles?.Add(archway.occlusionStyle);
            presets?.Add(archway.archwayPreset);
        }
        return archways;
    }

    private const string ArchwayGatePrefix = "ArchwayGate_";

    /// <summary>
    /// The gates filling the openings of a run's archways ticked Gate — one object each under the
    /// run, built afresh whenever its walkways are, and taken away when the tick goes. A gate
    /// puzzle opens them by their id (<see cref="LevelSelectDesignerData.DesignerArchway.GateId"/>).
    /// </summary>
    private void RefreshArchwayGates(RiverRunMesh record, RiverProfile profile,
                                     List<Vector3> centres, List<Vector3> forwards)
    {
        if (record == null || string.IsNullOrEmpty(record.meshAssetName)) return;

        // Every old one goes; the meshes of those not built again go with them.
        var oldMeshes = new List<Mesh>();
        for (int i = record.transform.childCount - 1; i >= 0; i--)
        {
            var child = record.transform.GetChild(i);
            if (!child.name.StartsWith(ArchwayGatePrefix)) continue;
            var oldMesh = child.GetComponent<MeshFilter>()?.sharedMesh;
            if (oldMesh != null) oldMeshes.Add(oldMesh);
            var oldSlab = child.GetComponent<MeshCollider>()?.sharedMesh;
            if (oldSlab != null && oldSlab != oldMesh) oldMeshes.Add(oldSlab);
            Undo.DestroyObjectImmediate(child.gameObject);
        }

        var built = new HashSet<string>();
        var path  = _data.paths.Find(p => p.pathId == record.pathId);
        if (path != null && record.pathNodes != null && _data.archways != null)
        {
            string run = record.meshAssetName.Replace("RiverRun_", string.Empty);
            foreach (var node in record.pathNodes)
            {
                var archway = _data.ArchwayAt(node.nodeId, record.pathId);
                if (archway == null || !archway.gate || !CanHoldArchway(path, node.nodeId, out _)) continue;

                var arch = new RiverMeshBuilder.Archway
                {
                    at          = node.position,
                    archHeight  = archway.archHeight,
                    thickness   = archway.thickness,
                    pillarWidth = archway.pillarWidth,
                    archDepth   = archway.archDepth,
                    offsetAlong = archway.offsetAlong,
                };
                var gateMesh = RiverMeshBuilder.BuildArchwayGate(
                    profile, centres, forwards, MeshEdge, arch, _data.WaterSurfaceDrop + archway.gateDrop,
                    out Vector3 centre, out Vector3 along, out float halfWidth);
                if (gateMesh.vertexCount == 0) continue;

                string name = $"{ArchwayGatePrefix}{run}_{SanitiseAssetName(node.nodeId)}";
                var    mesh = SaveGeneratedMesh(name, gateMesh, archway.gatePreset);
                if (mesh == null) continue;
                built.Add(AssetDatabase.GetAssetPath(mesh));

                var go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, "Generate Archway Gate");
                go.transform.SetParent(record.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial    = SoulFishGateMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // A solid slab, not the flat gate itself: a flat sheet only stops the boat from
                // its front, and lets it through from behind.
                if (archway.gateBlocksBoat)
                {
                    var slab = SaveGeneratedMesh(name + "_Collider",
                        RiverMeshBuilder.BuildArchwayGateSlab(mesh, along, archway.thickness * 0.5f));
                    if (slab != null)
                    {
                        built.Add(AssetDatabase.GetAssetPath(slab));
                        var col = go.AddComponent<MeshCollider>();
                        col.sharedMesh = slab;
                        col.convex     = true;
                    }
                }

                var gate = go.AddComponent<LevelSelectSoulFishGate>();
                gate.poolNodeId     = archway.GateId;
                gate.preset         = archway.gatePreset;
                gate.blocksBoat     = archway.gateBlocksBoat;
                gate.blocksSouls    = archway.gateBlocksSouls;
                gate.acrossRiver    = true;
                gate.crossCentre    = centre;
                gate.crossAlong     = along;
                gate.crossHalfWidth = halfWidth;
            }
        }

        foreach (var oldMesh in oldMeshes)
        {
            string assetPath = AssetDatabase.GetAssetPath(oldMesh);
            if (!string.IsNullOrEmpty(assetPath) && !built.Contains(assetPath)) AssetDatabase.DeleteAsset(assetPath);
        }
    }

    /// <summary>
    /// A gate that stops the boat: its own shape as a collider, which the gate takes away once it
    /// is open.
    /// </summary>
    private static void AddGateCollider(GameObject go, Mesh mesh)
    {
        var col = go.AddComponent<MeshCollider>();
        col.convex     = false;
        col.sharedMesh = mesh;
    }

    /// <summary>
    /// Every gate a gate puzzle can open, by id, with the name shown for it: the Soul Fish Area
    /// pools' and the archways' ticked Gate.
    /// </summary>
    private List<(string id, string label)> AllGateChoices()
    {
        var list = new List<(string, string)>();
        foreach (var pool in _data.pools)
            if (pool != null && pool.soulFishArea)
                list.Add((pool.nodeId, "Pool " + NodeLabel(pool.nodeId).Replace('/', '-')));

        if (_data.archways != null)
            foreach (var archway in _data.archways)
            {
                if (archway == null || !archway.gate) continue;
                var    path  = _data.paths.Find(p => p.pathId == archway.pathId);
                string river = path != null ? $" ({path.segmentId})" : string.Empty;
                list.Add((archway.GateId, "Archway " + NodeLabel(archway.nodeId).Replace('/', '-') + river));
            }
        return list;
    }
}

#endif
