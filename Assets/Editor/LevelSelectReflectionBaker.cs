using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Bakes what the water reflects: the world seen from straight above, as two maps laid over the
/// whole level — how high the first thing below each texel stands, and how that thing is shaded.
/// The world never moves, so this is done once, on the Bake Reflections button.
///
/// The water does the rest every frame (<c>LevelSelectReflection.hlsl</c>): from each water pixel
/// it sends the camera's line of sight on, bounced off the surface, and steps it through the height
/// map until it goes under something. The shade there is what the pixel shows. So the reflection
/// stays right however the camera turns, with no second camera drawing the world.
///
/// Shade: two numbers per texel, kept apart so the window's sliders stay live — how squarely the
/// surface faces the light (the same half lambert the runs and hills are lit by, 1 square on,
/// 0.5 side on, 0 turned away), and whether the light reaches it (a ray to the light, against the
/// same world).
///
/// Colour: the tops as their own shaders paint them (stone types, landscape paint, the green on a
/// hill), drawn looking straight down under the level's own light, shadows and gradients
/// (TakePictures). The water darkens it by the shade as much as Light Facing and Shadow Darkness
/// say. What is below a gap is drawn the same way, from just under the overhang over it, with the
/// world above cut away (TakeBelowPictures). Where no picture drew it, it keeps the rays' colour:
/// its material's main texture, read at the spot's UV, times the material's main colour, times the
/// mesh's vertex colour where it has one.
///
/// Sides: the level drawn looking sideways from 4 ways, each way cut into slices of distance
/// (TakeSidePictures), so a wall's side reflects its own colours — the slice it stands in, from
/// the way that faces it — rather than its top's.
///
/// What is in it: the same world as the shadows (<see cref="LevelSelectShadowBaker.WorldRenderers"/>,
/// the Water layer left out), and nothing drawn with the two water shaders, which are what does
/// the reflecting. A wall's side takes the shade of its top (its colour is its own).
///
/// Under things: each texel's ray goes on through the first thing it meets to the open air below
/// it, and keeps that thing's underside (its height and shade — its colour is the top's) and the top
/// of what stands below the gap (height, shade, colour). So the water sees under a pipe, a bridge or
/// an arch, and their reflections slide away from them as the camera moves, rather than standing
/// straight under them as though they were solid to the ground. Only the first gap is kept: what is
/// below it counts as solid all the way down.
/// </summary>
public static class LevelSelectReflectionBaker
{
    /// <summary>The Reflection Map Size choices, texels along each side of the maps.</summary>
    public static readonly int[] Sizes = { 1024, 2048, 4096 };

    /// <summary>The light's Reflection Map Size, or the nearest choice to it.</summary>
    public static int SizeOf(LevelSelectLight light)
    {
        int best = Sizes[0];
        foreach (int s in Sizes)
            if (Mathf.Abs(s - light.reflectionMapSize) < Mathf.Abs(best - light.reflectionMapSize)) best = s;
        return best;
    }

    /// <summary>The height stored where there is nothing at all below — lower than anything, so
    /// never reflected. LevelSelectReflection.hlsl reads it as "nothing" below LSREFLECT_NOTHING.</summary>
    public const float Nothing = -1e9f;

    // The shaders that ARE the water. Anything drawn with them is the reflecting surface, not
    // part of what it reflects — the wave water sits outside the Water layer.
    private static readonly string[] WaterShaders =
    {
        "Shader Graphs/BranchWaterShader",
        "Shader Graphs/Circular Wave Displacement",
    };

    private const string Folder = "Assets/Prefab/LevelSelectPrefabs/Generated";

    // The world's edge is pushed out by this much, so the banks right at its rim still reflect.
    private const float Margin = 2f;

    // How far the ray to the light starts off the surface, so it does not meet the surface itself.
    private const float LightRayLift = 0.01f;

    private const int BatchRows = 128;
    private const string Title  = "Bake Reflections";

    public static bool Bake(LevelSelectLight light)
    {
        if (light == null) return false;

        var scene   = light.gameObject.scene;
        var casters = FindWorld(scene, out string summary, out int waterLeftOut, out Bounds world);
        if (casters.Count == 0)
        {
            Debug.LogWarning("[LevelSelectReflection] Nothing to reflect — the scene has no drawn mesh " +
                             "outside the water. No reflection maps baked.");
            return false;
        }

        int     size  = SizeOf(light);
        float   width = Mathf.Max(world.size.x, world.size.z) + Margin * 2f;
        var     min   = new Vector2(world.center.x - width * 0.5f, world.center.z - width * 0.5f);
        float   top   = world.max.y + 1f;
        float   drop  = world.size.y + 2f;
        Vector3 from  = light.transform.position;

        Baked baked;

        var preview  = EditorSceneManager.NewPreviewScene();
        var meshes   = new List<Mesh>();
        var looks    = new SurfaceLooks();
        try
        {
            var physics = preview.GetPhysicsScene();
            if (!physics.IsValid() || physics == Physics.defaultPhysicsScene)
            {
                Debug.LogError("[LevelSelectReflection] The preview scene has no physics of its own, so " +
                               "the rays would hit the open scene's colliders. No reflection maps baked.");
                return false;
            }

            var surfaces = BuildSurfaces(casters, preview, meshes);
            if (!CastRays(physics, size, min, width / size, top, drop, from, surfaces, looks,
                          out baked))
                return false;   // cancelled
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            EditorSceneManager.ClosePreviewScene(preview);
            foreach (var m in meshes) Object.DestroyImmediate(m);
        }

        // The tops' colours as their own shaders paint them under the level's light (the green on a
        // hill, the stone's gradients), not only the material's main colour and texture the rays
        // read; then what is below the gaps, the same way with the world above each gap cut away;
        // then the sides, looking sideways.
        var sides = TakePictures(casters, min, width, top, drop, size, baked);

        var heightMap      = SaveHeights(scene, baked.heights, size);
        var shadeMap       = SaveShade(scene, baked.shade, size);
        var colourMap      = SaveColour(scene, "Colour", baked.colour, size);
        var gapMap         = SaveGaps(scene, baked.gaps, size);
        var underShadeMap  = SaveUnderShade(scene, baked.underShade, size);
        var belowColourMap = SaveColour(scene, "BelowColour", baked.belowColour, size);
        var highestMap     = SaveHighest(scene, Highest(baked.heights, size, out int blocks, out float highestOfAll), blocks);
        Texture2D facingMap;
        EditorUtility.DisplayProgressBar(Title, "Working out which way the sides face…", 0.98f);
        try     { facingMap = SaveFacing(scene, FaceTurns(baked.heights, size, width / size, top - drop), size); }
        finally { EditorUtility.ClearProgressBar(); }
        AssetDatabase.SaveAssets();
        EditorUtility.DisplayProgressBar(Title, "Saving the sides…", 0.99f);
        Texture2DArray sideMap;
        try     { sideMap = SaveSides(scene, sides); }
        finally { EditorUtility.ClearProgressBar(); }

        Undo.RecordObject(light, Title);
        light.reflectionHeightMap      = heightMap;
        light.reflectionShadeMap       = shadeMap;
        light.reflectionColourMap      = colourMap;
        light.reflectionGapMap         = gapMap;
        light.reflectionUnderShadeMap  = underShadeMap;
        light.reflectionBelowColourMap = belowColourMap;
        light.reflectionSideMap        = sideMap;
        light.reflectionFacingMap      = facingMap;
        light.reflectionHighestMap     = highestMap;
        light.reflectionHighestParams  = new Vector4(HighestBlock, blocks, highestOfAll, 1f);
        light.reflectionSideParams    = sideMap != null
                                       ? new Vector4(SliceDepth, sides.slices, sides.bottom, sides.tall)
                                       : Vector4.zero;
        light.reflectionRect      = new Vector4(min.x, min.y, width, size);
        light.reflectionBakedFrom = from;
        EditorUtility.SetDirty(light);
        EditorSceneManager.MarkSceneDirty(scene);

        LevelSelectLight.Push();
        SceneView.RepaintAll();

        Debug.Log($"[LevelSelectReflection] Baked {size}×{size} over {width:0.#} m " +
                  $"({width / size * 100f:0.#} cm a texel), lit from {from} — {casters.Count} meshes ({summary})" +
                  (waterLeftOut > 0 ? $", {waterLeftOut} drawn as water left out" : "") +
                  $". Colour from {looks.Summary}. Saved to {AssetDatabase.GetAssetPath(heightMap)}, " +
                  $"{AssetDatabase.GetAssetPath(shadeMap)}, {AssetDatabase.GetAssetPath(colourMap)}, " +
                  $"{AssetDatabase.GetAssetPath(gapMap)}, {AssetDatabase.GetAssetPath(underShadeMap)} and " +
                  $"{AssetDatabase.GetAssetPath(belowColourMap)}, facing {AssetDatabase.GetAssetPath(facingMap)}, " +
                  $"highest ({blocks}×{blocks} blocks, highest top {highestOfAll:0.##}) {AssetDatabase.GetAssetPath(highestMap)}" +
                  (sideMap != null ? $", sides ({sideMap.depth} pictures {sideMap.width}×{sideMap.height}) " +
                                     $"to {AssetDatabase.GetAssetPath(sideMap)}." : "; no side pictures."),
                  heightMap);
        return true;
    }

