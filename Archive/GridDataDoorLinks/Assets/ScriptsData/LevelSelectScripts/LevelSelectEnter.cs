using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The way into a level through an arena door. Stand the boat at the door, the prompt comes up,
/// press E and the level loads — the same interact scripting as posters, screens and the rest
/// (<see cref="LevelSelectInteractPoint"/> + this as its <see cref="LevelSelectInteractAction"/>).
///
/// Built by the Level Designer's Generate with its point and trigger sphere, from
/// the door's Enter Prompt and Enter Reach in the arena's Entrances box. Without a point (an old
/// scene), one is stood up as the map loads, reaching as far as the trigger sphere.
///
/// The trigger collider stays: souls swimming into it are still counted into the level there.
/// </summary>
public class LevelSelectEnter : LevelSelectInteractAction
{
    [Header("Level Select")]
    [Tooltip("Exact name of the scene to load (must be in Build Settings).")]
    public string sceneToLoad;

    [Tooltip("Level data passed to the next scene.")]
    public GridData gridData;

    [Tooltip("Index into GridData.entrances for the door this trigger leads to. " +
             "Set automatically by LevelSelectArenaController via PortalLink — no need to assign manually.")]
    public int entranceIndex = -1;

    // Reach used when there is no trigger sphere to take it from.
    private const float FallbackRadius = 3f;

    private LevelSelectInteractPoint _point;
    private bool _pointStoodUp; // made here, so its prompt is ours to write

    // ─────────────────────────────────────────────
    // THE INTERACT POINT
    // ─────────────────────────────────────────────

    private void Awake()
    {
        _point = GetComponent<LevelSelectInteractPoint>();
        if (_point != null) return;

        _point = gameObject.AddComponent<LevelSelectInteractPoint>();
        _point.radius = TriggerRadius();
        _pointStoodUp = true;
    }

    // After every Awake, so the arena controller has pushed gridData across first. A door built by
    // Generate carries its point with the door's own Prompt; left empty, it reads the level's name.
    private void Start()
    {
        if (_point != null && (_pointStoodUp || string.IsNullOrEmpty(_point.prompt)))
            _point.prompt = string.IsNullOrEmpty(LevelName) ? "Enter" : $"Enter {LevelName}";
    }

    private string LevelName =>
        gridData != null && !string.IsNullOrEmpty(gridData.displayName) ? gridData.displayName : null;

    // The door's trigger sphere, flat across the water — where sailing in used to ask.
    private float TriggerRadius()
    {
        var sphere = GetComponent<SphereCollider>();
        if (sphere == null) return FallbackRadius;

        Vector3 s = transform.lossyScale;
        return sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
    }

    // ─────────────────────────────────────────────
    // THE ACTION
    // ─────────────────────────────────────────────

    // A door ticked Locked in the Level Select Designer lets nothing in until it is unlocked —
    // its own unlock point is offered there instead.
    public override bool IsAvailable =>
        gridData == null || !LevelSelectDoorLocks.IsLocked(gridData.levelID, entranceIndex);

    // The scene is about to go; stopping the clock would only follow the boat in.
    public override bool PausesTime => false;

    public override bool Begin()
    {
        if (!IsAvailable) return false;

        if (string.IsNullOrEmpty(sceneToLoad))
        {
            Debug.LogWarning($"{name} has no scene assigned.", this);
            return false;
        }

        LevelSelectBoatControl boatControl = FindObjectOfType<LevelSelectBoatControl>();

        CommitSelection();
        CacheBoatState(boatControl);
        BringInTravellingSouls();
        SceneManager.LoadScene(sceneToLoad);
        return true;
    }

    // Held until the scene changes over.
    public override bool Step(bool advancePressed) => true;

    public override void End() { }

    // ─────────────────────────────────────────────
    // HELPERS
    // ─────────────────────────────────────────────

    private void CommitSelection()
    {
        if (gridData == null)
        {
            Debug.LogWarning($"{name} triggered but no GridData assigned.");
            return;
        }

        LevelSelectionCache.SelectedGridData      = gridData;
        LevelSelectionCache.SelectedEntranceIndex = entranceIndex;
        Debug.Log($"Level selected: {gridData.displayName}, entranceIndex: {entranceIndex}");
    }

    // Where the boat stood when it went in, so it can be put back there if the level lets it
    // out the way it came.
    private void CacheBoatState(LevelSelectBoatControl boatControl)
    {
        if (boatControl == null) return;
        LevelSelectionCache.BoatHasPose  = true;
        LevelSelectionCache.BoatPosition = boatControl.Position;
        LevelSelectionCache.BoatHeading  = boatControl.Heading;
    }

    // Souls swimming towards this level on a route whose band has reached it come in with the
    // boat, rather than each fish having to reach the arena first.
    private void BringInTravellingSouls()
    {
        if (gridData == null || string.IsNullOrEmpty(gridData.levelID)) return;

        var travel = FindObjectOfType<TravellingSoulFishController>();
        if (travel != null) travel.ArriveWithBoat(gridData.levelID);
    }
}
