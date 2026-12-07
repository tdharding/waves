using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Playtesting from a node of your choosing, whatever the save says.
///
/// Under PLAYTEST (Fresh Save) sits Playtest From Playtest Position, with a small square (⊙)
/// beside it: press that, then click a node, and a second boat, in the colour set in the
/// Designer Settings (Node Dots), stands there on the map. The long button is the same fresh
/// save, with the boat on that node instead of at the level's start. Only that launch, and a
/// build never sees it.
///
/// While picking, Esc cancels quietly; a click off the map or a change of tool cancels with a
/// pop-up saying so.
/// </summary>
public partial class LevelDesigner
{
    private bool _pickingPlaytestBoat;

    private const string SkipOpeningPref = "LevelSelectDesigner_SkipOpeningCinematic";

    private static bool SkipOpeningCinematic
    {
        get => EditorPrefs.GetBool(SkipOpeningPref, false);
        set => EditorPrefs.SetBool(SkipOpeningPref, value);
    }

    /// <summary>Under PLAYTEST (Fresh Save): launch it without the scene's Play On Start cinematic.</summary>
    private void DrawSkipOpeningToggle()
    {
        bool skip = EditorGUILayout.ToggleLeft(new GUIContent("Skip Opening Cinematic",
            "PLAYTEST (Fresh Save) starts without the scene's opening camera sequence (Play On Start). " +
            "Playtest From Playtest Position always skips it."), SkipOpeningCinematic);
        if (skip != SkipOpeningCinematic) SkipOpeningCinematic = skip;
    }

    /// <summary>
    /// The secondary row under PLAYTEST (Fresh Save): the same fresh save, but the boat starts
    /// on the playtest node rather than at the level's start. The small square beside it places
    /// the playtest boat.
    /// </summary>
    private void DrawPlaytestFromPositionButton(bool canPlaytest)
    {
        bool can = canPlaytest && _data.HasPlaytestBoatNode;
        var  tip = can
            ? "Clear saved progress and enter play mode with the boat on the playtest node"
            : "Place the playtest boat first — the square button on the right";

        bool pick;
        using (var row = BeginPanelRow())
        {
            var prev = GUI.backgroundColor;
            GUI.enabled         = can;
            GUI.backgroundColor = can ? LevelSelectDesignerSettings.PlaytestBoatColour : Color.gray;
            if (row.FillButton(new GUIContent("Playtest From Playtest Position", tip), reserve: 24, height: 20))
                PlaytestFromPlaytestPosition();
            GUI.enabled         = true;

            GUI.backgroundColor = _pickingPlaytestBoat ? LevelSelectDesignerSettings.PlaytestBoatColour : prev;
            pick = row.ToggleButton(_pickingPlaytestBoat,
                new GUIContent("⊙", "Set Playtest Position: click a node to put the playtest boat there"),
                GUI.skin.button, 20, 20);
            GUI.backgroundColor = prev;
        }

        if (pick != _pickingPlaytestBoat)
        {
            _pickingBoatStart    = false;
            _pickingPlaytestBoat = pick;
        }

        if (_pickingPlaytestBoat)
            EditorGUILayout.HelpBox("Click a node — or anywhere on a lake's water — to put the playtest boat there.\n" +
                                    "Esc, another tool or a click off the map cancels.",
                                    MessageType.Info);
    }

    private void PlaytestFromPlaytestPosition()
    {
        if (_data == null || !_data.HasPlaytestBoatNode) return;

        SessionState.SetString(LevelSelectDataController.PlaytestBoatNodeKey,
            _data.playtestBoatOnLake ? LevelSelectDesignerData.PlaytestLakeMarker : _data.playtestBoatNodeId);
        // Always without the opening: the boat is somewhere else, not at the start it shows.
        PlaytestLinkedScene(freshSave: true, skipOpening: true);

        // Launch called off (not in Build Settings, scene save refused) — don't leave the start
        // waiting for whatever is played next.
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
            SessionState.EraseString(LevelSelectDataController.PlaytestBoatNodeKey);
    }

    /// <summary>
    /// Run first thing in OnGUI, before any panel can take the event: Esc cancels the pick, and so
    /// does a click anywhere off the map — with a pop-up, the click itself still going on to
    /// whatever it was on.
    /// </summary>
    private void WatchPlaytestPick()
    {
        if (!_pickingPlaytestBoat) return;
        Event e = Event.current;

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            _pickingPlaytestBoat = false;
            Repaint();
            e.Use();
            return;
        }

