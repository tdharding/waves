using UnityEditor;
using UnityEngine;

/// <summary>
/// The Landscape Maps brush — shared by the Landscape Maps Tuner and a Lake Island Preset's Paint
/// mode (Preset Editor). One brush for both: the same Draw / Blend / Lower / Higher maths on the
/// Height and Noise greys, Draw / Blend on the Texture map's Red, Blue and Yellow amounts, the same
/// overlay colours, and the same settings — kept per tab (0 Height, 1 Noise, 2 Texture) under the
/// tuner's EditorPrefs keys, so they carry from one to the other.
///
/// The maths were the tuner's own (LandscapeMapsTuner.Brush.cs), moved here unchanged.
/// </summary>
public static class LandscapePaintBrush
{
    public const int MaxBrushSize = 64;
    public const int HeightTab = 0, NoiseTab = 1, TextureTab = 2;

    public static readonly string[] Tabs         = { "Height", "Noise", "Texture" };
    public static readonly string[] Colours      = { "Erase", "Red", "Blue", "Yellow" };
    public static readonly string[] GreyModes    = { "Draw", "Blend", "Lower", "Higher" };
    public static readonly string[] TextureModes = { "Draw", "Blend" };
    public static readonly string[] DrawModes    = { "Normal", "Lighter Colour", "Darker Colour" };

    /// <summary>How each Texture colour shows over the ground in the Scene view; index = LandscapeMaps.Texture*.</summary>
    public static readonly Color32[] OverlayColours =
    {
        new Color32(0, 0, 0, 0), new Color32(230, 40, 40, 255), new Color32(40, 90, 235, 255), new Color32(245, 215, 30, 255),
    };

    // ─────────────────────────────────────────────────────────────
    // SHOW MAP — one switch for both painters
    // ─────────────────────────────────────────────────────────────

    // The key the island painter's Show Map was first kept under, so it keeps its state.
    private const string K_ShowMap = "LSD_IslandPaint_ShowMap";

    public const string ShowMapTip =
        "The open map over the ground in the Scene view. Off: the ground as it will look (the brush ring still shows).";

    /// <summary>
    /// Show Map: the open map laid over the ground being painted — the landscape tiles (Landscape
    /// Maps Tuner) or the islands (Lake Island Preset Paint). One setting, shared by both: a change
    /// redraws the Scene view and both windows' buttons.
    /// </summary>
    public static bool ShowMap
    {
        get => EditorPrefs.GetBool(K_ShowMap, true);
        set
        {
            if (value == ShowMap) return;
            EditorPrefs.SetBool(K_ShowMap, value);
            SceneView.RepaintAll();
            foreach (var w in Resources.FindObjectsOfTypeAll<LandscapeMapsTuner>())            w.Repaint();
            foreach (var w in Resources.FindObjectsOfTypeAll<LevelSelectPresetEditorWindow>()) w.Repaint();
        }
    }

    // ─────────────────────────────────────────────────────────────
    // SETTINGS — per tab, the Landscape Maps Tuner's keys
    // ─────────────────────────────────────────────────────────────

    /// <summary>One tab's brush settings, read and written straight through to EditorPrefs.</summary>
    public sealed class Settings
    {
        public readonly int tab;
        private readonly string t;
        public Settings(int tab) { this.tab = tab; t = tab.ToString(); }

        public bool Texture => tab == TextureTab;
        public string[] ModeLabels => Texture ? TextureModes : GreyModes;

