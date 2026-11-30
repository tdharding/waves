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
/// Colour: what the thing the ray landed on is coloured — its material's main texture, read at the
/// spot's UV, times the material's main colour, times the mesh's vertex colour where it has one.
/// The water darkens it by the shade. Not the stone types or landscape paint — those are drawn by
/// their own shaders, which a ray can't see — nor a texture a shader lays on by world position.
///
/// What is in it: the same world as the shadows (<see cref="LevelSelectShadowBaker.WorldRenderers"/>,
/// the Water layer left out), and nothing drawn with the two water shaders, which are what does
/// the reflecting. Seen from above, so the underside of a bridge or an arch is not in it — the water
/// under one reflects it solid — and a wall's side takes the shade of its top.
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

        float[] heights;
        byte[]  shade;
        byte[]  colour;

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
                          out heights, out shade, out colour))
                return false;   // cancelled
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            EditorSceneManager.ClosePreviewScene(preview);
            foreach (var m in meshes) Object.DestroyImmediate(m);
        }

        var heightMap = SaveHeights(scene, heights, size);
        var shadeMap  = SaveShade(scene, shade, size);
        var colourMap = SaveColour(scene, colour, size);
        AssetDatabase.SaveAssets();

        Undo.RecordObject(light, Title);
        light.reflectionHeightMap = heightMap;
        light.reflectionShadeMap  = shadeMap;
        light.reflectionColourMap = colourMap;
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
                  $"{AssetDatabase.GetAssetPath(shadeMap)} and {AssetDatabase.GetAssetPath(colourMap)}.",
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

    private static bool DrawnAsWater(Renderer r)
    {
        foreach (var m in r.sharedMaterials)
            if (m != null && m.shader != null && System.Array.IndexOf(WaterShaders, m.shader.name) >= 0)
                return true;
        return false;
    }

    /// <summary>
    /// A ray straight down through every texel's centre — the height it stops at, that face's
    /// shade and its colour — then, for each texel that met something, a ray from there to the
    /// light. False if the bake was cancelled.
    /// </summary>
    private static bool CastRays(PhysicsScene physics, int size, Vector2 min, float texel, float top,
                                 float drop, Vector3 lightAt, Dictionary<Collider, Surface> surfaces,
                                 SurfaceLooks looks, out float[] heights, out byte[] shade, out byte[] colour)
    {
        heights = new float[size * size];
        shade   = new byte[size * size * 2];   // RG16: r facing the light, g reached by it
        colour  = new byte[size * size * 4];   // RGBA32, gamma: what was met is coloured

        // Back faces too, as the shadows do: an open-ended mesh still has a top seen from above.
        var query = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, true);

        int perBatch = BatchRows * size;
        var down     = new NativeArray<RaycastCommand>(perBatch, Allocator.TempJob);
        var downHits = new NativeArray<RaycastHit>(perBatch, Allocator.TempJob);
        var toLight  = new NativeArray<RaycastCommand>(perBatch, Allocator.TempJob);
        var litHits  = new NativeArray<RaycastHit>(perBatch, Allocator.TempJob);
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

                for (int y = 0; y < BatchRows; y++)
                for (int x = 0; x < size; x++)
                {
                    var origin = new Vector3(min.x + (x + 0.5f) * texel, top, min.y + (row0 + y + 0.5f) * texel);
                    down[y * size + x] = new RaycastCommand(physics, origin, Vector3.down, query, drop);
                }
                RaycastCommand.ScheduleBatch(down, downHits, 256, 1).Complete();

                // The way to the light from each face met. A texel that met nothing (a miss comes
                // back with no distance) gets a zero-length ray, which hits nothing and is never read.
                for (int i = 0; i < perBatch; i++)
                {
                    var hit = downHits[i];
                    if (hit.distance <= 0f)
                    {
                        toLight[i] = new RaycastCommand(physics, Vector3.zero, Vector3.up, query, 0f);
                        continue;
                    }
                    Vector3 n     = FacingUp(hit.normal);
                    Vector3 start = hit.point + n * LightRayLift;
                    Vector3 way   = lightAt - start;
                    float   far   = way.magnitude;
                    toLight[i] = new RaycastCommand(physics, start, far > 1e-5f ? way / far : Vector3.up,
                                                    query, Mathf.Max(far - LightRayLift, 0f));
                }
                RaycastCommand.ScheduleBatch(toLight, litHits, 256, 1).Complete();

                for (int i = 0; i < perBatch; i++)
                {
                    int t   = row0 * size + i;
                    var hit = downHits[i];
                    if (hit.distance <= 0f)
                    {
                        heights[t]       = Nothing;
                        shade[t * 2]     = 0;
                        shade[t * 2 + 1] = 0;
                        continue;
                    }

                    Vector3 n  = FacingUp(hit.normal);
                    Vector3 to = lightAt - hit.point;
                    to = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.up;
                    float facing = Mathf.Clamp01(Vector3.Dot(n, to) * 0.5f + 0.5f);
                    bool  lit    = litHits[i].collider == null;

                    heights[t]       = hit.point.y;
                    shade[t * 2]     = (byte)Mathf.RoundToInt(facing * 255f);
                    shade[t * 2 + 1] = (byte)(lit ? 255 : 0);

                    Color met = ColourAt(hit, surfaces, looks);
                    colour[t * 4]     = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.r) * 255f);
                    colour[t * 4 + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.g) * 255f);
                    colour[t * 4 + 2] = (byte)Mathf.RoundToInt(Mathf.Clamp01(met.b) * 255f);
                    colour[t * 4 + 3] = 255;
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
        return true;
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

    private static Texture2D SaveColour(Scene scene, byte[] colour, int size)
    {
        // Gamma, as the colours were authored, so the GPU turns it back to linear on reading. With
        // its smaller copies for the reflection's Blur, as the shade has.
        var map = Refill(PathFor(scene, "Colour"), size, TextureFormat.RGBA32, true, linear: false);
        map.filterMode = FilterMode.Trilinear;
        map.wrapMode   = TextureWrapMode.Clamp;
        map.SetPixelData(colour, 0);
        map.Apply(true, false);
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
