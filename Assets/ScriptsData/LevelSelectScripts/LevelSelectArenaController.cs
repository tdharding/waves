using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Root controller for a level arena in the level select scene. Built by the Level
/// Designer's Generate together with the arena's doors (no prefab): GridData is set here and
/// pushed to every door's <see cref="LevelSelectEnter"/> in Awake.
/// </summary>
public class LevelSelectArenaController : MonoBehaviour
{
    [Header("Level")]
    public GridData gridData;

    [Header("Wave Plane")]
    public LevelSelectWavePlane wavePlane;

    [System.Serializable]
    public class PortalLink
    {
        [Tooltip("Index into GridData.entrances for the door this river path leads to.")]
        public int entranceIndex = -1;

        [Tooltip("The LevelSelectEnter trigger on the river that leads to this door.")]
        public LevelSelectEnter trigger;

        [Tooltip("Where the boat comes out when the player leaves the level by this door: out " +
                 "past the door by its Boat Spawn Distance, on the water. Written by the Level " +
                 "Select Designer.")]
        public Vector3 boatExitPosition;

        [Tooltip("Which way the boat faces when it comes out — straight out from the arena, away " +
                 "from the door. Written by the Level Designer; zero means not written yet.")]
        public Vector3 boatExitForward;

        public bool HasBoatExit => boatExitForward.sqrMagnitude > 1e-6f;
    }

    [Header("Portal Links")]
    [Tooltip("One entry per river path that leads into this arena. " +
             "The controller pushes gridData and entranceIndex to each trigger in Awake, " +
             "so you only need to set them here rather than on each individual trigger.")]
    public List<PortalLink> portalLinks = new List<PortalLink>();

    private void Awake()
    {
        if (gridData != null && !string.IsNullOrEmpty(gridData.displayName))
            gameObject.name = gridData.displayName;

        foreach (var link in portalLinks)
        {
            if (link.trigger == null) continue;
            link.trigger.gridData      = gridData;
            link.trigger.entranceIndex = link.entranceIndex;
            Debug.Log($"[ArenaController] Wired trigger '{link.trigger.name}' → entranceIndex: {link.entranceIndex}");
        }

        if (wavePlane != null)
            wavePlane.SetGridData(gridData);
    }

    // ─────────────────────────────────────────────
    // LOCKED DOORS
    // ─────────────────────────────────────────────

    // This arena's doors registered as locked (their lock ids), handed back when it goes.
    private readonly List<string> _lockedDoors = new List<string>();

    // After every Awake, so each door has been given its GridData and entrance index.
    private void Start() => SetUpDoorLocks();

    private void OnDestroy()
    {
        foreach (string lockId in _lockedDoors)
            LevelSelectDoorLocks.Unregister(lockId);
        _lockedDoors.Clear();
    }

    /// <summary>
    /// Every door of this arena ticked Locked in the Level Select Designer (the arena's Entrances
    /// box): registered so it lets nothing in, with an E point stood at the door to unlock it —
    /// offered once the lock's Needs Event has been triggered, or straight away without one. Read
    /// from the world's designer data on the scene's <see cref="LevelSelectDataController"/>, so
    /// nothing here needs wiring or rebuilding.
    /// </summary>
    private void SetUpDoorLocks()
    {
        var scene = FindAnyObjectByType<LevelSelectDataController>();
        var data  = scene != null ? scene.DesignerData : null;
        if (data == null || data.arenas == null) return;

        // This arena in the designer data: by the node it was built from, else by its level.
        var    tag    = GetComponentInParent<LevelSelectDesignerArenaTag>();
        string nodeId = tag != null ? tag.nodeId : null;
        var arena = !string.IsNullOrEmpty(nodeId)
            ? data.arenas.Find(a => a != null && a.nodeId == nodeId)
            : gridData != null ? data.arenas.Find(a => a != null && a.gridData != null && a.gridData.levelID == gridData.levelID) : null;
        if (arena == null || arena.doorLocks == null) return;

        foreach (var doorLock in arena.doorLocks)
        {
            if (doorLock == null || !doorLock.locked) continue;

            var link = portalLinks.Find(l => l != null && l.trigger != null && l.entranceIndex == doorLock.entranceIndex);
            if (link == null)
            {
                Debug.LogWarning($"[DoorLock] Door {doorLock.entranceIndex} of arena '{name}' is locked, but there " +
                                 "is no door for it — nowhere to unlock it from. Generate in the Level Designer.", this);
                continue;
            }

            string lockId = link.trigger.LockId;
            LevelSelectDoorLocks.Register(lockId);
            _lockedDoors.Add(lockId);
            StandUpUnlockPoint(doorLock, link.trigger, this);
        }
    }

