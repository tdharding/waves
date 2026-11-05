using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// A Soul Fish Area pool's Gate Camera: where the view cuts to while its gate fades, when the gate
/// puzzle that opened it has Cinematic on (<see cref="GatePuzzlePreset.cinematic"/>).
///
/// Follows Screen Camera: ticking it spawns GateCamera_&lt;pool&gt; under GATECAMERAS, standing off
/// the gate looking at it; Tweak in Cinemachine View opens it there to set by hand. GATECAMERAS is
/// never cleared, so unticking only switches the camera off. It is pinned to its pool — moved with
/// it when the pool moves — and removed once the pool is gone or no longer a Soul Fish Area. Each
/// gate is handed its camera (<see cref="LevelSelectSoulFishGate.gateCamera"/>) so the puzzle that
/// opens it can find it.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    private const string GateCamerasParent = "GATECAMERAS";

    private static string GateCameraName(string poolId) => $"GateCamera_{SanitiseAssetName(poolId)}";

    /// <summary>A pool's gate camera, switched on or not.</summary>
    private static LevelSelectScreenCamera FindGateCamera(string poolId)
    {
        var parent = FindParent(GateCamerasParent);
        var t      = parent != null ? parent.transform.Find(GateCameraName(poolId)) : null;
        return t != null ? t.GetComponent<LevelSelectScreenCamera>() : null;
    }

    private static LevelSelectSoulFishGate[] AllSoulFishGates() =>
        Object.FindObjectsByType<LevelSelectSoulFishGate>(FindObjectsInactive.Include);

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The Gate Camera toggle under a Soul Fish Area pool, with its tweak button.</summary>
    private void DrawPoolGateCamera(LevelSelectDesignerData.DesignerPool pool)
    {
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.ToggleLeft(new GUIContent("Gate Camera",
            "A camera looking at this pool's gate. A gate puzzle with Cinematic on (Gate Puzzle Tuner) " +
            "cuts to it while the gate fades, then cuts back."),
            pool.gateCamera, EditorStyles.boldLabel);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Gate Camera");
            pool.gateCamera = on;
            if (on && FindGateCamera(pool.nodeId) == null) SpawnGateCamera(pool);
            MarkDirty();
        }

        if (!pool.gateCamera) return;

        var camera = FindGateCamera(pool.nodeId);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(EditorGUI.indentLevel * 15f);
            using (new EditorGUI.DisabledScope(camera == null))
                if (GUILayout.Button(new GUIContent("Tweak in Cinemachine View",
                        "Selects this pool's gate camera and shows its view, with its settings, in the Cinemachine View window.")))
                {
                    Selection.activeGameObject = camera.gameObject;
                    CinemachineViewWindow.Watch(camera.GetComponent<CinemachineCamera>());
                    GUIUtility.ExitGUI();
                }
        }
    }

    // ─────────────────────────────────────────────
    // BUILDING
    // ─────────────────────────────────────────────

    /// <summary>
    /// A new camera for a pool's gate: out past the gate, a little above it, looking at its middle,
    /// far enough back to frame it, with the follow camera's lens. When the gate runs right round
    /// the pool — or is not generated yet — it looks down on the pool from above instead. Kept
    /// switched off, as a screen camera is.
    /// </summary>
    private LevelSelectScreenCamera SpawnGateCamera(LevelSelectDesignerData.DesignerPool pool)
    {
        Vector3 poolCentre = WorldPosOfNode(pool.nodeId);
        var     gate       = AllSoulFishGates().FirstOrDefault(g => g.poolNodeId == pool.nodeId);
        var     renderer   = gate != null ? gate.GetComponent<Renderer>() : null;

        Vector3 target = renderer != null ? renderer.bounds.center : poolCentre;
        float   span   = renderer != null ? renderer.bounds.size.magnitude : pool.poolRadius * 2f;

        var follow = Object.FindAnyObjectByType<LevelSelectCameraController>();
        var lens   = LensSettings.Default;
        if (follow != null && follow.cam != null) lens = follow.cam.Lens;
        if (follow != null && follow.defaultVerticalFOV > 0f) lens.FieldOfView = follow.defaultVerticalFOV;

        float tanHalf = Mathf.Tan(0.5f * lens.FieldOfView * Mathf.Deg2Rad);
        float back    = 0.5f * span / tanHalf / ScreenCameraFill;
        lens.NearClipPlane = Mathf.Min(lens.NearClipPlane, back * 0.25f);

        Vector3 outward = target - poolCentre;
        outward.y = 0f;
        Vector3 at;
        if (outward.sqrMagnitude > 1e-6f)
        {
            outward.Normalize();
            at = target + (outward * 0.94f + Vector3.up * 0.34f) * back;
        }
        else
        {
            outward = Vector3.forward;
            at      = target + Vector3.up * back + Vector3.back * (back * 0.2f);
        }

        var parent = FindOrCreateParent(GateCamerasParent);
        var go     = new GameObject(GateCameraName(pool.nodeId));
        Undo.RegisterCreatedObjectUndo(go, "Gate Camera");
        go.transform.SetParent(parent.transform, false);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(target - at, Vector3.up));

        var cam = go.AddComponent<CinemachineCamera>();
        cam.Lens    = lens;
        cam.enabled = false;

        var gateCamera = go.AddComponent<LevelSelectScreenCamera>();
        gateCamera.nodeId       = pool.nodeId;
        gateCamera.side         = 0;
        gateCamera.screenCentre = poolCentre;
        gateCamera.screenFacing = outward;
        return gateCamera;
    }

    /// <summary>
    /// Every gate camera switched on or off with its toggle, moved with its pool, and removed once the
    /// pool is gone or no longer a Soul Fish Area — then every gate handed its pool's camera. Called
    /// from MarkDirty, in the same undo step as the edit, and from Generate.
    /// </summary>
    private void SyncGateCameras()
    {
        if (_data == null) return;

        var parent = FindParent(GateCamerasParent);
        if (parent != null)
            foreach (var camera in parent.GetComponentsInChildren<LevelSelectScreenCamera>(true).ToList())
            {
                var pool = _data.PoolAt(camera.nodeId);
                if (pool == null || !pool.soulFishArea)
                {
                    Undo.DestroyObjectImmediate(camera.gameObject);
                    continue;
                }

                // Pinned: the pool moved, the camera goes with it, keeping how it was set by hand.
                Vector3 centre = WorldPosOfNode(pool.nodeId);
                if ((centre - camera.screenCentre).sqrMagnitude > 1e-10f)
                {
                    Undo.RecordObject(camera.transform, "Move Gate Camera");
                    camera.transform.position += centre - camera.screenCentre;
                    Undo.RecordObject(camera, "Move Gate Camera");
                    camera.screenCentre = centre;
                    EditorUtility.SetDirty(camera);
                }

                if (camera.gameObject.activeSelf != pool.gateCamera)
                {
                    Undo.RecordObject(camera.gameObject, "Gate Camera");
                    camera.gameObject.SetActive(pool.gateCamera);
                }
            }

        foreach (var gate in AllSoulFishGates()) WireGateCamera(gate);
    }

    /// <summary>Hands a gate its pool's camera — or none, with Gate Camera unticked.</summary>
    private void WireGateCamera(LevelSelectSoulFishGate gate)
    {
        if (gate == null || _data == null) return;

        var pool   = _data.PoolAt(gate.poolNodeId);
        var camera = pool != null && pool.gateCamera ? FindGateCamera(pool.nodeId) : null;
        if (gate.gateCamera == camera) return;

        Undo.RecordObject(gate, "Gate Camera");
        gate.gateCamera = camera;
        EditorUtility.SetDirty(gate);
    }
}

#endif
