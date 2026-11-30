using UnityEngine;

/// <summary>
/// Press E at a locked door to unlock it. With a <see cref="needsEvent"/> it is offered only
/// once that Event has been triggered; without one, straight away. The door lets the boat in from
/// then on, and the point's Triggers Event fires — anything waiting on the door waits on that.
///
/// With a <see cref="cinematic"/> set (the door lock's Cinematic on unlock in the Level Select
/// Designer), the same press also plays that camera sequence. A Play Once preset that has already
/// played is skipped and the door is just unlocked.
///
/// Stood up beside a <see cref="LevelSelectInteractPoint"/> at the door's entry trigger by the
/// door's own <see cref="LevelSelectArenaController"/> as the map starts, from the door's lock in
/// the Level Select Designer — nothing to add by hand.
/// </summary>
public class LevelSelectDoorUnlockInteract : LevelSelectInteractAction
{
    [Tooltip("The door's lock id (LevelSelectEnter.LockId): its level's scene and the door.")]
    public string lockId;

    [Tooltip("The camera sequence played as the door is unlocked. Written from the door lock's Cinematic on unlock.")]
    public CameraSequencePreset cinematic;

    [Tooltip("The Event (EventLibrary id) that has to have been triggered before the door can be " +
             "unlocked. Empty = straight away. Written from the door lock's Needs Event.")]
    public string needsEvent = "";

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

    public override bool IsAvailable =>
        LevelSelectDoorLocks.IsLocked(lockId) &&
        (string.IsNullOrEmpty(needsEvent) || EventProgress.IsTriggered(needsEvent));

    // The soul juice drawing on and the fish swimming off are there to be watched.
    public override bool PausesTime => false;

    public override bool Begin()
    {
        _playing = false;
        if (!IsAvailable) return false;

        SoulJourneyData.UnlockDoor(lockId);
        Debug.Log($"[DoorLock] Door '{lockId}' unlocked at '{name}'.", this);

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
