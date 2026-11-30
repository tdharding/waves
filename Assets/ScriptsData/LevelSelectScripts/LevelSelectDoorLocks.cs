using System.Collections.Generic;

/// <summary>
/// The level select doors ticked Locked in the Level Designer (an arena's Entrances box, a wall
/// entrance's Locked), for the scene that is up. A locked door lets nothing in: its Enter prompt is
/// not offered until the player unlocks it, and then it stays unlocked (SoulJourneyData).
///
/// Each door is known by its lock id (<see cref="LevelSelectEnter.LockId"/>: its level's scene and
/// the door). Filled in by each <see cref="LevelSelectArenaController"/> and
/// <see cref="LevelSelectWallEntrance"/> for its own doors as the map starts, and emptied again as
/// it goes, so nothing here needs wiring in the scene.
/// </summary>
public static class LevelSelectDoorLocks
{
    private static readonly HashSet<string> Locked = new HashSet<string>();

    /// <summary>The door is ticked Locked.</summary>
    public static void Register(string lockId)
    {
        if (!string.IsNullOrEmpty(lockId)) Locked.Add(lockId);
    }

    /// <summary>The door has gone with its scene.</summary>
    public static void Unregister(string lockId)
    {
        if (!string.IsNullOrEmpty(lockId)) Locked.Remove(lockId);
    }

    /// <summary>Whether the door is ticked Locked and the player has not unlocked it yet.</summary>
    public static bool IsLocked(string lockId)
        => !string.IsNullOrEmpty(lockId) && Locked.Contains(lockId) && !SoulJourneyData.IsDoorUnlocked(lockId);
}
