using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// The passes RendererPresetFeature draws for the entries that are not URP Render Objects.
// Each one is the pass from its old renderer feature, copied unchanged apart from living here
// (the old features are in Archive/RendererFeatures/).

/// <summary>The dither / crash look over the whole picture. Was DitheredEffectRenderFeature's pass.</summary>
public class RendererPresetDitherPass : ScriptableRenderPass
{
    const string PassName = "DitherEffectPass";
    private Material blitMaterial;

    public void Setup(Material material)
    {
        blitMaterial = material;
        requiresIntermediateTexture = true;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (blitMaterial == null)
            return;

        UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

        // If URP resolved to back buffer, skip (cannot sample it)
        if (resourceData.isActiveTargetBackBuffer)
        {
            Debug.LogWarning(
                "RendererPreset Dither Effect skipped: camera is rendering directly to back buffer. " +
                "Move the entry earlier in the frame (Timing)."
            );
            return;
        }

        TextureHandle source = resourceData.activeColorTexture;

        var desc = renderGraph.GetTextureDesc(source);
        desc.name = $"CameraColor-{PassName}";
        desc.clearBuffer = false;

        TextureHandle destination = renderGraph.CreateTexture(desc);

        RenderGraphUtils.BlitMaterialParameters blitParams =
            new(source, destination, blitMaterial, 0);

        renderGraph.AddBlitPass(blitParams, passName: PassName);

        // Feed result back into camera color for downstream passes
        resourceData.cameraColor = destination;
    }
}

/// <summary>
/// The Power Warp on screen, with a material made from the Waves/PowerWarp shader. Was
/// PowerWarpRendererFeature's pass. Keep it before the dither / crash effect, so that one works
/// on the bent picture.
///
/// Each frame it asks <see cref="PowerWarp.Gather"/> for the warps in view. With none, it does
/// nothing at all. Otherwise it draws the ticked towers, the boat and the angel into a mask
/// (tested against the scene's depth), then bends the camera's picture round each orb, leaving
/// the masked pixels as they were.
/// </summary>
public class RendererPresetPowerWarpPass : ScriptableRenderPass
{
    // DEBUG: the GPU time of each of the warp's passes, read by FrameHitchLogger.
    public static readonly ProfilingSampler MaskSampler = new ProfilingSampler("PowerWarp.GPU.Mask");
    public static readonly ProfilingSampler GrowSampler = new ProfilingSampler("PowerWarp.GPU.Grow");
    public static readonly ProfilingSampler WarpSampler = new ProfilingSampler("PowerWarp.GPU.Warp");

    public static void RecordSamplers()
    {
        MaskSampler.enableRecording = true;
        GrowSampler.enableRecording = true;
        WarpSampler.enableRecording = true;
    }

    const int WarpPass = 0;
    const int MaskPass = 1;
    const int GrowPass = 2;

    static readonly int ShapeId  = Shader.PropertyToID("_PowerWarpShape");
    static readonly int BendId   = Shader.PropertyToID("_PowerWarpBend");
    static readonly int CountId  = Shader.PropertyToID("_PowerWarpCount");
    static readonly int AspectId = Shader.PropertyToID("_PowerWarpAspect");
    static readonly int MaskId   = Shader.PropertyToID("_PowerWarpMask");
    static readonly int GrownId  = Shader.PropertyToID("_PowerWarpMaskGrown");

    Material _material;
    readonly Vector4[] _shape = new Vector4[PowerWarp.Max];
    readonly Vector4[] _bend  = new Vector4[PowerWarp.Max];
    readonly List<Renderer>           _maskRenderers = new List<Renderer>();
    readonly List<PowerWarp.MaskMesh> _maskMeshes    = new List<PowerWarp.MaskMesh>();

    public void Setup(Material material)
    {
        _material = material;
        requiresIntermediateTexture = true;
    }

    class MaskData
    {
        public List<Renderer>           renderers;
        public List<PowerWarp.MaskMesh> meshes;
        public Material                 material;
    }

    class WarpData
    {
        public TextureHandle source;
        public TextureHandle mask;
        public TextureHandle grown;
        public Material      material;
    }

    class GrowData
    {
        public TextureHandle mask;
        public Material      material;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (_material == null) return;

        var resourceData = frameData.Get<UniversalResourceData>();
        var cameraData   = frameData.Get<UniversalCameraData>();

        // Rendering straight to the screen: there is no picture to read back.
        if (resourceData.isActiveTargetBackBuffer) return;

        var camera = cameraData.camera;
        int count  = PowerWarp.Gather(camera, _shape, _bend, _maskRenderers, _maskMeshes);
        if (count == 0) return;

        _material.SetVectorArray(ShapeId, _shape);
        _material.SetVectorArray(BendId, _bend);
        _material.SetInteger(CountId, count);
        _material.SetFloat(AspectId, camera.aspect);

        TextureHandle source = resourceData.activeColorTexture;
        var colourDesc = renderGraph.GetTextureDesc(source);

