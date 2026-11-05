using UnityEngine;

/// <summary>
/// Put on a generated soul juice tank by the Level Select Designer — nothing to set by hand.
/// Tells the runtime which pool the tank stands in, and — for a tank with a bowl — where the
/// water is and how far across it is wet, so <see cref="TravellingSoulFishController"/> can draw
/// the souls waiting in it swimming inside the bowl. Regenerating the tower rewrites it. Since
/// 2026-10-26 the tank is a lollipop with no bowl: <see cref="water"/> is left empty, and the
/// release goes straight to filling the pool. Since 2026-11-01 it pours first: the soul juice
/// runs down out of the tap (<see cref="flow"/>), and the pool fills out from under the spout.
///
/// It also lowers the water when the souls are released: <see cref="SetDrop"/> moves it down the
/// basin, and the wet radius narrows with the basin's curve. Sizes are in the tower's own units.
/// </summary>
public class SoulJuiceTankBowl : MonoBehaviour
{
    [Tooltip("The designer node of the pool this tower stands in — what a soul route names as its origin.")]
    public string poolNodeId;

    [Tooltip("The water in the bowl. Its position is the middle of the water surface.")]
    public Transform water;

    [Tooltip("Radius of the water's edge in the bowl, in world units — where the basin comes up " +
             "through the surface.")]
    public float waterRadius;

    [Tooltip("Radius of the basin at the rim — the inside edge of the rim.")]
    public float innerRadius;

    [Tooltip("Depth of the basin at its middle, below the rim.")]
    public float basinDepth;

    [Tooltip("How far below the rim the water sits when full.")]
    public float waterDrop;

    [Tooltip("How far below the rim the water is once drained — the hole's edge, or the basin's floor.")]
    public float emptyDrop;

    [Tooltip("The soul juice pouring from the tap, at the tap's mouth. Hidden until the tank is released. " +
             "Empty on a tank generated before the flow was added — it fills round its base as before.")]
    public Transform flow;

    [Tooltip("Radius of the flow — the tap's open mouth — in the tower's own units.")]
    public float flowRadius;

    [Tooltip("How far the flow falls from the tap's mouth to the pool's water, in the tower's own units.")]
    public float flowLength;

    [Tooltip("How the tap pours — its waterfall and splash. The tank's Tap Waterfall and Tap Splash, " +
             "from its Soul Juice Tank preset.")]
    public SoulJuiceTap tap = new SoulJuiceTap();

    [Tooltip("The Soul Juice Tank preset the tank was built from, if any — so the Preset Editor's " +
             "Waterfall Preview finds the tanks using it.")]
    public SoulJuiceTankPreset preset;

    // The Preset Editor's unsaved copy while its Waterfall Preview runs. Never saved.
    private SoulJuiceTap _previewTap;
    private static readonly SoulJuiceTap DefaultTap = new SoulJuiceTap();

    /// <summary>How the tap pours now: the Waterfall Preview's copy while it runs, else the tank's own.</summary>
    public SoulJuiceTap Tap => _previewTap ?? tap ?? DefaultTap;

    /// <summary>Pours with <paramref name="preview"/> in place of the tank's own — null puts it back.</summary>
    public void PreviewTap(SoulJuiceTap preview) => _previewTap = preview;

    // How far the flow has poured down so far, tower units. Starts unpoured.
    private float _poured;

    /// <summary>Whether this tank pours its soul juice from a tap.</summary>
    public bool HasFlow => flow != null;

    /// <summary>Whether the flow has reached the water.</summary>
    public bool Poured => !HasFlow || _poured >= flowLength - 0.00001f;

    /// <summary>The middle of the tap's mouth, in world space — the top of the flow.</summary>
    public Vector3 SpoutWorld => HasFlow ? flow.position : transform.position;

    /// <summary>The flow's radius at the spout, in world space.</summary>
    public float WorldFlowRadius => flowRadius * _flowWidth * Scale;

    /// <summary>
    /// The flow's radius at its bottom end — as far as it has poured down — in world space. It
    /// widens (or narrows) evenly from the spout, reaching Radius at Bottom at the water.
    /// </summary>
    public float WorldFlowTipRadius => WorldFlowRadius * TipFactor;

