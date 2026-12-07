using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Draws a <see cref="RendererPreset"/>: every entry on the preset's list becomes a pass, queued
/// in list order. Put it on the URP renderer in place of the separate Render Objects / effect
/// features; edit the list in the Renderer Tuner (Tools > Rendering > Renderer Tuner).
///
/// The passes are rebuilt whenever the preset (or the tuner's live working copy) changes.
/// SSAO entries are not drawn here: Unity's SSAO feature stays on the renderer and the tuner
/// switches and sets it.
/// </summary>
public class RendererPresetFeature : ScriptableRendererFeature
{
    [Tooltip("The list this renderer draws. Edit it in the Renderer Tuner.")]
    public RendererPreset preset;

    // One per entry, built from it.
    class Slot
    {
        public RendererPresetEntry           entry;
        public RenderObjectsPass             drawObjects;
        public RendererPresetDitherPass      dither;
        public RendererPresetPowerWarpPass   powerWarp;
        public RendererPresetGlowPass        glow;
        public Material                      glowSilhouette;
        public RendererPresetFullScreenPass  fullScreen;
    }

    readonly List<Slot> _slots = new List<Slot>();
    RendererPreset _builtFrom;
    int            _builtChanges = -1;

    public override void Create()
    {
        RendererPresetPowerWarpPass.RecordSamplers();
        Clear();   // built on the next frame, from whatever the preset resolves to then
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var values = RendererPreset.Resolve(preset);
        if (values == null) return;

        if (values != _builtFrom || values.changes != _builtChanges || _slots.Count != values.entries.Count)
            Build(values);

        ref var cameraData = ref renderingData.cameraData;

        foreach (var slot in _slots)
        {
            var e = slot.entry;
            if (e == null || !e.on || !Wanted(e.cameras, ref cameraData)) continue;

            switch (e.kind)
            {
                case RendererPresetKind.DrawObjects:
                    // As URP's Render Objects: never in asset previews or into a depth-only target.
                    if (cameraData.cameraType == CameraType.Preview ||
                        UniversalRenderer.IsOffscreenDepthTexture(ref cameraData)) break;
                    renderer.EnqueuePass(slot.drawObjects);
                    break;

                case RendererPresetKind.DitherEffect:
                    if (e.material == null) break;
                    slot.dither.Setup(e.material);
                    renderer.EnqueuePass(slot.dither);
                    break;

                case RendererPresetKind.PowerWarp:
                    // As before: the warps are gathered for game cameras only.
                    if (e.material == null || cameraData.cameraType != CameraType.Game) break;
                    slot.powerWarp.Setup(e.material);
                    renderer.EnqueuePass(slot.powerWarp);
                    break;

                case RendererPresetKind.GlowFX:
                    if (e.material == null) break;
                    slot.glow.Setup(e.material, slot.glowSilhouette, e.glowLayer, e.boatGlowLayer,
                                    e.soulFishGlowLayer);
                    renderer.EnqueuePass(slot.glow);
                    break;

                case RendererPresetKind.FullScreenShader:
                    slot.fullScreen.Setup(e.material);
                    renderer.EnqueuePass(slot.fullScreen);
                    break;

                // Ssao: Unity's own feature on the renderer draws it.
            }
        }
    }

    static bool Wanted(RendererPresetCameras cameras, ref CameraData cameraData)
    {
        bool screenGame = cameraData.cameraType == CameraType.Game && cameraData.targetTexture == null;
        switch (cameras)
        {
            case RendererPresetCameras.GameOnly:     return screenGame;
            case RendererPresetCameras.GameAndScene: return screenGame || cameraData.cameraType == CameraType.SceneView;
            default:                                 return true;
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PASSES FROM ENTRIES
    // ─────────────────────────────────────────────────────────────

    void Build(RendererPreset values)
    {
        Clear();
        _builtFrom    = values;
        _builtChanges = values.changes;

        foreach (var e in values.entries)
        {
            var slot = new Slot { entry = e };
            _slots.Add(slot);
            if (e == null) continue;

            switch (e.kind)
            {
                case RendererPresetKind.DrawObjects:
                    slot.drawObjects = MakeDrawObjects(e);
                    break;

                case RendererPresetKind.DitherEffect:
                    slot.dither = new RendererPresetDitherPass
                    {
                        renderPassEvent = e.timing,
                        requiresIntermediateTexture = true
                    };
                    break;

                case RendererPresetKind.PowerWarp:
                    slot.powerWarp = new RendererPresetPowerWarpPass { renderPassEvent = e.timing };
                    break;

                case RendererPresetKind.GlowFX:
                    slot.glow = new RendererPresetGlowPass
                    {
                        renderPassEvent = e.timing,
                        requiresIntermediateTexture = true
                    };
                    var shader = e.silhouetteShader != null ? e.silhouetteShader : Shader.Find("Hidden/AngelGlowSilhouette");
                    if (shader != null) slot.glowSilhouette = CoreUtils.CreateEngineMaterial(shader);
                    break;

                case RendererPresetKind.FullScreenShader:
                    slot.fullScreen = new RendererPresetFullScreenPass { renderPassEvent = e.timing };
                    break;
            }
        }
    }

    // The same as URP's Render Objects feature builds its pass.
    static RenderObjectsPass MakeDrawObjects(RendererPresetEntry e)
    {
        var timing = e.timing < RenderPassEvent.BeforeRenderingPrePasses
            ? RenderPassEvent.BeforeRenderingPrePasses
            : e.timing;

        var pass = new RenderObjectsPass(e.name, timing, e.passNames, e.queue, e.layers, e.cameraSettings);

        switch (e.overrideMode)
        {
            case RenderObjects.RenderObjectsSettings.OverrideMaterialMode.None:
                pass.overrideMaterial = null;
                pass.overrideShader   = null;
                break;
            case RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Material:
                pass.overrideMaterial          = e.overrideMaterial;
                pass.overrideMaterialPassIndex = e.overrideMaterialPass;
                pass.overrideShader            = null;
                break;
            case RenderObjects.RenderObjectsSettings.OverrideMaterialMode.Shader:
                pass.overrideMaterial        = null;
                pass.overrideShader          = e.overrideShader;
                pass.overrideShaderPassIndex = e.overrideShaderPass;
                break;
        }

        if (e.overrideDepth)
            pass.SetDepthState(e.depthWrite, e.depthTest);

        if (e.stencil != null && e.stencil.overrideStencilState)
            pass.SetStencilState(e.stencil.stencilReference, e.stencil.stencilCompareFunction,
                                 e.stencil.passOperation, e.stencil.failOperation, e.stencil.zFailOperation);

        return pass;
    }

    void Clear()
    {
        foreach (var slot in _slots)
            if (slot.glowSilhouette != null) CoreUtils.Destroy(slot.glowSilhouette);
        _slots.Clear();
        _builtFrom    = null;
        _builtChanges = -1;
    }

    protected override void Dispose(bool disposing) => Clear();
}
