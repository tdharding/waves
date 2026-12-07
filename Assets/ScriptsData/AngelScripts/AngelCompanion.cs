using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// The angel who travels with you. She flies high over the boat, comes down onto rocks as you reach
// them, and can be talked to once she is settled.
//
//   flying ....... She flies a figure of eight in the sky above the boat, the whole eight
//                  trailing the boat as you sail — or, in Follow Boat, holds the point straight
//                  above it, smoothed so she trails as you sail and settles as you slow. AngelFlying1.
//   swooping ..... The boat has entered a perch's radius, so she leaves the flight and curves down
//                  onto the tip of that rock. AngelLanding, tweened to at the start of the descent.
//   perched ...... Stood on the point, turned to face the boat. She stays for as long as you are
//                  inside that rock's perch radius — there is no clock on it. AngelPerched.
//   talking ...... Inside the same rock's TALK radius the talk key starts a conversation: the boat
//                  anchors, the camera cuts to her own camera, and she talks. The key ends all
//                  three again. AngelTalking.
//   taking off ... You left the radius, so she climbs back to the flight position. AngelFlying1.
//   hopping ...... Perch to perch along a Perch Chain (and off the end of one): she lifts off the
//                  rock and flies (AngelFlying1), then comes down onto the next in AngelLanding.
//                  Its height, times and speed come from her Behaviour Preset.
//
// A perch is anything carrying an AngelPerchPoint: in a level, the procedural spikes the Grid
// Designer marked, each given one at spawn holding the tip of the rock it was built to; on the
// level select map, the towers and markers the Level Select Designer put one on. Either way it
// holds the tip, the two radii, and whether it is a PRIORITY perch (always come down for it) or
// one she is merely WATCHING (settle there only when she happens to be looking for somewhere).
//
// She can also OPEN a scene already stood on one — a perch marked start. She holds it however far
// off the boat is, and joins the flight only once the boat has sailed inside its radius, so the
// first sight of her is the same every time.
//
// The map runs its conversations through its own interact system rather than her talk key, since
// it already owns a key, a prompt and the anchoring for everything else on it — see
// BeginSceneTalk and LevelSelectAngelTalk. A level has no such system, so there she does all of
// it herself.
//
// Animation is driven BY STATE NAME (CrossFadeInFixedTime), because AngelAnimation has no
// parameters or transitions authored — the states sit disconnected in the graph on purpose, the
// same arrangement CreepGuyAniCtrl uses. Never CrossFade: its duration is normalised to the
// SOURCE clip's length, so a long flight cycle would stretch the blend past the whole descent.
[DisallowMultipleComponent]
public class AngelCompanion : MonoBehaviour, IInstancedLight
{
    [Header("References")]
    [Tooltip("Animator holding AngelFlying1 / AngelLanding / AngelPerched. Found in children if unset.")]
    [SerializeField] Animator animator;

    [Tooltip("The boat she follows. Left empty she finds it herself — the level's own boat first, " +
             "then the level select map's. Only needed for a scene that has neither.")]
    [SerializeField] Transform boatOverride;

    [Header("Behaviour")]
    [Tooltip("Her behaviour settings, tuned in Tools > Characters > Angel Behaviour Tuner. Left " +
             "empty she uses the preset's defaults.")]
    [SerializeField] AngelBehaviourPreset behaviourPreset;

    // The tuner's working copy while Apply Live is on for this preset, else the preset, else defaults.
    AngelBehaviourPreset Behaviour => AngelBehaviourPreset.Resolve(behaviourPreset);

    [Header("Animation states")]
    [SerializeField] string flyingState  = "AngelFlying1";
    [SerializeField] string landingState = "AngelLanding";
    [SerializeField] string perchedState = "AngelPerched";

    [Tooltip("Played for as long as a conversation lasts — from the talk key to the talk key.")]
    [SerializeField] string talkingState = "AngelTalking";

    [Tooltip("Blend time between states, in seconds.")]
    [SerializeField] float crossFadeTime = 0.35f;

    public enum FlightMode { FigureEight, FollowBoat }

    [Header("Flight")]
    [Tooltip("Figure Eight: she flies a figure of eight in the sky above the boat, and the whole " +
             "eight follows the boat. Follow Boat: she holds the point straight above the boat.")]
    [SerializeField] FlightMode flightMode = FlightMode.FigureEight;

    [Tooltip("How far above the boat she flies.")]
    [SerializeField] float flyHeight = 6f;

    [Tooltip("How long she takes to catch up to the point above the boat. Larger = she trails " +
             "further behind while you are sailing and drifts in as you slow. In Figure Eight it " +
             "is the whole eight that trails.")]
    [SerializeField] float followSmoothTime = 1.2f;

    [Tooltip("Fastest she will chase the boat, in units per second. 0 = no limit.")]
    [SerializeField] float followMaxSpeed = 0f;

    [Header("Figure Eight")]
    [Tooltip("Smallest the left loop of the eight gets — how far it reaches out from the middle. " +
             "A new size between min and max is picked each time she starts the loop.")]
    [SerializeField] float leftLoopSizeMin = 3f;

    [Tooltip("Largest the left loop of the eight gets.")]
    [SerializeField] float leftLoopSizeMax = 5f;

    [Tooltip("Smallest the right loop of the eight gets — how far it reaches out from the middle. " +
             "A new size between min and max is picked each time she starts the loop.")]
    [SerializeField] float rightLoopSizeMin = 3f;

    [Tooltip("Largest the right loop of the eight gets.")]
    [SerializeField] float rightLoopSizeMax = 5f;

    [Tooltip("How fast she flies along the eight, in units per second — the same pace on a big " +
             "loop as a small one.")]
    [SerializeField] float loopSpeed = 2f;

    [Header("Facing")]
    [Tooltip("How fast she turns, in degrees per second.")]
    [SerializeField] float turnSpeed = 180f;

    [Tooltip("Yaw correction for a model whose forward is not +Z.")]
    [SerializeField] float facingYawOffset = 0f;

    [Tooltip("Below this speed there is no travel direction to read, so she holds the heading she has.")]
    [SerializeField] float minTurnSpeed = 0.15f;

    [Tooltip("A bone in her armature that turns about its own Y axis to face the boat while she is " +
             "perched, instead of the whole prefab turning. Talking, she keeps the animation's own pose. Left empty, the whole prefab " +
             "turns as before. In flight her whole body still faces the way she is going.")]
    [SerializeField] Transform faceBoatBone;

    [Tooltip("Which way the bone's front points, in degrees round its own Y axis from its Z. This is " +
             "the side that turns to face the boat. Drag the dot on the arrow in the Scene view to set it.")]
    [SerializeField] float faceBoatBoneForward = 0f;

    [Tooltip("Furthest the bone turns either way to face the boat, in degrees off its animated pose. " +
             "Past it she holds at the limit. 180 = no limit.")]
    [Range(0f, 180f)] [SerializeField] float faceBoatBoneMaxTurn = 180f;

    [Header("Swooping down")]
    [Tooltip("Shortest time flying before she starts looking for somewhere to land.")]
    [SerializeField] float flightTimeMin = 20f;

    [Tooltip("Longest time flying before she starts looking for somewhere to land.")]
    [SerializeField] float flightTimeMax = 40f;

    [Tooltip("How much further out than its own perch radius the boat must get before she leaves a " +
             "rock. Without a margin she would land and take off repeatedly while you hover on the " +
             "line, since the same boundary brings her down and sends her up.")]
    [SerializeField] float perchLeaveMargin = 1.5f;

    [Tooltip("How long the descent takes, from leaving the flight to her feet touching the rock.")]
    [SerializeField] float swoopDuration = 2.5f;

