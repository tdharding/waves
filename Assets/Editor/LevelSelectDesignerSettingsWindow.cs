using UnityEditor;
using UnityEngine;

/// <summary>
/// The Level Select Designer's canvas display settings, kept in EditorPrefs (a window preference,
/// not saved to the data asset). Every change repaints the open designers.
/// </summary>
public static class LevelSelectDesignerSettings
{
    public static readonly int[] MapResolutions = { 64, 128, 256, 512, 1024 };

    // ── Canvas height map ──
    public static bool  MapOn       { get => GetB("MapOn",      true);  set => SetB("MapOn",      value); }
    public static float MapOpacity  { get => GetF("MapOpacity", 1f);    set => SetF("MapOpacity", value); }
    public static int   MapRes      { get => GetI("MapRes",     256);   set => SetI("MapRes",     value); }
    public static bool  MapDragLow  { get => GetB("MapDragLow", true);  set => SetB("MapDragLow", value); }
    public static bool  MapShade    { get => GetB("MapShade",   true);  set => SetB("MapShade",   value); }
    public static bool  MapNoise    { get => GetB("MapNoise",   false); set => SetB("MapNoise",   value); }
    public static bool  MapCuts     { get => GetB("MapCuts",    true);  set => SetB("MapCuts",    value); }

    // The Shading gradient: left = the lowest ground on the map, middle = the base hill's top, right = the highest.
    // Kept in EditorPrefs as "mode|t,r,g,b;t,r,g,b;…" (colour keys only — the map is opaque).
    // The default is the old fixed greys: 0.05 at the bottom, the tile grey flat, white at the top.
    const string MapGradientDefault = "0|0,0.05,0.05,0.05;0.5,0.38,0.38,0.38;1,1,1,1";
    static string   _mapGradientText;
    static Gradient _mapGradient;

    /// <summary>The prefs text the gradient is stored as; changes whenever the gradient does.</summary>
    public static string MapGradientText => EditorPrefs.GetString(Prefix + "MapGradient", MapGradientDefault);

