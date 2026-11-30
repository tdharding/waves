using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The Cameras tab on the mode bar: every camera in the scene, in the left panel alone — each node's
/// Camera Influence camera, then each camera sequence preset with the shot cameras it films. Every row has
/// Ping (selects it and flashes it in the Hierarchy) and Cm View (opens it in the Cinemachine View); its
/// name folds out the settings it already has elsewhere: the node row's Camera Influence section, or the
/// Shot Camera panel (Ping in Camera Sequence, Clamp). One open at a time.
/// </summary>
public partial class LevelDesigner
{
    // "influence|<node id>" or "shot|<preset name>|<camera link>" — the row folded out, if any.
    private string _camerasTabOpen;

    private void DrawCamerasPanel()
    {
        RefreshShotCameras();

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Cameras", EditorStyles.boldLabel);

        DrawInfluenceCameraRows();
        EditorGUILayout.Space(8);
        DrawSequenceCameraRows();
    }

    // ── Camera Influence ──────────────────────────────────────────

    private void DrawInfluenceCameraRows()
    {
        var parent  = FindParent(CameraInfluencesParent);
        var cameras = parent != null
            ? parent.GetComponentsInChildren<LevelSelectCameraInfluence>(true)
                    .Where(c => c != null && _data.nodes.Exists(n => n != null && n.id == c.nodeId)).ToList()
            : new List<LevelSelectCameraInfluence>();

        EditorGUILayout.LabelField($"Camera Influence ({cameras.Count})", EditorStyles.boldLabel);
        if (cameras.Count == 0)
        {
            EditorGUILayout.LabelField("None — switch Camera Influence on in a node's row.", EditorStyles.wordWrappedMiniLabel);
            return;
        }

        foreach (var camera in cameras)
        {
            var    node  = _data.nodes.Find(n => n != null && n.id == camera.nodeId);
            string key   = "influence|" + camera.nodeId;
            string mode  = node.cameraInfluenceMode == LevelSelectCameraInfluence.Mode.Cut ? "Cut" : "Influence";
            string label = $"{NodeLabel(node.id)} · {mode}" + (node.cameraInfluence ? "" : " (off)");

            if (DrawCameraRow(key, label, camera.gameObject, () => CinemachineViewWindow.Watch(camera.GetComponent<CinemachineCamera>()),
                              new List<string> { node.id }))
            {
                EditorGUI.indentLevel++;
                DrawNodeCameraInfluence(node.id);
                EditorGUI.indentLevel--;
                EditorGUILayout.Space(4);
            }
        }
    }

    // ── Camera Sequences ──────────────────────────────────────────

    private void DrawSequenceCameraRows()
    {
        var presets = _shotCameraPresets.Where(p => p != null).OrderBy(p => p.name).ToList();
        EditorGUILayout.LabelField($"Camera Sequences ({presets.Count})", EditorStyles.boldLabel);
        if (presets.Count == 0)
        {
            EditorGUILayout.LabelField("None — presets are kept in " + CameraSequencePresetIO.Folder + ".",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }

        var sequence = FindAnyObjectByType<CameraSequence>();
        foreach (var preset in presets)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(preset.name, EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                    if (GUILayout.Button(new GUIContent("Open", "Opens the Camera Sequence storyboard on this preset, " +
                            "loading it there if another preset is active (asks first about unsaved changes)."),
                            EditorStyles.miniButton, GUILayout.Width(50f)))
                    {
                        CameraSequenceWindow.OpenPresetFromDesigner(preset);
                        GUIUtility.ExitGUI();
                    }
            }

            // Each camera once, in the order the preset first uses it, with the shots it films.
            var links = new List<string>();
            var shots = new Dictionary<string, List<int>>();
            for (int i = 0; i < preset.shots.Count; i++)
            {
                string link = preset.shots[i]?.cameraLink;
                if (string.IsNullOrEmpty(link)) continue;
                if (!shots.TryGetValue(link, out var list)) { shots[link] = list = new List<int>(); links.Add(link); }
                list.Add(i + 1);
            }

            EditorGUI.indentLevel++;
            bool any = false;
            foreach (string link in links)
            {
                var cam = _shotCameras.Find(c => c.link == link);
                if (cam?.transform == null) continue;
                any = true;

                string key   = $"shot|{preset.name}|{link}";
                string label = $"Shot {string.Join(", ", shots[link])} · {cam.transform.name}";
                var    vcam  = cam.transform.GetComponent<CinemachineCamera>();
                bool   open  = DrawCameraRow(key, label, cam.transform.gameObject, () => WatchSequenceCamera(sequence, preset, vcam),
                                             SequenceCameraNodes(preset, link));
                if (open)
                {
                    _selectedShotCamera = link;   // what the Shot Camera panel's Clamp edits
                    EditorGUI.indentLevel++;
                    DrawShotCameraSettings(cam);
                    EditorGUI.indentLevel--;
                    EditorGUILayout.Space(4);
                }
            }
            if (!any) EditorGUILayout.LabelField("No shot cameras in this scene.", EditorStyles.miniLabel);
            EditorGUI.indentLevel--;
            EditorGUILayout.Space(2);
        }
    }

