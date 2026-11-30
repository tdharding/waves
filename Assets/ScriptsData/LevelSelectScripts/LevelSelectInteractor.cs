using UnityEngine;

/// <summary>
/// The boat's side of interacting: it watches the <see cref="LevelSelectInteractPoint"/>s on the
/// map, prompts for the nearest one in reach, and on the key runs what that point carries.
///
/// One of these in the scene — the map, or an interior made in the Internal Environment Designer.
/// On the map it works the map boat (<see cref="LevelSelectBoatControl"/>); in an interior, which
/// has no map boat, it works the level's boat (<see cref="LevelScene"/>) and its
/// <see cref="BoatAnchor"/>. While something is running the boat is anchored and its own anchor
/// key is locked, so there is no sailing off from under a poster — and the
/// anchor is remembered rather than assumed, so closing one does not lift an anchor you had
/// dropped yourself. The same borrow the angel makes for a conversation in a level.
///
/// On the map the camera is held facing as well as the boat held still (a level's boat has no
/// such hold), and the clock is stopped for as long as it is up, so nothing on the map moves on behind what you are looking at.
/// </summary>
public class LevelSelectInteractor : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The map boat. Left empty, the one in the scene is found at start; with none " +
             "(an interior), the level's own boat is used.")]
    [SerializeField] private LevelSelectBoatControl boatControl;

    [Header("Input")]
    [Tooltip("Pressed in reach of a point to start it, and pressed again to carry it on or " +
             "close it.")]
    public KeyCode interactKey = KeyCode.E;

    // ── State ──────────────────────────────────────────────────────
    private LevelSelectInteractPoint _running;     // what is up right now, if anything
    private bool                     _anchorBefore; // was the boat anchored before it opened?

    /// <summary>Whether an interaction is up right now.</summary>
    public bool IsRunning => _running != null;

    private void Awake()
    {
        if (boatControl == null) boatControl = FindObjectOfType<LevelSelectBoatControl>();
    }

    // After every Awake, so a level's controller has signed its scene in first.
    private void Start()
    {
        if (!HasBoat)
            Debug.LogWarning("[LevelSelectInteractor] No boat in the scene — no map boat and no " +
                             "level boat — nothing to measure reach from, so nothing will ever prompt.", this);
    }

    private void Update()
    {
        if (!HasBoat) return;

        // A paused map holds whatever is on screen: the key is not read, and a poster that is
        // up stays up rather than being closed behind the menu.
        if (PauseManager.IsPaused) return;

        // The intro drives the boat itself and a menu takes it away entirely — neither is a
        // time to be standing reading a poster.
        if (BoatHeldElsewhere)
        {
            if (IsRunning) Close();
            Prompt(null);
            return;
        }

        bool pressed = Input.GetKeyDown(interactKey);

        if (IsRunning)
        {
            // Re-asserted every frame rather than set once: the pause menu puts the clock back
            // to 1 on its way out, and a poster that was up behind it is still up.
            if (PausesTime(_running)) Time.timeScale = 0f;

            StepRunning(pressed);
            return;
        }

        var nearest = Nearest();
        Prompt(nearest);

        if (pressed && nearest != null) Open(nearest);
    }

    private void OnDisable()
    {
        // Leaving the scene, or this being turned off, must not leave the boat anchored with a
        // poster on screen and no way to press it away.
        if (IsRunning) Close();
    }

    // ─────────────────────────────────────────────
    // WHAT IS IN REACH
    // ─────────────────────────────────────────────

    /// <summary>The point in reach whose middle the boat stands nearest, or none.</summary>
    private LevelSelectInteractPoint Nearest()
    {
        Vector3 boat    = BoatPosition;
        LevelSelectInteractPoint best = null;
        float   bestDistance = float.MaxValue;

        var points = LevelSelectInteractPoint.All;
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point == null || !point.InReach(boat)) continue;

            float distance = point.FlatDistanceTo(boat);
            if (distance >= bestDistance) continue;

            best         = point;
            bestDistance = distance;
        }

        return best;
    }

    private void Prompt(LevelSelectInteractPoint point)
    {
        var ui = LevelSelectInteractPromptUI.Instance;
        if (ui == null) return;

        if (point == null) ui.Hide();
        else               ui.Show($"[{interactKey}] {point.prompt}");
    }

    // ─────────────────────────────────────────────
    // RUNNING ONE
    // ─────────────────────────────────────────────

    private void Open(LevelSelectInteractPoint point)
    {
        var action = point.Action;
        if (action == null || !action.Begin()) return;

        _running = point;

        // Remembered, not assumed — you may have anchored to look around before pressing.
        _anchorBefore = BoatAnchored;
        HoldBoat(true, true);

        // The map holds its breath while you look: the water, the fish and everything else on
        // it stop where they are rather than carrying on behind what is on screen. Only for
        // what asks for it — a conversation has to keep its clock to fade its lines in.
        if (PausesTime(point)) Time.timeScale = 0f;

        // The prompt is what brought you here; it has no business sitting over the poster.
        Prompt(null);
    }

    private static bool PausesTime(LevelSelectInteractPoint point) =>
        point != null && point.Action != null && point.Action.PausesTime;

    private void StepRunning(bool pressed)
    {
        var action = _running.Action;
        if (action == null) { Close(); return; }

        if (!action.Step(pressed)) Close();
    }

    private void Close()
    {
        var point = _running;
        _running = null;

        // Asked before End, which may put the action's own state back.
        bool completed = point != null && point.Action != null && point.Action.Completed;

        point?.Action?.End();

        if (completed && !string.IsNullOrEmpty(point.triggersEvent))
            EventProgress.Trigger(point.triggersEvent, $"interact point '{point.name}'");

        // The clock starts again — unless a menu is up, which has stopped it for its own
        // reasons and will start it again itself.
        if (!PauseManager.IsPaused) Time.timeScale = 1f;

        HoldBoat(false, _anchorBefore);
    }

    // ─────────────────────────────────────────────
    // THE BOAT — THE MAP'S, OR A LEVEL'S
    // ─────────────────────────────────────────────

    // A level's boat: the moving body, else its root. Asked each time — the level signs in late
    // and is gone with its scene.
    private static Transform LevelBoat
    {
        get
        {
            var level = LevelScene.Current;
            if (level == null) return null;
            var movement = level.GetBoatMovement();
            return movement != null ? movement.transform : level.GetBoatRoot();
        }
    }

    private bool HasBoat => boatControl != null || LevelBoat != null;

    private Vector3 BoatPosition => boatControl != null ? boatControl.Position : LevelBoat.position;

    // The map's intro drives the boat itself and a menu takes it away entirely. A level's boat
    // has neither.
    private bool BoatHeldElsewhere => boatControl != null && (boatControl.IntroMode || boatControl.ControlsFrozen);

    private bool BoatAnchored =>
        boatControl != null ? boatControl.IsAnchored
                            : BoatAnchor.Instance != null && BoatAnchor.Instance.IsAnchored;

    /// <summary>
    /// Holds the boat while something is up (anchored, its anchor key locked, and on the map its
    /// view), or lets it go, anchored or not as <paramref name="anchored"/> says.
    /// </summary>
    private void HoldBoat(bool hold, bool anchored)
    {
        if (boatControl != null)
        {
            boatControl.SetAnchored(anchored);
            boatControl.SetKeyLocked(hold);

            // Turning about the boat while a poster is up would swing the camera off whatever
            // brought it up.
            boatControl.SetLookLocked(hold);
            return;
        }

        // The same borrow the angel makes for a conversation in a level.
        var anchor = BoatAnchor.Instance;
        if (anchor == null)
        {
            if (hold)
                Debug.LogWarning("[LevelSelectInteractor] No BoatAnchor in the scene — the boat will " +
                                 "not stop while this is up.", this);
            return;
        }
        anchor.SetAnchored(anchored);
        anchor.SetKeyLocked(hold);
    }
}
