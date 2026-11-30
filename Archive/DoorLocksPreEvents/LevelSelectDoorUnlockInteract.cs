using UnityEngine;

/// <summary>
/// Press E at a locked arena door to unlock it. Offered only once the soul juice has gone right
/// round the soul path stop off point that waits for this door; unlocking it lets the soul juice
/// and the fish circling there on, and the door lets the boat in from then on.
///
/// With a <see cref="cinematic"/> set (the door lock's Cinematic on unlock in the Level Select
/// Designer), the same press also plays that camera sequence. A Play Once preset that has already
/// played is skipped and the door is just unlocked.
///
/// Stood up beside a <see cref="LevelSelectInteractPoint"/> at the door's entry trigger by
/// <see cref="TravellingSoulFishController"/> as the map loads, from the door's lock in the Level
/// Select Designer — nothing to add by hand.
/// </summary>
public class LevelSelectDoorUnlockInteract : LevelSelectInteractAction
{
    [Tooltip("The level this door leads into.")]
    public string levelID;

    [Tooltip("Index into the level's GridData.entrances for the door.")]
    public int entranceIndex = -1;

    [Tooltip("The camera sequence played as the door is unlocked. Written from the door lock's Cinematic on unlock.")]
    public CameraSequencePreset cinematic;

    [Tooltip("The Event (EventLibrary id) that has to have been triggered before the door can be " +
             "unlocked. Empty = the old rule: once the soul juice has gone right round the stop " +
             "off point that waits for this door. Written from the door lock's Needs Event.")]
    public string needsEvent = "";

    private TravellingSoulFishController _controller;
    private bool _playing;

    private static CameraSequence s_sequence;

    private static CameraSequence Sequence
    {
        get
        {
            if (s_sequence == null) s_sequence = FindAnyObjectByType<CameraSequence>();
            return s_sequence;
        }
    }

    private TravellingSoulFishController Controller
    {
        get
        {
            if (_controller == null) _controller = FindObjectOfType<TravellingSoulFishController>();
            return _controller;
        }
    }

    public override bool IsAvailable =>
        LevelSelectDoorLocks.IsLocked(levelID, entranceIndex) &&
        (string.IsNullOrEmpty(needsEvent)
            ? Controller != null && Controller.DoorReady(levelID, entranceIndex)
            : EventProgress.IsTriggered(needsEvent));

    // The soul juice drawing on and the fish swimming off are there to be watched.
    public override bool PausesTime => false;

    public override bool Begin()
    {
        _playing = false;
        if (!IsAvailable) return false;

        SoulJourneyData.UnlockDoor(levelID, entranceIndex);
        Debug.Log($"[DoorLock] Door {entranceIndex} of '{levelID}' unlocked at '{name}'.", this);

        PlayCinematic();
        return true;
    }

    private void PlayCinematic()
    {
        if (cinematic == null) return;

        var sequence = Sequence;
        if (sequence == null)
        {
            Debug.LogWarning($"[DoorLock] '{name}' has unlock cinematic '{cinematic.name}', but there is " +
                             "no CameraSequence in the scene.", this);
            return;
        }
        if (cinematic.playOnce && GameProgressData.HasSequencePlayed(sequence.PresetKey(cinematic)))
        {
            Debug.Log($"[DoorLock] Door unlocked at '{name}' — '{cinematic.name}' has already played on " +
                      "this save, so no cinematic.");
            return;
        }

        Debug.Log($"[DoorLock] Door unlocked at '{name}' — playing '{cinematic.name}'.");
        sequence.PlayPreset(cinematic);
        _playing = sequence.IsPlaying;
    }

    // Done the moment it is pressed — or, with a cinematic, held until the sequence takes the boat;
    // the sequence hands everything back itself.
    public override bool Step(bool advancePressed) => _playing && Sequence != null && Sequence.IsPlaying;

    public override void End() => _playing = false;
}
