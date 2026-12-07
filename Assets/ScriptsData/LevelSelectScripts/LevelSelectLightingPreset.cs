using UnityEngine;

/// <summary>
/// A saved copy of the scene's <see cref="LevelSelectLight"/> — where it stands and every number
/// the Level Select Lighting window sets on it, the Distant Fade Planes included. Not the bakes:
/// those are made from the light in the scene and saved with the scene.
///
/// The scene's light is still what the world is lit by. The window's Load puts a preset's values
/// on it; Save writes the light's values back. Kept in the river presets folder with the others.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select Lighting Preset")]
public class LevelSelectLightingPreset : ScriptableObject
{
    [Tooltip("Where the light stands, in world space.")]
    public Vector3 position = new Vector3(362.3f, 259.8f, -3.2f);

    [Range(0f, 10f)] public float strength = 2.02f;

    [Header("Boat Light")]
    [Min(0f)] public float boatLightRadius = 1f;
    [Min(0f)] public float boatLightSoftness = 0.5f;
    [Range(0f, 4f)] public float boatLightStrength = 0.3f;
    [Range(0f, 4f)] public float boatLightFacing = 0.3f;
    [Min(0f)] public float boatSoftLightRadius = 3f;
    [Range(0f, 4f)] public float boatSoftLightStrength = 0f;
    public Color boatLightColour = Color.white;
    [Range(0f, 4f)] public float boatLightWaterLines = 0f;
    [Range(0f, 1f)] public float boatLightReflectionFill = 0f;
    [Min(0f)] public float boatLightBumpStrength = 0.1f;
    public AnimationCurve boatLightBumpShape = RiverEdgeRippleSettings.DefaultBumpShape();
    // False for a preset saved before the bump moved here (2026-12-06): loading it leaves the
    // light's bump — taken off the water preset — as it is.
    [HideInInspector] public bool hasBoatLightBump;

