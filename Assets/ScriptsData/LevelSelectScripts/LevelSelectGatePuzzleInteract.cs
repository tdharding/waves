using UnityEngine;

/// <summary>
/// The puzzle a rim node screen can carry instead of a poster: press the key and the view cuts to
/// the screen's camera, looking at a cross cut into the screen — four cups at N, S, W and E on two
/// crossing grooves. The sphere resting in the middle is held with the mouse and dragged along the
/// grooves, in one go, up to N, then S, then W, then E; reaching E solves it and opens the gate it
/// was given (<see cref="opensGate"/>), or the nearest <see cref="LevelSelectSoulFishGate"/> when it
/// was given none. Let go before then, or touch a node out of order, and the sphere glides back
/// along the groove to the middle and the order starts over. The key closes the screen whenever it
/// is pressed.
///
/// The arrow keys hold it too: pressing one takes hold, and the sphere runs the way the newest
/// arrow held points — along its groove, or back to the middle first and round the turn when it is
/// in the other groove. Every arrow up for 1 second and the sphere glides back to the middle, the
/// nodes it has reached still counting; it waits where it is till then.
///
/// The puzzle itself is built by the Level Select Designer when it generates, as river run stone
/// (see <see cref="GatePuzzleMesh"/>), so it is always on the screen. This only plays it: it moves
/// the <see cref="handle"/> the sphere and rod were built on, by the sizes they were built to. The
/// play, sound and cinematic come from its <see cref="GatePuzzlePreset"/> as it is played. A scrape
/// loops while the sphere moves, louder the faster it goes. With the preset's Cinematic on,
/// solving it cuts the view to the gate's camera while the gate fades.
///
/// Every field is written by the Level Select Designer when the screen is placed.
/// </summary>
public class LevelSelectGatePuzzleInteract : LevelSelectInteractAction
{
    [Tooltip("How the puzzle plays and sounds. None: the defaults. Written by the designer.")]
    public GatePuzzlePreset preset;

    [Tooltip("The camera the view cuts to while the puzzle is up. None: the view stays where it is.")]
    public LevelSelectScreenCamera screenCamera;

    [Tooltip("The id of the gate this puzzle opens — a Soul Fish Area pool's node, or an archway's gate " +
             "id. Empty: the nearest gate. Written by the designer.")]
    public string opensGate;

    [Header("Built — written by the designer")]
    [Tooltip("What the sphere and its rod were built on. Its parent is the cross's frame: x right, " +
             "y up across the screen, in metres.")]
    public Transform handle;

    [Tooltip("How far W and E are from the middle, in metres.")]
    public float armX;

    [Tooltip("How far N and S are from the middle, in metres.")]
    public float armY;

    [Tooltip("Each cup's radius, in metres — how near the sphere has to come to reach it.")]
    public float nodeRadius;

    [Tooltip("The sphere's radius, in metres.")]
    public float sphereRadius;

    [Tooltip("How far the sphere's middle is from the screen, in the cross's frame (below zero: in front).")]
    public float sphereZ;

    // Picking the sphere up: this near it, as a share of its radius.
    private const float GrabShare = 1.8f;

    // Middle is where the sphere rests, on no node.
    private const int N = 0, S = 1, W = 2, E = 3, Middle = -1;
    private static readonly int[] Order = { N, S, W, E };

    // The arrow keys, the way each points on the screen, and how fast the sphere runs while one is
    // held — in arm lengths a second, as the scrape reads speed.
    private static readonly KeyCode[] Arrows =
        { KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow };
    private static readonly Vector2[] ArrowWays = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
    private const float ArrowSpeed = 2f;

    // How long every arrow can be up before the sphere glides back to the middle, in seconds. It waits
    // where it is meanwhile, and any arrow pressed in that time carries on. The order is kept.
    private const float ArrowLetGoDelay = 1f;
    private float _arrowsUpSince = -1f; // when the last arrow came up; below zero while one is down

    // What has hold of the sphere.
    private enum Hold { None, Mouse, Arrows }

    private int     _at = Middle; // the last node the sphere reached
    private int     _step;        // how many of Order it has reached
    private Hold    _held;
    private int     _arrow = -1;  // the newest arrow pressed, which the sphere follows while it is held
    private Vector2 _sphereAt;
    private bool    _solved;
    private float   _closeAt;
    private bool    _open;

    // The glide back to the middle: where it set off from, and how far along it is (0–1).
    private Vector2 _returnFrom;
    private float   _returnT;
    private bool    _returning;

    // The scrape: how far the sphere moved since the last frame, and the volume easing after it.
    private AudioSource _scrape;
    private Vector2     _lastSphereAt;
    private float       _scrapeVolume;

