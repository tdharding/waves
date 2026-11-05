using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

/// <summary>
/// The splash where each soul juice tank's tap waterfall meets the water: the splash used round
/// the rocks, spawned once the waterfall has poured all the way down and fired again every
/// Interval — the tap never stops pouring. Interval, size and height are each tank's own Tap
/// Splash (<see cref="SoulJuiceTap"/>, on its Soul Juice Tank preset). Driven by
/// <see cref="TravellingSoulFishController"/> in play, and by the Preset Editor's Waterfall
/// Preview out of it.
/// </summary>
public class SoulJuiceTapSplashes
{
    // The rock splash's burst event — the same one WaveCrestSplashVFX sends at each wave crest.
    private const string SplashEvent = "OnWaveCrest";

    // The splash graph's exposed floats: Set Lifetime Random's two ends, the Voronoi Cell Density
    // remap's new range, and the shader's max radius.
    private static readonly string[] ExposedNames =
        { "Lifetime Min", "Lifetime Max", "Cell Density Start", "Cell Density End", "Max Radius" };
    private static readonly int[]   ExposedIds    = System.Array.ConvertAll(ExposedNames, Shader.PropertyToID);
    private static readonly float[] ExposedValues = new float[ExposedNames.Length];

    private class Splash
    {
        public GameObject   prefab;
        public GameObject   root;
        public VisualEffect vfx;
        public Vector3      restScale; // the prefab's own scale, before the tap's Size
        public float        contactY;  // the prefab's waterline marker height, so that sits on the water
        public float        wait;      // seconds to the next splash
    }

    private readonly Dictionary<SoulJuiceTankBowl, Splash> _splashes = new Dictionary<SoulJuiceTankBowl, Splash>();
    private bool _warned;
    private bool _warnedExposed;

    /// <summary>
    /// Keeps a splash under each poured waterfall and fires it on time. <paramref name="preview"/>
    /// keeps the splashes out of the saved scene.
    /// </summary>
    public void Update(IEnumerable<SoulJuiceTankBowl> bowls, GameObject prefab, float deltaTime, bool preview)
    {
        if (prefab == null) { Clear(); return; }

        foreach (var bowl in bowls)
        {
            if (bowl == null || !bowl.HasFlow || !bowl.Poured || bowl.WorldPoured <= 0f) continue;

            if (!_splashes.TryGetValue(bowl, out var splash) || splash.root == null || splash.prefab != prefab)
            {
                if (splash != null) Kill(splash.root);
                splash = Spawn(bowl, prefab, preview);
                if (splash == null) return;
                _splashes[bowl] = splash;
            }

            var tap = bowl.Tap;
            var t   = splash.root.transform;
            t.localScale = splash.restScale * Mathf.Max(tap.splashSize, 0f);

            Vector3 top = bowl.SpoutWorld;
            t.position = new Vector3(top.x,
                                     top.y - bowl.WorldPoured - splash.contactY * t.localScale.y + tap.splashHeight,
                                     top.z);

            SetExposed(splash.vfx, tap, prefab);

            splash.wait -= deltaTime;
            if (splash.wait <= 0f)
            {
                splash.vfx.SendEvent(SplashEvent);
                splash.wait = Mathf.Max(tap.splashInterval, 0.02f);
            }
        }
    }

    // Every frame, so an edit shows on the next burst (Max Radius at once).
    private void SetExposed(VisualEffect vfx, SoulJuiceTap tap, GameObject prefab)
    {
        ExposedValues[0] = Mathf.Max(tap.splashLifetimeMin, 0f);
        ExposedValues[1] = Mathf.Max(tap.splashLifetimeMax, 0f);
        ExposedValues[2] = tap.splashCellDensityStart;
        ExposedValues[3] = tap.splashCellDensityEnd;
        ExposedValues[4] = Mathf.Max(tap.splashMaxRadius, 0f);

        List<string> missing = null;
        for (int i = 0; i < ExposedIds.Length; i++)
        {
            if (vfx.HasFloat(ExposedIds[i])) vfx.SetFloat(ExposedIds[i], ExposedValues[i]);
            else if (!_warnedExposed) (missing ??= new List<string>()).Add($"\"{ExposedNames[i]}\"");
        }

        if (missing != null)
        {
            Debug.LogWarning("[TapSplash] The Tap Splash prefab's VFX Graph doesn't expose floats named " +
                             string.Join(", ", missing) + " — those tap splash settings do nothing.", prefab);
            _warnedExposed = true;
        }
    }

    /// <summary>Takes every splash away.</summary>
    public void Clear()
    {
        foreach (var splash in _splashes.Values)
            if (splash != null) Kill(splash.root);
        _splashes.Clear();
    }

    private Splash Spawn(SoulJuiceTankBowl bowl, GameObject prefab, bool preview)
    {
        // Upright in the world, as it ends up round the rocks, and left out of the tank so the
        // tank's scale doesn't shrink it.
        var root = Object.Instantiate(prefab, bowl.SpoutWorld, Quaternion.identity);
        root.name = $"TapSplash_{bowl.poolNodeId}";
        if (preview) root.hideFlags = HideFlags.DontSave;

        var vfx = root.GetComponentInChildren<VisualEffect>();
        if (vfx == null)
        {
            if (!_warned)
                Debug.LogWarning("[TapSplash] The Tap Splash prefab has no Visual Effect — no tap splash.", prefab);
            _warned = true;
            Kill(root);
            return null;
        }

        // The tap sets when it splashes and where — the rocks' wave-crest trigger would move it
        // onto the sea's waves and fire it on their crests.
        foreach (var crest in root.GetComponentsInChildren<WaveCrestSplashVFX>())
            crest.enabled = false;

        var align = root.GetComponentInChildren<PrefabBaselineAlignment>();
        return new Splash
        {
            prefab    = prefab,
            root      = root,
            vfx       = vfx,
            restScale = prefab.transform.localScale,
            contactY  = align != null ? align.transform.localPosition.y : 0f,
            wait      = 0f,
        };
    }

    private static void Kill(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Object.Destroy(go);
        else                       Object.DestroyImmediate(go);
    }
}
