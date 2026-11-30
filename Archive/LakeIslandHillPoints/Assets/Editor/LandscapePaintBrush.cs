using UnityEditor;
using UnityEngine;

/// <summary>
/// The Texture map brush — Red, Blue and Yellow amounts painted cell by cell — shared by the
/// Landscape Maps Tuner's Texture tab and a Lake Island Preset's Paint mode (Preset Editor). One
/// brush: the same Draw / Blend maths, the same overlay colours, and the same settings, kept under
/// the tuner's Texture tab EditorPrefs keys, so Colour, Size, Opacity, Softness and Blend Strength
/// carry from one to the other.
///
/// The maths were the tuner's own (LandscapeMapsTuner.Brush.cs), moved here unchanged.
/// </summary>
public static class LandscapePaintBrush
{
    public const int MaxBrushSize = 64;

    public static readonly string[] Colours = { "Erase", "Red", "Blue", "Yellow" };
    public static readonly string[] Modes   = { "Draw", "Blend" };

    /// <summary>How each colour shows over the ground in the Scene view; index = LandscapeMaps.Texture*.</summary>
    public static readonly Color32[] OverlayColours =
    {
        new Color32(0, 0, 0, 0), new Color32(230, 40, 40, 255), new Color32(40, 90, 235, 255), new Color32(245, 215, 30, 255),
    };

    // ─────────────────────────────────────────────────────────────
    // SETTINGS — the Landscape Maps Tuner's Texture tab's (tab 2)
    // ─────────────────────────────────────────────────────────────

    private const string Tab = "2";

    /// <summary>The colour picked: 0 Erase, 1 Red, 2 Blue, 3 Yellow (LandscapeMaps.Texture*).</summary>
    public static int Colour
    {
        get => Mathf.Clamp(Mathf.RoundToInt(EditorPrefs.GetFloat("LSD_LandscapeMaps_BrushColour_" + Tab, 1f)), 0, 3);
        set => EditorPrefs.SetFloat("LSD_LandscapeMaps_BrushColour_" + Tab, Mathf.Clamp(value, 0, 3));
    }

    /// <summary>Brush width in cells.</summary>
    public static int Size
    {
        get => EditorPrefs.GetInt("LSD_LandscapeMaps_BrushSize_" + Tab, 3);
        set => EditorPrefs.SetInt("LSD_LandscapeMaps_BrushSize_" + Tab, Mathf.Clamp(value, 1, MaxBrushSize));
    }

    /// <summary>0 Draw, 1 Blend.</summary>
    public static int Mode
    {
        get => Mathf.Clamp(EditorPrefs.GetInt("LSD_LandscapeMaps_BrushMode_" + Tab, 0), 0, Modes.Length - 1);
        set => EditorPrefs.SetInt("LSD_LandscapeMaps_BrushMode_" + Tab, Mathf.Clamp(value, 0, Modes.Length - 1));
    }

    public static float BlendStrength
    {
        get => EditorPrefs.GetFloat("LSD_LandscapeMaps_BlendStrength_" + Tab, 1f);
        set => EditorPrefs.SetFloat("LSD_LandscapeMaps_BlendStrength_" + Tab, Mathf.Clamp01(value));
    }

    public static float Opacity
    {
        get => EditorPrefs.GetFloat("LSD_LandscapeMaps_Opacity_" + Tab, 1f);
        set => EditorPrefs.SetFloat("LSD_LandscapeMaps_Opacity_" + Tab, Mathf.Clamp01(value));
    }

    public static float Softness
    {
        get => EditorPrefs.GetFloat("LSD_LandscapeMaps_Softness_" + Tab, 0f);
        set => EditorPrefs.SetFloat("LSD_LandscapeMaps_Softness_" + Tab, Mathf.Clamp01(value));
    }

