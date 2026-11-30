using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Events, shared by both designers: the right panel's Events fold out, where Events are made,
/// named, moved between levels and removed, and the Event drop down every "Triggers Event" /
/// "Needs Event" / talk branch picks from.
///
/// The Events themselves live in one <see cref="EventLibrary"/> asset (made the first time it is
/// wanted), so the External and Internal Environment Designers share one list. Things store an
/// Event's id, not its name, so renaming one here unhooks nothing. Which Events the player has
/// triggered is runtime progress (<see cref="EventProgress"/>), not designer data.
///
/// Each Event is kept under a level (<see cref="EventLibrary.GameEvent.levelId"/> = that level
/// data asset's GUID) — one fold out per level in the Events list, and a sub-menu per level in the
/// drop down. That is only sorting: any level can trigger or wait on any Event.
/// </summary>
public abstract partial class DesignerCore
{
    private const string NoEventLabel = "None";
    private const string NoLevelLabel = "No Level";

    /// <summary>Where the Events made before levels sorted them were put (user, 2026-11-29).</summary>
    private const string OldEventsLevelPath = "Assets/ScriptsData/DataScripts/LevelSelectWorldData/LevelSelectWorld2Data.asset";

    private static EventLibrary s_eventLibrary;
    private bool _foldEvents = true;

    // Which levels' fold outs are open, by level GUID, and the open level they last unfolded for.
    private readonly HashSet<string> _openEventLevels = new();
    private string _eventsUnfoldedFor;

    /// <summary>The level open in this designer, whose Events fold out starts open. None by default.</summary>
    protected virtual LevelSelectDesignerData EventsOpenLevel => null;

