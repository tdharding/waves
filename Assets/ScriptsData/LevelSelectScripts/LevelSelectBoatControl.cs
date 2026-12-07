using UnityEngine;

/// <summary>
/// The boat on the level select map — driven, not carried.
///
/// It steers and drives the way the boat in a level does: the arrow keys turn it, it makes
/// its own way forward, Space opens the throttle and Shift eases off it for a tighter turn.
/// Where it can go is decided by the banks the Level Select Designer lays either side of the
/// water, not by a curve it is pinned to, so a turning is taken rather than asked for.
///
/// Height is the one thing it does not choose: every step it looks down for the water under
/// it and sits on that surface, which is how a river that climbs carries it up with it.
///
/// The rails this replaced are kept, in full, under Archive/LevelSelectOnRails.
/// </summary>
public class LevelSelectBoatControl : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The boat itself. Left empty, LevelSelectDataController wires it at load.")]
    [SerializeField] private Transform _boatTransform;
    [SerializeField] private Rigidbody _boatBody;

    [Header("Visual")]
    [Tooltip("The Lean object the hull sits under — tipped by the Slope Lean and rolled by the Turn Lean. " +
             "Built by the Level Designer's Player Boat deploy.")]
    [SerializeField] private Transform _meshTransform;

    /// <summary>The name of the boat's Lean child — the hull sits under it, and only the Slope
    /// Lean and Turn Lean turn it. The designer builds it; LevelSelectDataController finds it by this.</summary>
    public const string LeanName = "Lean";

    [Header("Preset")]
    [Tooltip("How the boat drives, turns, sits on the water and leans — tuned in Tools > Level " +
             "Design > Boat Control Tuner. Empty, the boat uses the preset's defaults.")]
    [SerializeField] private LevelSelectBoatControlPreset preset;

    /// <summary>The settings the boat runs on: the Boat Control Tuner's working copy while it is
    /// live for this preset, else the preset, else the defaults.</summary>
    private LevelSelectBoatControlPreset Tune => LevelSelectBoatControlPreset.Resolve(preset);

    /// <summary>The preset in this boat control's Preset slot (may be empty).</summary>
    public LevelSelectBoatControlPreset Preset => preset;

    /// <summary>The values the boat is running on right now (see <see cref="Tune"/>) — read by the
    /// boat's <see cref="BoatKnockOff"/> for its Collision settings.</summary>
    public LevelSelectBoatControlPreset Settings => Tune;

    [Header("Debug")]
    [SerializeField] private bool debugMovement = false;

    // TEMP wave-sync debug (2026-11-21) — remove once the boat/wave drift is found.
    [SerializeField] private bool debugWaveSync = true;
    private float _sampleTime;          // Time.time when HoldOnSurface last sampled (fixedTime in a step)
    private float _nextWaveSyncLog;

    // ── State ──────────────────────────────────────────────────────
    private float _currentSpeed;
    private float _currentTurnInput;
    private float _steerKey;            // the arrow held this step: -1 left, 1 right, 0 none

    private Transform _shoulder;        // the boat design's Shoulder, found under the Lean
    private float     _shoulderYaw;     // how far it is turned ahead of the boat, in degrees
    private float _surfaceY;
    private bool  _hasSurface;

    private float _slopeTarget;        // the slope under the boat this step, in degrees
    private float _slopeAngle;         // the same, eased
    private float _slopeVelocity;

    private float _turnLean;           // the hull's roll into the turn, in degrees, eased
    private float _turnLeanVelocity;

    private bool _anchored;
    private bool _keyLocked;
    private bool _lookLocked;

    private int  _waterMask;
    private bool _waterMaskFound;

    /// <summary>The Water layer, worked out the first time it is wanted — the data controller
    /// wires the boat from its own Awake, which runs before this script's.</summary>
    private int WaterMask
    {
        get
        {
            if (!_waterMaskFound)
            {
                _waterMask      = LayerMask.GetMask("Water");
                _waterMaskFound = true;
            }
            return _waterMask;
        }
    }

    // ── Public API ─────────────────────────────────────────────────

    /// <summary>Stops the boat dead — used while a menu or the intro has the floor.</summary>
    public bool ControlsFrozen { get; set; }

    /// <summary>The intro drives the boat down the river with the player's hands off it.</summary>
    public bool IntroMode { get; set; }

    /// <summary>
    /// Whether the boat is anchored to look around. A mode rather than a key held down: the
    /// camera takes the mouse outright while this is on, and a mouse being used to look with
    /// is not one that can also be holding a key. The camera reads this to offer turning
    /// about the boat rather than following along behind it.
    /// </summary>
    public bool HeldByPlayer => _anchored && !IntroMode && !ControlsFrozen;

    /// <summary>
    /// Whether the camera may be turned about the boat. Anchoring to look around offers it;
    /// standing at a display point takes it away again, so while a poster is up the boat is
    /// still and the view is still with it — one shot, held, rather than a scene you can swing
    /// the camera around behind.
    /// </summary>
    public bool CanLookAround => HeldByPlayer && !_lookLocked;

    /// <summary>True while the boat is being held still, whoever asked for it.</summary>
    public bool IsAnchored => _anchored;

    /// <summary>
    /// Drops or lifts the anchor from something other than the key — an interact point holding
    /// the boat still while a poster is up, say. The mode is the same one the key sets, so the
    /// camera behaves the same way either way.
    /// </summary>
    public void SetAnchored(bool anchored) => _anchored = anchored;

    /// <summary>
    /// Withholds the key while something else owns the anchor — the boat cannot be sailed out
    /// from under whatever is on screen. What set the anchor can still lift it; only the
    /// player's key is held back.
    /// </summary>
    public void SetKeyLocked(bool locked) => _keyLocked = locked;

    /// <summary>True while something else owns the anchor and the player's key is held back.</summary>
    public bool KeyLocked => _keyLocked;

    /// <summary>
    /// Holds the view where it is as well as the boat — what a display point asks for, so the
    /// mouse is not off turning the camera while what it opened is on screen.
    /// </summary>
    public void SetLookLocked(bool locked) => _lookLocked = locked;

    /// <summary>True while the camera is being held facing as well as the boat held still.</summary>
    public bool LookLocked => _lookLocked;

    public Transform BoatTransform => _boatTransform;
    public Transform MeshTransform => _meshTransform;

    public float CurrentSpeed => _currentSpeed;

    /// <summary>
    /// The slope of the water under the boat along its heading, in degrees and eased: positive
    /// running downhill ahead of the bow, negative climbing. The hull tips by it and the camera
    /// reads it to lift itself over a drop.
    /// </summary>
    public float SlopeAngle => _slopeAngle;

    /// <summary>
    /// CurrentSpeed as 0..1 against the boat's own top speed. The mirror of
    /// BoatMovement.Speed01, normalised the same way, so an effect written against the arena
    /// boat reads the same number here without knowing which boat it is following.
    /// </summary>
    public float Speed01 =>
        Tune.boostedMoveSpeed > 0f ? Mathf.InverseLerp(0f, Tune.boostedMoveSpeed, _currentSpeed) : 0f;

    /// <summary>Where the boat is and which way it faces — what gets written down when the
    /// player leaves the map.</summary>
    public Vector3 Position => _boatTransform != null ? _boatTransform.position : transform.position;
    public float   Heading  => _boatTransform != null ? _boatTransform.eulerAngles.y : 0f;

    // ── Lifecycle ──────────────────────────────────────────────────

    private void Awake()
    {
        if (WaterMask == 0)
            Debug.LogWarning("[LevelSelectBoatControl] No 'Water' layer — the boat has no " +
                             "surface to sit on and will hold whatever height it starts at.", this);
    }

    private void Start()
    {
        if (_boatTransform == null)
            Debug.LogError("[LevelSelectBoatControl] No boat wired — nothing to drive.", this);

        PrepareBody();
        SnapToSurface();

        // The soul being knocked off by a bump is heard by the body that hits things, so the
        // knock-off sits on the boat itself. Added here rather than by the Player Boat deploy, so
        // a boat built before it existed has it too.
        if (_boatTransform != null && !_boatTransform.TryGetComponent<BoatKnockOff>(out _))
            _boatTransform.gameObject.AddComponent<BoatKnockOff>().Wire(this);
    }

    /// <summary>
    /// Sets the boat's body up to be driven. These are not choices — a boat that is kinematic
    /// is pushed through walls rather than stopped by them, and one that falls is gone the
    /// moment it leaves the water — so they are settled here rather than left to be
    /// remembered on the prefab.
    /// </summary>
    private void PrepareBody()
    {
        if (_boatBody == null) return;

        _boatBody.isKinematic            = false;
        _boatBody.useGravity             = false;
        _boatBody.interpolation          = RigidbodyInterpolation.Interpolate;
        _boatBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // Every bit of the boat's heading comes from the wheel. Freeing rotation about up as
        // well as across leaves a sphere collider free to pick up spin off the first bank it
        // brushes — and since the drive follows wherever the boat is pointing, that spin turns
        // straight into driving in a circle.
        _boatBody.constraints = RigidbodyConstraints.FreezeRotation;

        // The water surfaces carry colliders so the boat can find what height the water is.
        // They are there to be looked at, never to be hit — they already exclude every layer
        // themselves, and this says the same thing from the boat's side, because a boat that
        // bumps into its own water surface would fight the very height it is being held at.
        if (WaterMask != 0)
            _boatBody.excludeLayers = _boatBody.excludeLayers | WaterMask;
    }

    private void Update()
    {
        // Polled here rather than in the step: a press lasts one frame, and a fixed step
        // either misses it or sees it twice. A paused game still runs this, so the key is
        // only read while the map is actually being played.
        if (!PauseManager.IsPaused && !_keyLocked && Input.GetKeyDown(Tune.anchorKey))
            _anchored = !_anchored;

        // The intro and the menus take the boat away entirely, so an anchor cannot be left
        // set behind them and found still on when they hand it back.
        if (IntroMode || ControlsFrozen) { _anchored = false; _keyLocked = false; _lookLocked = false; }

        EaseSlopeLean();
        TurnShoulder();
    }

    // TEMP wave-sync debug. Twice a second while the boat is in a Ripple Area: where the boat is
    // DRAWN (interpolated body), against the wave worked out at this frame's time (what the shader's
    // formula gives under the boat) and against the wave as the lake MESH draws it — the triangle
    // under the boat, lit only at its three corners and straight between them, which is what the
    // GPU actually shows. Also how old the sample the body is sitting on is, and the mesh's cell.
    private void LateUpdate()
    {
        if (!debugWaveSync || _boatTransform == null || Time.time < _nextWaveSyncLog) return;
        _nextWaveSyncLog = Time.time + 0.5f;

        Vector3 drawn = _boatTransform.position;
        Vector2 xz    = new Vector2(drawn.x, drawn.z);
        float   now   = RippleAreas.Sum(xz, Time.time);
        string  areas = RippleAreas.DebugDescribe(xz);
        if (areas == "[no area]") return;

        if (!Physics.Raycast(drawn + Vector3.up * Tune.surfaceProbeUp, Vector3.down, out var hit,
                             Tune.surfaceProbeUp + Tune.surfaceProbeDown, WaterMask, QueryTriggerInteraction.Collide))
        {
            Debug.Log($"[WaveSync] no water collider under the boat. {areas}");
            return;
        }

        float baseY   = hit.point.y + Tune.floatOffset;
        float boatOff = drawn.y - baseY;   // how far the drawn boat sits off the flat water

        // The mesh's own picture of the wave at the boat: the wave at the hit triangle's corners,
        // blended by where in the triangle the boat is. Only for lake water (UV2.w > 2.5) — river
        // and pool water stays flat in the shader.
        string meshInfo = "mesh=n/a";
        var mc = hit.collider as MeshCollider;
        if (mc != null && mc.sharedMesh != null && mc.sharedMesh.isReadable && hit.triangleIndex >= 0)
        {
            var mesh = mc.sharedMesh;
            var tris = mesh.triangles;
            var verts = mesh.vertices;
            var uv2 = new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(2, uv2);
            int i0 = tris[hit.triangleIndex * 3], i1 = tris[hit.triangleIndex * 3 + 1], i2 = tris[hit.triangleIndex * 3 + 2];
            Transform mt = mc.transform;
            Vector3 w0 = mt.TransformPoint(verts[i0]), w1 = mt.TransformPoint(verts[i1]), w2 = mt.TransformPoint(verts[i2]);
            Vector3 bc = hit.barycentricCoordinate;
            float meshNow = bc.x * RippleAreas.Sum(new Vector2(w0.x, w0.z), Time.time)
                          + bc.y * RippleAreas.Sum(new Vector2(w1.x, w1.z), Time.time)
                          + bc.z * RippleAreas.Sum(new Vector2(w2.x, w2.z), Time.time);
            float cell = Mathf.Max(Vector3.Distance(w0, w1), Vector3.Distance(w1, w2), Vector3.Distance(w2, w0));
            bool  lake = uv2.Count > i0 && uv2[i0].w > 2.5f;
            meshInfo = $"meshDrawn={meshNow:F4} boat-mesh={boatOff - meshNow:F4} cellEdge={cell:F3} lakeWater={lake} " +
                       $"collider='{mc.name}' scale={mt.lossyScale.x:F3}";
        }

        Debug.Log($"[WaveSync] t={Time.time:F2} pos=({drawn.x:F2}, {drawn.y:F3}, {drawn.z:F2}) boatOff={boatOff:F4} waveNow={now:F4} boat-wave={boatOff - now:F4} " +
                  $"sampleAge={Time.time - _sampleTime:F3}s {meshInfo} speed={_currentSpeed:F2} {areas}");
    }

    // ── Slope lean ─────────────────────────────────────────────────

    /// <summary>
    /// Eases towards the slope the last step measured and tips the hull by it — nose down
    /// over a drop, up on a climb. Only the hull turns: the body stays level, so nothing the
    /// physics does is touched by it.
    /// </summary>
    private void EaseSlopeLean()
    {
        if (Tune.slopeLeanTime <= 0f)
        {
            _slopeAngle    = _slopeTarget;
            _slopeVelocity = 0f;
        }
        else
        {
            _slopeAngle = Mathf.SmoothDamp(_slopeAngle, _slopeTarget, ref _slopeVelocity,
                                           Tune.slopeLeanTime);
        }

        // Turn Lean: rolls the hull into the turn by how far the wheel is over. Negative about
        // z dips the right side, so turning right (+1) lowers the right.
        float rollTarget = -_currentTurnInput * Tune.turnLeanAngle;
        if (Tune.turnLeanTime <= 0f)
        {
            _turnLean         = rollTarget;
            _turnLeanVelocity = 0f;
        }
        else
        {
            _turnLean = Mathf.SmoothDamp(_turnLean, rollTarget, ref _turnLeanVelocity, Tune.turnLeanTime);
        }

        if (_meshTransform == null) return;

        float lean = Mathf.Clamp(_slopeAngle * Tune.slopeLean, -Tune.maxSlopeLeanAngle, Tune.maxSlopeLeanAngle);
        _meshTransform.localRotation = Quaternion.Euler(lean, 0f, _turnLean);
    }

    // ── Shoulder lead ──────────────────────────────────────────────

    /// <summary>
    /// Turns the boat design's Shoulder (and the arms and top on it) ahead of the boat while an
    /// arrow is held: out to the Shoulder Lead Angle at the Shoulder Turn Speed, while the boat
    /// winds into its turn at its own speeds and catches up. Let go, and it turns back to the front.
    /// </summary>
    private void TurnShoulder()
    {
        if (_shoulder == null)
        {
            if (_meshTransform == null) return;
            var model = _meshTransform.GetComponentInChildren<BoatDesignModel>();
            _shoulder = model != null ? model.PartTransform(BoatDesignBuilder.Part.Shoulder) : null;
            if (_shoulder == null) return;
        }

        float target = _steerKey * Tune.shoulderLeadAngle;
        _shoulderYaw = Tune.shoulderTurnSpeed <= 0f
                     ? target
                     : Mathf.MoveTowards(_shoulderYaw, target, Tune.shoulderTurnSpeed * Time.deltaTime);
        _shoulder.localRotation = Quaternion.Euler(0f, _shoulderYaw, 0f);
    }

    /// <summary>
    /// The slope under the boat: the water's height a little ahead of the bow against a little
    /// behind the stern. Where either end finds no water the slope is called flat rather than
    /// guessed at.
    /// </summary>
    private void MeasureSlope()
    {
        if (_boatTransform == null) { _slopeTarget = 0f; return; }

        Vector3 forward = _boatTransform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) { _slopeTarget = 0f; return; }
        forward.Normalize();

        Vector3 at = _boatBody != null ? _boatBody.position : _boatTransform.position;

        if (!TrySampleSurface(at + forward * Tune.slopeProbeLength, out float ahead) ||
            !TrySampleSurface(at - forward * Tune.slopeProbeLength, out float behind))
        {
            _slopeTarget = 0f;
            return;
        }

        // Positive is downhill: the water ahead sits lower than the water behind.
        _slopeTarget = Mathf.Atan2(behind - ahead, Tune.slopeProbeLength * 2f) * Mathf.Rad2Deg;
    }

    private void FixedUpdate()
    {
        if (_boatBody == null) return;

        if (PauseManager.IsPaused)
        {
            Coast();
            return;
        }

        MeasureSlope();

        // Anchored, or handed over to the intro or a menu: the boat stops where it is but
        // stays on the water, so the camera has something steady to turn about.
        if (ControlsFrozen || HeldByPlayer)
        {
            _boatBody.angularVelocity = Vector3.zero;
            Coast();
            HoldOnSurface();
            return;
        }

        HandleSteering();
        HandleDrive();
        HoldOnSurface();
    }

    // ── Steering ───────────────────────────────────────────────────

    private void HandleSteering()
    {
        float targetInput = 0f;

        if (!IntroMode)
        {
            if      (Input.GetKey(KeyCode.LeftArrow))  targetInput = -1f;
            else if (Input.GetKey(KeyCode.RightArrow)) targetInput =  1f;
        }
        _steerKey = targetInput;

        // Wind up into a turn and unwind out of it, so the wheel has weight.
        float rate = Mathf.Abs(targetInput) > Mathf.Abs(_currentTurnInput)
                   ? Tune.turnAcceleration
                   : Tune.turnDeceleration;

        _currentTurnInput = Mathf.MoveTowards(_currentTurnInput, targetInput,
                                              rate * Time.fixedDeltaTime);

        // Frozen rotation is the solver's answer; this is the same answer for anything a
        // contact managed to impart before the constraint took hold.
        _boatBody.angularVelocity = Vector3.zero;

        if (Mathf.Approximately(_currentTurnInput, 0f)) return;

        float turn = _currentTurnInput * Tune.maxTurnSpeed * TurnMultiplier() * Time.fixedDeltaTime;

        // Set outright rather than moved to: MoveRotation is a request the solver can refuse
        // while rotation is constrained, and the wheel is not a request.
        _boatBody.rotation = _boatBody.rotation * Quaternion.Euler(0f, turn, 0f);
    }

    private float TurnMultiplier() => ShiftHeld ? Tune.shiftTurnMultiplier : 1f;

    private bool ShiftHeld =>
        !IntroMode && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

    private bool BoostHeld => !IntroMode && Input.GetKey(KeyCode.Space);

    // ── Drive ──────────────────────────────────────────────────────

    private void HandleDrive()
    {
        float targetSpeed = BoostHeld ? Tune.boostedMoveSpeed : Tune.baseMoveSpeed;
        if (ShiftHeld) targetSpeed *= Tune.shiftSpeedMultiplier;

        float rate = targetSpeed > _currentSpeed ? Tune.acceleration : Tune.deceleration;
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, rate * Time.fixedDeltaTime);

        ApplyVelocity(_boatTransform.forward * _currentSpeed);

        if (debugMovement)
            Debug.Log($"[LevelSelectBoatControl] speed={_currentSpeed:F2} " +
                      $"turn={_currentTurnInput:F2} surfaceY={_surfaceY:F3} found={_hasSurface}");
    }

    private void Coast()
    {
        _steerKey         = 0f;
        _currentSpeed     = Mathf.MoveTowards(_currentSpeed, 0f, Tune.deceleration * Time.fixedDeltaTime);
        _currentTurnInput = Mathf.MoveTowards(_currentTurnInput, 0f, Tune.turnDeceleration * Time.fixedDeltaTime);
        ApplyVelocity(_boatTransform != null ? _boatTransform.forward * _currentSpeed : Vector3.zero);
    }

    private void ApplyVelocity(Vector3 move)
    {
        // Flat: the surface decides the height, so the body is never asked to climb.
        _boatBody.linearVelocity = new Vector3(move.x, 0f, move.z);
    }

    // ── The water ──────────────────────────────────────────────────

    /// <summary>
    /// Sits the boat on the water under it. A step that finds none — over a mouth the water
    /// does not reach, or between two rivers — holds the last height found rather than
    /// dropping the boat into the world.
    /// </summary>
    private void HoldOnSurface()
    {
        if (TrySampleSurface(_boatBody.position, out float y))
        {
            _surfaceY   = y;
            _hasSurface = true;
            _sampleTime = Time.time;
        }

        if (!_hasSurface) return;

        Vector3 pos = _boatBody.position;
        pos.y = _surfaceY;
        _boatBody.position = pos;
    }

    /// <summary>Puts the boat on the surface at once, without waiting for a step.</summary>
    private void SnapToSurface()
    {
        if (_boatTransform == null) return;

        if (!TrySampleSurface(_boatTransform.position, out float y)) return;

        _surfaceY   = y;
        _hasSurface = true;

        Vector3 pos = _boatTransform.position;
        pos.y = y;
        _boatTransform.position = pos;
    }

    /// <summary>
    /// The height of the water at a place: looked for from above, so a boat that has slipped
    /// a little under the surface still finds it rather than searching the sky.
    /// </summary>
    public bool TrySampleSurface(Vector3 at, out float y)
    {
        y = 0f;
        if (WaterMask == 0) return false;

        Vector3 from  = at + Vector3.up * Tune.surfaceProbeUp;
        float   reach = Tune.surfaceProbeUp + Tune.surfaceProbeDown;

        if (!Physics.Raycast(from, Vector3.down, out var hit, reach, WaterMask,
                             QueryTriggerInteraction.Collide))
            return false;

        // The lakes' Ripple Areas: the water's shader lifts the lake's water on the GPU but its
        // collider stays flat, so the boat is lifted by the same wave worked out on the CPU
        // (RippleAreas.cs). The Slope
        // Lean reads its ahead and behind through here too, so the hull rocks with them.
        y = hit.point.y + Tune.floatOffset + RippleAreas.HeightAt(at);
        return true;
    }

    // ── Placement ──────────────────────────────────────────────────

    /// <summary>
    /// Stands the boat somewhere, facing a way, and settles it on the water there. Everything
    /// that puts the boat down — a save, a door letting out onto a river, the intro — comes
    /// through here.
    /// </summary>
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        if (_boatTransform == null) return;

        _boatTransform.SetPositionAndRotation(position, rotation);

        if (_boatBody != null)
        {
            _boatBody.position        = position;
            _boatBody.rotation        = rotation;
            _boatBody.linearVelocity  = Vector3.zero;
            _boatBody.angularVelocity = Vector3.zero;
        }

        _currentSpeed     = 0f;
        _currentTurnInput = 0f;
        _steerKey         = 0f;
        _hasSurface       = false;

        _shoulderYaw = 0f;
        if (_shoulder != null) _shoulder.localRotation = Quaternion.identity;

        // Put down somewhere new, the hull starts level rather than easing out of the old slope.
        _slopeTarget = _slopeAngle = _slopeVelocity = 0f;
        _turnLean = _turnLeanVelocity = 0f;
        if (_meshTransform != null) _meshTransform.localRotation = Quaternion.identity;

        SnapToSurface();
    }

    // ── Wiring ─────────────────────────────────────────────────────

    /// <summary>Handed the boat by LevelSelectDataController once the scene is up.</summary>
    public void WireBoatReferences(Transform boatTransform, Rigidbody boatBody,
                                   Transform meshTransform = null)
    {
        _boatTransform = boatTransform;
        _boatBody      = boatBody;
        if (meshTransform != null) _meshTransform = meshTransform;

        // The rails spun the hull 180 degrees to travel a river backwards, and a scene saved
        // mid-journey still carries that. There is no reverse any more, so it comes back up
        // the right way round rather than starting the map facing its own stern.
        if (_meshTransform != null) _meshTransform.localRotation = Quaternion.identity;

        PrepareBody();
    }

    // ── Leaving ────────────────────────────────────────────────────

    private void OnDestroy()
    {
        if (_boatTransform == null) return;
        GameProgressData.SaveBoatPose(Position, Heading, gameObject.scene.name);
    }
}
