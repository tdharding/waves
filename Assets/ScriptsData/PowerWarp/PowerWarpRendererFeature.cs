using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The Power Warp on screen. Add to the URP renderer, with a material made from the
/// Waves/PowerWarp shader. Keep it before the dither / crash effect, so that one works
/// on the bent picture.
///
/// Each frame, for the game camera, it asks <see cref="PowerWarp.Gather"/> for the warps in view.
/// With none, it does nothing at all. Otherwise it draws the ticked towers, the boat and the angel
/// into a mask (tested against the scene's depth), then bends the camera's picture round each orb,
/// leaving the masked pixels as they were.
/// </summary>
public class PowerWarpRendererFeature : ScriptableRendererFeature
{
    [Tooltip("When in the frame the warp happens. Before Rendering Post Processing bends the scene " +
             "before bloom and grading are put on it.")]
    public RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingPostProcessing;

    [Tooltip("A material made from the Waves/PowerWarp shader.")]
    public Material material;

    PowerWarpPass _pass;

    // DEBUG: the GPU time of each of the warp's passes, read by FrameHitchLogger.
    public static readonly ProfilingSampler MaskSampler = new ProfilingSampler("PowerWarp.GPU.Mask");
    public static readonly ProfilingSampler GrowSampler = new ProfilingSampler("PowerWarp.GPU.Grow");
    public static readonly ProfilingSampler WarpSampler = new ProfilingSampler("PowerWarp.GPU.Warp");

    public override void Create()
    {
        MaskSampler.enableRecording = true;
        GrowSampler.enableRecording = true;
        WarpSampler.enableRecording = true;

        _pass = new PowerWarpPass { renderPassEvent = injectionPoint };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null) return;
        if (renderingData.cameraData.cameraType != CameraType.Game) return;

        _pass.Setup(material);
        renderer.EnqueuePass(_pass);
    }

    class PowerWarpPass : ScriptableRenderPass
    {
        const int WarpPass = 0;
        const int MaskPass = 1;
        const int GrowPass = 2;

        static readonly int ShapeId  = Shader.PropertyToID("_PowerWarpShape");
        static readonly int BendId   = Shader.PropertyToID("_PowerWarpBend");
        static readonly int CountId  = Shader.PropertyToID("_PowerWarpCount");
        static readonly int AspectId = Shader.PropertyToID("_PowerWarpAspect");
        static readonly int MaskId   = Shader.PropertyToID("_PowerWarpMask");
        static readonly int GrownId  = Shader.PropertyToID("_PowerWarpMaskGrown");
        static readonly int GradientsId = Shader.PropertyToID("_PowerWarpGradients");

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
            _material.SetTexture(GradientsId, PowerWarp.GradientTexture);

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
}
