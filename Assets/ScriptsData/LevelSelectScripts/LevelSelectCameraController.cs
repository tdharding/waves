using UnityEngine;
using Unity.Cinemachine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class LevelSelectCameraController : MonoBehaviour
{
    [Header("Camera")]
    public CinemachineCamera cam;

    [Header("Follow Pose")]
    [Tooltip("How far behind the boat the camera sits, along the ground.")]
    public float followDistance = 8f;
    [Tooltip("How far above the boat it sits. Together with the distance this is the whole " +
             "resting shot — the camera looks straight at the boat from there.")]
    public float followHeight = 3f;
    [Tooltip("Raises (or lowers) the point on the boat the camera follows and looks at, in " +
             "world units. The distance and height are measured from this point, so the whole " +
             "shot lifts with it and the boat sits lower in the frame. Taken at zoom 1 and " +
             "scaled with the scroll zoom, so the boat holds its place in the frame zooming in " +
             "and out.")]
    public float followTargetVerticalOffset = 0f;
    [Tooltip("The resting zoom. 1 is the shot exactly as the distance and height describe it; " +
             "the scroll wheel moves out from here, held in by the distance limits below.")]
    public float defaultZoom = 1f;
    [Tooltip("How long the camera takes to swing back in behind the boat. 0 pins it rigidly to " +
             "the stern; a little lets it lag through a turn and catch up after it.")]
    public float followCatchUpTime = 0.35f;
    [Tooltip("How long the camera takes to swing back into the follow pose behind the boat after " +
             "the mouse has moved it: setting off again from Q, or the under-way nudge letting go. " +
             "Its own time rather than the Catch Up Time, which takes the follow back once the " +
             "camera is in. 0 puts it straight back.")]
    [Min(0f)] public float resetToFollowDefaultDuration = 0.35f;
    [Tooltip("The lens the camera rests at — its vertical field of view, in degrees. Pushed to " +
             "the Cinemachine camera when the boat is wired. 0 leaves the lens as authored.")]
    public float defaultVerticalFOV = 16.2f;

    [Header("Downhill Rise")]
    [Tooltip("How much higher the camera sits, in world units, once the boat is on a drop as " +
             "steep as the slope below. Added to the follow height, so the camera looks down " +
             "the drop from above rather than at the boat's back. 0 turns it off.")]
    [Min(0f)] public float downhillRise = 2f;
    [Tooltip("The downhill slope, in degrees, at which the whole rise is in. Gentler drops " +
             "lift the camera a share of it; climbs leave it where it rests.")]
    [Min(0.01f)] public float downhillRiseFullSlope = 20f;
    [Tooltip("How long the camera takes to rise and settle again. Its own time rather than the " +
             "follow's, so a short dip need not bob the shot.")]
    [Min(0f)] public float downhillRiseTime = 0.5f;

    [Header("Follow Distance")]
    public float minDistance    = 4f;
    public float maxDistance    = 16f;

    [Header("Scroll Zoom")]
    public float zoomSpeed = 5f;

    [Header("Orbit (While Anchored)")]
    [Tooltip("The boat. Turning about it is only offered while it is held still with Q. " +
             "Left empty, it is found in the scene.")]
    public LevelSelectBoatControl boatControl;
    public float orbitSpeed = 250f;
    [Tooltip("How far the camera turns for a move of the mouse, multiplying the Orbit Speed. " +
             "1 = the Orbit Speed as it is. Turning about the boat under Q and the under-way " +
             "nudge both answer it.")]
    [Range(0.05f, 4f)] public float orbitingMouseSensitivity = 1f;
    public float pitchMin   = -60f;
    public float pitchMax   = 45f;
    [Tooltip("Hides the pointer and holds it in the middle of the screen while turning, so the " +
             "mouse can be moved on and on one way without meeting the edge of the screen.")]
    public bool lockCursorWhileOrbiting = true;

    [Header("Mouse Look (Under Way)")]
    [Tooltip("How much of Q's turning the mouse is given while the boat is under way, as a share " +
             "of it. Q turns all the way round the boat, so 0.5 lets the shot swing up to a quarter " +
             "turn either side of the stern; up and down it is that share of the way from the follow " +
             "pitch to Pitch Min and Pitch Max. The mouse moves it at the Orbit Speed and the follow " +
             "eases the camera there on its Catch Up Time, so it is a nudge rather than a grab. A " +
             "second after the mouse goes still the nudge lets go and the camera eases back in " +
             "behind the boat on Reset To Follow Default Duration; Q, a display point or a menu " +
             "let it go at once. " +
             "0 keeps the camera dead behind the boat as before.")]
    [Range(0f, 1f)] public float underWayLookShare = 0.5f;

    [Header("Low Angle Zoom")]
    [Tooltip("Pulls the camera in as the pitch drops, so it looks up from the boat rather than " +
             "dipping below the water surface. Only while turning about the anchored boat — " +
             "under way the follow pose is the shot.")]
    public bool lowAngleZoomEnabled = true;
    [Tooltip("Level the camera starts zooming in at, in world units from the boat's own position — " +
             "measured like the Height Floor. Taken where the camera would sit at the scroll zoom; " +
             "above it the scroll zoom distance is used, and the zoom is all the way in by the floor.")]
    public float lowAngleZoomStartHeight = 1f;
    [Tooltip("Distance used once the camera has come down to the Height Floor.")]
    public float lowAngleZoomDistance = 3f;
    [Tooltip("Follow Target Vertical Offset used once the camera has come down to the Height Floor. " +
             "The point the camera follows and looks at moves from the normal offset to this one as " +
             "the zoom goes in, and back as it comes out.")]
    public float lowAngleZoomFollowOffset = 0f;
    [Tooltip("How quickly the zoom eases toward its target. Higher = snappier.")]
    public float lowAngleZoomSmoothing = 8f;

    [Header("Height Floor")]
    [Tooltip("Hard backstop so the camera can never drop below the boat while turning about it, " +
             "whatever combination of pitch and zoom distance it ends up at. The low-angle zoom " +
             "softens the approach; this guarantees it.")]
    public bool limitCameraHeight = true;
    [Tooltip("The lowest the camera may go: a level in world units measured from the boat's own " +
             "position (not the lifted follow point) — negative sits below the boat. The pitch is " +
             "raised as far as needed to hold it.")]
    [FormerlySerializedAs("minHeightAboveBoat")]
    public float heightFloor = 0.5f;

    [Header("Interact Lean")]
    [Tooltip("Whether interact points pull the camera's look at all. Off, the glance eases home " +
             "and stays there; the settings below are kept for when it comes back on.")]
    public bool interactLeanEnabled = true;
    [Tooltip("How far the camera turns its head towards an interact point it is passing, as a " +
             "share of the angle to it. 0 looks straight down the boat's heading as before; " +
             "1 would face the point outright. A quarter reads as a glance.")]
    [Range(0f, 1f)] public float interactLean = 0.25f;
    [Tooltip("The most the glance is ever allowed to be worth, in degrees, however far off to " +
             "the side the point sits. This is what keeps it a lean rather than a look.")]
    [Min(0f)] public float maxInteractLeanAngle = 12f;
    [Tooltip("How far the camera keeps its place behind the boat while it glances. 0 swings the " +
             "whole shot round the boat towards the point; 1 stays dead behind the stern and only " +
             "turns its head to look.")]
    [Range(0f, 1f)] public float interactLeanStayBehind = 0f;
    [Tooltip("How long the glance takes to come on and to go again. Its own time rather than " +
             "the follow's, so the camera can swing back in behind the boat briskly and still " +
             "notice things slowly. 0 turns the head at once.")]
    [Min(0f)] public float interactLeanTime = 0.6f;
    [Tooltip("How far the camera draws in while it is glancing, as a share of the distance it " +
             "sits at. 0 keeps its distance; a little leans in with the look.")]
    [Range(0f, 0.9f)] public float interactLeanZoom = 0.12f;
    [Tooltip("How far the camera tips its head up or down towards the point's look-at, as a " +
             "share of the angle to it. The camera tilts where it stands rather than orbiting, " +
             "so looking up at something high never drops it towards the water. 0 keeps the " +
             "resting pitch.")]
    [Range(0f, 1f)] public float interactLeanVertical = 0.25f;
    [Tooltip("The most the up-or-down glance is ever allowed to be worth, in degrees.")]
    [Min(0f)] public float maxInteractLeanPitch = 12f;

    [Header("Angel View")]
    [Tooltip("Press to put the camera above the angel, looking down the line from her to the boat; " +
             "press again to come back to the follow shot.")]
    public KeyCode angelViewKey = KeyCode.Alpha1;
    [Tooltip("Where the Angel View sits — tuned live in Tools > Characters > Angel Camera Tuner. " +
             "Empty uses the preset's defaults.")]
    public AngelCameraPreset angelCameraPreset;

    [Header("Editor Preview")]
    [SerializeField] private Transform previewTarget;
    [SerializeField] private Vector3   previewOrigin;   // world position the boat starts at — set by spawner

    public bool IsControlEnabled { get; set; } = true;

    /// <summary>
    /// Something other than the boat for the camera to follow for a while — the soul knocked off
    /// the boat (<see cref="BoatKnockOff"/>). The shot keeps the angles and distance it had and
    /// simply follows this instead; null hands it back to the boat.
    /// </summary>
    public Transform FollowOverride { get; set; }

    private bool           _angelView;        // the Angel View Key has the camera on the angel
    private AngelCompanion _angel;
    private Vector3        _angelLine = Vector3.forward;   // angel to boat, flat; kept while she is overhead
    private Vector3        _angelLineFull = Vector3.forward; // angel to boat with the height in; Distance Behind runs along it
    private Vector3        _angelCamPos, _angelCamVelocity; // where the smoothed Angel View camera is
    private bool           _angelSmoothed;                  // false: the next Angel View frame snaps

    private float             _currentDistance;
    private float             _yaw;
    private float             _pitch;
    private float             _zoom = 1f;
    private Transform         _orbitPivot;
    private Transform         _boatTarget;

    private float _yawVelocity;
    private float _pitchVelocity;
    private float _distanceVelocity;

    private float _lookYaw;            // the mouse's nudge under way, in degrees round from the stern
    private float _lookPitch;          // the same up or down off the follow pitch (positive looks down)
    private float _mouseStillFor;      // how long the mouse has been still under way, in seconds

    /// <summary>How long the mouse is left still under way before its nudge lets go.</summary>
    private const float MouseStillReturnDelay = 1f;

    // The camera is swinging back in from where the mouse put it, on Reset To Follow Default
    // Duration; once it is in, the follow goes back to its Catch Up Time.
    private bool _resettingToFollow;

    /// <summary>How near the follow pose counts as back in, ending the reset.</summary>
    private const float ResetArrivedAngle    = 0.5f;
    private const float ResetArrivedDistance = 0.05f;

    private float _lowAngleZoomIn;     // how far the low-angle zoom is in, 0 to 1 at the floor, eased

    private float _leanYaw;           // the glance, in degrees off the shot the follow holds
    private float _leanWeight;         // how far into a point's reach the boat stands, eased
    private float _leanYawVelocity;
    private float _leanWeightVelocity;
    private float _leanPitch;          // the head tipped up (negative) or down, in degrees
    private float _leanPitchVelocity;

    private float _rise;               // the downhill rise in, in world units, eased
    private float _riseVelocity;

    private float _offsetZoom = 1f;    // the scroll zoom the follow offset is scaled by, eased
    private float _offsetZoomVelocity;

    private bool           _isOrbiting;
    private CursorLockMode _cursorLockBeforeOrbit;
    private bool           _cursorVisibleBeforeOrbit;

    /// <summary>The resting shot as an angle and a length down the view ray, so the one piece of
    /// orbit maths carries both the follow and the turning about the boat.</summary>
    private float RestPitch    => Mathf.Atan2(followHeight, Mathf.Max(followDistance, 0.001f)) * Mathf.Rad2Deg;
    private float RestDistance => Mathf.Max(new Vector2(followDistance, followHeight).magnitude, 0.001f);

    /// <summary>How far out the camera wants to be: the resting shot taken at the current zoom,
    /// held inside the distance the map allows.</summary>
    private float TargetDistance => Mathf.Clamp(RestDistance * _zoom, minDistance, maxDistance);

    /// <summary>The shot under way with the downhill rise in: the same distance behind the boat,
    /// the height lifted, so the camera climbs and looks down more steeply rather than backing
    /// off. Taken at the current zoom, like the resting shot.</summary>
    private float FollowPitch => Mathf.Atan2(followHeight + _rise, Mathf.Max(followDistance, 0.001f)) * Mathf.Rad2Deg;
    private float FollowDistance =>
        Mathf.Clamp(Mathf.Max(new Vector2(followDistance, followHeight + _rise).magnitude, 0.001f) * _zoom,
                    minDistance, maxDistance);

    /// <summary>The boat is held still with Q, and turning about it is offered. A display point
    /// holds the view as well as the boat, and while one is up this goes false again, so the
    /// mouse is left alone.</summary>
    /// <summary>The point the camera follows and looks at: the boat, lifted by the offset.</summary>
    private Vector3 FollowPoint(Vector3 boatPosition) => boatPosition + Vector3.up * CurrentFollowOffset;

    /// <summary>The follow offset with the low-angle zoom's share of its own offset in.</summary>
    private float CurrentFollowOffset =>
        Mathf.Lerp(ZoomedFollowOffset, lowAngleZoomFollowOffset, _lowAngleZoomIn);

    /// <summary>The follow offset scaled with the scroll zoom: as entered at zoom 1, shrinking as
    /// the camera comes in and growing as it goes out, so the boat holds its place in the frame.</summary>
    private float ZoomedFollowOffset => followTargetVerticalOffset * _offsetZoom;

    /// <summary>The scroll zoom as the distance limits leave it — what the offset is scaled by.</summary>
    private float HeldZoom => TargetDistance / RestDistance;

    /// <summary>Eases the offset's zoom after the scroll wheel on the follow's own time, so the point
    /// looked at moves with the camera drawing in rather than ahead of it.</summary>
    private void EaseOffsetZoom()
    {
        if (followCatchUpTime <= 0f)
        {
            _offsetZoom         = HeldZoom;
            _offsetZoomVelocity = 0f;
            return;
        }

        _offsetZoom = Mathf.SmoothDamp(_offsetZoom, HeldZoom, ref _offsetZoomVelocity, followCatchUpTime);
    }

    private bool IsAnchored =>boatControl != null && boatControl.CanLookAround;

    /// <summary>A display point has the boat and the view both: the angles stay exactly where
    /// they were, so the camera neither answers the mouse nor swings back in behind the boat
    /// while what was opened is on screen.</summary>
    private bool IsViewHeld => boatControl != null && boatControl.LookLocked;

    private void Awake()
    {
        // No longer need to fetch CinemachineFollow
    }

    private void Start()
    {
        _zoom            = Mathf.Max(defaultZoom, 0.01f);
        _currentDistance = TargetDistance;
        _offsetZoom      = HeldZoom;

        ApplyDefaultLens();

        if (boatControl == null)
            boatControl = Object.FindFirstObjectByType<LevelSelectBoatControl>();

        // Self-initialise if the data controller hasn't called SetFollowTarget yet
        if (_boatTarget == null && previewTarget != null)
        {
            Debug.Log($"[CameraController] Start: _boatTarget null, self-initialising from previewTarget '{previewTarget.name}'");
            SetFollowTarget(previewTarget);
        }
        else if (_boatTarget == null)
        {
            Debug.LogWarning("[CameraController] Start: _boatTarget null and no previewTarget — camera has no follow target.");
        }
    }

    // Called by LevelSelectDataController at runtime
    public void SetFollowTarget(Transform target)
    {
        _boatTarget = target;
        Debug.Log($"[CameraController] SetFollowTarget: target='{(target != null ? target.name : "NULL")}', cam='{(cam != null ? cam.name : "NULL")}'");

        if (boatControl == null)
            boatControl = Object.FindFirstObjectByType<LevelSelectBoatControl>();

        if (boatControl == null)
            Debug.LogWarning("[CameraController] SetFollowTarget: no LevelSelectBoatControl found — " +
                             "the camera will hold its place behind the boat and never turn about it.");

        if (_orbitPivot == null)
        {
            _orbitPivot = new GameObject("CameraOrbitPivot").transform;
            _orbitPivot.SetParent(transform);
        }

        if (_boatTarget != null && cam != null)
        {
            ApplyDefaultLens();

            // The camera starts in its resting shot behind the boat. Any opening shot is a
            // camera sequence's, which hands back to this.
            SnapToFollowPose();
            _orbitPivot.position = FollowPoint(_boatTarget.position);
            ApplyCameraState();
            Debug.Log($"[CameraController] SetFollowTarget: final cam position={cam.transform.position}, rotation={cam.transform.eulerAngles}");
        }
        else
        {
            if (_boatTarget == null) Debug.LogWarning("[CameraController] SetFollowTarget: target is NULL — camera will not initialise.");
            if (cam == null)         Debug.LogWarning("[CameraController] SetFollowTarget: 'cam' field is NULL — assign the CinemachineCamera.");
        }
    }

    /// <summary>Called by CameraSequence when it hands back. The camera has been held in its resting
    /// shot behind the boat all along, so the brain's blend lands on a still, settled shot and
    /// control simply comes back.</summary>
    public void TransitionToFollow()
    {
        if (_boatTarget != null && _orbitPivot != null)
        {
            SnapToFollowPose();
            _orbitPivot.position = FollowPoint(_boatTarget.position);
            ApplyCameraState();
        }
        IsControlEnabled = true;
    }

    /// <summary>Puts the camera straight into the resting shot behind the boat — no easing, no
    /// glance — with the eases let go so the follow carries on from rest.</summary>
    private void SnapToFollowPose()
    {
        _lookYaw = _lookPitch = 0f;
        _yaw             = _boatTarget.eulerAngles.y;
        _pitch           = Mathf.Clamp(FollowPitch, pitchMin, pitchMax);
        _currentDistance = FollowDistance;
        _lowAngleZoomIn  = 0f;
        _offsetZoom      = HeldZoom;
        _offsetZoomVelocity = 0f;
        _leanYaw = _leanPitch = _leanWeight = 0f;
        _yawVelocity = _pitchVelocity = _distanceVelocity = 0f;
        _leanYawVelocity = _leanPitchVelocity = _leanWeightVelocity = 0f;
        _resettingToFollow = false;
    }

    private void ApplyCameraState()
    {
        if (cam == null || _orbitPivot == null) return;

        // Update pivot rotation based on internal yaw/pitch, with the glance laid over it
        _orbitPivot.rotation = Quaternion.Euler(_pitch, _yaw + _leanYaw, 0f);

        // Position camera relative to pivot manually, drawn in by however much of the glance is
        // in. The zoom is read here rather than eased, so moving the slider is felt at once.
        float distance = _currentDistance * (1f - interactLeanZoom * _leanWeight);

        // The share of the glance kept behind the stern moves only the head, not where the
        // camera stands, so at 1 it stays dead behind the boat and turns to look.
        Quaternion standing = Quaternion.Euler(_pitch, _yaw + _leanYaw * (1f - interactLeanStayBehind), 0f);

        cam.transform.position = _orbitPivot.position + standing * (Vector3.back * distance);
        // The up-or-down glance tips the camera's own head, not the orbit, so it stays put.
        cam.transform.rotation = _orbitPivot.rotation * Quaternion.Euler(_leanPitch, 0f, 0f);
    }

    /// <summary>Sets the lens the map is looked at through. Part of the resting shot rather than
    /// something watched every frame, so anything that takes the lens away later — a shop camera,
    /// a cutscene — keeps it.</summary>
    private void ApplyDefaultLens()
    {
        if (cam == null || defaultVerticalFOV <= 0f) return;

        cam.Lens.FieldOfView = Mathf.Clamp(defaultVerticalFOV, 1f, 179f);
    }

    /// <summary>
    /// The glance: the camera notices an interact point it is passing and turns its head a
    /// little towards it, drawing in as it does. It is a share of the angle to the point and
    /// held to a few degrees, so something dead ahead moves the camera not at all and something
    /// abeam moves it a little - the head turning while the walking carries on.
    ///
    /// Only the nearest point in reach counts, and reach is the point's own radius, so the
    /// glance and the prompt come up together. It fades in across the outer part of the radius
    /// rather than arriving at its edge, and is eased on its own time: the camera may swing
    /// back in behind the boat at quite another speed from the one it notices things at.
    /// </summary>
    private void EaseInteractLean(bool offered)
    {
        float targetYaw    = 0f;
        float targetPitch  = 0f;
        float targetWeight = 0f;

        if (offered) LeanTarget(out targetYaw, out targetPitch, out targetWeight);

        if (interactLeanTime <= 0f)
        {
            _leanYaw            = targetYaw;
            _leanPitch          = targetPitch;
            _leanWeight         = targetWeight;
            _leanYawVelocity    = 0f;
            _leanPitchVelocity  = 0f;
            _leanWeightVelocity = 0f;
            return;
        }

        _leanYaw    = Mathf.SmoothDampAngle(_leanYaw, targetYaw, ref _leanYawVelocity,
                                            interactLeanTime);
        _leanPitch  = Mathf.SmoothDampAngle(_leanPitch, targetPitch, ref _leanPitchVelocity,
                                            interactLeanTime);
        _leanWeight = Mathf.SmoothDamp(_leanWeight, targetWeight, ref _leanWeightVelocity,
                                       interactLeanTime);
    }

    /// <summary>Where the glance wants to be this frame: how far off the boat's heading the
    /// nearest point in reach lies, above or below the camera's line of sight its look-at sits,
    /// and how far into its reach the boat stands.</summary>
    private void LeanTarget(out float leanYaw, out float leanPitch, out float weight)
    {
        leanYaw   = 0f;
        leanPitch = 0f;
        weight    = 0f;

        if (interactLean <= 0f && interactLeanZoom <= 0f && interactLeanVertical <= 0f) return;

        Vector3 boat = _boatTarget.position;

        LevelSelectInteractPoint nearest = null;
        float nearestDistance = float.MaxValue;

        var points = LevelSelectInteractPoint.All;
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point == null || !point.InReach(boat)) continue;

            float distance = point.FlatDistanceTo(boat);
            if (distance >= nearestDistance) continue;

            nearest         = point;
            nearestDistance = distance;
        }

        if (nearest == null) return;

        // Nothing at the very edge of reach, all of it once well inside.
        float radius  = Mathf.Max(nearest.radius, 0.001f);
        float inwards = Mathf.Clamp01((radius - nearestDistance) / (radius * LeanFadeShare));
        weight        = Mathf.SmoothStep(0f, 1f, inwards);

        Vector3 lookAt = nearest.LookAtPosition;

        // Up or down: measured from where the camera stands, against the pitch it holds, so a
        // look-at level with its line of sight asks for nothing. Pitch is positive looking down.
        Vector3 fromCamera = lookAt - cam.transform.position;
        float   across     = new Vector2(fromCamera.x, fromCamera.z).magnitude;
        if (across > 0.0001f || Mathf.Abs(fromCamera.y) > 0.0001f)
        {
            float lookPitch = -Mathf.Atan2(fromCamera.y, across) * Mathf.Rad2Deg;
            float rise      = Mathf.DeltaAngle(_pitch, lookPitch);
            leanPitch = Mathf.Clamp(rise * interactLeanVertical * weight,
                                    -maxInteractLeanPitch, maxInteractLeanPitch);
        }

        Vector3 towards = lookAt - boat;
        towards.y = 0f;
        if (towards.sqrMagnitude < 0.0001f) return;

        // How far round from the stern-on shot the point sits, signed, so the glance goes the
        // way the point is.
        float pointYaw = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg;
        float offset   = Mathf.DeltaAngle(_boatTarget.eulerAngles.y, pointYaw);

        leanYaw = Mathf.Clamp(offset * interactLean * weight,
                              -maxInteractLeanAngle, maxInteractLeanAngle);
    }

    /// <summary>The outer share of a point's reach the glance fades in across.</summary>
    private const float LeanFadeShare = 0.45f;

    /// <summary>
    /// The resting shot: dead behind the boat, at the authored height and zoom. The angles are
    /// eased rather than set, so a turn leaves the camera trailing the stern for a moment and it
    /// comes round after — the catching up that gives a turning its weight.
    /// </summary>
    private void EaseTowardsFollowPose()
    {
        float restPitch      = Mathf.Clamp(FollowPitch, pitchMin, pitchMax);
        float targetYaw      = _boatTarget.eulerAngles.y + _lookYaw;
        float targetPitch    = Mathf.Clamp(restPitch + _lookPitch, pitchMin, pitchMax);
        float targetDistance = FollowDistance;

        // Nudged down by the mouse, the camera is still held off the water by the Height Floor,
        // as it is under Q - though the floor never lifts it above the resting shot.
        if (_lookPitch < 0f && limitCameraHeight)
            targetPitch = Mathf.Max(targetPitch, Mathf.Min(FloorPitch(targetDistance), restPitch));

        // Swinging back in from where the mouse put it goes on the reset's own time; once the
        // camera is in, the follow carries on at its catch-up time.
        float easeTime = _resettingToFollow ? resetToFollowDefaultDuration : followCatchUpTime;

        if (easeTime <= 0f)
        {
            _yaw             = targetYaw;
            _pitch           = targetPitch;
            _currentDistance = targetDistance;
            _resettingToFollow = false;
            return;
        }

        _yaw             = Mathf.SmoothDampAngle(_yaw, targetYaw, ref _yawVelocity, easeTime);
        _pitch           = Mathf.SmoothDampAngle(_pitch, targetPitch, ref _pitchVelocity, easeTime);
        _currentDistance = Mathf.SmoothDamp(_currentDistance, targetDistance, ref _distanceVelocity, easeTime);

        if (_resettingToFollow &&
            Mathf.Abs(Mathf.DeltaAngle(_yaw, targetYaw))     < ResetArrivedAngle &&
            Mathf.Abs(Mathf.DeltaAngle(_pitch, targetPitch)) < ResetArrivedAngle &&
            Mathf.Abs(_currentDistance - targetDistance)     < ResetArrivedDistance)
            _resettingToFollow = false;
    }

    /// <summary>
    /// Lifts the camera while the boat runs downhill, by a share of the rise that grows with
    /// how steep the drop is. Climbs ask for nothing. Only under way: anchored, the mouse has
    /// the shot, and the rise eases away so it is not waiting when the boat sets off again.
    /// </summary>
    private void EaseDownhillRise(bool underWay)
    {
        float target = 0f;
        if (underWay && boatControl != null && downhillRise > 0f)
        {
            float steepness = Mathf.Clamp01(boatControl.SlopeAngle / downhillRiseFullSlope);
            target = downhillRise * steepness;
        }

        if (downhillRiseTime <= 0f)
        {
            _rise         = target;
            _riseVelocity = 0f;
            return;
        }

        _rise = Mathf.SmoothDamp(_rise, target, ref _riseVelocity, downhillRiseTime);
    }

    private void LateUpdate()
    {
        if (cam == null || _orbitPivot == null || _boatTarget == null) return;

        EaseOffsetZoom();

        // Always keep pivot on the boat
        _orbitPivot.position = FollowPoint(_boatTarget.position);

        if (!IsControlEnabled)
        {
            // Another camera has the view (a camera sequence, the shop): wait in the resting shot
            // behind the boat, so whatever hands back blends into a settled shot.
            SnapToFollowPose();
            FogFieldManager.SetCameraDistance(_currentDistance, minDistance, maxDistance);
            ApplyCameraState();
            ReleaseInfluenceFog();
            SnapCut();
            FogFieldManager.ClearFixedView();
            return;
        }

        if (FollowOverride != null)
        {
            // Following something off the boat: the angles and distance stay as they were, and
            // only the point looked at moves.
            _orbitPivot.position = FollowPoint(FollowOverride.position);
            FogFieldManager.SetCameraDistance(_currentDistance, minDistance, maxDistance);
            ApplyCameraState();
            return;
        }

        // The glance belongs to being under way: the mouse has the angles while anchored, and a
        // display point holds them. In each case it eases home rather than sticking where it was.
        EaseInteractLean(interactLeanEnabled && !IsAnchored && !IsViewHeld);

        // Under way the camera keeps its place behind the boat; anchored, the mouse has the
        // angles and only the distance is still eased. Held at a display point, the angles are
        // nobody's and simply stay put.
        EaseDownhillRise(!IsAnchored && !IsViewHeld);

        float zoomEase = lowAngleZoomSmoothing > 0f
            ? 1f - Mathf.Exp(-lowAngleZoomSmoothing * Time.deltaTime)
            : 1f;

        if (!IsAnchored && !IsViewHeld)
        {
            // Under way the low-angle zoom lets go, taking its follow offset with it.
            _lowAngleZoomIn = Mathf.Lerp(_lowAngleZoomIn, 0f, zoomEase);
            EaseTowardsFollowPose();
        }
        else
        {
            if (lowAngleZoomEnabled)
            {
                // The distance pulls in as the pitch drops, so the camera looks up from the boat
                // rather than going under the water surface. The follow offset moves with it.
                float zoomIn = LowAngleZoomIn();
                float target = Mathf.Lerp(TargetDistance, lowAngleZoomDistance, zoomIn);
                _currentDistance  = Mathf.Lerp(_currentDistance, target, zoomEase);
                _lowAngleZoomIn   = Mathf.Lerp(_lowAngleZoomIn, zoomIn, zoomEase);
                _distanceVelocity = 0f;
            }
            else if (followCatchUpTime > 0f)
            {
                _currentDistance = Mathf.SmoothDamp(_currentDistance, TargetDistance,
                                                    ref _distanceVelocity, followCatchUpTime);
            }
            else
            {
                _currentDistance = TargetDistance;
            }

            if (!lowAngleZoomEnabled)
                _lowAngleZoomIn = Mathf.Lerp(_lowAngleZoomIn, 0f, zoomEase);

            // Last word on pitch — depends on the distance and offset just settled above
            ClampCameraHeight();
        }

        // The follow offset may have moved with the low-angle zoom this frame.
        _orbitPivot.position = FollowPoint(_boatTarget.position);

        // The fog's Screen Circle grows as the camera comes in: Max Radius at Min Distance.
        FogFieldManager.SetCameraDistance(_currentDistance, minDistance, maxDistance);

        ApplyCameraState();
        ApplyCameraInfluence();
        ApplyAngelView();
    }

    /// <summary>
    /// The Angel View: the camera stood above the angel (Vertical Offset) and to one side of the line
    /// from her to the boat (Horizontal Offset), looking at the boat. Laid over whatever shot the
    /// follow and the influences left, so pressing the key again cuts straight back to it. A screen's
    /// picture keeps the view.
    /// </summary>
    private void ApplyAngelView()
    {
        if (!_angelView || LevelSelectScreenCamera.Live != null)
        {
            _angelSmoothed = false;
            return;
        }

        if (_angel == null) _angel = Object.FindFirstObjectByType<AngelCompanion>();
        if (_angel == null) return;

        var     settings = AngelCameraPreset.Resolve(angelCameraPreset);
        Vector3 angelPos = _angel.transform.position;
        Vector3 boatPos  = _boatTarget.position;

        Vector3 flat = boatPos - angelPos;
        flat.y = 0f;
        if (flat.sqrMagnitude > 0.0001f) _angelLine = flat.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, _angelLine);

        // Distance Behind runs straight back along the line from the boat through the angel, height
        // and all, so with no offsets the camera, the angel and the boat sit on one line.
        Vector3 full = boatPos - angelPos;
        if (full.sqrMagnitude > 0.0001f) _angelLineFull = full.normalized;

        Vector3 pos = angelPos - _angelLineFull * settings.distanceBehind
                    + Vector3.up * settings.verticalOffset + right * settings.horizontalOffset;

        // Smoothing: the camera eases after where it should be, still looking at the boat. Switching the
        // view on lands it straight there (it is a cut).
        if (settings.smoothing > 0f && _angelSmoothed)
            pos = Vector3.SmoothDamp(_angelCamPos, pos, ref _angelCamVelocity, settings.smoothing);
        else
            _angelCamVelocity = Vector3.zero;
        _angelCamPos   = pos;
        _angelSmoothed = true;

        Vector3 look = boatPos - pos;
        Quaternion rot = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look, Vector3.up)
                                                     : Quaternion.LookRotation(_angelLine, Vector3.up);
        cam.transform.SetPositionAndRotation(pos, rot);

        // Like a Cut camera: the fog repellers this view sees are forced on.
        var   outCam = Camera.main;
        float aspect = outCam != null ? outCam.aspect : cam.Lens.Aspect;
        FogFieldManager.SetFixedView(pos, rot, cam.Lens.FieldOfView, aspect,
                                     cam.Lens.NearClipPlane, cam.Lens.FarClipPlane);
    }

    /// <summary>
    /// A node's Camera Influence the boat is in (<see cref="LevelSelectCameraInfluence"/>), laid over
    /// the shot just placed. Influence draws the camera towards the node's camera by its amounts,
    /// keeping the distance from the boat; Cut puts the view on the node's camera — outright, or
    /// moving there over its Transition Time. Anchored with Q, the shot is the ordinary one — a cut
    /// away, and a cut back in on setting off.
    /// </summary>
    private void ApplyCameraInfluence()
    {
        // A screen whose picture is up has the view outright — see LevelSelectScreenCamera.
        var   screen    = LevelSelectScreenCamera.Live;
        float weight    = 0f;
        var   influence = IsAnchored || screen != null
            ? null : LevelSelectCameraInfluence.Strongest(_boatTarget.position, out weight);
        var   pulling   = influence != null && influence.mode == LevelSelectCameraInfluence.Mode.Influence ? influence : null;
        var   cutting   = influence != null && influence.mode == LevelSelectCameraInfluence.Mode.Cut       ? influence : null;

        // The lens the camera rests at is whatever it held while nothing was pulling it, and it
        // goes straight back to that once nothing is.
        if (!_lensInfluenced) _restFov = cam.Lens.FieldOfView;

        // The follow shot, drawn by an Influence box if the boat is in one.
        if (pulling != null) InfluenceShot(pulling, weight);
        Vector3    shotPos = cam.transform.position;
        Quaternion shotRot = cam.transform.rotation;
        float      shotFov = pulling != null ? Mathf.Lerp(_restFov, pulling.FieldOfView, weight * pulling.lens) : _restFov;

        // Q and a screen's picture take the view straight off a Cut camera, and give it straight back.
        if (IsAnchored || screen != null) SnapCut();
        else                              StepCut(cutting);
        float cutShare = Mathf.SmoothStep(0f, 1f, _cutT);

        float lensFov = shotFov;
        if (screen != null)
        {
            cam.transform.SetPositionAndRotation(screen.transform.position, screen.transform.rotation);
            lensFov = screen.FieldOfView;
        }
        else if (_cutFrom != null || _cutTo != null)
        {
            CutPose(_cutFrom, shotPos, shotRot, out Vector3 fromPos, out Quaternion fromRot);
            CutPose(_cutTo,   shotPos, shotRot, out Vector3 toPos,   out Quaternion toRot);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, cutShare),
                                                 Quaternion.Slerp(fromRot, toRot, cutShare));
            lensFov = Mathf.Lerp(_cutFrom != null ? _cutFrom.FieldOfView : shotFov,
                                 _cutTo   != null ? _cutTo.FieldOfView   : shotFov, cutShare);
        }

        // On (or moving to or from) a Cut camera: every fog repeller in the view it gives is forced on.
        if (screen == null && (_cutFrom != null || _cutTo != null))
        {
            var   outCam = Camera.main;
            float aspect = outCam != null ? outCam.aspect : cam.Lens.Aspect;
            FogFieldManager.SetFixedView(cam.transform.position, cam.transform.rotation, lensFov,
                                         aspect, cam.Lens.NearClipPlane, cam.Lens.FarClipPlane);
        }
        else FogFieldManager.ClearFixedView();

        DebugCamInfluence(influence, weight);

        if (screen != null || _cutFrom != null || _cutTo != null || (pulling != null && weight * pulling.lens > 0f))
        {
            cam.Lens.FieldOfView = lensFov;
            _lensInfluenced      = true;
        }
        else if (_lensInfluenced)
        {
            cam.Lens.FieldOfView = _restFov;
            _lensInfluenced      = false;
        }

        // A screen is small and stood close to, so its camera's near clip is taken too, and the
        // camera's own put back the moment the view leaves it.
        if (screen != null)
        {
            if (!_nearHeld) _restNear = cam.Lens.NearClipPlane;
            cam.Lens.NearClipPlane = screen.NearClipPlane;
            _nearHeld = true;
        }
        else if (_nearHeld)
        {
            cam.Lens.NearClipPlane = _restNear;
            _nearHeld = false;
        }

        // The influence's own fog distance, coming in with the pull, or with the move to a Cut camera
        // (all at once for a straight cut).
        float pushed  = DistantFadeSettings.PushedRadius;
        float shotFog = pulling != null && pulling.overrideFogDistance
            ? Mathf.Lerp(pushed, pulling.fogDistance, weight) : pushed;
        if ((pulling  != null && pulling.overrideFogDistance)  ||
            (_cutFrom != null && _cutFrom.overrideFogDistance) ||
            (_cutTo   != null && _cutTo.overrideFogDistance))
        {
            _fogWritten = Mathf.Lerp(CutFog(_cutFrom, shotFog, pushed), CutFog(_cutTo, shotFog, pushed), cutShare);
            DistantFadeSettings.RadiusOverride = _fogWritten;
            _fogHeld = true;
        }
        else ReleaseInfluenceFog();

        // The depth of field focuses on the screen too, or on the influence's View Target, and goes back
        // to its own focus (the boat) after.
        if (_volume == null) _volume = cam.GetComponent<CinemachineVolumeSettings>();
        if (_volume == null) return;
        Transform focusOn    = null;
        float     focusShare = 1f;
        // The Angel View stands in for whatever shot is under it, so it keeps the boat it looks at in
        // focus as she carries the camera nearer and further.
        bool angelView = screen == null && _angelView && _angel != null;
        if (screen != null) focusOn = screen.FocusTarget;
        else if (angelView) focusOn = _boatTarget;
        else if (_cutTo  != null && _cutTo.FocusOn(_boatTarget)   != null) { focusOn = _cutTo.FocusOn(_boatTarget);   focusShare = cutShare; }
        else if (_cutFrom != null && _cutFrom.FocusOn(_boatTarget) != null) { focusOn = _cutFrom.FocusOn(_boatTarget); focusShare = 1f - cutShare; }
        else if (pulling  != null) { focusOn = pulling.FocusOn(_boatTarget); focusShare = weight; }

        if (focusOn != null)
        {
            if (!_focusHeld)
            {
                _restFocus       = _volume.FocusTracking;
                _restFocusTarget = _volume.FocusTarget;
                _restFocusOffset = _volume.FocusOffset;
            }
            _volume.FocusTracking = CinemachineVolumeSettings.FocusTrackingMode.CustomTarget;
            _volume.FocusTarget   = focusOn;
            // Part way in, the focus distance sits between its own and the target's: the offset makes up
            // the difference from the target's distance, which is what Custom Target measures.
            float toTarget = Vector3.Distance(cam.transform.position, focusOn.position);
            _volume.FocusOffset = focusShare >= 1f
                ? _restFocusOffset
                : Mathf.Lerp(RestFocusDistance(), toTarget + _restFocusOffset, focusShare) - toTarget;
            _focusHeld = true;
        }
        else if (_focusHeld)
        {
            _volume.FocusTracking = _restFocus;
            _volume.FocusTarget   = _restFocusTarget;
            _volume.FocusOffset   = _restFocusOffset;
            _focusHeld = false;
        }

        // Blur Distance: the lens worked out so the background is fully blurred from there back, coming in with
        // the pull and with the move to or from a Cut camera, as the focus does. A screen keeps the own lens.
        if (screen != null || angelView || !(Blurs(pulling) || Blurs(_cutFrom) || Blurs(_cutTo)))
        {
            ReleaseBlur();
            return;
        }
        if (!HoldBlur()) return;
        float focus    = FocusDistance(_volume.FocusTracking, _volume.FocusTarget, _volume.FocusOffset);
        float own      = BlurDistanceLens.Strength(_ownAperture, _ownFocal, focus);
        float shotBlur = pulling != null ? Mathf.Lerp(own, BlurOf(pulling, own, focus), weight) : own;
        float blur     = Mathf.Lerp(CutBlur(_cutFrom, shotBlur, own, focus), CutBlur(_cutTo, shotBlur, own, focus), cutShare);
        BlurDistanceLens.Apply(_blurDof, blur, focus, _ownFocal);
    }

    private static bool Blurs(LevelSelectCameraInfluence influence) => influence != null && influence.blurDistance > 0f;

    // The blur an influence asks for at this focus: its Blur Distance's, else the own lens's.
    private static float BlurOf(LevelSelectCameraInfluence influence, float own, float focus)
    {
        float wanted = influence != null ? BlurDistanceLens.Wanted(influence.blurDistance, focus) : 0f;
        return wanted > 0f ? wanted : own;
    }

    // As CutFog: the follow shot's blur for no Cut camera, else that camera's.
    private static float CutBlur(LevelSelectCameraInfluence cut, float shotBlur, float own, float focus)
        => cut == null ? shotBlur : BlurOf(cut, own, focus);

    // The follow camera wears a copy of its own profile while a Blur Distance holds its lens, so the asset is
    // never written; Cinemachine takes the copy's Aperture and Focal Length every frame.
    private bool HoldBlur()
    {
        if (_blurCopy != null) return _blurDof != null;

        var source = _volume.Profile;
        if (source == null || !source.TryGet(out UnityEngine.Rendering.Universal.DepthOfField own))
        {
            if (!_blurWarned)
                Debug.LogWarning($"[BlurDistance] The follow camera's profile '{(source != null ? source.name : "none")}' " +
                                 "has no Depth of Field — Blur Distance has nothing to blur with.");
            _blurWarned = true;
            return false;
        }

        _blurProfileWas = source;
        _ownAperture    = own.aperture.value;
        _ownFocal       = own.focalLength.value;
        _blurCopy       = BlurDistanceLens.CopyProfile(source, " (blur distance)");
        _blurCopy.TryGet(out _blurDof);
        _volume.Profile = _blurCopy;
        _volume.InvalidateCachedProfile();
        Debug.Log($"[BlurDistance] Follow camera holds '{source.name}' in a copy (own lens f/{_ownAperture:0.##}, {_ownFocal:0.#} mm).");
        return _blurDof != null;
    }

    private void ReleaseBlur()
    {
        if (_blurCopy == null) return;
        if (_volume != null && _volume.Profile == _blurCopy)
        {
            _volume.Profile = _blurProfileWas;
            _volume.InvalidateCachedProfile();
        }
        Debug.Log($"[BlurDistance] Follow camera back on '{(_blurProfileWas != null ? _blurProfileWas.name : "none")}' " +
                  $"(last lens f/{(_blurDof != null ? _blurDof.aperture.value : 0f):0.##}, " +
                  $"{(_blurDof != null ? _blurDof.focalLength.value : 0f):0.#} mm).");
        BlurDistanceLens.DestroyCopy(_blurCopy);
        _blurCopy       = null;
        _blurDof        = null;
        _blurProfileWas = null;
    }

    private UnityEngine.Rendering.VolumeProfile          _blurProfileWas;
    private UnityEngine.Rendering.VolumeProfile          _blurCopy;
    private UnityEngine.Rendering.Universal.DepthOfField _blurDof;
    private float _ownAperture;
    private float _ownFocal;
    private bool  _blurWarned;

    // The focus distance the camera's own Focus Tracking gives, measured the way CinemachineVolumeSettings
    // measures it.
    private float RestFocusDistance() => FocusDistance(_restFocus, _restFocusTarget, _restFocusOffset);

    // The focus distance this Focus Tracking gives, measured the way CinemachineVolumeSettings measures it.
    private float FocusDistance(CinemachineVolumeSettings.FocusTrackingMode tracking, Transform target, float offset)
    {
        Vector3 at = cam.transform.position;
        switch (tracking)
        {
            case CinemachineVolumeSettings.FocusTrackingMode.LookAtTarget:
                return offset + (at - cam.State.ReferenceLookAt).magnitude;
            case CinemachineVolumeSettings.FocusTrackingMode.FollowTarget:
                return offset + (cam.Follow != null ? (at - cam.Follow.position).magnitude : 0f);
            case CinemachineVolumeSettings.FocusTrackingMode.CustomTarget:
                return offset + (target != null ? (at - target.position).magnitude : 0f);
            case CinemachineVolumeSettings.FocusTrackingMode.Camera:
                return offset;
            default:   // None: the profile's own Focus Distance
                return _volume.Profile != null &&
                       _volume.Profile.TryGet(out UnityEngine.Rendering.Universal.DepthOfField dof)
                    ? dof.focusDistance.value : offset;
        }
    }

    // The Cut camera the view is on or moving to (null: the follow shot), the one it is moving from,
    // and how far along that move it is (1: there). Each move takes the Transition Time of the camera
    // being moved to, or of the one being left for the follow shot; a Cut blend is all at once.
    private LevelSelectCameraInfluence _cutFrom;
    private LevelSelectCameraInfluence _cutTo;
    private float                      _cutT    = 1f;
    private bool                       _cutSnap = true;   // the next change is a straight cut

    private void StepCut(LevelSelectCameraInfluence cut)
    {
        if (cut != _cutTo)
        {
            // Back to where it was moving from: turn round part way rather than start over.
            _cutT    = cut == _cutFrom ? 1f - _cutT : 0f;
            _cutFrom = _cutTo;
            _cutTo   = cut;
        }

        var by = _cutTo != null ? _cutTo : _cutFrom;
        if (_cutSnap || by == null || by.blend == LevelSelectCameraInfluence.Blend.Cut || by.transitionTime <= 0f)
            _cutT = 1f;
        else
            _cutT = Mathf.MoveTowards(_cutT, 1f, Time.deltaTime / by.transitionTime);

        if (_cutT >= 1f) _cutFrom = null;
        _cutSnap = false;
    }

    // Off any Cut camera at once, and straight onto one after.
    private void SnapCut()
    {
        _cutFrom = _cutTo = null;
        _cutT    = 1f;
        _cutSnap = true;
    }

    // Where a Cut camera puts the view: on the camera, fixed or turned to the boat. Null: the follow shot.
    // The boat is taken from the boat itself, not the orbit pivot: the pivot is a child of this camera,
    // so it is carried off the boat as soon as the camera is placed.
    private void CutPose(LevelSelectCameraInfluence cut, Vector3 shotPos, Quaternion shotRot,
                         out Vector3 position, out Quaternion rotation)
    {
        if (cut == null) { position = shotPos; rotation = shotRot; return; }
        position = cut.transform.position;
        Vector3 toBoat = FollowPoint(_boatTarget.position) - position;
        rotation = cut.lookAt == LevelSelectCameraInfluence.LookAt.FollowBoat && toBoat.sqrMagnitude > 1e-8f
            ? Quaternion.LookRotation(toBoat, Vector3.up)
            : cut.transform.rotation;
    }

    // The fog distance on a Cut camera: its own if it overrides, else the world's. Null: the follow shot's.
    private static float CutFog(LevelSelectCameraInfluence cut, float shotFog, float pushed)
        => cut == null ? shotFog : cut.overrideFogDistance ? cut.fogDistance : pushed;

    // Lets go of the influence's fog distance - unless something else (a camera sequence's shot) has
    // set its own since.
    private void ReleaseInfluenceFog()
    {
        if (!_fogHeld) return;
        if (DistantFadeSettings.RadiusOverride == _fogWritten) DistantFadeSettings.RadiusOverride = null;
        _fogHeld = false;
    }

    // ── DEBUG (camera influence) — remove once the cause is confirmed ──
    private LevelSelectCameraInfluence _dbgInfluence;
    private Vector3    _dbgCamPos;
    private Quaternion _dbgCamRot;
    private bool       _dbgHasLast;
    private float      _dbgNext;
    private float      _dbgAcrossNext;
    private int        _dbgAlongSign;

    private void DebugCamInfluence(LevelSelectCameraInfluence influence, float weight)
    {
        Vector3    pos = cam.transform.position;
        Quaternion rot = cam.transform.rotation;

        if (influence != _dbgInfluence)
        {
            var box = influence != null ? influence : _dbgInfluence;
            Vector3 local = box != null ? Quaternion.Inverse(box.boxRotation) * (_boatTarget.position - box.boxCentre) : Vector3.zero;
            Debug.Log($"[CamInfluenceDebug] SWITCH {(_dbgInfluence != null ? _dbgInfluence.name : "none")} -> " +
                      $"{(influence != null ? influence.name : "none")} weight={weight:F2} frame={Time.frameCount} " +
                      $"boatLocalInBox={local} halfSize={(box != null ? box.boxSize * 0.5f : Vector3.zero)} " +
                      $"boatPos={_boatTarget.position} anchored={IsAnchored}");
            _dbgInfluence = influence;
            _dbgAlongSign = 0;
        }

        if (influence != null && _dbgHasLast)
        {
            float moved   = Vector3.Distance(pos, _dbgCamPos);
            float turned  = Quaternion.Angle(rot, _dbgCamRot);
            float dt      = Mathf.Max(Time.deltaTime, 1e-4f);
            bool  jump    = turned / dt > 90f || moved / dt > 30f;
            if (jump || Time.time >= _dbgNext)
            {
                _dbgNext = Time.time + 0.5f;
                Vector3 toBoat = FollowPoint(_boatTarget.position) - pos;
                float offCentre = Vector3.Angle(rot * Vector3.forward, toBoat);
                Debug.Log($"[CamInfluenceDebug] {(jump ? "JUMP" : "tick")} '{influence.name}' mode={influence.mode} look={influence.lookAt} " +
                          $"weight={weight:F2} frame={Time.frameCount} dt={dt:F4} moved={moved:F3} turned={turned:F2}deg " +
                          $"boatOffCentre={offCentre:F2}deg camPos={pos} camEuler={rot.eulerAngles} pivot={FollowPoint(_boatTarget.position)} " +
                          $"distToBoat={toBoat.magnitude:F2}");
            }
        }

        _dbgCamPos  = pos;
        _dbgCamRot  = rot;
        _dbgHasLast = true;
    }

    private CinemachineVolumeSettings                   _volume;
    private bool                                        _focusHeld;
    private CinemachineVolumeSettings.FocusTrackingMode _restFocus;
    private Transform                                   _restFocusTarget;
    private float                                       _restFocusOffset;
    private bool                                        _fogHeld;
    private float                                       _fogWritten;

    private bool  _lensInfluenced;
    private float _restFov;
    private bool  _nearHeld;
    private float _restNear;

    /// <summary>
    /// Influence: the camera moves towards the node camera's distance from the follow point, then
    /// swings round the follow point at that distance — up or down towards the node camera's
    /// height, and across the river towards its side — then turns towards its facing. Each by its own amount, all scaled by how far into the box the
    /// boat is. The glance the follow put on the camera's head is kept.
    /// </summary>
    private void InfluenceShot(LevelSelectCameraInfluence influence, float weight)
    {
        Vector3 pivot  = FollowPoint(_boatTarget.position);
        Vector3 offset = cam.transform.position - pivot;
        float   d      = offset.magnitude;
        if (d < 0.0001f) return;

        Vector3    dir  = offset / d;
        // Whatever the follow turned the head by on top of looking at the follow point.
        Quaternion head = Quaternion.Inverse(Quaternion.LookRotation(-dir, Vector3.up)) * cam.transform.rotation;

        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        flat = flat.sqrMagnitude > 1e-8f ? flat.normalized : -_boatTarget.forward;
        float   y      = dir.y;
        Vector3 target = influence.transform.position;

        // Distance: from the follow point, towards the node camera's — first, so Height and Across
        // are worked out at the distance the camera ends up at.
        float distanceShare = weight * influence.distance;
        if (distanceShare > 0f)
            d = Mathf.Max(Mathf.Lerp(d, Vector3.Distance(target, pivot), distanceShare), 0.0001f);

        // Height: the camera's height above the follow point at this distance, towards the node camera's.
        float heightShare = weight * influence.height;
        if (heightShare > 0f)
            y = Mathf.Lerp(y, Mathf.Clamp((target.y - pivot.y) / d, -1f, 1f), heightShare);
        y = Mathf.Clamp(y, -MaxInfluenceRise, MaxInfluenceRise);

        // Across: the camera's place across the river at this distance, towards the node camera's.
        // Which end of the river it stands at (behind or ahead of the boat) is kept.
        float acrossShare = weight * influence.across;
        float flatRadius  = d * Mathf.Sqrt(1f - y * y);
        if (acrossShare > 0f && flatRadius > 0.0001f)
        {
            Vector3 acrossAxis = influence.AcrossAxis;
            acrossAxis.y = 0f;
            if (acrossAxis.sqrMagnitude > 1e-8f)
            {
                acrossAxis.Normalize();
                Vector3 alongAxis = Vector3.Cross(acrossAxis, Vector3.up);

                float side   = Vector3.Dot(flat, acrossAxis);
                float along  = Vector3.Dot(flat, alongAxis);
                float wanted = Mathf.Clamp(Vector3.Dot(target - pivot, acrossAxis) / flatRadius, -1f, 1f);
                float sideBefore = side, alongBefore = along;
                side  = Mathf.Lerp(side, wanted, acrossShare);
                along = (along >= 0f ? 1f : -1f) * Mathf.Sqrt(Mathf.Max(0f, 1f - side * side));
                flat  = acrossAxis * side + alongAxis * along;

                bool alongFlipped = _dbgAlongSign != 0 && (along >= 0f ? 1 : -1) != _dbgAlongSign;
                _dbgAlongSign = along >= 0f ? 1 : -1;
                if (alongFlipped || Time.time >= _dbgAcrossNext)
                {
                    _dbgAcrossNext = Time.time + 0.5f;
                    Debug.Log($"[CamInfluenceDebug] ACROSS{(alongFlipped ? " ALONG-FLIPPED" : "")} '{influence.name}' share={acrossShare:F2} " +
                              $"sideBefore={sideBefore:F2} alongBefore={alongBefore:F2} wanted={wanted:F2} side={side:F2} along={along:F2} " +
                              $"flatRadius={flatRadius:F2} y={y:F2} d={d:F2} targetAcross={Vector3.Dot(target - pivot, acrossAxis):F2} " +
                              $"boatYaw={_boatTarget.eulerAngles.y:F1} acrossAxis={acrossAxis}");
                }
            }
        }

        dir = flat * Mathf.Sqrt(1f - y * y) + Vector3.up * y;

        Quaternion rotation = Quaternion.LookRotation(-dir, Vector3.up) * head;

        // Aim: towards the node camera's own facing.
        float aimShare = weight * influence.aim;
        if (aimShare > 0f)
            rotation = Quaternion.Slerp(rotation, influence.transform.rotation, aimShare);

        cam.transform.position = pivot + dir * d;
        cam.transform.rotation = rotation;
    }

    /// <summary>How near straight above or below the follow point the Height pull may take the
    /// camera, as a share of its distance — short of overhead, where the facing turns over.</summary>
    private const float MaxInfluenceRise = 0.98f;

    // How far in the low-angle zoom should be for the current pitch while turning about the boat:
    // 0 at the scroll zoom, 1 all the way in. Measured as a level from the boat, like the floor:
    // where the camera would sit in the normal shot at the scroll zoom. Above the start height it is
    // 0; below it the zoom goes in, reaching 1 at the height floor.
    private float LowAngleZoomIn()
    {
        float height = ZoomedFollowOffset + TargetDistance * Mathf.Sin(_pitch * Mathf.Deg2Rad);

        if (height >= lowAngleZoomStartHeight)
            return 0f;

        float span = lowAngleZoomStartHeight - heightFloor;
        if (span <= 0.001f) return 1f;

        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(heightFloor, lowAngleZoomStartHeight, height));
    }

    // Hard floor on how low the camera can sit. The orbit puts the camera at a height of
    // distance × sin(pitch) above the follow point, which sits CurrentFollowOffset above the
    // boat — so holding the floor means a minimum pitch of asin((floor − offset) / distance), which
    // automatically steepens as the zoom pulls the camera in. A floor below the boat is allowed.
    private void ClampCameraHeight()
    {
        if (!limitCameraHeight) return;

        float floorPitch = FloorPitch(_currentDistance);

        if (_pitch < floorPitch)
            _pitch = Mathf.Min(floorPitch, pitchMax);
    }

    // The lowest pitch that keeps the camera on or above the Height Floor at this distance.
    // Closer than the floor allows, no pitch can satisfy it — go fully overhead. Far enough
    // below that no pitch reaches it, the floor asks for nothing.
    private float FloorPitch(float distance)
    {
        float ratio = Mathf.Clamp((heightFloor - CurrentFollowOffset) / Mathf.Max(distance, 0.001f), -1f, 1f);
        return Mathf.Asin(ratio) * Mathf.Rad2Deg;
    }

    private void Update()
    {
        if (cam == null || _orbitPivot == null || _boatTarget == null || !IsControlEnabled)
        {
            ReleaseCursor();
            return;
        }

        if (angelViewKey != KeyCode.None && Input.GetKeyDown(angelViewKey))
        {
            _angelView     = !_angelView;
            _angelSmoothed = false;
            Debug.Log($"[CameraController] Angel View {(_angelView ? "on" : "off")}");
        }

        // Scroll zoom. The zoom is what is kept, so the resting shot returns to it rather than to
        // a distance that has forgotten the height it was paired with.
        // While the Tab map is open the scroll wheel zooms the map, not the camera.
        float scroll = LevelSelectMapUI.IsOpen ? 0f : Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) >= 0.01f)
        {
            float wanted = Mathf.Clamp(RestDistance * _zoom - scroll * zoomSpeed, minDistance, maxDistance);
            _zoom = wanted / RestDistance;
        }

        // Turning about the boat, offered only while it is anchored, and taken from where the
        // mouse is moved rather than from a button held down.
        if (IsAnchored)
        {
            CaptureCursor();

            float turn = orbitSpeed * orbitingMouseSensitivity * Time.deltaTime;
            _yaw   += Input.GetAxis("Mouse X") * turn;
            _pitch -= Input.GetAxis("Mouse Y") * turn;
            _pitch  = Mathf.Clamp(_pitch, pitchMin, pitchMax);

            // Let the eases go, so the swing back in behind the boat starts from rest.
            _yawVelocity = _pitchVelocity = 0f;

            // Q has the angles outright; setting off again swings back in behind the stern, on
            // the reset's time.
            _lookYaw = _lookPitch = 0f;
            _resettingToFollow = true;
        }
        else
        {
            ReleaseCursor();
            NudgeLook();
        }
    }

    /// <summary>Sailing, not held by Q, a display point, the intro or a menu.</summary>
    private bool IsUnderWay => boatControl != null && !boatControl.IsAnchored &&
                               !boatControl.IntroMode && !boatControl.ControlsFrozen;

    /// <summary>
    /// Under way the mouse nudges the shot round the boat: Q's turning, at Q's speed, held to the
    /// Under Way Look Share of Q's reach. Only the point the follow eases towards moves, so the
    /// camera drifts there on the catch-up time and slows into the limits rather than stopping
    /// dead. A second of the mouse lying still lets the nudge go, and the camera eases back in
    /// behind the boat on Reset To Follow Default Duration. Anything that stops the boat lets it
    /// go at once.
    /// </summary>
    private void NudgeLook()
    {
        if (!IsUnderWay || underWayLookShare <= 0f)
        {
            LetNudgeGo();
            _mouseStillFor = 0f;
            return;
        }

        // Paused, or a Cut camera or screen has the view: the follow shot is out of sight, so it
        // is not turned where it cannot be seen. The nudge is kept for when the view comes back.
        if (PauseManager.IsPaused || _cutTo != null || LevelSelectScreenCamera.Live != null) return;

        float mouseX = Input.GetAxis("Mouse X") * orbitingMouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * orbitingMouseSensitivity;

        // The mouse left still: after a second the nudge lets go, and the camera swings back in
        // behind the boat on Reset To Follow Default Duration.
        if (Mathf.Abs(mouseX) > 0.0001f || Mathf.Abs(mouseY) > 0.0001f)
        {
            _mouseStillFor = 0f;
        }
        else
        {
            _mouseStillFor += Time.deltaTime;
            if (_mouseStillFor >= MouseStillReturnDelay)
            {
                LetNudgeGo();
                return;
            }
        }

        float yawReach  = 180f * underWayLookShare;
        float restPitch = Mathf.Clamp(FollowPitch, pitchMin, pitchMax);

        _lookYaw   += mouseX * orbitSpeed * Time.deltaTime;
        _lookPitch -= mouseY * orbitSpeed * Time.deltaTime;

        // Down, the Height Floor may stop the camera before the share does; the nudge stops there
        // too, so moving the mouse back answers at once rather than unwinding a reach unseen.
        float lowest = Mathf.Min(0f, (pitchMin - restPitch) * underWayLookShare);
        if (limitCameraHeight)
            lowest = Mathf.Max(lowest, Mathf.Min(0f, FloorPitch(FollowDistance) - restPitch));

        _lookYaw   = Mathf.Clamp(_lookYaw, -yawReach, yawReach);
        _lookPitch = Mathf.Clamp(_lookPitch, lowest,
                                 Mathf.Max(0f, (pitchMax - restPitch) * underWayLookShare));
    }

    /// <summary>Drops the under-way nudge; if there was one, the camera swings back in behind the
    /// boat on Reset To Follow Default Duration.</summary>
    private void LetNudgeGo()
    {
        if (_lookYaw != 0f || _lookPitch != 0f) _resettingToFollow = true;
        _lookYaw = _lookPitch = 0f;
    }

    /// <summary>Holds the pointer in the middle of the screen and hides it, remembering how it was
    /// so the map's own cursor comes back untouched.</summary>
    private void CaptureCursor()
    {
        if (!lockCursorWhileOrbiting || _isOrbiting) return;

        _cursorLockBeforeOrbit    = Cursor.lockState;
        _cursorVisibleBeforeOrbit = Cursor.visible;
        _isOrbiting               = true;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible   = false;
    }

    private void ReleaseCursor()
    {
        if (!_isOrbiting) return;

        Cursor.lockState = _cursorLockBeforeOrbit;
        Cursor.visible   = _cursorVisibleBeforeOrbit;
        _isOrbiting      = false;
    }

    private void OnDisable()
    {
        ReleaseCursor();
        ReleaseInfluenceFog();
        ReleaseBlur();
        FogFieldManager.ClearFixedView();
    }