    /// <summary>
    /// The E point that unlocks a locked door, stood at the door's trigger sphere: its prompt and
    /// reach the lock's, offered once its Needs Event has been triggered. Shared with the doors
    /// standing in walls (<see cref="LevelSelectWallEntrance"/>).
    /// </summary>
    public static void StandUpUnlockPoint(LevelSelectDesignerData.DesignerDoorLock doorLock,
                                          LevelSelectEnter door, Object context)
    {
        string lockId = door.LockId;

        // Built switched off so the point never wakes without its action beside it.
        var go = new GameObject($"DoorLock {door.entranceIndex}");
        go.SetActive(false);
        go.transform.SetParent(door.transform, false);
        var reach = DoorTrigger(door);
        if (reach != null) go.transform.position = reach.bounds.center;

        var point = go.AddComponent<LevelSelectInteractPoint>();
        point.prompt        = doorLock.prompt;
        point.radius        = doorLock.radius;
        point.triggersEvent = doorLock.triggersEvent ?? "";

        var action = go.AddComponent<LevelSelectDoorUnlockInteract>();
        action.lockId        = lockId;
        action.needsEvent    = doorLock.needsEvent ?? "";
        action.cinematic     = doorLock.unlockCinematic ? doorLock.unlockCinematicPreset : null;

        go.SetActive(true);

        Debug.Log($"[DoorLock] Door '{lockId}' locked — E unlocks it " +
                  (string.IsNullOrEmpty(action.needsEvent)
                      ? "straight away."
                      : $"once Event '{action.needsEvent}' is triggered (now: " +
                        $"{(EventProgress.IsTriggered(action.needsEvent) ? "triggered" : "not yet")})."), context);
    }

    // The door's trigger sphere — where the boat stands to be at the door.
    private static Collider DoorTrigger(LevelSelectEnter door)
    {
        foreach (var c in door.GetComponentsInChildren<Collider>(true))
            if (c.isTrigger) return c;
        return null;
    }

    // ─────────────────────────────────────────────
    // BOAT EXIT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Where the boat comes out of door <paramref name="entranceIndex"/> of this arena, and the
    /// way it faces. False when there is no such door, or the designer has not written its exit.
    /// </summary>
    public bool TryGetBoatExit(int entranceIndex, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;

        var link = portalLinks.Find(l => l != null && l.entranceIndex == entranceIndex);
        if (link == null || !link.HasBoatExit) return false;

        Vector3 forward = link.boatExitForward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) return false;

        position = link.boatExitPosition;
        rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        return true;
    }

    /// <summary>
    /// The boat exit of door <paramref name="entranceIndex"/> of the arena showing
    /// <paramref name="levelID"/>, from every arena in the open scene. False when none has it.
    /// </summary>
    public static bool TryFindBoatExit(string levelID, int entranceIndex,
                                       out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (string.IsNullOrEmpty(levelID)) return false;

        foreach (var arena in FindObjectsByType<LevelSelectArenaController>(FindObjectsSortMode.None))
        {
            if (arena.gridData == null || arena.gridData.levelID != levelID) continue;
            if (arena.TryGetBoatExit(entranceIndex, out position, out rotation)) return true;
        }

        // A door standing in a wall rather than an arena.
        return LevelSelectWallEntrance.TryFindBoatExit(levelID, entranceIndex, out position, out rotation);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (gridData != null && !string.IsNullOrEmpty(gridData.displayName))
            gameObject.name = gridData.displayName;
    }


    // One colour per link so you can tell doors apart at a glance
    private static readonly Color[] _linkColours = new Color[]
    {
        new Color(0f,   1f,   1f,   1f), // cyan
        new Color(1f,   0.5f, 0f,   1f), // orange
        new Color(0.4f, 1f,   0.4f, 1f), // green
        new Color(1f,   0.3f, 0.8f, 1f), // pink
    };

    // Where each door lets the boat out, and which way it faces.
    private void OnDrawGizmosSelected()
    {
        if (portalLinks == null) return;

        for (int i = 0; i < portalLinks.Count; i++)
        {
            var link = portalLinks[i];
            if (link == null || !link.HasBoatExit) continue;

            Color   col = _linkColours[i % _linkColours.Length];
            Vector3 at  = link.boatExitPosition;
            Vector3 fwd = link.boatExitForward.normalized;

            Gizmos.color = col;
            Gizmos.DrawSphere(at, 0.3f);

            UnityEditor.Handles.color = col;
            UnityEditor.Handles.DrawLine(at, at + fwd * 1.5f, 3f);
            UnityEditor.Handles.Label(at + Vector3.up * 1f, $"Entrance {link.entranceIndex}\nboat exit");
        }
    }
#endif
}
