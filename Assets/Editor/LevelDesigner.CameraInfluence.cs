using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Camera Influence — per node (under Cinematic in the node row). Switching it on spawns a camera,
/// CameraInfluence_&lt;node&gt; under CAMERAINFLUENCES, standing where the follow camera would be
/// behind the boat at the node; Tweak in Cinemachine View opens it there to set by hand. A box
/// across the river at the node (the Audio box, run out to Length along the river) is where it
/// takes hold: Influence draws the follow camera towards it, Cut puts the view on it. See
/// <see cref="LevelSelectCameraInfluence"/> for the runtime.
///
/// The camera is pinned to its node, and the box and settings are written onto it from MarkDirty
/// and Generate. CAMERAINFLUENCES is never cleared — the cameras are set by hand — so switching the
/// toggle off only switches the camera off; it is removed when its node is.
///
/// While the node is selected with the toggle on, the box is drawn in the Scene view, in the Fog
/// Map's gizmo style.
/// </summary>
public partial class LevelDesigner
{
    private const string CameraInfluencesParent = "CAMERAINFLUENCES";

    private static readonly GUIContent[] InfluenceModeLabels = { new GUIContent("Influence"), new GUIContent("Cut") };
    private static readonly GUIContent[] InfluenceLookLabels = { new GUIContent("Follow Boat"), new GUIContent("Fixed") };
    private static readonly GUIContent[] InfluenceBlendLabels = { new GUIContent("Cut"), new GUIContent("Transition") };

    private static string InfluenceCameraName(string nodeId) => $"CameraInfluence_{SanitiseAssetName(nodeId)}";

    /// <summary>The node's influence camera, switched on or not.</summary>
    private static LevelSelectCameraInfluence FindInfluenceCamera(string nodeId)
    {
        var parent = FindParent(CameraInfluencesParent);
        var t      = parent != null ? parent.transform.Find(InfluenceCameraName(nodeId)) : null;
        return t != null ? t.GetComponent<LevelSelectCameraInfluence>() : null;
    }

    // The box across the river at the node, run out to the node's Length along it, its Box Width
    // across it (centred on the river) and stood up to its Box Height from the same bottom (below
    // the water), then lowered by its Box Drop, moved by its Offset Across / Along and turned about
    // its own centre by its Box Rotation.
    private bool TryInfluenceBox(LevelSelectDesignerData.DesignerNode node,
                                 out Vector3 centre, out Quaternion facing, out Vector3 size)
    {
        if (!TryMusicTriggerBox(node.id, out centre, out facing, out size)) return false;
        size.z = Mathf.Max(node.cameraInfluenceLength, 0.01f);
        if (node.cameraInfluenceBoxWidth > 0f) size.x = node.cameraInfluenceBoxWidth;
        if (node.cameraInfluenceBoxHeight > 0f)
        {
            float bottom = centre.y - size.y * 0.5f;
            size.y   = node.cameraInfluenceBoxHeight;
            centre.y = bottom + size.y * 0.5f;
        }
        centre.y -= node.cameraInfluenceBoxDrop;
        centre   += facing * new Vector3(node.cameraInfluenceBoxOffsetAcross, 0f, node.cameraInfluenceBoxOffsetAlong);
        facing   *= Quaternion.Euler(node.cameraInfluenceBoxRotation);
        return true;
    }

    /// <summary>
    /// A new camera for the node, standing where the follow camera would sit behind the boat at the
    /// node (looking down the river) with its lens. Kept switched off — the follow camera reads it.
    /// Length and Fade start from the river's width here.
    /// </summary>
    private LevelSelectCameraInfluence SpawnInfluenceCamera(LevelSelectDesignerData.DesignerNode node)
    {
        if (!TryMusicTriggerBox(node.id, out Vector3 centre, out Quaternion facing, out Vector3 box))
        {
            Debug.LogWarning($"[LevelSelectDesigner] Node {node.id} is not on a river — no Camera Influence camera made for it.");
            return null;
        }

        node.cameraInfluenceLength = box.x;
        node.cameraInfluenceFade   = box.x * 0.25f;
        node.cameraInfluenceBoxHeight = box.y;
        node.cameraInfluenceBoxWidth  = box.x;

        var follow = Object.FindAnyObjectByType<LevelSelectCameraController>();
        float distance = follow != null ? follow.followDistance : 8f;
        float height   = follow != null ? follow.followHeight   : 3f;
        float lift     = follow != null ? follow.followTargetVerticalOffset : 0f;

        // The boat sits on the water, WaterSurfaceDrop below the node on the rim top.
        Vector3 boat   = new Vector3(node.worldPosition.x, node.worldPosition.y - _data.WaterSurfaceDrop, node.worldPosition.z);
        Vector3 lookAt = boat + Vector3.up * lift;
        Vector3 down   = facing * Vector3.forward;
        Vector3 at     = lookAt - down * distance + Vector3.up * height;

        var parent = FindOrCreateParent(CameraInfluencesParent);
        var go     = new GameObject(InfluenceCameraName(node.id));
        Undo.RegisterCreatedObjectUndo(go, "Camera Influence");
        go.transform.SetParent(parent.transform, false);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(lookAt - at, Vector3.up));