    [Header("Shadows")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;
    [Range(0f, 8f)] public float shadowEdgeSoftness = 1f;
    public int shadowMapSize = 2048;

    // Only the bake size: how the reflections look is on the river water preset now.
    [Header("Reflections")]
    public int reflectionMapSize = 2048;

    [Header("River Glow")]
    [Range(0f, 10f)] public float glowStrength = 1f;
    [Range(0f, 1f)] public float glowKeepColour = 0f;
    [Range(0f, 1f)] public float glowFacing = 0.5f;
    [Range(0.5f, 20f)] public float glowReach = 3f;
    [Range(1f, 2f)] public float riverGlowResolution = 1f;

    [Header("Soul Path Glow")]
    [Range(1f, 2f)] public float soulGlowResolution = 1f;
    [Range(0f, 10f)] public float soulPoolGlowStrength = 1f;

    [Header("Distant Fade Planes")]
    public DistantFadeSettings distantFade = new DistantFadeSettings();

    /// <summary>Takes every saved value off <paramref name="light"/>.</summary>
    public void CopyFrom(LevelSelectLight light)
    {
        position            = light.transform.position;
        strength            = light.strength;
        boatLightRadius     = light.boatLightRadius;
        boatLightSoftness   = light.boatLightSoftness;
        boatLightStrength   = light.boatLightStrength;
        boatLightFacing     = light.boatLightFacing;
        boatSoftLightRadius   = light.boatSoftLightRadius;
        boatSoftLightStrength = light.boatSoftLightStrength;
        boatLightColour     = light.boatLightColour;
        boatLightWaterLines = light.boatLightWaterLines;
        boatLightReflectionFill = light.boatLightReflectionFill;
        boatLightBumpStrength = light.boatLightBumpStrength;
        boatLightBumpShape  = LevelSelectLight.CopyCurve(light.boatLightBumpShape);
        hasBoatLightBump    = true;
        shadowDarkness      = light.shadowDarkness;
        shadowEdgeSoftness  = light.shadowEdgeSoftness;
        shadowMapSize       = light.shadowMapSize;
        reflectionMapSize      = light.reflectionMapSize;
        glowStrength        = light.glowStrength;
        glowKeepColour      = light.glowKeepColour;
        glowFacing          = light.glowFacing;
        glowReach           = light.glowReach;
        riverGlowResolution = light.riverGlowResolution;
        soulGlowResolution  = light.soulGlowResolution;
        soulPoolGlowStrength = light.soulPoolGlowStrength;
        (distantFade ??= new DistantFadeSettings()).CopyFrom(light.distantFade);
    }

    /// <summary>Takes every saved value off another preset — the Lighting window's working copy.</summary>
    public void CopyFrom(LevelSelectLightingPreset from)
    {
        position            = from.position;
        strength            = from.strength;
        boatLightRadius     = from.boatLightRadius;
        boatLightSoftness   = from.boatLightSoftness;
        boatLightStrength   = from.boatLightStrength;
        boatLightFacing     = from.boatLightFacing;
        boatSoftLightRadius   = from.boatSoftLightRadius;
        boatSoftLightStrength = from.boatSoftLightStrength;
        boatLightColour     = from.boatLightColour;
        boatLightWaterLines = from.boatLightWaterLines;
        boatLightReflectionFill = from.boatLightReflectionFill;
        boatLightBumpStrength = from.boatLightBumpStrength;
        boatLightBumpShape  = LevelSelectLight.CopyCurve(from.boatLightBumpShape);
        hasBoatLightBump    = from.hasBoatLightBump;
        shadowDarkness      = from.shadowDarkness;
        shadowEdgeSoftness  = from.shadowEdgeSoftness;
        shadowMapSize       = from.shadowMapSize;
        reflectionMapSize   = from.reflectionMapSize;
        glowStrength        = from.glowStrength;
        glowKeepColour      = from.glowKeepColour;
        glowFacing          = from.glowFacing;
        glowReach           = from.glowReach;
        riverGlowResolution = from.riverGlowResolution;
        soulGlowResolution  = from.soulGlowResolution;
        soulPoolGlowStrength = from.soulPoolGlowStrength;
        (distantFade ??= new DistantFadeSettings()).CopyFrom(from.distantFade);
    }

    /// <summary>Puts every saved value on <paramref name="light"/>.</summary>
    public void ApplyTo(LevelSelectLight light)
    {
        light.transform.position  = position;
        light.strength            = strength;
        light.boatLightRadius     = boatLightRadius;
        light.boatLightSoftness   = boatLightSoftness;
        light.boatLightStrength   = boatLightStrength;
        light.boatLightFacing     = boatLightFacing;
        light.boatSoftLightRadius   = boatSoftLightRadius;
        light.boatSoftLightStrength = boatSoftLightStrength;
        light.boatLightColour     = boatLightColour;
        light.boatLightWaterLines = boatLightWaterLines;
        light.boatLightReflectionFill = boatLightReflectionFill;
        if (hasBoatLightBump)
        {
            light.boatLightBumpStrength       = boatLightBumpStrength;
            light.boatLightBumpShape          = LevelSelectLight.CopyCurve(boatLightBumpShape);
            light.boatLightBumpTakenFromWater = true;
        }
        light.shadowDarkness      = shadowDarkness;
        light.shadowEdgeSoftness  = shadowEdgeSoftness;
        light.shadowMapSize       = shadowMapSize;
        light.reflectionMapSize      = reflectionMapSize;
        light.glowStrength        = glowStrength;
        light.glowKeepColour      = glowKeepColour;
        light.glowFacing          = glowFacing;
        light.glowReach           = glowReach;
        light.riverGlowResolution = riverGlowResolution;
        light.soulGlowResolution  = soulGlowResolution;
        light.soulPoolGlowStrength = soulPoolGlowStrength;
        (light.distantFade ??= new DistantFadeSettings()).CopyFrom(distantFade);
    }
}
