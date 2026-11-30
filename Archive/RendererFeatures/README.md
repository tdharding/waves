# Renderer Features (before RendererPreset)

Archived 2026-11-21. These are copies of the renderer and its feature scripts as they were
before the list on `PC_Renderer` moved into a **RendererPreset** asset, drawn by one
**RendererPresetFeature** and edited in the **Renderer Tuner**.

## What was here

`Assets/Settings/PC_Renderer.asset` held 17 renderer features, in this order:

1. ScreenSpaceAmbientOcclusion (Unity's SSAO): on
2. SonarGrid (Render Objects)
3. BoatHidden (Render Objects, Before Rendering Transparents)
4. BoatHiddenTransparents (Render Objects)
5. BoatVisible (Render Objects)
6. SoulFish (Render Objects, **After Rendering**: the timing behind the
   "BlitFinalToBackBuffer/SoulFish/Draw UIToolkit/uGUI Overlay … 1222x675 vs 640x480" error)
7. MazeCollisionEdge (Render Objects)
8. MainRenderTextureURPrendererscript: off
9. MazeCenterFX (Render Objects)
10. VideoFXOverlay (DitheredEffectRenderFeature)
11. PowerWarpRendererFeature
12. DitheredEffectRenderFeature
13. GlowFXRendererFeature
14. WaterSplashFX (Render Objects)
15. soulfishglow (Render Objects): off
16. Explosions (Render Objects)
17. INDICATORS (Render Objects)

## Why it went

The renderer's inspector was the only place these could be read or changed, and the Render
Objects boxes gave no say over which cameras they ran on. The RendererPreset keeps the same
list in a preset (tuner, Apply Live, manual Save) and adds a Cameras setting per entry.

## What was kept

- Every pass draws exactly as before. Render Objects entries still use URP's own
  `RenderObjectsPass`. The four scripts' passes were copied into
  `Assets/ScriptsData/Rendering/` unchanged apart from where they live.
- SSAO is still Unity's own feature on `PC_Renderer`. The preset turns it on/off and sets its
  values.

## Restoring

Copy `Assets/Settings/PC_Renderer.asset` from here back over the live one (keep the live
`.meta`, the guid is the same). The four feature scripts must be back in `Assets/` for its
entries to load.
