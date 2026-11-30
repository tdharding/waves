using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Model Texturing Tool: NomKabar Stone, Tiled Texture and Group Presets.
//
// NomKabar Stone bakes one of the NomKabar Structure Material Tuner's stone types into a group's part
// of the shade map — the same colour/gradient, grain and stone decals RiverRunShading.hlsl draws on
// the level select's structures, worked out here on the CPU. Laid off the model's rest pose (its
// own units, like the gate puzzle's handle laid off its own object), so it goes with the model; the
// group's Scaling multiplies every size the stone type has. Seams, the waterline and the light are
// not baked: a model has no seams, and the light is the material's own Add Lighting. Groups ticked
// Appear Above Lighting are laid on with the rest.
//
// The stone type's normal map groups go into a second map, the Stone Normal Map, on the same
// layout: the bent normal RiverRunNormalDecalsOnStone works out, laid off the rest pose like the
// colour, stored against the frame of the map's own u and v across each face (see
// ModelStoneNormal.hlsl, which rebuilds that frame on the posed model). Add Lighting and the River
// Glow light off it; the Level Select Shadow keeps the plain normal, as on the runs.
//
// The run shader works in linear colour and the shade map is sRGB, so the stone is worked out in
// linear (the flat colour is pushed as-is to the shader; the gradient and decal sheet are sRGB
// textures, read back linear) and written to the map as sRGB.
public partial class ModelTexturingTool
{
    const string GroupPresetFolder = "Assets/ScriptsData/AngelScripts/ModelTexturingGroupPresets";
    const string StoneTunerPresetPref = "LevelSelectRunShadingTuner_PresetGUID";

    // RiverRunShading.hlsl's own numbers.
    const float StoneDecalSharpen = 4f;
    const float StoneDecalPlaneFloor = 0.02f;
    const float StoneDecalTileWander = 0.5f;
    const float StoneDecalPadding = 2f;

    // ─────────────────────────────────────────── Bake: NomKabar Stone

    class StoneDecalLayer
    {
        public float spacing, scaleMin, scaleMax, amount, rotation, seed, blendScale, blendSoftness, strength;
        public bool tiled;
        public int[] picks;
        public DecalBlendMode mode;
    }

    class StoneBake
    {
        public Color colour;            // linear
        public Gradient gradient;       // null = flat colour
        public int gradientDirection;   // 1 bottom→top, 2 top→bottom, 3 left→right, 4 right→left
        public float grainSize, grainStrength;
        public List<StoneDecalLayer> layers = new List<StoneDecalLayer>();
        public Color[] sheet;           // linear
        public int sheetWidth, sheetHeight, columns, rows, held;
        public float cellPixels;
        public Bounds bounds;

        // The normal map groups this stone ticks, in the tuner's list order, and their sheet.
        public List<StoneNormalLayer> normalLayers = new List<StoneNormalLayer>();
        public Color[] normalSheet;     // linear, as drawn
        public int normalWidth, normalHeight, normalColumns, normalRows, normalHeld;
        public float normalCellPixels;
    }

    class StoneNormalLayer
    {
        public float spacing, strength, blendScale, blendSoftness, seed;
        public int[] picks;
    }

    class SheetPixels
    {
        public Color[] pixels;
        public int width, height;
        public Hash128 version;
    }

    [System.NonSerialized] Dictionary<Texture2D, SheetPixels> _stoneSheets;