    /// <summary>The one Event library, loaded — or made, folder and all — the first time it is asked for.</summary>
    protected static EventLibrary Events
    {
        get
        {
            if (s_eventLibrary != null) return s_eventLibrary;

            s_eventLibrary = AssetDatabase.LoadAssetAtPath<EventLibrary>(EventLibrary.AssetPath);
            if (s_eventLibrary != null)
            {
                PutUnsortedEventsInWorld2(s_eventLibrary);
                return s_eventLibrary;
            }

            string folder = System.IO.Path.GetDirectoryName(EventLibrary.AssetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder))
            {
                string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
            }

            s_eventLibrary = ScriptableObject.CreateInstance<EventLibrary>();
            AssetDatabase.CreateAsset(s_eventLibrary, EventLibrary.AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Events] Made the Event library at {EventLibrary.AssetPath}.");
            return s_eventLibrary;
        }
    }

    /// <summary>Events made before they were kept under levels go under World2.</summary>
    private static void PutUnsortedEventsInWorld2(EventLibrary library)
    {
        string world2 = AssetDatabase.AssetPathToGUID(OldEventsLevelPath);
        if (string.IsNullOrEmpty(world2)) return;

        int moved = 0;
        foreach (var ev in library.events)
            if (ev != null && string.IsNullOrEmpty(ev.levelId)) { ev.levelId = world2; moved++; }

        if (moved == 0) return;
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssetIfDirty(library);
        Debug.Log($"[Events] Put {moved} Event(s) made before levels sorted them under LevelSelectWorld2Data.");
    }

    // ─────────────────────────────────────────────
    // LEVELS
    // ─────────────────────────────────────────────

    // Every level data asset, sorted by name like the Levels drop down; read again when the project changes.
    private static string[] s_eventLevelIds;
    private static string[] s_eventLevelNames;

    [InitializeOnLoadMethod]
    private static void ForgetEventLevelsOnProjectChange()
        => EditorApplication.projectChanged += () => { s_eventLevelIds = null; s_eventLevelNames = null; };

    private static void EnsureEventLevels()
    {
        if (s_eventLevelIds != null) return;

        var list = new List<(string id, string name)>();
        foreach (var guid in AssetDatabase.FindAssets("t:LevelSelectDesignerData"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;
            list.Add((guid, System.IO.Path.GetFileNameWithoutExtension(path)));
        }
        list.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));

        s_eventLevelIds   = list.ConvertAll(l => l.id).ToArray();
        s_eventLevelNames = list.ConvertAll(l => l.name).ToArray();
    }

    /// <summary>Index of this level in the level list, or -1 (no level, or one since deleted).</summary>
    private static int EventLevelIndex(string levelId)
        => string.IsNullOrEmpty(levelId) ? -1 : System.Array.IndexOf(s_eventLevelIds, levelId);

    // ─────────────────────────────────────────────
    // RIGHT PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// The right panel's Events fold out: a fold out per level holding its Events — name to edit,
    /// Level drop down to move it, ✕ to remove — and + New Event for that level.
    /// </summary>
    protected void DrawEventsSection()
    {
        DrawSetupSubFoldout(ref _foldEvents, "Events", () =>
        {
            var library = Events;
            EnsureEventLevels();

            // The open level's fold out opens whenever the designer moves onto that level.
            var openLevel = EventsOpenLevel;
            string openId = openLevel != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(openLevel)) : "";
            if (openId != _eventsUnfoldedFor)
            {
                _eventsUnfoldedFor = openId;
                if (!string.IsNullOrEmpty(openId)) _openEventLevels.Add(openId);
            }

            for (int l = 0; l < s_eventLevelIds.Length; l++)
                DrawEventLevel(library, s_eventLevelIds[l], s_eventLevelNames[l]);

            // Events whose level isn't there any more: shown so they can be moved or removed.
            if (library.events.Exists(e => e != null && EventLevelIndex(e.levelId) < 0))
                DrawEventLevel(library, null, NoLevelLabel);
        });
    }

    /// <summary>One level's fold out. <paramref name="levelId"/> null = the Events with no level.</summary>
    private void DrawEventLevel(EventLibrary library, string levelId, string levelName)
    {
        var events = library.events.FindAll(e => e != null &&
            (levelId == null ? EventLevelIndex(e.levelId) < 0 : e.levelId == levelId));

        string key  = levelId ?? "";
        bool   open = _openEventLevels.Contains(key);
        bool   now  = EditorGUILayout.Foldout(open, $"{levelName} ({events.Count})", true);
        if (now != open) { if (now) _openEventLevels.Add(key); else _openEventLevels.Remove(key); }
        if (!now) return;

        const float indent = 14f;

        if (events.Count == 0)
        {
            using var row = BeginPanelRow(indent);
            row.Fit(80f);
            EditorGUILayout.LabelField("No Events yet.", EditorStyles.miniLabel, GUILayout.MinWidth(40f));
        }

        foreach (var ev in events)
        {
            using var row = BeginPanelRow(indent);

            row.Fit(60f);
            EditorGUI.BeginChangeCheck();
            string renamed = EditorGUILayout.TextField(ev.eventName, GUILayout.MinWidth(40f));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(library, "Rename Event");
                ev.eventName = renamed;
                EditorUtility.SetDirty(library);
            }

            // Level drop down: moves the Event to another level's fold out.
            const float levelW = 90f;
            row.Fit(levelW);
            int current = EventLevelIndex(ev.levelId);
            var labels  = new GUIContent[s_eventLevelNames.Length + (current < 0 ? 1 : 0)];
            for (int i = 0; i < s_eventLevelNames.Length; i++) labels[i] = new GUIContent(s_eventLevelNames[i]);
            if (current < 0) { labels[^1] = new GUIContent(NoLevelLabel); current = labels.Length - 1; }

            var popupRect = GUILayoutUtility.GetRect(new GUIContent(labels[current]), EditorStyles.popup, GUILayout.Width(levelW));
            GUI.Label(popupRect, new GUIContent("", "The level this Event is kept under. Any level can still " +
                                                    "trigger or wait on it."));
            int picked = EditorGUI.Popup(popupRect, current, labels);
            if (picked != current && picked < s_eventLevelIds.Length)
            {
                Undo.RecordObject(library, "Move Event to Level");
                ev.levelId = s_eventLevelIds[picked];
                _openEventLevels.Add(ev.levelId);
                EditorUtility.SetDirty(library);
                AssetDatabase.SaveAssetIfDirty(library);
            }

            string id = ev.id;
            if (RemoveButton($"Remove the Event '{ev.eventName}'. Anything still set to it shows it as missing.", row))
                QueueRemoval(() => RemoveEvent(id));
        }

        if (levelId == null) return;

        EditorGUILayout.Space(2);
        using (var row = BeginPanelRow(indent))
        {
            if (row.Button(new GUIContent("+ New Event", $"Adds an Event to {levelName}. Interacts, puzzles and " +
                    "stop off points can then trigger it, and other things — in any level — can wait on it."),
                    EditorStyles.miniButton))
                AddEvent(levelId);
        }
        EditorGUILayout.Space(2);
    }

    private static void AddEvent(string levelId)
    {
        var library = Events;
        Undo.RecordObject(library, "New Event");
        library.events.Add(new EventLibrary.GameEvent
        {
            id        = System.Guid.NewGuid().ToString("N"),
            eventName = UniqueEventName("New Event"),
            levelId   = levelId,
        });
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssetIfDirty(library);
    }

    private static void RemoveEvent(string id)
    {
        var library = Events;
        int index   = library.events.FindIndex(e => e != null && e.id == id);
        if (index < 0) return;

        Undo.RecordObject(library, "Remove Event");
        library.events.RemoveAt(index);
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssetIfDirty(library);
    }

    private static string UniqueEventName(string baseName)
    {
        var library = Events;
        string name = baseName;
        for (int n = 2; library.events.Exists(e => e != null && e.eventName == name); n++)
            name = $"{baseName} {n}";
        return name;
    }

    // ─────────────────────────────────────────────
    // PICKER
    // ─────────────────────────────────────────────

    /// <summary>
    /// The Event drop down: None, then every Event in a sub-menu per level (levels in the Levels
    /// drop down's order). Hands back the picked Event's id ("" = None). An id the library no
    /// longer has is kept and shown as missing rather than quietly dropped.
    /// </summary>
    protected static string DrawEventPicker(GUIContent label, string eventId)
    {
        EnsureEventLevels();

        // Every Event, sorted by level (no level last), keeping the list's order inside a level.
        var events = new List<EventLibrary.GameEvent>();
        for (int l = 0; l <= s_eventLevelIds.Length; l++)
            foreach (var e in Events.events)
            {
                if (e == null) continue;
                int at = EventLevelIndex(e.levelId);
                if (l < s_eventLevelIds.Length ? at == l : at < 0) events.Add(e);
            }

        bool missing = !string.IsNullOrEmpty(eventId) && Events.Find(eventId) == null;

        var labels = new GUIContent[events.Count + (missing ? 2 : 1)];
        labels[0] = new GUIContent(NoEventLabel);
        for (int i = 0; i < events.Count; i++)
        {
            int    at    = EventLevelIndex(events[i].levelId);
            string level = at >= 0 ? s_eventLevelNames[at] : NoLevelLabel;
            string name  = !string.IsNullOrWhiteSpace(events[i].eventName) ? events[i].eventName : "(unnamed)";
            labels[i + 1] = new GUIContent($"{level}/{name}");
        }
        if (missing) labels[^1] = new GUIContent("(missing Event)");

        int current = missing ? labels.Length - 1
                    : string.IsNullOrEmpty(eventId) ? 0
                    : events.FindIndex(e => e.id == eventId) + 1;

        int picked = EditorGUILayout.Popup(label, current, labels);

        if (picked == 0) return "";
        if (missing && picked == labels.Length - 1) return eventId;
        return events[picked - 1]?.id ?? "";
    }

    /// <summary>The Triggers Event drop down, with its usual label.</summary>
    protected static string DrawTriggersEvent(string eventId, string what)
        => DrawEventPicker(new GUIContent("Triggers Event", $"The Event {what} triggers. Made in the " +
                                                            "right panel's Events list. None = no Event."), eventId);
}

#endif
