using UnityEngine;

/// <summary>
/// Which Events the player has triggered. Once triggered an Event stays triggered, saved with the
/// rest of the player's progress (<see cref="SaveData.triggeredEvents"/>), the way an opened gate
/// or an unlocked door is.
///
/// Things that trigger an Event call <see cref="Trigger"/>: an interact point with Triggers Event
/// set (when its interaction finishes), and a soul path Stop Off Point (when the soul juice has
/// gone right round it). Things that wait on one ask <see cref="IsTriggered"/>.
/// </summary>
public static class EventProgress
{
    /// <summary>Whether the Event <paramref name="eventId"/> has been triggered. An empty id —
    /// "no Event" — is never triggered.</summary>
    public static bool IsTriggered(string eventId)
    {
        if (string.IsNullOrEmpty(eventId)) return false;
        return SaveManager.Load().triggeredEvents.Contains(eventId);
    }

    /// <summary>Records the Event <paramref name="eventId"/> as triggered, for good. An empty id
    /// does nothing, and an Event already triggered is left as it is.</summary>
    public static void Trigger(string eventId, string by)
    {
        if (string.IsNullOrEmpty(eventId)) return;

        var data = SaveManager.Load();
        if (data.triggeredEvents.Contains(eventId)) return;

        data.triggeredEvents.Add(eventId);
        SaveManager.Write();
        Debug.Log($"[Events] Event '{eventId}' triggered by {by}.");
    }
}