    // The cinematic once solved: the gate it shows, whether it is waiting for the pause to end,
    // and when it is over.
    private LevelSelectSoulFishGate _gate;
    private LevelSelectScreenCamera _gateCamera;
    private bool  _cinematicWaiting, _inCinematic;
    private float _cinematicEnd;

    private CursorLockMode _lockBefore;
    private bool           _cursorBefore;

    /// <summary>Solved — or its gate opened on an earlier visit — it has nothing more to offer.</summary>
    public override bool IsAvailable => !_solved && !GateAlreadyOpen;

    // Its Triggers Event goes off only for a solve — closing it partway does not count.
    public override bool Completed => _solved;

    private bool GateAlreadyOpen
    {
        get
        {
            var gate = string.IsNullOrEmpty(opensGate)
                     ? LevelSelectSoulFishGate.Nearest(transform.position)
                     : LevelSelectSoulFishGate.Find(opensGate);
            return gate != null && gate.IsOpen;
        }
    }

    private GatePuzzlePreset Settings => GatePuzzlePreset.Resolve(preset);

    // The cross's frame, the handle moves across.
    private Transform Frame => handle != null ? handle.parent : null;

    private Vector2 NodeAt(int node) => node switch
    {
        N => new Vector2(0f,  armY),
        S => new Vector2(0f, -armY),
        W => new Vector2(-armX, 0f),
        E => new Vector2( armX, 0f),
        _ => Vector2.zero,
    };

    private void OnDisable() => End();

    // ─────────────────────────────────────────────
    // OPENING AND CLOSING
    // ─────────────────────────────────────────────

    public override bool Begin()
    {
        if (Frame == null)
        {
            Debug.LogWarning($"[LevelSelectGatePuzzleInteract] '{name}' has no puzzle built — " +
                             "Generate the river again.", this);
            return false;
        }

        _held  = Hold.None;
        _arrow = -1;
        _arrowsUpSince = -1f;
        PlaceSphere(NodeAt(_at));
        _lastSphereAt = _sphereAt;

        _lockBefore   = Cursor.lockState;
        _cursorBefore = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;

        StartScrape();

        if (screenCamera != null && screenCamera.isActiveAndEnabled) screenCamera.Look(transform);
        _open = true;
        return true;
    }

    public override bool Step(bool advancePressed)
    {
        if (advancePressed) return false;

        if (_solved)
        {
            Scrape();
            if (Time.unscaledTime < _closeAt) return true;
            if (_cinematicWaiting) StartCinematic();
            return _inCinematic && Time.unscaledTime < _cinematicEnd;
        }

        if (_returning)
        {
            Glide();
            Scrape();
            return true;
        }

        if (_held == Hold.None)
        {
            if (Input.GetMouseButtonDown(0) && Pick(out Vector2 at) &&
                (at - _sphereAt).magnitude <= sphereRadius * GrabShare)
                _held = Hold.Mouse;
            else if (ArrowPressed())
                _held = Hold.Arrows;
            Scrape();
            return true;
        }

        if (_held == Hold.Mouse)
        {
            if (Pick(out Vector2 over)) PlaceSphere(OnCross(over));
            Touch();
            if (_held == Hold.Mouse && !Input.GetMouseButton(0)) StartReturn();
        }
        else if (ArrowHeld(out Vector2 way))
        {
            _arrowsUpSince = -1f;
            float arm = 0.5f * (armX + armY);
            PlaceSphere(Steer(_sphereAt, way, ArrowSpeed * arm * Time.unscaledDeltaTime));
            Touch();
        }
        else
        {
            if (_arrowsUpSince < 0f) _arrowsUpSince = Time.unscaledTime;
            if (Time.unscaledTime - _arrowsUpSince >= ArrowLetGoDelay) StartReturn(keepOrder: true);
        }

        Scrape();
        return true;
    }

    public override void End()
    {
        if (!_open) return;
        _open  = false;
        _held  = Hold.None;
        _arrow = -1;

        // Closed partway: it is back in the middle, the order from the start, next time it is opened.
        if (!_solved)
        {
            _returning = false;
            _at        = Middle;
            _step      = 0;
            PlaceSphere(NodeAt(Middle));
        }

        // Closed partway through the cinematic, or before it began: the gate is opened all the same.
        if (_cinematicWaiting && _gate != null) _gate.Open();
        _cinematicWaiting = false;
        if (_inCinematic && _gateCamera != null) _gateCamera.Release();
        _inCinematic = false;

        if (screenCamera != null) screenCamera.Release();
        StopScrape();

        Cursor.lockState = _lockBefore;
        Cursor.visible   = _cursorBefore;
    }

    // ─────────────────────────────────────────────
    // PLAYING
    // ─────────────────────────────────────────────