    // ─────────────────────────────────────────────────────────────
    // WHAT EACH MESH IS COLOURED
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// One mesh of the world, copied into the bake's own physics: its renderer's materials, and the
    /// copy's triangles, UVs and vertex colours, so a ray landing on it can say what colour it met.
    /// </summary>
    private sealed class Surface
    {
        public Material[] materials;
        public int[]      triangles;
        public Vector2[]  uvs;       // null when the mesh has none
        public Color[]    colours;   // null when the mesh has none
        // Where each submesh's triangles end in the copy, and which submesh (so which material) it is.
        public int[]      submeshEnd;
        public int[]      submeshIndex;

        public Material MaterialOf(int triangle)
        {
            if (materials == null || materials.Length == 0) return null;
            for (int i = 0; i < submeshEnd.Length; i++)
                if (triangle < submeshEnd[i])
                    return materials[Mathf.Min(submeshIndex[i], materials.Length - 1)];
            return materials[materials.Length - 1];
        }
    }

    /// <summary>
    /// The world's meshes as colliders in the preview scene — as the shadow bake's
    /// <see cref="LevelSelectShadowBaker.BuildColliders"/> does, but each keeping hold of what it is
    /// coloured, which a merged copy would lose.
    /// </summary>
    private static Dictionary<Collider, Surface> BuildSurfaces(List<(Mesh mesh, Matrix4x4 toWorld, Renderer renderer)> casters,
                                                              Scene preview, List<Mesh> made)
    {
        var surfaces = new Dictionary<Collider, Surface>();
        int skipped  = 0;
        for (int i = 0; i < casters.Count; i++)
        {
            if (i % 16 == 0)
                EditorUtility.DisplayProgressBar(Title, "Copying the world's meshes…", (float)i / casters.Count * 0.1f);

            var (mesh, toWorld, renderer) = casters[i];
            var parts = new List<CombineInstance>();
            var ends  = new List<int>();
            var subs  = new List<int>();
            int count = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = toWorld });
                count += (int)(mesh.GetIndexCount(s) / 3);
                ends.Add(count);
                subs.Add(s);
            }
            if (parts.Count == 0) continue;

            var world = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            try
            {
                world.CombineMeshes(parts.ToArray(), true, true);
            }
            catch (System.Exception)
            {
                Object.DestroyImmediate(world);
                skipped++;
                continue;
            }
            made.Add(world);

            var go = new GameObject("ReflectionSurface") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, preview);
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = world;

            var uvs     = world.uv;
            var colours = world.colors;
            surfaces[collider] = new Surface
            {
                materials    = renderer.sharedMaterials,
                triangles    = world.triangles,
                uvs          = uvs != null && uvs.Length == world.vertexCount ? uvs : null,
                colours      = colours != null && colours.Length == world.vertexCount ? colours : null,
                submeshEnd   = ends.ToArray(),
                submeshIndex = subs.ToArray(),
            };
        }

        if (skipped > 0)
            Debug.LogWarning($"[LevelSelectReflection] {skipped} meshes could not be read and are not reflected.");
        return surfaces;
    }

    /// <summary>
    /// The colours of the materials met, read once each: the main texture copied back off the GPU
    /// (most textures can't be read straight off the asset), its tiling, and the main colour.
    /// </summary>
    private sealed class SurfaceLooks
    {
        // Textures bigger than this are read back smaller — the reflection is blurred and far
        // coarser than any texture anyway.
        private const int MaxRead = 1024;

        private sealed class Look
        {
            public Color     colour = Color.white;   // gamma, as authored
            public Color32[] pixels;                 // gamma; null for no texture
            public int       width, height;
            public bool      repeatU, repeatV;
            public Vector2   scale = Vector2.one, offset;
        }

        private readonly Dictionary<Material, Look> _looks    = new Dictionary<Material, Look>();
        private readonly Dictionary<Texture, (Color32[] pixels, int w, int h)> _read =
            new Dictionary<Texture, (Color32[], int, int)>();
        private int _textured, _plain;

        public string Summary => $"{_textured} textured and {_plain} plain materials";

        /// <summary>The colour at <paramref name="uv"/> on a face drawn with <paramref name="m"/>, gamma.</summary>
        public Color At(Material m, Vector2 uv)
        {
            if (m == null) return Color.white;
            if (!_looks.TryGetValue(m, out var look)) _looks[m] = look = Read(m);

            Color c = look.colour;
            if (look.pixels == null) return c;

            float u = uv.x * look.scale.x + look.offset.x;
            float v = uv.y * look.scale.y + look.offset.y;
            u = look.repeatU ? u - Mathf.Floor(u) : Mathf.Clamp01(u);
            v = look.repeatV ? v - Mathf.Floor(v) : Mathf.Clamp01(v);
            int x = Mathf.Min((int)(u * look.width),  look.width  - 1);
            int y = Mathf.Min((int)(v * look.height), look.height - 1);
            Color32 p = look.pixels[y * look.width + x];
            return new Color(c.r * p.r / 255f, c.g * p.g / 255f, c.b * p.b / 255f, 1f);
        }

        private Look Read(Material m)
        {
            var look   = new Look();
            var shader = m.shader;

            string colourName = MainProperty(shader, ShaderPropertyType.Color, ShaderPropertyFlags.MainColor,
                                             "_BaseColor", "_Color");
            if (colourName != null) { look.colour = m.GetColor(colourName); look.colour.a = 1f; }

            string textureName = MainProperty(shader, ShaderPropertyType.Texture, ShaderPropertyFlags.MainTexture,
                                              "_BaseMap", "_MainTex");
            var texture = textureName != null ? m.GetTexture(textureName) : null;
            if (texture != null && texture.dimension == TextureDimension.Tex2D)
            {
                var (pixels, w, h) = ReadBack(texture);
                look.pixels  = pixels;
                look.width   = w;
                look.height  = h;
                look.repeatU = texture.wrapModeU != TextureWrapMode.Clamp;
                look.repeatV = texture.wrapModeV != TextureWrapMode.Clamp;
                look.scale   = m.GetTextureScale(textureName);
                look.offset  = m.GetTextureOffset(textureName);
                _textured++;
            }
            else _plain++;
            // TEMP [ReflColour] debug: what the bake reads off each material for the Colour map.
            Debug.Log($"[ReflColour] '{m.name}' shader '{shader.name}' colour {colourName ?? "none"} = " +
                      $"{look.colour} texture {textureName ?? "none"} = " +
                      $"{(texture != null ? texture.name : "null")}");
            return look;
        }

        /// <summary>
        /// The shader's main colour or texture: the one it marks as main, else the usual names, else
        /// the first of that kind (never a normal map) — null if it has none.
        /// </summary>
        private static string MainProperty(Shader shader, ShaderPropertyType type, ShaderPropertyFlags main,
                                           params string[] usual)
        {
            int n = shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
                if (shader.GetPropertyType(i) == type && (shader.GetPropertyFlags(i) & main) != 0)
                    return shader.GetPropertyName(i);

            foreach (var name in usual)
                for (int i = 0; i < n; i++)
                    if (shader.GetPropertyType(i) == type && shader.GetPropertyName(i) == name)
                        return name;

            for (int i = 0; i < n; i++)
            {
                if (shader.GetPropertyType(i) != type) continue;
                if (type == ShaderPropertyType.Texture &&
                    ((shader.GetPropertyFlags(i) & ShaderPropertyFlags.Normal) != 0 ||
                     shader.GetPropertyTextureDimension(i) != TextureDimension.Tex2D))
                    continue;
                return shader.GetPropertyName(i);
            }
            return null;
        }

        // Drawn into an sRGB render texture and read back, so the bytes come out in gamma whatever
        // the texture's own import settings.
        private (Color32[] pixels, int w, int h) ReadBack(Texture texture)
        {
            if (_read.TryGetValue(texture, out var done)) return done;

            int w = texture.width, h = texture.height;
            float shrink = Mathf.Min(1f, (float)MaxRead / Mathf.Max(w, h));
            w = Mathf.Max(1, Mathf.RoundToInt(w * shrink));
            h = Mathf.Max(1, Mathf.RoundToInt(h * shrink));

            var rt  = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var was = RenderTexture.active;
            var cpu = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            try
            {
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                cpu.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                done = (cpu.GetPixels32(), w, h);
            }
            finally
            {
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(cpu);
            }
            _read[texture] = done;
            return done;
        }
    }

    /// <summary>
    /// What colour a downward ray met: the material's look at the spot's UV, times the vertex colour
    /// there. White where it can't tell.
    /// </summary>
    private static Color ColourAt(RaycastHit hit, Dictionary<Collider, Surface> surfaces, SurfaceLooks looks)
    {
        if (hit.collider == null || !surfaces.TryGetValue(hit.collider, out var s)) return Color.white;

        int tri = hit.triangleIndex;
        if (tri < 0 || tri * 3 + 2 >= s.triangles.Length) return looks.At(s.MaterialOf(0), Vector2.zero);

        int     a = s.triangles[tri * 3], b = s.triangles[tri * 3 + 1], c = s.triangles[tri * 3 + 2];
        Vector3 w = hit.barycentricCoordinate;

        Vector2 uv = s.uvs != null ? s.uvs[a] * w.x + s.uvs[b] * w.y + s.uvs[c] * w.z : Vector2.zero;
        Color colour = looks.At(s.MaterialOf(tri), uv);
        if (s.colours != null)
        {
            Color v = s.colours[a] * w.x + s.colours[b] * w.y + s.colours[c] * w.z;
            colour = new Color(colour.r * v.r, colour.g * v.g, colour.b * v.b, 1f);
        }
        return colour;
    }

    /// <summary>
    /// The shadow bake's world, less anything drawn with a water shader, and the box round all of it.
    /// </summary>
    private static List<(Mesh mesh, Matrix4x4 toWorld, Renderer renderer)> FindWorld(Scene scene, out string summary,
                                                                                    out int waterLeftOut, out Bounds world)
    {
        var casters = new List<(Mesh, Matrix4x4, Renderer)>();
        var counts  = new Dictionary<string, int>();
        var order   = new List<string>();
        int water   = LayerMask.NameToLayer("Water");
        waterLeftOut = 0;
        world = default;
        bool any = false;

        foreach (var (group, r) in LevelSelectShadowBaker.WorldRenderers(scene))
        {
            if (!r.enabled) continue;
            if (water >= 0 && r.gameObject.layer == water) continue;
            if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
            if (DrawnAsWater(r)) { waterLeftOut++; continue; }

            casters.Add((mf.sharedMesh, r.localToWorldMatrix, r));
            if (any) world.Encapsulate(r.bounds); else { world = r.bounds; any = true; }

            if (!counts.ContainsKey(group)) { counts[group] = 0; order.Add(group); }
            counts[group]++;
        }

        summary = string.Join(", ", order.ConvertAll(g => $"{g} {counts[g]}"));
        return casters;
    }

    // ─────────────────────────────────────────────────────────────
    // THE COLOUR, FROM ABOVE
    // ─────────────────────────────────────────────────────────────

    private static readonly int LightStrengthId  = Shader.PropertyToID("_LevelSelectLightStrength");
    private static readonly int BoatLightId      = Shader.PropertyToID("_LevelSelectBoatLight");
    private static readonly int BoatSoftLightId  = Shader.PropertyToID("_LevelSelectBoatSoftLight");
    private static readonly int ShadowFromId     = Shader.PropertyToID("_LevelSelectShadowFrom");
    private static readonly int LightGradientsId = Shader.PropertyToID("_LevelSelectLightGradientsOn");
    private static readonly int ZoneGradientsId  = Shader.PropertyToID("_LightingZoneGradientParams");
    private static readonly int LampLightId      = Shader.PropertyToID("_RiverRunLampLight");
    private static readonly int CameraPosId      = Shader.PropertyToID("_WorldSpaceCameraPos");

    // Built on first use: ShaderTagId calls Shader.TagToID, which Unity refuses inside a
    // static initialiser reached from a ScriptableObject constructor (LevelSelectRiverTuner).
    private static ShaderTagId s_LightModeTag;
    private static bool        s_LightModeTagMade;
    private static ShaderTagId LightModeTag
    {
        get
        {
            if (!s_LightModeTagMade) { s_LightModeTag = new ShaderTagId("LightMode"); s_LightModeTagMade = true; }
            return s_LightModeTag;
        }
    }
    private static readonly string[]    ForwardModes = { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit" };

    /// <summary>
    /// The world drawn by its own shaders, as the level's light shows it — its Strength, baked
    /// shadows, Light and Shadow Gradients and River Glow — but without what hangs on where the
    /// camera or the boat is: no boat light, no Lighting Zone, no street lamps, no Distant Fade
    /// Planes. Only the world's own renderers are drawn, so the water, the boat and the fog are not
    /// in it. First looking straight down over the maps' square, one pixel a texel, written over
    /// <c>baked.colour</c>; then looking sideways, for the walls' sides (<see cref="TakeSidePictures"/>).
    /// </summary>
    private static SidePictures TakePictures(List<(Mesh mesh, Matrix4x4 toWorld, Renderer renderer)> casters,
                                             Vector2 min, float width, float top, float drop, int size, Baked baked)
    {
        EditorUtility.DisplayProgressBar(Title, "Taking the colours from above…", 0.9f);

        float   lampLight    = Shader.GetGlobalFloat(LampLightId);
        Vector4 zones        = Shader.GetGlobalVector(ZoneGradientsId);
        var     fadeOverride = DistantFadeSettings.Override;
        var     world        = DrawList(casters);
        try
        {
            // The light's own Strength, shadows and gradients — not a Lighting Zone's.
            LevelSelectLight.Push();
            Shader.SetGlobalVector(BoatLightId, Vector4.zero);
            Shader.SetGlobalVector(BoatSoftLightId, Vector4.zero);
            Shader.SetGlobalVector(ZoneGradientsId, Vector4.zero);
            Shader.SetGlobalFloat(LampLightId, 0f);
            // No Distant Fade at all, its Rising From The Bottom too: a plain null push still adds
            // that height fade at its defaults (white, full by y -43), which whitened everything
            // near the water.
            DistantFadeSettings.Override = NoFade();
            DistantFadeSettings.Push(null);

            bool flip = TakeTopPicture(world, min, width, top, drop, size, baked);
            TakeBelowPictures(world, min, width, top, drop, size, flip, baked);
            return TakeSidePictures(world, min, width, top, drop, size, baked);
        }
        finally
        {
            Shader.SetGlobalFloat(LampLightId, lampLight);
            Shader.SetGlobalVector(ZoneGradientsId, zones);
            DistantFadeSettings.Override = fadeOverride;
            LevelSelectLight.Push();   // the boat light and fade back
            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>
    /// A Distant Fade that does nothing: both planes at Opacity 0 and the height fade's Rising
    /// Picture clear (its alpha scales what it adds, grain included).
    /// </summary>
    private static DistantFadeSettings NoFade()
    {
        var clear = new Gradient();
        clear.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0f, 1f) });
        return new DistantFadeSettings
        {
            plane1            = new DistantFadePlane { opacity = 0f },
            plane2            = new DistantFadePlane { opacity = 0f },
            risingRamp        = clear,
            risingGrainAmount = 0f,
            risingScrollSpeed = 0f,
        };
    }

    /// <summary>A renderer to draw in the pictures, read once.</summary>
    private sealed class Drawn
    {
        public Renderer   renderer;
        public Material[] materials;
        public int        submeshes;
        public Bounds     bounds;
    }

    private static List<Drawn> DrawList(List<(Mesh mesh, Matrix4x4 toWorld, Renderer renderer)> casters)
    {
        var list = new List<Drawn>();
        var seen = new HashSet<Renderer>();
        foreach (var (mesh, _, r) in casters)
        {
            if (r == null || !seen.Add(r)) continue;
            list.Add(new Drawn
            {
                renderer  = r,
                materials = r.sharedMaterials,
                submeshes = Mathf.Max(mesh.subMeshCount, 1),
                bounds    = r.bounds,
            });
        }
        return list;
    }

    /// <summary>
    /// One picture of the world: looking from <paramref name="eye"/> along <paramref name="look"/>,
    /// <paramref name="halfW"/> × <paramref name="halfH"/> metres either side, out to
    /// <paramref name="far"/>, onto <paramref name="rt"/> and read back through <paramref name="into"/>
    /// (the same size). Only what meets <paramref name="keep"/> is drawn, when given. Rows run from
    /// the bottom of the picture up; <paramref name="clear"/> (alpha 0) where nothing was drawn.
    /// Nothing nearer the eye than its near plane (0.01) is drawn. The shaders see the camera at
    /// <paramref name="cameraAt"/> when given, else at the eye.
    /// </summary>
    private static Color32[] Draw(List<Drawn> world, Vector3 eye, Quaternion look, float halfW, float halfH,
                                  float far, RenderTexture rt, Texture2D into, Bounds? keep, Color clear,
                                  out int draws, Vector3? cameraAt = null)
    {
        var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, look, Vector3.one).inverse;
        var proj = Matrix4x4.Ortho(-halfW, halfW, -halfH, halfH, 0.01f, far);
        var cmd  = new CommandBuffer { name = "Reflection picture" };
        draws = 0;
        try
        {
            cmd.SetRenderTarget(rt);
            cmd.ClearRenderTarget(true, true, clear);
            // The projection goes in as it is: SetViewProjectionMatrices turns it into the GPU's own
            // form itself. Converting it first as well turned the depth back to front, so the
            // FARTHEST surface won each pixel (the ground under a spike, not its head).
            cmd.SetViewProjectionMatrices(view, proj);
            cmd.SetGlobalVector(CameraPosId, cameraAt ?? eye);
            foreach (var d in world)
            {
                if (keep.HasValue && !keep.Value.Intersects(d.bounds)) continue;
                for (int i = 0; i < d.materials.Length; i++)
                {
                    if (d.materials[i] == null) continue;
                    cmd.DrawRenderer(d.renderer, d.materials[i], Mathf.Min(i, d.submeshes - 1), ForwardPass(d.materials[i]));
                    draws++;
                }
            }
            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally
        {
            cmd.Release();
        }

        var was = RenderTexture.active;
        RenderTexture.active = rt;
        into.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
        into.Apply(false);
        RenderTexture.active = was;
        return into.GetPixels32();
    }

    /// <summary>
    /// Looking straight down over the maps' square, one pixel a texel: written over <c>baked.colour</c>.
    /// True if the picture came out upside down to the maps (its rows run down z).
    /// </summary>
    private static bool TakeTopPicture(List<Drawn> world, Vector2 min, float width, float top, float drop, int size,
                                       Baked baked)
    {
        var rt   = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var into = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
        try
        {
            rt.Create();
            // Looking down: screen right is +x, screen up is +z, as the maps run.
            float half = width * 0.5f;
            var   eye  = new Vector3(min.x + half, top + 1f, min.y + half);
            var pixels = Draw(world, eye, Quaternion.Euler(90f, 0f, 0f), half, half, drop + 2f, rt, into,
                              null, new Color(1f, 1f, 1f, 0f), out int draws);

            // Which way up: the way whose drawn pixels best match where the rays met something.
            int matchUp = 0, matchFlipped = 0, looked = 0;
            for (int y = 0; y < size; y += 4)
            for (int x = 0; x < size; x += 4)
            {
                bool met = baked.heights[y * size + x] > Nothing * 0.1f;
                if (met == pixels[y * size + x].a > 127)              matchUp++;
                if (met == pixels[(size - 1 - y) * size + x].a > 127) matchFlipped++;
                looked++;
            }
            bool flip = matchFlipped > matchUp;

            int fromAbove = 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int t = y * size + x;
                if (baked.heights[t] <= Nothing * 0.1f) continue;
                var p = pixels[(flip ? size - 1 - y : y) * size + x];
                if (p.a <= 127) continue;   // drawn by nothing here: keep the rays' colour
                baked.colour[t * 4]     = p.r;
                baked.colour[t * 4 + 1] = p.g;
                baked.colour[t * 4 + 2] = p.b;
                baked.colour[t * 4 + 3] = 255;
                fromAbove++;
            }

            // TEMP [ReflColour] debug: the picture itself, and how well it lined up.
            File.WriteAllBytes(Path.Combine(Application.dataPath, "../Logs/ReflColourCamera.png"), into.EncodeToPNG());
            Debug.Log($"[ReflColour] picture from above (lit): {world.Count} renderers, {draws} draws; " +
                      $"match up {matchUp}/{looked}, flipped {matchFlipped}/{looked} → flip {flip}; " +
                      $"{fromAbove} texels coloured from above.");
            return flip;
        }
        finally
        {
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(into);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // WHAT IS BELOW THE GAPS
    // ─────────────────────────────────────────────────────────────

    // The below pictures are taken a square of this many texels a side at a time.
    private const int BelowTile = 256;

    // How far, in metres, each cut the below pictures are taken under keeps off the underside above
    // the gap and the top below it, so neither is cut through.
    private const float BelowCutMargin = 0.01f;

    // Draw's near plane: the eye stands this far over the cut, so the near plane IS the cut.
    private const float NearPlane = 0.01f;

    /// <summary>
    /// What stands below the gap under an overhang (a spike's bell under its head, the bank under a
    /// pipe), drawn by its own shaders under the level's light, as <see cref="TakeTopPicture"/> draws
    /// the tops: written over <c>baked.belowColour</c>, where the rays could only read its material's
    /// main colour and texture — white for anything its shader paints, which the water showed as
    /// white fill under the spike heads. From above, the overhang hides it, so each picture has the
    /// world above a cut taken away: the camera stands just over the cut, a height inside the gap, and
    /// draws nothing nearer than its near plane. One square of <see cref="BelowTile"/> texels at a
    /// time; in each, as few cuts as there must be for every gap in it to have one, and each texel
    /// read from a picture whose cut is in its own gap. A gap too thin to cut inside keeps the rays'
    /// colour, and so does a texel the picture drew nothing at.
    /// </summary>
    private static void TakeBelowPictures(List<Drawn> world, Vector2 min, float width, float top, float drop,
                                          int size, bool flip, Baked baked)
    {
        float texel = width / size;
        float floor = top - drop;
        int   tile  = Mathf.Min(BelowTile, size);
        int   tiles = (size + tile - 1) / tile;

        // Each square's cuts first, so the progress bar knows how many pictures there are to take.
        var plans = new List<BelowPlan>();
        int pictures = 0, wanted = 0, tooThin = 0;
        var lows  = new List<float>();
        var highs = new List<float>();
        var ids   = new List<int>();
        for (int tz = 0; tz < tiles; tz++)
        for (int tx = 0; tx < tiles; tx++)
        {
            lows.Clear(); highs.Clear(); ids.Clear();
            int zEnd = Mathf.Min(size, (tz + 1) * tile), xEnd = Mathf.Min(size, (tx + 1) * tile);
            for (int y = tz * tile; y < zEnd; y++)
            for (int x = tx * tile; x < xEnd; x++)
            {
                int   t     = y * size + x;
                float under = baked.gaps[t * 2], below = baked.gaps[t * 2 + 1];
                if (under <= Nothing * 0.1f || below <= Nothing * 0.1f) continue;
                wanted++;
                float low = below + BelowCutMargin, high = under - BelowCutMargin;
                if (high <= low) { tooThin++; continue; }
                lows.Add(low); highs.Add(high); ids.Add(t);
            }
            if (ids.Count == 0) continue;

            // As few cuts as find every gap: going up the gaps by their tops, a new cut at the top of
            // the first gap the last cut is not inside. Each gap is read under the cut it was found
            // by, so each cut's texels come one after another.
            var order = new int[ids.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            System.Array.Sort(order, (a, b) => highs[a].CompareTo(highs[b]));
            var plan = new BelowPlan { tx = tx, tz = tz, texels = new int[ids.Count] };
            float last = float.NegativeInfinity;
            for (int k = 0; k < order.Length; k++)
            {
                int g = order[k];
                if (lows[g] > last)
                {
                    last = highs[g];
                    plan.cuts.Add(last);
                    plan.firsts.Add(k);
                }
                plan.texels[k] = ids[g];
            }
            plans.Add(plan);
            pictures += plan.cuts.Count;
        }
        if (pictures == 0) return;

        var rt   = new RenderTexture(tile, tile, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var into = new Texture2D(tile, tile, TextureFormat.RGBA32, false, false);
        // The shaders see the camera where the top picture's stood, so the below things are painted
        // as the tops beside them are.
        float half     = width * 0.5f;
        var   cameraAt = new Vector3(min.x + half, top + 1f, min.y + half);
        float halfTile = tile * texel * 0.5f;
        int   taken = 0, coloured = 0, missed = 0;
        try
        {
            rt.Create();
            foreach (var plan in plans)
            {
                var centre = new Vector2(min.x + plan.tx * tile * texel + halfTile, min.y + plan.tz * tile * texel + halfTile);
                for (int c = 0; c < plan.cuts.Count; c++)
                {
                    if (taken % 16 == 0)
                        EditorUtility.DisplayProgressBar(Title, $"Taking the colours under overhangs ({taken} of {pictures})…",
                                                         0.9f + 0.01f * taken / pictures);
                    float cut  = plan.cuts[c];
                    float deep = cut - floor + 2f;
                    var   eye  = new Vector3(centre.x, cut + NearPlane, centre.y);
                    var   keep = new Bounds(new Vector3(centre.x, cut - deep * 0.5f, centre.y),
                                            new Vector3(tile * texel, deep, tile * texel));
                    var pixels = Draw(world, eye, Quaternion.Euler(90f, 0f, 0f), halfTile, halfTile, deep, rt, into,
                                      keep, new Color(1f, 1f, 1f, 0f), out _, cameraAt);
                    taken++;

                    int end = c + 1 < plan.cuts.Count ? plan.firsts[c + 1] : plan.texels.Length;
                    for (int k = plan.firsts[c]; k < end; k++)
                    {
                        int t = plan.texels[k];
                        int x = t % size - plan.tx * tile;
                        int y = t / size - plan.tz * tile;
                        var p = pixels[(flip ? tile - 1 - y : y) * tile + x];
                        if (p.a <= 127) { missed++; continue; }   // drawn by nothing here: keep the rays' colour
                        baked.belowColour[t * 4]     = p.r;
                        baked.belowColour[t * 4 + 1] = p.g;
                        baked.belowColour[t * 4 + 2] = p.b;
                        baked.belowColour[t * 4 + 3] = 255;
                        coloured++;
                    }
                }
            }
        }
        finally
        {
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(into);
        }

        Debug.Log($"[LevelSelectReflection] Colours under overhangs: {taken} pictures over {plans.Count} squares of " +
                  $"{tile}×{tile} texels; {coloured} of the {wanted} texels below a gap coloured from them, " +
                  $"{missed} drawn by nothing there and {tooThin} in gaps too thin to cut inside (both keep the rays' colour).");
    }

    /// <summary>One square of texels' below pictures: its cuts, and its texels in the order they are read.</summary>
    private sealed class BelowPlan
    {
        public int         tx, tz;                       // which square, in squares
        public List<float> cuts   = new List<float>();   // the cuts' heights, lowest first
        public List<int>   firsts = new List<int>();     // where each cut's texels start in texels
        public int[]       texels;                       // map texels (z * size + x), cut by cut
    }

    // ─────────────────────────────────────────────────────────────
    // THE SIDES
    // ─────────────────────────────────────────────────────────────

    // How deep, in metres, each slice of the side pictures is along the way it looks: a wall stood
    // behind another more than this far back still has a picture of its own.
    private const float SliceDepth = 8f;

    // The side pictures' texels against the top maps': a quarter as many along a side (1024 for
    // 4096). LevelSelectReflection.hlsl reads their Blur two levels finer (LSREFLECT_SIDE_LOD).
    private const int SideShrink = 4;

    // The widest a side picture is, in texels, whatever the Bake Resolution. At 4096 the pictures
    // came to 1024 × 358 × 464 layers — about 900 MB with their smaller copies, on a 4 GB graphics
    // card, plus the 680 MB sheet the importer uploads first: it ran out of memory and the device
    // was lost (crash, 2026-12-04). 512 is what 2048 gives, a quarter of that.
    private const int MaxSideWidth = 512;

    // The tallest a side picture is, in texels.
    private const int MaxSideHeight = 1024;

    // The widest a texture can be: the side pictures are saved as one sheet of layers this size at most.
    private const int MaxSheet = 16384;

    /// <summary>
    /// The 4 ways the side pictures look, in the order of their layers — LevelSelectReflection.hlsl
    /// reads them in this order, with the screen's right running along <see cref="SideRights"/>.
    /// </summary>
    private static readonly Vector3[] SideLooks  = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
    private static readonly Vector3[] SideRights = { Vector3.back,  Vector3.forward, Vector3.right, Vector3.left };

    /// <summary>The side pictures, as taken: layer = way * slices + slice; rows from the bottom up.</summary>
    private sealed class SidePictures
    {
        public int         width, height, slices;
        public float       bottom, tall;   // world y of their bottom edge; metres up to their top
        public Color32[][] layers;
        public bool        flipAcross, flipUp;
    }

    /// <summary>
    /// The level looking sideways from 4 ways (+x, -x, +z, -z), each way cut into slices
    /// <see cref="SliceDepth"/> deep: each slice's picture starts at its near edge and stops at its
    /// far one, so it shows the faces standing in that slice even with others in front of it. The
    /// water, meeting a wall's side, reads the slice that side stands in, looking the way that
    /// faces it.
    /// </summary>
    private static SidePictures TakeSidePictures(List<Drawn> world, Vector2 min, float width, float top, float drop,
                                                 int size, Baked baked)
    {
        int   w      = Mathf.Clamp(size / SideShrink, 16, MaxSideWidth);
        float texel  = width / w;
        int   h      = Mathf.Clamp(Mathf.CeilToInt(drop / texel), 16, MaxSideHeight);
        int   slices = Mathf.CeilToInt(width / SliceDepth);
        float half   = width * 0.5f;
        var   centre = new Vector2(min.x + half, min.y + half);
        float margin = texel;   // a little either side of each slice, so a face on its edge is in it

        var sides = new SidePictures
        {
            width  = w, height = h, slices = slices,
            bottom = top - drop, tall = drop,
            layers = new Color32[4 * slices][],
        };

        var rt   = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var into = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        try
        {
            rt.Create();
            for (int d = 0; d < 4; d++)
            {
                bool  alongX   = d < 2;
                bool  forwards = d % 2 == 0;
                var   look     = Quaternion.LookRotation(SideLooks[d], Vector3.up);
                float axisMin  = alongX ? min.x : min.y;
                for (int k = 0; k < slices; k++)
                {
                    if (k % 8 == 0)
                        EditorUtility.DisplayProgressBar(Title, $"Taking the sides ({d + 1} of 4)…",
                                                         0.9f + 0.08f * (d * slices + k) / (4f * slices));

                    float lo      = axisMin + k * SliceDepth;
                    float startAt = forwards ? lo - margin : lo + SliceDepth + margin;
                    float mid     = lo + SliceDepth * 0.5f;
                    float midY    = sides.bottom + sides.tall * 0.5f;
                    var   eye     = alongX ? new Vector3(startAt, midY, centre.y) : new Vector3(centre.x, midY, startAt);
                    var   keep    = new Bounds(alongX ? new Vector3(mid, midY, centre.y) : new Vector3(centre.x, midY, mid),
                                               alongX ? new Vector3(SliceDepth + 2f * margin, sides.tall, width)
                                                      : new Vector3(width, sides.tall, SliceDepth + 2f * margin));
                    sides.layers[d * slices + k] = Draw(world, eye, look, half, sides.tall * 0.5f,
                                                        SliceDepth + 2f * margin, rt, into, keep,
                                                        // Clear black, so the smaller copies blend no
                                                        // colour into a face's edge — the shader divides by alpha.
                                                        new Color(0f, 0f, 0f, 0f), out _);
                }
            }
        }
        finally
        {
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(into);
        }

        FindSidesWayUp(sides, min, width, size, baked);
        return sides;
    }

    /// <summary>
    /// Which way round the side pictures came out: the way whose drawn pixels best match where the
    /// height map says something stands in the slice at that height. Kept on the pictures, and put
    /// right when they are saved, so the shader reads them one way only.
    /// </summary>
    private static void FindSidesWayUp(SidePictures sides, Vector2 min, float width, int size, Baked baked)
    {
        int   w = sides.width, h = sides.height;
        float half = width * 0.5f;
        var   centre = new Vector2(min.x + half, min.y + half);
        var   match  = new int[4];   // across: as is / flipped; up: as is / flipped — 2 bits
        int   looked = 0;

        float HeightAt(float x, float z)
        {
            int tx = Mathf.FloorToInt((x - min.x) / width * size);
            int tz = Mathf.FloorToInt((z - min.y) / width * size);
            if (tx < 0 || tz < 0 || tx >= size || tz >= size) return Nothing;
            return baked.heights[tz * size + tx];
        }

        for (int d = 0; d < 4; d++)
        {
            bool alongX = d < 2;
            var  right  = SideRights[d];
            float axisMin = alongX ? min.x : min.y;
            for (int k = 0; k < sides.slices; k += 3)
            {
                var px = sides.layers[d * sides.slices + k];
                float lo = axisMin + k * SliceDepth;
                for (int j = 0; j < h; j += 4)
                for (int i = 0; i < w; i += 4)
                {
                    // Where pixel (i, j) would be, the picture as is: across along the right, up along y.
                    float across = ((i + 0.5f) / w - 0.5f) * width;
                    float y      = sides.bottom + (j + 0.5f) / h * sides.tall;
                    float x0 = centre.x + right.x * across, z0 = centre.y + right.z * across;
                    bool solid = false;
                    for (int s = 0; s < 8 && !solid; s++)
                    {
                        float a = lo + (s + 0.5f) / 8f * SliceDepth;
                        solid = alongX ? HeightAt(a, z0) >= y : HeightAt(x0, a) >= y;
                    }
                    for (int f = 0; f < 4; f++)
                    {
                        int si = (f & 1) != 0 ? w - 1 - i : i;
                        int sj = (f & 2) != 0 ? h - 1 - j : j;
                        if (solid == px[sj * w + si].a > 127) match[f]++;
                    }
                    looked++;
                }
            }
        }

        int best = 0;
        for (int f = 1; f < 4; f++) if (match[f] > match[best]) best = f;
        sides.flipAcross = (best & 1) != 0;
        sides.flipUp     = (best & 2) != 0;
        // TEMP [ReflSides] debug: how well each way round matched.
        Debug.Log($"[ReflSides] {4 * sides.slices} side pictures {w}×{h}, slices {SliceDepth} m; " +
                  $"match as is {match[0]}/{looked}, across flipped {match[1]}, up flipped {match[2]}, " +
                  $"both {match[3]} → flip across {sides.flipAcross}, up {sides.flipUp}");
    }

    /// <summary>
    /// The side pictures as one PNG sheet of equal cells, left to right and top to bottom, imported
    /// as a 2D array — one layer a cell, with smaller copies for the reflection's Blur. A PNG rather
    /// than a .asset because this many layers would be hundreds of MB written out as text.
    /// </summary>
    private static Texture2DArray SaveSides(Scene scene, SidePictures sides)
    {
        int w = sides.width, h = sides.height, layers = sides.layers.Length;
        int cols = Mathf.Max(1, MaxSheet / w);
        int rows = Mathf.CeilToInt(layers / (float)cols);
        if (rows * h > MaxSheet)
        {
            Debug.LogWarning($"[LevelSelectReflection] The side pictures ({layers} of {w}×{h}) don't fit on " +
                             $"one {MaxSheet}×{MaxSheet} sheet — sides keep their tops' colour.");
            return null;
        }

        string path = PathFor(scene, "Sides").Replace(".asset", ".png");
        Directory.CreateDirectory(Folder);

        // A sheet cut into a different grid from last time (another Bake Resolution): delete it
        // first. Writing the new PNG over it would import it with the OLD grid — cells that no longer
        // fit the image — which crashed the editor (2026-12-04, 4096 → 1024).
        if (AssetImporter.GetAtPath(path) is TextureImporter old)
        {
            var was = new TextureImporterSettings();
            old.ReadTextureSettings(was);
            if (was.flipbookColumns != cols || was.flipbookRows != rows)
                AssetDatabase.DeleteAsset(path);
        }

        var sheet = new Texture2D(cols * w, rows * h, TextureFormat.RGBA32, false, false);
        try
        {
            var data = sheet.GetPixelData<Color32>(0);
            for (int n = 0; n < data.Length; n++) data[n] = new Color32(0, 0, 0, 0);
            int sheetW = cols * w;
            for (int l = 0; l < layers; l++)
            {
                var px = sides.layers[l];
                int col = l % cols, row = l / cols;
                // Cell rows count from the TOP of the image, as the importer cuts them; the texture's
                // rows run from the bottom up.
                int baseX = col * w, baseY = (rows - 1 - row) * h;
                for (int j = 0; j < h; j++)
                {
                    int sj = sides.flipUp ? h - 1 - j : j;
                    for (int i = 0; i < w; i++)
                    {
                        int si = sides.flipAcross ? w - 1 - i : i;
                        data[(baseY + j) * sheetW + baseX + i] = px[sj * w + si];
                    }
                }
                sides.layers[l] = null;   // let it go as it is copied: these are big
            }
            sheet.Apply(false);
            File.WriteAllBytes(path, sheet.EncodeToPNG());
        }
        finally
        {
            Object.DestroyImmediate(sheet);
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(path) is TextureImporter importer)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureShape    = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = cols;
            settings.flipbookRows    = rows;
            importer.SetTextureSettings(settings);
            importer.textureType         = TextureImporterType.Default;
            importer.textureShape        = TextureImporterShape.Texture2DArray;
            importer.sRGBTexture         = true;
            importer.alphaSource         = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled       = true;
            importer.npotScale           = TextureImporterNPOTScale.None;
            importer.textureCompression  = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize      = MaxSheet;
            importer.isReadable          = false;
            importer.wrapMode            = TextureWrapMode.Clamp;
            importer.filterMode          = FilterMode.Trilinear;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
    }

    /// <summary>The pass that draws a material's colour on screen; the first if none says so.</summary>
    private static int ForwardPass(Material m)
    {
        var shader = m.shader;
        for (int i = 0; i < m.passCount; i++)
            if (System.Array.IndexOf(ForwardModes, shader.FindPassTagValue(i, LightModeTag).name) >= 0)
                return i;
        return 0;
    }

    private static bool DrawnAsWater(Renderer r)
    {
        foreach (var m in r.sharedMaterials)
            if (m != null && m.shader != null && System.Array.IndexOf(WaterShaders, m.shader.name) >= 0)
                return true;
        return false;
    }

    /// <summary>
    /// Everything the maps hold, texel by texel, as it comes out of <see cref="CastRays"/>.
    /// </summary>
    private sealed class Baked
    {
        public float[] heights;       // top of the first thing
        public float[] gaps;          // RG: its underside, the top of what is below it (Nothing = none)
        public byte[]  shade;         // RG16: the top facing the light, reached by it
        public byte[]  colour;        // RGBA32, gamma: the top's colour
        public byte[]  underShade;    // RGBA32: rg the underside facing / reached, ba the same for what is below
        public byte[]  belowColour;   // RGBA32, gamma: what is below's colour
    }

    // How many surfaces one texel's ray may pass through, going down, looking for the gap under
    // the first thing — a hollow pipe is four.
    private const int MaxLayers = 16;

    // How far below a surface the ray goes on from, so it does not meet that surface again.
    private const float LayerStep = 0.002f;

    // Air thinner than this between two things does not count as a gap — they stand on each other.
    private const float MinGap = 0.02f;

    /// <summary>
    /// A ray straight down through every texel's centre, going on through each surface it meets
    /// until it finds the open air under the first thing: the first thing's top (its height, shade
    /// and colour), its underside, and the top of whatever stands below that gap. Then, from each of
    /// those three, a ray to the light. False if the bake was cancelled.
    ///
    /// Each surface met turns the ray into a thing (its face looks up) or out of one (its face looks
    /// down — a back face, met from inside). Out of everything, into air: that is the underside, and
    /// the next surface is the top of what is below. The hollow inside a pipe is air too, but both
    /// its sides are the same mesh, so a gap closed by the same mesh it opened from is passed
    /// through as part of the thing. Met nothing on the way out: the air goes on down for ever. Never
    /// out (a sheet like the landscape, open below): solid all the way down, as before.
    /// </summary>
    private static bool CastRays(PhysicsScene physics, int size, Vector2 min, float texel, float top,
                                 float drop, Vector3 lightAt, Dictionary<Collider, Surface> surfaces,
                                 SurfaceLooks looks, out Baked baked)
    {
        baked = new Baked
        {
            heights     = new float[size * size],
            gaps        = new float[size * size * 2],
            shade       = new byte[size * size * 2],
            colour      = new byte[size * size * 4],
            underShade  = new byte[size * size * 4],
            belowColour = new byte[size * size * 4],
        };

        // Back faces too, as the shadows do: an open-ended mesh still has a top seen from above, and
        // the way out of a thing is its back face.
        var query  = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, true);
        float floor = top - drop;

        int perBatch = BatchRows * size;
        var down     = new NativeArray<RaycastCommand>(perBatch, Allocator.TempJob);
        var downHits = new NativeArray<RaycastHit>(perBatch, Allocator.TempJob);
        var toLight  = new NativeArray<RaycastCommand>(perBatch, Allocator.TempJob);
        var litHits  = new NativeArray<RaycastHit>(perBatch, Allocator.TempJob);

        // Each texel's walk down through the batch.
        var topHit    = new RaycastHit[perBatch];
        var underHit  = new RaycastHit[perBatch];
        var belowHit  = new RaycastHit[perBatch];
        var exitHit   = new RaycastHit[perBatch];
        var cursor    = new float[perBatch];
        var depth     = new int[perBatch];
        var walking   = new bool[perBatch];
        var hasTop    = new bool[perBatch];
        var inAir     = new bool[perBatch];   // out of everything, under the first thing
        var hasGap    = new bool[perBatch];
        var hasBelow  = new bool[perBatch];
        var lit       = new bool[perBatch];
        var closing   = new int[perBatch];    // a layer's texels whose air closed below on the mesh it opened from
        var hollow    = new bool[perBatch];   // and, for each, whether looking sideways found it a hollow
        int gapped    = 0, opened = 0, hollows = 0;
        try
        {
            for (int row0 = 0; row0 < size; row0 += BatchRows)
            {
                if (EditorUtility.DisplayCancelableProgressBar(Title, "Looking down on the world…",
                                                               0.1f + 0.9f * row0 / size))
                {
                    Debug.Log("[LevelSelectReflection] Bake cancelled — the reflection maps were left as they were.");
                    return false;
                }

                for (int i = 0; i < perBatch; i++)
                {
                    cursor[i]  = top;
                    depth[i]   = 0;
                    walking[i] = true;
                    hasTop[i] = inAir[i] = hasGap[i] = hasBelow[i] = false;
                }

                for (int layer = 0; layer < MaxLayers; layer++)
                {
                    bool any = false;
                    for (int y = 0; y < BatchRows; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int   i    = y * size + x;
                        float left = cursor[i] - floor;
                        if (!walking[i] || left <= 0f)
                        {
                            walking[i] = false;
                            down[i] = new RaycastCommand(physics, Vector3.zero, Vector3.down, query, 0f);
                            continue;
                        }
                        any = true;
                        var origin = new Vector3(min.x + (x + 0.5f) * texel, cursor[i], min.y + (row0 + y + 0.5f) * texel);
                        down[i] = new RaycastCommand(physics, origin, Vector3.down, query, left);
                    }
                    if (!any) break;
                    RaycastCommand.ScheduleBatch(down, downHits, 256, 1).Complete();

                    int closed = 0;
                    for (int i = 0; i < perBatch; i++)
                    {
                        if (!walking[i]) continue;
                        var hit = downHits[i];

                        if (hit.distance <= 0f)   // met nothing more
                        {
                            if (inAir[i]) { hasGap[i] = true; underHit[i] = exitHit[i]; }
                            walking[i] = false;
                            continue;
                        }

                        if (!hasTop[i])
                        {
                            topHit[i] = hit;
                            hasTop[i] = true;
                            depth[i]  = 1;   // into it, whichever way its face looks
                        }
                        else if (inAir[i])
                        {
                            float gap = exitHit[i].point.y - hit.point.y;
                            if (gap >= MinGap)
                            {
                                belowHit[i] = hit;
                                if (hit.collider != exitHit[i].collider)
                                {
                                    hasGap[i]   = true;
                                    hasBelow[i] = true;
                                    underHit[i] = exitHit[i];
                                    walking[i]  = false;
                                    continue;
                                }
                                // Closed below by the mesh it opened from: the hollow inside a pipe, or
                                // the open air under a head standing on its own base. Told apart by a
                                // look sideways once this layer's rays are all in (LookSideways).
                                closing[closed++] = i;
                                continue;
                            }
                            inAir[i] = false;   // things touching: still the first thing
                            depth[i] = 1;
                        }
                        else if (hit.normal.y > 1e-3f)
                            depth[i]++;
                        else if (hit.normal.y < -1e-3f && --depth[i] <= 0)
                        {
                            depth[i]   = 0;
                            inAir[i]   = true;
                            exitHit[i] = hit;
                        }

                        cursor[i] = hit.point.y - LayerStep;
                    }

                    // Air closed below by its own mesh: a hollow is passed through as part of the
                    // thing, as every such air was before; open air is a gap like any other.
                    if (closed > 0)
                    {
                        LookSideways(physics, query, closing, closed, exitHit, belowHit, hollow);
                        for (int k = 0; k < closed; k++)
                        {
                            int i = closing[k];
                            if (hollow[k])
                            {
                                inAir[i]  = false;   // the inside of a hollow: still the first thing
                                depth[i]  = 1;
                                cursor[i] = belowHit[i].point.y - LayerStep;
                                hollows++;
                                continue;
                            }
                            hasGap[i]   = true;
                            hasBelow[i] = true;
                            underHit[i] = exitHit[i];
                            walking[i]  = false;
                            opened++;
                        }
                    }
                }

                // Walks still going after MaxLayers never found their way out: solid all the way down.

                // The top: turned to face up, as the ray from above sees it.
                CastToLight(physics, query, lightAt, topHit, hasTop, true, toLight, litHits, lit);
                for (int i = 0; i < perBatch; i++)
                {
                    int t = row0 * size + i;
                    baked.gaps[t * 2]     = Nothing;
                    baked.gaps[t * 2 + 1] = Nothing;
                    if (!hasTop[i])
                    {
                        baked.heights[t]       = Nothing;
                        baked.shade[t * 2]     = 0;
                        baked.shade[t * 2 + 1] = 0;
                        continue;
                    }
                    var hit = topHit[i];
                    baked.heights[t]       = hit.point.y;
                    baked.shade[t * 2]     = Facing(FacingUp(hit.normal), hit.point, lightAt);
                    baked.shade[t * 2 + 1] = (byte)(lit[i] ? 255 : 0);
                    WriteColour(baked.colour, t, ColourAt(hit, surfaces, looks));
                }

                // The underside: its own face, looking down, as the water sees it from below.
                CastToLight(physics, query, lightAt, underHit, hasGap, false, toLight, litHits, lit);
                for (int i = 0; i < perBatch; i++)
                {
                    if (!hasGap[i]) continue;
                    int t   = row0 * size + i;
                    var hit = underHit[i];
                    baked.gaps[t * 2]           = hit.point.y;
                    baked.underShade[t * 4]     = Facing(hit.normal, hit.point, lightAt);
                    baked.underShade[t * 4 + 1] = (byte)(lit[i] ? 255 : 0);
                    gapped++;
                }

                // What stands below the gap: seen from above, like a top.
                CastToLight(physics, query, lightAt, belowHit, hasBelow, true, toLight, litHits, lit);
                for (int i = 0; i < perBatch; i++)
                {
                    if (!hasBelow[i]) continue;
                    int t   = row0 * size + i;
                    var hit = belowHit[i];
                    baked.gaps[t * 2 + 1]       = hit.point.y;
                    baked.underShade[t * 4 + 2] = Facing(FacingUp(hit.normal), hit.point, lightAt);
                    baked.underShade[t * 4 + 3] = (byte)(lit[i] ? 255 : 0);
                    WriteColour(baked.belowColour, t, ColourAt(hit, surfaces, looks));
                }
            }
        }
        finally
        {
            down.Dispose();
            downHits.Dispose();
            toLight.Dispose();
            litHits.Dispose();
        }

        Debug.Log($"[LevelSelectReflection] {gapped} of {size * size} texels have open air under the first thing " +
                  $"(pipes, bridges, arches) — {opened} of them over the thing's own base (a spike's head over " +
                  $"its bell), found open by looking sideways; {hollows} hollows passed through as part of their thing.");
        return true;
    }

    // How far, each way, the look sideways from air closed below by its own mesh goes for that
    // mesh's walls — wider than the hollow inside any pipe.
    private const float HollowReach = 8f;

    // The ways looked, in opposite pairs: along x, along z, and the two diagonals.
    private static readonly Vector3[] Sideways =
    {
        new Vector3( 1f, 0f,  0f), new Vector3(-1f, 0f,  0f),
        new Vector3( 0f, 0f,  1f), new Vector3( 0f, 0f, -1f),
        new Vector3( 0.70710678f, 0f,  0.70710678f), new Vector3(-0.70710678f, 0f, -0.70710678f),
        new Vector3( 0.70710678f, 0f, -0.70710678f), new Vector3(-0.70710678f, 0f,  0.70710678f),
    };

    // At most this many texels' looks are cast in one batch.
    private const int SidewaysBatch = 32768;

    /// <summary>
    /// For each of the first <paramref name="count"/> texels in <paramref name="texels"/> — whose ray,
    /// out into the air under the first thing, met that same mesh again below — whether that air is
    /// a hollow inside the thing or open air under it. A pipe's inside has the pipe's walls either
    /// side of it; the air under a spike's head, over its own bell, is open at least one way — before,
    /// it was taken for a hollow too, and filled, so the head reflected as a solid column to the ground.
    /// Looked at from halfway down the air, sideways both ways along x, along z and the two diagonals:
    /// a hollow where some way meets the same mesh both ways within <see cref="HollowReach"/>.
    /// <paramref name="hollow"/>[k] is the answer for texels[k].
    /// </summary>
    private static void LookSideways(PhysicsScene physics, QueryParameters query, int[] texels, int count,
                                     RaycastHit[] exitHit, RaycastHit[] belowHit, bool[] hollow)
    {
        int ways  = Sideways.Length;
        var looks = new NativeArray<RaycastCommand>(Mathf.Min(count, SidewaysBatch) * ways, Allocator.TempJob);
        var met   = new NativeArray<RaycastHit>(looks.Length, Allocator.TempJob);
        try
        {
            for (int from = 0; from < count; from += SidewaysBatch)
            {
                int n = Mathf.Min(SidewaysBatch, count - from);
                for (int k = 0; k < n; k++)
                {
                    int     i   = texels[from + k];
                    Vector3 up  = exitHit[i].point;
                    var     mid = new Vector3(up.x, (up.y + belowHit[i].point.y) * 0.5f, up.z);
                    for (int w = 0; w < ways; w++)
                        looks[k * ways + w] = new RaycastCommand(physics, mid, Sideways[w], query, HollowReach);
                }
                // The rest of a last, short batch: zero-length rays, never read.
                for (int r = n * ways; r < looks.Length; r++)
                    looks[r] = new RaycastCommand(physics, Vector3.zero, Vector3.up, query, 0f);
                RaycastCommand.ScheduleBatch(looks, met, 256, 1).Complete();

                for (int k = 0; k < n; k++)
                {
                    var  mesh = exitHit[texels[from + k]].collider;
                    bool shut = false;
                    for (int w = 0; w < ways && !shut; w += 2)
                    {
                        var a = met[k * ways + w];
                        var b = met[k * ways + w + 1];
                        shut = a.distance > 0f && b.distance > 0f && a.collider == mesh && b.collider == mesh;
                    }
                    hollow[from + k] = shut;
                }
            }
        }
        finally
        {
            looks.Dispose();
            met.Dispose();
        }
    }

    /// <summary>
    /// For each texel that has <paramref name="hits"/> (where <paramref name="has"/> says so), whether
    /// the light reaches that spot: a ray from just off its face (turned up first when
    /// <paramref name="faceUp"/>) to the light. A texel without one gets a zero-length ray, never read.
    /// </summary>
    private static void CastToLight(PhysicsScene physics, QueryParameters query, Vector3 lightAt,
                                    RaycastHit[] hits, bool[] has, bool faceUp,
                                    NativeArray<RaycastCommand> toLight, NativeArray<RaycastHit> litHits, bool[] lit)
    {
        for (int i = 0; i < hits.Length; i++)
        {
            if (!has[i])
            {
                toLight[i] = new RaycastCommand(physics, Vector3.zero, Vector3.up, query, 0f);
                continue;
            }
            var     hit   = hits[i];
            Vector3 n     = faceUp ? FacingUp(hit.normal) : hit.normal;
            Vector3 start = hit.point + n * LightRayLift;
            Vector3 way   = lightAt - start;
            float   far   = way.magnitude;
            toLight[i] = new RaycastCommand(physics, start, far > 1e-5f ? way / far : Vector3.up,
                                            query, Mathf.Max(far - LightRayLift, 0f));
        }
        RaycastCommand.ScheduleBatch(toLight, litHits, 256, 1).Complete();
        for (int i = 0; i < hits.Length; i++)
            lit[i] = has[i] && litHits[i].collider == null;
    }

    // How squarely a face turned to n at a spot faces the light: the half lambert, 0..255.
    private static byte Facing(Vector3 n, Vector3 at, Vector3 lightAt)
    {
        Vector3 to = lightAt - at;
        to = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.up;
        return (byte)Mathf.RoundToInt(Mathf.Clamp01(Vector3.Dot(n, to) * 0.5f + 0.5f) * 255f);
    }

    private static void WriteColour(byte[] into, int t, Color met)
    {
        into[t * 4]     = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.r) * 255f);
        into[t * 4 + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.g) * 255f);
        into[t * 4 + 2] = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.b) * 255f);
        into[t * 4 + 3] = 255;
    }

    // A ray from above meeting a back face reports that face's own normal, pointing down — turned
    // round, it is the side the ray (and the water) sees.
    private static Vector3 FacingUp(Vector3 n) => n.y < 0f ? -n : n;

    private static string PathFor(Scene scene, string kind)
    {
        string sceneName = string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name;
        return $"{Folder}/LevelSelectReflection{kind}_{sceneName}.asset";
    }

    private static Texture2D SaveHeights(Scene scene, float[] heights, int size)
    {
        var map = Refill(PathFor(scene, "Height"), size, TextureFormat.RFloat, false);
        // Blended between texels, so a slope or a wall's edge is a ramp rather than steps.
        map.filterMode = FilterMode.Bilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(heights, 0);
        map.Apply(false, false);
        return Store(map);
    }

    private static Texture2D SaveShade(Scene scene, byte[] shade, int size)
    {
        // With its smaller copies, which the reflection's Blur reads from.
        var map = Refill(PathFor(scene, "Shade"), size, TextureFormat.RG16, true);
        map.filterMode = FilterMode.Trilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(shade, 0);
        map.Apply(true, false);
        return Store(map);
    }

    private static Texture2D SaveGaps(Scene scene, float[] gaps, int size)
    {
        // Read texel by texel, never blended: a blend between an underside and "solid all the way
        // down" would be neither.
        var map = Refill(PathFor(scene, "Gap"), size, TextureFormat.RGFloat, false);
        map.filterMode = FilterMode.Point;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(gaps, 0);
        map.Apply(false, false);
        return Store(map);
    }

    private static Texture2D SaveUnderShade(Scene scene, byte[] shade, int size)
    {
        // With its smaller copies, which the reflection's Blur reads from, as the top's shade has.
        var map = Refill(PathFor(scene, "UnderShade"), size, TextureFormat.RGBA32, true);
        map.filterMode = FilterMode.Trilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(shade, 0);
        map.Apply(true, false);
        return Store(map);
    }

    private static Texture2D SaveColour(Scene scene, string kind, byte[] colour, int size)
    {
        // Gamma, as the colours were authored, so the GPU turns it back to linear on reading. With
        // its smaller copies for the reflection's Blur, as the shade has.
        var map = Refill(PathFor(scene, kind), size, TextureFormat.RGBA32, true, linear: false);
        map.filterMode = FilterMode.Trilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(colour, 0);
        map.Apply(true, false);
        return Store(map);
    }

    // ─────────────────────────────────────────────────────────────
    // THE HIGHEST TOP IN EACH BLOCK
    // ─────────────────────────────────────────────────────────────

    /// <summary>Texels along a side of each block of the Highest map.</summary>
    public const int HighestBlock = 8;

    /// <summary>
    /// The highest top in each block of <see cref="HighestBlock"/> × <see cref="HighestBlock"/> texels,
    /// taking in the row and column of texels past it — so every cell of the block (the square
    /// between four texels' centres, which the water blends the heights across) lies under it. The
    /// water's line of sight skips a block whole where it passes over it, and walks the rest cell by
    /// cell. Also the highest top of all, over which nothing stands.
    /// </summary>
    private static float[] Highest(float[] heights, int size, out int blocks, out float highestOfAll)
    {
        blocks = (size + HighestBlock - 1) / HighestBlock;
        var highest = new float[blocks * blocks];
        highestOfAll = Nothing;
        for (int bz = 0; bz < blocks; bz++)
        for (int bx = 0; bx < blocks; bx++)
        {
            int   x0  = bx * HighestBlock, x1 = Mathf.Min(x0 + HighestBlock, size - 1);
            int   z0  = bz * HighestBlock, z1 = Mathf.Min(z0 + HighestBlock, size - 1);
            float top = Nothing;
            for (int z = z0; z <= z1; z++)
            {
                int row = z * size;
                for (int x = x0; x <= x1; x++)
                    if (heights[row + x] > top) top = heights[row + x];
            }
            highest[bz * blocks + bx] = top;
            if (top > highestOfAll) highestOfAll = top;
        }
        return highest;
    }

    private static Texture2D SaveHighest(Scene scene, float[] highest, int blocks)
    {
        // Read texel by texel: a blend between two blocks would be lower than the higher of them.
        var map = Refill(PathFor(scene, "Highest"), blocks, TextureFormat.RFloat, false);
        map.filterMode = FilterMode.Point;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(highest, 0);
        map.Apply(false, false);
        return Store(map);
    }

    // ─────────────────────────────────────────────────────────────
    // WHICH WAY THE SIDES FACE
    // ─────────────────────────────────────────────────────────────

    // How wide the outline is smoothed before its facing is taken, in texels (a Gaussian's sigma).
    // Seen from above, a round thing is a staircase of square texels; read texel by texel its sides
    // flip between facing x and facing z, column by column — the reflection's stretch marks.
    private const float FacingSmooth = 3f;

    // How steep the ground must be, in height per texel across, to count as a side: none at the
    // first, wholly at the second (the old shader's n.y 0.65 and 0.35).
    private const float SideFrom = 1.17f;
    private const float SideTo   = 2.68f;

    // How much the side amount is smoothed, in texels (a Gaussian's sigma): enough to even out the
    // staircase's column-by-column steepness, little enough that a top stays a top.
    private const float SideSmooth = 1.5f;
    private const float SideBoost  = 2.5f;

    /// <summary>
    /// Which way each texel's sides face, for the water to choose the side pictures by, without
    /// guessing it from a staircase of texels. RGBA32: rg the way out from the thing (x, z, 0.5 none),
    /// down the slope of the heights smoothed over <see cref="FacingSmooth"/> texels so it turns
    /// evenly round a curve; b how much of a side it is (steepness to the next texel, unsmoothed, so
    /// a top stays a top); a 1 — baked (the light's "none" texel is 0).
    /// </summary>
    private static byte[] FaceTurns(float[] heights, int size, float texel, float floor)
    {
        int n = size * size;
        var h = new float[n];
        for (int i = 0; i < n; i++) h[i] = heights[i] > Nothing * 0.1f ? heights[i] : floor;

        var smooth = Smoothed(h, size, FacingSmooth);

        // How much of a side each texel is: a steep drop to a neighbour, then smoothed a little — on
        // a round thing's staircase the steepness differs column by column, which streaked the sides.
        var sideness = new float[n];
        for (int z = 0; z < size; z++)
        {
            int z0 = Mathf.Max(z - 1, 0), z1 = Mathf.Min(z + 1, size - 1);
            for (int x = 0; x < size; x++)
            {
                int t  = z * size + x;
                int x0 = Mathf.Max(x - 1, 0), x1 = Mathf.Min(x + 1, size - 1);
                float here  = h[t];
                float steep = Mathf.Max(Mathf.Max(Mathf.Abs(here - h[z * size + x0]), Mathf.Abs(here - h[z * size + x1])),
                                        Mathf.Max(Mathf.Abs(here - h[z0 * size + x]), Mathf.Abs(here - h[z1 * size + x])))
                              / Mathf.Max(texel, 1e-6f);
                sideness[t] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SideFrom, SideTo, steep));
            }
        }
        // A wall's edge is a ring only two texels wide (its top's edge and the ground beside it), so
        // smoothing would halve it: boosted back, so a side is wholly a side where the water meets it.
        sideness = Smoothed(sideness, size, SideSmooth);
        for (int i = 0; i < n; i++) sideness[i] = Mathf.Clamp01(sideness[i] * SideBoost);

        var turns = new byte[n * 4];
        for (int z = 0; z < size; z++)
        {
            int z0 = Mathf.Max(z - 1, 0), z1 = Mathf.Min(z + 1, size - 1);
            for (int x = 0; x < size; x++)
            {
                int t  = z * size + x;
                int x0 = Mathf.Max(x - 1, 0), x1 = Mathf.Min(x + 1, size - 1);

                // Out from the thing: down the smoothed slope.
                var way = new Vector2(smooth[z * size + x0] - smooth[z * size + x1],
                                      smooth[z0 * size + x] - smooth[z1 * size + x]);
                way = way.sqrMagnitude > 1e-10f ? way.normalized : Vector2.zero;

                float side = Mathf.Clamp01(sideness[t]);

                turns[t * 4]     = (byte)Mathf.RoundToInt(Mathf.Clamp01(way.x * 0.5f + 0.5f) * 255f);
                turns[t * 4 + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(way.y * 0.5f + 0.5f) * 255f);
                turns[t * 4 + 2] = (byte)Mathf.RoundToInt(side * 255f);
                turns[t * 4 + 3] = 255;
            }
        }
        return turns;
    }

    /// <summary>A Gaussian blur of a size × size map, across then along, clamped at its edges.</summary>
    private static float[] Smoothed(float[] src, int size, float sigma)
    {
        int radius = Mathf.CeilToInt(sigma * 3f);
        var kernel = new float[radius * 2 + 1];
        float sum = 0f;
        for (int k = -radius; k <= radius; k++) sum += kernel[k + radius] = Mathf.Exp(-k * k / (2f * sigma * sigma));
        for (int k = 0; k < kernel.Length; k++) kernel[k] /= sum;

        var across = new float[size * size];
        var smooth = new float[size * size];
        for (int z = 0; z < size; z++)
        {
            int row = z * size;
            for (int x = 0; x < size; x++)
            {
                float v = 0f;
                for (int k = -radius; k <= radius; k++)
                    v += src[row + Mathf.Clamp(x + k, 0, size - 1)] * kernel[k + radius];
                across[row + x] = v;
            }
        }
        for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float v = 0f;
                for (int k = -radius; k <= radius; k++)
                    v += across[Mathf.Clamp(z + k, 0, size - 1) * size + x] * kernel[k + radius];
                smooth[z * size + x] = v;
            }
        return smooth;
    }

    private static Texture2D SaveFacing(Scene scene, byte[] turns, int size)
    {
        // Linear, blended between texels so the way out turns smoothly; no smaller copies — Blur
        // softens colours, not which picture they come from.
        var map = Refill(PathFor(scene, "Facing"), size, TextureFormat.RGBA32, false);
        map.filterMode = FilterMode.Bilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(turns, 0);
        map.Apply(false, false);
        return Store(map);
    }

    // Refills the asset already there, so its GUID — and the light pointing at it — survives a
    // re-bake; makes a new one when the size or format no longer fits.
    private static Texture2D Refill(string path, int size, TextureFormat format, bool mips, bool linear = true)
    {
        Directory.CreateDirectory(Folder);
        var map = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        bool fits = map != null && map.width == size && map.height == size && map.format == format &&
                    (map.mipmapCount > 1) == mips && map.isDataSRGB != linear;
        if (fits) return map;

        if (map != null) AssetDatabase.DeleteAsset(path);
        return new Texture2D(size, size, format, mips, linear) { name = Path.GetFileNameWithoutExtension(path) };
    }

    private static Texture2D Store(Texture2D map)
    {
        if (AssetDatabase.Contains(map)) EditorUtility.SetDirty(map);
        else AssetDatabase.CreateAsset(map, $"{Folder}/{map.name}.asset");
        return map;
    }
}