    /// <summary>
    /// The brush rows: Draw / Blend, Erase / Red / Blue / Yellow with a swatch and the eye dropper
    /// (<paramref name="picking"/>), Size, then Opacity and Softness (Draw) or Blend Strength.
    /// True when something the Scene view shows changed (the ring's size, the dropper).
    /// </summary>
    public static bool DrawPanel(ref bool picking, string dropperTooltip)
    {
        bool sceneChanged = false;

        int mode = GUILayout.Toolbar(Mode, Modes);
        if (mode != Mode) Mode = mode;
        if (Mode != 0 && picking) { picking = false; sceneChanged = true; }

        using (new EditorGUI.DisabledScope(Mode != 0))
        using (new EditorGUILayout.HorizontalScope())
        {
            int picked = Colour;
            int colour = GUILayout.Toolbar(picked, Colours);
            if (colour != picked) Colour = colour;

            Rect swatch = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f));
            if (Event.current.type == EventType.Repaint)
            {
                if (colour == LandscapeMaps.TextureNone) EditorGUI.DrawRect(swatch, new Color(0.5f, 0.5f, 0.5f, 0.35f));
                else                                     EditorGUI.DrawRect(swatch, OverlayColours[colour]);
            }

            var  dropper = EditorGUIUtility.TrIconContent("EyeDropper.Large", dropperTooltip);
            bool pick    = GUILayout.Toggle(picking, dropper, EditorStyles.miniButton, GUILayout.Width(24f), GUILayout.Height(18f));
            if (pick != picking) { picking = pick; sceneChanged = true; }
        }

        int size = EditorGUILayout.IntSlider(new GUIContent("Size", "Brush width in cells."), Size, 1, MaxBrushSize);
        if (size != Size) { Size = size; sceneChanged = true; }

        if (Mode == 0)
        {
            float opacity = EditorGUILayout.Slider(
                new GUIContent("Opacity", "How much of the colour one stroke lays down: 1 covers the cells fully. Go over again with a new stroke to build it up."),
                Opacity, 0f, 1f);
            if (opacity != Opacity) Opacity = opacity;

            float softness = EditorGUILayout.Slider(
                new GUIContent("Softness", "How far the colour fades out toward the brush's edge: 0 a hard edge, 1 fading all the way from the middle."),
                Softness, 0f, 1f);
            if (softness != Softness) Softness = softness;
        }
        else
        {
            float strength = EditorGUILayout.Slider(
                new GUIContent("Blend Strength", "How much each pass smooths: low eases the cells gently, 1 blurs them fully."),
                BlendStrength, 0f, 1f);
            if (strength != BlendStrength) BlendStrength = strength;
        }
        return sceneChanged;
    }

    // ─────────────────────────────────────────────────────────────
    // PAINTING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Texture Draw: lays <paramref name="picked"/> (0 Erase) over the cells under the brush. The
    /// brush's cover is <paramref name="opacity"/> in the middle, fading to nothing at the rim over
    /// the outer <paramref name="softness"/> of it. Each cell keeps the most cover it has had this
    /// stroke (<paramref name="strokeCover"/>) and is mixed from how the stroke found it
    /// (<paramref name="strokeStartPaint"/>, Red, Blue, Yellow), so one stroke never builds past
    /// Opacity; the three colours move together and never sum past 1.
    /// </summary>
    public static bool StampPaint(LandscapeMaps maps, Rect area, Vector2 xz, float radius, int picked, float opacity,
                                  float softness, float[][] strokeStartPaint, float[] strokeCover)
    {
        var   grids = maps.PaintGrids;
        var   first = grids[0];
        float u = (xz.x - area.xMin) / area.width  * first.cellsX;
        float v = (xz.y - area.yMin) / area.height * first.cellsZ;

        bool changed = false;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(u - radius)), x1 = Mathf.Min(first.cellsX - 1, Mathf.FloorToInt(u + radius));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(v - radius)), z1 = Mathf.Min(first.cellsZ - 1, Mathf.FloorToInt(v + radius));
        int hx = Mathf.FloorToInt(u), hz = Mathf.FloorToInt(v);   // the cell under the brush is always painted
        var target = maps.PaintGrid(picked);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - u, dz = z + 0.5f - v;
            float d  = Mathf.Sqrt(dx * dx + dz * dz) / radius;   // 0 middle, 1 rim
            bool  under = x == hx && z == hz;
            if (d > 1f && !under) continue;

            float fade  = softness <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Min(d, 1f) - (1f - softness)) / softness);
            float cover = opacity * (under ? Mathf.Max(fade, 1f - softness) : fade);

            int k = z * first.cellsX + x;
            if (cover <= strokeCover[k]) continue;
            strokeCover[k] = cover;

            for (int i = 0; i < grids.Length; i++)
            {
                float goal = grids[i] == target ? 1f : 0f;
                float next = Mathf.Lerp(strokeStartPaint[i][k], goal, cover);
                if (grids[i].cells[k] == next) continue;
                grids[i].cells[k] = next;
                changed = true;
            }
        }
        return changed;
    }

    // Scratch for a Blend stamp's row blur, reused between stamps.
    private static float[] _blendRows = new float[0];

    /// <summary>
    /// Blend: each cell under the brush becomes the average of the cells round it, a box half the
    /// brush wide (at least one cell each way), so steps between painted greys ease into slopes.
    /// Dragging over the same place again smooths it further. <paramref name="strength"/> is how far
    /// each pass moves a cell toward that average.
    /// </summary>
    public static bool BlendCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float strength)
    {
        float u = (xz.x - area.xMin) / area.width  * grid.cellsX;
        float v = (xz.y - area.yMin) / area.height * grid.cellsZ;
        int   w = grid.cellsX, h = grid.cellsZ;
        int   k = Mathf.Max(1, Mathf.RoundToInt(radius * 0.5f));

        int x0 = Mathf.Max(0, Mathf.FloorToInt(u - radius)), x1 = Mathf.Min(w - 1, Mathf.FloorToInt(u + radius));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(v - radius)), z1 = Mathf.Min(h - 1, Mathf.FloorToInt(v + radius));
        if (x0 > x1 || z0 > z1) return false;
        int hx = Mathf.FloorToInt(u), hz = Mathf.FloorToInt(v);

        // Rows blurred across X first, for every row the Z blur will read.
        int rz0  = Mathf.Max(0, z0 - k), rz1 = Mathf.Min(h - 1, z1 + k);
        int bw   = x1 - x0 + 1;
        int need = bw * (rz1 - rz0 + 1);
        if (_blendRows.Length < need) _blendRows = new float[need];
        for (int z = rz0; z <= rz1; z++)
        for (int x = x0; x <= x1; x++)
        {
            int   a = Mathf.Max(0, x - k), b = Mathf.Min(w - 1, x + k);
            float sum = 0f;
            for (int i = a; i <= b; i++) sum += grid.cells[z * w + i];
            _blendRows[(z - rz0) * bw + (x - x0)] = sum / (b - a + 1);
        }

        // Then down Z, written only inside the brush.
        bool changed = false;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - u, dz = z + 0.5f - v;
            if (dx * dx + dz * dz > radius * radius && !(x == hx && z == hz)) continue;

            int   a = Mathf.Max(rz0, z - k), b = Mathf.Min(rz1, z + k);
            float sum = 0f;
            for (int j = a; j <= b; j++) sum += _blendRows[(j - rz0) * bw + (x - x0)];
            int   c       = z * w + x;
            float blurred = Mathf.Lerp(grid.cells[c], sum / (b - a + 1), strength);

            if (grid.cells[c] == blurred) continue;
            grid.cells[c] = blurred;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Eye dropper: whichever colour cell <paramref name="k"/> has most of, the unpainted ground
    /// (Erase) among them.
    /// </summary>
    public static int MostAt(LandscapeMaps maps, int k)
    {
        int   best = LandscapeMaps.TextureNone;
        float most = 1f - maps.paintRed.cells[k] - maps.paintBlue.cells[k] - maps.paintYellow.cells[k];
        for (int c = LandscapeMaps.TextureRed; c <= LandscapeMaps.TextureYellow; c++)
        {
            float amount = maps.PaintGrid(c).cells[k];
            if (amount > most) { most = amount; best = c; }
        }
        return best;
    }

    // ─────────────────────────────────────────────────────────────
    // OVERLAY
    // ─────────────────────────────────────────────────────────────

    // The overlay is built at several pixels a cell, so the painted areas show with the feathered
    // edges they will have on the ground — capped at about this many pixels across, as it is
    // rebuilt on every stroke.
    private const int OverlayPixels = 512, OverlayMaxScale = 8;

    /// <summary>Pixels per cell the Texture overlay is built at.</summary>
    public static int OverlayScale(LandscapeMapGrid grid)
    {
        int cells = Mathf.Max(1, Mathf.Max(grid.cellsX, grid.cellsZ));
        return Mathf.Clamp(OverlayPixels / cells, 1, OverlayMaxScale);
    }

    /// <summary>
    /// The Texture map as the ground will wear it, into <paramref name="texture"/> (made or resized
    /// as needed): pixel (i, j) runs with the map's X and Z from its min corner, unpainted left clear.
    /// </summary>
    public static void BuildOverlay(LandscapeMaps maps, ref Texture2D texture, ref Color32[] pixels)
    {
        var grid  = maps.paintRed;
        int scale = OverlayScale(grid);
        int w = grid.cellsX * scale, h = grid.cellsZ * scale;
        if (texture == null || texture.width != w || texture.height != h)
        {
            if (texture != null) Object.DestroyImmediate(texture);
            texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags  = HideFlags.HideAndDontSave,
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }
        if (pixels == null || pixels.Length != w * h) pixels = new Color32[w * h];

        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            // In cells from the min X / min Z edge, cell centres on whole numbers.
            float u = (i + 0.5f) / scale - 0.5f;
            float v = (j + 0.5f) / scale - 0.5f;
            maps.PaintWeights(u, v, out float red, out float blue, out float yellow);
            pixels[j * w + i] = TexturePixel(red, blue, yellow);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false);
    }

    /// <summary>The overlay colours mixed by how much of the point each has, as see-through as the unpainted rest.</summary>
    public static Color32 TexturePixel(float red, float blue, float yellow)
    {
        float sum = red + blue + yellow;
        if (sum <= 1e-4f) return OverlayColours[LandscapeMaps.TextureNone];

        Color32 r = OverlayColours[LandscapeMaps.TextureRed];
        Color32 b = OverlayColours[LandscapeMaps.TextureBlue];
        Color32 y = OverlayColours[LandscapeMaps.TextureYellow];
        float   k = 1f / sum;
        return new Color32((byte)Mathf.RoundToInt((r.r * red + b.r * blue + y.r * yellow) * k),
                           (byte)Mathf.RoundToInt((r.g * red + b.g * blue + y.g * yellow) * k),
                           (byte)Mathf.RoundToInt((r.b * red + b.b * blue + y.b * yellow) * k),
                           (byte)Mathf.RoundToInt(Mathf.Clamp01(sum) * 255f));
    }

    // ─────────────────────────────────────────────────────────────
    // RAYS
    // ─────────────────────────────────────────────────────────────

    // Unity's own ray-against-a-mesh, which the Scene view's picking uses — internal, so found by
    // reflection.
    private static readonly System.Reflection.MethodInfo IntersectRayMeshInfo =
        typeof(HandleUtility).GetMethod("IntersectRayMesh",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
            null, new[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() }, null);
    private static readonly object[] IntersectArgs = new object[4];
    private static bool _warnedNoIntersect;

    /// <summary>Where <paramref name="ray"/> first meets <paramref name="mesh"/> placed by <paramref name="toWorld"/>.</summary>
    public static bool RayToMesh(Ray ray, Mesh mesh, Matrix4x4 toWorld, out Vector3 point)
    {
        point = default;
        if (mesh == null) return false;
        if (IntersectRayMeshInfo == null)
        {
            if (!_warnedNoIntersect)
                Debug.LogWarning("[LandscapePaintBrush] HandleUtility.IntersectRayMesh not found — the island brush can't find the ground.");
            _warnedNoIntersect = true;
            return false;
        }
        IntersectArgs[0] = ray;
        IntersectArgs[1] = mesh;
        IntersectArgs[2] = toWorld;
        IntersectArgs[3] = null;
        if (!(bool)IntersectRayMeshInfo.Invoke(null, IntersectArgs)) return false;
        point = ((RaycastHit)IntersectArgs[3]).point;
        return true;
    }
}