    // Where the mouse is over the cross, in the cross's own units — read on the plane through the
    // sphere's middle, so it is the sphere you take hold of. False when it is off the plane.
    private bool Pick(out Vector2 at)
    {
        at = default;
        var cam   = Camera.main;
        var frame = Frame;
        if (cam == null || frame == null) return false;

        Ray   ray   = cam.ScreenPointToRay(Input.mousePosition);
        Plane plane = new Plane(frame.forward, frame.TransformPoint(new Vector3(0f, 0f, sphereZ)));
        if (!plane.Raycast(ray, out float distance)) return false;

        Vector3 local = frame.InverseTransformPoint(ray.GetPoint(distance));
        at = new Vector2(local.x, local.y);
        return true;
    }

    // The nearer of the two grooves to where the mouse is, the sphere held in it.
    private Vector2 OnCross(Vector2 at)
    {
        var across = new Vector2(Mathf.Clamp(at.x, -armX, armX), 0f);
        var upDown = new Vector2(0f, Mathf.Clamp(at.y, -armY, armY));
        return (across - at).sqrMagnitude <= (upDown - at).sqrMagnitude ? across : upDown;
    }

    // A fresh press of an arrow takes hold of the sphere — only a fresh one, so an arrow still held
    // through the glide back does not send it off again.
    private bool ArrowPressed()
    {
        for (int i = 0; i < Arrows.Length; i++)
            if (Input.GetKeyDown(Arrows[i])) { _arrow = i; return true; }
        return false;
    }

    // The way the sphere runs while the arrows hold it, in the cross's frame: the newest arrow
    // pressed while it is still down, or else any other still down. False once none are.
    private bool ArrowHeld(out Vector2 way)
    {
        way = default;
        for (int i = 0; i < Arrows.Length; i++)
            if (Input.GetKeyDown(Arrows[i])) _arrow = i;

        if (_arrow < 0 || !Input.GetKey(Arrows[_arrow]))
        {
            _arrow = -1;
            for (int i = 0; i < Arrows.Length; i++)
                if (Input.GetKey(Arrows[i])) { _arrow = i; break; }
            if (_arrow < 0) return false;
        }

        way = OnScreen(ArrowWays[_arrow]);
        return true;
    }

    // Which of the cross's four ways — x right, y up — looks most like this way on the screen,
    // through the camera, so up is up however the screen stands.
    private Vector2 OnScreen(Vector2 screenWay)
    {
        var cam   = Camera.main;
        var frame = Frame;
        if (cam == null || frame == null) return screenWay;

        Vector3 middle = frame.position;
        Vector2 o      = cam.WorldToScreenPoint(middle);
        Vector2 right  = ((Vector2)cam.WorldToScreenPoint(middle + frame.right * 0.1f) - o).normalized;
        Vector2 up     = ((Vector2)cam.WorldToScreenPoint(middle + frame.up    * 0.1f) - o).normalized;

        float r = Vector2.Dot(right, screenWay), u = Vector2.Dot(up, screenWay);
        return Mathf.Abs(r) >= Mathf.Abs(u) ? new Vector2(Mathf.Sign(r), 0f) : new Vector2(0f, Mathf.Sign(u));
    }

    // The sphere moved this far the given way along the cross: along its groove when that groove
    // lies that way, or back to the middle first and on round the turn when it is in the other one.
    // It stops at the end of the groove.
    private Vector2 Steer(Vector2 at, Vector2 way, float distance)
    {
        bool  across = way.x != 0f;
        float off    = across ? at.y : at.x; // how far up the other groove it is

        if (off != 0f)
        {
            float back = Mathf.Min(distance, Mathf.Abs(off));
            off      -= Mathf.Sign(off) * back;
            distance -= back;
            at = across ? new Vector2(0f, off) : new Vector2(off, 0f);
            if (off != 0f) return at;
        }

        return across ? new Vector2(Mathf.Clamp(at.x + way.x * distance, -armX, armX), 0f)
                      : new Vector2(0f, Mathf.Clamp(at.y + way.y * distance, -armY, armY));
    }

    // The node the sphere is over while it is dragged: the next in the order counts, the last one
    // it reached is left alone, and any other sends it back to the middle.
    private void Touch()
    {
        for (int node = 0; node < 4; node++)
        {
            if ((NodeAt(node) - _sphereAt).magnitude > nodeRadius || node == _at) continue;

            if (node != Order[_step]) { StartReturn(); return; }

            _at = node;
            _step++;
            if (_step == Order.Length)
            {
                _held = Hold.None;
                PlaceSphere(NodeAt(node));
                Solve();
            }
            return;
        }
    }

