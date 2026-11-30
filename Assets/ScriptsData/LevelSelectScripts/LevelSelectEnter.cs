using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The way into another level through a door — an arena's or a wall entrance's. Stand the boat at
/// the door, the prompt comes up, press E and the level the door leads into loads, the boat coming
/// out of the door picked there (<see cref="toScene"/>, <see cref="toDoorKey"/>). The same interact
/// scripting as posters, screens and the rest (<see cref="LevelSelectInteractPoint"/> + this as its
/// <see cref="LevelSelectInteractAction"/>).
///
/// Built by the Level Designer's Generate with its point and trigger sphere, from the door's Level
/// and Door rows, Enter Prompt and Enter Reach. Without a point (an old scene), one is stood up as
/// the map loads, reaching as far as the trigger sphere.
///
/// The trigger collider stays: souls swimming into it are still counted into the level there.
/// </summary>
public class LevelSelectEnter : LevelSelectInteractAction
{
    [Header("Level Select")]
    [Tooltip("Exact name of the scene to load (must be in Build Settings). Written by Generate: the " +
             "scene of the level this door leads into.")]
    public string sceneToLoad;

    [Tooltip("Level data passed to the next scene.")]
    public GridData gridData;

    [Tooltip("Index into GridData.entrances for the door this trigger leads to. " +
             "Set automatically by LevelSelectArenaController via PortalLink — no need to assign manually.")]
    public int entranceIndex = -1;

    [Header("Door")]
    [Tooltip("This door, the way doors name themselves: its arena and entrance, or its wall and node. " +
             "Written by Generate.")]
    public string doorKey = "";

    [Tooltip("The scene of the Level Designer level this door leads into. Written by Generate.")]
    public string toScene = "";

    [Tooltip("The door in that level the boat comes out of. Written by Generate.")]
    public string toDoorKey = "";

    [Tooltip("The name of the level this door leads into, for the Enter prompt. Written by Generate.")]
    public string toLevelName = "";

    // Reach used when there is no trigger sphere to take it from.
    private const float FallbackRadius = 3f;

    private LevelSelectInteractPoint _point;
    private bool _pointStoodUp; // made here, so its prompt is ours to write

    /// <summary>
    /// What this door's lock is saved under once unlocked: this level's scene and the door. Doors
    /// built before they named themselves keep the old level + entrance.
    /// </summary>
    public string LockId => !string.IsNullOrEmpty(doorKey)
        ? LevelSelectDoors.LockId(gameObject.scene.name, doorKey)
        : gridData != null && !string.IsNullOrEmpty(gridData.levelID) ? $"{gridData.levelID}#{entranceIndex}" : null;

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

    // After every Awake. A door built by Generate carries its point with the door's own Prompt;
    // left empty, it reads the name of the level it leads into.
    private void Start()
    {
        if (_point != null && (_pointStoodUp || string.IsNullOrEmpty(_point.prompt)))
            _point.prompt = string.IsNullOrEmpty(toLevelName) ? "Enter" : $"Enter {toLevelName}";
    }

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

    // A door ticked Locked in the Level Designer lets nothing in until it is unlocked — its own
    // unlock point is offered there instead.
    public override bool IsAvailable => !LevelSelectDoors.IsLocked(LockId);

    // The scene is about to go; stopping the clock would only follow the boat in.
    public override bool PausesTime => false;

    public override bool Begin()
    {
        if (!IsAvailable) return false;

        if (string.IsNullOrEmpty(toScene))
        {
            Debug.LogWarning($"[LevelSelectEnter] '{name}' leads into no level — pick its Level and Door " +
                             "in the Level Designer and Generate.", this);
            return false;
        }
        if (!Application.CanStreamedLevelBeLoaded(toScene))
        {
            Debug.LogWarning($"[LevelSelectEnter] '{name}' leads into scene '{toScene}', which is not in Build " +
                             "Settings (or is switched off there).", this);
            return false;
        }

        // Where the boat comes out in the level it is going into, read by its LevelSelectDataController.
        LevelSelectionCache.ArrivalScene   = toScene;
        LevelSelectionCache.ArrivalDoorKey = toDoorKey;
        Debug.Log($"[LevelSelectEnter] '{name}' → level '{toLevelName}' (scene '{toScene}'), door '{toDoorKey}'.", this);

        SceneManager.LoadScene(toScene);
        return true;
    }

    // Held until the scene changes over.
    public override bool Step(bool advancePressed) => true;

    public override void End() { }
}

/// <summary>
/// The doors of a level, by the names they give themselves — an arena door by its arena's node and
/// entrance, a wall entrance by its wall and node — and where the boat comes out of each. Shared by
/// the door links between levels, the designer's Start Door and the door locks.
/// </summary>
public static class LevelSelectDoors
{
    public static string ArenaKey(string arenaNodeId, int entrance) => $"arena/{arenaNodeId}/{entrance}";
    public static string WallKey(string wallId, string wallNodeId)  => $"wall/{wallId}/{wallNodeId}";

    /// <summary>What a door's lock is saved under: its level's scene and the door.</summary>
    public static string LockId(string sceneName, string doorKey) => $"{sceneName}/{doorKey}";

    /// <summary>Whether the door is ticked Locked and the player has not unlocked it yet.</summary>
    public static bool IsLocked(string lockId) => LevelSelectDoorLocks.IsLocked(lockId);

    /// <summary>
    /// Where the boat comes out of the door named <paramref name="doorKey"/> in the open scene, and
    /// the way it faces — the boat exit Generate wrote onto it. False when there is no such door.
    /// </summary>
    public static bool TryFindBoatExit(string doorKey, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (string.IsNullOrEmpty(doorKey)) return false;

        string[] parts = doorKey.Split('/');
        if (parts.Length != 3) return false;

        if (parts[0] == "arena" && int.TryParse(parts[2], out int entrance))
        {
            foreach (var tag in Object.FindObjectsByType<LevelSelectDesignerArenaTag>(FindObjectsSortMode.None))
            {
                if (tag.nodeId != parts[1]) continue;
                var arena = tag.GetComponentInChildren<LevelSelectArenaController>();
                if (arena != null && arena.TryGetBoatExit(entrance, out position, out rotation)) return true;
            }
            return false;
        }

        if (parts[0] == "wall")
        {
            foreach (var wallDoor in Object.FindObjectsByType<LevelSelectWallEntrance>(FindObjectsSortMode.None))
            {
                if (wallDoor.wallId != parts[1] || wallDoor.nodeId != parts[2] || !wallDoor.HasBoatExit) continue;
                Vector3 forward = wallDoor.boatExitForward;
                forward.y = 0f;
                if (forward.sqrMagnitude < 1e-6f) continue;
                position = wallDoor.boatExitPosition;
                rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
                return true;
            }
        }
        return false;
    }
}