    // The tap's Width and Radius at Bottom. Not saved — taken from the tap every frame.
    private float _flowWidth  = 1f;
    private float _flowBottom = 1f;

    // The bottom end's radius as a multiple of the spout's: Radius at Bottom once it reaches the water.
    private float TipFactor
        => Mathf.Lerp(1f, _flowBottom, flowLength > 0f ? Mathf.Clamp01(_poured / flowLength) : 1f);

    // The generated straight flow, and the tapered copy drawn in its place while Radius at Bottom
    // isn't 1 — never saved, so the scene keeps the generated one.
    private Mesh      _straightMesh;
    private Mesh      _taperedMesh;
    private Vector3[] _straightVerts;
    private Vector3[] _taperedVerts;
    private float     _taperedFactor = -1f;

    /// <summary>Takes the tap's Width and Radius at Bottom.</summary>
    public void ShapeFlow()
    {
        var   t      = Tap;
        float width  = Mathf.Max(t.width, 0f);
        float bottom = Mathf.Max(t.bottomRadius, 0f);
        if (Mathf.Approximately(width, _flowWidth) && Mathf.Approximately(bottom, _flowBottom)) return;
        _flowWidth  = width;
        _flowBottom = bottom;
        if (_poured > 0f) SetPoured(_poured);
    }

    /// <summary>
    /// Back as the designer generated it: hidden, unpoured, straight, at its full length — where
    /// the Waterfall Preview leaves it, so nothing it did is saved into the scene.
    /// </summary>
    public void ResetFlow()
    {
        _poured     = 0f;
        _flowWidth  = 1f;
        _flowBottom = 1f;
        _previewTap = null;
        if (flow == null) return;

        var filter = flow.GetComponent<MeshFilter>();
        if (filter != null && _straightMesh != null && filter.sharedMesh == _taperedMesh)
            filter.sharedMesh = _straightMesh;
        DropTaper();

        flow.localScale = new Vector3(1f, Mathf.Max(flowLength, 0.0001f), 1f);
        flow.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        // DEBUG: a tank going mid-game — a rebuild swapping it out loses its waterfall.
        if (Application.isPlaying && gameObject.scene.isLoaded)
            Debug.Log($"[TankBowl DEBUG] Tank on '{poolNodeId}' destroyed during play (frame {Time.frameCount}).");
        DropTaper();
    }

    /// <summary>How far down the flow has poured, in world space.</summary>
    public float WorldPoured => _poured * Scale;

    /// <summary>
    /// Pours the flow <paramref name="worldStep"/> world units further down, until it reaches the
    /// water. Shown from the first step.
    /// </summary>
    public void Pour(float worldStep) => SetPoured(_poured + worldStep / Mathf.Max(Scale, 0.0001f));

    /// <summary>Straight to the water — a tank already released when the map loads.</summary>
    public void PourAll() => SetPoured(flowLength);

    private void SetPoured(float poured)
    {
        if (flow == null) return;
        _poured = Mathf.Clamp(poured, 0f, Mathf.Max(0f, flowLength));
        flow.localScale = new Vector3(_flowWidth, Mathf.Max(_poured, 0.0001f), _flowWidth);
        flow.gameObject.SetActive(_poured > 0f);
        TaperFlow();
    }

    // The flow widening from the spout to its bottom end: the generated column's bottom ring
    // (y = -1, before the y scale) pushed out by TipFactor, on a copy so the generated mesh is
    // never touched.
    private void TaperFlow()
    {
        var filter = flow.GetComponent<MeshFilter>();
        if (filter == null) return;

        // The generated mesh — first time here, or a rebuild put a new one on.
        Mesh current = filter.sharedMesh;
        if (current != null && current != _taperedMesh && current != _straightMesh)
        {
            DropTaper();
            _straightMesh = current;
        }
        if (_straightMesh == null) return;

        float factor = TipFactor;
        if (Mathf.Approximately(factor, 1f))
        {
            filter.sharedMesh = _straightMesh;
            return;
        }

        if (_taperedMesh == null)
        {
            _taperedMesh           = Instantiate(_straightMesh);
            _taperedMesh.name      = _straightMesh.name + "_Tapered";
            _taperedMesh.hideFlags = HideFlags.DontSave;
            _straightVerts         = _straightMesh.vertices;
            _taperedVerts          = new Vector3[_straightVerts.Length];
            _taperedFactor         = -1f;
        }
        filter.sharedMesh = _taperedMesh;

        if (Mathf.Approximately(factor, _taperedFactor)) return;
        _taperedFactor = factor;
        for (int i = 0; i < _straightVerts.Length; i++)
        {
            Vector3 v = _straightVerts[i];
            if (v.y < -0.5f) { v.x *= factor; v.z *= factor; }
            _taperedVerts[i] = v;
        }
        _taperedMesh.vertices = _taperedVerts;
        _taperedMesh.RecalculateBounds();
    }