        var cam = go.AddComponent<CinemachineCamera>();
        if (follow != null && follow.cam != null) cam.Lens = follow.cam.Lens;
        if (follow != null && follow.defaultVerticalFOV > 0f) cam.Lens.FieldOfView = follow.defaultVerticalFOV;
        cam.enabled = false;

        var influence = go.AddComponent<LevelSelectCameraInfluence>();
        influence.nodeId = node.id;
        node.cameraInfluencePinnedAt = node.worldPosition;
        return influence;
    }

    /// <summary>
    /// Every node's influence camera brought up to date: pinned to its node, its box and settings
    /// written on, switched on or off with the toggle, and removed with its node. Called from
    /// MarkDirty, in the same undo step as the edit, and from Generate (spawnMissing: a node with the
    /// toggle on whose camera has gone gets a fresh one).
    /// </summary>
    private void SyncCameraInfluences(bool spawnMissing = false)
    {
        if (_data == null) return;

        var parent = FindParent(CameraInfluencesParent);
        if (parent != null)
            foreach (var orphan in parent.GetComponentsInChildren<LevelSelectCameraInfluence>(true)
                         .Where(c => !_data.nodes.Exists(n => n != null && n.id == c.nodeId)).ToList())
                Undo.DestroyObjectImmediate(orphan.gameObject);

        // View Target points whose node is gone, or no longer uses one.
        if (parent != null)
        {
            var used = new HashSet<string>(_data.nodes.Where(n => n != null && n.cameraInfluenceViewPoint)
                                                      .Select(n => InfluenceViewPointName(n.id)));
            foreach (Transform child in parent.transform.Cast<Transform>().ToList())
                if (child.name.StartsWith("CameraInfluenceViewTarget_") && !used.Contains(child.name))
                    Undo.DestroyObjectImmediate(child.gameObject);
        }

        foreach (var node in _data.nodes)
        {
            if (node == null) continue;
            var influence = FindInfluenceCamera(node.id);
            if (influence == null && node.cameraInfluence && spawnMissing)
            {
                Undo.RecordObject(_data, "Camera Influence");
                influence = SpawnInfluenceCamera(node);
            }
            if (influence == null) continue;

            // Pinned: the node moved, the camera goes with it.
            Vector3 delta = node.worldPosition - node.cameraInfluencePinnedAt;
            if (delta.sqrMagnitude > 1e-10f)
            {
                Undo.RecordObject(_data, "Move Node");
                node.cameraInfluencePinnedAt = node.worldPosition;
                Undo.RecordObject(influence.transform, "Move Node");
                influence.transform.position += delta;
                // Its View Target point too.
                if (node.cameraInfluenceViewPoint)
                {
                    node.cameraInfluenceViewPointAt += delta;
                    var point = FindInfluenceViewPoint(node.id);
                    if (point != null)
                    {
                        Undo.RecordObject(point, "Move Node");
                        point.position += delta;
                    }
                }
            }
            SyncInfluenceViewPoint(node, influence);

            if (influence.gameObject.activeSelf != node.cameraInfluence)
            {
                Undo.RecordObject(influence.gameObject, "Camera Influence");
                influence.gameObject.SetActive(node.cameraInfluence);
            }

            WriteInfluenceSettings(node, influence);
        }
    }

    // The node's box and settings onto its camera — only when something differs, so MarkDirty
    // doesn't fill the undo step with nothing.
    private void WriteInfluenceSettings(LevelSelectDesignerData.DesignerNode node, LevelSelectCameraInfluence influence)
    {
        Vector3    centre = influence.boxCentre;
        Quaternion facing = influence.boxRotation;
        Vector3    size   = influence.boxSize;
        if (!TryInfluenceBox(node, out centre, out facing, out size))
            size = Vector3.zero;   // off every river: a box nothing is ever in

        bool same = influence.nodeId == node.id &&
                    influence.boxCentre == centre && influence.boxRotation == facing && influence.boxSize == size &&
                    influence.mode == node.cameraInfluenceMode &&
                    Mathf.Approximately(influence.fade,   node.cameraInfluenceFade)   &&
                    influence.priority == Mathf.Max(1, node.cameraInfluencePriority) &&
                    Mathf.Approximately(influence.height, node.cameraInfluenceHeight) &&
                    Mathf.Approximately(influence.across, node.cameraInfluenceAcross) &&
                    Mathf.Approximately(influence.aim,    node.cameraInfluenceAim)    &&
                    Mathf.Approximately(influence.lens,   node.cameraInfluenceLens)   &&
                    Mathf.Approximately(influence.distance, node.cameraInfluenceDistance) &&
                    influence.lookAt == node.cameraInfluenceLookAt &&
                    influence.blend  == node.cameraInfluenceBlend &&
                    Mathf.Approximately(influence.transitionTime, node.cameraInfluenceTransitionTime) &&
                    influence.overrideFogDistance == node.cameraInfluenceOverrideFog &&
                    Mathf.Approximately(influence.fogDistance, node.cameraInfluenceFogDistance) &&
                    influence.focusOnViewTarget == node.cameraInfluenceFocusOnViewTarget &&
                    influence.focusTrackBoat    == node.cameraInfluenceFocusTrackBoat &&
                    Mathf.Approximately(influence.blurDistance, node.cameraInfluenceBlurDistance);
        if (same) return;

        Undo.RecordObject(influence, "Camera Influence");
        influence.nodeId      = node.id;
        influence.boxCentre   = centre;
        influence.boxRotation = facing;
        influence.boxSize     = size;
        influence.mode        = node.cameraInfluenceMode;
        influence.fade        = node.cameraInfluenceFade;
        influence.priority    = Mathf.Max(1, node.cameraInfluencePriority);
        influence.height      = node.cameraInfluenceHeight;
        influence.across      = node.cameraInfluenceAcross;
        influence.aim         = node.cameraInfluenceAim;
        influence.lens        = node.cameraInfluenceLens;
        influence.distance    = node.cameraInfluenceDistance;
        influence.lookAt      = node.cameraInfluenceLookAt;
        influence.blend       = node.cameraInfluenceBlend;
        influence.transitionTime = node.cameraInfluenceTransitionTime;
        influence.overrideFogDistance = node.cameraInfluenceOverrideFog;
        influence.fogDistance         = node.cameraInfluenceFogDistance;
        influence.focusOnViewTarget   = node.cameraInfluenceFocusOnViewTarget;
        influence.focusTrackBoat      = node.cameraInfluenceFocusTrackBoat;
        influence.blurDistance        = node.cameraInfluenceBlurDistance;
        EditorUtility.SetDirty(influence);
    }

    // The node row's Camera Influence: the toggle, the mode and its settings, and the camera's tweak button.
    private void DrawNodeCameraInfluence(string nodeId)
    {
        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node == null) return;

        EditorGUILayout.Space(6);
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.ToggleLeft(new GUIContent("Camera Influence",
            "A camera set at this node, and a box across the river here. While the boat is in the box the " +
            "follow camera is drawn towards this one (Influence) or the view cuts to it (Cut). The boat " +
            "stays yours throughout; anchoring with Q cuts back to the ordinary camera."),
            node.cameraInfluence, EditorStyles.boldLabel);

        var   mode   = node.cameraInfluenceMode;
        float length = node.cameraInfluenceLength;
        float boxH   = node.cameraInfluenceBoxHeight;
        float boxW   = node.cameraInfluenceBoxWidth;
        float boxDrop = node.cameraInfluenceBoxDrop;
        float offAcross = node.cameraInfluenceBoxOffsetAcross;
        float offAlong  = node.cameraInfluenceBoxOffsetAlong;
        Vector3 boxRot  = node.cameraInfluenceBoxRotation;
        float fade   = node.cameraInfluenceFade;
        int   priority = Mathf.Max(1, node.cameraInfluencePriority);
        float height = node.cameraInfluenceHeight;
        float across = node.cameraInfluenceAcross;
        float aim    = node.cameraInfluenceAim;
        float lens   = node.cameraInfluenceLens;
        float dist   = node.cameraInfluenceDistance;
        var   look   = node.cameraInfluenceLookAt;
        var   blend  = node.cameraInfluenceBlend;
        float blendTime = node.cameraInfluenceTransitionTime;
        bool  fogOn  = node.cameraInfluenceOverrideFog;
        float fogDist = node.cameraInfluenceFogDistance;
        bool  focusOn = node.cameraInfluenceFocusOnViewTarget;
        bool  focusBoat = node.cameraInfluenceFocusTrackBoat;
        float blurDist  = node.cameraInfluenceBlurDistance;
        if (on)
        {
            EditorGUI.indentLevel++;
            mode = (LevelSelectCameraInfluence.Mode)EditorGUILayout.Popup(new GUIContent("Mode",
                "Influence: the follow camera is drawn towards this node's camera by the amounts below, and only " +
                "by those.\nCut: the view cuts to this node's camera in the box and back out of it."),
                (int)mode, InfluenceModeLabels);
            length = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("Length",
                "How far the box runs along the river."), length));
            // 0 (a node from before Box Height / Box Width) shows the river's own until it is set.
            bool onRiver = TryMusicTriggerBox(node.id, out _, out _, out Vector3 riverBox);
            float shownW = boxW > 0f ? boxW : onRiver ? riverBox.x : 0f;
            float newW = EditorGUILayout.FloatField(new GUIContent("Box Width",
                "How wide the box is across the river, centred on it."), shownW);
            if (!Mathf.Approximately(newW, shownW)) boxW = Mathf.Max(0.01f, newW);
            float shownH = boxH > 0f ? boxH : onRiver ? riverBox.y : 0f;
            float newH = EditorGUILayout.FloatField(new GUIContent("Box Height",
                "How tall the box stands, up from its bottom below the water."), shownH);
            if (!Mathf.Approximately(newH, shownH)) boxH = Mathf.Max(0.01f, newH);
            boxDrop = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Box Drop",
                "How far the whole box is lowered, keeping its height."), boxDrop));
            offAcross = EditorGUILayout.FloatField(new GUIContent("Offset Across",
                "How far the whole box is moved across the river — right looking down it, or left when negative."), offAcross);
            offAlong = EditorGUILayout.FloatField(new GUIContent("Offset Along",
                "How far the whole box is moved along the river — down it, or up it when negative."), offAlong);
            boxRot = EditorGUILayout.Vector3Field(new GUIContent("Box Rotation",
                "The whole box turned about its own centre, in degrees, from lying square to the river: " +
                "X tips it, Y turns it, Z rolls it."), boxRot);
            priority = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Priority",
                "Where this box overlaps another, the lowest number wins: 1 beats 2. Boxes on the same number " +
                "go to whichever pulls strongest."), priority));

            if (mode == LevelSelectCameraInfluence.Mode.Influence)
            {
                fade = EditorGUILayout.Slider(new GUIContent("InfluenceStrengthInBox",
                    "How far in from either end of the box the pull takes to come all the way in, by where the " +
                    "boat is (not by time). Shaded in the scene view: the deeper the colour, the stronger the pull."),
                    fade, 0f, Mathf.Max(length * 0.5f, 0.01f));
                height = EditorGUILayout.Slider(new GUIContent("Height",
                    "How far the camera swings up or down towards this camera's height, at the same distance from the boat."),
                    height, 0f, 1f);
                across = EditorGUILayout.Slider(new GUIContent("Across",
                    "How far the camera swings across the river towards this camera's side, at the same distance from the boat."),
                    across, 0f, 1f);
                dist = EditorGUILayout.Slider(new GUIContent("Distance",
                    "How far the camera's distance from the boat goes towards this camera's. At 0 it keeps its own distance."),
                    dist, 0f, 1f);
                aim =EditorGUILayout.Slider(new GUIContent("Aim",
                    "How far the camera turns towards this camera's facing."), aim, 0f, 1f);
                lens = EditorGUILayout.Slider(new GUIContent("Lens",
                    "How far the field of view goes towards this camera's."), lens, 0f, 1f);
            }
            else
            {
                look = (LevelSelectCameraInfluence.LookAt)EditorGUILayout.Popup(new GUIContent("Look At",
                    "Follow Boat: the camera stays where it stands and turns to keep the boat in frame.\n" +
                    "Fixed: it looks exactly as set."), (int)look, InfluenceLookLabels);
                blend = (LevelSelectCameraInfluence.Blend)EditorGUILayout.Popup(new GUIContent("Blend",
                    "Cut: straight to this camera on entering the box and straight back on leaving.\n" +
                    "Transition: the view moves there and back over Transition Time."), (int)blend, InfluenceBlendLabels);
                if (blend == LevelSelectCameraInfluence.Blend.Transition)
                    blendTime = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Transition Time",
                        "How long, in seconds, the move to this camera and back takes."), blendTime));
            }

            var camera = FindInfluenceCamera(node.id);
            DrawInfluenceFogAndFocus(ref fogOn, ref fogDist, ref focusOn, ref focusBoat, ref blurDist,
                                     mode == LevelSelectCameraInfluence.Mode.Cut, camera, null, null);

            using (var row = BeginPanelRow(EditorGUI.indentLevel * 15f))
            {
                using (new EditorGUI.DisabledScope(camera == null))
                    if (row.Button(new GUIContent("Tweak in Cinemachine View",
                            "Selects this node's camera and shows its view, with its settings, in the Cinemachine View window.")))
                    {
                        Selection.activeGameObject = camera.gameObject;
                        CinemachineViewWindow.Watch(camera.GetComponent<CinemachineCamera>());
                        GUIUtility.ExitGUI();
                    }
            }
            EditorGUI.indentLevel--;
        }
        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, "Node Camera Influence");
        node.cameraInfluence       = on;
        node.cameraInfluenceMode   = mode;
        node.cameraInfluenceLength = length;
        node.cameraInfluenceBoxHeight = boxH;
        node.cameraInfluenceBoxWidth  = boxW;
        node.cameraInfluenceBoxDrop   = boxDrop;
        node.cameraInfluenceBoxOffsetAcross = offAcross;
        node.cameraInfluenceBoxOffsetAlong  = offAlong;
        node.cameraInfluenceBoxRotation     = boxRot;
        node.cameraInfluenceFade  = Mathf.Min(fade, length * 0.5f);
        node.cameraInfluencePriority = priority;
        node.cameraInfluenceHeight = height;
        node.cameraInfluenceAcross = across;
        node.cameraInfluenceAim    = aim;
        node.cameraInfluenceLens   = lens;
        node.cameraInfluenceDistance = dist;
        node.cameraInfluenceLookAt = look;
        node.cameraInfluenceBlend  = blend;
        node.cameraInfluenceTransitionTime = blendTime;
        node.cameraInfluenceOverrideFog      = fogOn;
        node.cameraInfluenceFogDistance       = fogDist;
        node.cameraInfluenceFocusOnViewTarget = focusOn;
        node.cameraInfluenceFocusTrackBoat    = focusBoat;
        node.cameraInfluenceBlurDistance      = blurDist;
        if (on && FindInfluenceCamera(node.id) == null) SpawnInfluenceCamera(node);
        MarkDirty();   // writes it all onto the camera
        SceneView.RepaintAll();
        Repaint();
    }

    // Fog Distance Override, Focus On View Target, (Cut) Focus Track Boat and Blur Distance: in the node row, and
    // at the top of the Cm View's panel when it shows the node's camera. setViewTarget / setBlurPoint are the Cm
    // View's Set View Target / Set Blur Point (click it in the view); null in the node row. The View Target is the
    // camera's own, written straight onto it. The two focus toggles are one or the other: turning one on turns the
    // other off.
    private static void DrawInfluenceFogAndFocus(ref bool fogOn, ref float fogDist, ref bool focusOn, ref bool focusBoat,
                                                 ref float blurDist, bool isCut, LevelSelectCameraInfluence camera,
                                                 System.Action setViewTarget, System.Action setBlurPoint)
    {
        DrawInfluenceFogAndFocusToggles(ref fogOn, ref fogDist, ref focusOn, ref focusBoat, isCut, camera, setViewTarget);

        blurDist = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Blur Distance",
            "In the box the background is fully blurred from this far in front of the camera back, the focus kept " +
            "sharp. 0: off — the follow camera's own lens. Influence brings it in across InfluenceStrengthInBox." +
            (setBlurPoint != null ? " Pick it by clicking in the view (Set Blur Point)." : " Set Blur Point in the Cm View picks it.") +
            " Shown in the Cm View."), blurDist));
        if (setBlurPoint == null) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(EditorGUIUtility.labelWidth);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button(new GUIContent("Set Blur Point",
                        "Then click what should be fully blurred, from there back, in the view on the left. Esc cancels."),
                        GUILayout.MinWidth(40f)))
                    setBlurPoint();
        }
    }

    private static void DrawInfluenceFogAndFocusToggles(ref bool fogOn, ref float fogDist, ref bool focusOn, ref bool focusBoat,
                                                        bool isCut, LevelSelectCameraInfluence camera, System.Action setViewTarget)
    {
        bool fogWasOn = fogOn;
        fogOn = EditorGUILayout.Toggle(new GUIContent("Fog Distance Override",
            "On: in the box the fog is full at Fog Distance from the boat, instead of the world's Plane 2 Distant Fade " +
            "Radius. Influence brings it in across InfluenceStrengthInBox. Shown in the Cm View."), fogOn);
        if (fogOn && !fogWasOn && fogDist <= 0f) fogDist = Shader.GetGlobalFloat("_DistantFadeRadius2");
        if (fogOn)
        {
            EditorGUI.indentLevel++;
            fogDist = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Fog Distance",
                "Metres from the boat to where the fog is full, in the box."), fogDist));
            EditorGUI.indentLevel--;
        }

        // Focus On View Target wins where both are on (a node from before Focus Track Boat, which is on by default).
        if (focusOn) focusBoat = false;
        if (isCut)
        {
            bool boatWasOn = focusBoat;
            focusBoat = EditorGUILayout.Toggle(new GUIContent("Focus Track Boat",
                "On: in the box the camera's depth of field focuses on the boat, kept on it as it moves, instead " +
                "of its own focus. Turns Focus On View Target off. Shown in the Cm View with the boat at the " +
                "box's centre."), focusBoat);
            if (focusBoat && !boatWasOn) focusOn = false;
        }

        bool viewWasOn = focusOn;
        focusOn = EditorGUILayout.Toggle(new GUIContent("Focus On View Target",
            "On: in the box the camera's depth of field focuses on View Target, instead of its own focus. " +
            "Influence brings it in across InfluenceStrengthInBox." + (isCut ? " Turns Focus Track Boat off." : "") +
            " Shown in the Cm View."), focusOn);
        if (focusOn && !viewWasOn) focusBoat = false;
        if (!focusOn || camera == null) return;

        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        var target = (Transform)EditorGUILayout.ObjectField(new GUIContent("View Target",
            "What the depth of field focuses on while the boat is in the box." +
            (setViewTarget != null ? " Pick it by clicking it in the view (Set View Target)." : "") +
            " Anything but a Sequence Character becomes an empty point there, kept in the node's data, so rebuilt " +
            "geometry never unlinks it."),
            camera.viewTarget, typeof(Transform), true);
        if (EditorGUI.EndChangeCheck()) SetInfluenceViewTarget(camera, target);

        if (setViewTarget != null)
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth);
                // May narrow below its text's width, so it never runs off a narrow panel.
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                    if (GUILayout.Button(new GUIContent("Set View Target",
                            "Then click what the depth of field should focus on, in the view on the left. Esc cancels."),
                            GUILayout.MinWidth(40f)))
                        setViewTarget();
            }

        if (camera.viewTarget == null)
            EditorGUILayout.HelpBox("No View Target yet — the camera keeps its own focus.", MessageType.None);
        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// The camera's View Target, with undo. Anything but a Sequence Character becomes the node's empty View Target
    /// point (CameraInfluenceViewTarget_&lt;node&gt; under CAMERAINFLUENCES) at <paramref name="clicked"/>, the spot
    /// clicked in the Cm View, else the middle of what was dropped. The node keeps the spot in its data and the point
    /// is built again from there if it goes, so a GENERATE that rebuilds the geometry never unlinks it. A character
    /// is linked as it is. Needs the designer open for the point (the node row and the Cm View's panel both do).
    /// </summary>
    public static void SetInfluenceViewTarget(LevelSelectCameraInfluence camera, Transform target, Vector3? clicked = null)
    {
        if (camera == null) return;
        var w    = FindOpen();
        var node = w != null && w._data != null ? w._data.nodes.Find(n => n != null && n.id == camera.nodeId) : null;
        var old  = FindInfluenceViewPoint(camera.nodeId);
        if (target != null && target == old && !clicked.HasValue) return;   // its own point, dropped back on

        Undo.RecordObject(camera, "Camera Influence View Target");
        string picked = target != null ? target.name : null;
        bool   point  = node != null && target != null && !CameraSequenceViewTargets.IsCharacter(target);
        if (point)
        {
            Vector3 at = CameraSequenceViewTargets.PointFor(target, clicked);
            if (old != null)
            {
                Undo.RecordObject(old, "Camera Influence View Target");
                old.position = at;
                target = old;
            }
            else
                target = CameraSequenceViewTargets.MakePoint(InfluenceViewPointName(node.id),
                    FindOrCreateParent(CameraInfluencesParent).transform, at, "Camera Influence View Target");
            Undo.RecordObject(w._data, "Camera Influence View Target");
            node.cameraInfluenceViewPoint   = true;
            node.cameraInfluenceViewPointAt = at;
            EditorUtility.SetDirty(w._data);
        }
        else
        {
            if (node != null && node.cameraInfluenceViewPoint)
            {
                Undo.RecordObject(w._data, "Camera Influence View Target");
                node.cameraInfluenceViewPoint = false;
                EditorUtility.SetDirty(w._data);
            }
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }

        camera.viewTarget = target;
        EditorUtility.SetDirty(camera);
        Debug.Log(target == null ? $"[CameraInfluence] {camera.name}: View Target cleared."
                : point          ? $"[CameraInfluence] {camera.name}: View Target point at {target.position} (picked '{picked}')."
                                 : $"[CameraInfluence] {camera.name}: View Target '{target.name}', linked as it is.");
    }

    private static string InfluenceViewPointName(string nodeId) => $"CameraInfluenceViewTarget_{SanitiseAssetName(nodeId)}";

    /// <summary>The node's View Target point, if it has one in the scene.</summary>
    private static Transform FindInfluenceViewPoint(string nodeId)
    {
        var parent = FindParent(CameraInfluencesParent);
        return parent != null && !string.IsNullOrEmpty(nodeId) ? parent.transform.Find(InfluenceViewPointName(nodeId)) : null;
    }

    // The node's View Target point kept with its data: moved by hand → the node learns its new spot; gone → built
    // again at the spot; the camera always points at it. Called from SyncCameraInfluences, after the pin.
    private void SyncInfluenceViewPoint(LevelSelectDesignerData.DesignerNode node, LevelSelectCameraInfluence influence)
    {
        if (!node.cameraInfluenceViewPoint) return;
        var point = FindInfluenceViewPoint(node.id);
        if (point == null)
        {
            point = CameraSequenceViewTargets.MakePoint(InfluenceViewPointName(node.id),
                FindOrCreateParent(CameraInfluencesParent).transform, node.cameraInfluenceViewPointAt, "Camera Influence View Target");
            Debug.Log($"[CameraInfluence] {influence.name}: View Target point was gone — built again at {node.cameraInfluenceViewPointAt}.");
        }
        else if ((point.position - node.cameraInfluenceViewPointAt).sqrMagnitude > 1e-8f)
        {
            Undo.RecordObject(_data, "Move View Target");
            node.cameraInfluenceViewPointAt = point.position;
        }
        if (influence.viewTarget != point)
        {
            Undo.RecordObject(influence, "Camera Influence View Target");
            influence.viewTarget = point;
            EditorUtility.SetDirty(influence);
        }
    }

    /// <summary>
    /// The camera's node's Blur Distance (Set Blur Point), with undo, written onto the camera at once. Needs the
    /// designer open on the level, as the Cm View's panel does; false when it isn't, or the node is gone.
    /// </summary>
    public static bool SetInfluenceBlurDistance(LevelSelectCameraInfluence camera, float distance)
    {
        var w = FindOpen();
        if (w == null || w._data == null || camera == null) return false;
        var node = w._data.nodes.Find(n => n != null && n.id == camera.nodeId);
        if (node == null) return false;

        Undo.RecordObject(w._data, "Camera Influence Blur Point");
        node.cameraInfluenceBlurDistance = Mathf.Max(0f, distance);
        w.MarkDirty();   // writes it onto the camera
        w.Repaint();
        Debug.Log($"[BlurDistance] Camera Influence at {CameraInfluenceNodeLabel(camera)}: Blur Distance {node.cameraInfluenceBlurDistance:F2}.");
        return true;
    }

    /// <summary>"node 3 of River A" for the node a Camera Influence camera belongs to, with the designer open.</summary>
    public static string CameraInfluenceNodeLabel(LevelSelectCameraInfluence camera)
    {
        var w    = FindOpen();
        var path = w != null && w._data != null && camera != null
            ? w._data.paths.Find(p => p != null && p.nodeIds.Contains(camera.nodeId)) : null;
        if (path == null) return camera != null ? camera.name : string.Empty;
        string river = string.IsNullOrEmpty(path.riverName) ? "its river" : path.riverName;
        return $"node {path.nodeIds.IndexOf(camera.nodeId)} of {river}";
    }

    /// <summary>
    /// The Cm View's panel, for a node's Camera Influence camera: the node's Fog Distance Override and
    /// Focus On View Target, edited as in the node row. Needs the designer open on the level; false when
    /// it isn't, or the camera's node is gone.
    /// </summary>
    public static bool DrawCameraInfluenceInCmView(LevelSelectCameraInfluence camera, System.Action setViewTarget,
                                                   System.Action setBlurPoint)
    {
        var w = FindOpen();
        if (w == null || w._data == null || camera == null) return false;
        var node = w._data.nodes.Find(n => n != null && n.id == camera.nodeId);
        if (node == null) return false;

        EditorGUILayout.LabelField($"Camera Influence · {CameraInfluenceNodeLabel(camera)}", EditorStyles.boldLabel);

        bool  fogOn   = node.cameraInfluenceOverrideFog;
        float fogDist = node.cameraInfluenceFogDistance;
        bool  focusOn = node.cameraInfluenceFocusOnViewTarget;
        bool  focusBoat = node.cameraInfluenceFocusTrackBoat;
        float blurDist  = node.cameraInfluenceBlurDistance;
        EditorGUI.BeginChangeCheck();
        DrawInfluenceFogAndFocus(ref fogOn, ref fogDist, ref focusOn, ref focusBoat, ref blurDist,
                                 node.cameraInfluenceMode == LevelSelectCameraInfluence.Mode.Cut, camera,
                                 setViewTarget, setBlurPoint);
        if (!EditorGUI.EndChangeCheck()) return true;

        Undo.RecordObject(w._data, "Node Camera Influence");
        node.cameraInfluenceOverrideFog       = fogOn;
        node.cameraInfluenceFogDistance       = fogDist;
        node.cameraInfluenceFocusOnViewTarget = focusOn;
        node.cameraInfluenceFocusTrackBoat    = focusBoat;
        node.cameraInfluenceBlurDistance      = blurDist;
        w.MarkDirty();   // writes it onto the camera
        w.Repaint();
        return true;
    }

    // ─────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────

    private void CameraInfluenceSceneEnable()  => SceneView.duringSceneGui += DrawCameraInfluenceInScene;
    private void CameraInfluenceSceneDisable()
    {
        SceneView.duringSceneGui -= DrawCameraInfluenceInScene;
        SceneViewCameraInfluenceGizmos.SelectedNodeId = null;
    }

    private static readonly Color InfluenceGizmoColour = new Color(0.65f, 0.75f, 0.9f);
    private static GUIStyle s_influenceLabelStyle;

    // The boxes themselves are drawn by the Gizmo Manager's Camera Influence button
    // (SceneViewCameraInfluenceGizmos), off the cameras in the scene; this only tells it which
    // node is selected here, so that one is drawn brighter with its label.
    private void DrawCameraInfluenceInScene(SceneView view)
    {
        if (Event.current.type != EventType.Layout) return;
        SceneViewCameraInfluenceGizmos.SelectedNodeId = _data != null ? _selectedNodeId : null;
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every node's Camera Influence box (toggle on) seen from above on the canvas, in the Scene
    /// view box's colour: its footprint sliced along the river and each slice shaded by the pull
    /// there, faint at the ends and deepest where the pull is all the way in, with an outline round
    /// it — brighter for the selected node, which also gets the Scene view's label. Under Show Cameras.
    /// </summary>
    private void DrawCameraInfluencesOnCanvas()
    {
        if (Event.current.type != EventType.Repaint || _data == null) return;
        if (!LevelSelectDesignerSettings.ShowCameras) return;

        foreach (var node in _data.nodes)
        {
            if (node == null || !node.cameraInfluence) continue;
            if (!TryInfluenceBox(node, out Vector3 centre, out Quaternion facing, out Vector3 size)) continue;

            bool    selected = node.id == _selectedNodeId;
            Vector3 h        = size * 0.5f;
            Vector3 P(float x, float z) => WorldToCanvas(centre + facing * new Vector3(h.x * x, 0f, h.z * z));

            // The pull along the box (-1 one end, 1 the other), as the Scene view box has it.
            bool  cut   = node.cameraInfluenceMode == LevelSelectCameraInfluence.Mode.Cut;
            float fadeN = cut || node.cameraInfluenceFade <= 0f ? 0f : Mathf.Min(node.cameraInfluenceFade / h.z, 1f);
            float Strength(float z) => fadeN <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - Mathf.Abs(z)) / fadeN));

            const int RampSlices = 12;
            var cuts = new List<float>();
            if (fadeN <= 0f) { cuts.Add(-1f); cuts.Add(1f); }
            else
            {
                for (int i = 0; i <= RampSlices; i++) cuts.Add(-1f + fadeN * i / RampSlices);
                for (int i = 0; i <= RampSlices; i++)
                {
                    float z = 1f - fadeN + fadeN * i / RampSlices;
                    if (z > cuts[cuts.Count - 1] + 1e-5f) cuts.Add(z);
                }
            }

            for (int i = 0; i < cuts.Count - 1; i++)
            {
                float a = cuts[i], b = cuts[i + 1];
                Color s = InfluenceGizmoColour;
                s.a = Mathf.Lerp(0.03f, 0.3f, Strength((a + b) * 0.5f));
                Handles.DrawSolidRectangleWithOutline(new Vector3[] { P(-1, a), P(-1, b), P(1, b), P(1, a) }, Faded(s), Color.clear);
            }

            // Where InfluenceStrengthInBox is done and the pull is all the way in.
            if (!cut && node.cameraInfluenceFade > 0f && node.cameraInfluenceFade < h.z)
            {
                float z = 1f - node.cameraInfluenceFade / h.z;
                Color inner = InfluenceGizmoColour; inner.a = selected ? 0.6f : 0.35f;
                Handles.color = Faded(inner);
                Handles.DrawAAPolyLine(1.5f, P(-1,  z), P(1,  z));
                Handles.DrawAAPolyLine(1.5f, P(-1, -z), P(1, -z));
            }

            Color edge = InfluenceGizmoColour; edge.a = selected ? 1f : 0.6f;
            Handles.color = Faded(edge);
            Handles.DrawAAPolyLine(selected ? 2.5f : 1.5f, P(-1, -1), P(-1, 1), P(1, 1), P(1, -1), P(-1, -1));
            Handles.color = Color.white;

            if (selected)
            {
                s_influenceLabelStyle ??= new GUIStyle(EditorStyles.miniLabel);
                s_influenceLabelStyle.normal.textColor = Color.white;
                string label = cut
                    ? $"camera influence · cut  {size.z:0.##} u"
                    : $"camera influence  {size.z:0.##} u  InfluenceStrengthInBox {node.cameraInfluenceFade:0.##}";
                Vector2 at = P(-1, 1);
                GUI.Label(new Rect(at.x + 3f, at.y - 7f, 400f, 16f), label, s_influenceLabelStyle);
            }
        }
    }
}

#endif