        // With the map undocked, every click in the designer's own window is off the map.
        bool mapHere = !MapFloating || DrawingFloatingMap;
        if (e.type == EventType.MouseDown && !(mapHere && _playtestCanvasRect.Contains(e.mousePosition)))
            CancelPlaytestPick("you clicked off the map");
    }

    // The map's real rect, from the last Repaint. _canvasRect can't be used at the top of OnGUI:
    // it holds whatever the previous event left there, and before a click that's the Layout
    // pass, where GetRect hands back a 1-pixel placeholder — every click read as off the map.
    private Rect _playtestCanvasRect;

    private void RememberPlaytestCanvasRect()
    {
        if (MapFloating && !DrawingFloatingMap) return;   // undocked: the map window keeps it
        if (Event.current.type == EventType.Repaint) _playtestCanvasRect = _canvasRect;
    }

    /// <summary>Called on a change of tool. Nothing happens when no pick is under way.</summary>
    private void CancelPlaytestPick(string why)
    {
        if (!_pickingPlaytestBoat) return;
        _pickingPlaytestBoat = false;
        Repaint();

        // Not shown mid-event: a modal opened inside OnGUI breaks the layout it is drawing.
        EditorApplication.delayCall += () =>
            EditorUtility.DisplayDialog("Set Playtest Position",
                $"Playtest position not set — {why}.\n\nPress the ⊙ beside Playtest From Playtest Position again and click a node.",
                "OK");
    }

    /// <summary>Takes the canvas click while picking. True when the event was handled.</summary>
    private bool HandlePlaytestPick(Event e)
    {
        if (!_pickingPlaytestBoat) return false;
        if (e.type != EventType.MouseDown || e.button != 0) return false;

        string nodeId = FindNodeAtCanvas(e.mousePosition);
        if (nodeId == null)
        {
            // On a lake's water: the playtest boat goes right there.
            if (TryPickLakeBoatSpot(e.mousePosition, out Vector3 spot, out Vector3 facing))
            {
                Undo.RecordObject(_data, "Set Playtest Position");
                _data.playtestBoatOnLake   = true;
                _data.playtestLakePosition = spot;
                _data.playtestLakeForward  = facing;
                _pickingPlaytestBoat       = false;
                MarkDirty();
                Debug.Log($"[LevelSelectDesigner] Playtest position set on a lake at {spot}.");
                Repaint();
            }
            e.Use();
            return true;   // missed everything — stay armed
        }

        if (!_data.TryGetNodeAhead(nodeId, out _))
        {
            Debug.LogWarning($"[LevelSelectDesigner] Node '{nodeId}' is not on a river — pick a node on one.");
            e.Use();
            return true;
        }

        Undo.RecordObject(_data, "Set Playtest Position");
        _data.playtestBoatOnLake = false;
        _data.playtestBoatNodeId = nodeId;
        _pickingPlaytestBoat     = false;
        MarkDirty();

        Debug.Log($"[LevelSelectDesigner] Playtest position set to node '{nodeId}'.");
        Repaint();
        e.Use();
        return true;
    }

    // The second boat: where Play From Playtest Position starts it.
    private void DrawPlaytestBoat()
    {
        if (Event.current.type != EventType.Repaint) return;
        string at = _data.playtestBoatOnLake ? LevelSelectDesignerData.PlaytestLakeMarker : _data.playtestBoatNodeId;
        if (!_data.TryGetBoatPoseAtNode(at, out Vector3 world, out Vector3 forward, out _)) return;

        // Label under the hull, so it still reads when the start boat stands on the same node.
        DrawBoatMarker(world, forward, LevelSelectDesignerSettings.PlaytestBoatColour, "PLAYTEST", 6f);
    }

    // ── Live Boat: where the boat is right now, in Play ─────────────────────────

    private static readonly Color LiveBoatColour = new Color(1f, 0.45f, 0.35f);
    private const double LiveBoatRepaintSeconds = 1.0 / 20.0;

    private Transform _liveBoat;
    private bool      _liveBoatRepaintQueued;
    private double    _liveBoatRepaintAt;

    /// <summary>
    /// In Play only: a third boat on the map, standing where the scene's boat is this moment and
    /// facing the way it faces. The map redraws itself about 20 times a second while it does.
    /// </summary>
    private void DrawLiveBoat()
    {
        if (!EditorApplication.isPlaying) { _liveBoat = null; return; }
        QueueLiveBoatRepaint();
        if (Event.current.type != EventType.Repaint) return;

        if (_liveBoat == null)
        {
            var control = FindAnyObjectByType<LevelSelectBoatControl>();
            _liveBoat = control != null ? control.BoatTransform : null;
            if (_liveBoat == null)
            {
                var go = FindPlayerBoat();
                if (go != null) _liveBoat = go.transform;
            }
        }
        if (_liveBoat == null) return;

        Vector3 forward = _liveBoat.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;

        // Label further down than PLAYTEST's, so the two read apart when the boat sits on that node.
        DrawBoatMarker(_liveBoat.position, forward.normalized, LiveBoatColour, "LIVE", 16f);
    }

    private void QueueLiveBoatRepaint()
    {
        if (_liveBoatRepaintQueued) return;
        _liveBoatRepaintQueued = true;
        _liveBoatRepaintAt     = EditorApplication.timeSinceStartup + LiveBoatRepaintSeconds;
        EditorApplication.update += LiveBoatRepaintTick;
    }

    private void LiveBoatRepaintTick()
    {
        if (this != null && EditorApplication.timeSinceStartup < _liveBoatRepaintAt) return;
        EditorApplication.update -= LiveBoatRepaintTick;
        _liveBoatRepaintQueued = false;
        if (this != null) Repaint();
    }
}

#endif
