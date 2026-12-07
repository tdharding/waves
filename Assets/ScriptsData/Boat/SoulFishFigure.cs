using UnityEngine;

/// <summary>
/// A soul fish on its own — the boat's soul fish shape (ball head, cone body, flat round tail),
/// wearing SoulFishShader and a <see cref="SoulFishPreset"/>. For putting a real soul fish inside
/// something, such as the observer.
///
/// Built round this object: the middle of the head at its origin, the body hanging down −Y to the
/// tail, the face looking along +Z. Move, turn and scale this object to seat it.
///
/// The mesh is never saved — it is rebuilt whenever this wakes, so the scene only keeps the
/// settings, the preset and the material. The preset's look is written every frame (edit mode
/// too), so the Soul Fish Material Tuner's Apply Live shows on it straight away.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SoulFishFigure : MonoBehaviour
{
    [Tooltip("Which soul this fish is. Picking one claims it, as a pool's soul slots do, so no level " +
             "or pool is handed it too; the soul it replaces is freed.")]
    public SoulData soul;

    // Names this fish on the soul it claims ("soulfishfigure:<id>"), as a pool's node id does.
    // Made by the Inspector (SoulFishFigureEditor).
    [SerializeField, HideInInspector] string figureId;

    [Tooltip("How the fish looks — made and tuned in Tools > Tuners > Soul Fish Material Tuner.")]
    public SoulFishPreset preset;

    [Tooltip("A material on SoulFishShader (BoatSoulFishMat). The preset's values go on top of it.")]
    public Material material;

    [Tooltip("The ball head's radius.")]
    [Min(0.001f)] public float headRadius = 0.56f;

    [Tooltip("How wide the body is where it meets the head.")]
    [Min(0.001f)] public float neckRadius = 0.28f;

    [Tooltip("From the flat tail end up to where the body meets the head. 0 = just the head.")]
    [Min(0f)] public float bodyLength = 2.64f;

    [Tooltip("The flat round tail end's radius.")]
    [Min(0.001f)] public float tailRadius = 0.8f;

    [Tooltip("How many sides the body and tail have round.")]
    [Min(3)] public int bodySides = 12;

    [Tooltip("How many sides the head has round.")]
    [Min(3)] public int headSides = 16;

    [Tooltip("How many rings the head has from top to bottom.")]
    [Min(2)] public int headRings = 12;

    Mesh _mesh;
    MaterialPropertyBlock _block;

    void OnEnable() => Rebuild();

    void OnDisable() => DropMesh();

#if UNITY_EDITOR
    // Rebuilt once the Inspector has finished — a mesh can't be handed over from inside OnValidate.
    void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && isActiveAndEnabled) Rebuild();
        };
    }
#endif

    /// <summary>Builds the fish again from the settings.</summary>
    public void Rebuild()
    {
        var piece = new BoatDesignBuilder.Piece();
        BoatDesignBuilder.SoulFishShape(piece, headRadius, neckRadius, bodyLength, tailRadius,
                                        bodySides, headSides, headRings);

        // The head's middle to the origin.
        float down = BoatDesignBuilder.SoulFishHeadAboveTail(headRadius, neckRadius, bodyLength);
        for (int i = 0; i < piece.verts.Count; i++)
            piece.verts[i] += new Vector3(0f, -down, 0f);

        DropMesh();
        _mesh = piece.ToMesh("Soul Fish Figure");
        _mesh.hideFlags = HideFlags.DontSave;
        GetComponent<MeshFilter>().sharedMesh = _mesh;

        var renderer = GetComponent<MeshRenderer>();
        if (material != null && renderer.sharedMaterial != material) renderer.sharedMaterial = material;

        WriteLook();
    }

    void Update() => WriteLook();

    // The preset's values onto the renderer, with the head (in this object's space) for the face.
    void WriteLook()
    {
        if (!TryGetComponent<MeshRenderer>(out var renderer)) return;
        _block ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(_block);
        SoulFishPreset.Resolve(preset).ApplyTo(_block, new Vector4(0f, 0f, 0f, Mathf.Max(0.0005f, headRadius)));
        renderer.SetPropertyBlock(_block);
    }

    void DropMesh()
    {
        if (_mesh == null) return;
        if (TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == _mesh) filter.sharedMesh = null;
        if (Application.isPlaying) Destroy(_mesh);
        else                       DestroyImmediate(_mesh);
        _mesh = null;
    }
}