    // Let go, or out of order: the sphere glides back to the middle — straight down whichever
    // groove it is in — and the order starts over. Arrows up a while: back to the middle, the
    // nodes reached so far still counting.
    private void StartReturn(bool keepOrder = false)
    {
        _held     = Hold.None;
        _arrow    = -1;
        _arrowsUpSince = -1f;
        if (!keepOrder)
        {
            _at   = Middle;
            _step = 0;
        }

        _returnFrom = _sphereAt;
        _returnT    = 0f;
        _returning  = _returnFrom.sqrMagnitude > 1e-12f && Settings.returnTime > 0f;
        if (!_returning) PlaceSphere(NodeAt(Middle));
    }

    // One frame of the glide, eased in and out. Unscaled: the map's clock is stopped while it is up.
    private void Glide()
    {
        _returnT = Mathf.MoveTowards(_returnT, 1f, Time.unscaledDeltaTime / Mathf.Max(Settings.returnTime, 1e-4f));
        PlaceSphere(Vector2.Lerp(_returnFrom, NodeAt(Middle), Mathf.SmoothStep(0f, 1f, _returnT)));

        if (_returnT >= 1f) _returning = false;
    }

    private void Solve()
    {
        var settings = Settings;
        _solved  = true;
        _closeAt = Time.unscaledTime + settings.solvedPause;

        _gate = string.IsNullOrEmpty(opensGate)
              ? LevelSelectSoulFishGate.Nearest(transform.position)
              : LevelSelectSoulFishGate.Find(opensGate);

        if (_gate == null)
        {
            Debug.LogWarning($"[LevelSelectGatePuzzleInteract] '{name}' was solved but there is no " +
                             (string.IsNullOrEmpty(opensGate) ? "gate to open" : $"gate '{opensGate}'") +
                             " — tick Soul Fish Area on a pool with a doorway, or Gate on an archway, and Generate.", this);
            return;
        }

        // With the cinematic the gate waits to be opened until the view is on it.
        _gateCamera = _gate.gateCamera;
        bool camera = _gateCamera != null && _gateCamera.isActiveAndEnabled;
        if (settings.cinematic && !camera && !_gate.acrossRiver)
            Debug.LogWarning($"[LevelSelectGatePuzzleInteract] '{name}' has Cinematic on but the gate on " +
                             $"'{_gate.poolNodeId}' has no Gate Camera — tick Gate Camera on its pool.", this);

        _cinematicWaiting = settings.cinematic && camera;
        if (!_cinematicWaiting) _gate.Open();
    }

    // The view off the screen and onto the gate, and the gate starting to fade.
    private void StartCinematic()
    {
        _cinematicWaiting = false;
        _inCinematic      = true;
        _cinematicEnd     = Time.unscaledTime + _gate.fadeTime + Settings.cinematicHold;

        StopScrape();

        _gateCamera.Look(_gate.FocusPoint);
        if (screenCamera != null) screenCamera.Release();
        _gate.Open();
    }

    private void PlaceSphere(Vector2 at)
    {
        _sphereAt = at;
        if (handle != null) handle.localPosition = new Vector3(at.x, at.y, handle.localPosition.z);
    }

    // ─────────────────────────────────────────────
    // SOUND
    // ─────────────────────────────────────────────

    private void StartScrape()
    {
        var clip = Settings.scrapeSound;
        if (clip == null || !Application.isPlaying) return;

        if (_scrape == null)
        {
            _scrape = gameObject.AddComponent<AudioSource>();
            _scrape.hideFlags    = HideFlags.DontSave;
            _scrape.playOnAwake  = false;
            _scrape.loop         = true;
            _scrape.spatialBlend = 0f;
        }

        _scrape.clip   = clip;
        _scrapeVolume  = 0f;
        _scrape.volume = 0f;
        _scrape.Play();
    }

    private void StopScrape()
    {
        if (_scrape != null) _scrape.Stop();
        _scrapeVolume = 0f;
    }

    // The volume follows how fast the sphere moved this frame — in arm lengths a second — eased.
    private void Scrape()
    {
        float dt    = Time.unscaledDeltaTime;
        float moved = (_sphereAt - _lastSphereAt).magnitude;
        _lastSphereAt = _sphereAt;
        if (_scrape == null || !_scrape.isPlaying || dt <= 0f) return;

        var   settings = Settings;
        float speed    = moved / dt / Mathf.Max(0.5f * (armX + armY), 1e-6f);
        float target   = settings.scrapeVolume * Mathf.Clamp01(speed / Mathf.Max(settings.fullVolumeSpeed, 1e-4f));
        float ease     = settings.volumeSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-dt / settings.volumeSmoothing);

        _scrapeVolume  = Mathf.Lerp(_scrapeVolume, target, ease);
        _scrape.volume = _scrapeVolume;
    }
}
