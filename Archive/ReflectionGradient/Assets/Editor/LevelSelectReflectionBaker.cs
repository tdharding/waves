using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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
/// same world). The reflection's Gradient Map turns them into its tones. Not the stone types or
/// landscape paint — those are drawn by their own shaders, which a ray can't see.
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

        var preview = EditorSceneManager.NewPreviewScene();
        var meshes  = new List<Mesh>();
        try
        {
            var physics = preview.GetPhysicsScene();
            if (!physics.IsValid() || physics == Physics.defaultPhysicsScene)
            {
                Debug.LogError("[LevelSelectReflection] The preview scene has no physics of its own, so " +
                               "the rays would hit the open scene's colliders. No reflection maps baked.");
                return false;
            }

            LevelSelectShadowBaker.BuildColliders(casters, preview, meshes, Title);
            if (!CastRays(physics, size, min, width / size, top, drop, from, out heights, out shade))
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
        AssetDatabase.SaveAssets();

        Undo.RecordObject(light, Title);
        light.reflectionHeightMap = heightMap;
        light.reflectionShadeMap  = shadeMap;
        light.reflectionRect      = new Vector4(min.x, min.y, width, size);
        light.reflectionBakedFrom = from;
        EditorUtility.SetDirty(light);
        EditorSceneManager.MarkSceneDirty(scene);

        LevelSelectLight.Push();
        SceneView.RepaintAll();

        Debug.Log($"[LevelSelectReflection] Baked {size}×{size} over {width:0.#} m " +
                  $"({width / size * 100f:0.#} cm a texel), lit from {from} — {casters.Count} meshes ({summary})" +
                  (waterLeftOut > 0 ? $", {waterLeftOut} drawn as water left out" : "") +
                  $". Saved to {AssetDatabase.GetAssetPath(heightMap)} and {AssetDatabase.GetAssetPath(shadeMap)}.",
                  heightMap);
        return true;
    }

    /// <summary>
    /// The shadow bake's world, less anything drawn with a water shader, and the box round all of it.
    /// </summary>
    private static List<(Mesh mesh, Matrix4x4 toWorld)> FindWorld(Scene scene, out string summary,
                                                                 out int waterLeftOut, out Bounds world)
    {
        var casters = new List<(Mesh, Matrix4x4)>();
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

            casters.Add((mf.sharedMesh, r.localToWorldMatrix));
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
    /// A ray straight down through every texel's centre — the height it stops at, and that face's
    /// shade — then, for each texel that met something, a ray from there to the light. False if
    /// the bake was cancelled.
    /// </summary>
    private static bool CastRays(PhysicsScene physics, int size, Vector2 min, float texel, float top,
                                 float drop, Vector3 lightAt, out float[] heights, out byte[] shade)
    {
        heights = new float[size * size];
        shade   = new byte[size * size * 2];   // RG16: r facing the light, g reached by it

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

    // Refills the asset already there, so its GUID — and the light pointing at it — survives a
    // re-bake; makes a new one when the size or format no longer fits.
    private static Texture2D Refill(string path, int size, TextureFormat format, bool mips)
    {
        Directory.CreateDirectory(Folder);
        var map = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        bool fits = map != null && map.width == size && map.height == size && map.format == format &&
                    (map.mipmapCount > 1) == mips;
        if (fits) return map;

        if (map != null) AssetDatabase.DeleteAsset(path);
        return new Texture2D(size, size, format, mips, true) { name = Path.GetFileNameWithoutExtension(path) };
    }

    private static Texture2D Store(Texture2D map)
    {
        if (AssetDatabase.Contains(map)) EditorUtility.SetDirty(map);
        else AssetDatabase.CreateAsset(map, $"{Folder}/{map.name}.asset");
        return map;
    }
}