    public static Gradient MapGradient
    {
        get
        {
            string text = MapGradientText;
            if (_mapGradient == null || text != _mapGradientText)
            {
                _mapGradient     = ParseGradient(text) ?? ParseGradient(MapGradientDefault);
                _mapGradientText = text;
            }
            return _mapGradient;
        }
        set
        {
            var inv  = System.Globalization.CultureInfo.InvariantCulture;
            var keys = value.colorKeys;
            var sb   = new System.Text.StringBuilder(((int)value.mode).ToString(inv)).Append('|');
            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0) sb.Append(';');
                var c = keys[i].color;
                sb.Append(keys[i].time.ToString("R", inv)).Append(',')
                  .Append(c.r.ToString("R", inv)).Append(',')
                  .Append(c.g.ToString("R", inv)).Append(',')
                  .Append(c.b.ToString("R", inv));
            }
            EditorPrefs.SetString(Prefix + "MapGradient", sb.ToString());
            Changed();
        }
    }

    static Gradient ParseGradient(string text)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sty = System.Globalization.NumberStyles.Float;
        string[] halves = text.Split('|');
        if (halves.Length != 2 || !int.TryParse(halves[0], sty, inv, out int mode)) return null;

        var keys = new System.Collections.Generic.List<GradientColorKey>();
        foreach (string part in halves[1].Split(';'))
        {
            string[] f = part.Split(',');
            if (f.Length != 4
                || !float.TryParse(f[0], sty, inv, out float t) || !float.TryParse(f[1], sty, inv, out float r)
                || !float.TryParse(f[2], sty, inv, out float g) || !float.TryParse(f[3], sty, inv, out float b)) return null;
            keys.Add(new GradientColorKey(new Color(r, g, b, 1f), t));
        }
        if (keys.Count == 0) return null;

        var grad = new Gradient { mode = (GradientMode)mode };
        grad.SetKeys(keys.ToArray(), new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return grad;
    }

    // ── Contour lines (over the canvas height map) ──
    public static bool  ContourOn          { get => GetB("ContourOn", false);          set => SetB("ContourOn", value); }
    // The major lines' opacity; the other lines draw at 0.7/0.9 of it (their old alphas).
    public static float ContourOpacity     { get => GetF("ContourOpacity", 0.9f);      set => SetF("ContourOpacity", value); }
    public static float ContourInterval    { get => GetF("ContourInterval", 0.25f);    set => SetF("ContourInterval", value); }
    public static float ContourWidth       { get => GetF("ContourWidth", 1.5f);        set => SetF("ContourWidth", value); }
    public static Color ContourColour      { get => GetRGB("ContourColour", new Color(0.15f, 0.15f, 0.15f)); set => SetRGB("ContourColour", value); }
    public static int   ContourMajorEvery  { get => GetI("ContourMajorEvery", 4);      set => SetI("ContourMajorEvery", value); }
    public static float ContourMajorWidth  { get => GetF("ContourMajorWidth", 3f);     set => SetF("ContourMajorWidth", value); }
    public static Color ContourMajorColour { get => GetRGB("ContourMajorColour", new Color(0.05f, 0.05f, 0.05f)); set => SetRGB("ContourMajorColour", value); }
    public static bool  ContourByHeight    { get => GetB("ContourByHeight", false);    set => SetB("ContourByHeight", value); }

    // ── Hill points (Landscape mode) ──
    public static bool  ShowHillPoints    { get => GetB("ShowHillPoints", true);        set => SetB("ShowHillPoints", value); }
    public static float HillPointsOpacity { get => GetF("HillPointsOpacity", 1f);       set => SetF("HillPointsOpacity", value); }
    public static float HillRingWidth     { get => GetF("HillRingWidth", 3f);           set => SetF("HillRingWidth", value); }
    public static Color HillRingColour    { get => GetRGB("HillRingColour", Color.white);  set => SetRGB("HillRingColour", value); }
    public static Color HillSelectedColour{ get => GetRGB("HillSelColour",  Color.yellow); set => SetRGB("HillSelColour",  value); }
    public static float HillDotSize       { get => GetF("HillDotSize", 4f);             set => SetF("HillDotSize", value); }
    public static float HillSelDotSize    { get => GetF("HillSelDotSize", 4f);          set => SetF("HillSelDotSize", value); }
    public static Color HillDotColour     { get => GetRGB("HillDotColour",  Color.white);  set => SetRGB("HillDotColour",  value); }

    // ── Landscape mode ──
    // How see-through the river runs, pools and everything built on them draw while in Landscape mode.
    public static float LandscapeStructureOpacity { get => GetF("LandscapeStructureOpacity", 0.35f); set => SetF("LandscapeStructureOpacity", value); }
    // Off, Landscape mode leaves out the plain river node dots.
    public static bool  LandscapeShowRiverNodes   { get => GetB("LandscapeShowRiverNodes", false);   set => SetB("LandscapeShowRiverNodes", value); }
    // Off, Landscape mode leaves out the spikes.
    public static bool  LandscapeShowSpikes       { get => GetB("LandscapeShowSpikes", false);       set => SetB("LandscapeShowSpikes", value); }
    // Off, Landscape mode leaves out the junction diamonds.
    public static bool  LandscapeShowJunctions    { get => GetB("LandscapeShowJunctions", false);    set => SetB("LandscapeShowJunctions", value); }
    // Off, Landscape mode leaves out the arenas: their nodes, rings and entrances.
    public static bool  LandscapeShowArenas       { get => GetB("LandscapeShowArenas", false);       set => SetB("LandscapeShowArenas", value); }
    // Off, Landscape mode leaves out the soul paths.
    public static bool  LandscapeShowSoulPaths    { get => GetB("LandscapeShowSoulPaths", false);    set => SetB("LandscapeShowSoulPaths", value); }
    // Each Landscape Mode row's opacity, over its layer's own while in Landscape mode.
    public static float LandscapeRiverNodesOpacity { get => GetF("LandscapeRiverNodesOpacity", 1f); set => SetF("LandscapeRiverNodesOpacity", value); }
    public static float LandscapeSpikesOpacity     { get => GetF("LandscapeSpikesOpacity",     1f); set => SetF("LandscapeSpikesOpacity",     value); }
    public static float LandscapeJunctionsOpacity  { get => GetF("LandscapeJunctionsOpacity",  1f); set => SetF("LandscapeJunctionsOpacity",  value); }
    public static float LandscapeArenasOpacity     { get => GetF("LandscapeArenasOpacity",     1f); set => SetF("LandscapeArenasOpacity",     value); }
    public static float LandscapeSoulPathsOpacity  { get => GetF("LandscapeSoulPathsOpacity",  1f); set => SetF("LandscapeSoulPathsOpacity",  value); }

    // ── Node dots ──
    public static bool  ShowRiverNodes    { get => GetB("ShowRiverNodes", true);         set => SetB("ShowRiverNodes", value); }
    public static float RiverNodesOpacity { get => GetF("RiverNodesOpacity", 1f);        set => SetF("RiverNodesOpacity", value); }
    public static float NodeDotSize       { get => GetF("NodeDotSize", 6f);              set => SetF("NodeDotSize", value); }
    public static Color NodeDotColour     { get => GetRGB("NodeDotColour", Color.gray);    set => SetRGB("NodeDotColour", value); }
    public static float NodeSelRingSize   { get => GetF("NodeSelRingSize", 10f);         set => SetF("NodeSelRingSize", value); }
    public static float NodeSelRingWidth  { get => GetF("NodeSelRingWidth", 3f);         set => SetF("NodeSelRingWidth", value); }
    public static Color NodeSelColour     { get => GetRGB("NodeSelColour", Color.white);   set => SetRGB("NodeSelColour", value); }
    // ── Camera ──
    // Off, the canvas draws no cameras at all: neither the Cinematic node symbols nor the shot cameras.
    public static bool  ShowCameras       { get => GetB("ShowCameras", true);            set => SetB("ShowCameras", value); }
    // Every camera gizmo's opacity, over each one's own below.
    public static float CamerasOpacity    { get => GetF("CamerasOpacity", 1f);           set => SetF("CamerasOpacity", value); }
    public static bool  CameraSymbol      { get => GetB("CameraSymbol", true);           set => SetB("CameraSymbol", value); }
    public static float CameraSymbolOpacity { get => GetF("CameraSymbolOpacity", 1f);    set => SetF("CameraSymbolOpacity", value); }
    public static bool  CameraInfluenceSymbol { get => GetB("CameraInfluenceSymbol", true); set => SetB("CameraInfluenceSymbol", value); }
    public static float CameraInfluenceSymbolOpacity { get => GetF("CameraInfluenceSymbolOpacity", 1f); set => SetF("CameraInfluenceSymbolOpacity", value); }
    public static float CameraSymbolSize  { get => GetF("CameraSymbolSize", 12f);        set => SetF("CameraSymbolSize", value); }
    public static Color CameraSymbolColour{ get => GetRGB("CameraSymbolColour", Color.white); set => SetRGB("CameraSymbolColour", value); }
    public static bool  ShotCameras       { get => GetB("ShotCameras", true);            set => SetB("ShotCameras", value); }
    public static float ShotCamerasOpacity{ get => GetF("ShotCamerasOpacity", 1f);       set => SetF("ShotCamerasOpacity", value); }
    public static float ShotCameraSize    { get => GetF("ShotCameraSize", 14f);          set => SetF("ShotCameraSize", value); }
    public static Color ShotCameraColour  { get => GetRGB("ShotCameraColour", new Color(0.8f, 0.8f, 0.8f)); set => SetRGB("ShotCameraColour", value); }
    public static bool  ShowPlaytestBoat  { get => GetB("ShowPlaytestBoat", true);       set => SetB("ShowPlaytestBoat", value); }
    public static float PlaytestBoatOpacity { get => GetF("PlaytestBoatOpacity", 1f);    set => SetF("PlaytestBoatOpacity", value); }
    public static Color PlaytestBoatColour{ get => GetRGB("PlaytestBoatColour", new Color(0.45f, 0.85f, 1f)); set => SetRGB("PlaytestBoatColour", value); }
    public static bool  ShowLiveBoat      { get => GetB("ShowLiveBoat", true);           set => SetB("ShowLiveBoat", value); }
    public static float LiveBoatOpacity   { get => GetF("LiveBoatOpacity", 1f);          set => SetF("LiveBoatOpacity", value); }

    // ── Junctions ──
    public static bool  ShowJunctions     { get => GetB("ShowJunctions", true);          set => SetB("ShowJunctions", value); }
    public static float JunctionsOpacity  { get => GetF("JunctionsOpacity", 1f);         set => SetF("JunctionsOpacity", value); }
    public static float JunctionSize      { get => GetF("JunctionSize", 8f);             set => SetF("JunctionSize", value); }
    public static float JunctionWidth     { get => GetF("JunctionWidth", 2f);            set => SetF("JunctionWidth", value); }
    public static Color JunctionColour    { get => GetRGB("JunctionColour", Color.yellow); set => SetRGB("JunctionColour", value); }
    public static Color JunctionSelColour { get => GetRGB("JunctionSelColour", Color.white); set => SetRGB("JunctionSelColour", value); }
    public static Color JunctionHighlightColour { get => GetRGB("JunctionHiColour", new Color(1f, 0.85f, 0f)); set => SetRGB("JunctionHiColour", value); }

    // ── Soul routes ──
    public static bool  SoulShow          { get => GetB("SoulShow", true);               set => SetB("SoulShow", value); }
    public static bool  SoulRouteColours  { get => GetB("SoulRouteColours", true);       set => SetB("SoulRouteColours", value); }
    public static Color SoulRouteColour   { get => GetRGB("SoulRouteColour", new Color(0.6f, 0.9f, 1f)); set => SetRGB("SoulRouteColour", value); }
    // Show Bands' opacity: the unselected bands.
    public static float SoulBandOpacity   { get => GetF("SoulBandOpacity", 0.22f);       set => SetF("SoulBandOpacity", value); }
    public static float SoulSelBandOpacity{ get => GetF("SoulSelBandOpacity", 0.5f);     set => SetF("SoulSelBandOpacity", value); }
    public static bool  SoulPoints        { get => GetB("SoulPoints", true);             set => SetB("SoulPoints", value); }
    public static float SoulPointsOpacity { get => GetF("SoulPointsOpacity", 1f);        set => SetF("SoulPointsOpacity", value); }
    public static Color SoulDotColour     { get => GetRGB("SoulDotColour", Color.black);   set => SetRGB("SoulDotColour", value); }
    public static bool  SoulArrows        { get => GetB("SoulArrows", true);             set => SetB("SoulArrows", value); }
    public static float SoulArrowsOpacity { get => GetF("SoulArrowsOpacity", 0.6f);      set => SetF("SoulArrowsOpacity", value); }
    public static bool  SoulArrowsAll     { get => GetB("SoulArrowsAll", false);         set => SetB("SoulArrowsAll", value); }
    public static float SoulArrowScale    { get => GetF("SoulArrowScale", 1f);           set => SetF("SoulArrowScale", value); }
    public static Color SoulArrowColour   { get => GetRGB("SoulArrowColour", Color.black); set => SetRGB("SoulArrowColour", value); }
    // Pixels across the stop sign drawn on a soul path stop off point in the Souls tool.
    public static bool  ShowSoulStopSigns { get => GetB("ShowSoulStopSigns", true);      set => SetB("ShowSoulStopSigns", value); }
    public static float SoulStopSignsOpacity { get => GetF("SoulStopSignsOpacity", 1f);  set => SetF("SoulStopSignsOpacity", value); }
    public static float SoulStopSignSize  { get => GetF("SoulStopSignSize", 12f);         set => SetF("SoulStopSignSize", value); }
    public static Color SoulStopSignColour{ get => GetRGB("SoulStopSignColour", new Color(0.85f, 0.1f, 0.1f)); set => SetRGB("SoulStopSignColour", value); }

    // ── Rivers ──
    public static bool  RiverColours      { get => GetB("RiverColours", true);           set => SetB("RiverColours", value); }
    public static bool  RiverOutline      { get => GetB("RiverOutline", true);           set => SetB("RiverOutline", value); }
    public static float RiverOutlineOpacity { get => GetF("RiverOutlineOpacity", 1f);    set => SetF("RiverOutlineOpacity", value); }
    public static bool  RiverArrows       { get => GetB("RiverArrows", true);            set => SetB("RiverArrows", value); }
    public static float RiverArrowOpacity { get => GetF("RiverArrowOpacity", 1f);        set => SetF("RiverArrowOpacity", value); }
    public static float RiverArrowSize    { get => GetF("RiverArrowSize", 7f);           set => SetF("RiverArrowSize", value); }
    public static float RiverArrowWidth   { get => GetF("RiverArrowWidth", 2f);          set => SetF("RiverArrowWidth", value); }
    public static Color RiverArrowColour  { get => GetRGB("RiverArrowColour", Color.white); set => SetRGB("RiverArrowColour", value); }
    public static float RiverOutlineWidth { get => GetF("RiverOutlineWidth", 2f);        set => SetF("RiverOutlineWidth", value); }
    public static Color RiverOutlineColour{ get => GetRGB("RiverOutlineColour", new Color(0.75f, 0.75f, 0.75f)); set => SetRGB("RiverOutlineColour", value); }
    public static bool  RiverFill         { get => GetB("RiverFill", true);              set => SetB("RiverFill", value); }
    public static float RiverFillOpacity  { get => GetF("RiverFillOpacity", 0.25f);      set => SetF("RiverFillOpacity", value); }

    // ── Arenas ──
    public static bool  ArenaOutline      { get => GetB("ArenaOutline", true);           set => SetB("ArenaOutline", value); }
    // The ring's opacity; the faint ring outside it draws at 0.12/0.35 of it (their old alphas).
    public static float ArenaOutlineOpacity { get => GetF("ArenaOutlineOpacity", 0.35f); set => SetF("ArenaOutlineOpacity", value); }
    public static float ArenaOutlineWidth { get => GetF("ArenaOutlineWidth", 2f);        set => SetF("ArenaOutlineWidth", value); }
    public static Color ArenaOutlineColour   { get => GetRGB("ArenaOutlineColour",   new Color(1f, 0.7f, 0.2f)); set => SetRGB("ArenaOutlineColour",   value); }
    public static Color ArenaOuterRingColour { get => GetRGB("ArenaOuterRingColour", new Color(1f, 0.7f, 0.2f)); set => SetRGB("ArenaOuterRingColour", value); }
    public static bool  ArenaFill         { get => GetB("ArenaFill", true);              set => SetB("ArenaFill", value); }
    public static float ArenaFillOpacity  { get => GetF("ArenaFillOpacity", 0.15f);      set => SetF("ArenaFillOpacity", value); }
    public static Color ArenaFillColour   { get => GetRGB("ArenaFillColour", new Color(1f, 0.7f, 0.2f)); set => SetRGB("ArenaFillColour", value); }

    public static Color RiverSingleColour { get => GetRGB("RiverSingleColour", new Color(0.8f, 0.8f, 0.8f)); set => SetRGB("RiverSingleColour", value); }

    /// <summary>A river or pool's editor colour as the canvas draws it: its own, or the one River Colour shared by all when River Colours is off.</summary>
    public static Color RiverColour(Color c) => RiverColours ? c : RiverSingleColour;

    // ── Pipes ──
    public static float PipeNodeSize        { get => GetF("PipeNodeSize", 4.5f);          set => SetF("PipeNodeSize", value); }
    // Gizmo Visibility > Elements > Pipes' opacity.
    public static float PipeOpacity         { get => GetF("PipeOpacity", 1f);             set => SetF("PipeOpacity", value); }
    public static Color PipeBodyColour      { get => GetRGB("PipeBodyColour",    new Color(0.55f, 0.72f, 0.78f));  set => SetRGB("PipeBodyColour",    value); }
    public static Color PipeBoreColour      { get => GetRGB("PipeBoreColour",    new Color(0.22f, 0.3f,  0.33f));  set => SetRGB("PipeBoreColour",    value); }
    public static Color PipeSelBodyColour   { get => GetRGB("PipeSelBodyColour", new Color(0.92f, 0.92f, 0.92f)); set => SetRGB("PipeSelBodyColour", value); }
    public static Color PipeSelBoreColour   { get => GetRGB("PipeSelBoreColour", new Color(0.45f, 0.45f, 0.45f)); set => SetRGB("PipeSelBoreColour", value); }
    public static Color PipeSupportColour   { get => GetRGB("PipeSupportColour", new Color(1f, 0.85f, 0.4f));        set => SetRGB("PipeSupportColour", value); }
    public static Color PipeSelColour       { get => GetRGB("PipeSelColour",     Color.yellow);                          set => SetRGB("PipeSelColour",     value); }
    public static Color PipeOwnHeightColour { get => GetRGB("PipeOwnHeightColour", new Color(1f, 0.6f, 0.15f));      set => SetRGB("PipeOwnHeightColour", value); }
    public static Color PipeOutlineColour   { get => GetRGB("PipeOutlineColour", new Color(0.1f, 0.1f, 0.1f));     set => SetRGB("PipeOutlineColour", value); }
    public static Color PipeGhostColour     { get => GetRGB("PipeGhostColour",   Color.white);                           set => SetRGB("PipeGhostColour",   value); }
    public static float PipeHubReach        { get => GetF("PipeHubReach", 3f);            set => SetF("PipeHubReach", value); }

    // ── Walls ──
    public static float WallNodeSize        { get => GetF("WallNodeSize", 4.5f);          set => SetF("WallNodeSize", value); }
    public static Color WallBodyColour      { get => GetRGB("WallBodyColour",    new Color(0.72f, 0.66f, 0.58f));  set => SetRGB("WallBodyColour",    value); }
    public static Color WallSelBodyColour   { get => GetRGB("WallSelBodyColour", new Color(0.92f, 0.92f, 0.92f)); set => SetRGB("WallSelBodyColour", value); }
    public static Color WallTowerColour     { get => GetRGB("WallTowerColour",   new Color(0.3f, 0.26f, 0.22f));  set => SetRGB("WallTowerColour",   value); }
    public static Color WallSelColour       { get => GetRGB("WallSelColour",     Color.yellow);                          set => SetRGB("WallSelColour",     value); }
    public static Color WallOwnHeightColour { get => GetRGB("WallOwnHeightColour", new Color(1f, 0.6f, 0.15f));      set => SetRGB("WallOwnHeightColour", value); }
    public static Color WallOutlineColour   { get => GetRGB("WallOutlineColour", new Color(0.1f, 0.1f, 0.1f));     set => SetRGB("WallOutlineColour", value); }
    public static Color WallGhostColour     { get => GetRGB("WallGhostColour",   Color.white);                           set => SetRGB("WallGhostColour",   value); }

    // ── Fog Zones ──
    // The canvas sheets, bounds and handles take Gizmo Visibility > Elements > Fog Zones' opacity.
    public static Color FogZoneFillColour    { get => GetRGB("FogZoneFillColour",    Color.white); set => SetRGB("FogZoneFillColour",    value); }
    public static Color FogZoneSelFillColour { get => GetRGB("FogZoneSelFillColour", Color.white); set => SetRGB("FogZoneSelFillColour", value); }
    public static float FogTriggerWidth      { get => GetF("FogTriggerWidth", 2f);                                set => SetF("FogTriggerWidth", value); }
    public static Color FogTriggerColour     { get => GetRGB("FogTriggerColour",     Color.white); set => SetRGB("FogTriggerColour",     value); }
    public static Color FogTriggerSelColour  { get => GetRGB("FogTriggerSelColour",  Color.white); set => SetRGB("FogTriggerSelColour",  value); }
    // Scene view only, so these keep their own alpha.
    public static Color FogSceneMeshColour   { get => GetC("FogSceneMeshColour",   new Color(1f, 1f, 1f, 0.35f)); set => SetC("FogSceneMeshColour",   value); }
    public static Color FogSceneMeshSelColour{ get => GetC("FogSceneMeshSelColour",new Color(1f, 1f, 1f, 0.80f)); set => SetC("FogSceneMeshSelColour",value); }
    public static float FogZoneHandleSize     { get => GetF("FogZoneHandleSize", 6f);                              set => SetF("FogZoneHandleSize", value); }
    public static float FogZoneHandleSelSize  { get => GetF("FogZoneHandleSelSize", 8f);                           set => SetF("FogZoneHandleSelSize", value); }
    public static Color FogZoneHandleColour   { get => GetRGB("FogZoneHandleColour",    new Color(0.7f, 0.7f, 0.7f)); set => SetRGB("FogZoneHandleColour",    value); }
    public static Color FogZoneHandleSelColour{ get => GetRGB("FogZoneHandleSelColour", Color.white);                set => SetRGB("FogZoneHandleSelColour", value); }

    // ── Fog Repellers ──
    public static bool  ShowFogRepelRadius      { get => GetB("ShowFogRepelRadius", true);                                   set => SetB("ShowFogRepelRadius", value); }
    // The selected edge's opacity; the rest draw fainter in their old proportions (edge 0.35,
    // selected fill 0.16, fill 0.08 against the selected edge's 0.7).
    public static float FogRepelOpacity         { get => GetF("FogRepelOpacity", 0.7f);                                      set => SetF("FogRepelOpacity", value); }
    public static Color FogRepelFillColour      { get => GetRGB("FogRepelFillColour",      Color.white); set => SetRGB("FogRepelFillColour",      value); }
    public static Color FogRepelSelFillColour   { get => GetRGB("FogRepelSelFillColour",   Color.white); set => SetRGB("FogRepelSelFillColour",   value); }
    public static float FogRepelEdgeWidth       { get => GetF("FogRepelEdgeWidth", 2f);                                      set => SetF("FogRepelEdgeWidth", value); }
    public static Color FogRepelEdgeColour      { get => GetRGB("FogRepelEdgeColour",      Color.white); set => SetRGB("FogRepelEdgeColour",      value); }
    public static Color FogRepelSelEdgeColour   { get => GetRGB("FogRepelSelEdgeColour",   Color.white); set => SetRGB("FogRepelSelEdgeColour",   value); }

    // ── Gizmo visibility ──
    public static bool  ShowPerchRadius   { get => GetB("ShowPerchRadius", true);        set => SetB("ShowPerchRadius", value); }
    // The selected perch's range; the others draw at half of it.
    public static float PerchRadiusOpacity{ get => GetF("PerchRadiusOpacity", 0.16f);    set => SetF("PerchRadiusOpacity", value); }

    // The reach of every interact point in the scene — how near the boat has to come to press E.
    public static bool  ShowInteractReach       { get => GetB("ShowInteractReach", true);                               set => SetB("ShowInteractReach", value); }
    // The edge's opacity; the fill draws at 0.12/0.9 of it (their old alphas).
    public static float InteractReachOpacity    { get => GetF("InteractReachOpacity", 0.9f);                            set => SetF("InteractReachOpacity", value); }
    public static Color InteractReachFillColour { get => GetRGB("InteractReachFillColour", new Color(1f, 0.85f, 0.3f)); set => SetRGB("InteractReachFillColour", value); }
    public static float InteractReachEdgeWidth  { get => GetF("InteractReachEdgeWidth", 2f);                                set => SetF("InteractReachEdgeWidth", value); }
    public static Color InteractReachEdgeColour { get => GetRGB("InteractReachEdgeColour", new Color(1f, 0.85f, 0.3f));  set => SetRGB("InteractReachEdgeColour", value); }

    // One tick per canvas element type — off leaves that type undrawn on the map.
    public static bool  ShowSoulRoutes        { get => GetB("ShowSoulRoutes",        true); set => SetB("ShowSoulRoutes",        value); }
    public static bool  ShowSpikes            { get => GetB("ShowSpikes",            true); set => SetB("ShowSpikes",            value); }
    public static bool  ShowNomKabarTrees     { get => GetB("ShowNomKabarTrees",     true); set => SetB("ShowNomKabarTrees",     value); }
    public static bool  ShowBlobStructures    { get => GetB("ShowBlobStructures",    true); set => SetB("ShowBlobStructures",    value); }
    public static bool  ShowStructureSpheres  { get => GetB("ShowStructureSpheres",  true); set => SetB("ShowStructureSpheres",  value); }
    public static bool  ShowStructures        { get => GetB("ShowStructures",        true); set => SetB("ShowStructures",        value); }
    public static bool  ShowTowers            { get => GetB("ShowTowers",            true); set => SetB("ShowTowers",            value); }
    public static bool  ShowPipes             { get => GetB("ShowPipes",             true); set => SetB("ShowPipes",             value); }
    public static bool  ShowWalls             { get => GetB("ShowWalls",             true); set => SetB("ShowWalls",             value); }
    public static bool  ShowOutposts          { get => GetB("ShowOutposts",          true); set => SetB("ShowOutposts",          value); }
    public static bool  ShowWalkways          { get => GetB("ShowWalkways",          true); set => SetB("ShowWalkways",          value); }
    public static bool  ShowRimWalls          { get => GetB("ShowRimWalls",          true); set => SetB("ShowRimWalls",          value); }
    public static bool  ShowBridges           { get => GetB("ShowBridges",           true); set => SetB("ShowBridges",           value); }
    public static bool  ShowArchways          { get => GetB("ShowArchways",          true); set => SetB("ShowArchways",          value); }
    public static bool  ShowPortholes         { get => GetB("ShowPortholes",         true); set => SetB("ShowPortholes",         value); }
    public static bool  ShowFogZones          { get => GetB("ShowFogZones",          true); set => SetB("ShowFogZones",          value); }
    public static bool  ShowPerches           { get => GetB("ShowPerches",           true); set => SetB("ShowPerches",           value); }
    public static bool  ShowLightingZones     { get => GetB("ShowLightingZones",     true); set => SetB("ShowLightingZones",     value); }

    // Each element type's opacity on the map (Pipes' is PipeOpacity, above).
    public static float SoulRoutesOpacity       { get => GetF("SoulRoutesOpacity",       1f); set => SetF("SoulRoutesOpacity",       value); }
    public static float SpikesOpacity           { get => GetF("SpikesOpacity",           1f); set => SetF("SpikesOpacity",           value); }
    public static float NomKabarTreesOpacity    { get => GetF("NomKabarTreesOpacity",    1f); set => SetF("NomKabarTreesOpacity",    value); }
    public static float BlobStructuresOpacity   { get => GetF("BlobStructuresOpacity",   1f); set => SetF("BlobStructuresOpacity",   value); }
    public static float StructureSpheresOpacity { get => GetF("StructureSpheresOpacity", 1f); set => SetF("StructureSpheresOpacity", value); }
    public static float StructuresOpacity       { get => GetF("StructuresOpacity",       1f); set => SetF("StructuresOpacity",       value); }
    public static float TowersOpacity           { get => GetF("TowersOpacity",           1f); set => SetF("TowersOpacity",           value); }
    public static float WallsOpacity            { get => GetF("WallsOpacity",            1f); set => SetF("WallsOpacity",            value); }
    public static float OutpostsOpacity         { get => GetF("OutpostsOpacity",         1f); set => SetF("OutpostsOpacity",         value); }
    public static float WalkwaysOpacity         { get => GetF("WalkwaysOpacity",         1f); set => SetF("WalkwaysOpacity",         value); }
    public static float RimWallsOpacity         { get => GetF("RimWallsOpacity",         1f); set => SetF("RimWallsOpacity",         value); }
    public static float BridgesOpacity          { get => GetF("BridgesOpacity",          1f); set => SetF("BridgesOpacity",          value); }
    public static float ArchwaysOpacity         { get => GetF("ArchwaysOpacity",         1f); set => SetF("ArchwaysOpacity",         value); }
    public static float PortholesOpacity        { get => GetF("PortholesOpacity",        1f); set => SetF("PortholesOpacity",        value); }
    public static float FogZonesOpacity         { get => GetF("FogZonesOpacity",         1f); set => SetF("FogZonesOpacity",         value); }
    public static float PerchesOpacity          { get => GetF("PerchesOpacity",          1f); set => SetF("PerchesOpacity",          value); }
    public static float LightingZonesOpacity    { get => GetF("LightingZonesOpacity",    1f); set => SetF("LightingZonesOpacity",    value); }

    // ── Navigation ──
    public static bool  InvertPanX        { get => GetB("InvertPanX", false);            set => SetB("InvertPanX", value); }
    public static bool  InvertPanY        { get => GetB("InvertPanY", false);            set => SetB("InvertPanY", value); }

    // ── Editing ──
    // Seconds a value field waits after its last edit before what it shapes rebuilds.
    public static float RebuildDelay      { get => Mathf.Max(0f, GetF("RebuildDelay", 0.35f)); set => SetF("RebuildDelay", Mathf.Max(0f, value)); }

    // ── Playtesting ──
    // On, a playtest opens the GameTesterTool window as it launches; off, it launches without it.
    public static bool  PlaytestOpensGameTester { get => GetB("PlaytestOpensGameTester", true); set => SetB("PlaytestOpensGameTester", value); }

    const string Prefix = "LSD_Settings_";

    static bool  GetB(string k, bool d)  => EditorPrefs.GetBool (Prefix + k, d);
    static int   GetI(string k, int d)   => EditorPrefs.GetInt  (Prefix + k, d);
    static float GetF(string k, float d) => EditorPrefs.GetFloat(Prefix + k, d);
    static Color GetC(string k, Color d)
        => ColorUtility.TryParseHtmlString("#" + EditorPrefs.GetString(Prefix + k, ColorUtility.ToHtmlStringRGBA(d)), out var c) ? c : d;

    static void SetB(string k, bool v)  { EditorPrefs.SetBool (Prefix + k, v); Changed(); }
    static void SetI(string k, int v)   { EditorPrefs.SetInt  (Prefix + k, v); Changed(); }
    static void SetF(string k, float v) { EditorPrefs.SetFloat(Prefix + k, v); Changed(); }
    static void SetC(string k, Color v) { EditorPrefs.SetString(Prefix + k, ColorUtility.ToHtmlStringRGBA(v)); Changed(); }

    // The canvas colours: no alpha of their own — how solid each draws is its Gizmo Visibility
    // slider's. An alpha saved before is read back as 1.
    static Color GetRGB(string k, Color d) { var c = GetC(k, d); c.a = 1f; return c; }
    static void  SetRGB(string k, Color v) { v.a = 1f; SetC(k, v); }

    static void Changed()
    {
        // Every designer built on the shared core — the Level Select and Interior Designers both read these.
        foreach (var w in Resources.FindObjectsOfTypeAll<DesignerCore>()) w.Repaint();
        SceneView.RepaintAll();
    }
}


