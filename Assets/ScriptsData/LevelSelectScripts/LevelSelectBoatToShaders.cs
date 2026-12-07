using UnityEngine;

/// <summary>
/// Pushes the level select boat's position out as _BoatWorldCenter, the global every
/// boat-centred shader effect measures from.
///
/// Inside a level BoatToWaterMaterial does this, among a great many other things it does for
/// the water, the arena mask and the camera zoom — none of which exist on the map. This is the
/// one line of that job the map needs, on its own.
///
/// It is not optional decoration. Shader globals outlive a scene load, so with nothing pushing
/// out here the darkness mask and the boat light stay pinned to wherever the arena boat was
/// standing when the player left the level — frozen, but lit, which reads as working. Coming
/// in cold they sit on the world origin instead.
///
/// Read by RiverRunShader, ArenaWallsShader and the spline wall graphs, by the boat light in
/// InstancedLights.hlsl, and as a fallback by RockRingManager and FogFieldManager when neither
/// has been handed a boat of its own.
/// </summary>
public class LevelSelectBoatToShaders : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The boat on the map. Left empty, it is found at load.")]
    [SerializeField] private LevelSelectBoatControl boatControl;

    static readonly int BoatCentreId      = Shader.PropertyToID("_BoatWorldCenter");
    static readonly int DistantFadeCentreId = Shader.PropertyToID("_DistantFadeCentre");
    static readonly int BoatLightCentreId = Shader.PropertyToID("_LevelSelectBoatPosition");
    static readonly int SoulLightId       = Shader.PropertyToID("_LevelSelectBoatLightCentre");
    static readonly int BoatForwardId     = Shader.PropertyToID("_LevelSelectBoatForward");

    private bool _warned;

    private void Awake()
    {
        if (boatControl == null)
            boatControl = FindObjectOfType<LevelSelectBoatControl>();
    }

    /// <summary>
    /// In LateUpdate, and deliberately. The boat is driven in FixedUpdate on an interpolated
    /// body, so its transform only holds the position it is actually drawn at once the frame's
    /// movement is done. Pushing any earlier hands the shaders last step's boat.
    /// </summary>
    private void LateUpdate()
    {
        if (boatControl == null)
        {
            if (!_warned)
            {
                _warned = true;
                Debug.LogWarning("[LevelSelectBoatToShaders] No LevelSelectBoatControl in the " +
                                 "scene, so nothing pushes _BoatWorldCenter and every " +
                                 "boat-centred effect keeps whatever the last scene left in it.",
                                 this);
            }
            return;
        }

        Push(boatControl);
    }

    /// <summary>
    /// Writes the boat's position to both globals once. LateUpdate calls it every frame in
    /// play; the designer calls it after Generate stands the boat at its start, since nothing
    /// runs LateUpdate in edit mode.
    /// </summary>
    public static void Push(LevelSelectBoatControl boatControl)
    {
        if (boatControl == null) return;

        // The hull, not the physics transform — the same choice BoatToWaterMaterial makes in
        // taking the boat VISUAL, so the light sits on the boat that is drawn rather than half
        // a metre off it. Falls back to the body for a boat with no separate mesh.
        Transform visual = boatControl.MeshTransform != null
            ? boatControl.MeshTransform
            : boatControl.BoatTransform;

        Push(visual, boatControl.BoatTransform);
    }

    /// <summary>The same write for a boat found without its LevelSelectBoatControl.</summary>
    public static void Push(Transform visual) => Push(visual, visual);

    static void Push(Transform visual, Transform boat)
    {
        if (visual == null) return;

        Shader.SetGlobalVector(BoatCentreId, visual.position);

        // The same position again for DistantFadePlane.hlsl, which can't declare _BoatWorldCenter
        // itself: RiverRunShader already declares it as a graph property, and the two would clash.
        Shader.SetGlobalVector(DistantFadeCentreId, visual.position);

        // And once more for the boat light (LevelSelectBoatLight.hlsl), which RiverRunShading.hlsl
        // includes — for the same reason.
        Shader.SetGlobalVector(BoatLightCentreId, visual.position);

        // Which way the boat is heading, flat — for the bands' disturbance triangle behind it
        // (RiverEdgeRipples.hlsl). From the body, not the hull: the hull leans and pitches.
        Vector3 fwd = (boat != null ? boat : visual).forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.zero;
        Shader.SetGlobalVector(BoatForwardId, new Vector4(fwd.x, 0f, fwd.z, 0f));

        // The boat light itself is the soul's light: centred on the middle of the soul fish's head
        // and lit as much as the soul's own light is (BoatDesignModel.SoulLightShare) — so it follows
        // the soul off the boat when it is knocked off, goes out as it sinks and comes back on with
        // it. A boat with no soul fish on top keeps the light on the hull, fully lit, as before.
        // Only the light: the bands' wobble, the grain and the distance softening stay on the hull.
        var model = boat != null ? boat.GetComponentInChildren<BoatDesignModel>() : null;
        if (model == null) model = visual.GetComponentInChildren<BoatDesignModel>();
        Shader.SetGlobalVector(SoulLightId, SoulLight(model, visual.position));
    }

    /// <summary>xyz where the boat light is centred, w how lit it is (0 to 1).</summary>
    public static Vector4 SoulLight(BoatDesignModel model, Vector3 hull)
    {
        if (model == null || !model.HasSoulFish) return new Vector4(hull.x, hull.y, hull.z, 1f);
        Vector3 soul = model.InstLightPosition;
        return new Vector4(soul.x, soul.y, soul.z, Mathf.Clamp01(model.SoulLightShare));
    }
}
