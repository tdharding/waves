using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>What one entry in a <see cref="RendererPreset"/> draws.</summary>
public enum RendererPresetKind
{
    /// <summary>URP's Render Objects: objects on some layers drawn again with their own depth/material rules.</summary>
    DrawObjects,
    /// <summary>The dither / crash look over the whole picture (was DitheredEffectRenderFeature).</summary>
    DitherEffect,
    /// <summary>The screen pinch/bulge round ticked lollipop orbs (was PowerWarpRendererFeature).</summary>
    PowerWarp,
    /// <summary>The angel and boat outer glows (was GlowFXRendererFeature).</summary>
    GlowFX,
    /// <summary>One full-screen triangle with a material (was MainRenderTextureURPrendererscript).</summary>
    FullScreenShader,
    /// <summary>Unity's own SSAO feature on the renderer, switched and set from here.</summary>
    Ssao,
}

/// <summary>Which cameras an entry draws for.</summary>
public enum RendererPresetCameras
{
    /// <summary>Every camera: game, Scene view, cameras drawing into a render texture, previews.</summary>
    All,
    /// <summary>Game cameras drawing straight to the screen, and the Scene view.</summary>
    GameAndScene,
    /// <summary>Game cameras drawing straight to the screen.</summary>
    GameOnly,
}

/// <summary>
/// The renderer's feature list, held as a preset. <see cref="RendererPresetFeature"/> on the URP
/// renderer draws it, in this order; the Renderer Tuner edits it (working copy, Apply Live, Save).
/// </summary>
[CreateAssetMenu(menuName = "Rendering/Renderer Preset", fileName = "RendererPreset")]
public class RendererPreset : ScriptableObject
{
    public List<RendererPresetEntry> entries = new List<RendererPresetEntry>();

    /// <summary>Goes up on every edit, so the feature knows to rebuild its passes.</summary>
    [NonSerialized] public int changes;

    public void MarkChanged() => changes++;

    private void OnValidate() => MarkChanged();

    public void CopySettingsFrom(RendererPreset other)
    {
        entries = new List<RendererPresetEntry>();
        if (other != null)
            foreach (var e in other.entries)
                entries.Add(e?.Clone() ?? new RendererPresetEntry());
        MarkChanged();
    }

    // ─────────────────────────────────────────────────────────────
    // APPLY LIVE: the Renderer Tuner's working copy stands in for the preset it was loaded from
    // ─────────────────────────────────────────────────────────────

    static RendererPreset s_liveFor;
    static RendererPreset s_liveValues;

    /// <summary>While set, <see cref="Resolve"/> hands back <paramref name="values"/> for <paramref name="preset"/>.</summary>
    public static void SetLive(RendererPreset preset, RendererPreset values)
    {
        s_liveFor    = preset;
        s_liveValues = values;
        if (values != null) values.MarkChanged();
    }

    public static void EndLive()
    {
        if (s_liveFor != null) s_liveFor.MarkChanged();
        s_liveFor    = null;
        s_liveValues = null;
    }

    /// <summary>The values to draw for <paramref name="preset"/>: the tuner's while it is live, else its own.</summary>
    public static RendererPreset Resolve(RendererPreset preset)
        => preset != null && preset == s_liveFor && s_liveValues != null ? s_liveValues : preset;
}

[Serializable]
public class RendererPresetEntry
{
    public string name = "New Entry";
    public bool on = true;
    public RendererPresetKind kind;

    [Tooltip("Which cameras this entry draws for. Game Only and Game + Scene leave out game cameras " +
             "drawing into a render texture, and previews.")]
    public RendererPresetCameras cameras = RendererPresetCameras.All;

    [Tooltip("When in the frame this entry draws.")]
    public RenderPassEvent timing = RenderPassEvent.AfterRenderingOpaques;

