using UnityEngine;

/// <summary>
/// The procedural boat's own material: its own stone — a copy of a NomKabar stone type, started
/// from the one the boat wore (its Boat Stone Type) — and the light its soul fish casts on it.
/// Tuned in Tools > Tuners > Boat Material Tuner, and given to a boat through the Boat Design
/// preset's Boat Material Preset row.
///
/// The stone is pushed into the stone arrays' last slot (<see cref="RiverRunShadingSettings.BoatStoneSlot"/>),
/// which a boat wearing a preset bakes its faces as. The soul light is baked into the boat's
/// corners when it is built (how far each is from the soul's head, how squarely it faces it) and
/// drawn by LevelSelectBoatShader from the Soul Light numbers here, written per part
/// (<see cref="ApplyTo"/>).
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Boat Material Preset", fileName = "BoatMaterialPreset")]
public class BoatMaterialPreset : ScriptableObject
{
    public const string AssetFolder = "Assets/ScriptsData/DataScripts/BoatMaterialPresets";

    [Tooltip("The boat's stone — every part but the soul fish. Its decal and normal map groups are the " +
             "world's (the NomKabar Structure Material Tuner's).")]
    public StoneType stone = new StoneType();

    // (No [Header] — the Boat Material Tuner draws its own section headings.)
    [Tooltip("How far the soul fish's light reaches across the boat, in metres in the world, from the " +
             "middle of its head. Full at the head, fading to nothing here.")]
    [Min(0f)] public float soulLightRadius = 0.5f;

    [Tooltip("How bright the soul fish's light is on the boat. 0 = none.")]
    [Min(0f)] public float soulLightStrength = 1f;

    [Tooltip("The colour of the soul fish's light on the boat.")]
    public Color soulLightColour = Color.white;

    public void CopySettingsFrom(BoatMaterialPreset other)
    {
        if (other == null) return;

        stone ??= new StoneType();
        stone.CopyFrom(other.stone ?? new StoneType());
        soulLightRadius   = other.soulLightRadius;
        soulLightStrength = other.soulLightStrength;
        soulLightColour   = other.soulLightColour;
    }

    /// <summary>
    /// Starts the stone off as the stone type <paramref name="design"/> wears in <paramref name="shading"/> —
    /// the boat's Boat Stone Type in the world's NomKabar structure preset. Nothing happens without
    /// that preset.
    /// </summary>
    public void TakeStoneFrom(BoatDesign design, RiverRunShadingSettings shading)
    {
        if (shading == null) return;
        shading.EnsureStoneTypes();

        int index = design != null ? (int)design.boatStoneType - 1 : (int)StoneFaceKind.D - 1;
        if (index < 0 || index >= shading.stoneTypes.Count) index = 0;

        stone ??= new StoneType();
        stone.CopyFrom(shading.stoneTypes[index]);
    }

    // ── On the boat ──

    static readonly int SoulId            = Shader.PropertyToID("_LevelSelectBoatSoul");
    static readonly int SoulLightId       = Shader.PropertyToID("_LevelSelectBoatSoulLight");
    static readonly int SoulLightColourId = Shader.PropertyToID("_LevelSelectBoatSoulLightColour");

    /// <summary>
    /// Writes the soul light into <paramref name="block"/>, for a part wearing LevelSelectBoatShader.
    /// <paramref name="soul"/> is the middle of the soul fish's head in the part's own space, w 1 when
    /// the boat has a soul fish on top and 0 when not.
    /// </summary>
    public void ApplyTo(MaterialPropertyBlock block, Vector4 soul)
    {
        block.SetVector(SoulId, soul);
        block.SetVector(SoulLightId, new Vector4(soulLightRadius, soulLightStrength, 0f, 0f));
        block.SetColor(SoulLightColourId, soulLightColour);
    }

    // ── TEMP — the Gizmo Manager's Boat Light view ──
    // 0 off, 1 the baked shadow (green lit, red shadowed), 2 the stone before the shadow, 3 the light
    // alone. Pushed every frame by BoatDesignModel. Remove once the boat's missing scene lighting is found.
    public static int DebugView;
    static readonly int DebugViewId = Shader.PropertyToID("_LevelSelectBoatDebugView");
    public static void PushDebugView() => Shader.SetGlobalFloat(DebugViewId, DebugView);

    // ── Live (the Boat Material Tuner's working copy) ──

    static BoatMaterialPreset _liveFor, _liveValues;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(BoatMaterialPreset preset, BoatMaterialPreset values)
    {
        _liveFor    = preset;
        _liveValues = values;
    }

    public static void EndLive()
    {
        _liveFor    = null;
        _liveValues = null;
    }

    /// <summary>
    /// The values a boat wearing <paramref name="preset"/> uses: the tuner's working copy while it is
    /// live for that preset, else the preset. Null for no preset — the boat then keeps its Boat Stone
    /// Type and has no soul light.
    /// </summary>
    public static BoatMaterialPreset Resolve(BoatMaterialPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        return preset;
    }
}
