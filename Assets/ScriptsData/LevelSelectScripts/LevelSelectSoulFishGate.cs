using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A gate: a white grid filling an opening, there until a gate puzzle on a screen is solved, and
/// then fading away. It fills a Soul Fish Area pool's doorways (under the pool's rim wall), or an
/// archway's opening across a river (under the run, the archway ticked Gate).
///
/// Every gate signs itself in here as it wakes, so a puzzle can open the one it names by its id,
/// or the one nearest it, without being wired to it — see <see cref="LevelSelectGatePuzzleInteract"/>.
/// While shut it can stop the boat (<see cref="blocksBoat"/>: a collider, off once open) and the
/// souls (<see cref="blocksSouls"/>: a pool's fish stay in; across a river the soul juice and its
/// fish wait at it — <see cref="TravellingSoulFishController"/>).
/// Opening is saved (<see cref="SoulJourneyData.OpenGate"/>): a gate opened before is gone when the
/// map loads.
///
/// Its look comes from the pool's <see cref="DoorwayPreset"/> — the Doorway Tuner's while that is
/// live on it — through a property block; with none, the material's own.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Renderer))]
public class LevelSelectSoulFishGate : MonoBehaviour
{
    private static readonly List<LevelSelectSoulFishGate> Live = new();

    [Tooltip("This gate's id: the pool node it closes, or 'archway:<node>@<river>' for an archway's. " +
             "Written by the designer.")]
    public string poolNodeId;

    [Tooltip("Stops the boat until opened — a collider, taken away once open. Written by the designer.")]
    public bool blocksBoat;

    [Tooltip("Stops the souls until opened: a pool's fish stay in, and across a river the soul juice " +
             "and its fish wait at it. Written by the designer.")]
    public bool blocksSouls = true;

    [Tooltip("Standing across a river in an archway, rather than in a pool's doorways. Written by the designer.")]
    public bool acrossRiver;

    [Tooltip("Across a river: the middle of the gate at the rim top, in this object's space. Written by the designer.")]
    public Vector3 crossCentre;

    [Tooltip("Across a river: the way down the river through the gate, in this object's space. Written by the designer.")]
    public Vector3 crossAlong = Vector3.forward;

    [Tooltip("Across a river: half the gate's width across, in this object's space. Written by the designer.")]
    public float crossHalfWidth;

    [Tooltip("The pool's doorway preset, whose Gate settings this wears. None: the material's own " +
             "look. Written by the designer.")]
    public DoorwayPreset preset;

    [Tooltip("How long the gate takes to fade away once opened, in seconds.")]
    [Min(0f)] public float fadeTime = 1f;

    [Tooltip("The pool's Gate Camera, which a puzzle with Cinematic on cuts to while this fades. " +
             "Written by the designer.")]
    public LevelSelectScreenCamera gateCamera;

    private Transform _focus;

    /// <summary>Every gate awake in the scene.</summary>
    public static IReadOnlyList<LevelSelectSoulFishGate> All => Live;

    /// <summary>Whether it still holds the souls back: it blocks them and has never been opened.</summary>
    public bool HoldsSouls => blocksSouls && !_opening && !SoulJourneyData.IsGateOpen(poolNodeId);

    /// <summary>Across a river: the middle of the gate at the rim top, in world space.</summary>
    public Vector3 CrossCentreWorld => transform.TransformPoint(crossCentre);

    /// <summary>Across a river: the way down the river through the gate, flat, in world space.</summary>
    public Vector3 CrossAlongWorld
    {
        get
        {
            Vector3 along = transform.TransformDirection(crossAlong);
            along.y = 0f;
            return along.sqrMagnitude > 1e-10f ? along.normalized : Vector3.forward;
        }
    }

    /// <summary>Across a river: half the gate's width across, in world units.</summary>
    public float CrossHalfWidthWorld => crossHalfWidth * Mathf.Abs(transform.lossyScale.x);

    /// <summary>The gate with this id (a pool's node, or an archway's gate id), or none.</summary>
    public static LevelSelectSoulFishGate Find(string nodeId)
    {
        foreach (var gate in Live)
            if (gate != null && gate.poolNodeId == nodeId) return gate;
        return null;
    }

