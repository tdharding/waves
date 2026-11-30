using System.Collections.Generic;

/// <summary>
/// The level select arena doors ticked Locked in the Level Select Designer (an arena's Entrances
/// box), for the scene that is up. A locked door lets nothing in: sailing into its entry trigger
/// does nothing until the player unlocks it, and then it stays unlocked (SoulJourneyData).
///
/// Filled in by <see cref="TravellingSoulFishController"/> as the map loads — it holds the
/// designer asset — so nothing here needs wiring in the scene.
/// </summary>
public static class LevelSelectDoorLocks
{
    private static readonly HashSet<string> Locked = new HashSet<string>();

    private static string Key(string levelID, int entranceIndex) => $"{levelID}#{entranceIndex}";

    /// <summary>Forgets every lock — the map is loading its own afresh.</summary>
    public static void Clear() => Locked.Clear();

    /// <summary>Door <paramref name="entranceIndex"/> of level <paramref name="levelID"/> is ticked Locked.</summary>
    public static void Register(string levelID, int entranceIndex)
    {
        if (!string.IsNullOrEmpty(levelID)) Locked.Add(Key(levelID, entranceIndex));
    }

    /// <summary>Whether the door is ticked Locked and the player has not unlocked it yet.</summary>
    public static bool IsLocked(string levelID, int entranceIndex)
        => !string.IsNullOrEmpty(levelID) && Locked.Contains(Key(levelID, entranceIndex)) &&
           !SoulJourneyData.IsDoorUnlocked(levelID, entranceIndex);
}
