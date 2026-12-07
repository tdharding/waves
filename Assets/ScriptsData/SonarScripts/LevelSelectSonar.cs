using UnityEngine;

/// <summary>
/// The level select sonar, stage one: press the Sonar Key (S) and a circle opens round the boat
/// inside which the river water goes see-through, so what is under the surface shows. Press it
/// again and the circle closes. The circle follows the boat while it is open.
///
/// The water does the drawing (RiverSonarReveal.hlsl, the River Sonar Reveal node in
/// BranchWaterShader). This only works out the circle and pushes it as shader globals, every
/// frame, so a shader reimport that wipes them is put right on the next frame.
///
/// Lives on the level select boat (LevelSelectBoat): the Level Designer's Player Boat Deploy puts
/// it there, and the circle is centred on it. Settings: <see cref="LevelSelectSonarPreset"/>, which
/// the designer's ScenePresets › Sonar Preset row puts in the Preset slot; tuned in Tools > Level
/// Design > Sonar Tuner.
/// </summary>
public class LevelSelectSonar : MonoBehaviour
{
    [Header("Preset")]
    [Tooltip("The sonar's settings — tuned in Tools > Level Design > Sonar Tuner, put here by the Level " +
             "Designer's Sonar Preset row. Empty, the sonar uses the preset's defaults.")]
    [SerializeField] private LevelSelectSonarPreset preset;

    /// <summary>The preset in this sonar's Preset slot (may be empty).</summary>
    public LevelSelectSonarPreset Preset => preset;

    /// <summary>The tuner's working copy while it is live for this preset, else the preset, else the defaults.</summary>
    private LevelSelectSonarPreset Tune => LevelSelectSonarPreset.Resolve(preset);

    /// <summary>True from the press that opens it to the press that closes it.</summary>
    public bool IsOpen => _open;

    /// <summary>How far the circle reaches right now, in world units.</summary>
    public float CurrentRadius => _amount * Tune.radius;

    private static readonly int CentreId = Shader.PropertyToID("_RiverSonarRevealCentre");
    private static readonly int RadiusId = Shader.PropertyToID("_RiverSonarRevealRadius");
    private static readonly int EdgeId   = Shader.PropertyToID("_RiverSonarRevealEdge");

    private bool  _open;
    private float _amount;          // 0 = shut, 1 = fully open

    private void Update()
    {
        if (!PauseManager.IsPaused && Tune.sonarKey != KeyCode.None && Input.GetKeyDown(Tune.sonarKey))
        {
            _open = !_open;
            // TEMP [LevelSelectSonar] debug: remove once the reveal is seen working.
            Debug.Log($"[LevelSelectSonar] {Tune.sonarKey} → {(_open ? "opening" : "closing")}; " +
                      $"on:{name} at:{transform.position} radius:{Tune.radius} " +
                      $"edge:{Tune.edgeWidth} preset:{(preset != null ? preset.name : "defaults")}");
        }

        float time = _open ? Tune.openTime : Tune.closeTime;
        _amount = time <= 0f
                ? (_open ? 1f : 0f)
                : Mathf.MoveTowards(_amount, _open ? 1f : 0f, Time.deltaTime / time);

        Push();
    }

    private void OnDisable()
    {
        _open   = false;
        _amount = 0f;
        Shader.SetGlobalFloat(RadiusId, 0f);
    }

    private void Push()
    {
        Vector3 c = transform.position;
        Shader.SetGlobalVector (CentreId,   new Vector4(c.x, c.y, c.z, 0f));
        Shader.SetGlobalFloat  (RadiusId,   CurrentRadius);
        Shader.SetGlobalFloat  (EdgeId,     Tune.edgeWidth);
        Shader.SetGlobalFloat  (MaxDepthId, Tune.maxDepth);
        Shader.SetGlobalTexture(RampId,     BakeRamp(Tune.depthGradient));
    }

    // ── The Depth Gradient, baked into a strip the water reads ──

    private static readonly int MaxDepthId = Shader.PropertyToID("_RiverSonarMaxDepth");
    private static readonly int RampId     = Shader.PropertyToID("_RiverSonarDepthRamp");
    private const int RampWidth = 256;

    private Texture2D _ramp;
    private int       _rampHash;
    private readonly Color[] _rampPixels = new Color[RampWidth];

    // Re-baked only when the gradient changes (Apply Live edits included).
    private Texture2D BakeRamp(Gradient g)
    {
        int hash = Hash(g);
        if (_ramp != null && hash == _rampHash) return _ramp;

        if (_ramp == null)
            _ramp = new Texture2D(RampWidth, 1, TextureFormat.RGBA32, false, false)
            {
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
                name       = "SonarDepthRamp"
            };

        for (int i = 0; i < RampWidth; i++)
            _rampPixels[i] = g != null ? g.Evaluate(i / (RampWidth - 1f)) : Color.clear;
        _ramp.SetPixels(_rampPixels);
        _ramp.Apply(false);
        _rampHash = hash;
        return _ramp;
    }

    private static int Hash(Gradient g)
    {
        if (g == null) return 0;
        int h = (int)g.mode;
        foreach (var k in g.colorKeys) h = h * 31 + k.color.GetHashCode() * 7 + k.time.GetHashCode();
        foreach (var k in g.alphaKeys) h = h * 31 + k.alpha.GetHashCode() * 7 + k.time.GetHashCode();
        return h;
    }

    private void OnDestroy()
    {
        if (_ramp != null) Destroy(_ramp);
    }
}
