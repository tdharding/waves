using UnityEngine;

/// <summary>
/// A way into a level standing at a wall's node, as an arena door is: built by the Level
/// Designer's Generate beside the door's <see cref="LevelSelectEnter"/> (Enter point and trigger
/// sphere) from the wall node's Entrance rows. Holds where the boat comes back out when the player
/// leaves the level by this door, and stands the door's lock up as the map loads — read from the
/// world's designer data on the scene's <see cref="LevelSelectDataController"/>, so a lock change
/// needs no rebuild.
/// </summary>
public class LevelSelectWallEntrance : MonoBehaviour
{
    [Tooltip("The wall this door stands in, by its id in the designer data. Written by Generate.")]
    public string wallId;

    [Tooltip("The wall node this door stands at, by its id. Written by Generate.")]
    public string nodeId;

    [Tooltip("Where the boat comes out when the player leaves the level by this door: out from the " +
             "wall's face by its Boat Spawn Distance, on the water. Written by the Level Designer.")]
    public Vector3 boatExitPosition;

    [Tooltip("Which way the boat faces when it comes out — straight out from the wall. Zero means " +
             "not written yet.")]
    public Vector3 boatExitForward;

    public bool HasBoatExit => boatExitForward.sqrMagnitude > 1e-6f;

    private LevelSelectEnter _door;
    private string _registeredLock;   // the lock id registered, handed back when it goes

    private LevelSelectEnter Door => _door != null ? _door : _door = GetComponent<LevelSelectEnter>();

    // ─────────────────────────────────────────────
    // LOCK
    // ─────────────────────────────────────────────

    private void Start()
    {
        var door = Door;
        if (door == null || string.IsNullOrEmpty(door.LockId)) return;

        var scene = FindAnyObjectByType<LevelSelectDataController>();
        var data  = scene != null ? scene.DesignerData : null;
        var wall  = data?.walls?.Find(w => w != null && w.wallId == wallId);
        var node  = wall?.nodes?.Find(n => n != null && n.nodeId == nodeId);
        var doorLock = node != null && node.hasEntrance ? node.doorLock : null;
        if (doorLock == null || !doorLock.locked) return;

        _registeredLock = door.LockId;
        LevelSelectDoorLocks.Register(_registeredLock);
        LevelSelectArenaController.StandUpUnlockPoint(doorLock, door, this);
    }

    private void OnDestroy()
    {
        if (string.IsNullOrEmpty(_registeredLock)) return;
        LevelSelectDoorLocks.Unregister(_registeredLock);
        _registeredLock = null;
    }

    // ─────────────────────────────────────────────
    // BOAT EXIT
    // ─────────────────────────────────────────────

    /// <summary>
    /// The boat exit of the wall door leading into entrance <paramref name="entranceIndex"/> of the
    /// level <paramref name="levelID"/>, from every wall door in the open scene. False when none has it.
    /// </summary>
    public static bool TryFindBoatExit(string levelID, int entranceIndex,
                                       out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (string.IsNullOrEmpty(levelID)) return false;

        foreach (var entrance in FindObjectsByType<LevelSelectWallEntrance>(FindObjectsSortMode.None))
        {
            var door = entrance.Door;
            if (door == null || door.gridData == null || door.gridData.levelID != levelID) continue;
            if (door.entranceIndex != entranceIndex || !entrance.HasBoatExit) continue;

            Vector3 forward = entrance.boatExitForward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) continue;

            position = entrance.boatExitPosition;
            rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            return true;
        }
        return false;
    }

#if UNITY_EDITOR
    // Where the boat comes out, and which way it faces.
    private void OnDrawGizmosSelected()
    {
        if (!HasBoatExit) return;
        Color col = new Color(1f, 0.93f, 0.6f);
        Gizmos.color = col;
        Gizmos.DrawSphere(boatExitPosition, 0.3f);
        UnityEditor.Handles.color = col;
        UnityEditor.Handles.DrawLine(boatExitPosition, boatExitPosition + boatExitForward.normalized * 1.5f, 3f);
        UnityEditor.Handles.Label(boatExitPosition + Vector3.up, "Wall door\nboat exit");
    }
#endif
}