        // ── The mask: the towers, the boat and the angel, white where they are seen ──
        var maskDesc = colourDesc;
        maskDesc.name        = "PowerWarpMask";
        maskDesc.format      = GraphicsFormat.R8_UNorm;
        maskDesc.clearBuffer = true;
        maskDesc.clearColor  = Color.clear;
        TextureHandle mask = renderGraph.CreateTexture(maskDesc);

        using (var builder = renderGraph.AddRasterRenderPass<MaskData>("Power Warp Mask", out var data, MaskSampler))
        {
            data.renderers = _maskRenderers;
            data.meshes    = _maskMeshes;
            data.material  = _material;

            builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
            builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);
            builder.AllowPassCulling(false);

            builder.SetRenderFunc((MaskData d, RasterGraphContext ctx) =>
            {
                foreach (var r in d.renderers)
                {
                    if (r == null) continue;
                    int subs = SubMeshCount(r);
                    for (int s = 0; s < subs; s++)
                        ctx.cmd.DrawRenderer(r, d.material, s, MaskPass);
                }
                foreach (var m in d.meshes)
                {
                    if (m.mesh == null) continue;
                    for (int s = 0; s < m.mesh.subMeshCount; s++)
                        ctx.cmd.DrawMesh(m.mesh, m.matrix, d.material, s, MaskPass);
                }
            });
        }

        // ── The mask grown a couple of pixels all round, once, for the bend to keep clear of ──
        var grownDesc = maskDesc;
        grownDesc.name        = "PowerWarpMaskGrown";
        grownDesc.clearBuffer = false;
        TextureHandle grown = renderGraph.CreateTexture(grownDesc);

        using (var builder = renderGraph.AddRasterRenderPass<GrowData>("Power Warp Grow", out var data, GrowSampler))
        {
            data.mask     = mask;
            data.material = _material;

            builder.UseTexture(mask, AccessFlags.Read);
            builder.SetRenderAttachment(grown, 0, AccessFlags.Write);

            builder.SetRenderFunc((GrowData d, RasterGraphContext ctx) =>
            {
                Blitter.BlitTexture(ctx.cmd, d.mask, new Vector4(1f, 1f, 0f, 0f), d.material, GrowPass);
            });
        }

        // ── The bend, into a fresh copy of the picture that then becomes the camera's ──
        var warpedDesc = colourDesc;
        warpedDesc.name        = "CameraColor-PowerWarp";
        warpedDesc.clearBuffer = false;
        TextureHandle warped = renderGraph.CreateTexture(warpedDesc);

        using (var builder = renderGraph.AddRasterRenderPass<WarpData>("Power Warp", out var data, WarpSampler))
        {
            data.source   = source;
            data.mask     = mask;
            data.grown    = grown;
            data.material = _material;

            builder.UseTexture(source, AccessFlags.Read);
            builder.UseTexture(mask, AccessFlags.Read);
            builder.UseTexture(grown, AccessFlags.Read);
            builder.SetRenderAttachment(warped, 0, AccessFlags.Write);

            builder.SetRenderFunc((WarpData d, RasterGraphContext ctx) =>
            {
                d.material.SetTexture(MaskId, d.mask);
                d.material.SetTexture(GrownId, d.grown);
                Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, WarpPass);
            });
        }

        resourceData.cameraColor = warped;
    }

    static int SubMeshCount(Renderer r)
    {
        if (r is SkinnedMeshRenderer skinned)
            return skinned.sharedMesh != null ? skinned.sharedMesh.subMeshCount : 0;
        var filter = r.GetComponent<MeshFilter>();
        return filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 0;
    }
}

/// <summary>The angel, boat and soul fish outer glows. Was GlowFXRendererFeature's pass.</summary>
public class RendererPresetGlowPass : ScriptableRenderPass
{
    const string PassName = "GlowFXPass";
    Material blitMaterial;

    // Angel glow: everything on glowLayer drawn white into a silhouette, which GlowFXMask.hlsl
    // blurs into the outer glow. Only drawn while BrightnessGlowController has the glow up.
    // Boat glow and soul fish glow are the same again, each on its own layer, mask and knobs.
    Material silhouetteMaterial;
    uint glowLayer;
    uint boatGlowLayer;
    uint soulFishGlowLayer;

    static readonly int AngelGlowMaskPID       = Shader.PropertyToID("_AngelGlowMask");
    static readonly int AngelGlowOpacityPID    = Shader.PropertyToID("_AngelGlowOpacity");
    static readonly int BoatGlowMaskPID        = Shader.PropertyToID("_BoatGlowMask");
    static readonly int BoatGlowOpacityPID     = Shader.PropertyToID("_BoatGlowOpacity");
    static readonly int SoulFishGlowMaskPID    = Shader.PropertyToID("_SoulFishGlowMask");
    static readonly int SoulFishGlowOpacityPID = Shader.PropertyToID("_SoulFishGlowOpacity");

    static readonly List<ShaderTagId> ShaderTags = new()
    {
        new ShaderTagId("UniversalForward"),
        new ShaderTagId("UniversalForwardOnly"),
        new ShaderTagId("SRPDefaultUnlit"),
    };

