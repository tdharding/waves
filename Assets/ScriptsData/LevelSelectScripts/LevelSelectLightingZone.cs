using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A Lighting Zone on the map (Level Designer: Add ▾ > Lighting Zones) — while the boat is in it,
/// the Level Select Light's Strength and Shadow Darkness give way to the zone's own.
///
/// Inside the Fade Radius the zone's values hold in full. Between the Fade Radius and the Outer
/// Radius they blend back towards the light's own as the boat moves out, and past the Outer Radius
/// the zone does nothing. Measured flat across the map (X and Z), from this object.
///
/// Built by the designer under LIGHTINGZONES; its numbers are written there from the designer's data.
/// Play mode only — in the editor the light shows its own values, as tuned in the Lighting window.
/// A zone's preset can also lay its own gradients over the materials, and replace the Distant Fade
/// Planes' Gradient Maps (the zone the boat is deepest in).
/// </summary>
[DisallowMultipleComponent]
public class LevelSelectLightingZone : MonoBehaviour
{
    [Tooltip("Inside this distance from the zone's centre the zone's values hold in full.")]
    [Min(0f)] public float fadeRadius = 3f;

    [Tooltip("The zone's edge. Between the Fade Radius and here the zone's values blend back into the " +
             "light's own; past it the zone does nothing.")]
    [Min(0f)] public float outerRadius = 5f;

    [Tooltip("The zone's effects. Set, its Light Strength and Shadow Darkness are used (read every frame, " +
             "so the Preset Editor's Apply Live shows as the game runs); empty, the two below.")]
    public LightingZonePreset preset;

    [Tooltip("The Level Select Light's Strength while the boat is inside the Fade Radius (with no preset).")]
    [Range(0f, 10f)] public float lightStrength = 2.02f;

    [Tooltip("The Level Select Light's Shadow Darkness while the boat is inside the Fade Radius (with no preset).")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;

    private static readonly List<LevelSelectLightingZone> Zones = new List<LevelSelectLightingZone>();

    private static LevelSelectBoatControl _boat;
    private static float                  _nextBoatLook;

    // Statics outlive play with domain reload off: the boat from the last run is let go of.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _boat         = null;
        _nextBoatLook = 0f;
    }

    private void OnEnable()  { if (!Zones.Contains(this)) Zones.Add(this); }
    private void OnDisable() => Zones.Remove(this);

    /// <summary>
    /// How much of this zone the boat is in: 1 inside the Fade Radius, falling to 0 at the Outer Radius.
    /// </summary>
    public float AmountAt(Vector3 boat)
    {
        Vector3 c = transform.position;
        float   d = new Vector2(boat.x - c.x, boat.z - c.z).magnitude;

        float outer = Mathf.Max(0f, outerRadius);
        float fade  = Mathf.Min(Mathf.Max(0f, fadeRadius), outer);

        if (d <= fade)  return 1f;
        if (d >= outer) return 0f;
        return 1f - (d - fade) / (outer - fade);
    }

    /// <summary>
    /// The light's Strength and Shadow Darkness with every zone the boat is in laid over them, each
    /// by how far into it the boat is — and the boat light's Reflection Fill by every zone with a
    /// preset (a zone without one has no Reflection Fill of its own). Overlapping zones are laid on in
    /// the order they were built. Leaves all three as they are outside play, or with no boat on the map.
    /// </summary>
    public static void Blend(ref float strength, ref float shadowDarkness, ref float reflectionFill)
    {
        LightingZonePreset gradients = null;   // the preset whose gradients show: the zone the boat is deepest in
        float              deepest   = 0f;
        try
        {
            if (!Application.isPlaying || Zones.Count == 0) return;

            var boat = FindBoat();
            if (boat == null || boat.BoatTransform == null) return;

            Vector3 at = boat.BoatTransform.position;
            foreach (var zone in Zones)
            {
                if (zone == null) continue;
                float amount = zone.AmountAt(at);
                if (amount <= 0f) continue;
                var   effects   = LightingZonePreset.Showing(zone.preset);
                if (effects != null && amount > deepest) { deepest = amount; gradients = effects; }
                float zoneLight = effects != null ? effects.lightStrength  : zone.lightStrength;
                float zoneDark  = effects != null ? effects.shadowDarkness : zone.shadowDarkness;
                strength       = Mathf.Lerp(strength,       zoneLight, amount);
                shadowDarkness = Mathf.Lerp(shadowDarkness, zoneDark,  amount);
                if (effects != null) reflectionFill = Mathf.Lerp(reflectionFill, effects.reflectionFill, amount);
            }
        }
        finally
        {
            PushGradients(gradients, deepest);
            PushFadeMaps(gradients, deepest);
        }
    }

    // ── The zone's Distant Fade Plane maps, replacing the light's own (DistantFadeSettings) ──

    // Handed over before LevelSelectLight.Push pushes the fade, so the maps it bakes this frame
    // already carry the zone the boat is deepest in.
    private static void PushFadeMaps(LightingZonePreset preset, float amount)
    {
        if (preset == null) { DistantFadeSettings.ClearZoneMaps(); return; }
        DistantFadeSettings.SetZoneMaps(preset.fadePlane1Gradient, preset.fadePlane1Opacity * amount,
                                        preset.fadePlane2Gradient, preset.fadePlane2Opacity * amount);
    }

    // ── The zone's Light and Dark Gradients, laid over the main materials (LevelSelectShadow.hlsl) ──

    private const int GradientWidth = 64;   // as the materials' own gradient sheets
    private static readonly int GradientsId      = Shader.PropertyToID("_LightingZoneGradients");
    private static readonly int GradientParamsId = Shader.PropertyToID("_LightingZoneGradientParams");
    private static Texture2D _gradients;
    private static readonly Color32[] GradientPixels = new Color32[GradientWidth * 2];

    // Rebuilt each frame a zone shows, so the Preset Editor's Apply Live copy shows as it is edited.
    private static void PushGradients(LightingZonePreset preset, float amount)
    {
        float light = preset != null ? preset.lightGradientOpacity * amount : 0f;
        float dark  = preset != null ? preset.darkGradientOpacity  * amount : 0f;
        Shader.SetGlobalVector(GradientParamsId, new Vector4(light, dark, 0f, 0f));

        if (_gradients == null)
        {
            _gradients = new Texture2D(GradientWidth, 2, TextureFormat.RGBA32, false, false)
            {
                name       = "LightingZoneGradients",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
        }

        if (light > 0f || dark > 0f)
        {
            for (int x = 0; x < GradientWidth; x++)
            {
                float t = x / (float)(GradientWidth - 1);
                Color l = preset.lightGradient != null ? preset.lightGradient.Evaluate(t) : new Color(t, t, t);
                Color d = preset.darkGradient  != null ? preset.darkGradient.Evaluate(t)  : Color.black;
                l.a = d.a = 1f;
                GradientPixels[x]                 = l;
                GradientPixels[GradientWidth + x] = d;
            }
            _gradients.SetPixels32(GradientPixels);
            _gradients.Apply(false, false);
        }

        Shader.SetGlobalTexture(GradientsId, _gradients);
    }

    // Looked for again at most once a second while there is none, rather than every frame.
    private static LevelSelectBoatControl FindBoat()
    {
        if (_boat != null) return _boat;
        if (Time.unscaledTime < _nextBoatLook) return null;
        _nextBoatLook = Time.unscaledTime + 1f;
        _boat = FindFirstObjectByType<LevelSelectBoatControl>();
        return _boat;
    }
}
