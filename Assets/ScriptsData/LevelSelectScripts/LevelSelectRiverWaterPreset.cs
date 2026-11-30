using UnityEngine;

/// <summary>
/// How the WATER of one world's level select rivers looks — the lines drawn on the surface, along
/// a river's banks and in rings out of a pool's middle.
///
/// The water and the stone it runs through are two different materials on two different pieces of
/// geometry, tuned against each other but never together, so they are two different presets: a
/// water look can be carried onto a world whose stone is already settled without dragging the
/// stone along with it. See <see cref="LevelSelectRiverStructurePreset"/> for the stone.
///
/// The numbers live on an asset rather than on a material because the shaders read them as bare
/// $Globals: there is no property block behind them and nothing on disk remembers them, so a
/// preset plus a per-frame push is what gives them somewhere to live. Authored in
/// Tools > Waves > Level Select River Tuner, held by the Level Select Designer, and pushed by
/// <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select River Water Preset")]
public class LevelSelectRiverWaterPreset : ScriptableObject
{
    [Tooltip("The lines drawn on the water — along a river's banks, and in rings out of a " +
             "pool's middle.")]
    public RiverEdgeRippleSettings edgeRipples = new RiverEdgeRippleSettings();

    [Tooltip("The soul zone drawn along a soul route when its souls are released — how it looks " +
             "and how fast it draws out. The fish follow behind it.")]
    public RiverSoulZoneSettings soulZone = new RiverSoulZoneSettings();

    [Tooltip("How the water darkens over deep river bed.")]
    public RiverDepthSettings depth = new RiverDepthSettings();

    [Tooltip("The trail of white lines the boat leaves behind it on the water.")]
    public BoatTrailSettings boatTrail = new BoatTrailSettings();

    [Tooltip("How the baked reflections look on the water. The maps are baked onto the scene's " +
             "Level Select Light; everything here is live.")]
    public RiverReflectionSettings reflections = new RiverReflectionSettings();

    /// <summary>
    /// The reflections lived on the scene's light before they moved here. The first time this
    /// preset meets a light, it takes the light's numbers so the water looks the same as before —
    /// once only.
    /// </summary>
    public void TakeReflectionsFromLightOnce(LevelSelectLight light)
    {
        if (light == null) return;
        reflections ??= new RiverReflectionSettings();
        if (reflections.takenFromLight) return;

        reflections.TakeFromLight(light);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
        Debug.Log($"[LevelSelectRiverWaterPreset] '{name}' took its Reflections from the light " +
                  $"'{light.name}' (Strength {reflections.strength}, Fade Distance {reflections.fadeDistance}).", this);
    }
}