    private void DropTaper()
    {
        if (_taperedMesh != null)
        {
            if (Application.isPlaying) Destroy(_taperedMesh);
            else                       DestroyImmediate(_taperedMesh);
        }
        _taperedMesh   = null;
        _straightMesh  = null;
        _straightVerts = null;
        _taperedVerts  = null;
        _taperedFactor = -1f;
    }

    // How far below the rim the water is now. Starts full.
    private float _drop = -1f;
    private float _restY;
    private Vector3 _restScale;
    private bool  _restTaken;

    /// <summary>How far below the rim the water is now, tower units.</summary>
    public float Drop => _drop < 0f ? waterDrop : _drop;

    /// <summary>Whether the water has gone — drained down to the hole or the basin's floor.</summary>
    // A tower generated before the drain was added has no empty depth, and empties at the first lowering.
    // A tank with no water to drain (the lollipop tank, 2026-10-26) counts as drained from the start.
    public bool Drained => water == null || (emptyDrop > waterDrop ? Drop >= emptyDrop - 0.00001f : _drop >= 0f);

    /// <summary>The middle of the water surface, in world space.</summary>
    public Vector3 WaterCentre => water != null ? water.position : transform.position;

    /// <summary>The wet radius now, in world space, allowing for any scale above the tower.</summary>
    public float WorldWaterRadius
    {
        get
        {
            if (Drained) return 0f;

            // A tower generated before the drain was added has no basin numbers: it stays full.
            if (basinDepth <= 0f || innerRadius <= 0f) return waterRadius * Scale;

            float sunk = Mathf.Clamp01(Drop / basinDepth);
            return innerRadius * Mathf.Sqrt(Mathf.Max(0f, 1f - sunk * sunk)) * Scale;
        }
    }

    private float Scale => Mathf.Abs(transform.lossyScale.x);

    /// <summary>
    /// Lowers the water by <paramref name="worldStep"/> world units, down to empty. The water
    /// is hidden once drained, so nothing lies across the hole.
    /// </summary>
    public void Lower(float worldStep) => SetDrop(Drop + worldStep / Mathf.Max(Scale, 0.0001f));

    /// <summary>Puts the water <paramref name="drop"/> below the rim, tower units.</summary>
    public void SetDrop(float drop)
    {
        if (water == null) return;

        if (!_restTaken)
        {
            _restY     = water.localPosition.y;
            _restScale = water.localScale;
            _restTaken = true;
        }

        _drop = Mathf.Clamp(drop, waterDrop, Mathf.Max(waterDrop, emptyDrop));

        Vector3 p = water.localPosition;
        p.y = _restY - (_drop - waterDrop);
        water.localPosition = p;

        // The basin narrows as it deepens, so the water shrinks with it — its edge stays where the
        // basin comes up through it.
        float k = WetFraction(_drop);
        water.localScale = new Vector3(_restScale.x * k, _restScale.y, _restScale.z * k);

        water.gameObject.SetActive(!Drained);
    }

    // Wet radius at a drop, as a fraction of the full water's.
    private float WetFraction(float drop)
    {
        if (basinDepth <= 0f) return 1f;
        float full = Mathf.Sqrt(Mathf.Max(0f, 1f - Sq(Mathf.Clamp01(waterDrop / basinDepth))));
        float now  = Mathf.Sqrt(Mathf.Max(0f, 1f - Sq(Mathf.Clamp01(drop / basinDepth))));
        return full > 0.0001f ? now / full : 1f;
    }

    private static float Sq(float x) => x * x;

    /// <summary>Straight to empty — a tower already released when the map loads.</summary>
    public void Empty() => SetDrop(emptyDrop);
}
