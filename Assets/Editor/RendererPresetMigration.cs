using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One-off: moves a URP renderer's feature list into a new <see cref="RendererPreset"/>.
///
/// Reads every feature on the renderer (the selected one, else PC_Renderer) in order and writes
/// it as a preset entry with the same settings. Then puts one <see cref="RendererPresetFeature"/>
/// on the renderer, where the first moved feature was, and takes the moved features off.
/// Unity's SSAO stays on the renderer (the preset gets an entry that switches and sets it), and
/// anything it does not know is left where it is.
///
/// The old features' scripts are read by name through their serialized fields, so this keeps
/// compiling once those scripts are archived. A copy of the renderer from before is in
/// Archive/RendererFeatures/.
/// </summary>
public static class RendererPresetMigration
{
    const string DefaultRenderer = "Assets/Settings/PC_Renderer.asset";

    [MenuItem("Tools/Rendering/Move Renderer Features Into RendererPreset", false, 201)]
    public static void Run()
    {
        var data = Selection.activeObject as UniversalRendererData
                   ?? AssetDatabase.LoadAssetAtPath<UniversalRendererData>(DefaultRenderer);
        if (data == null)
        {
            EditorUtility.DisplayDialog("RendererPreset", "Select a URP renderer (Universal Renderer Data) first.", "OK");
            return;
        }

        if (data.rendererFeatures.Any(f => f is RendererPresetFeature))
        {
            EditorUtility.DisplayDialog("RendererPreset",
                $"'{data.name}' already has a RendererPreset feature. Nothing moved.", "OK");
            return;
        }

        // ── Read the list ──
        var preset  = ScriptableObject.CreateInstance<RendererPreset>();
        var moved   = new List<ScriptableRendererFeature>();
        var kept    = new List<string>();
        int firstAt = -1;

        for (int i = 0; i < data.rendererFeatures.Count; i++)
        {
            var f = data.rendererFeatures[i];
            if (f == null) { kept.Add("(missing script)"); continue; }

            var entry = Read(f);
            if (entry == null) { kept.Add($"{f.name} ({f.GetType().Name})"); continue; }

            preset.entries.Add(entry);

            // SSAO is read into the preset but stays on the renderer: the preset drives it.
            if (entry.kind == RendererPresetKind.Ssao) { kept.Add($"{f.name} (driven by the preset)"); continue; }

            moved.Add(f);
            if (firstAt < 0) firstAt = i;
        }

        var sb = new StringBuilder();
        sb.Append($"Move {moved.Count} features from '{data.name}' into a new RendererPreset?\n\n");
        foreach (var e in preset.entries)
            sb.Append($"•  {e.name}  ({Label(e.kind)}{(e.on ? "" : ", off")})\n");
        if (kept.Count > 0)
            sb.Append("\nStaying on the renderer:\n").Append(string.Join("\n", kept.Select(k => "•  " + k))).Append('\n');
        sb.Append("\nA copy of the renderer from before is in Archive/RendererFeatures/.");

        if (moved.Count == 0 || !EditorUtility.DisplayDialog("RendererPreset", sb.ToString(), "Move", "Cancel"))
        {
            Object.DestroyImmediate(preset);
            return;
        }

        // ── The preset ──
        string folder = LevelSelectRiverPresetLibrary.EnsureFolder(RendererTuner.Folder);
        string path   = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{data.name}_RendererPreset.asset");
        AssetDatabase.CreateAsset(preset, path);

        // ── The one feature, where the first moved one was ──
        var feature = ScriptableObject.CreateInstance<RendererPresetFeature>();
        feature.name      = "RendererPreset";
        feature.preset    = preset;
        feature.hideFlags = HideFlags.HideInHierarchy;   // as URP's own Add Renderer Feature
        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long featureId);

        // Rebuild the renderer's list (and its id map, entry for entry) without the moved ones.
        var so       = new SerializedObject(data);
        var list     = so.FindProperty("m_RendererFeatures");
        var map      = so.FindProperty("m_RendererFeatureMap");
        var newList  = new List<(Object feature, long id)>();

        for (int i = 0; i < list.arraySize; i++)
        {
            var f  = list.GetArrayElementAtIndex(i).objectReferenceValue;
            long id = i < map.arraySize ? map.GetArrayElementAtIndex(i).longValue : 0;

            if (i == firstAt) newList.Add((feature, featureId));
            if (f is ScriptableRendererFeature srf && moved.Contains(srf)) continue;
            newList.Add((f, id));
        }

        list.arraySize = newList.Count;
        map.arraySize  = newList.Count;
        for (int i = 0; i < newList.Count; i++)
        {
            list.GetArrayElementAtIndex(i).objectReferenceValue = newList[i].feature;
            map.GetArrayElementAtIndex(i).longValue             = newList[i].id;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (var f in moved)
            Object.DestroyImmediate(f, true);   // the sub-asset itself

        data.SetDirty();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();

        Debug.Log($"[RendererPreset] Moved {moved.Count} features from {data.name} into {path}. " +
                  $"Kept on the renderer: {(kept.Count > 0 ? string.Join(", ", kept) : "none")}.");

        RendererTuner.Open(preset);
    }

    public static string Label(RendererPresetKind kind) => kind switch
    {
        RendererPresetKind.DrawObjects      => "Draw Objects",
        RendererPresetKind.DitherEffect     => "Dither Effect",
        RendererPresetKind.PowerWarp        => "Power Warp",
        RendererPresetKind.GlowFX           => "Glow FX",
        RendererPresetKind.FullScreenShader => "Full Screen Shader",
        RendererPresetKind.Ssao             => "SSAO",
        _                                   => kind.ToString(),
    };

