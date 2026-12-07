using UnityEngine;

/// <summary>
/// One porthole's light rays: a round, open-ended beam the size of the hole, starting at the middle
/// of the hole and leading away from the Level Select Light — the line from the light through the
/// hole, carried on. Built by the designers under a river run or a wall wherever a porthole has its
/// Porthole Light Rays tick; this object stands at the middle of the hole.
///
/// Every frame it turns to face away from the light (so moving the light swings the beam), and
/// takes its length, Brightness, Gradient Ramp and Opacity from its
/// <see cref="PortholeLightRayPreset"/> — the Preset Editor's copy while Apply Live is on. Hidden
/// with no preset or no Level Select Light. Left out of the shadow bake.
///
/// The mesh is one unit tube shared by every ray, made here rather than saved: radius 1 round
/// local z, from z = 0 to 1, its uv.y running 0 at the hole to 1 at the tip. Radius and length
/// are this object's scale.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class PortholeLightRay : MonoBehaviour
{
    [Tooltip("Which porthole this is — what the designer finds it by to hand it a new preset.")]
    public string key;

    [Tooltip("How the beam looks. Set by the designer from the porthole's Light Rays Preset.")]
    public PortholeLightRayPreset preset;

    [Tooltip("The hole's radius as it was built — the beam's own.")]
    [Min(0f)] public float radius = 1f;

    // Round the tube — the same count as a lollipop's stem, kept low.
    const int Sides = 24;

    static Mesh s_tube;

    static readonly int RampId       = Shader.PropertyToID("_RayRamp");
    static readonly int BrightnessId = Shader.PropertyToID("_RayBrightness");
    static readonly int OpacityId    = Shader.PropertyToID("_RayOpacity");

    MeshRenderer          _renderer;
    MaterialPropertyBlock _block;
    Texture2D             _ramp;
    int                   _rampHash;

    void OnEnable()
    {
        GetComponent<MeshFilter>().sharedMesh = UnitTube;
        _renderer = GetComponent<MeshRenderer>();
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows    = false;
        Show();
    }

    void OnDestroy()
    {
        if (_ramp == null) return;
        if (Application.isPlaying) Destroy(_ramp);
        else                       DestroyImmediate(_ramp);
    }

    void LateUpdate() => Show();

    // Turns, sizes and shades the beam from the light and the preset as they are now.
    void Show()
    {
        if (_renderer == null) return;

        var shown = PortholeLightRayPreset.Showing(preset);
        var light = LevelSelectLight.Current;
        Vector3 dir = light != null ? transform.position - light.transform.position : Vector3.zero;

        bool on = shown != null && light != null && radius > 0f && shown.length > 0f &&
                  dir.sqrMagnitude > 1e-10f;
        if (_renderer.enabled != on) _renderer.enabled = on;
        if (!on) return;

        // Round, so which way it is rolled never shows; any up that isn't along the beam will do.
        dir.Normalize();
        Vector3 up  = Mathf.Abs(dir.y) > 0.99f ? Vector3.forward : Vector3.up;
        var     rot = Quaternion.LookRotation(dir, up);
        if (Quaternion.Angle(transform.rotation, rot) > 0.001f) transform.rotation = rot;

        Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        var scale = new Vector3(radius / NonZero(parent.x), radius / NonZero(parent.y),
                                shown.length / NonZero(parent.z));
        if ((transform.localScale - scale).sqrMagnitude > 1e-12f) transform.localScale = scale;

        _block ??= new MaterialPropertyBlock();
        _renderer.GetPropertyBlock(_block);
        _block.SetTexture(RampId, Ramp(shown.gradientRamp));
        _block.SetFloat(BrightnessId, shown.brightness);
        _block.SetFloat(OpacityId, shown.opacity);
        _renderer.SetPropertyBlock(_block);
    }

    static float NonZero(float v) => Mathf.Abs(v) < 1e-6f ? 1f : v;

    // The Gradient Ramp as a strip the shader looks up along the beam — filled again only when the
    // gradient has changed.
    Texture2D Ramp(Gradient gradient)
    {
        gradient ??= PortholeLightRayPreset.Fade();

        int hash = (int)gradient.mode;
        foreach (var k in gradient.colorKeys) hash = hash * 31 + k.color.GetHashCode() * 17 + k.time.GetHashCode();
        foreach (var k in gradient.alphaKeys) hash = hash * 31 + k.alpha.GetHashCode() * 13 + k.time.GetHashCode();

        if (_ramp != null && hash == _rampHash) return _ramp;

        const int width = 64;
        if (_ramp == null)
            _ramp = new Texture2D(width, 1, TextureFormat.RGBA32, false, false)
            {
                name       = "PortholeLightRayRamp",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };

        var pixels = new Color32[width];
        for (int i = 0; i < width; i++) pixels[i] = gradient.Evaluate(i / (width - 1f));
        _ramp.SetPixels32(pixels);
        _ramp.Apply(false);
        _rampHash = hash;
        return _ramp;
    }

    /// <summary>Radius 1 round local z, from z = 0 (the hole) to z = 1 (the tip), open at both ends.</summary>
    static Mesh UnitTube
    {
        get
        {
            if (s_tube != null) return s_tube;

            var verts = new Vector3[(Sides + 1) * 2];
            var uvs   = new Vector2[verts.Length];
            var norms = new Vector3[verts.Length];
            for (int i = 0; i <= Sides; i++)
            {
                float   a = i * Mathf.PI * 2f / Sides;
                Vector3 r = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int e = 0; e < 2; e++)
                {
                    int v = i * 2 + e;
                    verts[v] = r + Vector3.forward * e;
                    norms[v] = r;
                    uvs[v]   = new Vector2(i / (float)Sides, e);
                }
            }

            var tris = new int[Sides * 6];
            for (int i = 0; i < Sides; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3, t = i * 6;
                tris[t]     = a; tris[t + 1] = c; tris[t + 2] = b;
                tris[t + 3] = b; tris[t + 4] = c; tris[t + 5] = d;
            }

            s_tube = new Mesh { name = "PortholeLightRayTube", hideFlags = HideFlags.HideAndDontSave };
            s_tube.vertices  = verts;
            s_tube.normals   = norms;
            s_tube.uv        = uvs;
            s_tube.triangles = tris;
            s_tube.RecalculateBounds();
            return s_tube;
        }
    }
}
