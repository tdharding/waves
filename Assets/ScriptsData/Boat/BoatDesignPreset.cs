using UnityEngine;

/// <summary>
/// The boat's design — every size its procedural parts are built from, and how finely. Picked in
/// the Level Designer under Setup (Boat Design Preset), edited in the Preset
/// Editor with the boat shown on its own. Every <see cref="BoatDesignModel"/> wearing it is built
/// from it.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Boat Design Preset")]
public class BoatDesignPreset : ScriptableObject
{
    /// <summary>Where Boat Design Presets are kept — the preset row's dropdown lists this folder.</summary>
    public const string AssetFolder = "Assets/ScriptsData/DataScripts/BoatDesignPresets";

    public BoatDesign design = new BoatDesign();

    /// <summary>The design as a fresh copy — nothing is shared with it.</summary>
    public BoatDesign Build() => (design ?? new BoatDesign()).Clone();
}
