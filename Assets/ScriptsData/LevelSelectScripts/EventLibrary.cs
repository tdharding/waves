using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every Event in the game, by name. One asset shared by both designers, so an Event triggered
/// in an interior can be waited on out on the map and the other way round.
///
/// Things are linked to an Event by its <see cref="GameEvent.id"/>, never its name, so an Event
/// can be renamed in the designer's Events panel without unhooking anything. At runtime only the
/// id matters — <see cref="EventProgress"/> records which ids the player has triggered.
/// </summary>
public class EventLibrary : ScriptableObject
{
    /// <summary>Where the designers keep the one library. Made the first time it is wanted.</summary>
    public const string AssetPath = "Assets/ScriptsData/DataScripts/Events/EventLibrary.asset";

    /// <summary>One Event: the id things are linked by, and the name it is picked by.</summary>
    [Serializable]
    public class GameEvent
    {
        [Tooltip("What things are linked to this Event by. Never changes, so renaming is safe.")]
        public string id = "";

        [Tooltip("What this Event is called in the designers' dropdowns.")]
        public string eventName = "New Event";

        [Tooltip("The level this Event is kept under in the designers' Events list (the level data " +
                 "asset's GUID). Only for sorting: any level can still trigger or wait on it.")]
        public string levelId = "";
    }

    [Tooltip("Every Event. The order here is the order of the designers' dropdowns.")]
    public List<GameEvent> events = new();

    /// <summary>The Event with this id, or null.</summary>
    public GameEvent Find(string id)
        => string.IsNullOrEmpty(id) ? null : events.Find(e => e != null && e.id == id);
}