/// <summary>
/// A small dockable companion to the Level Select Designer that gathers its canvas display
/// settings in one place, so they can be tuned while watching the canvas update live.
/// A Section dropdown at the top picks which group of settings is shown.
/// </summary>
public class LevelSelectDesignerSettingsWindow : EditorWindow
{
    Vector2 _scroll;

    static readonly string[] Sections =
    {
        "Landscape", "Node Dots", "Junctions",
        "Rivers", "Arenas", "Soul Routes", "Gizmo Visibility",
        "Pipes", "Walls", "Navigation", "Editing", "Fog", "Camera", "Playtesting",
    };

    const string SectionPref = "LSD_Settings_Section";

    [MenuItem("Tools/Level Design/Level Select Designer Settings", false, 121)]
    public static void Open()
    {
        var w = GetWindow<LevelSelectDesignerSettingsWindow>(false, "Level Select Settings", true);
        w.minSize = new Vector2(300f, 240f);
        w.Show();
    }

    void OnGUI()
    {
        float prevLW = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 170f;

        EditorGUILayout.Space(4);
        int section = Mathf.Clamp(EditorPrefs.GetInt(SectionPref, 0), 0, Sections.Length - 1);
        int picked  = EditorGUILayout.Popup("Section", section, Sections);
        if (picked != section) { EditorPrefs.SetInt(SectionPref, picked); _scroll = Vector2.zero; }

        EditorGUILayout.Space(6);
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        switch (picked)
        {
            case 0: DrawLandscape();  break;
            case 1: DrawNodeDots();   break;
            case 2: DrawJunctions();  break;
            case 3: DrawRivers();     break;
            case 4: DrawArenas();     break;
            case 5: DrawSoulRoutes(); break;
            case 6: DrawGizmos();     break;
            case 7: DrawPipes();      break;
            case 8: DrawWalls();      break;
            case 9: DrawNavigation(); break;
            case 10: DrawEditing();   break;
            case 11: DrawFog();       break;
            case 12: DrawCamera();    break;
            case 13: DrawPlaytesting(); break;
        }

        EditorGUILayout.EndScrollView();
        EditorGUIUtility.labelWidth = prevLW;
    }