    // The storyboard's own route when the scene's sequence holds this preset (the shot's card comes with it), else
    // the camera on its own.
    private static void WatchSequenceCamera(CameraSequence sequence, CameraSequencePreset preset, CinemachineCamera vcam)
    {
        int index = sequence != null && sequence.preset == preset ? sequence.shots.FindIndex(s => s != null && s.camera == vcam) : -1;
        if (index >= 0) CinemachineViewWindow.WatchShot(sequence, index);
        else            CinemachineViewWindow.Watch(vcam);
    }

    // ── One row ───────────────────────────────────────────────────

    // The nodes a sequence's shot camera belongs to: every node, soul juice tank and locked door (its arena's node)
    // whose cinematic plays this preset, and the river node the camera is clamped to.
    private List<string> SequenceCameraNodes(CameraSequencePreset preset, string link)
    {
        var ids = new List<string>();
        foreach (var node in _data.nodes)
            if (node != null && node.cinematicTrigger && node.cinematicPreset == preset) ids.Add(node.id);
        foreach (var pool in TowerCinematicPools())
            if (pool.towerCinematicPreset == preset) ids.Add(pool.nodeId);
        foreach (var (arena, doorLock) in DoorUnlockCinematics())
            if (doorLock.unlockCinematicPreset == preset) ids.Add(arena.nodeId);
        var clamp = ClampFor(link);
        if (clamp != null && clamp.on && clamp.target == LevelSelectDesignerData.ClampTarget.Node && !string.IsNullOrEmpty(clamp.targetId))
            ids.Add(clamp.targetId);
        return ids.Distinct().ToList();
    }

    /// <summary>A camera's row: ▸/▾ name (folds its settings out), Ping, Map and Cm View. True while folded out.</summary>
    private bool DrawCameraRow(string key, string label, GameObject go, System.Action watch, List<string> nodeIds)
    {
        bool open = _camerasTabOpen == key;
        using (var row = BeginPanelRow(EditorGUI.indentLevel * 15f))
        {
            if (row.FillButton((open ? "▾ " : "▸ ") + label, EditorStyles.label, reserve: 156))
            {
                _camerasTabOpen = open ? null : key;
                if (open || !key.StartsWith("shot|")) _selectedShotCamera = null;
                _clampPicking = false;
                GUI.FocusControl(null);
                open = !open;
            }
            if (row.Button(new GUIContent("Ping", "Selects this camera and flashes it in the Hierarchy."), EditorStyles.miniButton, 44))
            {
                Selection.activeGameObject = go;
                EditorGUIUtility.PingObject(go);
            }
            bool pinged = _canvasPings.ContainsKey(key);
            if (pinged) _canvasPings[key] = nodeIds;   // kept up to date while it is on
            var  prevBg = GUI.backgroundColor;
            if (pinged) GUI.backgroundColor = CanvasPingColour;
            using (new EditorGUI.DisabledScope(!pinged && nodeIds.Count == 0))
                if (row.Button(new GUIContent("Map", nodeIds.Count == 0
                        ? "This camera isn't attached to a node."
                        : "Rings the node this camera is attached to on the map. Click again to take the ring off."),
                        EditorStyles.miniButton, 40))
                {
                    if (pinged) _canvasPings.Remove(key);
                    else        _canvasPings[key] = nodeIds;
                    Repaint();
                }
            GUI.backgroundColor = prevBg;
            if (row.Button(new GUIContent("Cm View", "Shows this camera's view, with its settings, in the Cinemachine View window."),
                           EditorStyles.miniButton, 60))
            {
                Selection.activeGameObject = go;
                watch();
                GUIUtility.ExitGUI();
            }
        }
        return open;
    }

    // ── Map ping ──────────────────────────────────────────────────

    // Rows whose Map button is on (row key → the nodes it rings). Shown while the Cameras tab is open.
    private readonly Dictionary<string, List<string>> _canvasPings = new();

    // The Map button's colour while it is on, and its ring's — the same light blue as a lit Add button.
    private static readonly Color CanvasPingColour = new Color(0.55f, 0.8f, 1f);

    /// <summary>A ring round every node a Map button is on for, just outside the selected-node ring.</summary>
    private void DrawCanvasPings()
    {
        if (Event.current.type != EventType.Repaint || _mode != DesignerMode.Cameras || _canvasPings.Count == 0) return;

        float radius = LevelSelectDesignerSettings.NodeSelRingSize + LevelSelectDesignerSettings.NodeSelRingWidth + 3f;
        Handles.color = CanvasPingColour;
        foreach (string id in _canvasPings.Values.SelectMany(ids => ids).Distinct())
        {
            var node = _data.nodes.Find(n => n != null && n.id == id);
            if (node != null) DrawThickCircle(WorldToCanvas(node.worldPosition), radius, LevelSelectDesignerSettings.NodeSelRingWidth);
        }
        Handles.color = Color.white;
    }
}

#endif