    // ── Draw Objects (URP Render Objects) ──
    public RenderQueueType queue = RenderQueueType.Opaque;
    public LayerMask layers;
    [Tooltip("Shader pass names (LightMode tags) to draw. Empty = the usual URP ones.")]
    public string[] passNames = new string[0];
    public RenderObjects.RenderObjectsSettings.OverrideMaterialMode overrideMode =
        RenderObjects.RenderObjectsSettings.OverrideMaterialMode.None;
    public Material overrideMaterial;
    public int overrideMaterialPass;
    public Shader overrideShader;
    public int overrideShaderPass;
    public bool overrideDepth;
    public CompareFunction depthTest = CompareFunction.LessEqual;
    public bool depthWrite = true;
    public StencilStateData stencil = new StencilStateData();
    public RenderObjects.CustomCameraSettings cameraSettings = new RenderObjects.CustomCameraSettings();

    // ── Dither Effect, Power Warp, Glow FX, Full Screen Shader ──
    public Material material;

    // ── Glow FX ──
    [Tooltip("Renderers on this rendering layer get the angel's outer glow.")]
    public RenderingLayerMask glowLayer = 1u << 8;
    [Tooltip("Renderers on this rendering layer get the boat's outer glow.")]
    public RenderingLayerMask boatGlowLayer = 1u << 9;
    [Tooltip("Renderers on this rendering layer get the soul fish's outer glow. The Level Select boat " +
             "puts its soul fish on it.")]
    public RenderingLayerMask soulFishGlowLayer = SoulFishGlowLayerDefault;

    /// <summary>The eleventh rendering layer, "Soul Fish Glow" — the boat's soul fish is put on it.</summary>
    public const uint SoulFishGlowLayerDefault = 1u << 10;
    [Tooltip("Draws the glowing renderers' silhouette. Hidden/AngelGlowSilhouette when empty.")]
    public Shader silhouetteShader;

    // ── SSAO ──
    public RendererPresetSsao ssao = new RendererPresetSsao();

    public RendererPresetEntry Clone()
    {
        var c = (RendererPresetEntry)MemberwiseClone();
        c.passNames = passNames != null ? (string[])passNames.Clone() : new string[0];

        c.stencil = new StencilStateData();
        if (stencil != null)
        {
            c.stencil.overrideStencilState   = stencil.overrideStencilState;
            c.stencil.stencilReference       = stencil.stencilReference;
            c.stencil.stencilCompareFunction = stencil.stencilCompareFunction;
            c.stencil.passOperation          = stencil.passOperation;
            c.stencil.failOperation          = stencil.failOperation;
            c.stencil.zFailOperation         = stencil.zFailOperation;
        }

        c.cameraSettings = new RenderObjects.CustomCameraSettings();
        if (cameraSettings != null)
        {
            c.cameraSettings.overrideCamera     = cameraSettings.overrideCamera;
            c.cameraSettings.restoreCamera      = cameraSettings.restoreCamera;
            c.cameraSettings.offset             = cameraSettings.offset;
            c.cameraSettings.cameraFieldOfView  = cameraSettings.cameraFieldOfView;
        }

        c.ssao = ssao != null ? ssao.Clone() : new RendererPresetSsao();
        return c;
    }
}

/// <summary>
/// Unity's SSAO settings, as the Renderer Tuner writes them onto the SSAO feature. URP keeps
/// its enums internal, so the choices are held as their numbers (labels in the tuner).
/// </summary>
[Serializable]
public class RendererPresetSsao
{
    [Tooltip("0 = Blue Noise, 1 = Interleaved Gradient")]
    public int method = 1;
    [Tooltip("0 = Depth, 1 = Depth Normals")]
    public int source = 1;
    [Tooltip("0 = Low, 1 = Medium, 2 = High")]
    public int normalQuality = 1;
    public float intensity = 0.4f;
    public float directLightingStrength = 0.315f;
    public float radius = 0.3f;
    [Tooltip("0 = High, 1 = Medium, 2 = Low")]
    public int samples = 1;
    [Tooltip("0 = High, 1 = Medium, 2 = Low")]
    public int blurQuality = 0;
    public float falloff = 100f;
    public bool downsample;
    public bool afterOpaque;

    public RendererPresetSsao Clone() => (RendererPresetSsao)MemberwiseClone();
}
