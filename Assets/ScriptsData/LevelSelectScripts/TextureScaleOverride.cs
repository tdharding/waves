using UnityEngine;

/// <summary>
/// One placed piece's Texture Scale Override — the Level Select Designer's field under a lollipop
/// tower's Tower Preset. On, the stone on this piece's faces built as <see cref="designation"/>
/// takes <see cref="scale"/> in place of that Designation's Scale in the NomKabar Structure Material Tuner: the
/// grain, decals, normal maps and seam extent alike, so a preset tower placed big or small can
/// carry stone that suits its size. Live: written to its renderers through a property block, so
/// changing it never rebuilds the piece.
///
/// The designer puts one on every lollipop it builds, on or off, and finds it again by
/// <see cref="key"/> when the field changes.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class TextureScaleOverride : MonoBehaviour
{
    [Tooltip("Which placement in the designer this piece was built for. Written by the designer.")]
    public string key = "";

    [Tooltip("Which Designation's faces on this piece take the Scale — the rest keep their own.")]
    public StoneDesignation designation = StoneDesignation.LollipopTowers;

    [Tooltip("Use Scale below in place of the Designation's Scale.")]
    public bool overrideOn;

    [Tooltip("The Scale this piece's stone takes while the override is on.")]
    [Min(0.01f)] public float scale = 1f;

    private static readonly int OverrideId = Shader.PropertyToID("_RiverRunTextureScaleOverride");

    private MaterialPropertyBlock _block;

    private void OnEnable()   => Apply();
    private void OnValidate() => Apply();
    private void OnDisable()  => Write(Vector4.zero);

    /// <summary>Writes the override onto this piece's renderers — or takes it off when it is off.</summary>
    public void Apply()
    {
        if (!isActiveAndEnabled) return;
        Write(overrideOn ? new Vector4(Mathf.Max(0.01f, scale), (float)designation, 0f, 0f) : Vector4.zero);
    }

    private void Write(Vector4 value)
    {
        if (_block == null) _block = new MaterialPropertyBlock();

        // Its own renderers only: a lollipop is one mesh, and a turret standing on the same piece
        // is a child with stone of its own.
        foreach (var r in GetComponents<Renderer>())
        {
            if (r == null) continue;

            // Off on a renderer that never had a block: leave it without one, so it stays batched.
            if (value == Vector4.zero && !r.HasPropertyBlock()) continue;

            // Read first, so any other per-renderer overrides (the occluder fade) survive.
            r.GetPropertyBlock(_block);
            _block.SetVector(OverrideId, value);
            r.SetPropertyBlock(_block);
        }
    }
}