        /// <summary>Height and Noise: the grey, 0–1. Texture: 0 Erase, 1 Red, 2 Blue, 3 Yellow.</summary>
        public float Colour
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_BrushColour_" + t, 1f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_BrushColour_" + t,
                                        Texture ? Mathf.Clamp(Mathf.Round(value), 0f, 3f) : Mathf.Clamp01(value));
        }
        public int Picked => Mathf.Clamp(Mathf.RoundToInt(Colour), 0, 3);

        public int Size
        {
            get => EditorPrefs.GetInt("LSD_LandscapeMaps_BrushSize_" + t, 3);
            set => EditorPrefs.SetInt("LSD_LandscapeMaps_BrushSize_" + t, Mathf.Clamp(value, 1, MaxBrushSize));
        }

        /// <summary>0 Draw, 1 Blend, 2 Lower, 3 Higher (Texture: Draw and Blend only).</summary>
        public int Mode
        {
            get => Mathf.Clamp(EditorPrefs.GetInt("LSD_LandscapeMaps_BrushMode_" + t, 0), 0, ModeLabels.Length - 1);
            set => EditorPrefs.SetInt("LSD_LandscapeMaps_BrushMode_" + t, Mathf.Clamp(value, 0, ModeLabels.Length - 1));
        }

        /// <summary>Draw: 0 Normal, 1 Lighter Colour, 2 Darker Colour (Texture: Normal only).</summary>
        public int DrawMode
        {
            get => Texture ? 0 : EditorPrefs.GetInt("LSD_LandscapeMaps_DrawMode_" + t, 0);
            set => EditorPrefs.SetInt("LSD_LandscapeMaps_DrawMode_" + t, Mathf.Clamp(value, 0, DrawModes.Length - 1));
        }

        public float BlendStrength
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_BlendStrength_" + t, 1f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_BlendStrength_" + t, Mathf.Clamp01(value));
        }

        public float StepAmount
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_StepAmount_" + t, 0.1f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_StepAmount_" + t, Mathf.Clamp01(value));
        }

        public float WholeAmount
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_WholeAmount_" + t, 0.1f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_WholeAmount_" + t, Mathf.Clamp01(value));
        }

        public float Opacity
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_Opacity_" + t, 1f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_Opacity_" + t, Mathf.Clamp01(value));
        }

        public float Softness
        {
            get => EditorPrefs.GetFloat("LSD_LandscapeMaps_Softness_" + t, 0f);
            set => EditorPrefs.SetFloat("LSD_LandscapeMaps_Softness_" + t, Mathf.Clamp01(value));
        }
    }

    public static Settings For(int tab) => new Settings(Mathf.Clamp(tab, 0, 2));

    public const string SizeKeysTip = " [ and ] make it smaller and bigger.";

    /// <summary>The Height tab's Softness slider — one setting for Draw, Blend, Lower and Higher.</summary>
    public const string HeightSoftnessTip =
        "How far the brush fades out toward its edge: 0 a hard edge, 1 fading all the way from the middle. " +
        "Draw, Blend, Lower and Higher all use it.";

    /// <summary>
    /// [ and ] — the brush a cell smaller or bigger (held, the key repeats). Call at the top of the
    /// Scene view's handler and the brush window's OnGUI: keys go to whichever has focus. Plain
    /// presses only, so Ctrl+[ / Ctrl+] stay the Scene view's grid size, and never while a field is
    /// being typed in. True when the size changed.
    /// </summary>
    public static bool SizeKeys(Settings s, EditorWindow window)
    {
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return false;
        if (e.control || e.command || e.alt || e.shift) return false;

        // Windows sends the key, then its character as a second KeyDown: that one is eaten too.
        if (e.keyCode == KeyCode.None)
        {
            if (e.character == '[' || e.character == ']') e.Use();
            return false;
        }

        int step = e.keyCode switch { KeyCode.LeftBracket => -1, KeyCode.RightBracket => 1, _ => 0 };
        if (step == 0) return false;
        e.Use();

        int was = s.Size;
        s.Size = was + step;   // clamped 1 – MaxBrushSize
        if (s.Size == was) return false;
        if (window != null) window.Repaint();
        SceneView.RepaintAll();
        return true;
    }

    /// <summary>
    /// The brush rows, as the tuner draws them: the mode toolbar (and Draw's blend modes), the
    /// colour — a grey slider, or Erase / Red / Blue / Yellow — with a swatch and the eye dropper
    /// (<paramref name="picking"/>), Size, then whatever the mode takes. True when something the
    /// Scene view shows changed (the ring's size, the dropper).
    /// </summary>
    public static bool DrawPanel(Settings s, ref bool picking, string dropperTooltip, string greyTooltip)
    {
        bool sceneChanged = false;

        int mode = GUILayout.Toolbar(s.Mode, s.ModeLabels);
        if (mode != s.Mode) s.Mode = mode;
        bool draw = s.Mode == 0;
        if (!draw && picking) { picking = false; sceneChanged = true; }

        if (draw && !s.Texture)
        {
            int drawMode = GUILayout.Toolbar(s.DrawMode, DrawModes, EditorStyles.miniButton);
            if (drawMode != s.DrawMode) s.DrawMode = drawMode;
        }

        using (new EditorGUI.DisabledScope(!draw))
        using (new EditorGUILayout.HorizontalScope())
        {
            Rect swatch;
            if (s.Texture)
            {
                int picked = s.Picked;
                int colour = GUILayout.Toolbar(picked, Colours);
                if (colour != picked) s.Colour = colour;
                swatch = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f));
                if (Event.current.type == EventType.Repaint)
                {
                    if (colour == LandscapeMaps.TextureNone) EditorGUI.DrawRect(swatch, new Color(0.5f, 0.5f, 0.5f, 0.35f));
                    else                                     EditorGUI.DrawRect(swatch, OverlayColours[colour]);
                }
            }
            else
            {
                float colour = EditorGUILayout.Slider(new GUIContent("Colour", greyTooltip), s.Colour, 0f, 1f, GUILayout.MinWidth(60f));
                if (colour != s.Colour) s.Colour = colour;
                swatch = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(swatch, new Color(colour, colour, colour, 1f));
            }

            var  dropper = EditorGUIUtility.TrIconContent("EyeDropper.Large", dropperTooltip);
            bool pick    = GUILayout.Toggle(picking, dropper, EditorStyles.miniButton, GUILayout.Width(24f), GUILayout.Height(18f));
            if (pick != picking) { picking = pick; sceneChanged = true; }
        }

        int size = EditorGUILayout.IntSlider(new GUIContent("Size", "Brush width in cells." + SizeKeysTip), s.Size, 1, MaxBrushSize);
        if (size != s.Size) { s.Size = size; sceneChanged = true; }

        if (s.tab == HeightTab)   // one Softness for every Height mode, as Size is
        {
            float softness = EditorGUILayout.Slider(new GUIContent("Softness", HeightSoftnessTip), s.Softness, 0f, 1f);
            if (softness != s.Softness) s.Softness = softness;
        }

        if (draw && s.Texture)
        {
            float opacity = EditorGUILayout.Slider(
                new GUIContent("Opacity", "How much of the colour one stroke lays down: 1 covers the cells fully. Go over again with a new stroke to build it up."),
                s.Opacity, 0f, 1f);
            if (opacity != s.Opacity) s.Opacity = opacity;

            float softness = EditorGUILayout.Slider(
                new GUIContent("Softness", "How far the colour fades out toward the brush's edge: 0 a hard edge, 1 fading all the way from the middle."),
                s.Softness, 0f, 1f);
            if (softness != s.Softness) s.Softness = softness;
        }
        else if (s.Mode == 1)
        {
            float strength = EditorGUILayout.Slider(
                new GUIContent("Blend Strength", "How much each pass smooths: low eases the cells gently, 1 blurs them fully."),
                s.BlendStrength, 0f, 1f);
            if (strength != s.BlendStrength) s.BlendStrength = strength;
        }
        else if (s.Mode >= 2)
        {
            float amount = EditorGUILayout.Slider(
                new GUIContent(s.Mode == 2 ? "Lower By" : "Higher By",
                               "How much each stroke darkens or lightens the cells it crosses: 1 is black to white."),
                s.StepAmount, 0f, 1f);
            if (amount != s.StepAmount) s.StepAmount = amount;
        }
        return sceneChanged;
    }

    // ─────────────────────────────────────────────────────────────
    // PAINTING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// How much of the brush lands on a cell <paramref name="d"/> from its middle (0 middle, 1 rim):
    /// all of it, fading to nothing at the rim over the outer <paramref name="softness"/>. The cell
    /// under the brush (<paramref name="under"/>) always takes at least 1 − softness.
    /// </summary>
    public static float BrushCover(float d, bool under, float softness)
    {
        float fade = softness <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Min(d, 1f) - (1f - softness)) / softness);
        return under ? Mathf.Max(fade, 1f - softness) : fade;
    }

    /// <summary>
    /// Grey Draw: sets the cells under the brush to <paramref name="colour"/> — or, by
    /// <paramref name="drawMode"/>, keeps whichever is lighter (1) or darker (2). With
    /// <paramref name="softness"/> (Height), the colour fades out toward the rim as Texture Draw's
    /// does: each cell keeps the most cover it has had this stroke (<paramref name="strokeCover"/>)
    /// and is mixed from how the stroke found it (<paramref name="strokeStart"/>), so one stroke
    /// never builds up past the brush's own fade.
    /// </summary>
    public static bool StampCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float colour, int drawMode,
                                  float softness = 0f, float[] strokeStart = null, float[] strokeCover = null)
    {
        float u = (xz.x - area.xMin) / area.width  * grid.cellsX;
        float v = (xz.y - area.yMin) / area.height * grid.cellsZ;
        bool  soft = softness > 0f && strokeStart != null && strokeCover != null;

        bool changed = false;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(u - radius)), x1 = Mathf.Min(grid.cellsX - 1, Mathf.FloorToInt(u + radius));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(v - radius)), z1 = Mathf.Min(grid.cellsZ - 1, Mathf.FloorToInt(v + radius));
        int hx = Mathf.FloorToInt(u), hz = Mathf.FloorToInt(v);   // the cell under the brush is always painted
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - u, dz = z + 0.5f - v;
            bool  under = x == hx && z == hz;
            if (dx * dx + dz * dz > radius * radius && !under) continue;

            int   k = z * grid.cellsX + x;
            float from = grid.cells[k], cover = 1f;
            if (soft)
            {
                cover = BrushCover(Mathf.Sqrt(dx * dx + dz * dz) / radius, under, softness);
                if (cover <= strokeCover[k]) continue;
                strokeCover[k] = cover;
                from = strokeStart[k];
            }
            float goal = drawMode switch
            {
                1 => Mathf.Max(from, colour),   // Lighter Colour
                2 => Mathf.Min(from, colour),   // Darker Colour
                _ => colour,
            };
            float next = soft ? Mathf.Lerp(from, goal, cover) : goal;
            if (grid.cells[k] == next) continue;
            grid.cells[k] = next;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Lower / Higher: moves each cell under the brush by <paramref name="delta"/>, clamped 0–1 —
    /// once per stroke (<paramref name="touched"/>), however often the stroke passes over it. With
    /// <paramref name="softness"/> (Height), cells toward the rim move less: each keeps the most
    /// cover it has had this stroke (<paramref name="strokeCover"/>) and moves by that much of
    /// <paramref name="delta"/> from how the stroke found it (<paramref name="strokeStart"/>).
    /// </summary>
    public static bool StepCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float delta, bool[] touched,
                                 float softness = 0f, float[] strokeStart = null, float[] strokeCover = null)
    {
        float u = (xz.x - area.xMin) / area.width  * grid.cellsX;
        float v = (xz.y - area.yMin) / area.height * grid.cellsZ;
        bool  soft = softness > 0f && strokeStart != null && strokeCover != null;

        bool changed = false;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(u - radius)), x1 = Mathf.Min(grid.cellsX - 1, Mathf.FloorToInt(u + radius));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(v - radius)), z1 = Mathf.Min(grid.cellsZ - 1, Mathf.FloorToInt(v + radius));
        int hx = Mathf.FloorToInt(u), hz = Mathf.FloorToInt(v);
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            float dx = x + 0.5f - u, dz = z + 0.5f - v;
            bool  under = x == hx && z == hz;
            if (dx * dx + dz * dz > radius * radius && !under) continue;

            int   k = z * grid.cellsX + x;
            float next;
            if (soft)
            {
                float cover = BrushCover(Mathf.Sqrt(dx * dx + dz * dz) / radius, under, softness);
                if (cover <= strokeCover[k]) continue;
                strokeCover[k] = cover;
                next = Mathf.Clamp01(strokeStart[k] + delta * cover);
            }
            else
            {
                if (touched[k]) continue;
                touched[k] = true;
                next = Mathf.Clamp01(grid.cells[k] + delta);
            }
            if (grid.cells[k] == next) continue;
            grid.cells[k] = next;
            changed = true;
        }
        return changed;
    }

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

            float cover = opacity * BrushCover(d, under, softness);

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
    /// each pass moves a cell toward that average — with <paramref name="softness"/> (Height), less
    /// toward the brush's rim.
    /// </summary>
    public static bool BlendCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float strength, float softness = 0f)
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
            bool  under = x == hx && z == hz;
            if (dx * dx + dz * dz > radius * radius && !under) continue;

            float pass = softness > 0f ? strength * BrushCover(Mathf.Sqrt(dx * dx + dz * dz) / radius, under, softness) : strength;
            if (pass <= 0f) continue;

            int   a = Mathf.Max(rz0, z - k), b = Mathf.Min(rz1, z + k);
            float sum = 0f;
            for (int j = a; j <= b; j++) sum += _blendRows[(j - rz0) * bw + (x - x0)];
            int   c       = z * w + x;
            float blurred = Mathf.Lerp(grid.cells[c], sum / (b - a + 1), pass);

            if (grid.cells[c] == blurred) continue;
            grid.cells[c] = blurred;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// The Height tab's High, changed without moving the ground — the Landscape Maps Tuner and a Lake
    /// Island Preset both: every Height cell is re-mapped so it stands at the same metres under
    /// <paramref name="newHigh"/> (white becomes a lighter grey when High goes up, leaving room to
    /// paint higher). High stops at the tallest painted ground — below that the peaks would be cut
    /// flat. Call inside the undo record, before maps.high is set. Returns the High to use.
    /// </summary>
    public static float KeepGroundForNewHigh(LandscapeMaps maps, float newHigh)
    {
        var   grid     = maps.height;
        float low      = maps.low;
        float oldRange = maps.high - low;
        if (grid.IsEmpty || oldRange <= 0f) return newHigh;   // nothing painted, or an upside-down map: as before

        float top = 0f;
        foreach (float c in grid.cells) top = Mathf.Max(top, c);
        if (top <= 0f) return newHigh;                        // all black: every cell is Low whatever High is

        newHigh = Mathf.Max(newHigh, low + top * oldRange);
        float scale = oldRange / (newHigh - low);
        for (int i = 0; i < grid.cells.Length; i++)
            grid.cells[i] = Mathf.Clamp01(grid.cells[i] * scale);
        return newHigh;
    }

    /// <summary>Tooltip for a High field that keeps the ground (<see cref="KeepGroundForNewHigh"/>).</summary>
    public const string KeepGroundHighTip =
        "Changing it keeps the ground where it is: the painting is re-mapped so every point stays at its height, " +
        "leaving room to paint higher. High can't go below the tallest painted ground.";

    /// <summary>
    /// Eye dropper on the Texture map: whichever colour cell <paramref name="k"/> has most of, the
    /// unpainted ground (Erase) among them.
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

    // The Texture overlay is built at several pixels a cell, so the painted areas show with the
    // feathered edges they will have on the ground — capped at about this many pixels across, as
    // it is rebuilt on every stroke.
    private const int OverlayPixels = 512, OverlayMaxScale = 8;

    /// <summary>Pixels per cell the Texture overlay is built at.</summary>
    public static int OverlayScale(LandscapeMapGrid grid)
    {
        int cells = Mathf.Max(1, Mathf.Max(grid.cellsX, grid.cellsZ));
        return Mathf.Clamp(OverlayPixels / cells, 1, OverlayMaxScale);
    }

    /// <summary>
    /// A map as the overlay shows it, into <paramref name="texture"/> (made or resized as needed):
    /// pixel (i, j) runs with the map's X and Z from its min corner. The Texture tab: the colours as
    /// the ground will wear them, unpainted left clear. Height and Noise: the greys, a pixel a cell.
    /// </summary>
    public static void BuildOverlay(LandscapeMaps maps, int tab, ref Texture2D texture, ref Color32[] pixels)
    {
        bool colours = tab == TextureTab;
        var  grid    = tab switch { HeightTab => maps.height, NoiseTab => maps.noise, _ => maps.paintRed };
        int  scale   = colours ? OverlayScale(grid) : 1;
        int  w = grid.cellsX * scale, h = grid.cellsZ * scale;
        if (texture == null || texture.width != w || texture.height != h)
        {
            if (texture != null) Object.DestroyImmediate(texture);
            texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode  = TextureWrapMode.Clamp,
            };
        }
        texture.filterMode = colours ? FilterMode.Bilinear : FilterMode.Point;
        if (pixels == null || pixels.Length != w * h) pixels = new Color32[w * h];

        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            if (colours)
            {
                // In cells from the min X / min Z edge, cell centres on whole numbers.
                float u = (i + 0.5f) / scale - 0.5f;
                float v = (j + 0.5f) / scale - 0.5f;
                maps.PaintWeights(u, v, out float red, out float blue, out float yellow);
                pixels[j * w + i] = TexturePixel(red, blue, yellow);
                continue;
            }
            byte g = (byte)Mathf.RoundToInt(Mathf.Clamp01(grid.cells[j * w + i]) * 255f);
            pixels[j * w + i] = new Color32(g, g, g, 255);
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