    /// <summary>The middle of what it fills, as a point the camera's depth of field can focus on.</summary>
    public Transform FocusPoint
    {
        get
        {
            if (_focus == null)
            {
                _focus = new GameObject("Focus").transform;
                _focus.SetParent(transform, false);
            }
            _focus.position = Centre;
            return _focus;
        }
    }

    private static readonly int FadeId      = Shader.PropertyToID("_Fade");
    private static readonly int LineColorId = Shader.PropertyToID("_LineColor");
    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int CellSizeId  = Shader.PropertyToID("_CellSize");
    private static readonly int LineWidthId = Shader.PropertyToID("_LineWidth");

    private Renderer              _renderer;
    private MaterialPropertyBlock _block;
    private float                 _shown = 1f;   // 1 there, 0 gone
    private bool                  _opening;

    // What the property block was last written for, so it is only written again when that moves.
    private int           _appliedVersion = -1;
    private DoorwayPreset _appliedPreset;

    /// <summary>Whether it has been opened, fading or gone.</summary>
    public bool IsOpen => _opening;

    /// <summary>The gate standing nearest a point, or none.</summary>
    public static LevelSelectSoulFishGate Nearest(Vector3 worldPosition)
    {
        LevelSelectSoulFishGate best = null;
        float bestDistance = float.MaxValue;
        foreach (var gate in Live)
        {
            if (gate == null) continue;
            float distance = (gate.Centre - worldPosition).sqrMagnitude;
            if (distance >= bestDistance) continue;
            best         = gate;
            bestDistance = distance;
        }
        return best;
    }

    // The middle of what it fills — the pool's centre would be the same for every gate of it.
    private Vector3 Centre => _renderer != null ? _renderer.bounds.center : transform.position;

    private void Awake() => _renderer = GetComponent<Renderer>();

    private void OnEnable()  => Live.Add(this);
    private void OnDisable() => Live.Remove(this);

    // Opened on an earlier visit: gone from the start.
    private void Start()
    {
        if (!Application.isPlaying || !SoulJourneyData.IsGateOpen(poolNodeId)) return;
        if (_renderer == null) _renderer = GetComponent<Renderer>();
        _opening = true;
        Gone();
    }

    /// <summary>Starts it fading away, and saves it as opened. Opening it again does nothing.</summary>
    public void Open()
    {
        if (_opening) return;
        _opening = true;
        if (Application.isPlaying) SoulJourneyData.OpenGate(poolNodeId);
        if (fadeTime <= 0f) Gone();
    }

    // Unscaled: the map's clock may still be stopped by the screen that opened it.
    private void Update()
    {
        if (_renderer == null) _renderer = GetComponent<Renderer>();
        if (_appliedVersion != DoorwayPreset.Version || _appliedPreset != preset) ApplyBlock();

        if (!_opening || _shown <= 0f) return;

        _shown = Mathf.MoveTowards(_shown, 0f, Time.unscaledDeltaTime / Mathf.Max(fadeTime, 1e-4f));
        ApplyBlock();

        if (_shown <= 0f) Gone();
    }

    // The preset's look, when it has one, and how far it has faded — written afresh each time, so
    // a preset taken away leaves the material's own look.
    private void ApplyBlock()
    {
        _appliedVersion = DoorwayPreset.Version;
        _appliedPreset  = preset;
        if (_renderer == null) return;

        _block ??= new MaterialPropertyBlock();
        _block.Clear();
        if (preset != null)
        {
            var look = DoorwayPreset.Resolve(preset);
            _block.SetColor(LineColorId, new Color(look.lineBrightness, look.lineBrightness, look.lineBrightness, look.lineOpacity));
            _block.SetColor(FillColorId, new Color(look.fillBrightness, look.fillBrightness, look.fillBrightness, look.fillOpacity));
            _block.SetFloat(CellSizeId,  look.cellSize);
            _block.SetFloat(LineWidthId, look.lineWidth);
        }
        _block.SetFloat(FadeId, _shown);
        _renderer.SetPropertyBlock(_block);
    }

    private void Gone()
    {
        _shown = 0f;
        _renderer.enabled = false;
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
    }
}