    [Tooltip("Shape of the drop. Flat then steep = she holds her height and dives late; steep " +
             "then flat = she drops away and levels out onto the rock.")]
    [SerializeField] AnimationCurve swoopCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("Lifts her off the exact point of the rock, for a model whose origin is not quite at " +
             "the soles of her feet.")]
    [SerializeField] float perchFootOffset = 0f;

    /// <summary>How far above a perch's tip she actually stands.</summary>
    public float PerchFootOffset => perchFootOffset;

    [Header("Level select — priority perches")]
    [Tooltip("Level select map only. How long the boat has to be inside a priority perch's radius " +
             "before she comes in to land. Leave the radius sooner and she does not come.")]
    [SerializeField] float priorityLandingDelay = 0.5f;

    [Tooltip("Level select map only. How high above a priority perch she appears to fly in from, " +
             "wherever she was before — set it high enough to be out of shot.")]
    [SerializeField] float priorityEntryHeight = 12f;

    [Header("Perched")]
    [Tooltip("How long the climb back up to the flight takes.")]
    [SerializeField] float takeOffDuration = 2f;

    [Header("Talking")]
    [Tooltip("Pressed inside a perch's talk radius, with her perched there: the boat anchors, the " +
             "camera cuts to her, and she talks. Pressed again, all three go back.")]
    [SerializeField] KeyCode talkKey = KeyCode.E;

    [Tooltip("Her own camera, authored on the prefab at the angle the conversation should be seen " +
             "from. Found in her children if unset. Nothing to talk to without one — she will still " +
             "talk, the view just stays on the boat.")]
    [SerializeField] CinemachineCamera talkCamera;

    [Tooltip("Priority her camera is raised to while talking. Needs to beat the level's own cameras.")]
    [SerializeField] int talkCameraPriority = 100;

    [Tooltip("The brain that does the cutting. Falls back to the main camera's, then to whichever " +
             "one is in the scene.")]
    [SerializeField] CinemachineBrain brain;

    [Tooltip("Where the level select camera glances as the boat passes her perch — her face, " +
             "usually. Left empty, it glances at the perch she stands on.")]
    [SerializeField] Transform lookAtPoint;

    /// <summary>What the map camera glances at when passing her; null if none is set.</summary>
    public Transform LookAtPoint => lookAtPoint;

    /// <summary>True while a conversation is running.</summary>
    public bool IsTalking => _mood == Mood.Talking;

    enum Mood { Flying, Swooping, Perched, Talking, TakingOff, Hopping }

    Mood            _mood = Mood.Flying;
    Vector3         _followVelocity;
    float           _timer;      // counts down: to the next swoop, or to leaving the rock
    float           _tween;      // 0..1 through a swoop or a take-off
    Vector3         _tweenFrom;
    AngelPerchPoint _perch;
    Transform       _boat;
    bool            _boatIsMap; // the boat came from the level select map's LevelSelectBoatControl
    bool            _placed;    // has she been put on her flight line yet?

    // Level select map: the priority perch the boat is inside, and how long it has been there.
    AngelPerchPoint _priorityWaitPerch;
    float           _priorityWaitTime;

    // The figure eight. Its middle trails the boat in the sky whatever she is doing, so a take-off
    // climbs to where the eight is now; where she is ON it only moves while she is flying it.
    Vector3 _eightCentre;
    Vector3 _eightCentreVelocity;
    bool    _eightPlaced;
    float   _eightPhase;      // 0..2π round the eight: 0..π the right loop, π..2π the left
    float   _eightLeftSize;
    float   _eightRightSize;

    // The face-the-boat bone, turned on top of whatever the animation posed it at this frame.
    float      _boneYaw;         // degrees it is turned now
    float      _boneYawWanted;   // degrees it is heading for; 0 = back to the animation's pose
    bool       _boneLooking;     // perched asked it to face the boat this frame
    Vector3    _boneLookAt;      // flat direction to the boat when it did
    bool       _boneTurned;      // has a turn been written to it yet?
    Quaternion _boneBase;        // its local rotation before this frame's turn
    Quaternion _boneWritten;     // its local rotation after this frame's turn

    // She opened the scene on a start perch and the boat has not reached her yet, so the usual
    // "outside the radius means leave" rule is held off. Without this she would lift off on her
    // first frame, since a boat starting anywhere else is by definition outside.
    bool _holdingStart;

    // Perch Chain: every perch whose radius the boat was inside when last checked, so a hop goes
    // only to a perch the boat has just ENTERED. Without it two overlapping steps would bounce her
    // straight back the moment she landed, since the boat is still inside the one she just left.
    readonly HashSet<AngelPerchPoint> _boatInside = new HashSet<AngelPerchPoint>();

    // A conversation the SCENE is running rather than her own talk key — the level select map,
    // where the interact system owns the key, the prompt and the anchoring. She plays her part
    // and nothing else.
    bool               _externalTalk;
    AnimatorUpdateMode _animatorModeBeforeTalk;

    // Conversation bookkeeping — everything a talk borrows and has to hand back.
    bool                      _anchorBeforeTalk;
    int                       _camPriorityBeforeTalk;
    CinemachineBlendDefinition _blendBeforeTalk;
    bool                      _blendBorrowed;
    int                       _talkLine;   // which of this perch's lines is on screen

    // Her talk camera as authored on the prefab — what a perch's camera distance is measured off.
    Vector3    _talkCamLocalPos;
    Quaternion _talkCamLocalRot;
    bool       _talkCamPoseKept;

    // The landing curve, worked out once when she commits to a descent.
    Vector3 _arcCentre;      // what she circles on the way in
    float   _arcRadius;      // 0 = no curve, straight at the rock
    float   _arcEntryAngle;  // where she joins it
    float   _arcEndAngle;    // the rock
    Vector3 _arcEntry;       // that join, as a point
    float   _joinSplit;      // how much of the descent is spent flying to the join
    float   _groundLength;   // the whole path seen from above: out to the join and round the curve

    // A hop from one perch to the next, worked out once as it starts: lift off, fly, land.
    float _hopTime;          // seconds into the hop
    float _hopLiftOff;       // how long the climb takes
    float _hopCruise;        // how long the level flight between takes
    float _hopLanding;       // how long the descent takes
    float _hopSpeed;         // the level flight's speed — slower than set on rocks too close to reach it
    float _hopCruiseY;       // the height she flies at
    bool  _hopInLanding;     // has the landing pose started yet?

    // Resolved lazily: LevelDataController builds the level — boat included — after she may
    // already be sitting in the scene, so asking once in Start would find nothing. The level
    // select map has no LevelDataController at all and wires its boat into LevelSelectBoatControl
    // instead, so that is asked next — she flies over whichever boat the scene turns out to have.
    Transform Boat
    {
        get
        {
            if (boatOverride != null) return boatOverride;

            if (_boat == null)
            {
                var ldc = LevelScene.Current;
                if (ldc != null) _boat = ldc.GetBoatRoot();
            }

            if (_boat == null)
            {
                var mapBoat = FindFirstObjectByType<LevelSelectBoatControl>();
                if (mapBoat != null)
                {
                    _boat      = mapBoat.BoatTransform;
                    _boatIsMap = _boat != null;
                }
            }

            return _boat;
        }
    }

    void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        if (talkCamera == null) talkCamera = GetComponentInChildren<CinemachineCamera>(true);

        // Its authored place, kept before anything moves it: a perch with its own camera distance
        // slides it along its view, and every conversation starts again from here.
        if (talkCamera != null)
        {
            _talkCamLocalPos = talkCamera.transform.localPosition;
            _talkCamLocalRot = talkCamera.transform.localRotation;
            _talkCamPoseKept = true;
        }

        // Held on standby. A Cinemachine camera registers itself the moment it is enabled and then
        // competes on priority, and ties are broken by whichever was enabled most recently — so an
        // angel spawned after the level's own cameras, with a camera left switched on in her
        // prefab, would take the view the instant she appeared. Off until she is spoken to.
        if (talkCamera != null) talkCamera.gameObject.SetActive(false);
    }

    // ── Light point: she registers as an instanced light (InstancedLightManager) at the middle of
    // her body, radius from the world's Effects Preset › Angel Light Point Radius (0 = none; no
    // Effects Preset = no light). ──

    Renderer[] _lightRenderers;
    LevelSelectDataController _worldController;
    float _nextWorldProbe;

    float LightPointRadius
    {
        get
        {
            if (_worldController == null && Time.unscaledTime >= _nextWorldProbe)
            {
                _nextWorldProbe  = Time.unscaledTime + 2f;
                _worldController = FindFirstObjectByType<LevelSelectDataController>();
            }
            var data    = _worldController != null ? _worldController.DesignerData : null;
            var effects = data != null ? EffectsPreset.Showing(data.effectsPreset) : null;
            return effects != null ? effects.angelLightPointRadius : 0f;
        }
    }

    void OnEnable()  => InstancedLightManager.Register(this);
    void OnDisable() => InstancedLightManager.Unregister(this);

    public Vector3 InstLightPosition
    {
        get
        {
            if (_lightRenderers == null) _lightRenderers = GetComponentsInChildren<Renderer>(true);
            bool any = false;
            Bounds b = default;
            foreach (var r in _lightRenderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? b.center : transform.position;
        }
    }

    public float InstLightRadius => LightPointRadius;

    public float InstLightBrightness
    {
        get
        {
            var data    = _worldController != null ? _worldController.DesignerData : null;
            var effects = data != null ? EffectsPreset.Showing(data.effectsPreset) : null;
            return effects != null ? effects.angelLightPointBrightness : 1f;
        }
    }

    public bool InstLightActive => this != null && isActiveAndEnabled && LightPointRadius > 0f;

    void Start()
    {
        _timer = RandomBetween(flightTimeMin, flightTimeMax);
        PlayState(flyingState);
    }

    // LateUpdate, not Update: the boat is driven in FixedUpdate and then rides the waves in
    // Update, so its position only settles for the frame once both have run. Following it from
    // Update would leave her chasing where it was a frame ago.
    void LateUpdate()
    {
        Transform boat = Boat;
        if (boat == null) return;

        // First frame she can see the boat, she is simply put on her flight line — spawned at the
        // level's origin she would otherwise come sweeping in from the corner of the arena, and a
        // parent rotated after spawning (the maze's post-spawn Y180) would have her turning back
        // round for the first second. Snapped, not eased, and before anything renders.
        if (!_placed)
        {
            _placed = true;
            PlaceEight(boat);

            // A scene can open with her already stood somewhere — the level select map does, so
            // she is part of the view before the boat has gone anywhere. Taken here rather than in
            // Start because the perches are put in place by the scene loading around her, and on
            // the map they are generated geometry she cannot ask about any earlier.
            var start = AngelPerchPoint.FindStartPerch();
            if (start != null)
            {
                _perch        = start;
                _holdingStart = true;
                _mood         = Mood.Perched;
                StandOn(start, boat);
                NoteBoatInside(boat);
                PlayState(perchedState);
            }
            else
            {
                transform.position = FlightPoint(boat);
                SnapFacing(boat.forward);
            }
        }

        // Unscaled while a conversation the scene is running is up: the level select map stops the
        // clock for as long as anything is on screen, and a scaled delta would leave her frozen
        // mid-sentence with her head turned wherever it happened to be.
        float dt = _externalTalk ? Time.unscaledDeltaTime : Time.deltaTime;

        // Back to the animation's own pose unless perched asks for a turn this frame.
        _boneYawWanted = 0f;
        _boneLooking   = false;

        // Someone else is flying her (the rescue, BoatKnockOff): nothing of her own moves her.
        if (_scripted)
        {
            TurnBone(dt);
            return;
        }

        // The eight trails the boat whatever she is doing — except while a turret holds her in
        // flight, when she is held where she is and the eight she is riding has to hold with her.
        if (flightMode == FlightMode.FigureEight && !(_mood == Mood.Flying && TurretTowerController.AnyActive))
            FollowEightCentre(boat, dt);

        switch (_mood)
        {
            case Mood.Flying:    UpdateFlying(boat, dt);    break;
            case Mood.Swooping:  UpdateSwooping(boat, dt);  break;
            case Mood.Perched:   UpdatePerched(boat, dt);   break;
            case Mood.Talking:   UpdateTalking(boat, dt);   break;
            case Mood.TakingOff: UpdateTakingOff(boat, dt); break;
            case Mood.Hopping:   UpdateHopping(boat, dt);   break;
        }

        TurnBone(dt);
    }

    // ── Flying ──

    void UpdateFlying(Transform boat, float dt)
    {
        // An active turret holds her where she is — no following, no coming down to a perch.
        if (TurretTowerController.AnyActive)
        {
            _followVelocity = Vector3.zero;
            return;
        }

        Vector3 before = transform.position;
        if (flightMode == FlightMode.FigureEight)
        {
            // On the eight itself — the trailing is already in where the eight is.
            AdvanceEight(dt);
            transform.position = FlightPoint(boat);
        }
        else
        {
            transform.position = Vector3.SmoothDamp(before, FlightPoint(boat), ref _followVelocity,
                                                    followSmoothTime,
                                                    followMaxSpeed <= 0f ? Mathf.Infinity : followMaxSpeed,
                                                    dt);
        }
        FaceTravel(transform.position - before, dt);

        // The timer only governs the rocks she is WATCHING. A priority perch is checked every
        // frame regardless, so sailing up to one always brings her down — that is what makes it a
        // place you can rely on meeting her.
        _timer -= dt;

        var perch = PickPerch(boat, lookingToLand: _timer <= 0f);

        // On the level select map a priority perch is not reached by flying down out of the eight,
        // which takes long enough to miss: after a short wait she comes in from straight above it.
        if (_boatIsMap && perch != null && perch.IsPriority)
        {
            if (perch != _priorityWaitPerch)
            {
                _priorityWaitPerch = perch;
                _priorityWaitTime  = 0f;
            }

            _priorityWaitTime += dt;
            if (_priorityWaitTime < priorityLandingDelay) return;

            _priorityWaitPerch = null;
            BeginPriorityEntry(perch);
            return;
        }

        _priorityWaitPerch = null;
        if (perch != null) BeginSwoop(perch);
    }

    // Moved to a point high above the perch — wherever she was before does not matter — then the
    // usual descent from there: down onto the start of the rock's landing curve and round it in.
    void BeginPriorityEntry(AngelPerchPoint perch)
    {
        transform.position = PerchPoint(perch) + Vector3.up * Mathf.Max(0f, priorityEntryHeight);
        _followVelocity    = Vector3.zero;
        BeginSwoop(perch);

        // Facing where she is about to fly, so she does not turn round on her first frame in.
        Vector3 heading = (_arcRadius >= 0.001f ? _arcEntry : PerchPoint(perch)) - transform.position;
        SnapFacing(heading);
    }

    // Where she flies: her place on the eight, or — following the boat — straight above it. The
    // smoothing is what turns "above the boat" into a trailing follow, so there is no authored lag
    // distance to keep in step with boat speed.
    Vector3 FlightPoint(Transform boat)
    {
        if (flightMode != FlightMode.FigureEight) return AboveBoat(boat);
        if (!_eightPlaced) PlaceEight(boat);
        return _eightCentre + EightOffset(_eightPhase);
    }

    Vector3 AboveBoat(Transform boat) => boat.position + Vector3.up * flyHeight;

    // ── The figure eight ──
    //
    // Fixed in the sky: it lies along world X whichever way the boat is heading. Its two loops
    // cross at the middle, and each loop's size is picked afresh as she starts it — at the
    // crossing, the one point on a loop its size does not move, so a new size never jolts her.

    void PlaceEight(Transform boat)
    {
        _eightCentre         = AboveBoat(boat);
        _eightCentreVelocity = Vector3.zero;
        _eightPhase          = 0f;
        _eightRightSize      = LoopSize(rightLoopSizeMin, rightLoopSizeMax);
        _eightLeftSize       = LoopSize(leftLoopSizeMin,  leftLoopSizeMax);
        _eightPlaced         = true;
    }

    static float LoopSize(float min, float max) => Mathf.Max(0f, RandomBetween(min, max));

    void FollowEightCentre(Transform boat, float dt)
    {
        if (!_eightPlaced) { PlaceEight(boat); return; }

        _eightCentre = Vector3.SmoothDamp(_eightCentre, AboveBoat(boat), ref _eightCentreVelocity,
                                          followSmoothTime,
                                          followMaxSpeed <= 0f ? Mathf.Infinity : followMaxSpeed,
                                          dt);
    }

    // The right loop runs 0..π, the left π..2π: x = size·sin t, z = size·sin t·cos t. Both loops
    // pass through the middle at t = 0 and π, crossing there on the diagonal.
    Vector3 EightOffset(float t)
    {
        float size = t < Mathf.PI ? _eightRightSize : _eightLeftSize;
        float s    = Mathf.Sin(t);
        return new Vector3(size * s, 0f, size * s * Mathf.Cos(t));
    }

    void AdvanceEight(float dt)
    {
        // Stepped by how fast the curve itself is moving here, so she holds one pace along it.
        float size = _eightPhase < Mathf.PI ? _eightRightSize : _eightLeftSize;
        float c    = Mathf.Cos(_eightPhase);
        float c2   = Mathf.Cos(2f * _eightPhase);
        float rate = size * Mathf.Sqrt(c * c + c2 * c2);
        if (rate < 1e-4f) return;   // a loop sized 0 — she waits in the middle

        // Capped at a quarter turn, so even a tiny loop or a long frame cannot skip one.
        float before = _eightPhase;
        _eightPhase += Mathf.Min(Mathf.Max(0f, loopSpeed) * dt / rate, Mathf.PI * 0.5f);

        if (before < Mathf.PI && _eightPhase >= Mathf.PI)
            _eightLeftSize = LoopSize(leftLoopSizeMin, leftLoopSizeMax);

        if (_eightPhase >= Mathf.PI * 2f)
        {
            _eightPhase    -= Mathf.PI * 2f;
            _eightRightSize = LoopSize(rightLoopSizeMin, rightLoopSizeMax);
        }
    }

    /// <summary>
    /// The rock she should come down to, if any. Each rock carries its own radius, so this asks
    /// every perch whether the BOAT is inside ITS circle rather than measuring one range from her.
    /// A priority rock wins over one she is only watching; between two of a kind, the nearer.
    /// </summary>
    AngelPerchPoint PickPerch(Transform boat, bool lookingToLand)
    {
        AngelPerchPoint best         = null;
        float           bestDist     = 0f;
        bool            bestPriority = false;

        var all = AngelPerchPoint.All;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p == null || !p.isActiveAndEnabled) continue;

            // A watching perch is only on offer while she is actually looking for somewhere.
            if (!p.IsPriority && !lookingToLand) continue;

            float d = p.FlatDistanceTo(boat.position);
            if (d > p.PerchRadius) continue;

            bool better = best == null
                       || (p.IsPriority && !bestPriority)
                       || (p.IsPriority == bestPriority && d < bestDist);
            if (!better) continue;

            best         = p;
            bestDist     = d;
            bestPriority = p.IsPriority;
        }
        return best;
    }

    // ── Swooping down ──

    void BeginSwoop(AngelPerchPoint perch)
    {
        _perch     = perch;
        _tweenFrom = transform.position;
        _tween     = 0f;
        _mood      = Mood.Swooping;
        PlanLanding(_tweenFrom, PerchPoint(perch));
        PlayState(landingState);

        Transform boat = Boat;
        if (boat != null) NoteBoatInside(boat);
    }

    // A quarter turn of arc: enough to bring her in from behind the rock rather than across the
    // front of it. Any less and she barely bends; a half turn puts the join out to the SIDE of the
    // rock instead of behind it, which is not the approach that was asked for.
    const float LandingSweep = 90f;

    /// <summary>
    /// Works out the curve she lands along, once, at the moment she commits to the descent — so a
    /// boat sailing on mid-dive cannot drag the path around behind her.
    ///
    /// The curve is defined by where it ENDS: on the rock, travelling toward the boat, so she is
    /// already facing forward when her feet land. From there it is swept backwards a quarter turn
    /// to find where it begins, which lands behind the rock and off to one side. She flies to that
    /// point first and only then starts to turn — which is what makes every landing on a rock look
    /// like the same manoeuvre, however she happened to arrive.
    /// </summary>
    void PlanLanding(Vector3 from, Vector3 to)
    {
        // The size belongs to the ROCK, authored in the Grid Designer against its surroundings —
        // a perch hemmed in by walls gets a tight curve, one in open water a wide one.
        _arcRadius = _perch != null ? Mathf.Max(0f, _perch.LandingCurveSize) : 0f;
        if (_arcRadius < 0.001f)   // no curve — straight in, as before
        {
            _joinSplit    = 1f;
            _groundLength = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
            return;
        }

        // The heading she should be on at touchdown: facing the boat.
        Transform boat = Boat;
        Vector3   h    = boat != null ? boat.position - to : from - to;
        h.y = 0f;
        if (h.sqrMagnitude < 1e-4f) h = Vector3.forward;
        h.Normalize();

        // Which way round she comes: whichever side she is already on, so she takes the short way
        // to the join instead of crossing over the rock to reach it.
        Vector3 right = new Vector3(h.z, 0f, -h.x);
        Vector3 toHer = from - to; toHer.y = 0f;
        float   side  = Vector3.Dot(toHer, right) >= 0f ? 1f : -1f;
        Vector3 n     = right * side;

        _arcCentre = new Vector3(to.x + n.x * _arcRadius, to.y, to.z + n.z * _arcRadius);

        // Travel runs one way round the circle or the other depending on which side we picked.
        float dir = -side;

        _arcEndAngle   = Mathf.Atan2(to.z - _arcCentre.z, to.x - _arcCentre.x);
        _arcEntryAngle = _arcEndAngle - dir * LandingSweep * Mathf.Deg2Rad;
        _arcEntry      = ArcPointAt(_arcEntryAngle, to.y);

        // Split the descent between flying to the join and riding the curve by how long each is,
        // so she holds one pace throughout instead of dawdling along the shorter leg.
        float joinLength = Vector2.Distance(new Vector2(from.x, from.z),
                                            new Vector2(_arcEntry.x, _arcEntry.z));
        float arcLength  = _arcRadius * LandingSweep * Mathf.Deg2Rad;
        _groundLength    = joinLength + arcLength;

        _joinSplit = joinLength + arcLength < 0.0001f
            ? 0.5f
            : Mathf.Clamp(joinLength / (joinLength + arcLength), 0.05f, 0.95f);
    }

    Vector3 ArcPointAt(float angle, float y) =>
        new Vector3(_arcCentre.x + Mathf.Cos(angle) * _arcRadius,
                    y,
                    _arcCentre.z + Mathf.Sin(angle) * _arcRadius);

    void UpdateSwooping(Transform boat, float dt)
    {
        // The rock could go while she is on her way down (a level rebuild, say) — back to the
        // flight rather than diving at a position that no longer belongs to anything.
        if (_perch == null) { LeaveVanishedPerch(); return; }

        _tween += dt / Mathf.Max(0.01f, swoopDuration);

        Vector3 before = transform.position;
        transform.position = ArcPoint(_tweenFrom, PerchPoint(_perch), Mathf.Clamp01(_tween));
        FaceTravel(transform.position - before, dt);

        if (_tween < 1f) return;

        _mood = Mood.Perched;
        PlayState(perchedState);
    }

    // Height and ground track are worked out separately, so the two stay independent dials: the
    // swoop curve shapes the DIVE seen from the side (hold height then plunge, or drop away and
    // level out), while the landing curve shapes the PATH seen from above.
    //
    // That separation is why the swoop curve alone could never bend her approach — X and Z both ran
    // off one parameter, and two lerps sharing a parameter trace a straight line whatever curve is
    // put on it. The ground track now has its own geometry.
    Vector3 ArcPoint(Vector3 from, Vector3 to, float t)
    {
        float   height = swoopCurve != null ? swoopCurve.Evaluate(t) : t;
        Vector3 p      = GroundPoint(from, to, Mathf.SmoothStep(0f, 1f, t));
        p.y = Mathf.Lerp(from.y, to.y, height);
        return p;
    }

    // Where she is seen from above, <paramref name="across"/> 0..1 of the way along the path: out to
    // the join and round the landing curve, or straight at the rock with none. Height left at 0 —
    // the swoop and the hop each lay their own on top.
    Vector3 GroundPoint(Vector3 from, Vector3 to, float across)
    {
        // No curve planned — the straight run she used to fly, and what the take-off climbs.
        if (_arcRadius < 0.001f)
            return new Vector3(Mathf.Lerp(from.x, to.x, across), 0f, Mathf.Lerp(from.z, to.z, across));

        if (across < _joinSplit)
        {
            // Flying out to join the curve.
            float s = _joinSplit < 0.0001f ? 1f : across / _joinSplit;
            return new Vector3(Mathf.Lerp(from.x, _arcEntry.x, s), 0f, Mathf.Lerp(from.z, _arcEntry.z, s));
        }

        // Riding it round to the rock.
        float r     = Mathf.Approximately(_joinSplit, 1f) ? 1f : (across - _joinSplit) / (1f - _joinSplit);
        float angle = Mathf.Lerp(_arcEntryAngle, _arcEndAngle, r);
        return ArcPointAt(angle, 0f);
    }

    // Read live rather than cached, so a rock that is scaled, or turned by the spawner's
    // post-spawn Y180, still has her feet on its point.
    Vector3 PerchPoint(AngelPerchPoint perch) => perch.PerchWorld + Vector3.up * perchFootOffset;

    /// <summary>
    /// Stands her on a perch, turned to face the boat — how a scene opens with her on a start
    /// perch. The Level Select Designer calls it too on Generate, so the map in the editor shows
    /// her where the first frame of play will. No boat = she keeps the heading she has.
    /// </summary>
    public void StandOn(AngelPerchPoint perch, Transform boat)
    {
        if (perch == null) return;
        transform.position = PerchPoint(perch);
        if (boat != null) SnapFacing(boat.position - transform.position);
    }

    /// <summary>The animator her states play on — the one assigned, else the first in her children.</summary>
    public Animator BodyAnimator => animator != null ? animator : GetComponentInChildren<Animator>(true);

    /// <summary>The state she stands in on a perch.</summary>
    public string PerchedState => perchedState;

    // ── Perched ──

    void UpdatePerched(Transform boat, float dt)
    {
        if (_perch == null) { LeaveVanishedPerch(); return; }

        transform.position = PerchPoint(_perch);
        FaceBoat(boat, dt);

        float distance = _perch.FlatDistanceTo(boat.position);

        if (_perch.TalkEnabled && TalkPressed() && distance <= _perch.TalkRadius) { BeginTalking(); return; }

        // A Perch Chain step holds her however far off the boat goes. She leaves it only by flying
        // to another perch: any step of the chain when the boat enters its radius, or a perch
        // outside the group, which is how the chain is left.
        if (_perch.InChain)
        {
            if (TurretTowerController.AnyActive) return;

            var next = ChainHopTarget(boat);
            if (next != null)
            {
                _holdingStart = false;
                BeginHop(next);
            }
            return;
        }

        // Opened the scene here: she holds it however far off the boat is, and only starts
        // behaving like an ordinary perch once you have actually sailed in. That makes the first
        // sight of her the same every time, wherever the boat happens to start.
        if (_holdingStart)
        {
            if (distance > _perch.PerchRadius) return;
            _holdingStart = false;
        }

        // An active turret keeps her on the perch however far off the boat goes.
        if (TurretTowerController.AnyActive) return;

        // She stays for as long as you are here. The margin is measured OUTSIDE the radius that
        // brought her down, so drifting on the line cannot make her land and leave repeatedly.
        if (distance > _perch.PerchRadius + Mathf.Max(0f, perchLeaveMargin)) BeginTakeOff();
    }

    // ── Perch Chain ──

    /// <summary>
    /// The perch she should fly to from the chain step she is on, if any: one whose radius the boat
    /// has entered since the last check — any step of her own chain, or a perch outside her group.
    /// Two entered on the same frame: the nearer.
    /// </summary>
    AngelPerchPoint ChainHopTarget(Transform boat)
    {
        AngelPerchPoint best     = null;
        float           bestDist = 0f;

        var all = AngelPerchPoint.All;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p == null || !p.isActiveAndEnabled || p == _perch) continue;

            float d         = p.FlatDistanceTo(boat.position);
            bool  inside    = d <= p.PerchRadius;
            bool  wasInside = !_boatInside.Add(p);
            if (!inside) { _boatInside.Remove(p); continue; }
            if (wasInside) continue;

            if (best == null || d < bestDist)
            {
                best     = p;
                bestDist = d;
            }
        }
        return best;
    }

    // Starts the "has the boat just entered it" record afresh: every perch the boat is inside now
    // counts as already entered.
    void NoteBoatInside(Transform boat)
    {
        _boatInside.Clear();
        var all = AngelPerchPoint.All;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p != null && p.isActiveAndEnabled && p.FlatDistanceTo(boat.position) <= p.PerchRadius)
                _boatInside.Add(p);
        }
    }

    // ── Hopping, perch to perch ──
    //
    // Three parts, one after another: she lifts off the rock and climbs to the hop's height, flies
    // level, then comes down onto the next rock. Seen from above she follows the same path a swoop
    // would (out to the join, round the next rock's landing curve), easing up to speed on the lift
    // off and back to a stop on the landing. Height and times are her Behaviour Preset's, read
    // once as she leaves — an edit mid-hop shows on the next one rather than jolting this one.

    void BeginHop(AngelPerchPoint next)
    {
        _perch        = next;
        _tweenFrom    = transform.position;
        _mood         = Mood.Hopping;
        _hopTime      = 0f;
        _hopInLanding = false;

        Vector3 to = PerchPoint(next);
        PlanLanding(_tweenFrom, to);

        var b = Behaviour;
        _hopLiftOff = Mathf.Max(0f, b.hopLiftOffTime);
        _hopLanding = Mathf.Max(0f, b.hopLandingTime);
        _hopSpeed   = Mathf.Max(0.01f, b.hopSpeed);
        _hopCruiseY = Mathf.Max(_tweenFrom.y, to.y) + Mathf.Max(0f, b.hopHeight);

        // Speeding up through the lift off and slowing through the landing each cover half what
        // full speed would over the same time. Whatever is left of the path is flown at full speed;
        // rocks too close for even the two halves are flown slower instead, so the lift off and
        // landing still take the times they were given.
        float ramps = _hopSpeed * (_hopLiftOff + _hopLanding) * 0.5f;
        if (_groundLength >= ramps)
        {
            _hopCruise = (_groundLength - ramps) / _hopSpeed;
        }
        else
        {
            _hopCruise = 0f;
            _hopSpeed  = 2f * _groundLength / (_hopLiftOff + _hopLanding);
        }

        PlayState(flyingState);

        Transform boat = Boat;
        if (boat != null) NoteBoatInside(boat);
    }

    void UpdateHopping(Transform boat, float dt)
    {
        // The rock could go while she is on her way (a level rebuild, say) — as for a swoop.
        if (_perch == null) { LeaveVanishedPerch(); return; }

        _hopTime += dt;
        float total = _hopLiftOff + _hopCruise + _hopLanding;
        float t     = Mathf.Min(_hopTime, total);

        Vector3 to     = PerchPoint(_perch);
        float   across = _groundLength < 0.0001f ? 1f : Mathf.Clamp01(HopTravelled(t) / _groundLength);

        Vector3 before = transform.position;
        Vector3 p      = GroundPoint(_tweenFrom, to, across);
        p.y = HopHeightAt(t, to.y);
        transform.position = p;
        FaceTravel(p - before, dt);

        // The landing pose for the whole of the descent.
        if (!_hopInLanding && t >= _hopLiftOff + _hopCruise)
        {
            _hopInLanding = true;
            PlayState(landingState);
        }

        if (_hopTime < total) return;

        _mood = Mood.Perched;
        PlayState(perchedState);
    }

    // How far along the path she is, t seconds in: speeding up evenly through the lift off, full
    // speed between, slowing evenly to a stop through the landing.
    float HopTravelled(float t)
    {
        float v = _hopSpeed;

        if (t <= _hopLiftOff) return _hopLiftOff <= 0f ? 0f : v * t * t / (2f * _hopLiftOff);
        float s = v * _hopLiftOff * 0.5f;
        t -= _hopLiftOff;

        if (t <= _hopCruise) return s + v * t;
        s += v * _hopCruise;
        t -= _hopCruise;

        if (_hopLanding <= 0f) return s;
        float u = Mathf.Min(t, _hopLanding);
        return s + v * u - v * u * u / (2f * _hopLanding);
    }

    // Her height t seconds in: up off the rock to the hop's height, level, then down onto the next.
    float HopHeightAt(float t, float landY)
    {
        if (_hopLiftOff > 0f && t < _hopLiftOff)
            return Mathf.Lerp(_tweenFrom.y, _hopCruiseY, Mathf.SmoothStep(0f, 1f, t / _hopLiftOff));

        float landStart = _hopLiftOff + _hopCruise;
        if (t < landStart)        return _hopCruiseY;
        if (_hopLanding <= 0f)    return landY;

        return Mathf.Lerp(_hopCruiseY, landY, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - landStart) / _hopLanding)));
    }

    // ── Talking ──

    /// <summary>True when the key would start a conversation right now — perched, and close enough.</summary>
    public bool CanTalk
    {
        get
        {
            Transform boat = Boat;
            return _mood == Mood.Perched && _perch != null && _perch.TalkEnabled && boat != null &&
                   _perch.FlatDistanceTo(boat.position) <= _perch.TalkRadius;
        }
    }

    bool TalkPressed() => !PauseManager.IsPaused && !_externalTalk && !SceneOwnsTalk(_perch) &&
                          Input.GetKeyDown(talkKey);

    // A perch the map talks through (a LevelSelectAngelTalk beside it) is never hers to open off
    // her own key. Both keys are E: on the frame the map closes a conversation she is back to
    // Perched with the key still down, and her own key would start the whole thing over again.
    static bool SceneOwnsTalk(AngelPerchPoint perch) =>
        perch != null && perch.GetComponent<LevelSelectAngelTalk>() != null;

    void BeginTalking()
    {
        _mood = Mood.Talking;

        // Remembered, not assumed: you may have dropped the anchor yourself before speaking to
        // her, and ending the conversation should not lift an anchor you meant to keep.
        var anchor = BoatAnchor.Instance;
        if (anchor != null)
        {
            _anchorBeforeTalk = anchor.IsAnchored;
            anchor.SetAnchored(true);
            anchor.SetKeyLocked(true);   // no sailing off mid-sentence with the camera still on her
        }
        else
        {
            _anchorBeforeTalk = false;
            Debug.LogWarning("[AngelCompanion] No BoatAnchor in the scene — the boat will not stop " +
                             "for the conversation. Add one and it will.", this);
        }

        CutToTalkCamera(true);
        PlayState(talkingState);

        // What she says here goes through the level's ONE dialogue system — the same controller,
        // text object and black fade the rest of the game writes to.
        _talkLine = 0;
        ShowTalkLine();
    }

    // One line at a time, in the order they were typed into the Grid Designer field, split on "/".
    //
    // ShowHeld, not PlayLine: each line waits for the player rather than timing out from under
    // them. Nothing to say is a valid conversation — the camera still cuts to her and she still
    // plays her talking animation, there is just no box.
    void ShowTalkLine()
    {
        var dialogue = DialogueTextController.Instance;
        if (dialogue == null || _perch == null) return;

        var lines = _perch.TalkLines;
        if (_talkLine < 0 || _talkLine >= lines.Length) return;

        dialogue.ShowHeld(lines[_talkLine]);
    }

    void UpdateTalking(Transform boat, float dt)
    {
        if (_perch == null) { EndTalking(); return; }

        // Held on the point, in the talking animation's own pose — no turn toward the boat, so the
        // face-the-boat bone eases back to how the animation has it. The boat is anchored, so there
        // is no leaving to check for — the conversation ends on the key and nothing else.
        transform.position = PerchPoint(_perch);

        // The scene's own conversation: it owns the key, the lines and the closing, so there is
        // nothing here but standing still and talking.
        if (_externalTalk) return;

        if (!TalkPressed()) return;

        // The key steps through what she has to say, and ends the conversation off the back of the
        // last line — so one press is always "carry on", and never a surprise cut away mid-speech.
        _talkLine++;
        if (_talkLine < _perch.TalkLines.Length) ShowTalkLine();
        else                                     EndTalking();
    }

    void EndTalking()
    {
        var anchor = BoatAnchor.Instance;
        if (anchor != null)
        {
            anchor.SetKeyLocked(false);
            anchor.SetAnchored(_anchorBeforeTalk);
        }

        // HideAll, not Hide: Hide leaves the black panel up, since a timed sequence normally
        // lowers that itself at the end. Ending on the key has no such tail.
        var dialogue = DialogueTextController.Instance;
        if (dialogue != null) dialogue.HideAll();

        CutToTalkCamera(false);
        PlayState(perchedState);
        _mood = Mood.Perched;
    }

    // ── A conversation the scene runs ──

    /// <summary>Is she stood on this perch right now, settled and ready to be spoken to?</summary>
    public bool IsPerchedOn(AngelPerchPoint perch) =>
        perch != null && _perch == perch && (_mood == Mood.Perched || _mood == Mood.Talking);

    /// <summary>
    /// Start a conversation the SCENE is running — the level select map, where the interact
    /// system owns the key, the prompt, the anchoring and the lines. She cuts to her own camera
    /// and plays her talking animation; everything her own talk key would borrow is left alone,
    /// because the caller has already borrowed it.
    ///
    /// False when she is not actually stood on that perch, so a prompt cannot open a conversation
    /// with an angel who is still on her way down.
    /// </summary>
    public bool BeginSceneTalk(AngelPerchPoint perch)
    {
        if (!IsPerchedOn(perch) || _externalTalk) return false;

        _externalTalk = true;
        _mood         = Mood.Talking;

        // The map stops the clock while anything is on screen, and an animator on scaled time
        // stops with it — she would stand frozen for the whole conversation.
        if (animator != null)
        {
            _animatorModeBeforeTalk = animator.updateMode;
            animator.updateMode     = AnimatorUpdateMode.UnscaledTime;
        }

        CutToTalkCamera(true);
        PlayState(talkingState);
        return true;
    }

    // ── Scripted flight (the rescue) ──
    // BoatKnockOff flies her down to the soul and back to the boat. While it does, her own
    // flying, perching and talking are all held, and she plays her flying animation.

    bool _scripted;

    /// <summary>True while something else is flying her.</summary>
    public bool InScriptedFlight => _scripted;

    /// <summary>
    /// Hands her over to be flown by someone else. False while a conversation is up — she is not
    /// pulled out of one.
    /// </summary>
    public bool BeginScriptedFlight()
    {
        if (_externalTalk || _mood == Mood.Talking) return false;

        _scripted          = true;
        _holdingStart      = false;
        _priorityWaitPerch = null;
        _arcRadius         = 0f;
        _followVelocity    = Vector3.zero;
        PlayState(flyingState);
        return true;
    }

    /// <summary>Puts her at <paramref name="position"/>, facing the way she moved to get there.</summary>
    public void ScriptedMoveTo(Vector3 position, float dt)
    {
        if (!_scripted) return;
        Vector3 before = transform.position;
        transform.position = position;
        FaceTravel(position - before, dt);
    }

    /// <summary>Puts her at <paramref name="position"/> at once, facing <paramref name="facing"/>.</summary>
    public void ScriptedPlace(Vector3 position, Vector3 facing)
    {
        if (!_scripted) return;
        transform.position = position;
        SnapFacing(facing);
    }

    /// <summary>Gives her back: she climbs from wherever she was left to her place in the flight.</summary>
    public void EndScriptedFlight()
    {
        if (!_scripted) return;
        _scripted = false;
        _perch    = null;
        BeginTakeOff();
    }

    /// <summary>Ends a conversation the scene started, and puts back what it took.</summary>
    public void EndSceneTalk()
    {
        if (!_externalTalk) return;

        _externalTalk = false;

        if (animator != null) animator.updateMode = _animatorModeBeforeTalk;

        CutToTalkCamera(false);

        // Back to the rock if she still has one — a perch taken away mid-conversation (a rebuild
        // in the editor, say) leaves nothing to stand on, so she flies.
        if (_perch != null)
        {
            PlayState(perchedState);
            _mood = Mood.Perched;
        }
        else LeaveVanishedPerch();
    }

    // ── Her camera ──

    // A straight cut both ways. Cinemachine decides the transition from the brain's default blend
    // at the moment the priority changes, so the blend is borrowed for the cut and handed back a
    // frame later — restore it any sooner and the cut back to the boat gets eased instead.
    void CutToTalkCamera(bool toAngel)
    {
        var b = Brain;
        if (b != null)
        {
            if (toAngel && !_blendBorrowed)
            {
                _blendBeforeTalk = b.DefaultBlend;
                _blendBorrowed   = true;
            }
            b.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        }

        if (talkCamera != null)
        {
            if (toAngel)
            {
                PlaceTalkCamera(_perch != null ? _perch.TalkCameraDistance : 0f);
                _camPriorityBeforeTalk = talkCamera.Priority.Value;
                talkCamera.Priority    = talkCameraPriority;
                talkCamera.gameObject.SetActive(true);
            }
            else
            {
                // Switched off rather than merely out-prioritised: a live camera that is only
                // demoted stays registered and would come back the moment anything else changed.
                // The brain falls back to the boat's camera, and the forced Cut makes that a cut.
                talkCamera.gameObject.SetActive(false);
                talkCamera.Priority = _camPriorityBeforeTalk;
                PlaceTalkCamera(0f);
            }
        }

        if (!toAngel && _blendBorrowed && isActiveAndEnabled) StartCoroutine(GiveBackBlend());
    }

    /// <summary>
    /// How far her talk camera sits from her as authored on the prefab, measured along its own
    /// view. What a perch's Camera Distance of 0 means, and what the designer shows as the default.
    /// </summary>
    public float DefaultTalkCameraDistance
    {
        get
        {
            if (talkCamera == null) talkCamera = GetComponentInChildren<CinemachineCamera>(true);
            if (talkCamera == null) return 0f;

            var t = talkCamera.transform;
            Vector3    pos = _talkCamPoseKept ? _talkCamLocalPos : t.localPosition;
            Quaternion rot = _talkCamPoseKept ? _talkCamLocalRot : t.localRotation;
            return TalkCameraAlongView(t.parent, pos, rot, out _);
        }
    }

    // How far she is in front of the camera along its view, with that view in world space. Along
    // the view rather than straight-line, so sliding by the difference keeps her where she was
    // in the frame and changes only how close up she is.
    float TalkCameraAlongView(Transform parent, Vector3 localPos, Quaternion localRot, out Vector3 forward)
    {
        Vector3 camera = parent != null ? parent.TransformPoint(localPos) : localPos;
        forward = (parent != null ? parent.rotation * localRot : localRot) * Vector3.forward;
        return Vector3.Dot(transform.position - camera, forward);
    }

    /// <summary>
    /// Puts her talk camera back where the prefab has it, then slides it along its own view to
    /// <paramref name="distance"/> from her. 0 leaves it where it was authored.
    /// </summary>
    void PlaceTalkCamera(float distance)
    {
        if (talkCamera == null || !_talkCamPoseKept) return;

        var t = talkCamera.transform;
        t.localPosition = _talkCamLocalPos;
        t.localRotation = _talkCamLocalRot;

        if (distance <= 0f) return;

        float authored = TalkCameraAlongView(t.parent, _talkCamLocalPos, _talkCamLocalRot, out Vector3 forward);
        if (authored <= 0.0001f) return;   // not looking at her at all — nothing to slide along

        t.position += forward * (authored - distance);
    }

    IEnumerator GiveBackBlend()
    {
        yield return null;   // let the brain consume the cut first

        var b = Brain;
        if (b != null) b.DefaultBlend = _blendBeforeTalk;
        _blendBorrowed = false;
    }

    CinemachineBrain Brain
    {
        get
        {
            if (brain == null && Camera.main != null) brain = Camera.main.GetComponent<CinemachineBrain>();
            if (brain == null) brain = FindFirstObjectByType<CinemachineBrain>();
            return brain;
        }
    }

    // ── Taking off ──

    void BeginTakeOff()
    {
        _tweenFrom = transform.position;
        _tween     = 0f;
        _mood      = Mood.TakingOff;

        // Straight up and out. Without clearing this she would ride the LANDING curve back out
        // again — round a circle planned for a rock she is leaving, toward a boat that has moved.
        _arcRadius = 0f;
        _joinSplit = 1f;

        PlayState(flyingState);
    }

    void UpdateTakingOff(Transform boat, float dt)
    {
        _tween += dt / Mathf.Max(0.01f, takeOffDuration);

        // Aimed at where the flight is NOW, recomputed each frame, so a boat that sails on during
        // the climb is followed rather than left behind. On the eight she climbs to a point that
        // is already travelling round it, so she arrives moving with it.
        if (flightMode == FlightMode.FigureEight) AdvanceEight(dt);

        Vector3 before = transform.position;
        transform.position = ArcPoint(_tweenFrom, FlightPoint(boat), Mathf.Clamp01(_tween));
        FaceTravel(transform.position - before, dt);

        if (_tween >= 1f) ReturnToFlight();
    }

    // Following the boat she simply eases back to it. The eight is somewhere else in the sky by
    // now and she rides it exactly rather than easing onto it, so she climbs to it as from a rock.
    void LeaveVanishedPerch()
    {
        if (flightMode == FlightMode.FigureEight) BeginTakeOff();
        else                                      ReturnToFlight();
    }

    void ReturnToFlight()
    {
        _perch          = null;
        _holdingStart   = false;
        _followVelocity = Vector3.zero;   // the tween's speed is not the follow's — let it build again
        _timer          = RandomBetween(flightTimeMin, flightTimeMax);
        _mood           = Mood.Flying;
        PlayState(flyingState);
    }

    // ── Facing ──

    // She faces the way she is travelling. Below the threshold there is no direction in the
    // movement to read, so she keeps the heading she has rather than snapping to an arbitrary one.
    void FaceTravel(Vector3 movement, float dt)
    {
        Vector3 flat = new Vector3(movement.x, 0f, movement.z);
        float   min  = minTurnSpeed * dt;
        if (flat.sqrMagnitude < min * min) return;
        FaceHorizontal(flat, dt);
    }

    void FaceHorizontal(Vector3 direction, float dt)
    {
        if (!TryHeading(direction, out Quaternion want)) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * dt);
    }

    // Perched: the face-the-boat bone turns if one is set, otherwise her whole body.
    void FaceBoat(Transform boat, float dt)
    {
        Vector3 toBoat = boat.position - transform.position;
        if (faceBoatBone == null) { FaceHorizontal(toBoat, dt); return; }

        // The angle itself is worked out in TurnBone, once this frame's animated pose is known.
        _boneLooking = true;
        _boneLookAt  = new Vector3(toBoat.x, 0f, toBoat.z);
    }

    /// <summary>The face-the-boat bone, if one is set.</summary>
    public Transform FaceBoatBone => faceBoatBone;

    /// <summary>
    /// The bone's world rotation as the animation posed it, without the turn toward the boat laid
    /// on top — so the Scene view arrow is set against the pose, not against where she happens to
    /// be looking.
    /// </summary>
    public Quaternion FaceBoatBoneRestRotation
    {
        get
        {
            if (faceBoatBone == null) return Quaternion.identity;
            if (!Application.isPlaying || !_boneTurned) return faceBoatBone.rotation;
            Transform parent = faceBoatBone.parent;
            return (parent != null ? parent.rotation : Quaternion.identity) * _boneBase;
        }
    }

    /// <summary>Which way the bone's front points in world space, given its rotation.</summary>
    public Vector3 FaceBoatBoneFront(Quaternion boneRotation) =>
        boneRotation * Quaternion.Euler(0f, faceBoatBoneForward, 0f) * Vector3.forward;

    // Laid over the animated pose every frame — LateUpdate runs after the Animator has written the
    // bone, so the turn is added to this frame's pose rather than fighting it. A bone the animation
    // does not key is left holding last frame's turn, so that is taken back off first, or it
    // would keep adding up.
    void TurnBone(float dt)
    {
        if (faceBoatBone == null) return;

        if (_boneTurned && faceBoatBone.localRotation == _boneWritten)
            faceBoatBone.localRotation = _boneBase;

        _boneBase = faceBoatBone.localRotation;

        // Measured off the bone's own front as posed this frame, so the turn only makes up the
        // difference between where the animation points it and the boat.
        if (_boneLooking)
        {
            Vector3 front = FaceBoatBoneFront(faceBoatBone.rotation);
            front.y = 0f;
            _boneYawWanted = front.sqrMagnitude < 1e-6f || _boneLookAt.sqrMagnitude < 1e-6f
                ? _boneYaw   // nothing to measure — hold
                : Vector3.SignedAngle(front, _boneLookAt, Vector3.up);

            _boneYawWanted = Mathf.Clamp(_boneYawWanted, -faceBoatBoneMaxTurn, faceBoatBoneMaxTurn);
        }

        // With a limit set she swings back round through her front. The shortest way could cut
        // across behind her, through the angles the limits rule out.
        bool limited = faceBoatBoneMaxTurn < 180f;
        _boneYaw = limited
            ? Mathf.MoveTowards(_boneYaw, _boneYawWanted, turnSpeed * dt)
            : Mathf.MoveTowardsAngle(_boneYaw, _boneYawWanted, turnSpeed * dt);

        // Its own Y, signed so a bone whose Y points down still turns her toward the boat.
        float sign = Vector3.Dot(faceBoatBone.up, Vector3.up) < 0f ? -1f : 1f;
        faceBoatBone.localRotation = _boneBase * Quaternion.Euler(0f, _boneYaw * sign, 0f);

        _boneWritten = faceBoatBone.localRotation;
        _boneTurned  = true;
    }

    void SnapFacing(Vector3 direction)
    {
        if (TryHeading(direction, out Quaternion want)) transform.rotation = want;
    }

    bool TryHeading(Vector3 direction, out Quaternion heading)
    {
        heading = transform.rotation;

        Vector3 flat = new Vector3(direction.x, 0f, direction.z);
        if (flat.sqrMagnitude < 1e-6f) return false;

        heading = Quaternion.LookRotation(flat.normalized, Vector3.up) *
                  Quaternion.Euler(0f, facingYawOffset, 0f);
        return true;
    }

    // ── Animation ──

    void PlayState(string state)
    {
        if (animator == null || string.IsNullOrEmpty(state)) return;
        animator.CrossFadeInFixedTime(state, crossFadeTime);
    }

    static float RandomBetween(float a, float b) => Random.Range(Mathf.Min(a, b), Mathf.Max(a, b));

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        // The ranges belong to the rocks now, and each AngelPerchPoint draws its own.
        // In prefab mode the boat found would be the open scene's, nowhere near her — so none.
        bool      inPrefabMode = UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) != null;
        Transform boat         = inPrefabMode ? null : Boat;

        // The point she holds when flying — the middle of the eight.
        if (boat != null)
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.5f);
            Gizmos.DrawLine(boat.position, AboveBoat(boat));
        }

        if (flightMode != FlightMode.FigureEight) return;

        // Playing: the eight she is actually flying, where it actually is, at this lap's sizes.
        if (Application.isPlaying && _eightPlaced)
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.9f);
            DrawEightGizmo(_eightCentre, _eightLeftSize, _eightRightSize);
            return;
        }

        // Not playing: the range her laps vary across — smallest faint, largest solid. Over the
        // boat if the scene has one; with none (prefab mode) she stands in for the middle.
        Vector3 centre = boat != null ? AboveBoat(boat) : transform.position;

        Gizmos.color = new Color(1f, 1f, 1f, 0.35f);
        DrawEightGizmo(centre, Mathf.Min(leftLoopSizeMin, leftLoopSizeMax),
                               Mathf.Min(rightLoopSizeMin, rightLoopSizeMax));

        Gizmos.color = new Color(1f, 1f, 1f, 0.9f);
        DrawEightGizmo(centre, Mathf.Max(leftLoopSizeMin, leftLoopSizeMax),
                               Mathf.Max(rightLoopSizeMin, rightLoopSizeMax));
    }

    // The same curve EightOffset flies: right loop over 0..π, left over π..2π.
    static void DrawEightGizmo(Vector3 centre, float left, float right)
    {
        const int Steps = 96;
        Vector3 prev = centre;
        for (int i = 1; i <= Steps; i++)
        {
            float   t    = i * Mathf.PI * 2f / Steps;
            float   size = t <= Mathf.PI ? right : left;
            float   s    = Mathf.Sin(t);
            Vector3 p    = centre + new Vector3(size * s, 0f, size * s * Mathf.Cos(t));
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
#endif
}
