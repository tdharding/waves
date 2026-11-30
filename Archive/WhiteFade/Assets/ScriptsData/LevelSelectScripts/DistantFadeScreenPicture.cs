using UnityEngine;

/// <summary>
/// What both Distant Fade Planes fade to — a picture pinned to the screen: a ramp read from the
/// bottom of the screen to the top, its colour what the fade goes to and its alpha how strongly it
/// goes there. Shared by the two planes; each adds its own grain to it (see
/// <see cref="DistantFadePlane"/>). The ground moves through it as the camera pans. The rising
/// gradient adds it too.
///
/// Part of the world's <see cref="LevelSelectDistantFadePreset"/>, beside the planes, and tuned in
/// the same Distant Fade Planes foldout. It is the world's alone: a camera's fog override moves
/// Plane 2's Radius, never the picture.
///
/// A bare $Global read by DistantFadePlane.hlsl — the ramp as a small texture — pushed every frame
/// by <see cref="LevelSelectDesignerData.ApplyAesthetics"/>. Anything else wearing the node gets
/// an all white ramp from the moment it loads.
/// </summary>
[System.Serializable]
public class DistantFadeScreenPicture
{
    [Tooltip("The picture, read from the bottom of the screen (left) to the top (right). Colour " +
             "is what the fade goes to at that height; alpha how strongly it goes there. All " +
             "white is a plain white fade.")]
    public Gradient ramp = White();

    /// <summary>The default ramp: all white, all the way up — a plain white fade.</summary>
    public static Gradient White()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>What a world with no Distant Fade preset gets: plain white.</summary>
    private static readonly DistantFadeScreenPicture None = new DistantFadeScreenPicture();

    private static readonly int RampId = Shader.PropertyToID("_DistantFadeRamp");

    /// <summary>How many steps up the ramp texture.</summary>
    private const int RampWidth = 256;

    // The ramp as the shader reads it, rebuilt only when the gradient changes. Made here rather
    // than saved: it is nothing but what the gradient already says.
    private static Texture2D _rampTexture;
    private static int       _rampHash;

    /// <summary>This world's picture, or plain white without a preset.</summary>
    public static void Push(DistantFadeScreenPicture picture)
    {
        (picture ?? None).Apply();
    }

    // The node is also worn outside the level select, where nothing calls ApplyAesthetics — give
    // it the plain white ramp from the start, so it reads a picture rather than an unset texture.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    private static void PushDefault() => None.Apply();

    private void Apply()
    {
        Shader.SetGlobalTexture(RampId, RampTexture());
    }

    /// <summary>
    /// The ramp, bottom of the screen at the left. sRGB like the colours picked in it, clamped so
    /// neither end wraps round into the other.
    /// </summary>
    private Texture2D RampTexture()
    {
        var g = ramp ?? White();

        int hash = 17 * 31 + (int)g.mode;
        foreach (var key in g.colorKeys)
            hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();
        foreach (var key in g.alphaKeys)
            hash = hash * 31 + key.alpha.GetHashCode() * 7 + key.time.GetHashCode();

        if (_rampTexture != null && hash == _rampHash) return _rampTexture;

        if (_rampTexture == null)
        {
            _rampTexture = new Texture2D(RampWidth, 1, TextureFormat.RGBA32, false, false)
            {
                name       = "DistantFadeRamp",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
        }

        var pixels = new Color32[RampWidth];
        for (int x = 0; x < RampWidth; x++)
            pixels[x] = g.Evaluate(x / (float)(RampWidth - 1));

        _rampTexture.SetPixels32(pixels);
        _rampTexture.Apply(false, false);
        _rampHash = hash;
        return _rampTexture;
    }
}
