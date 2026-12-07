using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put on every lollipop the Level Designer builds, ticked or not, so ticking Power
/// Warp Effect can find it by <see cref="key"/> without a rebuild. Carries where its orb(s) sit
/// and what to mask: the tower is drawn into the warp's mask so it never bends itself.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class PowerWarpSource : MonoBehaviour
{
    [Tooltip("The name the tower is built under — what PowerWarp.SetOn finds it by.")]
    public string key;

    [Tooltip("What this tower is called.")]
    public string label;

    [Tooltip("Power Warp Effect, as ticked in the designer.")]
    public bool ticked;

    [Tooltip("How this tower's warp bends the screen — the Power Warp Preset under its tick in the " +
             "designer. None = no warp.")]
    public PowerWarpPreset preset;

    [Tooltip("The centre of each orb, in this object's own space. An outpost or structure with a " +
             "tower on each column has one per tower.")]
    public List<Vector3> orbCentres = new List<Vector3>();

    [Tooltip("The tower alone, for a tower built into a bigger mesh (an outpost or structure), so " +
             "only the tower is masked. Empty = mask this object's own renderers.")]
    public Mesh maskMesh;

    [Tooltip("A starting radius for a Power Warp Preset made new from this tower: down to the stem.")]
    public float suggestedRadius = 0.3f;

    static readonly List<PowerWarpSource> s_all = new List<PowerWarpSource>();

    /// <summary>Every enabled source in the open scenes.</summary>
    public static IReadOnlyList<PowerWarpSource> All => s_all;

    readonly List<Renderer> _renderers = new List<Renderer>();

    // One instanced light point per orb, at its centre (the preset's Light Point Radius).
    readonly List<OrbLight> _lights = new List<OrbLight>();

    void OnEnable()
    {
        if (!s_all.Contains(this)) s_all.Add(this);
        MatchLightsToOrbs();
    }

    void OnDisable()
    {
        s_all.Remove(this);
        foreach (var l in _lights) InstancedLightManager.Unregister(l);
        _lights.Clear();
    }

    // The builder fills orbCentres after the component is added, so the light count is matched
    // each frame (cheap: nothing happens unless the count changed).
    void Update() => MatchLightsToOrbs();

    void MatchLightsToOrbs()
    {
        int orbs = orbCentres != null ? orbCentres.Count : 0;
        while (_lights.Count > orbs)
        {
            InstancedLightManager.Unregister(_lights[_lights.Count - 1]);
            _lights.RemoveAt(_lights.Count - 1);
        }
        while (_lights.Count < orbs)
        {
            var l = new OrbLight(this, _lights.Count);
            _lights.Add(l);
            InstancedLightManager.Register(l);
        }
    }

    /// <summary>The light point at one of this tower's orbs.</summary>
    sealed class OrbLight : IInstancedLight
    {
        readonly PowerWarpSource _source;
        readonly int _index;

        public OrbLight(PowerWarpSource source, int index) { _source = source; _index = index; }

        PowerWarpPreset Preset => _source != null ? PowerWarpPreset.Showing(_source.preset) : null;

        public Vector3 InstLightPosition =>
            _source != null && _index < _source.orbCentres.Count
                ? _source.transform.TransformPoint(_source.orbCentres[_index])
                : Vector3.zero;

        // Grown with the tower like the warp's own Radius, and with the warp's fade.
        public float InstLightRadius
        {
            get
            {
                var p = Preset;
                if (p == null) return 0f;
                return p.lightPointRadius * Mathf.Abs(_source.transform.lossyScale.y) * PowerWarp.Grown(_source);
            }
        }

        public float InstLightBrightness => 1f;

        public bool InstLightActive
        {
            get
            {
                if (_source == null || !_source.isActiveAndEnabled || !_source.ticked) return false;
                if (_index >= _source.orbCentres.Count) return false;
                var p = Preset;
                return p != null && p.lightPointRadius > 0f && InstLightRadius > 0.0001f;
            }
        }
    }

    /// <summary>This tower's own renderers, for the mask when it has no mask mesh.</summary>
    public List<Renderer> Renderers
    {
        get
        {
            _renderers.Clear();
            GetComponentsInChildren(false, _renderers);
            return _renderers;
        }
    }
}