#if UNITY_EDITOR
    /// <summary>The resting shot the camera holds under way, shown from where the boat starts.</summary>
    public void EditorPreviewFollow()
    {
        float yaw = previewTarget != null ? previewTarget.eulerAngles.y : 0f;
        InternalEditorPreview(RestPitch, yaw, RestDistance * Mathf.Max(defaultZoom, 0.01f),
                              "Preview Camera Follow Position");

        // The lens is half of what the shot looks like, so the preview wears it too.
        if (cam != null && defaultVerticalFOV > 0f)
        {
            Undo.RecordObject(cam, "Preview Camera Follow Lens");
            ApplyDefaultLens();
        }
    }

    private void InternalEditorPreview(float p, float y, float d, string undoName)
    {
        if (cam == null) return;

        // Use the stored preview origin (boat's game-start world position) if set by spawner.
        // Fall back to the previewTarget transform, then search the scene.
        Vector3 pivot;
        if (previewOrigin != Vector3.zero)
        {
            pivot = previewOrigin;
        }
        else
        {
            Transform target = previewTarget;
            if (target == null)
            {
                var boat = Object.FindAnyObjectByType<LevelSelectBoatControl>();
                if (boat != null) target = boat.BoatTransform;
            }
            if (target == null || target == cam.transform)
            {
                Debug.LogWarning("[CameraController] No valid preview target found. Set 'Preview Origin' or assign the Boat to 'Preview Target'.");
                return;
            }
            pivot = target.position;
        }

        // The offset scaled with the zoom being shown, as it is in play.
        pivot += Vector3.up * (followTargetVerticalOffset * d / RestDistance);

        Undo.RecordObject(cam.transform, undoName);

        d = Mathf.Max(d, 0.1f);
        Quaternion rotation = Quaternion.Euler(p, y, 0f);
        cam.transform.position = pivot + rotation * (Vector3.back * d);
        cam.transform.rotation = rotation;
    }
#endif
}