    class SilhouettePassData
    {
        public RendererListHandle renderers;
    }

    public void Setup(Material mat, Material silhouette, uint layer, uint boatLayer, uint soulFishLayer)
    {
        blitMaterial = mat;
        silhouetteMaterial = silhouette;
        glowLayer = layer;
        boatGlowLayer = boatLayer;
        soulFishGlowLayer = soulFishLayer;
        requiresIntermediateTexture = true;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (blitMaterial == null) return;

        UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

        if (resourceData.isActiveTargetBackBuffer)
            return;

        TextureHandle source = resourceData.activeColorTexture;

        var desc = renderGraph.GetTextureDesc(source);
        desc.name = $"CameraColor-{PassName}";
        desc.clearBuffer = false;

        TextureHandle destination = renderGraph.CreateTexture(desc);

        TextureHandle silhouette = RecordSilhouette(renderGraph, frameData, resourceData, desc,
            glowLayer, AngelGlowOpacityPID, AngelGlowMaskPID, "AngelGlowSilhouette");
        TextureHandle boatSilhouette = RecordSilhouette(renderGraph, frameData, resourceData, desc,
            boatGlowLayer, BoatGlowOpacityPID, BoatGlowMaskPID, "BoatGlowSilhouette");
        TextureHandle soulFishSilhouette = RecordSilhouette(renderGraph, frameData, resourceData, desc,
            soulFishGlowLayer, SoulFishGlowOpacityPID, SoulFishGlowMaskPID, "SoulFishGlowSilhouette");

        RenderGraphUtils.BlitMaterialParameters p = new(source, destination, blitMaterial, 0);
        using (var builder = renderGraph.AddBlitPass(p, passName: PassName, returnBuilder: true))
        {
            if (silhouette.IsValid())
                builder.UseGlobalTexture(AngelGlowMaskPID);
            if (boatSilhouette.IsValid())
                builder.UseGlobalTexture(BoatGlowMaskPID);
            if (soulFishSilhouette.IsValid())
                builder.UseGlobalTexture(SoulFishGlowMaskPID);
        }

        resourceData.cameraColor = destination;
    }

    TextureHandle RecordSilhouette(RenderGraph renderGraph, ContextContainer frameData,
                                   UniversalResourceData resourceData, TextureDesc colorDesc,
                                   uint layer, int opacityPID, int maskPID, string name)
    {
        if (silhouetteMaterial == null || layer == 0) return TextureHandle.nullHandle;
        if (Shader.GetGlobalFloat(opacityPID) <= 0f) return TextureHandle.nullHandle;

        var renderingData = frameData.Get<UniversalRenderingData>();
        var cameraData    = frameData.Get<UniversalCameraData>();
        var lightData     = frameData.Get<UniversalLightData>();

        var desc = colorDesc;
        desc.name        = name;
        desc.format      = GraphicsFormat.R8_UNorm;
        desc.filterMode  = FilterMode.Bilinear;
        desc.wrapMode    = TextureWrapMode.Clamp;
        desc.clearBuffer = true;
        desc.clearColor  = Color.clear;
        TextureHandle silhouette = renderGraph.CreateTexture(desc);

        var drawing = RenderingUtils.CreateDrawingSettings(ShaderTags, renderingData, cameraData, lightData,
                                                           SortingCriteria.None);
        drawing.overrideMaterial = silhouetteMaterial;
        drawing.overrideMaterialPassIndex = 0;

        var filtering = new FilteringSettings(RenderQueueRange.all, ~0, layer);

        using (var builder = renderGraph.AddRasterRenderPass<SilhouettePassData>(name, out var data))
        {
            data.renderers = renderGraph.CreateRendererList(
                new RendererListParams(renderingData.cullResults, drawing, filtering));

            builder.UseRendererList(data.renderers);
            builder.SetRenderAttachment(silhouette, 0);
            // Tested against the scene's depth, so a rock in front of the angel cuts the glow too.
            builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);
            builder.SetGlobalTextureAfterPass(silhouette, maskPID);
            builder.SetRenderFunc((SilhouettePassData d, RasterGraphContext ctx) =>
                ctx.cmd.DrawRendererList(d.renderers));
        }

        return silhouette;
    }
}

/// <summary>One full-screen triangle drawn with a material. Was MainRenderTextureURPrendererscript's pass.</summary>
public class RendererPresetFullScreenPass : ScriptableRenderPass
{
    Material _material;

    public void Setup(Material material) => _material = material;

    private class PassData
    {
        public Material material;
    }

    static void ExecutePass(PassData data, RasterGraphContext context)
    {
        if (data.material == null)
            return;

        context.cmd.DrawProcedural(
            Matrix4x4.identity,
            data.material,
            0,
            MeshTopology.Triangles,
            3
        );
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        const string passName = "Fullscreen Shader Graph Pass";

        using (var builder =
               renderGraph.AddRasterRenderPass<PassData>(passName, out var passData))
        {
            UniversalResourceData resourceData =
                frameData.Get<UniversalResourceData>();

            passData.material = _material;

            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);

            builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
                ExecutePass(data, context));
        }
    }
}