    // Everything the landscape shows on the canvas, one header per group.
    static void DrawLandscape()
    {
        Header("Canvas Height Map", first: true);
        DrawHeightMap();
        Header("Contours");
        DrawContours();
        Header("Hill Points");
        DrawHillPoints();
        Header("Landscape Mode");
        DrawRiverStructures();
    }

    static void Header(string title, bool first = false)
    {
        if (!first) EditorGUILayout.Space(12);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
    }

    static void DrawHeightMap()
    {
        bool on = LevelSelectDesignerSettings.MapOn;
        using (new EditorGUI.DisabledScope(!on))
        {
            var res  = LevelSelectDesignerSettings.MapResolutions;
            int pick = Mathf.Max(0, System.Array.IndexOf(res, LevelSelectDesignerSettings.MapRes));
            int next = EditorGUILayout.Popup("Resolution", pick, System.Array.ConvertAll(res, r => r.ToString()));
            if (next != pick)
                LevelSelectDesignerSettings.MapRes = res[next];

            Toggle("Low Res While Dragging", "Drops to 64 while a hill is dragged or a slider held, full again on release.",
                   LevelSelectDesignerSettings.MapDragLow, v => LevelSelectDesignerSettings.MapDragLow = v);
            Toggle("Shading", "Colours the ground by its height from the gradient below: a simple height tone, not the scene's lighting. Off = flat grey.",
                   LevelSelectDesignerSettings.MapShade, v => LevelSelectDesignerSettings.MapShade = v);
            using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.MapShade))
            {
                EditorGUI.BeginChangeCheck();
                var grad = EditorGUILayout.GradientField(
                    new GUIContent("Height Gradient", "Left = the lowest ground on the map, middle = the top of the " +
                                                      "base hill (the tile base with none), right = the highest."),
                    LevelSelectDesignerSettings.MapGradient, false);
                if (EditorGUI.EndChangeCheck()) LevelSelectDesignerSettings.MapGradient = grad;
            }
            Toggle("Rocky Noise", "Adds the hills' rocky noise to the height.",
                   LevelSelectDesignerSettings.MapNoise, v => LevelSelectDesignerSettings.MapNoise = v);
            Toggle("River Cuts", "Cuts the runs and pools out, as the scene does.",
                   LevelSelectDesignerSettings.MapCuts, v => LevelSelectDesignerSettings.MapCuts = v);