    // ─────────────────────────────────────────────────────────────
    // ONE FEATURE → ONE ENTRY (null = not one we know)
    // ─────────────────────────────────────────────────────────────

    static RendererPresetEntry Read(ScriptableRendererFeature f)
    {
        var e = new RendererPresetEntry { name = f.name, on = f.isActive, cameras = RendererPresetCameras.All };
        var so = new SerializedObject(f);

        if (f is RenderObjects ro)
        {
            var s = ro.settings;
            e.kind                 = RendererPresetKind.DrawObjects;
            e.timing               = s.Event;
            e.queue                = s.filterSettings.RenderQueueType;
            e.layers               = s.filterSettings.LayerMask;
            e.passNames            = s.filterSettings.PassNames != null ? (string[])s.filterSettings.PassNames.Clone() : new string[0];
            e.overrideMode         = s.overrideMode;
            e.overrideMaterial     = s.overrideMaterial;
            e.overrideMaterialPass = s.overrideMaterialPassIndex;
            e.overrideShader       = s.overrideShader;
            e.overrideShaderPass   = s.overrideShaderPassIndex;
            e.overrideDepth        = s.overrideDepthState;
            e.depthTest            = s.depthCompareFunction;
            e.depthWrite           = s.enableWrite;

            e.stencil.overrideStencilState   = s.stencilSettings.overrideStencilState;
            e.stencil.stencilReference       = s.stencilSettings.stencilReference;
            e.stencil.stencilCompareFunction = s.stencilSettings.stencilCompareFunction;
            e.stencil.passOperation          = s.stencilSettings.passOperation;
            e.stencil.failOperation          = s.stencilSettings.failOperation;
            e.stencil.zFailOperation         = s.stencilSettings.zFailOperation;

            e.cameraSettings.overrideCamera    = s.cameraSettings.overrideCamera;
            e.cameraSettings.restoreCamera     = s.cameraSettings.restoreCamera;
            e.cameraSettings.offset            = s.cameraSettings.offset;
            e.cameraSettings.cameraFieldOfView = s.cameraSettings.cameraFieldOfView;
            return e;
        }

        if (f is ScreenSpaceAmbientOcclusion)
        {
            e.kind = RendererPresetKind.Ssao;
            var a = e.ssao;
            a.method                 = Int(so, "m_Settings.AOMethod", a.method);
            a.source                 = Int(so, "m_Settings.Source", a.source);
            a.normalQuality          = Int(so, "m_Settings.NormalSamples", a.normalQuality);
            a.intensity              = Float(so, "m_Settings.Intensity", a.intensity);
            a.directLightingStrength = Float(so, "m_Settings.DirectLightingStrength", a.directLightingStrength);
            a.radius                 = Float(so, "m_Settings.Radius", a.radius);
            a.samples                = Int(so, "m_Settings.Samples", a.samples);
            a.blurQuality            = Int(so, "m_Settings.BlurQuality", a.blurQuality);
            a.falloff                = Float(so, "m_Settings.Falloff", a.falloff);
            a.downsample             = Bool(so, "m_Settings.Downsample", a.downsample);
            a.afterOpaque            = Bool(so, "m_Settings.AfterOpaque", a.afterOpaque);
            return e;
        }

        switch (f.GetType().Name)
        {
            case "DitheredEffectRenderFeature":
                e.kind     = RendererPresetKind.DitherEffect;
                e.timing   = (RenderPassEvent)Int(so, "injectionPoint", (int)RenderPassEvent.AfterRendering);
                e.material = Obj<Material>(so, "material");
                return e;

            case "PowerWarpRendererFeature":
                e.kind     = RendererPresetKind.PowerWarp;
                e.timing   = (RenderPassEvent)Int(so, "injectionPoint", (int)RenderPassEvent.BeforeRenderingPostProcessing);
                e.material = Obj<Material>(so, "material");
                return e;

            case "GlowFXRendererFeature":
                e.kind             = RendererPresetKind.GlowFX;
                e.timing           = (RenderPassEvent)Int(so, "injectionPoint", (int)RenderPassEvent.AfterRenderingPostProcessing);
                e.material         = Obj<Material>(so, "material");
                e.glowLayer        = Bits(so, "glowLayer", e.glowLayer);
                e.boatGlowLayer    = Bits(so, "boatGlowLayer", e.boatGlowLayer);
                e.silhouetteShader = Obj<Shader>(so, "silhouetteShader");
                return e;

            case "MainRenderTextureURPrendererscript":
                e.kind     = RendererPresetKind.FullScreenShader;
                e.timing   = RenderPassEvent.AfterRenderingOpaques;   // fixed in that script
                e.material = Obj<Material>(so, "settings.fullscreenMaterial");
                return e;
        }

        return null;
    }

    static int Int(SerializedObject so, string path, int fallback)
    {
        var p = so.FindProperty(path);
        return p != null ? p.intValue : fallback;
    }

    static float Float(SerializedObject so, string path, float fallback)
    {
        var p = so.FindProperty(path);
        return p != null ? p.floatValue : fallback;
    }

    static bool Bool(SerializedObject so, string path, bool fallback)
    {
        var p = so.FindProperty(path);
        return p != null ? p.boolValue : fallback;
    }

    static T Obj<T>(SerializedObject so, string path) where T : Object
        => so.FindProperty(path)?.objectReferenceValue as T;

    static RenderingLayerMask Bits(SerializedObject so, string path, RenderingLayerMask fallback)
    {
        var p = so.FindProperty(path + ".m_Bits");
        return p != null ? (RenderingLayerMask)p.uintValue : fallback;
    }
}
