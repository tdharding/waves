using UnityEngine;

/// <summary>
/// What the game's scripts ask the level they are in for: where its water is, where the boat is,
/// and the fishing, sonar and wave-preset systems that go with them.
///
/// A grid level answers through <see cref="LevelDataController"/>; an interior through
/// <see cref="InteriorDataController"/>. Whichever the scene has puts itself here in its Awake,
/// so the boat, the catapult, fishing and the rest work the same in both without knowing which
/// kind of level they are in.
/// </summary>
public interface ILevelScene
{
    /// <summary>The wave plane the boat floats on.</summary>
    Transform GetWaveTransform();

    /// <summary>The wave plane's material.</summary>
    Material GetWaveMaterial();

    Transform GetSonarGridParent();
    Material  GetSonarGridMaterial();

    Transform    GetBoatRoot();
    BoatMovement GetBoatMovement();

    FishingController FishingController { get; }
    bool EnableVideoPlayback { get; }

    /// <summary>How far the water reaches from the level's centre.</summary>
    float   GetArenaRadius();
    Vector3 GetArenaCentre();

    WavePreset GetActiveWavePreset();
    void       SetActiveWavePreset(WavePreset preset);

    void ShowSkipInstruction();
    void HideSkipInstruction();
}

/// <summary>The level the boat is in now — see <see cref="ILevelScene"/>.</summary>
public static class LevelScene
{
    private static ILevelScene _current;

    /// <summary>
    /// The scene's level, or null when there is none. A level whose object has been destroyed
    /// (the scene unloaded) reads as null, the way a destroyed Unity object does.
    /// </summary>
    public static ILevelScene Current
    {
        get => (_current as Object) != null ? _current : null;
        set => _current = value;
    }
}
