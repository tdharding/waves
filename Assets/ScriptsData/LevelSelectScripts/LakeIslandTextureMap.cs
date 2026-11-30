using UnityEngine;

/// <summary>
/// Hands one generated lake island's Texture map to its ground's shader — the Texture grids of the
/// Island Preset's <see cref="LakeIsland.maps"/>, as Red, Blue and Yellow amounts per cell, laid over the
/// island round its middle so the painting turns and scales with it.
///
/// Put on the island object by the Level Designer when it builds a Landscape Natural lake's island,
/// and handed a fresh copy whenever its preset changes (a stroke in the Preset Editor's Paint mode
/// reaches here straight away, with no rebuild of the island). Keeps its own copy, so the island
/// wears its painting in play with nothing else open.
///
/// Through a MaterialPropertyBlock (got, then set, so others' values on the renderer stay):
///   _IslandPaintMap    one texel per cell, r Red, g Blue, b Yellow
///   _IslandPaintFrame  xy the island's middle (world X/Z), zw cos and sin of minus its Turn, over
///                      its size (Scale × Overall Scale) — world to the preset's own space
///   _IslandPaintArea   xy the map's min corner in the preset's space, zw one over its width/depth
///   _IslandPaintSize   xy the cells, z 1 when something is painted (0: the Lake Islands variant all over)
/// Read by LandscapeShading.hlsl's IslandPaintWeights.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class LakeIslandTextureMap : MonoBehaviour
{
    [SerializeField] private LandscapeMaps map = new();
    [SerializeField] private Vector2 middle;
    [SerializeField] private float   turn;
    [SerializeField] private float   size = 1f;

    private static readonly int MapId   = Shader.PropertyToID("_IslandPaintMap");
    private static readonly int FrameId = Shader.PropertyToID("_IslandPaintFrame");
    private static readonly int AreaId  = Shader.PropertyToID("_IslandPaintArea");
    private static readonly int SizeId  = Shader.PropertyToID("_IslandPaintSize");

    private Texture2D             _texture;
    private MaterialPropertyBlock _block;

    /// <summary>
    /// Takes a copy of <paramref name="textureMap"/> and where the island stands — its middle, its
    /// Turn in degrees and its size (Scale × Overall Scale) — and shows it on the ground.
    /// </summary>
    public void Set(LandscapeMaps textureMap, Vector2 islandMiddle, float islandTurn, float islandSize)
    {
        map = new LandscapeMaps();
        map.CopyPaintFrom(textureMap);
        middle = islandMiddle;
        turn   = islandTurn;
        size   = Mathf.Max(0.0001f, islandSize);
        Apply();
    }

    private void OnEnable() => Apply();

    private void OnDisable()
    {
        var r = GetComponent<Renderer>();
        if (r != null && r.HasPropertyBlock())
        {
            _block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetVector(SizeId, Vector4.zero);   // unpainted again; the others' values stay
            r.SetPropertyBlock(_block);
        }
        DestroyTexture();
    }

    private void Apply()
    {
        var r = GetComponent<Renderer>();
        if (r == null) return;
        map ??= new LandscapeMaps();
        map.UpgradeTexture();

        var  grid    = map.paintRed;
        bool painted = !map.PaintIsEmpty && grid.HasArea &&
                       map.paintBlue   != null && map.paintBlue.cells?.Length   == grid.cells.Length &&
                       map.paintYellow != null && map.paintYellow.cells?.Length == grid.cells.Length;
        if (painted)
        {
            int w = grid.cellsX, h = grid.cellsZ;
            if (_texture == null || _texture.width != w || _texture.height != h)
            {
                DestroyTexture();
                _texture = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                {
                    name       = "Island Texture Map",
                    hideFlags  = HideFlags.HideAndDontSave,
                    wrapMode   = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,   // read cell by cell, Catmull-Rom in the shader
                };
            }
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(Byte(map.paintRed.cells[i]), Byte(map.paintBlue.cells[i]),
                                        Byte(map.paintYellow.cells[i]), 255);
            _texture.SetPixels32(pixels);
            _texture.Apply(false);
        }

        float a = -turn * Mathf.Deg2Rad;
        _block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(_block);
        _block.SetTexture(MapId, painted ? _texture : Texture2D.blackTexture);
        _block.SetVector(FrameId, new Vector4(middle.x, middle.y, Mathf.Cos(a) / size, Mathf.Sin(a) / size));
        _block.SetVector(AreaId, painted
            ? new Vector4(grid.area.xMin, grid.area.yMin, 1f / grid.area.width, 1f / grid.area.height)
            : Vector4.zero);
        _block.SetVector(SizeId, painted ? new Vector4(grid.cellsX, grid.cellsZ, 1f, 0f) : Vector4.zero);
        r.SetPropertyBlock(_block);

        static byte Byte(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
    }

    private void DestroyTexture()
    {
        if (_texture == null) return;
        if (Application.isPlaying) Destroy(_texture);
        else                       DestroyImmediate(_texture);
        _texture = null;
    }
}