            var designers = Resources.FindObjectsOfTypeAll<LevelDesigner>();
            string status = designers.Length > 0 ? designers[0].LandscapeMapStatus : null;
            if (status != null) EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
        }
    }

    static void DrawContours()
    {
        EditorGUILayout.LabelField("Lines of equal height over the Canvas Height Map, rocky noise included " +
                                   "(even with the map's own Rocky Noise off). Needs the height map shown.", EditorStyles.wordWrappedMiniLabel);

        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ContourOn))
        {
            Slider(new GUIContent("Interval (m)", "The height between one line and the next."),
                   LevelSelectDesignerSettings.ContourInterval, 0.01f, 5f, v => LevelSelectDesignerSettings.ContourInterval = v);
            Slider("Line Width (px)", LevelSelectDesignerSettings.ContourWidth, 0.5f, 10f, v => LevelSelectDesignerSettings.ContourWidth = v);
            Toggle("Colour by Height", "Each line takes the Height Gradient's colour at its own height, in place of Line and " +
                                       "Major Line Colour. Turn the map's Shading off to see them — on a shaded map each " +
                                       "line matches the ground under it.",
                   LevelSelectDesignerSettings.ContourByHeight, v => LevelSelectDesignerSettings.ContourByHeight = v);
            Colour("Line Colour", LevelSelectDesignerSettings.ContourColour, v => LevelSelectDesignerSettings.ContourColour = v);

            EditorGUILayout.Space(6);
            int every = EditorGUILayout.IntSlider(
                new GUIContent("Major Line Every", "Every Nth line is drawn as a major line, counted from the top of the base hill. 1 = all lines major."),
                LevelSelectDesignerSettings.ContourMajorEvery, 1, 20);
            if (every != LevelSelectDesignerSettings.ContourMajorEvery) LevelSelectDesignerSettings.ContourMajorEvery = every;
            Slider("Major Line Width (px)", LevelSelectDesignerSettings.ContourMajorWidth, 0.5f, 10f, v => LevelSelectDesignerSettings.ContourMajorWidth = v);
            Colour("Major Line Colour", LevelSelectDesignerSettings.ContourMajorColour, v => LevelSelectDesignerSettings.ContourMajorColour = v);

            var designers = Resources.FindObjectsOfTypeAll<LevelDesigner>();
            string status = designers.Length > 0 ? designers[0].LandscapeContourStatus : null;
            if (status != null) EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
        }
    }

    static void DrawHillPoints()
    {
        EditorGUILayout.LabelField("Shown in Landscape mode.", EditorStyles.miniLabel);

        Slider("Ring Width (px)", LevelSelectDesignerSettings.HillRingWidth, 1f, 20f, v => LevelSelectDesignerSettings.HillRingWidth = v);

        Colour("Ring Colour",     LevelSelectDesignerSettings.HillRingColour,     v => LevelSelectDesignerSettings.HillRingColour     = v);
        Colour("Selected Colour", LevelSelectDesignerSettings.HillSelectedColour, v => LevelSelectDesignerSettings.HillSelectedColour = v);

        Slider("Centre Dot Size (px)", LevelSelectDesignerSettings.HillDotSize, 0f, 20f, v => LevelSelectDesignerSettings.HillDotSize = v);
        Slider("Selected Dot Size (px)", LevelSelectDesignerSettings.HillSelDotSize, 0f, 20f, v => LevelSelectDesignerSettings.HillSelDotSize = v);
        Colour("Centre Dot Colour", LevelSelectDesignerSettings.HillDotColour, v => LevelSelectDesignerSettings.HillDotColour = v);
    }

    static void DrawNodeDots()
    {
        Slider("Dot Size (px)", LevelSelectDesignerSettings.NodeDotSize, 1f, 30f, v => LevelSelectDesignerSettings.NodeDotSize = v);

        using (new EditorGUI.DisabledScope(LevelSelectDesignerSettings.RiverColours))
            Colour(new GUIContent("Dot Colour", "Used while River Colours (Rivers section) is off; on, each dot takes its river's colour."),
                   LevelSelectDesignerSettings.NodeDotColour, v => LevelSelectDesignerSettings.NodeDotColour = v);

        Slider("Selected Ring Size (px)",  LevelSelectDesignerSettings.NodeSelRingSize,  2f, 40f, v => LevelSelectDesignerSettings.NodeSelRingSize  = v);
        Slider("Selected Ring Width (px)", LevelSelectDesignerSettings.NodeSelRingWidth, 1f, 20f, v => LevelSelectDesignerSettings.NodeSelRingWidth = v);
        Colour("Selected Colour", LevelSelectDesignerSettings.NodeSelColour, v => LevelSelectDesignerSettings.NodeSelColour = v);

        EditorGUILayout.Space(6);
        Colour(new GUIContent("Playtest Boat Colour", "The second boat on the map, standing where Play From Playtest Position starts the boat (placed with the ⊙ beside it, under PLAYTEST)."),
               LevelSelectDesignerSettings.PlaytestBoatColour, v => LevelSelectDesignerSettings.PlaytestBoatColour = v);
    }

    static void DrawJunctions()
    {
        Slider("Size (px)",       LevelSelectDesignerSettings.JunctionSize,  2f, 40f, v => LevelSelectDesignerSettings.JunctionSize  = v);
        Slider("Line Width (px)", LevelSelectDesignerSettings.JunctionWidth, 1f, 20f, v => LevelSelectDesignerSettings.JunctionWidth = v);

        Colour("Colour",          LevelSelectDesignerSettings.JunctionColour,    v => LevelSelectDesignerSettings.JunctionColour    = v);
        Colour("Selected Colour", LevelSelectDesignerSettings.JunctionSelColour, v => LevelSelectDesignerSettings.JunctionSelColour = v);
        Colour(new GUIContent("Highlight Colour", "The junction picked in the Junctions list."),
               LevelSelectDesignerSettings.JunctionHighlightColour, v => LevelSelectDesignerSettings.JunctionHighlightColour = v);
    }

    static void DrawRivers()
    {
        Toggle("River Colours", "Draws each river and pool in its own colour. Off, they all share River Colour.",
               LevelSelectDesignerSettings.RiverColours, v => LevelSelectDesignerSettings.RiverColours = v);
        using (new EditorGUI.DisabledScope(LevelSelectDesignerSettings.RiverColours))
            Colour(new GUIContent("River Colour", "The one colour every river and pool is drawn in while River Colours is off."),
                   LevelSelectDesignerSettings.RiverSingleColour, v => LevelSelectDesignerSettings.RiverSingleColour = v);

        EditorGUILayout.Space(6);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.RiverOutline))
        {
            Slider("Outline Width (px)", LevelSelectDesignerSettings.RiverOutlineWidth, 1f, 20f, v => LevelSelectDesignerSettings.RiverOutlineWidth = v);

            using (new EditorGUI.DisabledScope(LevelSelectDesignerSettings.RiverColours))
                Colour(new GUIContent("Outline Colour", "Used while River Colours is off; on, each outline takes its river's colour."),
                       LevelSelectDesignerSettings.RiverOutlineColour, v => LevelSelectDesignerSettings.RiverOutlineColour = v);
        }

        EditorGUILayout.Space(6);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.RiverArrows))
        {
            Slider("Arrow Size (px)",  LevelSelectDesignerSettings.RiverArrowSize,  2f, 40f, v => LevelSelectDesignerSettings.RiverArrowSize  = v);
            Slider("Arrow Width (px)", LevelSelectDesignerSettings.RiverArrowWidth, 1f, 20f, v => LevelSelectDesignerSettings.RiverArrowWidth = v);

            using (new EditorGUI.DisabledScope(LevelSelectDesignerSettings.RiverColours))
                Colour(new GUIContent("Arrow Colour", "Used while River Colours is off; on, each arrow takes its river's colour."),
                       LevelSelectDesignerSettings.RiverArrowColour, v => LevelSelectDesignerSettings.RiverArrowColour = v);
        }
    }

    static void DrawArenas()
    {
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ArenaOutline))
        {
            Slider("Outline Width (px)", LevelSelectDesignerSettings.ArenaOutlineWidth, 1f, 20f, v => LevelSelectDesignerSettings.ArenaOutlineWidth = v);

            Colour("Outline Colour",    LevelSelectDesignerSettings.ArenaOutlineColour,   v => LevelSelectDesignerSettings.ArenaOutlineColour   = v);
            Colour("Outer Ring Colour", LevelSelectDesignerSettings.ArenaOuterRingColour, v => LevelSelectDesignerSettings.ArenaOuterRingColour = v);
        }

        EditorGUILayout.Space(6);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ArenaFill))
            Colour("Fill Colour", LevelSelectDesignerSettings.ArenaFillColour, v => LevelSelectDesignerSettings.ArenaFillColour = v);
    }

    static void DrawSoulRoutes()
    {
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.SoulShow))
        {
            Toggle("Route Colours", "Each route in its own colour. Off, they all share Route Colour.",
                   LevelSelectDesignerSettings.SoulRouteColours, v => LevelSelectDesignerSettings.SoulRouteColours = v);
            using (new EditorGUI.DisabledScope(LevelSelectDesignerSettings.SoulRouteColours))
                Colour("Route Colour", LevelSelectDesignerSettings.SoulRouteColour, v => LevelSelectDesignerSettings.SoulRouteColour = v);

            Slider(new GUIContent("Selected Band Opacity", "The selected route's band. The others' is Show Bands' slider in Gizmo Visibility."),
                   LevelSelectDesignerSettings.SoulSelBandOpacity, 0f, 1f, v => LevelSelectDesignerSettings.SoulSelBandOpacity = v);

            EditorGUILayout.Space(6);
            Colour(new GUIContent("Dot Colour", "The centre dot on each point and on the origin."),
                   LevelSelectDesignerSettings.SoulDotColour, v => LevelSelectDesignerSettings.SoulDotColour = v);

            EditorGUILayout.Space(6);
            using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.SoulArrows))
            {
                Slider("Arrow Scale", LevelSelectDesignerSettings.SoulArrowScale, 0.25f, 4f, v => LevelSelectDesignerSettings.SoulArrowScale = v);
                Colour("Arrow Colour", LevelSelectDesignerSettings.SoulArrowColour, v => LevelSelectDesignerSettings.SoulArrowColour = v);
            }

            EditorGUILayout.Space(6);
            Slider("Stop Sign Size", LevelSelectDesignerSettings.SoulStopSignSize, 4f, 40f,
                   v => LevelSelectDesignerSettings.SoulStopSignSize = v);
            Colour(new GUIContent("Stop Sign Colour", "The stop sign on each stop off point, in the Souls tool."),
                   LevelSelectDesignerSettings.SoulStopSignColour, v => LevelSelectDesignerSettings.SoulStopSignColour = v);
        }
    }

    static void DrawCamera()
    {
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ShowCameras))
        {
            using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.CameraSymbol &&
                                               !LevelSelectDesignerSettings.CameraInfluenceSymbol))
            {
                Slider("Camera Symbol Size (px)", LevelSelectDesignerSettings.CameraSymbolSize, 4f, 40f, v => LevelSelectDesignerSettings.CameraSymbolSize = v);
                Colour("Camera Symbol Colour", LevelSelectDesignerSettings.CameraSymbolColour, v => LevelSelectDesignerSettings.CameraSymbolColour = v);
            }

            EditorGUILayout.Space(6);
            using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ShotCameras))
            {
                Slider("Shot Camera Size (px)", LevelSelectDesignerSettings.ShotCameraSize, 4f, 40f, v => LevelSelectDesignerSettings.ShotCameraSize = v);
                Colour("Shot Camera Colour", LevelSelectDesignerSettings.ShotCameraColour, v => LevelSelectDesignerSettings.ShotCameraColour = v);
            }
        }

        DrawClearCameras();
    }

    // ── Clear Cameras ──
    // A new level's scene is a copy of an existing level's, so it arrives with that level's hand-set
    // cameras. This takes them out of the OPEN scene: everything under CAMERAINFLUENCES, GATECAMERAS
    // and SCREENCAMERAS, every shot camera / end camera / view target / orbit point under the
    // CameraSequence (and any linked shot camera elsewhere, e.g. under CAMERA), the sequence's shots,
    // and Starting Cinematic. The CAMERA follow rig, preset assets and other scenes are left alone.
    // Shut away in a fold-out so it is never pressed by passing.

    const string ClearCamerasFoldPref = "LSD_Settings_ClearCamerasOpen";
    static readonly string[] HandSetCameraFolders = { "CAMERAINFLUENCES", "GATECAMERAS", "SCREENCAMERAS" };

    static void DrawClearCameras()
    {
        EditorGUILayout.Space(12);
        bool open = EditorPrefs.GetBool(ClearCamerasFoldPref, false);
        bool now  = EditorGUILayout.Foldout(open, "Clear Cameras", true);
        if (now != open) EditorPrefs.SetBool(ClearCamerasFoldPref, now);
        if (!now) return;

        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorGUI.indentLevel++;
        EditorGUILayout.HelpBox(
            $"Removes every hand-set camera from the open scene ({scene.name}): Camera Influence, Gate and " +
            "Screen cameras, and the Camera Sequence's shot cameras, end cameras, view targets and orbit " +
            "points. The sequence's shots are emptied and Starting Cinematic is switched off.\n\n" +
            "The CAMERA follow rig, the camera sequence preset files and other scenes are not touched. " +
            "Undo (Ctrl+Z) puts it all back.", MessageType.None);

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid()))
        {
            if (GUILayout.Button($"Clear Cameras in {scene.name}…")) ClearCameras(scene);
        }
        EditorGUI.indentLevel--;
    }

    // ask false: no dialogs — the Level Designer's New clears the cameras it copied from World2.
    internal static void ClearCameras(UnityEngine.SceneManagement.Scene scene, bool ask = true)
    {
        var doomed = new System.Collections.Generic.List<GameObject>();
        void Add(GameObject g) { if (g != null && !doomed.Contains(g)) doomed.Add(g); }
        bool InScene(Component c) => c != null && c.gameObject.scene == scene;

        // The three hand-set camera folders: everything under them (the folders themselves stay).
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (System.Array.IndexOf(HandSetCameraFolders, t.name) >= 0)
                    foreach (Transform child in t) Add(child.gameObject);

        // Under each CameraSequence: every child holding shot material (a CM camera or a sequence link,
        // on itself or below — preset folders, orbit points, view target points). Characters never.
        var sequences = new System.Collections.Generic.List<CameraSequence>();
        foreach (var seq in Object.FindObjectsByType<CameraSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!InScene(seq)) continue;
            sequences.Add(seq);
            foreach (Transform child in seq.transform)
            {
                if (child.GetComponentInChildren<SequenceCharacter>(true) != null) continue;
                if (child.GetComponentInChildren<Unity.Cinemachine.CinemachineCamera>(true) != null ||
                    child.GetComponentInChildren<CameraSequenceLink>(true) != null)
                    Add(child.gameObject);
            }
        }

        // Linked shot cameras kept elsewhere (the old OpeningShots sit under CAMERA). Only cameras that
        // carry a sequence link — the follow rig has none, and linked geometry/characters are not cameras.
        foreach (var link in Object.FindObjectsByType<CameraSequenceLink>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!InScene(link)) continue;
            if (link.GetComponent<Unity.Cinemachine.CinemachineCamera>() == null) continue;
            if (link.GetComponentInParent<SequenceCharacter>(true) != null) continue;
            Add(link.gameObject);
        }

        // Nothing inside something already going needs its own destroy.
        doomed.RemoveAll(g => doomed.Exists(o => o != g && g.transform.IsChildOf(o.transform)));

        int cameras = 0;
        foreach (var g in doomed) cameras += g.GetComponentsInChildren<Unity.Cinemachine.CinemachineCamera>(true).Length;
        int shots = 0;
        foreach (var seq in sequences) shots += seq.shots.Count;

        if (doomed.Count == 0 && shots == 0)
        {
            if (ask) EditorUtility.DisplayDialog("Clear Cameras", $"{scene.name} has no hand-set cameras to clear.", "OK");
            return;
        }

        if (ask && !EditorUtility.DisplayDialog("Clear Cameras",
                $"Clear the cameras in {scene.name}?\n\n" +
                $"{cameras} camera(s) in {doomed.Count} object(s) will be removed, and {shots} shot(s) emptied " +
                "from the Camera Sequence. Starting Cinematic will be switched off.\n\n" +
                "The CAMERA follow rig and the preset files stay. Ctrl+Z undoes it.",
                "Clear Cameras", "Cancel"))
            return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Clear Cameras");

        foreach (var seq in sequences)
        {
            Undo.RecordObject(seq, "Clear Cameras");
            seq.shots.Clear();
            seq.playOnStart = false;
            seq.startPreset = null;
            // No active preset either, so the storyboard can't save this empty sequence over the
            // level the cameras came from.
            seq.preset = null;
            EditorUtility.SetDirty(seq);
        }
        foreach (var g in doomed) Undo.DestroyObjectImmediate(g);

        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"[LevelSelectDesigner] Clear Cameras: removed {doomed.Count} object(s) ({cameras} camera(s)) " +
                  $"and {shots} shot(s) from {scene.name}.");

        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>()) w.Repaint();
    }

    // Each row: the tick, then how solid that gizmo draws (0–1) — the only place the canvas gizmos'
    // alpha is set; their colours carry none.
    static void DrawGizmos()
    {
        Header("Landscape", first: true);
        Row("Canvas Height Map", "The real ground, sampled from the same maths the tiles are baked from.",
            LevelSelectDesignerSettings.MapOn, v => LevelSelectDesignerSettings.MapOn = v,
            LevelSelectDesignerSettings.MapOpacity, v => LevelSelectDesignerSettings.MapOpacity = v);
        Row("Contours", "A line every Interval of height above and below the top of the base hill (the tile base with none). " +
                        "Needs the height map shown. The slider sets the major lines; the others draw a little fainter.",
            LevelSelectDesignerSettings.ContourOn, v => LevelSelectDesignerSettings.ContourOn = v,
            LevelSelectDesignerSettings.ContourOpacity, v => LevelSelectDesignerSettings.ContourOpacity = v);
        Row("Hill Points", "In Landscape mode: the ring and centre dot on each hill, hole and base.",
            LevelSelectDesignerSettings.ShowHillPoints, v => LevelSelectDesignerSettings.ShowHillPoints = v,
            LevelSelectDesignerSettings.HillPointsOpacity, v => LevelSelectDesignerSettings.HillPointsOpacity = v);

        Header("Nodes");
        Row("River Nodes", "The dot on each river node, and the ring round a selected one.",
            LevelSelectDesignerSettings.ShowRiverNodes, v => LevelSelectDesignerSettings.ShowRiverNodes = v,
            LevelSelectDesignerSettings.RiverNodesOpacity, v => LevelSelectDesignerSettings.RiverNodesOpacity = v);
        Row("Junctions", "The junction diamonds.",
            LevelSelectDesignerSettings.ShowJunctions, v => LevelSelectDesignerSettings.ShowJunctions = v,
            LevelSelectDesignerSettings.JunctionsOpacity, v => LevelSelectDesignerSettings.JunctionsOpacity = v);
        Row("Playtest Boat", "The second boat, where Play From Playtest Position starts the boat.",
            LevelSelectDesignerSettings.ShowPlaytestBoat, v => LevelSelectDesignerSettings.ShowPlaytestBoat = v,
            LevelSelectDesignerSettings.PlaytestBoatOpacity, v => LevelSelectDesignerSettings.PlaytestBoatOpacity = v);
        Row("Live Boat", "In Play: where the boat is right now, facing the way it faces.",
            LevelSelectDesignerSettings.ShowLiveBoat, v => LevelSelectDesignerSettings.ShowLiveBoat = v,
            LevelSelectDesignerSettings.LiveBoatOpacity, v => LevelSelectDesignerSettings.LiveBoatOpacity = v);

        Header("Rivers");
        Row("River Outlines", "Every river edge: both sides of each run's rims, and the rings round each pool.",
            LevelSelectDesignerSettings.RiverOutline, v => LevelSelectDesignerSettings.RiverOutline = v,
            LevelSelectDesignerSettings.RiverOutlineOpacity, v => LevelSelectDesignerSettings.RiverOutlineOpacity = v);
        Row("River Arrows", "The direction arrows along each run and round each pool.",
            LevelSelectDesignerSettings.RiverArrows, v => LevelSelectDesignerSettings.RiverArrows = v,
            LevelSelectDesignerSettings.RiverArrowOpacity, v => LevelSelectDesignerSettings.RiverArrowOpacity = v);
        Row("River Fill", "A solid fill across each run and pool, under its lines, in the river's colour.",
            LevelSelectDesignerSettings.RiverFill, v => LevelSelectDesignerSettings.RiverFill = v,
            LevelSelectDesignerSettings.RiverFillOpacity, v => LevelSelectDesignerSettings.RiverFillOpacity = v);

        Header("Arenas");
        Row("Arena Outlines", "The arena ring and the faint ring just outside it. The slider sets the ring; the outer one draws at about a third of it.",
            LevelSelectDesignerSettings.ArenaOutline, v => LevelSelectDesignerSettings.ArenaOutline = v,
            LevelSelectDesignerSettings.ArenaOutlineOpacity, v => LevelSelectDesignerSettings.ArenaOutlineOpacity = v);
        Row("Arena Fill", "A solid fill inside each arena ring, under its lines.",
            LevelSelectDesignerSettings.ArenaFill, v => LevelSelectDesignerSettings.ArenaFill = v,
            LevelSelectDesignerSettings.ArenaFillOpacity, v => LevelSelectDesignerSettings.ArenaFillOpacity = v);

        Header("Soul Route Bands");
        Row("Show Bands", "Draws the soul route bands on the canvas. The slider sets the unselected bands; " +
                          "the selected one's is Selected Band Opacity in the Soul Routes section.",
            LevelSelectDesignerSettings.SoulShow, v => LevelSelectDesignerSettings.SoulShow = v,
            LevelSelectDesignerSettings.SoulBandOpacity, v => LevelSelectDesignerSettings.SoulBandOpacity = v);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.SoulShow))
        {
            EditorGUI.indentLevel++;
            Row("Points", "The disc and dot at each authored point.",
                LevelSelectDesignerSettings.SoulPoints, v => LevelSelectDesignerSettings.SoulPoints = v,
                LevelSelectDesignerSettings.SoulPointsOpacity, v => LevelSelectDesignerSettings.SoulPointsOpacity = v);
            Row("Arrows", "The chevrons along a route, pointing the way souls travel.",
                LevelSelectDesignerSettings.SoulArrows, v => LevelSelectDesignerSettings.SoulArrows = v,
                LevelSelectDesignerSettings.SoulArrowsOpacity, v => LevelSelectDesignerSettings.SoulArrowsOpacity = v);
            using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.SoulArrows))
                Toggle("Arrows On All Routes", "Off, only the selected route shows its arrows.",
                       LevelSelectDesignerSettings.SoulArrowsAll, v => LevelSelectDesignerSettings.SoulArrowsAll = v);
            EditorGUI.indentLevel--;
        }
        Row("Stop Signs", "In the Souls tool: the stop sign on each stop off point.",
            LevelSelectDesignerSettings.ShowSoulStopSigns, v => LevelSelectDesignerSettings.ShowSoulStopSigns = v,
            LevelSelectDesignerSettings.SoulStopSignsOpacity, v => LevelSelectDesignerSettings.SoulStopSignsOpacity = v);

        Header("Cameras");
        Row("Show Cameras", "Off, the canvas draws no cameras: not the Cinematic or Camera Influence node symbols, the shot cameras or the Camera Influence boxes. " +
                            "The slider is all of them together, over each one's own below.",
            LevelSelectDesignerSettings.ShowCameras, v => LevelSelectDesignerSettings.ShowCameras = v,
            LevelSelectDesignerSettings.CamerasOpacity, v => LevelSelectDesignerSettings.CamerasOpacity = v);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ShowCameras))
        {
            EditorGUI.indentLevel++;
            Row("Camera Symbol", "A little camera above each node with Cinematic on (a camera sequence plays there).",
                LevelSelectDesignerSettings.CameraSymbol, v => LevelSelectDesignerSettings.CameraSymbol = v,
                LevelSelectDesignerSettings.CameraSymbolOpacity, v => LevelSelectDesignerSettings.CameraSymbolOpacity = v);
            Row("Camera Influence Symbol", "A little camera just to the right of each node with Camera Influence on. " +
                                           "Same size and colour as the Camera Symbol.",
                LevelSelectDesignerSettings.CameraInfluenceSymbol, v => LevelSelectDesignerSettings.CameraInfluenceSymbol = v,
                LevelSelectDesignerSettings.CameraInfluenceSymbolOpacity, v => LevelSelectDesignerSettings.CameraInfluenceSymbolOpacity = v);
            Row("Shot Cameras", "A camera where each camera sequence preset's shot camera stands. Click one in Select mode to clamp it.",
                LevelSelectDesignerSettings.ShotCameras, v => LevelSelectDesignerSettings.ShotCameras = v,
                LevelSelectDesignerSettings.ShotCamerasOpacity, v => LevelSelectDesignerSettings.ShotCamerasOpacity = v);
            EditorGUI.indentLevel--;
        }

        Header("Fog");
        Row("Fog Repel Radius", "The disc fog is held off from round each structure with Fog Repeller ticked. " +
                                "The slider sets the selected one's edge; the other edges, and the fills, draw fainter.",
            LevelSelectDesignerSettings.ShowFogRepelRadius, v => LevelSelectDesignerSettings.ShowFogRepelRadius = v,
            LevelSelectDesignerSettings.FogRepelOpacity, v => LevelSelectDesignerSettings.FogRepelOpacity = v);

        Header("Reach");
        Row("Perch Radius", "The washed disc round each perch — markers, spikes and structures. " +
                            "The slider sets the selected one; the others draw at half of it.",
            LevelSelectDesignerSettings.ShowPerchRadius, v => LevelSelectDesignerSettings.ShowPerchRadius = v,
            LevelSelectDesignerSettings.PerchRadiusOpacity, v => LevelSelectDesignerSettings.PerchRadiusOpacity = v);

        Row("Interact Reach", "How near the boat has to come to press E — a disc round every interact " +
                              "point in the scene: screens, Press E cinematic nodes, talking perches, tank " +
                              "releases. Read off what was last generated. Locked doors only get theirs in Play. " +
                              "The slider sets the edge; the fill draws much fainter.",
            LevelSelectDesignerSettings.ShowInteractReach, v => LevelSelectDesignerSettings.ShowInteractReach = v,
            LevelSelectDesignerSettings.InteractReachOpacity, v => LevelSelectDesignerSettings.InteractReachOpacity = v);
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ShowInteractReach))
        {
            EditorGUI.indentLevel++;
            Colour(new GUIContent("Fill Colour", "The reach, filled."),
                   LevelSelectDesignerSettings.InteractReachFillColour, v => LevelSelectDesignerSettings.InteractReachFillColour = v);
            Slider(new GUIContent("Edge Width (px)", "The line round the reach. 0 = no line."),
                   LevelSelectDesignerSettings.InteractReachEdgeWidth, 0f, 20f, v => LevelSelectDesignerSettings.InteractReachEdgeWidth = v);
            Colour("Edge Colour",
                   LevelSelectDesignerSettings.InteractReachEdgeColour, v => LevelSelectDesignerSettings.InteractReachEdgeColour = v);
            EditorGUI.indentLevel--;
        }

        Header("Landscape Mode");
        Row("River Nodes", "While in Landscape mode: shows the river node dots.",
            LevelSelectDesignerSettings.LandscapeShowRiverNodes, v => LevelSelectDesignerSettings.LandscapeShowRiverNodes = v,
            LevelSelectDesignerSettings.LandscapeRiverNodesOpacity, v => LevelSelectDesignerSettings.LandscapeRiverNodesOpacity = v);
        Row("Junctions", "While in Landscape mode: shows the junction diamonds.",
            LevelSelectDesignerSettings.LandscapeShowJunctions, v => LevelSelectDesignerSettings.LandscapeShowJunctions = v,
            LevelSelectDesignerSettings.LandscapeJunctionsOpacity, v => LevelSelectDesignerSettings.LandscapeJunctionsOpacity = v);
        Row("Arenas", "While in Landscape mode: shows the arenas — their nodes, rings and entrances.",
            LevelSelectDesignerSettings.LandscapeShowArenas, v => LevelSelectDesignerSettings.LandscapeShowArenas = v,
            LevelSelectDesignerSettings.LandscapeArenasOpacity, v => LevelSelectDesignerSettings.LandscapeArenasOpacity = v);
        Row("Soul Paths", "While in Landscape mode: shows the soul paths.",
            LevelSelectDesignerSettings.LandscapeShowSoulPaths, v => LevelSelectDesignerSettings.LandscapeShowSoulPaths = v,
            LevelSelectDesignerSettings.LandscapeSoulPathsOpacity, v => LevelSelectDesignerSettings.LandscapeSoulPathsOpacity = v);
        Row("Spikes", "While in Landscape mode: shows the spikes.",
            LevelSelectDesignerSettings.LandscapeShowSpikes, v => LevelSelectDesignerSettings.LandscapeShowSpikes = v,
            LevelSelectDesignerSettings.LandscapeSpikesOpacity, v => LevelSelectDesignerSettings.LandscapeSpikesOpacity = v);

        Header("Elements");
        Row("Spikes",             "Spike rocks on the map.",
            LevelSelectDesignerSettings.ShowSpikes,           v => LevelSelectDesignerSettings.ShowSpikes           = v,
            LevelSelectDesignerSettings.SpikesOpacity,        v => LevelSelectDesignerSettings.SpikesOpacity        = v);
        Row("NomKabar Trees",     "NomKabar trees on the map.",
            LevelSelectDesignerSettings.ShowNomKabarTrees,    v => LevelSelectDesignerSettings.ShowNomKabarTrees    = v,
            LevelSelectDesignerSettings.NomKabarTreesOpacity, v => LevelSelectDesignerSettings.NomKabarTreesOpacity = v);
        Row("Blob Structures",    "Blob structures on the map.",
            LevelSelectDesignerSettings.ShowBlobStructures,   v => LevelSelectDesignerSettings.ShowBlobStructures   = v,
            LevelSelectDesignerSettings.BlobStructuresOpacity, v => LevelSelectDesignerSettings.BlobStructuresOpacity = v);
        Row("Structure Spheres",  "Structure spheres on the map.",
            LevelSelectDesignerSettings.ShowStructureSpheres, v => LevelSelectDesignerSettings.ShowStructureSpheres = v,
            LevelSelectDesignerSettings.StructureSpheresOpacity, v => LevelSelectDesignerSettings.StructureSpheresOpacity = v);
        Row("Structures",         "Freestanding structures on the map.",
            LevelSelectDesignerSettings.ShowStructures,       v => LevelSelectDesignerSettings.ShowStructures       = v,
            LevelSelectDesignerSettings.StructuresOpacity,    v => LevelSelectDesignerSettings.StructuresOpacity    = v);
        Row("Towers",             "Pool towers and arena centre towers on the map.",
            LevelSelectDesignerSettings.ShowTowers,           v => LevelSelectDesignerSettings.ShowTowers           = v,
            LevelSelectDesignerSettings.TowersOpacity,        v => LevelSelectDesignerSettings.TowersOpacity        = v);
        Row("Pipes",              "Pipes on the map: body, bore, supports and nodes.",
            LevelSelectDesignerSettings.ShowPipes,            v => LevelSelectDesignerSettings.ShowPipes            = v,
            LevelSelectDesignerSettings.PipeOpacity,          v => LevelSelectDesignerSettings.PipeOpacity          = v);
        Row("Walls",              "Spline walls on the map.",
            LevelSelectDesignerSettings.ShowWalls,            v => LevelSelectDesignerSettings.ShowWalls            = v,
            LevelSelectDesignerSettings.WallsOpacity,         v => LevelSelectDesignerSettings.WallsOpacity         = v);
        Row("Outposts",           "Installation outposts on the map.",
            LevelSelectDesignerSettings.ShowOutposts,         v => LevelSelectDesignerSettings.ShowOutposts         = v,
            LevelSelectDesignerSettings.OutpostsOpacity,      v => LevelSelectDesignerSettings.OutpostsOpacity      = v);
        Row("Walkways",           "River walkways on the map.",
            LevelSelectDesignerSettings.ShowWalkways,         v => LevelSelectDesignerSettings.ShowWalkways         = v,
            LevelSelectDesignerSettings.WalkwaysOpacity,      v => LevelSelectDesignerSettings.WalkwaysOpacity      = v);
        Row("Rim Walls",          "Rim walls on the map.",
            LevelSelectDesignerSettings.ShowRimWalls,         v => LevelSelectDesignerSettings.ShowRimWalls         = v,
            LevelSelectDesignerSettings.RimWallsOpacity,      v => LevelSelectDesignerSettings.RimWallsOpacity      = v);
        Row("Bridges",            "River bridges on the map.",
            LevelSelectDesignerSettings.ShowBridges,          v => LevelSelectDesignerSettings.ShowBridges          = v,
            LevelSelectDesignerSettings.BridgesOpacity,       v => LevelSelectDesignerSettings.BridgesOpacity       = v);
        Row("Archways",           "River archways on the map.",
            LevelSelectDesignerSettings.ShowArchways,         v => LevelSelectDesignerSettings.ShowArchways         = v,
            LevelSelectDesignerSettings.ArchwaysOpacity,      v => LevelSelectDesignerSettings.ArchwaysOpacity      = v);
        Row("Portholes",          "River portholes on the map.",
            LevelSelectDesignerSettings.ShowPortholes,        v => LevelSelectDesignerSettings.ShowPortholes        = v,
            LevelSelectDesignerSettings.PortholesOpacity,     v => LevelSelectDesignerSettings.PortholesOpacity     = v);
        Row("Soul Routes",        "Soul fish routes on the map: bands, points and arrows together, over their own sliders above.",
            LevelSelectDesignerSettings.ShowSoulRoutes,       v => LevelSelectDesignerSettings.ShowSoulRoutes       = v,
            LevelSelectDesignerSettings.SoulRoutesOpacity,    v => LevelSelectDesignerSettings.SoulRoutesOpacity    = v);
        Row("Fog Zones",          "Fog zones on the map: sheets, bounds and handles. The sheets and unselected bounds draw fainter than the handles.",
            LevelSelectDesignerSettings.ShowFogZones,         v => LevelSelectDesignerSettings.ShowFogZones         = v,
            LevelSelectDesignerSettings.FogZonesOpacity,      v => LevelSelectDesignerSettings.FogZonesOpacity      = v);
        Row("Perches",            "Standalone angel perch markers on the map.",
            LevelSelectDesignerSettings.ShowPerches,          v => LevelSelectDesignerSettings.ShowPerches          = v,
            LevelSelectDesignerSettings.PerchesOpacity,       v => LevelSelectDesignerSettings.PerchesOpacity       = v);
        Row("Lighting Zones",     "Lighting zone bulbs on the map, and the picked zone's Fade and Outer Radius.",
            LevelSelectDesignerSettings.ShowLightingZones,    v => LevelSelectDesignerSettings.ShowLightingZones    = v,
            LevelSelectDesignerSettings.LightingZonesOpacity, v => LevelSelectDesignerSettings.LightingZonesOpacity = v);
    }

    static void DrawPipes()
    {
        Colour("Body Colour",         LevelSelectDesignerSettings.PipeBodyColour,    v => LevelSelectDesignerSettings.PipeBodyColour    = v);
        Colour(new GUIContent("Bore Colour", "The darker line down the middle for the hollow."),
               LevelSelectDesignerSettings.PipeBoreColour, v => LevelSelectDesignerSettings.PipeBoreColour = v);
        Colour("Selected Body Colour", LevelSelectDesignerSettings.PipeSelBodyColour, v => LevelSelectDesignerSettings.PipeSelBodyColour = v);
        Colour("Selected Bore Colour", LevelSelectDesignerSettings.PipeSelBoreColour, v => LevelSelectDesignerSettings.PipeSelBoreColour = v);

        EditorGUILayout.Space(6);
        Colour(new GUIContent("Support Colour", "The bar laid across the pipe at each support."),
               LevelSelectDesignerSettings.PipeSupportColour, v => LevelSelectDesignerSettings.PipeSupportColour = v);

        EditorGUILayout.Space(6);
        Slider("Node Dot Size (px)", LevelSelectDesignerSettings.PipeNodeSize, 1f, 20f, v => LevelSelectDesignerSettings.PipeNodeSize = v);
        Colour(new GUIContent("Own Height Colour", "A node that overrides the pipe's height."),
               LevelSelectDesignerSettings.PipeOwnHeightColour, v => LevelSelectDesignerSettings.PipeOwnHeightColour = v);
        Colour(new GUIContent("Selected Colour", "The selected node or support."),
               LevelSelectDesignerSettings.PipeSelColour, v => LevelSelectDesignerSettings.PipeSelColour = v);
        Colour(new GUIContent("Outline Colour", "The dark edge round each node and support."),
               LevelSelectDesignerSettings.PipeOutlineColour, v => LevelSelectDesignerSettings.PipeOutlineColour = v);

        EditorGUILayout.Space(6);
        Colour(new GUIContent("Drawing Line Colour", "The dotted line out to the cursor while a pipe is being laid."),
               LevelSelectDesignerSettings.PipeGhostColour, v => LevelSelectDesignerSettings.PipeGhostColour = v);

        EditorGUILayout.Space(6);
        EditorGUI.BeginChangeCheck();
        float reach = EditorGUILayout.FloatField(
            new GUIContent("Hub Reach (m)", "How far from a soul juice tank a pipe hub can be and still be " +
                                            "offered in the tank's Intake Hub list."),
            LevelSelectDesignerSettings.PipeHubReach);
        if (EditorGUI.EndChangeCheck()) LevelSelectDesignerSettings.PipeHubReach = Mathf.Max(0f, reach);
    }

    static void DrawWalls()
    {
        Colour("Body Colour",          LevelSelectDesignerSettings.WallBodyColour,    v => LevelSelectDesignerSettings.WallBodyColour    = v);
        Colour("Selected Body Colour", LevelSelectDesignerSettings.WallSelBodyColour, v => LevelSelectDesignerSettings.WallSelBodyColour = v);
        Colour(new GUIContent("Tower Base Colour", "The wider disc under a node carrying a tower."),
               LevelSelectDesignerSettings.WallTowerColour, v => LevelSelectDesignerSettings.WallTowerColour = v);

        EditorGUILayout.Space(6);
        Slider("Node Dot Size (px)", LevelSelectDesignerSettings.WallNodeSize, 1f, 20f, v => LevelSelectDesignerSettings.WallNodeSize = v);
        Colour(new GUIContent("Own Height Colour", "A node that overrides the wall's height."),
               LevelSelectDesignerSettings.WallOwnHeightColour, v => LevelSelectDesignerSettings.WallOwnHeightColour = v);
        Colour("Selected Colour", LevelSelectDesignerSettings.WallSelColour, v => LevelSelectDesignerSettings.WallSelColour = v);
        Colour(new GUIContent("Outline Colour", "The dark edge round each node."),
               LevelSelectDesignerSettings.WallOutlineColour, v => LevelSelectDesignerSettings.WallOutlineColour = v);

        EditorGUILayout.Space(6);
        Colour(new GUIContent("Drawing Line Colour", "The dotted line out to the cursor while a wall is being laid."),
               LevelSelectDesignerSettings.WallGhostColour, v => LevelSelectDesignerSettings.WallGhostColour = v);
    }

    // Fog on the canvas: the zones, then the repellers' radii.
    static void DrawFog()
    {
        Header("Zones", first: true);
        DrawFogZones();
        Header("Repellers");
        DrawFogRepellers();
    }

    static void DrawFogRepellers()
    {
        using (new EditorGUI.DisabledScope(!LevelSelectDesignerSettings.ShowFogRepelRadius))
        {
            Colour(new GUIContent("Fill Colour", "The radius, filled."),
                   LevelSelectDesignerSettings.FogRepelFillColour, v => LevelSelectDesignerSettings.FogRepelFillColour = v);
            Colour("Selected Fill Colour",
                   LevelSelectDesignerSettings.FogRepelSelFillColour, v => LevelSelectDesignerSettings.FogRepelSelFillColour = v);

            EditorGUILayout.Space(6);
            Slider(new GUIContent("Edge Width (px)", "The line round the radius. 0 = no line."),
                   LevelSelectDesignerSettings.FogRepelEdgeWidth, 0f, 20f, v => LevelSelectDesignerSettings.FogRepelEdgeWidth = v);
            Colour("Edge Colour",
                   LevelSelectDesignerSettings.FogRepelEdgeColour, v => LevelSelectDesignerSettings.FogRepelEdgeColour = v);
            Colour("Selected Edge Colour",
                   LevelSelectDesignerSettings.FogRepelSelEdgeColour, v => LevelSelectDesignerSettings.FogRepelSelEdgeColour = v);
        }
    }

    static void DrawFogZones()
    {
        Colour(new GUIContent("Zone Fill Colour", "The fog sheet, filled."),
               LevelSelectDesignerSettings.FogZoneFillColour, v => LevelSelectDesignerSettings.FogZoneFillColour = v);
        Colour("Selected Zone Fill Colour",
               LevelSelectDesignerSettings.FogZoneSelFillColour, v => LevelSelectDesignerSettings.FogZoneSelFillColour = v);

        EditorGUILayout.Space(6);
        Slider(new GUIContent("Handle Size (px)", "The dot on each sheet's centre that picks up the whole zone."),
               LevelSelectDesignerSettings.FogZoneHandleSize, 1f, 20f, v => LevelSelectDesignerSettings.FogZoneHandleSize = v);
        Slider("Selected Handle Size (px)",
               LevelSelectDesignerSettings.FogZoneHandleSelSize, 1f, 20f, v => LevelSelectDesignerSettings.FogZoneHandleSelSize = v);
        Colour("Handle Colour",
               LevelSelectDesignerSettings.FogZoneHandleColour, v => LevelSelectDesignerSettings.FogZoneHandleColour = v);
        Colour("Selected Handle Colour",
               LevelSelectDesignerSettings.FogZoneHandleSelColour, v => LevelSelectDesignerSettings.FogZoneHandleSelColour = v);

        EditorGUILayout.Space(6);
        Slider(new GUIContent("Trigger Line Width (px)", "The trigger bounds, drawn as an outline only."),
               LevelSelectDesignerSettings.FogTriggerWidth, 1f, 20f, v => LevelSelectDesignerSettings.FogTriggerWidth = v);
        Colour("Trigger Line Colour",
               LevelSelectDesignerSettings.FogTriggerColour, v => LevelSelectDesignerSettings.FogTriggerColour = v);
        Colour("Selected Trigger Line Colour",
               LevelSelectDesignerSettings.FogTriggerSelColour, v => LevelSelectDesignerSettings.FogTriggerSelColour = v);

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Scene view: the trigger box shows on the selected zone only, " +
                                   "in the line width and Selected Trigger Line Colour above.",
                                   EditorStyles.wordWrappedMiniLabel);
        Colour(new GUIContent("Scene Mesh Colour", "Each sheet's mesh, drawn as a wireframe in the Scene view while in Fog Zones mode."),
               LevelSelectDesignerSettings.FogSceneMeshColour, v => LevelSelectDesignerSettings.FogSceneMeshColour = v, alpha: true);
        Colour("Selected Scene Mesh Colour",
               LevelSelectDesignerSettings.FogSceneMeshSelColour, v => LevelSelectDesignerSettings.FogSceneMeshSelColour = v, alpha: true);
    }

    static void DrawNavigation()
    {
        Toggle("Invert Pan Horizontal", "Space + drag and middle-mouse drag, left/right: " +
                                        "off, the map follows the mouse; on, the map moves against it.",
               LevelSelectDesignerSettings.InvertPanX, v => LevelSelectDesignerSettings.InvertPanX = v);
        Toggle("Invert Pan Vertical", "Space + drag and middle-mouse drag, up/down: " +
                                      "off, the map follows the mouse; on, the map moves against it.",
               LevelSelectDesignerSettings.InvertPanY, v => LevelSelectDesignerSettings.InvertPanY = v);
    }

    static void DrawEditing()
    {
        EditorGUI.BeginChangeCheck();
        float delay = EditorGUILayout.FloatField(
            new GUIContent("Rebuild Delay (s)",
                "How long a value field waits after its last edit before what it shapes rebuilds, so " +
                "dragging or typing a value rebuilds once when you pause rather than on every step. " +
                "0 = rebuild on every step. Toggles, dropdowns and buttons always rebuild at once."),
            LevelSelectDesignerSettings.RebuildDelay);
        if (EditorGUI.EndChangeCheck()) LevelSelectDesignerSettings.RebuildDelay = delay;
    }

    static void DrawPlaytesting()
    {
        Toggle("Open GameTesterTool", "On, Playtest opens the GameTesterTool window as it launches the level. " +
                                      "Off, the playtest launches the same way without opening it.",
               LevelSelectDesignerSettings.PlaytestOpensGameTester,
               v => LevelSelectDesignerSettings.PlaytestOpensGameTester = v);
    }

    static void DrawRiverStructures()
    {
        Slider(new GUIContent("River Structure Opacity",
                   "While in Landscape mode: how solid the river runs, pools, pool towers, walkways, bridges, " +
                   "archways, outposts, pipes, walls and rim nodes draw, so the ground shows through them. " +
                   "1 = as in every other mode."),
               LevelSelectDesignerSettings.LandscapeStructureOpacity, 0f, 1f,
               v => LevelSelectDesignerSettings.LandscapeStructureOpacity = v);
    }

    static void Toggle(string label, string tip, bool value, System.Action<bool> set)
    {
        bool v = EditorGUILayout.Toggle(new GUIContent(label, tip), value);
        if (v != value) set(v);
    }

    static void Slider(string label, float value, float min, float max, System.Action<float> set)
        => Slider(new GUIContent(label), value, min, max, set);

    static void Slider(GUIContent label, float value, float min, float max, System.Action<float> set)
    {
        float v = EditorGUILayout.Slider(label, value, min, max);
        if (!Mathf.Approximately(v, value)) set(v);
    }

    // A tick with its opacity slider beside it, greyed while the tick is off.
    static void Row(string label, string tip, bool on, System.Action<bool> setOn, float opacity, System.Action<float> setOpacity)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            bool v = EditorGUILayout.Toggle(new GUIContent(label, tip), on, GUILayout.Width(EditorGUIUtility.labelWidth + 18f));
            if (v != on) setOn(v);

            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            using (new EditorGUI.DisabledScope(!v))
            {
                float o = EditorGUILayout.Slider(opacity, 0f, 1f);
                if (!Mathf.Approximately(o, opacity)) setOpacity(o);
            }
            EditorGUI.indentLevel = indent;
        }
    }

    // Canvas colours have no alpha: how solid each draws is its Gizmo Visibility slider.
    // alpha: true only for Scene view colours, which have no slider.
    static void Colour(string label, Color value, System.Action<Color> set, bool alpha = false)
        => Colour(new GUIContent(label), value, set, alpha);

    static void Colour(GUIContent label, Color value, System.Action<Color> set, bool alpha = false)
    {
        Color v = EditorGUILayout.ColorField(label, value, true, alpha, false);
        if (v != value) set(v);
    }
}
