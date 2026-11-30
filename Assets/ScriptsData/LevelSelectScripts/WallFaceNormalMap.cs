using UnityEngine;

/// <summary>
/// A wall face's baked normal map — FaceNomKabarMesh1_WallFaceNormal.png, baked from the Blender
/// model at Subdivision 2 by Tools/Blender/export_wall_face.py. Handed to this face's renderers
/// through a property block, so no other stone ever reads it. The stone shader finds where each
/// point sits on it from the face's UV3, and the NomKabar Structure Material Tuner's Walls › Face
/// Normal Map tick turns it on and off for every face at once.
///
/// The designer puts one on every face it builds.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class WallFaceNormalMap : MonoBehaviour
{
    [Tooltip("The face's baked normal map. Written by the designer.")]
    public Texture2D normalMap;

    private static readonly int MapId = Shader.PropertyToID("_WallFaceNormalMap");

    private MaterialPropertyBlock _block;

    private void OnEnable()   => Apply();
    private void OnValidate() => Apply();

    /// <summary>Writes the map onto this face's renderers.</summary>
    public void Apply()
    {
        if (!isActiveAndEnabled) return;
        if (_block == null) _block = new MaterialPropertyBlock();

        var map = normalMap != null ? normalMap : Texture2D.normalTexture;
        foreach (var r in GetComponents<Renderer>())
        {
            if (r == null) continue;

            // Read first, so the Texture Scale Override and any other per-renderer overrides survive.
            r.GetPropertyBlock(_block);
            _block.SetTexture(MapId, map);
            r.SetPropertyBlock(_block);
        }
    }
}