    // The structure preset a newly ticked NomKabar Stone reads: the NomKabar Structure Material
    // Tuner's own, else the first one in the project.
    static LevelSelectRiverStructurePreset DefaultStoneSource()
    {
        if (EditorPrefs.HasKey(StoneTunerPresetPref))
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(StoneTunerPresetPref));
            var tuner = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<LevelSelectRiverStructurePreset>(path);
            if (tuner != null) return tuner;
        }
        foreach (string guid in AssetDatabase.FindAssets("t:LevelSelectRiverStructurePreset"))
        {
            var p = AssetDatabase.LoadAssetAtPath<LevelSelectRiverStructurePreset>(AssetDatabase.GUIDToAssetPath(guid));
            if (p != null) return p;
        }
        return null;
    }

    StoneBake StoneBakeOf(ModelTexturingData.Fill g)
    {
        if (!g.stoneOn) return null;
        var source = g.stoneSource != null ? g.stoneSource : DefaultStoneSource();
        var settings = source != null ? source.runShading : null;
        if (settings == null) return null;
        settings.EnsureStoneTypes();
        if (settings.stoneTypes.Count == 0) return null;
        int index = Mathf.Clamp(g.stoneType, 0, settings.stoneTypes.Count - 1);
        var type = settings.stoneTypes[index] ?? new StoneType();
        float scale = g.stoneScaling > 0f ? g.stoneScaling : 1f;

        var bake = new StoneBake
        {
            colour = new Color(type.colour.r, type.colour.g, type.colour.b, 1f),
            gradient = type.useGradient && type.gradient != null ? type.gradient : null,
            gradientDirection = 1 + (int)type.gradientDirection,
            grainSize = type.grainSize * scale,
            grainStrength = type.grainStrength,
            bounds = _cachedMesh.bounds,
        };
        StoneNormalsOf(settings, type, scale, bake);

        // The decal sheet and the groups this stone ticks, in the shader's slot order (Sort Order,
        // then list order).
        var sheet = settings.decalSheet;
        bool ready = sheet != null && settings.decalSheetHeld > 0 && settings.decalSheetColumns > 0 &&
                     settings.decalSheetRows > 0 && settings.decalSheetCellPixels > 0;
        if (!ready || type.decalGroups == null || type.decalGroups.Count == 0) return bake;
        var pixels = StoneSheetOf(sheet);
        if (pixels == null) return bake;
        bake.sheet = pixels.pixels;
        bake.sheetWidth = pixels.width;
        bake.sheetHeight = pixels.height;
        bake.columns = settings.decalSheetColumns;
        bake.rows = settings.decalSheetRows;
        bake.held = settings.decalSheetHeld;
        bake.cellPixels = settings.decalSheetCellPixels;

        var order = new List<int>();
        for (int i = 0; i < settings.decalGroups.Count && i < RiverRunShadingSettings.MaxDecalGroups; i++) order.Add(i);
        order.Sort((a, b) =>
        {
            int sa = settings.decalGroups[a] != null ? settings.decalGroups[a].sortOrder : 0;
            int sb = settings.decalGroups[b] != null ? settings.decalGroups[b].sortOrder : 0;
            return sa != sb ? sa.CompareTo(sb) : a.CompareTo(b);
        });
        foreach (int i in order)
        {
            var group = settings.decalGroups[i];
            if (group == null || !type.decalGroups.Contains(group.id)) continue;
            var picks = new List<int>();
            for (int cell = 0; cell < settings.decalSheetHeld; cell++)
                if (group.allDrawings ||
                    (cell < settings.decalSheetDrawings.Count && group.drawings != null &&
                     group.drawings.Contains(settings.decalSheetDrawings[cell])))
                    picks.Add(cell);
            if (picks.Count == 0) continue;
            bool blend = group.uniformSpacing && group.blendTiles && group.blendNoiseScale > 0f;
            bake.layers.Add(new StoneDecalLayer
            {
                spacing = group.spacing * scale,
                scaleMin = group.scaleMin * scale,
                scaleMax = group.scaleMax * scale,
                amount = group.amount,
                rotation = group.rotate ? group.rotateAmount : 0f,
                seed = group.seed,
                tiled = group.uniformSpacing,
                blendScale = blend ? group.blendNoiseScale * scale : 0f,
                blendSoftness = group.blendNoiseSoftness,
                strength = Mathf.Clamp01(group.opacity) * Mathf.Clamp(type.DecalGroupIntensity(group.id), 0f, 3f),
                picks = picks.ToArray(),
                mode = group.blendMode,
            });
        }
        return bake;
    }

    // The normal map groups the stone type ticks, as RiverRunShadingSettings.ApplyNormalDecals hands
    // them to the shader: the groups in list order (the first MaxNormalDecalGroups), each group's
    // picks from the one shared list of MaxNormalDecalPicks.
    void StoneNormalsOf(RiverRunShadingSettings settings, StoneType type, float scale, StoneBake bake)
    {
        var sheet = settings.normalDecalSheet;
        bool ready = sheet != null && settings.normalDecalSheetHeld > 0 && settings.normalDecalSheetColumns > 0 &&
                     settings.normalDecalSheetRows > 0 && settings.normalDecalSheetCellPixels > 0;
        if (!ready || type.normalDecalGroups == null || type.normalDecalGroups.Count == 0 ||
            settings.normalDecalGroups == null) return;

        int picksUsed = 0;
        var layers = new List<StoneNormalLayer>();
        for (int g = 0; g < settings.normalDecalGroups.Count && g < RiverRunShadingSettings.MaxNormalDecalGroups; g++)
        {
            var group = settings.normalDecalGroups[g];
            var picks = new List<int>();
            if (group != null && group.drawings != null)
                for (int cell = 0; cell < settings.normalDecalSheetHeld && picksUsed < RiverRunShadingSettings.MaxNormalDecalPicks; cell++)
                    if (cell < settings.normalDecalSheetDrawings.Count && group.drawings.Contains(settings.normalDecalSheetDrawings[cell]))
                    {
                        picks.Add(cell);
                        picksUsed++;
                    }
            if (group == null || !type.normalDecalGroups.Contains(group.id)) continue;
            if (picks.Count == 0 || group.strength <= 0f || group.spacing <= 0f) continue;
            bool blend = group.blendTiles && group.blendNoiseScale > 0f;
            layers.Add(new StoneNormalLayer
            {
                spacing = group.spacing * scale,
                strength = group.strength,
                blendScale = blend ? group.blendNoiseScale * scale : 0f,
                blendSoftness = group.blendNoiseSoftness,
                seed = group.seed,
                picks = picks.ToArray(),
            });
        }
        if (layers.Count == 0) return;
        // The sheet is LINEAR: a texel is the direction as drawn, so it is read back raw.
        var pixels = StoneSheetOf(sheet);
        if (pixels == null) return;
        bake.normalLayers = layers;
        bake.normalSheet = pixels.pixels;
        bake.normalWidth = pixels.width;
        bake.normalHeight = pixels.height;
        bake.normalColumns = settings.normalDecalSheetColumns;
        bake.normalRows = settings.normalDecalSheetRows;
        bake.normalHeld = settings.normalDecalSheetHeld;
        bake.normalCellPixels = settings.normalDecalSheetCellPixels;
    }

    // RiverRunNormalDecalsOnStone, at full resolution: n (the surface's own normal, unit) bent by the
    // stone's normal map groups at rest point rp. weights are the three planes' shares, as the
    // colour decals take them.
    Vector3 StoneBentNormal(StoneBake s, Vector3 rp, Vector3 n, Vector3 weights)
    {
        var bend = Vector3.zero;
        foreach (var layer in s.normalLayers)
        {
            Vector2 t;
            if (weights.y > 0f)
            {
                t = StoneNormalTiles(s, layer, new Vector2(rp.x, rp.z));
                bend += weights.y * layer.strength * new Vector3(t.x, 0f, t.y);
            }
            if (weights.x > 0f)
            {
                t = StoneNormalTiles(s, layer, new Vector2(rp.z, rp.y));
                bend += weights.x * layer.strength * new Vector3(0f, t.y, t.x);
            }
            if (weights.z > 0f)
            {
                t = StoneNormalTiles(s, layer, new Vector2(rp.x, rp.y));
                bend += weights.z * layer.strength * new Vector3(t.x, t.y, 0f);
            }
        }
        Vector3 bent = n + bend;
        return bent.sqrMagnitude > 1e-8f ? bent / bent.magnitude : n;
    }

    // RiverRunNormalDecalTiles at mip 0: one group's lean along the plane's two axes, -1 to 1.
    Vector2 StoneNormalTiles(StoneBake s, StoneNormalLayer layer, Vector2 uv)
    {
        float spacing = layer.spacing;
        int count = layer.picks.Length;
        if (spacing <= 0f || count == 0) return Vector2.zero;

        Vector2 shift = layer.seed * new Vector2(37f, 59f);
        Vector2 home = Floor(uv / spacing);
        int hi = 0;

        bool blendOn = layer.blendScale > 0f;
        Vector2 blend = Vector2.zero;
        if (blendOn)
        {
            Vector2 nn = uv / layer.blendScale + shift;
            var push = new Vector2(StoneNoise(nn), StoneNoise(nn + new Vector2(17.31f, -41.7f)));
            Vector2 q = uv / spacing + push * StoneDecalTileWander - new Vector2(0.5f, 0.5f);
            float soft = Mathf.Max(Mathf.Clamp01(layer.blendSoftness) * 0.5f, 1e-3f);
            blend = new Vector2(Smooth(0.5f - soft, 0.5f + soft, Frac(q.x)), Smooth(0.5f - soft, 0.5f + soft, Frac(q.y)));
            home = Floor(q);
            hi = 1;
        }

        float cellPix = s.normalCellPixels;
        float inset = Mathf.Ceil(StoneDecalPadding) + 0.5f;
        var lean = Vector2.zero;
        for (int y = 0; y <= hi; y++)
        for (int x = 0; x <= hi; x++)
        {
            Vector2 c = home + new Vector2(x, y);
            float share = 1f;
            Vector2 local;
            if (blendOn)
            {
                share = (x == 0 ? 1f - blend.x : blend.x) * (y == 0 ? 1f - blend.y : blend.y);
                if (share < 1e-4f) continue;
                local = new Vector2(Frac(uv.x / spacing), Frac(uv.y / spacing));
            }
            else
            {
                local = new Vector2(Mathf.Clamp01(uv.x / spacing - c.x), Mathf.Clamp01(uv.y / spacing - c.y));
            }

            Vector4 h2 = DecalHash(c + shift + new Vector2(19.19f, 19.19f));
            int at = Mathf.Min(Mathf.FloorToInt(h2.x * count), count - 1);
            float slot = Mathf.Min(layer.picks[Mathf.Clamp(at, 0, count - 1)], s.normalHeld - 1);
            var cell = new Vector2(slot % s.normalColumns, Mathf.Floor(slot / s.normalColumns));

            local = (new Vector2(inset, inset) + local * (cellPix - 2f * inset)) / cellPix;
            Vector2 sheetUV = new Vector2((cell.x + local.x) / s.normalColumns, (cell.y + local.y) / s.normalRows);
            Color drawn = SampleClamped(s.normalSheet, s.normalWidth, s.normalHeight, sheetUV);
            lean += share * new Vector2(drawn.r * 2f - 1f, drawn.g * 2f - 1f);
        }
        return lean;
    }

    // The bent normal as the Stone Normal Map stores it: against map u's and map v's directions
    // across the face (e1/e2 its two sides from corner a in the rest pose, du1/du2 the map's
    // change along them), laid flat against n. ModelStoneNormal.hlsl builds the same frame off
    // the posed model; both scale it by the longer of the two, so its size never matters.
    static Color StoneNormalTexel(Vector3 bent, Vector3 n, Vector3 e1, Vector3 e2, Vector2 du1, Vector2 du2)
    {
        Vector3 c2 = Vector3.Cross(e2, n), c1 = Vector3.Cross(n, e1);
        float det = Vector3.Dot(e1, c2);
        Vector3 t = c2 * du1.x + c1 * du2.x;
        Vector3 b = c2 * du1.y + c1 * du2.y;
        float len = Mathf.Max(t.sqrMagnitude, b.sqrMagnitude);
        if (Mathf.Abs(det) < 1e-30f || len < 1e-30f) return FlatNormal;
        float k = (det < 0f ? -1f : 1f) / Mathf.Sqrt(len);
        t *= k;
        b *= k;
        // bent = x t + y b + z n, with t and b both flat against n.
        float tt = Vector3.Dot(t, t), tb = Vector3.Dot(t, b), bb = Vector3.Dot(b, b);
        float d = tt * bb - tb * tb;
        if (Mathf.Abs(d) < 1e-12f) return FlatNormal;
        float bt = Vector3.Dot(bent, t), bbn = Vector3.Dot(bent, b);
        float x = (bt * bb - bbn * tb) / d, y = (bbn * tt - bt * tb) / d, z = Vector3.Dot(bent, n);
        return new Color(Mathf.Clamp01(x * 0.5f + 0.5f), Mathf.Clamp01(y * 0.5f + 0.5f), Mathf.Clamp01(z * 0.5f + 0.5f), 1f);
    }

    static readonly Color FlatNormal = new Color(0.5f, 0.5f, 1f, 1f);

    // The decal sheet's pixels in linear, read once per sheet version.
    SheetPixels StoneSheetOf(Texture2D sheet)
    {
        _stoneSheets ??= new Dictionary<Texture2D, SheetPixels>();
        string path = AssetDatabase.GetAssetPath(sheet);
        Hash128 version = string.IsNullOrEmpty(path) ? default : AssetDatabase.GetAssetDependencyHash(path);
        if (_stoneSheets.TryGetValue(sheet, out var cached) && cached.version == version) return cached;

        Color[] raw = null;
        int width = sheet.width, height = sheet.height;
        if (sheet.isReadable)
        {
            try { raw = sheet.GetPixels(0); } catch (UnityException) { raw = null; }
        }
        if (raw == null)
        {
            var image = DecalImageOf(sheet);
            if (image == null) return null;
            width = image.width;
            height = image.height;
            raw = new Color[image.pixels.Length];
            for (int i = 0; i < raw.Length; i++) raw[i] = image.pixels[i];
        }
        // An sRGB sheet is read back linear by the shader.
        bool srgb = sheet.isDataSRGB;
        var linear = new Color[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            linear[i] = srgb ? new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a) : c;
        }
        var made = new SheetPixels { pixels = linear, width = width, height = height, version = version };
        _stoneSheets[sheet] = made;
        return made;
    }

    // Which of the three planes a face's grain is laid on: 1 = looking up (x, z), 0 = along x (z, y),
    // 2 = along z (x, y) — the way the structures' builder flattens UV0.
    static int GrainPlane(Vector3 n)
    {
        float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
        return ay >= ax && ay >= az ? 1 : ax >= az ? 0 : 2;
    }

    static Vector2 OnPlane(Vector3 p, int plane) =>
        plane == 1 ? new Vector2(p.x, p.z) : plane == 0 ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);

    // How much a surface facing n takes from each of the three planes (x = along x, y = up, z = along z).
    static Vector3 PlaneWeights(Vector3 n, bool dropFaint)
    {
        var w = new Vector3(Mathf.Pow(Mathf.Max(Mathf.Abs(n.x), 1e-4f), StoneDecalSharpen),
                            Mathf.Pow(Mathf.Max(Mathf.Abs(n.y), 1e-4f), StoneDecalSharpen),
                            Mathf.Pow(Mathf.Max(Mathf.Abs(n.z), 1e-4f), StoneDecalSharpen));
        w /= Mathf.Max(w.x + w.y + w.z, 1e-5f);
        if (dropFaint)
        {
            if (w.x < StoneDecalPlaneFloor) w.x = 0f;
            if (w.y < StoneDecalPlaneFloor) w.y = 0f;
            if (w.z < StoneDecalPlaneFloor) w.z = 0f;
            w /= Mathf.Max(w.x + w.y + w.z, 1e-5f);
        }
        return w;
    }

    // The stone at one point of a face: the map's sRGB colour, alpha 1.
    Color StoneColourAt(StoneBake s, Vector3 rp, Vector3 n, int grainPlane, Vector3 decalWeights)
    {
        // The colour, or the gradient across the model's rest bounds.
        Color stone = s.colour;
        if (s.gradient != null)
        {
            bool across = s.gradientDirection > 2;
            float lo = across ? s.bounds.min.x : s.bounds.min.y;
            float span = across ? s.bounds.size.x : s.bounds.size.y;
            float t = span > 1e-6f ? Mathf.Clamp01(((across ? rp.x : rp.y) - lo) / span) : 0.5f;
            if (s.gradientDirection == 2 || s.gradientDirection == 4) t = 1f - t;
            stone = s.gradient.Evaluate(t).linear;
            stone.a = 1f;
        }

        // The stone decals, each group laid on by its Blend Mode.
        Vector3 c = new Vector3(stone.r, stone.g, stone.b);
        foreach (var layer in s.layers)
        {
            Vector4 mixed = Vector4.zero;
            if (decalWeights.y > 0f) mixed += decalWeights.y * StoneDecals(s, layer, new Vector2(rp.x, rp.z));
            if (decalWeights.x > 0f) mixed += decalWeights.x * StoneDecals(s, layer, new Vector2(rp.z, rp.y));
            if (decalWeights.z > 0f) mixed += decalWeights.z * StoneDecals(s, layer, new Vector2(rp.x, rp.y));
            if (mixed.w <= 1e-6f) continue;
            mixed *= Mathf.Clamp01(mixed.w * layer.strength) / Mathf.Max(mixed.w, 1e-5f);
            c = BlendOnto(c, mixed, layer.mode);
        }

        // The grain over the lot.
        if (s.grainSize > 0f && s.grainStrength > 0f)
        {
            float noise = StoneNoise(OnPlane(rp, grainPlane) / s.grainSize);
            c *= Mathf.Max(0f, 1f + noise * 2f * s.grainStrength);
        }

        return new Color(Mathf.LinearToGammaSpace(Mathf.Max(0f, c.x)),
                         Mathf.LinearToGammaSpace(Mathf.Max(0f, c.y)),
                         Mathf.LinearToGammaSpace(Mathf.Max(0f, c.z)), 1f);
    }

    static Vector3 BlendOnto(Vector3 b, Vector4 mixed, DecalBlendMode mode)
    {
        var c = new Vector3(mixed.x, mixed.y, mixed.z);
        float a = mixed.w;
        switch (mode)
        {
            case DecalBlendMode.Multiply: return Vector3.Scale(b, new Vector3(1f - a + c.x, 1f - a + c.y, 1f - a + c.z));
            case DecalBlendMode.Screen: return Vector3.Scale(b, Vector3.one - c) + c;
            case DecalBlendMode.Add: return b + c;
            case DecalBlendMode.Subtract: return Vector3.Max(b - c, Vector3.zero);
            case DecalBlendMode.Overlay:
            case DecalBlendMode.SoftLight:
            {
                if (a < 1e-4f) return b;
                var laid = Vector3.zero;
                for (int k = 0; k < 3; k++)
                {
                    float m = Mathf.Clamp01(c[k] / a), bb = Mathf.Clamp01(b[k]);
                    laid[k] = mode == DecalBlendMode.Overlay
                        ? (bb < 0.5f ? 2f * bb * m : 1f - 2f * (1f - bb) * (1f - m))
                        : (1f - 2f * m) * bb * bb + 2f * m * bb;
                }
                return Vector3.Lerp(b, laid, a);
            }
            default: return c + b * (1f - a);
        }
    }

    // RiverRunDecals, at full resolution: one group's decals at a point on one plane — rgb already
    // multiplied by its coverage, a the coverage.
    Vector4 StoneDecals(StoneBake s, StoneDecalLayer layer, Vector2 uv)
    {
        float spacing = layer.spacing, amount = layer.amount;
        float largest = Mathf.Max(layer.scaleMin, layer.scaleMax), small = Mathf.Min(layer.scaleMin, layer.scaleMax);
        bool tile = layer.tiled;
        if (tile) { amount = 1f; small = spacing; largest = spacing; }
        if (spacing <= 0f || amount <= 0f || largest <= 0f) return Vector4.zero;

        Vector2 shift = layer.seed * new Vector2(37f, 59f);
        int rings = tile ? 0 : Mathf.Clamp(1 + Mathf.FloorToInt(largest / (2f * spacing)), 1, 3);
        Vector2 home = Floor(uv / spacing);
        int lo = -rings, hi = rings;

        bool blendOn = tile && layer.blendScale > 0f;
        Vector2 blend = Vector2.zero;
        if (blendOn)
        {
            Vector2 nn = uv / layer.blendScale + shift;
            var push = new Vector2(StoneNoise(nn), StoneNoise(nn + new Vector2(17.31f, -41.7f)));
            Vector2 q = uv / spacing + push * StoneDecalTileWander - new Vector2(0.5f, 0.5f);
            float soft = Mathf.Max(Mathf.Clamp01(layer.blendSoftness) * 0.5f, 1e-3f);
            blend = new Vector2(Smooth(0.5f - soft, 0.5f + soft, Frac(q.x)), Smooth(0.5f - soft, 0.5f + soft, Frac(q.y)));
            home = Floor(q);
            lo = 0;
            hi = 1;
        }

        float cellPix = s.cellPixels;
        var over = Vector4.zero;
        for (int y = lo; y <= hi; y++)
        for (int x = lo; x <= hi; x++)
        {
            Vector2 c = home + new Vector2(x, y);
            Vector4 h = DecalHash(c + shift);
            if (!tile && h.x > amount) continue;
            float size = Mathf.Lerp(small, largest, h.w);
            if (size <= 1e-5f) continue;

            Vector2 local;
            float share = 1f;
            if (blendOn)
            {
                share = (x == 0 ? 1f - blend.x : blend.x) * (y == 0 ? 1f - blend.y : blend.y);
                if (share < 1e-4f) continue;
                local = new Vector2(Frac(uv.x / spacing), Frac(uv.y / spacing));
            }
            else if (tile)
            {
                local = new Vector2(Mathf.Clamp01(uv.x / spacing - c.x), Mathf.Clamp01(uv.y / spacing - c.y));
            }
            else
            {
                Vector2 centre = (c + new Vector2(h.y, h.z)) * spacing;
                local = (uv - centre) / size + new Vector2(0.5f, 0.5f);
                if (local.x < 0f || local.y < 0f || local.x > 1f || local.y > 1f) continue;
            }

            Vector4 h2 = DecalHash(c + shift + new Vector2(19.19f, 19.19f));
            int count = layer.picks.Length;
            int at = Mathf.Min(Mathf.FloorToInt(h2.x * count), count - 1);
            float slot = Mathf.Min(layer.picks[Mathf.Clamp(at, 0, count - 1)], s.held - 1);

            if (h2.y < layer.rotation)
            {
                int turns = Mathf.Min(1 + Mathf.FloorToInt(h2.z * 3f), 3);
                local = turns == 1 ? new Vector2(local.y, 1f - local.x)
                      : turns == 2 ? Vector2.one - local
                                   : new Vector2(1f - local.y, local.x);
            }
            var cell = new Vector2(slot % s.columns, Mathf.Floor(slot / s.columns));

            // A tile reads only its drawing, never the padding round it (the shader's inset at mip 0).
            if (tile)
            {
                float inset = Mathf.Ceil(StoneDecalPadding) + 0.5f;
                local = (new Vector2(inset, inset) + local * (cellPix - 2f * inset)) / cellPix;
            }

            Vector2 sheetUV = new Vector2((cell.x + local.x) / s.columns, (cell.y + local.y) / s.rows);
            Color mark = SampleClamped(s.sheet, s.sheetWidth, s.sheetHeight, sheetUV);

            if (blendOn)
            {
                over += share * new Vector4(mark.r * mark.a, mark.g * mark.a, mark.b * mark.a, mark.a);
                continue;
            }
            over = new Vector4(mark.r * mark.a + over.x * (1f - mark.a),
                               mark.g * mark.a + over.y * (1f - mark.a),
                               mark.b * mark.a + over.z * (1f - mark.a),
                               mark.a + over.w * (1f - mark.a));
        }
        return over;
    }

    static Color SampleClamped(Color[] px, int width, int height, Vector2 uv)
    {
        float x = uv.x * width - 0.5f, y = uv.y * height - 0.5f;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        int xa = Mathf.Clamp(x0, 0, width - 1), xb = Mathf.Clamp(x0 + 1, 0, width - 1);
        int ya = Mathf.Clamp(y0, 0, height - 1), yb = Mathf.Clamp(y0 + 1, 0, height - 1);
        Color bottom = Color.LerpUnclamped(px[ya * width + xa], px[ya * width + xb], fx);
        Color top = Color.LerpUnclamped(px[yb * width + xa], px[yb * width + xb], fx);
        return Color.LerpUnclamped(bottom, top, fy);
    }

    static float Frac(float v) => v - Mathf.Floor(v);
    static Vector2 Floor(Vector2 v) => new Vector2(Mathf.Floor(v.x), Mathf.Floor(v.y));
    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }
    static float FMod(float a, float b) => a % b;   // HLSL fmod: the sign of a

    // RiverRunDecalHash.
    static Vector4 DecalHash(Vector2 c)
    {
        float px = Frac(c.x * 0.1031f), py = Frac(c.y * 0.1030f), pz = Frac(c.x * 0.0973f), pw = Frac(c.y * 0.1099f);
        float d = px * (pw + 33.33f) + py * (pz + 33.33f) + pz * (px + 33.33f) + pw * (py + 33.33f);
        px += d; py += d; pz += d; pw += d;
        return new Vector4(Frac((px + py) * pz), Frac((px + pz) * py), Frac((py + pz) * pw), Frac((pz + pw) * px));
    }

    // RiverRunNoiseDir.
    static Vector2 StoneNoiseDir(Vector2 p)
    {
        p = new Vector2(FMod(p.x, 289f), FMod(p.y, 289f));
        float x = FMod((34f * p.x + 1f) * p.x, 289f) + p.y;
        x = FMod((34f * x + 1f) * x, 289f);
        x = Frac(x / 41f) * 2f - 1f;
        var d = new Vector2(x - Mathf.Floor(x + 0.5f), Mathf.Abs(x) - 0.5f);
        float m = d.magnitude;
        return m > 1e-20f ? d / m : Vector2.zero;
    }

    // RiverRunGradientNoise: about zero.
    static float StoneNoise(Vector2 p)
    {
        Vector2 ip = Floor(p);
        Vector2 fp = p - ip;
        float d00 = Vector2.Dot(StoneNoiseDir(ip), fp);
        float d01 = Vector2.Dot(StoneNoiseDir(ip + new Vector2(0f, 1f)), fp - new Vector2(0f, 1f));
        float d10 = Vector2.Dot(StoneNoiseDir(ip + new Vector2(1f, 0f)), fp - new Vector2(1f, 0f));
        float d11 = Vector2.Dot(StoneNoiseDir(ip + new Vector2(1f, 1f)), fp - new Vector2(1f, 1f));
        fp = new Vector2(Fade(fp.x), Fade(fp.y));
        return Mathf.LerpUnclamped(Mathf.LerpUnclamped(d00, d10, fp.x), Mathf.LerpUnclamped(d01, d11, fp.x), fp.y);
    }

    // ─────────────────────────────────────────── Bake: Tiled Texture

    class TiledBake
    {
        public Color32[] pixels;
        public int width, height;
        public float invTile, cos, sin, opacity;
    }

    TiledBake TiledOf(ModelTexturingData.Fill g)
    {
        if (!g.tiledOn || g.tiledTexture == null || g.tileOpacity <= 0f) return null;
        var image = DecalImageOf(g.tiledTexture);
        if (image == null || image.width < 1 || image.height < 1) return null;
        float repeats = g.tileScale > 0f ? g.tileScale : 4f;
        float angle = g.tileRotation * Mathf.Deg2Rad;
        return new TiledBake
        {
            pixels = image.pixels,
            width = image.width,
            height = image.height,
            invTile = repeats / _noiseSpan,
            cos = Mathf.Cos(angle),
            sin = Mathf.Sin(angle),
            opacity = Mathf.Clamp01(g.tileOpacity),
        };
    }

    // The tiled image over colour, from the three sides of the rest pose, mixed by how much the face
    // looks along each. Laid like the decals: the image's own alpha × Opacity.
    static Color TiledOver(TiledBake t, Color colour, Vector3 rp, Vector3 weights)
    {
        Vector4 sum = Vector4.zero;
        for (int plane = 0; plane < 3; plane++)
        {
            float w = weights[plane];
            if (w <= 0f) continue;
            Vector2 uv = OnPlane(rp, plane) * t.invTile;
            uv = new Vector2(uv.x * t.cos - uv.y * t.sin, uv.x * t.sin + uv.y * t.cos);
            Color c = SampleRepeat(t, uv);
            sum += w * new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
        }
        if (sum.w <= 1e-6f) return colour;
        var image = new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w);
        float alpha = colour.a;
        colour = Color.Lerp(colour, image, image.a * t.opacity);
        colour.a = alpha;
        return colour;
    }

    static Color SampleRepeat(TiledBake t, Vector2 uv)
    {
        float x = Frac(uv.x) * t.width - 0.5f, y = Frac(uv.y) * t.height - 0.5f;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        int xa = ((x0 % t.width) + t.width) % t.width, xb = (xa + 1) % t.width;
        int ya = ((y0 % t.height) + t.height) % t.height, yb = (ya + 1) % t.height;
        Color bottom = Color.LerpUnclamped(t.pixels[ya * t.width + xa], t.pixels[ya * t.width + xb], fx);
        Color top = Color.LerpUnclamped(t.pixels[yb * t.width + xa], t.pixels[yb * t.width + xb], fx);
        return Color.LerpUnclamped(bottom, top, fy);
    }

    // ─────────────────────────────────────────── Window: NomKabar Stone + Tiled Texture

    // The NomKabar Stone box and, while ticked, its stone type, preset and Scaling. True while ticked
    // (Colour Fill is hidden then: the stone takes its place).
    bool DrawStone(ModelTexturingData.Fill g)
    {
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.Toggle(new GUIContent("NomKabar Stone",
            "Bakes one of the NomKabar Structure Material Tuner's stone types onto this group instead of its Colour Fill — colour/gradient, grain and stone decals, laid off the model itself."), g.stoneOn);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Group NomKabar Stone");
            g.stoneOn = on;
            if (on && g.stoneSource == null) g.stoneSource = DefaultStoneSource();
            if (on && g.stoneScaling <= 0f) g.stoneScaling = 1f;
            MarkChanged();
        }
        if (!g.stoneOn) return false;

        EditorGUI.indentLevel++;
        var settings = g.stoneSource != null ? g.stoneSource.runShading : null;
        settings?.EnsureStoneTypes();
        int count = settings != null ? settings.stoneTypes.Count : RiverRunShadingSettings.FixedStoneTypes;
        var labels = new string[count];
        for (int i = 0; i < count; i++) labels[i] = "Stone " + RiverRunShadingSettings.StoneLetter(i);

        EditorGUI.BeginChangeCheck();
        int type = EditorGUILayout.Popup("Stone Type", Mathf.Clamp(g.stoneType, 0, count - 1), labels);
        var source = (LevelSelectRiverStructurePreset)EditorGUILayout.ObjectField(new GUIContent("Stone Preset",
            "The NomKabar structure preset whose stone types are read."), g.stoneSource, typeof(LevelSelectRiverStructurePreset), false);
        float scaling = EditorGUILayout.FloatField(new GUIContent("Scaling",
            "Multiplies every size the stone type has — grain, decal spacing and decal sizes — in the model's own units."), g.stoneScaling);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Group NomKabar Stone");
            g.stoneType = type;
            g.stoneSource = source;
            g.stoneScaling = Mathf.Max(0.0001f, scaling);
            MarkChanged();
        }
        if (g.stoneSource == null)
            EditorGUILayout.HelpBox("No NomKabar structure preset — the group bakes as its Colour Fill.", MessageType.Warning);
        EditorGUI.indentLevel--;
        return true;
    }

    void DrawTiled(ModelTexturingData.Fill g)
    {
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.Toggle(new GUIContent("Tiled Texture",
            "An image repeated over the group's faces, over the colour and noise, under the gradients and decals."), g.tiledOn);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Group Tiled Texture");
            g.tiledOn = on;
            if (on && g.tileScale <= 0f) { g.tileScale = 4f; g.tileOpacity = 1f; }
            MarkChanged();
        }
        if (!g.tiledOn) return;

        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        var texture = (Texture2D)EditorGUILayout.ObjectField("Texture", g.tiledTexture, typeof(Texture2D), false);
        float scale = EditorGUILayout.FloatField(new GUIContent("Tile Scale",
            "How many times the image repeats across the model's longest side."), g.tileScale);
        float rotation = EditorGUILayout.Slider("Rotation", g.tileRotation, -180f, 180f);
        float opacity = EditorGUILayout.Slider("Opacity", g.tileOpacity, 0f, 1f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Group Tiled Texture");
            g.tiledTexture = texture;
            g.tileScale = Mathf.Max(0.01f, scale);
            g.tileRotation = rotation;
            g.tileOpacity = opacity;
            MarkChanged();
        }
        EditorGUI.indentLevel--;
    }

    // ─────────────────────────────────────────── Window: Group Presets

    void DrawGroupPresetRow(ModelTexturingData.Fill g)
    {
        EditorGUILayout.BeginHorizontal();
        var picked = LevelSelectRiverPresetLibrary.DrawPicker(new GUIContent("Preset",
            "Linked: saving the preset hands its values to every group using it."), g.preset, GroupPresetFolder);
        var dropped = (ModelTexturingGroupPreset)EditorGUILayout.ObjectField(g.preset, typeof(ModelTexturingGroupPreset), false, GUILayout.Width(150));
        EditorGUILayout.EndHorizontal();
        if (picked != g.preset) LinkGroupPreset(g, picked);
        else if (dropped != g.preset) LinkGroupPreset(g, dropped);

        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(EditorGUI.indentLevel * 15f);
        using (new EditorGUI.DisabledScope(g.preset == null))
        {
            if (GUILayout.Button("Load")) LinkGroupPreset(g, g.preset);
            if (GUILayout.Button("Save")) SaveGroupPreset(g);
        }
        if (GUILayout.Button("Save as New")) SaveGroupPresetAsNew(g);
        EditorGUILayout.EndHorizontal();
    }

    // Links the group to the preset and takes its values (null unlinks and keeps the group as it is).
    void LinkGroupPreset(ModelTexturingData.Fill g, ModelTexturingGroupPreset preset)
    {
        Undo.RecordObject(_data, preset != null ? "Load group preset" : "Unlink group preset");
        g.preset = preset;
        if (preset != null && preset.look != null)
        {
            g.CopyLookFrom(preset.look);
            g.presetVersion = preset.version;
            SetTransparency(g, g.colour.a);
        }
        MarkChanged();
    }

    void SaveGroupPreset(ModelTexturingData.Fill g)
    {
        var preset = g.preset;
        if (preset == null) return;
        string changes = TunerSaveChanges.Describe(preset, p => { p.look ??= new ModelTexturingData.Fill(); p.look.CopyLookFrom(g); });
        if (!EditorUtility.DisplayDialog("Save Group Preset",
                $"Overwrite {preset.name} with group '{g.name}'s settings? Every group linked to it takes them.\n\n{changes}",
                "Save", "Cancel"))
            return;
        Undo.RecordObject(preset, "Save group preset");
        preset.look ??= new ModelTexturingData.Fill();
        preset.look.CopyLookFrom(g);
        preset.look.name = "Look";
        preset.version++;
        EditorUtility.SetDirty(preset);
        AssetDatabase.SaveAssetIfDirty(preset);
        Undo.RecordObject(_data, "Save group preset");
        g.presetVersion = preset.version;
        EditorUtility.SetDirty(_data);
        Debug.Log($"[ModelTexturingTool] Saved to {preset.name}");
        SyncLinkedGroups();
    }

    void SaveGroupPresetAsNew(ModelTexturingData.Fill g)
    {
        LevelSelectRiverPresetLibrary.EnsureFolder(GroupPresetFolder);
        string path = EditorUtility.SaveFilePanelInProject("Save Group Preset as New",
            string.IsNullOrWhiteSpace(g.name) ? "Group" : g.name.Trim(), "asset", "Name the group preset.", GroupPresetFolder);
        if (string.IsNullOrEmpty(path)) return;
        var preset = CreateInstance<ModelTexturingGroupPreset>();
        preset.look = new ModelTexturingData.Fill { name = "Look" };
        preset.look.CopyLookFrom(g);
        preset.version = 1;
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();
        Undo.RecordObject(_data, "Save group preset as new");
        g.preset = preset;
        g.presetVersion = preset.version;
        MarkChanged();
        Debug.Log($"[ModelTexturingTool] Saved to {preset.name}");
    }

    // Every linked group whose preset has been saved since it last took it takes it again.
    void SyncLinkedGroups()
    {
        if (_data == null) return;
        List<ModelTexturingData.Fill> took = null;
        foreach (var g in _data.fills)
        {
            if (g.preset == null || g.preset.look == null || g.presetVersion == g.preset.version) continue;
            if (took == null) { Undo.RecordObject(_data, "Take group preset"); took = new List<ModelTexturingData.Fill>(); }
            g.CopyLookFrom(g.preset.look);
            g.presetVersion = g.preset.version;
            took.Add(g);
        }
        if (took == null) return;
        foreach (var g in took) SetTransparency(g, g.colour.a);
        MarkChanged();
    }
}
