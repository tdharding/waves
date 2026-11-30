using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The carvings drawn on one wall chunk — written by the designer from its wall nodes' Carving
/// settings, and handed to the stone shader through a property block on the chunk's renderer.
///
/// A chunk carries its own node's carving and any of its neighbours' that reach onto it, so a
/// carving slid along the wall carries on across the chunk's edge rather than being cut there.
///
/// Live: nothing here is in the mesh, so changing a carving never rebuilds the wall.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class WallCarvings : MonoBehaviour
{
    /// <summary>How many carvings one chunk can draw — the shader's slots.</summary>
    public const int MaxPerChunk = 4;

    /// <summary>One carving where it sits on the wall, in the world.</summary>
    [Serializable]
    public class Placed
    {
        [Tooltip("The carving's name in the Wall Carving Library.")]
        public string carvingName;

        [Tooltip("The carving's middle, on the wall's face.")]
        public Vector3 centre;

        [Tooltip("The way the carving's right runs, along the wall's face.")]
        public Vector3 right = Vector3.right;

        [Tooltip("The way the wall's face looks out.")]
        public Vector3 facing = Vector3.forward;

        [Tooltip("How wide the carving is. Its height follows from the picture's shape.")]
        [Min(0.0001f)] public float width = 0.15f;

        [Tooltip("How far in front of and behind the face the carving is drawn.")]
        [Min(0.0001f)] public float depth = 0.09f;

        [Tooltip("How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper.")]
        [Min(0f)] public float strength = 1f;
    }

    [Tooltip("Where the carvings' normal maps are looked up by name.")]
    public WallCarvingLibrary library;

    [Tooltip("The carvings on this chunk. Written by the designer.")]
    public List<Placed> carvings = new();

    private static readonly int CentreId = Shader.PropertyToID("_WallCarvingCentre");
    private static readonly int RightId  = Shader.PropertyToID("_WallCarvingRight");
    private static readonly int UpId     = Shader.PropertyToID("_WallCarvingUp");
    private static readonly int FacingId = Shader.PropertyToID("_WallCarvingFacing");
    private static readonly int[] TexIds =
    {
        Shader.PropertyToID("_WallCarvingTex0"), Shader.PropertyToID("_WallCarvingTex1"),
        Shader.PropertyToID("_WallCarvingTex2"), Shader.PropertyToID("_WallCarvingTex3"),
    };

    private MaterialPropertyBlock _block;
    private readonly Vector4[] _centre = new Vector4[MaxPerChunk];
    private readonly Vector4[] _right  = new Vector4[MaxPerChunk];
    private readonly Vector4[] _up     = new Vector4[MaxPerChunk];
    private readonly Vector4[] _facing = new Vector4[MaxPerChunk];

    private void OnEnable()   => Apply();
    private void OnValidate() => Apply();
    private void OnDisable()  => Write(false);

    /// <summary>Writes this chunk's carvings onto its renderer.</summary>
    public void Apply()
    {
        if (!isActiveAndEnabled) return;
        Write(true);
    }

    private void Write(bool on)
    {
        _block ??= new MaterialPropertyBlock();

        var renderer = GetComponent<Renderer>();
        if (renderer == null) return;

        // Every slot written every time — the array's length is fixed the first time it is sent.
        var textures = new Texture[MaxPerChunk];
        int used = 0;
        for (int i = 0; i < MaxPerChunk; i++)
        {
            _centre[i] = _right[i] = _up[i] = _facing[i] = Vector4.zero;
            textures[i] = Texture2D.blackTexture;

            var placed = on && carvings != null && i < carvings.Count ? carvings[i] : null;
            var map    = placed != null && library != null ? library.Find(placed.carvingName) : null;
            if (map == null) continue;

            Vector3 facing = placed.facing.normalized;
            Vector3 right  = placed.right.normalized;
            Vector3 up     = Vector3.Cross(right, facing).normalized;   // the face's own up
            float   width  = Mathf.Max(0.0001f, placed.width);
            float   height = width * map.height / Mathf.Max(1f, map.width);

            // Right and up divided by the carving's size, so the shader's dot with them is already
            // across the picture, -0.5 to 0.5.
            _centre[i]  = new Vector4(placed.centre.x, placed.centre.y, placed.centre.z, 1f);
            _right[i]   = right / width;
            // Strength rides in up's spare w.
            Vector3 upScaled = up / height;
            _up[i]      = new Vector4(upScaled.x, upScaled.y, upScaled.z, Mathf.Max(0f, placed.strength));
            _facing[i]  = new Vector4(facing.x, facing.y, facing.z, Mathf.Max(0.0001f, placed.depth));
            textures[i] = map;
            used++;
        }

        // None on a renderer that never had a block: leave it without one, so it stays batched.
        if (used == 0 && !renderer.HasPropertyBlock()) return;

        // Read first, so any other per-renderer overrides (the occluder fade) survive.
        renderer.GetPropertyBlock(_block);
        _block.SetVectorArray(CentreId, _centre);
        _block.SetVectorArray(RightId,  _right);
        _block.SetVectorArray(UpId,     _up);
        _block.SetVectorArray(FacingId, _facing);
        for (int i = 0; i < MaxPerChunk; i++) _block.SetTexture(TexIds[i], textures[i]);
        renderer.SetPropertyBlock(_block);
    }
}
