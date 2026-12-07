using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "LevelSelectDesignerData", menuName = "Level Select/Designer Data")]
public partial class LevelSelectDesignerData : ScriptableObject
{
    public enum NodeType { Waypoint, JunctionSplit, ArenaEnd, ShopEnd }
    public enum SegmentType { MainRiver, PrimaryBranch, Secondary, Tertiary }

    /// <summary>
    /// What a path's river run is built as. A Structural River Run is the stone run with its flat
    /// rim. A Landscape Natural River Run is the same section wearing the landscape's material,
    /// with a rim that can be rounded and outer walls that can be left off, so the ground runs
    /// onto it.
    /// </summary>
    public enum RunType { StructuralRiverRun, LandscapeNaturalRiverRun }

    /// <summary>
    /// How a wall or a lake is laid out from above. Free Shape runs through its nodes as they were
    /// drawn; Round makes it a circle round a centre, its nodes standing on the circle.
    /// </summary>
    public enum OutlineShape { FreeShape, Round }

    /// <summary>The four sides of a pool a river can come in on. North is +Z, east is +X.</summary>
    public enum Compass { North, East, South, West }

    /// <summary>
    /// A node a pool places on one of its compass points, so the river meeting it arrives square
    /// on to the rim and at the pool's own height. It is locked to the pool: it moves with it
    /// and cannot be dragged on its own.
    /// </summary>
    [Serializable]
    public class PoolLeadIn
    {
        public string  nodeId;
        public Compass compass;
    }

    [Serializable]
    public class LandscapeHillPoint
    {
        public string  id;
        public Vector2 positionXZ;
        public float   scale  = 5f;
        public float   height = 1f;

        [Tooltip("1 = smooth rounded hill. Lower flattens the top and steepens the sides; 0 is a " +
                 "plateau with near-vertical cliffs.")]
        [Range(0f, 1f)] public float smoothness = 1f;

        [Tooltip("Rocky noise across this hill's shape. 0 = none.")]
        [Range(0f, 1f)] public float noise = 0f;

        [Tooltip("Fog zone sheets bend over the ground as if this point weren't there. The " +
                 "landscape itself is unchanged.")]
        public bool omitFromFog;
    }

    [Serializable]
    public class DesignerNode
    {
        public string id;
        public Vector3 worldPosition;
        public NodeType type;
        // In-Between: the designer places this node itself, evenly between the nearest ordinary
        // nodes either side of it on its river (height too), so it can't be moved by hand.
        public bool inBetween;
        // Audio: the boat sailing into the box across the river here (built on Generate, sized
        // off the river) crossfades whatever is playing (the wind, or another node's music) into
        // musicClip. The wind never comes back.
        public bool      musicTrigger;
        public AudioClip musicClip;
        public bool      musicLooped = true;
        [Min(0f)] public float musicCrossfade = 4f;
        // Cinematic: the boat sailing into the same kind of box plays cinematicPreset through the
        // scene's CameraSequence (once per save unless the preset says otherwise).
        public bool                 cinematicTrigger;
        public CameraSequencePreset cinematicPreset;
        // How it starts: sailing into the box, or pressing the interact key in reach of the node
        // (the same prompt and reach as every other interact point).
        public CinematicStart cinematicStart  = CinematicStart.SailInto;
        public string         cinematicPrompt = "Look";
        [Min(0f)] public float cinematicReach = 3f;

        [Tooltip("Press E only: the Event (EventLibrary id) pressing E here triggers. Empty = none.")]
        public string cinematicTriggersEvent = "";

        [Tooltip("The Event (EventLibrary id) that has to have been triggered before this cinematic plays " +
                 "(Sail Into Box or Press E). Empty = no condition.")]
        public string cinematicNeedsEvent = "";
        // Pin Cameras: the preset's cameras, orbit points and end cameras move with this node.
        // cinematicPinnedAt is where the node stood when they were last moved — the next move
        // shifts them by the difference.
        public bool    cinematicPinCameras;
        public Vector3 cinematicPinnedAt;
        // Camera Influence: a camera set by hand at this node (CameraInfluence_<id> under
        // CAMERAINFLUENCES) and a box across the river here. In the box the follow camera is drawn
        // towards it (Influence) or the view cuts to it (Cut); the boat stays the player's. The
        // camera is pinned: cameraInfluencePinnedAt is where the node stood when it last moved.
        public bool                              cameraInfluence;
        public LevelSelectCameraInfluence.Mode   cameraInfluenceMode   = LevelSelectCameraInfluence.Mode.Influence;
        [Min(0f)] public float                   cameraInfluenceLength = 4f;
        // How tall the box stands, up from its bottom below the water. 0 = the river's own (the Audio box's).
        [Min(0f)] public float                   cameraInfluenceBoxHeight;
        // How wide the box is across the river, centred on it. 0 = the river's own (the Audio box's).
        [Min(0f)] public float                   cameraInfluenceBoxWidth;
        // How far the whole box is lowered, keeping its height.
        [Min(0f)] public float                   cameraInfluenceBoxDrop;
        // How far the whole box is moved across the river (+ = right, looking down it) and along it
        // (+ = down it), keeping its size.
        public float                             cameraInfluenceBoxOffsetAcross;
        public float                             cameraInfluenceBoxOffsetAlong;
        // The box turned about its own centre, in degrees, in the river's frame (X tips it, Y turns it, Z rolls it).
        public Vector3                           cameraInfluenceBoxRotation;
        [Min(0f)] public float                   cameraInfluenceFade   = 1f;
        // Where boxes overlap, the lowest number wins (1 beats 2); the same number = the strongest pull.
        [Min(1)] public int                      cameraInfluencePriority = 1;
        [Range(0f, 1f)] public float             cameraInfluenceHeight = 1f;
        [Range(0f, 1f)] public float             cameraInfluenceAcross;
        [Range(0f, 1f)] public float             cameraInfluenceAim;
        [Range(0f, 1f)] public float             cameraInfluenceLens;
        [Range(0f, 1f)] public float             cameraInfluenceDistance;
        public LevelSelectCameraInfluence.LookAt cameraInfluenceLookAt = LevelSelectCameraInfluence.LookAt.FollowBoat;
        // Cut: straight to the camera and back (Cut), or moving there and back over Transition Time.
        public LevelSelectCameraInfluence.Blend  cameraInfluenceBlend  = LevelSelectCameraInfluence.Blend.Cut;
        [Min(0f)] public float                   cameraInfluenceTransitionTime = 1f;
        // In the box: the fog full at this distance instead of the world's Plane 2 Distant Fade Radius, and the
        // depth of field focused on the camera's View Target (a scene object, kept on the camera itself).
        public bool                              cameraInfluenceOverrideFog;
        [Min(0f)] public float                   cameraInfluenceFogDistance;
        public bool                              cameraInfluenceFocusOnViewTarget;
        // Cut: the depth of field focuses on the boat instead, kept on it as it moves.
        // On by default; Focus On View Target, when on, wins over it.
        public bool                              cameraInfluenceFocusTrackBoat = true;
        // In the box: the background fully blurred from this far in front of the camera back. 0 = off.
        [Min(0f)] public float                   cameraInfluenceBlurDistance;
        public Vector3                           cameraInfluencePinnedAt;
        // The View Target is an empty point Set View Target made (CameraInfluenceViewTarget_<node> under
        // CAMERAINFLUENCES), standing here — built again from this spot if it goes. Moves with the node.
        public bool                              cameraInfluenceViewPoint;
        public Vector3                           cameraInfluenceViewPointAt;
    }

    public enum CinematicStart { SailInto, PressKey }

    // A shot camera (a camera sequence preset's, known by its CameraSequenceLink id) clamped to
    // something on the map. One way only: when the target moves the camera moves the same amount
    // (position only); moving the camera leaves the target alone, and its new spot is simply its
    // new offset. targetAt is where the target stood when the camera last moved with it.
    [Serializable]
    public class CameraClamp
    {
        public string      cameraLink;
        public bool        on;
        public ClampTarget target;
        public string      targetId;          // node, wall, outpost, structure or spike id
        public int         targetIndex = -1;  // the wall node, for a wall tower
        public Vector3     targetAt;
    }

    public enum ClampTarget { Node, WallTower, Outpost, Structure, Spike }

    [Serializable]
    public class DesignerPath
    {
        public string pathId;
        [Tooltip("System-assigned and unique — the designer generates it and it can't be typed.")]
        public string segmentId;
        [Tooltip("The path's name in the world's lore. Free text, may repeat; shown beside the ID.")]
        public string loreName;
        public List<string> nodeIds = new();
        [FormerlySerializedAs("isTopPath")]    public bool isLeftPath;
        [FormerlySerializedAs("isBottomPath")] public bool isRightPath;
        public SegmentType segmentType;
        public string riverName;
        public bool leadsToArena;
        public bool arenaIsAtEnd;
        public bool tJunctionBidirectional;
        public string arenaGridDataGuid;
        public Color editorColor = Color.cyan;
        [Tooltip("Multiplier on Bezier tangent length. 1 = default smoothness, lower = tighter curves, higher = more sweeping.")]
        public float curveStrength = 1f;
        [Tooltip("Knots inserted per segment between nodes. Higher = spline follows path more closely.")]
        public int curveSubdivisions = 2;

        [Tooltip("How sharply the channel's width changes at this path's width overrides. 0 eases " +
                 "it in and out of every node; 1 changes it in a straight line from node to node, " +
                 "with a corner at each one.")]
        [Range(0f, 1f)] public float angularWidths;

        [Tooltip("How sharply the run rises and falls at this path's nodes. 0 rounds every change " +
                 "of slope; 1 runs straight slopes from node to node, with a corner at each one. " +
                 "Seen from above the path keeps its curves.")]
        [Range(0f, 1f)] public float angularHeights;

        [Tooltip("River Walkway set on the whole path: from Offset along the path, for Length. A " +
                 "node with River Walkway ticked overrides it from that node to the next node.")]
        public DesignerPathWalkway pathWalkway = new();

        [Tooltip("River Walkway 2 set on the whole path, the same way as River Walkway.")]
        public DesignerPathWalkway pathWalkway2 = new();

        [Tooltip("Lets this path's river run shape the landscape around it.")]
        public bool landscapeInfluence;

        [Tooltip("Brings the landscape up to the rim top along the run's outer edge.")]
        public bool landscapeToOuterRim = true;

        [Tooltip("How far out past the run's outer edge the landscape is shaped, before it eases " +
                 "back to its own hills.")]
        [Min(0f)] public float influenceDistance = 10f;

        [Tooltip("How far the landscape is drawn up toward the rim top: 1 meets it, 0.5 goes " +
                 "halfway, 0 leaves the hills as they are.")]
        [Range(0f, 1f)] public float influenceStrength = 1f;

        [Tooltip("Moves the influenced landscape up (positive) or down (negative) from the height " +
                 "it is drawn to, in metres.")]
        public float influenceVerticalOffset;

        [Tooltip("Calms the hills' rocky noise further out round the influenced area: it is eased " +
                 "away over the Influence Distance times (1 + this). 0 calms it only as far as " +
                 "the landscape is lifted.")]
        [Min(0f)] public float influenceSmoothFactor;

        [Tooltip("How far out past the run's outer edge the landscape is cut away, leaving a gap " +
                 "round it. Negative tucks the landscape in under the rim instead.")]
        public float cutoutGap = -LandscapeHillHeight.RiverEdgeTuck;

        [Tooltip("Nodes on this path where the influence is cancelled: the stretch of run nearest " +
                 "each one is cut only, never lifted.")]
        public List<string> influenceCancelledNodes = new();

        [Tooltip("What this path's river run is built as: the stone Structural River Run, or a " +
                 "Landscape Natural River Run in the landscape's material.")]
        public RunType runType = RunType.StructuralRiverRun;

        [Tooltip("Landscape Natural River Run only. 0 keeps the rim flat with square corners, 1 " +
                 "rounds it fully. With the outer walls off only the channel side rounds, so the " +
                 "outer edge stays level with the ground.")]
        [Range(0f, 1f)] public float rimRounding;

        [Tooltip("Landscape Natural River Run only. Off leaves the run without outer walls, so " +
                 "the landscape runs straight onto its rim. Needs Landscape Influence and " +
                 "Landscape to Outer Rim on.")]
        public bool outerWalls = true;

        [Tooltip("Landscape Natural River Run only, with Outer Walls on. How far, in world units, " +
                 "the outer corner is stretched out past the rim's outer edge — and how far it " +
                 "drops by the same — before the outer wall goes on down vertically. 0 is the " +
                 "plain vertical wall.")]
        [Min(0f)] public float outerFlare;

        [Tooltip("Landscape Natural River Run only. How far, in world units, each bank wobbles in " +
                 "and out at the waterline — each bank on its own noise. The rim's outer edge stays " +
                 "put, and the wobble eases out at the run's ends, junction mouths, rim nodes, " +
                 "bridges, archways and portholes. 0 is a straight bank.")]
        [Min(0f)] public float bankNoise;

        [Tooltip("Landscape Natural River Run only. How far along the river, in world units, one " +
                 "wobble of the Bank Noise runs — and how far it takes to ease out.")]
        [Min(0.1f)] public float bankNoiseLength = 4f;

        [Tooltip("Gives this path's water its own colour in place of the Level Select River " +
                 "Tuner's Water Colour. The lines, grain and depth still go on over it.")]
        public bool waterColourOverride;

        [Tooltip("This path's water colour, while Water Colour Override is on.")]
        public Color waterColour = new Color(0.836478f, 0.836478f, 0.836478f, 1f);
    }

    [Serializable]
    public class DesignerJunction
    {
        public string junctionId;
        public string nodeId;
        public List<string> pathIds = new();
        public string riverPathId;   // path the junction was clicked on (mid-stream)
        public string branchPathId;  // path extruded from the junction node (branch)

        [Tooltip("No longer used (2026-11-10): a crossroads is found from the rivers at the node " +
                 "and built as a square hub. Kept only so older data still loads.")]
        [HideInInspector] public string mirrorBranchPathId;

        [Tooltip("The lead-in nodes this junction placed beside it — one either side on the " +
                 "river running through, one on the branch (and one on the mirror branch) — all " +
                 "at the junction's height.")]
        public List<JunctionLeadIn> leadIns = new();
    }

    /// <summary>
    /// A node a junction places next to it on each river that meets it, at the junction's own
    /// height: the two on the river running through stand on one straight line across the
    /// junction, the branch's stands straight out along the way the branch leaves. Locked to the
    /// junction, the same way a pool's lead-in is.
    /// </summary>
    [Serializable]
    public class JunctionLeadIn
    {
        public string nodeId;
    }

    /// <summary>
    /// A node where one river was split in two: the river before it ends there and the river
    /// after it starts there. Not a T — neither carries on through — so the two runs are left
    /// open where they meet and turned to one heading, and the water carries straight on.
    /// </summary>
    [Serializable]
    public class DesignerRiverJoin
    {
        public string nodeId;
    }

    [Serializable]
    public class DesignerShop
    {
        public string nodeId;
        public string pathId;
        public float pathT;
        public GameObject shopPrefabOverride;
        public GameObject[] shopItems = new GameObject[4];
    }

    [Serializable]
    public class DesignerObstacle
    {
        public string obstacleId;
        public string pathId;
        public float pathT;
        public int soulSlotCount;
        public bool hasVideoOrb = true;
        public GameObject obstaclePrefab;
    }

    [Serializable]
    public class DesignerArenaEntrance
    {
        public string nodeId;
        public int    entranceIndex;

        [Tooltip("The side of the arena this entrance sits on, once its arena's entrances are " +
                 "on compass points.")]
        public Compass compass;

        [Tooltip("Tick to give the river arriving at this entrance its own overlap. Left off, " +
                 "it follows River Overlap in Procedural Generation.")]
        public bool overrideRunOverlap;

        [Tooltip("How far this entrance's own river pushes into the arena, used when Override " +
                 "Run Overlap is on.")]
        [Min(0f)] public float runOverlap;

        [Tooltip("Tick to stand the entrance prefab in its own place inside the archway. Left " +
                 "off, it follows Entrance Alignment in Procedural Generation.")]
        public bool overrideAlignment;

        [Tooltip("Where the entrance prefab stands inside this door's archway, used when " +
                 "Override Alignment is on.")]
        public ArenaEntranceAlignment alignment = new ArenaEntranceAlignment();

        [Tooltip("How far out past this door the boat appears when the player leaves the level " +
                 "by it, facing away from the door.")]
        [Min(0f)] public float boatSpawnDistance = 3f;

        [Tooltip("What the Enter prompt reads at this door. Empty = \"Enter\" and the level's name.")]
        public string enterPrompt = "";

        [Tooltip("How near the boat has to be to this door to be offered Enter, flat across the " +
                 "water. Also the door's trigger sphere, where souls are counted into the level.")]
        [Min(0f)] public float enterReach = 2.87f;

        [Tooltip("The Level Designer level this door leads into, and the door there the boat comes out of.")]
        public DesignerDoorLink doorLink = new DesignerDoorLink();
    }

    /// <summary>
    /// Where a door leads: another Level Designer level, and the door in it the boat comes out of —
    /// one of that level's arena doors (its arena's node + entrance) or wall entrances (the wall's
    /// id + its node's id).
    /// </summary>
    [Serializable]
    public class DesignerDoorLink
    {
        [Tooltip("The Level Designer level this door leads into.")]
        public LevelSelectDesignerData level;

        public string arenaNodeId = "";
        public int    entrance;
        public string wallId      = "";
        public string wallNodeId  = "";

        /// <summary>Whether a door in the level has been picked.</summary>
        public bool HasDoor => !string.IsNullOrEmpty(arenaNodeId) || !string.IsNullOrEmpty(wallId);

        /// <summary>Leads somewhere: a level, and a door in it.</summary>
        public bool IsSet => level != null && HasDoor;

        /// <summary>The picked door, the way the doors in the level's scene name themselves.</summary>
        public string DoorKey => !string.IsNullOrEmpty(arenaNodeId)
            ? LevelSelectDoors.ArenaKey(arenaNodeId, entrance)
            : LevelSelectDoors.WallKey(wallId, wallNodeId);
    }

    [Serializable]
    public class DesignerArena
    {
        public string     nodeId;
        public GridData   gridData;
        public int        entranceIndex;
        public GameObject arenaPrefabOverride;

        [Tooltip("World-space radius of the arena — read from LevelSelectArenaRadiusGizmo on the prefab. " +
                 "Controls ring display and entrance node placement in the designer.")]
        public float arenaRadius = 10f;

        [Tooltip("Tick to give this arena its own wall shape. Left off, it takes the default " +
                 "in Procedural Generation.")]
        public bool overrideWall;

        [Tooltip("Stand an archway over every one of this arena's entrances.")]
        public bool archwayOnEntrances;

        [Tooltip("Tick to give this arena its own archway shape. Left off, it takes the default " +
                 "in Procedural Generation.")]
        public bool overrideArchway;

        [Tooltip("This arena's own archway shape, used when Override Archway is on.")]
        public ArenaArchwayProfile archwayProfile = new ArenaArchwayProfile();

        [Tooltip("Tick to give this arena's doors their own shape. Left off, they take the " +
                 "default in Procedural Generation.")]
        public bool overrideDoor;

        [Tooltip("This arena's own door shape, used when Override Door is on.")]
        public ArenaDoorProfile doorProfile = new ArenaDoorProfile();

        [Tooltip("The door preset last loaded onto this arena or saved from it. Its settings " +
                 "are copied, not shared, so editing them here does not touch the preset.")]
        public ArenaDoorPreset doorPreset;

        [Tooltip("This arena's own wall shape, used when Override Wall is on. Its radius is the " +
                 "arena boundary, and is what the ring display and entrance nodes follow.")]
        public ArenaWallProfile wallProfile = new ArenaWallProfile();

        [Tooltip("Stand a lollipop tower in the middle of the arena, its base on the water.")]
        public bool hasCentreTower;

        [Tooltip("The lollipop tower in the middle of the arena — stem and orb sizes.")]
        public LollipopTower centreTower = new LollipopTower();

        [Tooltip("The tower preset this arena's centre tower is built from — edit it with Edit in the " +
                 "designer, and this tower changes with it.")]
        public LollipopTowerPreset centreTowerPreset;

        [Tooltip("Scales the whole centre tower where it stands here. Kept with this arena, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float centreTowerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool centreTowerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float centreTowerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool centreTowerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset centreTowerPowerWarpPreset;

        [Tooltip("Tick to give the river arriving at this arena's primary entrance its own " +
                 "overlap. Left off, it follows River Overlap in Procedural Generation.")]
        public bool overrideRunOverlap;

        [Tooltip("How far the primary entrance's own river pushes into the arena, used when " +
                 "Override Run Overlap is on.")]
        [Min(0f)] public float runOverlap;

        [Tooltip("Tick to stand this arena's primary entrance prefab in its own place inside " +
                 "the archway. Left off, it follows Entrance Alignment in Procedural Generation.")]
        public bool overrideEntranceAlignment;

        [Tooltip("Where the primary entrance prefab stands inside its archway, used when " +
                 "Override Entrance Alignment is on.")]
        public ArenaEntranceAlignment entranceAlignment = new ArenaEntranceAlignment();

        [Tooltip("How far out past the primary door the boat appears when the player leaves the " +
                 "level by it, facing away from the door.")]
        [Min(0f)] public float boatSpawnDistance = 3f;

        [Tooltip("What the Enter prompt reads at the primary door. Empty = \"Enter\" and the level's name.")]
        public string enterPrompt = "";

        [Tooltip("How near the boat has to be to the primary door to be offered Enter, flat across " +
                 "the water. Also the door's trigger sphere, where souls are counted into the level.")]
        [Min(0f)] public float enterReach = 2.87f;

        [Tooltip("The Level Designer level the primary door leads into, and the door there the boat comes out of.")]
        public DesignerDoorLink doorLink = new DesignerDoorLink();

        /// <summary>Where door <paramref name="entranceIndex"/> of this arena leads. Null when it has no door.</summary>
        public DesignerDoorLink DoorLinkAt(int entranceIndex)
        {
            if (entranceIndex == this.entranceIndex) return doorLink ??= new DesignerDoorLink();
            var sec = secondaryEntrances?.Find(s => s != null && s.entranceIndex == entranceIndex);
            return sec == null ? null : sec.doorLink ??= new DesignerDoorLink();
        }

        // One entry per additional entrance beyond the primary (nodeId above)
        public List<DesignerArenaEntrance> secondaryEntrances = new List<DesignerArenaEntrance>();

        [Tooltip("On once Refresh Lead-ins has put this arena's entrances on compass points. " +
                 "From then on the entrances are locked to those points.")]
        public bool compassEntrances;

        [Tooltip("The side of the arena the primary entrance sits on, when Compass Entrances is on.")]
        public Compass compass = Compass.South;

        [Tooltip("The lead-in nodes this arena placed, one per entrance a river arrives at.")]
        public List<ArenaLeadIn> leadIns = new();

        [Tooltip("This arena's locked doors, one entry per entrance that has been ticked Locked " +
                 "(an entry left unticked keeps its prompt and reach for next time).")]
        public List<DesignerDoorLock> doorLocks = new();

        /// <summary>The lock on entrance <paramref name="entranceIndex"/>, or none.</summary>
        public DesignerDoorLock DoorLockAt(int entranceIndex)
            => doorLocks?.Find(l => l != null && l.entranceIndex == entranceIndex);

        /// <summary>Whether entrance <paramref name="entranceIndex"/> is ticked Locked.</summary>
        public bool IsDoorLocked(int entranceIndex) => DoorLockAt(entranceIndex) is { locked: true };
    }

    /// <summary>
    /// A lock on one arena entrance: the door lets nothing in until it is unlocked by pressing E at
    /// it. With a Needs Event, E is offered only once that Event has been triggered; without one,
    /// straight away.
    /// </summary>
    [Serializable]
    public class DesignerDoorLock
    {
        [Tooltip("Index into GridData.entrances for the door this locks.")]
        public int entranceIndex = -1;

        [Tooltip("Whether the door is locked.")]
        public bool locked;

        [Tooltip("What the prompt reads at the door. The key is added by the prompt itself.")]
        public string prompt = "Unlock the door";

        [Tooltip("How near the boat has to be to the door, measured flat across the water.")]
        [Min(0f)] public float radius = 3f;

        [Tooltip("Pressing E to unlock the door also plays a camera sequence.")]
        public bool unlockCinematic;

        [Tooltip("The camera sequence played as the door is unlocked.")]
        public CameraSequencePreset unlockCinematicPreset;

        // Same as a node's Pin Cameras: the preset's cameras move with the door's node.
        // unlockCinematicPinnedAt is where that node stood when they were last moved.
        public bool    unlockCinematicPinCameras;
        public Vector3 unlockCinematicPinnedAt;

        [Tooltip("The Event (EventLibrary id) that has to have been triggered before E unlocks the " +
                 "door. Empty = E unlocks it straight away.")]
        public string needsEvent = "";

        [Tooltip("The Event (EventLibrary id) unlocking the door triggers. Empty = none.")]
        public string triggersEvent = "";
    }

    /// <summary>
    /// A node an arena places straight out from one of its entrances, so the river arrives square
    /// on to it. Locked to the arena, the same way a pool's lead-in is.
    /// </summary>
    [Serializable]
    public class ArenaLeadIn
    {
        public string nodeId;
        public string entranceNodeId;
    }

    /// <summary>
    /// A circular basin on the river, built by revolving the same cross-section a run is swept
    /// along. <see cref="islandRadius"/> is what separates the shapes the designer draws: 0 for
    /// an open pool, anything larger for a pool with a centre — and a pool that several rivers
    /// meet is a roundabout. Any path starting, ending or passing through <see cref="nodeId"/>
    /// meets it — a path passing through is split there, in on one side and out on the other.
    /// </summary>
    [Serializable]
    public class DesignerPool
    {
        public string nodeId;

        [Tooltip("Tick to give this pool its own shape. Left off, it takes the default in " +
                 "Procedural Generation.")]
        //
        // Defaults ON, and deliberately: every pool authored before there WAS a default carries
        // its own radii, and the flag is absent from those saved files. Unity runs the field
        // initialiser before applying what the file holds, so a pool that predates this keeps
        // the shape it was drawn with instead of silently snapping to the default. New pools
        // are created with it off (see the designer), so the default is what they follow.
        public bool overrideShape = true;

        [Tooltip("Radius of the water — the channel edge. The rim goes on outside this by the " +
                 "river profile's rim width.")]
        [Min(0.05f)] public float poolRadius = 3f;

        [Tooltip("Radius of the plinth in the middle, flush with the rim. 0 leaves an open bowl.")]
        [Min(0f)] public float islandRadius = 1f;

        [Tooltip("How far the floor drops below the rim at its deepest — the middle of a bowl, " +
                 "or the centre of the ring channel. 0 takes the river's own channel depth.")]
        [Min(0f)] public float floorDepth = 0f;

        public Color editorColor = new Color(0.35f, 0.75f, 1f);

        [Tooltip("The lead-in nodes this pool placed on its compass points, one per river.")]
        public List<PoolLeadIn> leadIns = new();

        [Tooltip("Stand a tower in the middle of the island. Only built when the pool has an " +
                 "island — never in an open pool.")]
        public bool hasTower;

        [Tooltip("Fades the island tower when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("A wall standing up off the pool's rim, open where each river comes in.")]
        public PoolRimWall rimWall = new PoolRimWall();

        [Tooltip("Fill this pool with soul juice and the souls below, circling in its water.")]
        public bool soulFishArea;

        [Tooltip("A camera looking at this pool's soul fish gate. A gate puzzle with Cinematic on cuts " +
                 "to it while the gate fades.")]
        public bool gateCamera;

        [Tooltip("How far below the water surface the soul fish gate's foot goes, so nothing swims under it.")]
        [Min(0f)] public float gateDrop = 0.1f;

        [Tooltip("The soul fish gate stops the boat until it is opened.")]
        public bool gateBlocksBoat;

        [Tooltip("The soul fish gate holds this pool's fish in until it is opened. Off: they go as soon " +
                 "as the soul juice reaches their path.")]
        public bool gateBlocksSouls = true;

        [Tooltip("The souls circling in this pool when it is a Soul Fish Area — claimed here, so no level or " +
                 "route can take them too.")]
        public List<SoulData> soulFishAreaSouls = new List<SoulData>();

        [Tooltip("The tower in the middle of the island — stem and orb sizes.")]
        public LollipopTower tower = new LollipopTower { stemRadius = 0.05f, stemHeight = 0.8f, orbRadius = 0.25f,
                                                     baseRadius = 0.12f, baseHeight = 0.08f };

        [Tooltip("The tower preset this pool's tower is built from — edit it with Edit in the designer, " +
                 "and this pool's tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("Which tower stands in the middle of the island: a lollipop, or a turret.")]
        public TowerKind towerKind = TowerKind.Lollipop;

        [Tooltip("The turret in the middle of the island, when Kind is Turret.")]
        public TurretTower turret = new TurretTower
        {
            body = new LollipopTower { stemRadius = 0.05f, stemHeight = 0.8f, orbRadius = 0.25f,
                                       baseRadius = 0.12f, baseHeight = 0.08f },
            noseLength = 0.3f, noseOuterRadius = 0.075f, noseInnerRadius = 0.045f,
        };

        [Tooltip("The turret preset this pool's turret is built from — edit it with Edit in the designer, " +
                 "and this pool's turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Kept with this placement, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("Whether the angel lands on top of the tower on this island.")]
        public DesignerPerch towerPerch = new DesignerPerch();

        [Tooltip("The soul juice tank in the middle of the island, when Kind is Soul Juice Tank — " +
                 "where a soul route begins.")]
        [FormerlySerializedAs("soulsPool")]
        public SoulJuiceTank soulJuiceTank = new SoulJuiceTank();

        [Tooltip("The soul juice tank preset this pool's tower is built from — edit it with Edit in the designer, " +
                 "and this pool's tower changes with it.")]
        [FormerlySerializedAs("soulsPoolPreset")]
        public SoulJuiceTankPreset soulJuiceTankPreset;

        [Tooltip("The hub on a pipe this pool's soul juice tank takes its intake from — a pipe node " +
                 "ticked Hub, by its hub id. Empty = no intake.")]
        public string tankHubId;

        [Tooltip("The soul fish bowl in the middle of the island, when Kind is Soul Fish Bowl.")]
        public SoulFishBowl soulFishBowl = new SoulFishBowl();

        [Tooltip("The soul fish bowl preset this pool's bowl is built from — edit it with Edit in the designer, " +
                 "and this pool's bowl changes with it.")]
        public SoulFishBowlPreset soulFishBowlPreset;

        [Tooltip("The NomKabarTree in the middle of the island, when Kind is NomKabar Tree — natural pools only. " +
                 "Left without arms until it is first picked, when it takes the Default NomKabarTree.")]
        public NomKabarTree nomKabarTree = new NomKabarTree();

        [Tooltip("The NomKabarTree preset this pool's tree is built from — edit it with Edit in the designer, " +
                 "and this pool's tree changes with it.")]
        public NomKabarTreePreset nomKabarTreePreset;

        [Tooltip("How far the NomKabarTree is turned about its stem, in degrees. Kept with this placement.")]
        public float nomKabarTreeTurn;

        [Tooltip("Pressing E at the soul juice tank also plays a camera sequence, as the souls are let out.")]
        public bool towerCinematic;

        [Tooltip("The camera sequence the soul juice tank plays when its souls are let out.")]
        public CameraSequencePreset towerCinematicPreset;

        // Same as a node's Pin Cameras: the preset's cameras move with this pool. towerCinematicPinnedAt
        // is where the pool's node stood when they were last moved.
        public bool    towerCinematicPinCameras;
        public Vector3 towerCinematicPinnedAt;

        [Tooltip("Soul juice tank: the Event (EventLibrary id) letting its souls out triggers. Empty = none.")]
        public string towerTriggersEvent = "";
    }

    /// <summary>
    /// A pool's island has to be wider than this for a tower to stand in its middle. 0 — any
    /// island will do (the user lifted the old 0.5 limit, 2026-09-28); an open pool has none.
    /// </summary>
    public const float PoolTowerMinIsland = 0f;

    /// <summary>
    /// The pool on <paramref name="nodeId"/> when it really stands a soul juice tank — ticked,
    /// of that kind, and on an island wide enough for it to be built. Null otherwise. The one
    /// answer the designer and the runtime both ask, so a route can't start from a tower the
    /// scene never built.
    /// </summary>
    public DesignerPool SoulJuiceTankPoolAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;

        var pool = pools.Find(p => p != null && p.nodeId == nodeId);
        if (pool == null || !pool.hasTower || pool.towerKind != TowerKind.SoulJuiceTank || pool.soulJuiceTank == null)
            return null;

        return PoolShapeFor(pool).islandRadius > PoolTowerMinIsland ? pool : null;
    }

    /// <summary>True when the route begins at a soul juice tank — the only place a route may start.</summary>
    public bool RouteStartsAtSoulJuiceTank(SoulRoute route)
        => route != null && SoulJuiceTankPoolAt(route.originNodeId) != null;

    // Both stands a block on each bank, each with its own settings (see DesignerOutpost.bothLeft).
    public enum OutpostSide { Left, Right, Both }

    // Which way an outpost's slope runs along the walkway from its opening, looking down the
    // path the way it was drawn.
    public enum OutpostSlopeWay { Downstream, Upstream, Front }

    /// <summary>
    /// A square block standing beside a river run — an installation outpost. It is placed at a
    /// point along a path and stands on one bank, butted against the run's outer edge, with a
    /// wall around the top.
    ///
    ///          |<---- width (along the river) ---->|
    ///           _____                         _____    <- wall top (height + wall height)
    ///          |     |_______________________|     |   <- floor    (height)
    ///   run    |                                   |
    ///  ________|                                   |   <- rim top  (0)
    ///          |<- depth (away from the river) ->  |
    ///
    /// The bottom carries on down with every other generated piece, so it is not authored here.
    /// </summary>
    [Serializable]
    public class DesignerOutpost
    {
        public string outpostId;
        public string pathId;
        public float  pathT;

        [Tooltip("Fades its blocks and towers when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Which bank it stands on, looking down the path the way it was drawn — or Both, " +
                 "a block on each bank with its own settings.")]
        public OutpostSide side = OutpostSide.Right;

        [Tooltip("How far it runs along the river.")]
        [Min(0.01f)] public float width = 1.2f;

        [Tooltip("How far it reaches away from the river, measured out from the run's outer edge.")]
        [Min(0.01f)] public float depth = 0.8f;

        [Tooltip("How far its floor stands above the rim top of the river run.")]
        [Min(0f)] public float height = 0.6f;

        [Tooltip("Thickness of the wall around the top.")]
        [Min(0f)] public float wallThickness = 0.05f;

        [Tooltip("How far the wall around the top stands above the floor.")]
        [Min(0f)] public float wallHeight = 0.1f;

        [Tooltip("The lollipop tower standing on the floor — stem and orb sizes.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("Moves the tower's base across the floor from its centre: x along the river, " +
                 "y away from it.")]
        public Vector2 towerOffset = Vector2.zero;

        [Tooltip("A round column on the back corner down the path the way it was drawn, centred " +
                 "in the wall's corner and running all the way down.")]
        public bool columnDownstream = false;

        [Tooltip("Stands a lollipop tower on the downstream column's top.")]
        public bool towerOnDownstream = true;

        [Tooltip("A round column on the back corner up the path the way it was drawn, centred " +
                 "in the wall's corner and running all the way down.")]
        public bool columnUpstream = false;

        [Tooltip("Stands a lollipop tower on the upstream column's top.")]
        public bool towerOnUpstream = true;

        [Tooltip("How far the columns' tops stand above the floor.")]
        [Min(0f)] public float columnHeight = 0.2f;

        [Tooltip("Radius of the columns, centred in the wall's corner.")]
        [Min(0.001f)] public float columnRadius = 0.1f;

        /// <summary>
        /// Whether any column carries a lollipop. When none does, the one tower stands on the floor
        /// off its offset.
        /// </summary>
        public bool TowerOnAColumn => (columnDownstream && towerOnDownstream) ||
                                      (columnUpstream   && towerOnUpstream);

        [Tooltip("Round holes bored into the solid block, from its river face or its back face. " +
                 "Saved in the outpost preset.")]
        public List<DesignerOutpostPorthole> portholes = new();

        [Tooltip("Carvings from the Wall Carving Library on the block's outside faces. Saved in the " +
                 "outpost preset.")]
        public List<DesignerOutpostCarving> carvings = new();

        // The opening and its slope stay with the placement, not the preset: they are only built
        // where a river walkway runs along this bank.

        [Tooltip("A gap in the wall facing the river, from the floor up to the wall's top. Only " +
                 "built where a river walkway runs along this bank.")]
        public bool opening = false;

        [Tooltip("How wide the gap in the wall is, along the river.")]
        [Min(0.01f)] public float openingWidth = 0.3f;

        [Tooltip("Moves the gap along the wall from its middle — down the path the way it was " +
                 "drawn when positive. Kept clear of the wall's corners.")]
        public float openingOffset = 0f;

        [Tooltip("A slope on the walkway from the opening down to the walkway's top: flat in " +
                 "front of the opening, then straight down along the walkway.")]
        public bool slope = false;

        [Tooltip("Which way the slope runs from the opening: along the walkway down or up the " +
                 "path the way it was drawn, or Front — straight out from the face toward the river.")]
        public OutpostSlopeWay slopeWay = OutpostSlopeWay.Downstream;

        [Tooltip("How long the flat part is, measured from the far edge of the opening — never " +
                 "shorter than the opening is wide.")]
        [Min(0f)] public float landingLength = 0.3f;

        [Tooltip("How long the slope is, from the end of the flat part down to the walkway's top.")]
        [Min(0.01f)] public float slopeLength = 1f;

        [Tooltip("How far the slope reaches out from the outpost's face, toward the river — its " +
                 "own width, not the walkway's.")]
        [Min(0.01f)] public float slopeWidth = 0.2f;

        [Tooltip("The preset this outpost is built from — edit it with Edit in the designer, " +
                 "and this outpost changes with it.")]
        public InstallationOutpostPreset preset;

        [Tooltip("The tower preset this outpost's tower is built from — edit it with Edit in the designer, " +
                 "and this outpost's tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("Which tower stands on the outpost — on the floor or its columns: a lollipop, or a turret.")]
        public TowerKind towerKind = TowerKind.Lollipop;

        [Tooltip("The turret standing on the outpost, when Kind is Turret.")]
        public TurretTower turret = new TurretTower();

        [Tooltip("The turret preset this outpost's turret is built from — edit it with Edit in the designer, " +
                 "and this outpost's turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Kept with this placement, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("Whether the angel lands on top of this outpost's tower.")]
        public DesignerPerch towerPerch = new DesignerPerch();

        [Tooltip("How the Left bank's block is built when Side is Both — its own preset and " +
                 "settings. The settings above are then the Right bank's. Where it stands (path, " +
                 "along path, side) is always the outpost's own, never this one's.")]
        [SerializeReference] public DesignerOutpost bothLeft;

        /// <summary>
        /// The settings one bank's block is built from: the Left bank's own when Side is Both,
        /// otherwise this outpost's.
        /// </summary>
        public DesignerOutpost OnBank(OutpostSide bank)
            => side == OutpostSide.Both && bank == OutpostSide.Left && bothLeft != null ? bothLeft : this;

        public DesignerOutpost Clone()
        {
            var copy = (DesignerOutpost)MemberwiseClone();
            copy.tower      = tower?.Clone();
            copy.turret     = turret?.Clone();
            copy.towerPerch = towerPerch?.Clone();
            copy.bothLeft   = bothLeft?.Clone();
            copy.portholes  = ClonePortholes(portholes);
            copy.carvings   = CloneCarvings(carvings);
            return copy;
        }

        /// <summary>A copy of a carving list, each carving its own — never shared with the original.</summary>
        public static List<DesignerOutpostCarving> CloneCarvings(List<DesignerOutpostCarving> list)
            => list == null ? new List<DesignerOutpostCarving>()
                            : list.FindAll(c => c != null).ConvertAll(c => c.Clone());

        /// <summary>A copy of a porthole list, each porthole its own — never shared with the original.</summary>
        public static List<DesignerOutpostPorthole> ClonePortholes(List<DesignerOutpostPorthole> list)
            => list == null ? new List<DesignerOutpostPorthole>()
                            : list.FindAll(h => h != null).ConvertAll(h => h.Clone());
    }

    /// <summary>Which face of an outpost's block a porthole is bored into.</summary>
    public enum OutpostPortholeFace { RiverFace, BackFace }

    /// <summary>
    /// A porthole on an installation outpost: a round hole bored straight into the solid block
    /// under its floor, from the face toward the river or the back face, as deep as its Bore Depth
    /// — right through and out of the other face when that reaches it. The river porthole's
    /// settings, plus which face and how deep.
    /// </summary>
    [Serializable]
    public class DesignerOutpostPorthole
    {
        [Tooltip("Whether the porthole is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Which face it is bored into: the one toward the river, or the back face.")]
        public OutpostPortholeFace face = OutpostPortholeFace.RiverFace;

        [Tooltip("The porthole's radius. Kept small enough to fit in the block under its floor.")]
        [Min(0f)] public float radius = 0.08f;

        [Tooltip("How high the porthole's centre is above the river run's rim top. Kept so the " +
                 "hole stays in the block under its floor.")]
        public float height = 0.2f;

        [Tooltip("Moves the porthole along the block from its middle — down the path the way it " +
                 "was drawn when positive. Kept clear of the block's ends.")]
        public float offsetAlong = 0f;

        [Tooltip("How far it is bored in from its face. As deep as the block or more goes right " +
                 "through and out of the other face.")]
        [Min(0.001f)] public float boreDepth = 0.2f;

        public DesignerOutpostPorthole Clone() => (DesignerOutpostPorthole)MemberwiseClone();
    }

    /// <summary>Which outside face of an outpost's block a carving is on.</summary>
    public enum OutpostCarvingFace { RiverFace, BackFace, UpstreamEnd, DownstreamEnd }

    /// <summary>
    /// A carving on an installation outpost: a normal map from the Wall Carving Library on one of
    /// the block's outside faces, drawn by the stone shader as a wall node's Carving is.
    /// </summary>
    [Serializable]
    public class DesignerOutpostCarving
    {
        [Tooltip("Whether the carving is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Which carving, by its name in the Wall Carving Library.")]
        public string carvingName = "";

        [Tooltip("Which outside face it is on: toward the river, the back, or the end up or down the " +
                 "path the way it was drawn.")]
        public OutpostCarvingFace face = OutpostCarvingFace.RiverFace;

        [Tooltip("How high the carving's middle is above the river run's rim top.")]
        public float height = 0.2f;

        [Tooltip("Moves the carving across its face from the middle — on the river and back faces " +
                 "down the path the way it was drawn when positive; on the ends away from the river.")]
        public float offsetAlong = 0f;

        [Tooltip("How wide the carving is. Its height follows from the picture's shape.")]
        [Min(0.0001f)] public float scale = 0.15f;

        [Tooltip("How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper.")]
        [Min(0f)] public float strength = 1f;

        [Tooltip("How far the carving is turned about its middle, in degrees: clockwise as seen standing in front of the face, 0 upright.")]
        public float rotation;

        public DesignerOutpostCarving Clone() => (DesignerOutpostCarving)MemberwiseClone();
    }

    public enum StructureShape { Block, RoundColumn }
    public enum StructureTop   { None, Lollipop, Turret, Outpost }

    /// <summary>
    /// A freestanding structure: a block or a round column dropped anywhere on the map, standing
    /// on the landscape under its centre (riding the hills, as a spike does), with something on
    /// top — nothing, a lollipop tower, a turret, or an outpost (its walls round the top, square on
    /// a block and a ring on a round column, with its columns and towers).
    ///
    /// The outpost top keeps a whole <see cref="DesignerOutpost"/>, so its presets and columns
    /// work as an outpost's do; its width, depth and height are always the structure's
    /// own, written onto it before it is used. It is never in <see cref="outposts"/>.
    /// </summary>
    [Serializable]
    public class DesignerStructure : IIslandPiece
    {
        public string structureId;

        [Tooltip("Where its centre stands on the map.")]
        public Vector2 positionXZ;

        Vector2 IIslandPiece.PositionXZ { get => positionXZ; set => positionXZ = value; }
        [Tooltip("The island whose preset placement point stood this here — empty for a piece placed by hand.")]
        [HideInInspector] public string islandId;
        [HideInInspector] public string islandPointId;
        string IIslandPiece.IslandId      { get => islandId;      set => islandId      = value; }
        string IIslandPiece.IslandPointId { get => islandPointId; set => islandPointId = value; }
        [Tooltip("The Scale of the island placement point that stood it — every size of its preset multiplied by it.")]
        [HideInInspector] public float islandPointScale = 1f;

        [Tooltip("The Freestanding Structure preset its settings come from — Edit it in the designer, and every " +
                 "structure using it changes with it. None: its settings are its own.")]
        public FreestandingStructurePreset structurePreset;

        [Tooltip("A rectangular block, or a round column.")]
        public StructureShape shape = StructureShape.Block;

        [Tooltip("The block's size along its own x.")]
        [Min(0.01f)] public float width = 0.8f;

        [Tooltip("The block's size along its own z.")]
        [Min(0.01f)] public float depth = 0.8f;

        [Tooltip("The round column's radius.")]
        [Min(0.01f)] public float radius = 0.4f;

        [Tooltip("How far its top stands above the landscape under its centre.")]
        [Min(0f)] public float height = 0.6f;

        [Tooltip("Which way it is turned, in degrees, clockwise seen from above.")]
        public float turn = 0f;

        [Tooltip("What stands on top.")]
        public StructureTop top = StructureTop.None;

        [Tooltip("The lollipop tower on top, when Top is Lollipop.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("The tower preset this tower is built from — edit it with Edit in the designer, " +
                 "and this tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("The turret on top, when Top is Turret.")]
        public TurretTower turret = new TurretTower();

        [Tooltip("The turret preset this turret is built from — edit it with Edit in the designer, " +
                 "and this turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Not saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("Somewhere the angel can land — the top of the tower, or the structure's top.")]
        public DesignerPerch perch = new DesignerPerch();

        [Tooltip("Fades the structure and its top when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
        public bool fogRepel = true;
        [Tooltip("Uses Fog Repel Radius instead of the structure's own size.")]
        public bool fogRepelOverride;
        [Tooltip("The radius fog is held off from, when Override Radius is ticked.")]
        [Min(0f)] public float fogRepelRadius = 0.5f;

        [Tooltip("The outpost on top, when Top is Outpost — walls, columns and tower.")]
        public DesignerOutpost outpost = new DesignerOutpost();

        public DesignerStructure Clone()
        {
            var copy = (DesignerStructure)MemberwiseClone();
            copy.tower   = tower?.Clone();
            copy.turret  = turret?.Clone();
            copy.perch   = perch?.Clone();
            copy.outpost = outpost?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// What happens when the boat stands near something the designer places and the player
    /// presses the interact key: a prompt comes up, and pressing it shows a poster.
    ///
    /// Held apart from the thing it is on, so a rim node display, an outpost's characters and
    /// whatever comes later all carry the same block and read the same way in the panel.
    /// </summary>
    [Serializable]
    public class DesignerInteract
    {
        [Tooltip("Whether this one can be interacted with at all.")]
        public bool enabled = false;

        [Tooltip("What the prompt reads. The key is added by the prompt itself, so this is " +
                 "just the doing — \"Look at the poster\".")]
        public string prompt = "Look";

        [Tooltip("How near the boat has to be, measured flat across the water.")]
        [Min(0f)] public float radius = 3f;

        [Tooltip("Which poster in the map's poster library it shows, by name.")]
        public string posterName;

        [Tooltip("The Event (EventLibrary id) this triggers once its interaction has finished — a " +
                 "puzzle only once solved. Empty = none.")]
        public string triggersEvent = "";

        public DesignerInteract Clone() => (DesignerInteract)MemberwiseClone();
    }

    /// <summary>
    /// Somewhere the angel can land, hung on whatever was just generated. She holds a flight
    /// above the boat and comes down onto the nearest of these that the BOAT has sailed into —
    /// so the radii here are measured from the thing she lands on, not from her.
    ///
    /// The same fields the Grid Designer puts on a marked spike, so a perch reads the same
    /// wherever it is authored; the tip height is not among them, because the thing she stands
    /// on knows its own — a tower hands over the top of its orb, a marker its own height.
    /// </summary>
    [Serializable]
    public class DesignerPerch
    {
        [Tooltip("Whether the angel can land here at all.")]
        public bool enabled = false;

        [Tooltip("Sail inside this and she comes down here; back outside it and she leaves.")]
        [Min(0f)] public float perchRadius = 12f;

        [Tooltip("Always come down the moment the boat arrives, rather than only when she " +
                 "happens to be looking for somewhere to land.")]
        public bool priority = false;

        [Tooltip("She starts the map stood here. Only one perch should have this — the first " +
                 "one found wins. She holds it however far off the boat is, and only joins the " +
                 "flight once you have sailed inside its radius.")]
        public bool startPerch = false;

        [Tooltip("Radius of the curve she lands along. 0 = straight at it.")]
        [Min(0f)] public float landingCurveSize = 2f;

        [Tooltip("Tick to let her be talked to here. The prompt and the key are the map's own, " +
                 "the same ones a poster uses.")]
        public bool talkEnabled = false;

        [Tooltip("How near the boat has to be to talk to her here, measured flat. Kept inside " +
                 "the perch radius — a talk range reaching further would arm the key for a boat " +
                 "she is already leaving.")]
        [Min(0f)] public float talkRadius = 4f;

        [Tooltip("What the prompt reads. The key is added by the prompt itself.")]
        public string talkPrompt = "Talk";

        [Tooltip("What she says here. Split on \"/\" into one line per press.")]
        [TextArea(1, 4)] public string talkText = "";

        [Tooltip("Talk branch: the Event (EventLibrary id) that decides which lines she says. Once " +
                 "triggered she says the 'if triggered' lines instead. Empty = no branch.")]
        public string talkBranchEvent = "";

        [Tooltip("Talk branch: what she says once the branch's Event has been triggered. Split on \"/\".")]
        [TextArea(1, 4)] public string talkTextIfTriggered = "";

        [Tooltip("The Event (EventLibrary id) talking to her here triggers. Empty = none.")]
        public string talkTriggersEvent = "";

        [Tooltip("How far her talk camera sits from her while she talks here, along its own view. " +
                 "0 = the distance authored on the angel prefab's camera.")]
        [Min(0f)] public float talkCameraDistance = 0f;

        [Tooltip("This perch is one step of a Perch Chain. Perched on a step, she flies to the " +
                 "any step of the chain the moment the boat enters that step's radius, and " +
                 "stays with the chain until the boat enters a perch outside the group.")]
        public bool chain = false;

        [Tooltip("Which chain this perch belongs to. Steps sharing a group are one chain.")]
        public string chainGroup = "";

        [Tooltip("This perch's place in its chain. Kept for reference — she flies to any step.")]
        public int chainStep = 1;

        public DesignerPerch Clone() => (DesignerPerch)MemberwiseClone();
    }

    /// <summary>
    /// A perch standing on nothing the designer generated — dropped where you like, at whatever
    /// height you like. This is what covers everything that has no perch block of its own: park
    /// one on top of a pipe, a wall or a hill and she lands there just the same.
    /// </summary>
    [Serializable]
    public class DesignerPerchMarker
    {
        public string perchId;

        [Tooltip("Where it stands on the map.")]
        public Vector2 positionXZ;

        [Tooltip("How far her feet stand above the water here.")]
        public float height = 0.5f;

        [Tooltip("The landing itself — radii, priority, and what she says.")]
        public DesignerPerch perch = new DesignerPerch { enabled = true };

        public DesignerPerchMarker Clone()
        {
            var copy = (DesignerPerchMarker)MemberwiseClone();
            copy.perch = perch?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// An Orb of Omalon dropped on the map (Add ▾ > Orbs of Omalon) — the collectable, built from
    /// the Orb of Omalon prefab and sat on the water where it was dropped.
    /// </summary>
    [Serializable]
    public class DesignerOrbOfOmalon
    {
        public string orbId;

        [Tooltip("Where it sits on the map.")]
        public Vector2 positionXZ;

        public DesignerOrbOfOmalon Clone() => (DesignerOrbOfOmalon)MemberwiseClone();
    }

    /// <summary>
    /// A Lighting Zone dropped on the map (Add ▾ > Lighting Zones): while the boat is in it, the
    /// Level Select Light's Strength and Shadow Darkness become the zone's — in full inside the Fade
    /// Radius, blending back to the light's own out to the Outer Radius. Built as a
    /// LevelSelectLightingZone under LIGHTINGZONES.
    /// </summary>
    [Serializable]
    public class DesignerLightingZone
    {
        public string zoneId;

        [Tooltip("Where its centre sits on the map.")]
        public Vector2 positionXZ;

        [Tooltip("Inside this distance from the centre the zone's values hold in full.")]
        [Min(0f)] public float fadeRadius = 3f;

        [Tooltip("The zone's edge. Between the Fade Radius and here the zone's values blend back into " +
                 "the light's own; past it the zone does nothing.")]
        [Min(0f)] public float outerRadius = 5f;

        [Tooltip("The Level Select Light's Strength while the boat is inside the Fade Radius.")]
        [Range(0f, 10f)] public float lightStrength = 2.02f;

        [Tooltip("The Level Select Light's Shadow Darkness while the boat is inside the Fade Radius.")]
        [Range(0f, 1f)] public float shadowDarkness = 0.5f;

        [Tooltip("The zone's effects (Light Strength and Shadow Darkness) as a linked preset — edited in the " +
                 "Preset Editor, every zone using it changes with it. Empty, the zone's own two above.")]
        public LightingZonePreset preset;

        public DesignerLightingZone Clone() => (DesignerLightingZone)MemberwiseClone();
    }

    /// <summary>
    /// A procedural spike standing in the landscape — the same generated rock the Grid Designer
    /// puts in a level (shape from a Spike Studio preset, size by a multiplier), but here it is
    /// part of the land rather than a rock in water: the preset's surface line (its y = 0) sits
    /// on the landscape baseline, and everything the preset puts below it is buried.
    ///
    /// Shaded by the landscape (Level Select Landscape Tuner > Spikes), scenery only — no boat
    /// collider.
    /// </summary>
    [Serializable]
    public class DesignerSpike : IIslandPiece
    {
        public string spikeId;

        [Tooltip("Where it stands on the map.")]
        public Vector2 positionXZ;

        Vector2 IIslandPiece.PositionXZ { get => positionXZ; set => positionXZ = value; }
        [Tooltip("The island whose preset placement point stood this here — empty for a piece placed by hand.")]
        [HideInInspector] public string islandId;
        [HideInInspector] public string islandPointId;
        string IIslandPiece.IslandId      { get => islandId;      set => islandId      = value; }
        string IIslandPiece.IslandPointId { get => islandPointId; set => islandPointId = value; }

        [Tooltip("Shape this rock wears, authored in the Spike Studio. Presets live in " +
                 "Resources/Spikes. Unset falls back to the default shape.")]
        public SpikeShapePreset preset;

        [Tooltip("Size multiplier on the whole preset. 1 = the preset's own size.")]
        [Min(0.01f)] public float scale = 1f;

        [Tooltip("Fades this rock when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
        public bool fogRepel = true;

        [Tooltip("Somewhere the angel can land — on the tip of this rock.")]
        public DesignerPerch perch = new DesignerPerch();

        public DesignerSpike Clone()
        {
            var copy = (DesignerSpike)MemberwiseClone();
            copy.perch = perch?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// A NomKabarTree standing in the landscape — a natural feature, placed like a spike: its base
    /// on the landscape surface under its centre, riding the hills as they are edited, in the
    /// landscape's own material. Starts as a copy of the Default NomKabarTree.
    /// </summary>
    [Serializable]
    public class DesignerNomKabarTree : IIslandPiece
    {
        public string treeId;

        [Tooltip("Where it stands on the map.")]
        public Vector2 positionXZ;

        Vector2 IIslandPiece.PositionXZ { get => positionXZ; set => positionXZ = value; }
        [Tooltip("The island whose preset placement point stood this here — empty for a piece placed by hand.")]
        [HideInInspector] public string islandId;
        [HideInInspector] public string islandPointId;
        string IIslandPiece.IslandId      { get => islandId;      set => islandId      = value; }
        string IIslandPiece.IslandPointId { get => islandPointId; set => islandPointId = value; }

        [Tooltip("How far the whole tree is turned about its stem, in degrees.")]
        public float turn;

        [Tooltip("Scales the whole tree where it stands here. Kept with this placement, not saved " +
                 "into the tree preset.")]
        [Min(0.001f)] public float scale = 1f;

        [Tooltip("The tree's base, stem, hub and arms.")]
        public NomKabarTree tree = new NomKabarTree();

        [Tooltip("The NomKabarTree preset this tree is built from — edit it with Edit in the designer, " +
                 "and this tree changes with it. Empty keeps the tree's own settings.")]
        public NomKabarTreePreset treePreset;

        [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
        public bool fogRepel = true;

        [Tooltip("The angel lands on top of its highest TreeNodeEnd.")]
        public DesignerPerch perch = new DesignerPerch();

        public DesignerNomKabarTree Clone()
        {
            var copy = (DesignerNomKabarTree)MemberwiseClone();
            copy.tree  = tree?.Clone();
            copy.perch = perch?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// A BlobStructure standing in the landscape — a natural rounded slab with holes through it,
    /// placed like a NomKabarTree: on the landscape surface under its centre (raised or sunk by its
    /// Vertical Offset), riding the hills as they are edited, in the landscape's own material.
    /// Starts as a copy of the Default BlobStructure.
    /// </summary>
    [Serializable]
    public class DesignerBlobStructure : IIslandPiece
    {
        public string blobId;

        [Tooltip("Where it stands on the map.")]
        public Vector2 positionXZ;

        Vector2 IIslandPiece.PositionXZ { get => positionXZ; set => positionXZ = value; }
        [Tooltip("The island whose preset placement point stood this here — empty for a piece placed by hand.")]
        [HideInInspector] public string islandId;
        [HideInInspector] public string islandPointId;
        string IIslandPiece.IslandId      { get => islandId;      set => islandId      = value; }
        string IIslandPiece.IslandPointId { get => islandPointId; set => islandPointId = value; }

        [Tooltip("How far the whole structure is turned about its centre, in degrees.")]
        public float turn;

        [Tooltip("Scales the whole structure where it stands here. Kept with this placement, not " +
                 "saved into the blob preset.")]
        [Min(0.001f)] public float scale = 1f;

        [Tooltip("The hill, its thickness and its holes.")]
        public BlobStructure blob = new BlobStructure();

        [Tooltip("The BlobStructure preset this one is built from — edit it with Edit in the designer, " +
                 "and this one changes with it. Empty keeps its own settings.")]
        public BlobStructurePreset blobPreset;

        [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
        public bool fogRepel = true;

        public DesignerBlobStructure Clone()
        {
            var copy = (DesignerBlobStructure)MemberwiseClone();
            copy.blob = blob?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// A Structure Sphere standing on the landscape — a lollipop tower's orb on its own, no stem or
    /// base, sunk into the ground under its centre. Whole, or damaged: broken with the holes its
    /// lollipop settings give it.
    /// </summary>
    [System.Serializable]
    public class DesignerStructureSphere : IIslandPiece
    {
        public string sphereId;

        [Tooltip("Where it stands on the map.")]
        public Vector2 positionXZ;

        Vector2 IIslandPiece.PositionXZ { get => positionXZ; set => positionXZ = value; }
        [Tooltip("The island whose preset placement point stood this here — empty for a piece placed by hand.")]
        [HideInInspector] public string islandId;
        [HideInInspector] public string islandPointId;
        string IIslandPiece.IslandId      { get => islandId;      set => islandId      = value; }
        string IIslandPiece.IslandPointId { get => islandPointId; set => islandPointId = value; }

        [Tooltip("How far the sphere is turned about its centre, in degrees — which way its holes face.")]
        public float turn;

        [Tooltip("How far the sphere is sunk into the landscape, as a share of its height: 0 rests on the " +
                 "ground, 0.5 is half buried, 1 is under it.")]
        [Range(0f, 1f)] public float sink = 0.25f;

        [Tooltip("Scales the whole sphere where it stands here. Kept with this placement, not saved into " +
                 "the lollipop preset.")]
        [Min(0.001f)] public float scale = 1f;

        [Tooltip("Texture Scale Override: on, this sphere's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool textureScaleOverride;

        [Tooltip("The Scale this sphere's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float textureScale = 1f;

        [Tooltip("Breaks the sphere with its holes. Off, it is whole whatever its lollipop settings say.")]
        public bool damage = false;

        [Tooltip("The orb's size, holes, shell thickness and inner lollipop. The stem and base are not built.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("The lollipop tower preset this sphere is built from — edit it with Edit in the designer, " +
                 "and this one changes with it. Empty keeps its own settings.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
        public bool fogRepel = true;

        public DesignerStructureSphere Clone()
        {
            var copy = (DesignerStructureSphere)MemberwiseClone();
            copy.tower = tower?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// One fog zone: a square fog sheet at its own height, and a separately authored box that
    /// says where the boat has to be for the sheet to show. The box is XZ on the map; it is built
    /// as a trigger BoxCollider and the boat is tested against it in X and Z only.
    /// </summary>
    [System.Serializable]
    public class DesignerFogZone
    {
        public string zoneId;

        [Tooltip("Centre of the fog sheet on the map, world X and Z.")]
        public Vector2 centreXZ;

        [Tooltip("The fog sheet's outline: a circle (the default) or a square.")]
        public FogZoneShape shape = FogZoneShape.Circle;

        [Tooltip("Width of the fog sheet, in world units — a circle's diameter, a square's side.")]
        [Min(0.1f)] public float size = 10f;

        [Tooltip("How far a square fog sheet is turned round its centre, in degrees (as a Y rotation). " +
                 "The bounds stay square to the map.")]
        public float rotation;

        [Tooltip("How far this sheet hovers above the landscape surface.")]
        public float height = 2f;

        [Tooltip("How far in from the sheet's edge the fog fades to nothing, in world units. " +
                 "0 = a hard edge.")]
        [Min(0f)] public float edgeFade = 1f;

        [Tooltip("How many squares this sheet is divided into along a side. Only matters once " +
                 "Landscape Influence is above 0 — a flat sheet looks the same at any count.")]
        [Range(1, 64)] public int subdivisions = 6;

        [Tooltip("How much this sheet follows the landscape under it. 0 = flat at its height; " +
                 "1 = its height above the ground at every point, rising and falling with the hills.")]
        [Range(0f, 1f)] public float landscapeInfluence = 1f;

        [Tooltip("How much this sheet follows the generated rivers under it — their rims, channels, " +
                 "pools and water. 0 = the rivers make no difference; 1 = its height above the " +
                 "river geometry wherever a river is under it, dipping into the channels and " +
                 "rising over the rims.")]
        [Range(0f, 1f)] public float riverInfluence;

        [Tooltip("Mesh smoothing passes. Each pass moves every point of the sheet towards the " +
                 "average of its neighbours, rounding off the creases between the squares. 0 = none.")]
        [Range(0, 20)] public int smoothing = 1;

        [Tooltip("How far above the river water this sheet is held wherever water is under it, in " +
                 "world units. 0 = right at the water's surface.")]
        [Min(0f)] public float fogLiftOffWater;

        [Tooltip("How many fog masses are kept alive round the boat while it is in this zone, in " +
                 "place of the Fog Map's Blob Count. 0 = the Fog Map's (zones made before this " +
                 "setting existed).")]
        [Range(0, 80)] public int blobCount;

        [Tooltip("Centre of the zone's bounds on the map, world X and Z. The boat inside these " +
                 "bounds shows the sheet.")]
        public Vector2 boundsCentreXZ;

        [Tooltip("Width (X) and depth (Z) of the zone's bounds, in world units.")]
        public Vector2 boundsSizeXZ = new Vector2(10f, 10f);

        public DesignerFogZone Clone() => (DesignerFogZone)MemberwiseClone();
    }

    public enum WalkwaySide { Left, Right, Both }

    /// <summary>
    /// A river walkway set on a node: an extra rim along the outside of the run, from this node
    /// to the next node of the river that also has one, on the same side. Where an outpost
    /// stands beside it the outpost moves out past it and the walkway runs straight along its
    /// face. A stretch is built from the settings of the node it starts at.
    /// </summary>
    [Serializable]
    public class DesignerWalkway
    {
        public string nodeId;

        [Tooltip("Whether this node carries a walkway. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Fades the stretch starting here when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Which bank it runs along, looking down the path the way it was drawn — or both.")]
        public WalkwaySide side = WalkwaySide.Both;

        [Tooltip("How far it reaches out from the run's outer edge.")]
        [Min(0.01f)] public float width = 0.2f;

        [Tooltip("How far its top stands above the rim — below it when negative, 0 for flush.")]
        public float height = 0f;

        [Tooltip("On the last node of the river with this walkway ticked: carries it on past that " +
                 "node to wherever the run stops at the end of the river.")]
        public bool toEnd;

        /// <summary>Whether it is on and runs along this side (+1 right, -1 left).</summary>
        public bool Covers(int bank) =>
            enabled && (side == WalkwaySide.Both || (bank > 0) == (side == WalkwaySide.Right));

        /// <summary>Whether a stretch starting here is built the same as one starting at <paramref name="other"/>.</summary>
        public bool SameBuild(DesignerWalkway other) =>
            other != null && Mathf.Approximately(width, other.width) &&
            Mathf.Approximately(height, other.height) && occlusion == other.occlusion &&
            occlusionStyle == other.occlusionStyle;
    }

    /// <summary>
    /// A river walkway set on a whole path: built from <see cref="offset"/> along the path (from
    /// its first node) for <see cref="length"/>. A node with the same walkway ticked overrides it
    /// from that node to the next node of the path. Off on every path to begin with — then node
    /// walkways work as they always have, node to next ticked node.
    /// </summary>
    [Serializable]
    public class DesignerPathWalkway
    {
        [Tooltip("Whether this path carries the walkway.")]
        public bool enabled;

        [Tooltip("Fades it when it stands between the camera and the boat. Gives it a collider " +
                 "only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Which bank it runs along, looking down the path the way it was drawn — or both.")]
        public WalkwaySide side = WalkwaySide.Both;

        [Tooltip("How far it reaches out from the run's outer edge.")]
        [Min(0.01f)] public float width = 0.2f;

        [Tooltip("How far its top stands above the rim — below it when negative, 0 for flush.")]
        public float height = 0f;

        [Tooltip("How far along the path, from its first node, the walkway starts.")]
        [Min(0f)] public float offset = 0f;

        [Tooltip("How far along the path the walkway runs from its start.")]
        [Min(0f)] public float length = 0f;

        /// <summary>Its side, width, height and occlusion as a node walkway's, for building.</summary>
        public DesignerWalkway AsWalkway() => new DesignerWalkway
        {
            nodeId = null, enabled = enabled, side = side, width = width, height = height,
            occlusion = occlusion, occlusionStyle = occlusionStyle,
        };
    }

    /// <summary>
    /// A rim wall set on a node: a wall standing up off the run's rim, from this node to the next
    /// node of the river that also has one, on the same side. Fills the whole rim by default;
    /// thinner, it stands in the middle of the rim. A stretch is built from the settings of the
    /// node it starts at.
    /// </summary>
    [Serializable]
    public class DesignerRimWall
    {
        public string nodeId;

        [Tooltip("Whether this node carries a rim wall. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Fades the stretch starting here when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Which rim it stands on, looking down the path the way it was drawn — or both.")]
        public WalkwaySide side = WalkwaySide.Both;

        [Tooltip("How far its top stands above the rim.")]
        [Min(0.01f)] public float height = 2f;

        [Tooltip("How much of the rim's width it takes, in the middle of the rim — 1 is the whole rim.")]
        [Range(0.05f, 1f)] public float thickness = 1f;

        [Tooltip("On the last node of the river with a rim wall ticked: carries it on past that " +
                 "node to wherever the run stops at the end of the river.")]
        public bool toEnd;

        [Tooltip("The Rim Wall Preset this node wears — its thickness, material, occlusion, portholes " +
                 "and carvings. Linked: editing the preset changes every node wearing it. None: the " +
                 "node's own settings.")]
        public RimWallPreset rimWallPreset;

        [Tooltip("The material the stretch starting here is drawn in. None: the river material.")]
        public Material materialOverride;

        [Tooltip("Round holes cut straight across the wall's thickness, placed from this node.")]
        public List<DesignerRimWallPorthole> portholes = new();

        [Tooltip("Carvings from the Wall Carving Library on the wall's faces, placed from this node.")]
        public List<DesignerRimWallCarving> carvings = new();

        /// <summary>Whether it is on and stands on this side (+1 right, -1 left).</summary>
        public bool Covers(int bank) =>
            enabled && (side == WalkwaySide.Both || (bank > 0) == (side == WalkwaySide.Right));

        /// <summary>Whether a stretch starting here is built the same as one starting at <paramref name="other"/>.</summary>
        public bool SameBuild(DesignerRimWall other) =>
            other != null && Mathf.Approximately(height, other.height) &&
            Mathf.Approximately(thickness, other.thickness) && occlusion == other.occlusion &&
            occlusionStyle == other.occlusionStyle && rimWallPreset == other.rimWallPreset &&
            materialOverride == other.materialOverride;
    }

    /// <summary>
    /// A round hole cut straight across a rim wall's thickness, from the river's side to the far
    /// side — the way a wall node's porthole is.
    /// </summary>
    [Serializable]
    public class DesignerRimWallPorthole
    {
        [Tooltip("Whether the porthole is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("The porthole's radius. Kept small enough to fit between the rim and the wall's top.")]
        [Min(0f)] public float radius = 0.3f;

        [Tooltip("How high the porthole's centre is above the rim top. Kept so the hole stays in the wall.")]
        public float height = 0.8f;

        [Tooltip("Moves the porthole along the wall. On a river: from its node, the way the path was " +
                 "drawn when positive. On a pool: round the wall clockwise from its north point.")]
        public float offsetAlong = 0f;

        public DesignerRimWallPorthole Clone() => (DesignerRimWallPorthole)MemberwiseClone();
    }

    /// <summary>Which face of a rim wall a carving is on.</summary>
    public enum RimWallCarvingFace { RiverFace, BackFace }

    /// <summary>
    /// A carving from the Wall Carving Library on one face of a rim wall, drawn by the stone shader
    /// the way a wall node's carving is.
    /// </summary>
    [Serializable]
    public class DesignerRimWallCarving
    {
        [Tooltip("Whether the carving is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Which carving, by its name in the Wall Carving Library.")]
        public string carvingName = "";

        [Tooltip("Which face it is on: the one toward the river, or the one away from it.")]
        public RimWallCarvingFace face = RimWallCarvingFace.RiverFace;

        [Tooltip("How high the carving's middle is above the rim top.")]
        public float height = 0.8f;

        [Tooltip("Moves the carving along the wall. On a river: from its node, the way the path was " +
                 "drawn when positive. On a pool: round the wall clockwise from its north point.")]
        public float offsetAlong = 0f;

        [Tooltip("How wide the carving is. Its height follows from the picture's shape.")]
        [Min(0.0001f)] public float scale = 0.3f;

        [Tooltip("How far the carving is turned about its middle, in degrees: clockwise as seen " +
                 "standing in front of the face, 0 upright.")]
        public float rotation = 0f;

        [Tooltip("How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper.")]
        [Min(0f)] public float strength = 1f;

        public DesignerRimWallCarving Clone() => (DesignerRimWallCarving)MemberwiseClone();
    }

    /// <summary>
    /// A pool's rim wall: a wall standing up off the pool's rim all the way round, open where
    /// each river comes in.
    /// </summary>
    [Serializable]
    public class PoolRimWall
    {
        [Tooltip("Stand a wall on the pool's rim, all the way round, open where each river comes in.")]
        public bool enabled;

        [Tooltip("Fades the pool's rim wall when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("How far its top stands above the rim.")]
        [Min(0.01f)] public float height = 2f;

        [Tooltip("How much of the rim's width it takes, in the middle of the rim — 1 is the whole rim.")]
        [Range(0.05f, 1f)] public float thickness = 1f;

        [Tooltip("The river mouths closed by a doorway — the wall carried across the mouth with a " +
                 "keyhole cut through it — each named by the node that river comes in from.")]
        public List<string> doorways = new();

        [Tooltip("Radius of the round head at the top of each doorway's keyhole.")]
        [Min(0.001f)] public float doorHeadRadius = 0.3f;

        [Tooltip("Height of the doorway's body, up from the rim top: its sides run in from the " +
                 "river's width at the foot to the neck here, then curve up into the head.")]
        [Min(0f)] public float doorBodyHeight = 0.35f;

        [Tooltip("Width across the doorway's neck, where the body meets the head.")]
        [Min(0.001f)] public float doorNeckWidth = 0.25f;

        [Tooltip("Width across the doorway's shoulders, at the top of the body. Wider than the neck, " +
                 "the side runs up from the foot to this width and curves round and in to the neck. " +
                 "0 leaves the body's sides running straight in to the neck.")]
        [Min(0f)] public float doorShoulderWidth = 0f;

        [Tooltip("How round the shoulders are: 0 a flat shoulder meeting the side at a corner, 1 a " +
                 "full smooth sweep from the side in to the neck.")]
        [Range(0f, 1f)] public float doorShoulderRoundness = 1f;

        [Tooltip("Height of the top of the doorway's head above the rim top. Taller than the wall " +
                 "cuts through its top.")]
        [Min(0.001f)] public float doorHeight = 0.9f;

        [Tooltip("The doorways' keyhole and the gate filling it, tuned in the Doorway Tuner. None: the " +
                 "door numbers above (Total Height placing the head, the body following it), and the " +
                 "gate material's own look.")]
        public DoorwayPreset doorwayPreset;

        [Tooltip("The Rim Wall Preset this pool's wall wears — its thickness, material, occlusion, " +
                 "portholes and carvings. Linked: editing the preset changes every wall wearing it. " +
                 "None: the pool's own settings.")]
        public RimWallPreset rimWallPreset;

        [Tooltip("The material the wall is drawn in. None: the pool's own material.")]
        public Material materialOverride;

        [Tooltip("Round holes cut straight across the wall's thickness.")]
        public List<DesignerRimWallPorthole> portholes = new();

        [Tooltip("Carvings from the Wall Carving Library on the wall's faces.")]
        public List<DesignerRimWallCarving> carvings = new();

        /// <summary>Whether the mouth the river comes in by from <paramref name="neighbourId"/> has a doorway.</summary>
        public bool HasDoorway(string neighbourId) =>
            doorways != null && !string.IsNullOrEmpty(neighbourId) && doorways.Contains(neighbourId);
    }

    /// <summary>
    /// A river width override set on a node: the river's channel is this wide there, its rims
    /// keeping their own width either side, so the outer edge moves with it. The width eases from
    /// the nodes either side — their own override, or the river's usual width — to this one.
    /// </summary>
    [Serializable]
    public class DesignerRiverWidth
    {
        public string nodeId;

        [Tooltip("Whether the override is on. Kept when off, so its width comes back.")]
        public bool enabled = true;

        [Tooltip("Width of the channel opening across the top of the run at this node — the " +
                 "river's Inner Width, here only.")]
        [Min(0.001f)] public float innerWidth = 0.42f;
    }

    /// <summary>
    /// A porthole set on a river node: a round hole bored straight across the run under its
    /// channel, square to the river, through both outer walls and any walkways beside them.
    /// </summary>
    [Serializable]
    public class DesignerRiverPorthole
    {
        public string nodeId;

        [Tooltip("Whether the porthole is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("The porthole's radius. Kept small enough to fit under the channel.")]
        [Min(0f)] public float radius = 1f;

        [Tooltip("How high the porthole's centre is above the run's underside. Kept so the hole " +
                 "stays under the channel floor.")]
        public float height = 1f;

        [Tooltip("Moves the porthole along the river from its node — the way the path was drawn " +
                 "when positive, back when negative.")]
        public float offsetAlong = 0f;

        [Tooltip("Porthole Light Rays: a round beam the size of the hole, leading out of it away from " +
                 "the Level Select Light, and turning with it when the light moves. How it looks is its " +
                 "Light Rays Preset.")]
        public bool lightRays;

        [Tooltip("How this porthole's light rays look — length, brightness, gradient ramp, opacity. " +
                 "Shared: every porthole wearing it changes with it. None = no rays drawn.")]
        public PortholeLightRayPreset lightRaysPreset;
    }

    /// <summary>
    /// A carving set on a river node: a bespoke normal map from the Wall Carving Library on one of
    /// the run's outer walls, as a wall node's Carving is on a wall's face.
    /// </summary>
    [Serializable]
    public class DesignerRiverCarving
    {
        public string nodeId;

        [Tooltip("Whether the carving is on. Kept when off, so its settings come back.")]
        public bool enabled = true;

        [Tooltip("Which carving, by its name in the Wall Carving Library.")]
        public string carvingName = "";

        [Tooltip("Which outer wall the carving is on: Left or Right looking down the river the way " +
                 "the path was drawn.")]
        public WallCarvingSide side;

        [Tooltip("How high the carving's middle is above the run's underside.")]
        public float height = 0.15f;

        [Tooltip("Moves the carving along the river from its node — the way the path was drawn " +
                 "when positive, back when negative.")]
        public float offsetAlong;

        [Tooltip("How wide the carving is. Its height follows from the picture's shape.")]
        [Min(0.0001f)] public float scale = 0.15f;

        [Tooltip("How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper.")]
        [Min(0f)] public float strength = 1f;

        [Tooltip("How far the carving is turned about its middle, in degrees: clockwise as seen standing in front of the face, 0 upright.")]
        public float rotation;
    }

    /// <summary>
    /// A bridge set on a node: a flat deck straight across the river at a height above the rim,
    /// with a matching flat ramp at each end running out from the channel's edge, away from the
    /// river and down to the rim's height — over the rim and any walkways beside it.
    /// </summary>
    [Serializable]
    public class DesignerBridge
    {
        public string nodeId;

        [Tooltip("How far the deck's top stands above the rim.")]
        [Min(0.01f)] public float deckHeight = 0.15f;

        [Tooltip("How wide the deck and its ramps are, along the river.")]
        [Min(0.01f)] public float deckWidth = 0.12f;

        [Tooltip("How thick the deck is, from its top down to its underside over the water.")]
        [Min(0.005f)] public float deckThickness = 0.02f;

        [Tooltip("How far each ramp reaches out from the channel's edge, away from the river, " +
                 "to where it meets the rim's height.")]
        [Min(0.01f)] public float rampLength = 0.4f;

        [Tooltip("Moves the bridge along the river from its node — the way the path was drawn " +
                 "when positive, back when negative.")]
        public float offsetAlong = 0f;

        [Tooltip("Fades the deck and ramps when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("The preset this bridge's deck and ramp sizes come from — they change with it. " +
                 "None: the sizes are this bridge's own.")]
        public BridgePreset bridgePreset;
    }

    /// <summary>
    /// An archway set on a node: a pillar on the rim either side of the river, joined over the
    /// water by a round arch, the boat passing under it. Can stand on a river's first or last node
    /// as well as the nodes a rim node can — so it belongs to one river (<see cref="pathId"/>),
    /// since an end node can be shared by several.
    /// </summary>
    [Serializable]
    public class DesignerArchway
    {
        public string nodeId;

        [Tooltip("The river it stands across.")]
        public string pathId;

        [Tooltip("Fades the archway when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("How high the top of the opening is above the rim.")]
        [Min(0.01f)] public float archHeight = 0.3f;

        [Tooltip("How deep the archway is, along the river.")]
        [Min(0.005f)] public float thickness = 0.06f;

        [Tooltip("How far each pillar reaches out from the channel's edge, over the rim.")]
        [Min(0.005f)] public float pillarWidth = 0.06f;

        [Tooltip("How much stone stands above the top of the opening.")]
        [Min(0.005f)] public float archDepth = 0.05f;

        [Tooltip("Moves the archway along the river from its node — the way the path was drawn " +
                 "when positive, back when negative.")]
        public float offsetAlong = 0f;

        [Tooltip("Rounds off the archway's two top outer corners.")]
        public bool curvedCorners = false;

        [Tooltip("How far round each curved corner reaches — kept within the stone beside and " +
                 "above the opening.")]
        [Min(0f)] public float cornerRadius = 0.04f;

        [Tooltip("The preset this archway's shape comes from — it changes with it. " +
                 "None: the shape is this archway's own.")]
        public ArchwayPreset archwayPreset;

        [Tooltip("Fills the opening with a gate — the soul fish pools' white grid — until a gate puzzle " +
                 "opens it.")]
        public bool gate;

        [Tooltip("How far below the water surface the gate's foot goes, so nothing swims under it.")]
        [Min(0f)] public float gateDrop = 0.1f;

        [Tooltip("The doorway preset whose Gate settings the gate wears. None: the gate material's own look.")]
        public DoorwayPreset gatePreset;

        [Tooltip("The gate stops the boat until it is opened.")]
        public bool gateBlocksBoat = true;

        [Tooltip("The gate stops the soul juice and its fish on any soul path through the archway until " +
                 "it is opened.")]
        public bool gateBlocksSouls = true;

        /// <summary>
        /// The gate's name among every gate — what a gate puzzle's Opens Gate names and what is saved
        /// once it is opened. A pool's gate goes by the pool's node.
        /// </summary>
        public string GateId => ArchwayGateId(nodeId, pathId);

        public static string ArchwayGateId(string nodeId, string pathId) => $"archway:{nodeId}@{pathId}";
    }

    public enum RimNodeSide { Left, Right, Both }

    /// <summary>
    /// How a rim node's river-side end is finished: the round cap it has always had, or cut
    /// square with one flat face leaning out into the river the way the channel wall does —
    /// the far end then square too, and the top a flat rectangle.
    /// </summary>
    public enum RimNodeShape { Rounded, Slanted }

    /// <summary>
    /// A rim node: a round platform standing on a river's rim at one of its nodes — a cylinder
    /// centred on the middle of the rim, bulging out past the outer edge and into the channel,
    /// its top a little above the rim and its wall running down to the drop. One side of the
    /// river or both, the same size either side.
    ///
    /// A width pushes its circle apart into two across the rim, joined by straight sides, and an
    /// optional plinth is a smaller platform on top of that, on the river-side circle — the spot
    /// whatever stands on it stands on.
    /// </summary>
    [Serializable]
    public class DesignerRimNode
    {
        public string nodeId;

        [Tooltip("Fades the platform and what stands on it when it stands between the camera and the boat — even on the river " +
                 "the boat is sailing. Gives it a collider only the camera's ray finds.")]
        public bool occlusion;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("Which bank it stands on, looking down the path the way it was drawn — or both.")]
        public RimNodeSide side = RimNodeSide.Right;

        [Tooltip("Radius of the platform. Held between just over half the rim width, so it " +
                 "reaches past both of the rim's edges, and just short of the river's centreline.")]
        public float radius = 0.1f;

        [Tooltip("How far its top stands above the rim.")]
        public float height = 0.01f;

        [Tooltip("Rounded: round ends, as it always was. Slanted: square ends, the river-side one " +
                 "a flat face leaning out into the river at the channel wall's lean above the " +
                 "water, and no plinth.")]
        public RimNodeShape shape = RimNodeShape.Rounded;

        [Tooltip("How far apart the platform's two circles stand, across the rim — one pushed " +
                 "out past the run's outer edge, one in towards the river. Zero is one plain " +
                 "circle, as it always was.")]
        [Min(0f)] public float width = 0f;

        [Tooltip("An extra round plinth standing on the platform's top, centred on the " +
                 "river-side circle. Zero for none.")]
        [Min(0f)] public float plinthRadius = 0f;

        [Tooltip("How far the plinth's top stands above the platform's top.")]
        [Min(0f)] public float plinthHeight = 0.01f;

        [Tooltip("What stands on top of it, on the river-side circle — on each side when it is " +
                 "on both.")]
        public RimNodeTopper topper = RimNodeTopper.None;

        [Tooltip("The lollipop tower standing on it, when Topper is Lollipop Tower.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("The tower preset this tower is built from — edit it with Edit in the designer, " +
                 "and this tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("The turret standing on it, when Topper is Turret Tower.")]
        public TurretTower turret = new TurretTower();

        [Tooltip("The turret preset this turret is built from — edit it with Edit in the designer, " +
                 "and this turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Kept with this placement, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("How tall the vert display point stands, from the node floor to the top marker " +
                 "on its prefab, when Topper is Vert Display Point.")]
        [Min(0.001f)] public float displayHeight = 0.15f;

        [Tooltip("A screen set into the river-side wall — its own switch, so a tower can stand " +
                 "on top as well.")]
        public bool screen;

        [Tooltip("Width of the screen set into the river-side wall, when Screen is ticked.")]
        [Min(0f)] public float screenSize = 0.06f;

        [Tooltip("Height of the screen, held to what fits between the waterline and the top. " +
                 "Below zero reads as the width — screens made before they had a height were square.")]
        public float screenHeight = -1f;

        [Tooltip("How far the screen is set in from the wall's face — below zero, how far it stands out " +
                 "of it. Read only once Screen Depth Set is on.")]
        public float screenDepth = -1f;

        [Tooltip("Whether Screen Depth has been given. Off: the screen is set in a quarter of its size, " +
                 "as screens were before they had a depth.")]
        public bool screenDepthSet;

        [Tooltip("How long the screen's picture takes to fade in once the key is pressed.")]
        [Min(0f)] public float screenFadeTime = 0.5f;

        [Tooltip("Whether the screen has a camera the view cuts to while its picture is up.")]
        public bool screenCamera;

        [Tooltip("What the screen shows when the key is pressed — its poster, or the gate puzzle.")]
        public ScreenShows screenShows = ScreenShows.Poster;

        [Tooltip("How the gate puzzle looks, plays and sounds, when Shows is Gate Puzzle. None: the defaults.")]
        public GatePuzzlePreset gatePuzzlePreset;

        [Tooltip("The pool node whose soul fish gate the gate puzzle opens. Empty: the nearest gate.")]
        public string opensGate = "";

        [Tooltip("What the screen does when the boat comes near it, when Screen is ticked.")]
        public DesignerInteract interact = new DesignerInteract();

        [Tooltip("What stands on the Left platform when Side is Both. The Topper, Tower and " +
                 "Display Height fields above are then the Right platform's.")]
        public RimNodeTopping bothLeft = new RimNodeTopping();

        [Tooltip("The rim node preset these settings were last loaded from or saved to. Its posters and " +
                 "gates stay with this node.")]
        public RimNodePreset preset;

        /// <summary>A deep copy — nothing is shared with this one.</summary>
        public DesignerRimNode Clone()
        {
            var copy = (DesignerRimNode)MemberwiseClone();
            copy.tower    = tower?.Clone();
            copy.turret   = turret?.Clone();
            copy.interact = interact?.Clone();
            copy.bothLeft = bothLeft?.Clone();
            return copy;
        }

        /// <summary>Takes every setting of <paramref name="source"/>, as a copy.</summary>
        public void CopyFrom(DesignerRimNode source)
        {
            if (source == null) return;
            var copy = source.Clone();
            foreach (var field in typeof(DesignerRimNode).GetFields(
                         System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                field.SetValue(this, field.GetValue(copy));
        }

        /// <summary>
        /// What stands on one platform — +1 the right, -1 the left, looking down the path the
        /// way it was drawn. A copy: hand it back through <see cref="SetToppingOn"/>.
        /// </summary>
        public RimNodeTopping ToppingOn(int side)
        {
            if (side < 0 && this.side == RimNodeSide.Both)
                return (bothLeft ?? new RimNodeTopping()).Clone();

            return new RimNodeTopping
            {
                topper        = topper,
                tower         = tower?.Clone(),
                towerPreset   = towerPreset,
                turret        = turret?.Clone(),
                turretPreset  = turretPreset,
                towerScale    = towerScale,
                towerTextureScaleOverride = towerTextureScaleOverride,
                towerTextureScale         = towerTextureScale,
                towerPowerWarpEffect      = towerPowerWarpEffect,
                towerPowerWarpPreset      = towerPowerWarpPreset,
                displayHeight = displayHeight,
                screen        = screen,
                screenSize    = screenSize,
                screenHeight  = screenHeight,
                screenDepth   = screenDepth,
                screenDepthSet = screenDepthSet,
                screenFadeTime = screenFadeTime,
                screenCamera  = screenCamera,
                screenShows   = screenShows,
                gatePuzzlePreset = gatePuzzlePreset,
                opensGate     = opensGate,
                interact      = interact?.Clone(),
            };
        }

        public void SetToppingOn(int side, RimNodeTopping topping)
        {
            if (side < 0 && this.side == RimNodeSide.Both)
            {
                bothLeft = topping.Clone();
                return;
            }

            topper        = topping.topper;
            tower         = topping.tower?.Clone();
            towerPreset   = topping.towerPreset;
            turret        = topping.turret?.Clone();
            turretPreset  = topping.turretPreset;
            towerScale    = topping.towerScale;
            towerTextureScaleOverride = topping.towerTextureScaleOverride;
            towerTextureScale         = topping.towerTextureScale;
            towerPowerWarpEffect      = topping.towerPowerWarpEffect;
            towerPowerWarpPreset      = topping.towerPowerWarpPreset;
            displayHeight = topping.displayHeight;
            screen        = topping.screen;
            screenSize    = topping.screenSize;
            screenHeight  = topping.screenHeight;
            screenDepth   = topping.screenDepth;
            screenDepthSet = topping.screenDepthSet;
            screenFadeTime = topping.screenFadeTime;
            screenCamera  = topping.screenCamera;
            screenShows   = topping.screenShows;
            gatePuzzlePreset = topping.gatePuzzlePreset;
            opensGate     = topping.opensGate;
            interact      = topping.interact?.Clone();
        }
    }

    /// <summary>
    /// What can stand on top of a rim node. Screen and VertDisplayPoint are retired from here: the
    /// screen is its own switch now (<see cref="RimNodeTopping.screen"/>), so a tower can stand on
    /// top of a platform with a screen in its wall. A saved one of either reads as the switch on
    /// and nothing on top. They stay so old data still loads.
    /// </summary>
    public enum RimNodeTopper { None, LollipopTower, VertDisplayPoint, TurretTower, Screen }

    /// <summary>
    /// Which tower stands where a tower can: a lollipop, or a turret that turns. SoulJuiceTank and
    /// SoulFishBowl are for pool islands only, and NomKabarTree for the islands of natural pools —
    /// the other places offer just the first two.
    /// </summary>
    public enum TowerKind { Lollipop, Turret, SoulJuiceTank, NomKabarTree, SoulFishBowl }

    /// <summary>Which face of a wall a carving is on, looking along the wall from its first node.</summary>
    public enum WallCarvingSide { Left, Right }

    /// <summary>
    /// What a rim node screen shows when the key is pressed: its poster, or the gate puzzle that
    /// opens a Soul Fish Area pool's gate.
    /// </summary>
    public enum ScreenShows { Poster, GatePuzzle }

    /// <summary>What stands on one rim node platform, and its sizes.</summary>
    [Serializable]
    public class RimNodeTopping
    {
        [Tooltip("What stands on the platform, on the plinth when it has one.")]
        public RimNodeTopper topper = RimNodeTopper.None;

        [Tooltip("The lollipop tower standing on it, when Topper is Lollipop Tower.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("The tower preset this tower is built from — edit it with Edit in the designer, " +
                 "and this tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("The turret standing on it, when Topper is Turret Tower.")]
        public TurretTower turret = new TurretTower();

        [Tooltip("The turret preset this turret is built from — edit it with Edit in the designer, " +
                 "and this turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Kept with this placement, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("How tall the vert display point stands, from the node floor to the top marker " +
                 "on its prefab, when Topper is Vert Display Point.")]
        [Min(0.001f)] public float displayHeight = 0.15f;

        [Tooltip("A screen set into the river-side wall — its own switch, so a tower can stand " +
                 "on top as well.")]
        public bool screen;

        [Tooltip("Width of the screen set into the river-side wall, when Screen is ticked.")]
        [Min(0f)] public float screenSize = 0.06f;

        [Tooltip("Height of the screen, held to what fits between the waterline and the top. " +
                 "Below zero reads as the width — screens made before they had a height were square.")]
        public float screenHeight = -1f;

        [Tooltip("How far the screen is set in from the wall's face — below zero, how far it stands out " +
                 "of it. Read only once Screen Depth Set is on.")]
        public float screenDepth = -1f;

        [Tooltip("Whether Screen Depth has been given. Off: the screen is set in a quarter of its size, " +
                 "as screens were before they had a depth.")]
        public bool screenDepthSet;

        [Tooltip("How long the screen's picture takes to fade in once the key is pressed.")]
        [Min(0f)] public float screenFadeTime = 0.5f;

        [Tooltip("Whether the screen has a camera the view cuts to while its picture is up.")]
        public bool screenCamera;

        [Tooltip("What the screen shows when the key is pressed — its poster, or the gate puzzle " +
                 "that opens a Soul Fish Area pool's gate.")]
        public ScreenShows screenShows = ScreenShows.Poster;

        [Tooltip("How the gate puzzle looks, plays and sounds, when Shows is Gate Puzzle. None: the defaults.")]
        public GatePuzzlePreset gatePuzzlePreset;

        [Tooltip("The pool node whose soul fish gate the gate puzzle opens. Empty: the nearest gate.")]
        public string opensGate = "";

        [Tooltip("What it does when the boat comes near it.")]
        public DesignerInteract interact = new DesignerInteract();

        [Tooltip("Whether the angel lands on top of the tower standing here.")]
        public DesignerPerch perch = new DesignerPerch();

        /// <summary>The screen's height — its width, for a screen saved before it had one.</summary>
        public float ScreenHeight => screenHeight < 0f ? screenSize : screenHeight;

        /// <summary>Whether its Screen Depth was given — one saved with a depth of zero or more
        /// before there was a flag for it counts.</summary>
        public bool HasScreenDepth => screenDepthSet || screenDepth >= 0f;

        /// <summary>How far the screen is set in, below zero standing out — a quarter of its size, for
        /// one never given a depth.</summary>
        public float ScreenDepth => HasScreenDepth ? screenDepth : Mathf.Min(screenSize, ScreenHeight) * 0.25f;

        /// <summary>
        /// Whether a screen is set into the wall — ticked, or saved back when Screen (or the
        /// vert display point before it) was picked in the On Top list.
        /// </summary>
        public bool HasScreen => screen || topper == RimNodeTopper.Screen ||
                                 topper == RimNodeTopper.VertDisplayPoint;

        /// <summary>What stands on top — nothing for an old Screen pick, which is the wall's.</summary>
        public RimNodeTopper OnTop => topper == RimNodeTopper.Screen ||
                                      topper == RimNodeTopper.VertDisplayPoint
                                    ? RimNodeTopper.None : topper;

        public RimNodeTopping Clone()
        {
            var copy = (RimNodeTopping)MemberwiseClone();
            copy.tower    = tower?.Clone();
            copy.turret   = turret?.Clone();
            copy.interact = interact?.Clone();
            copy.perch    = perch?.Clone();
            return copy;
        }
    }

    /// <summary>One node of a pipe: where it is on the map, and optionally its own height.</summary>
    [Serializable]
    public class PipeNode
    {
        public Vector2 positionXZ;

        [Tooltip("Tick to stand a support at this node: a stem down to the ground and a ring round " +
                 "the pipe, the same as a support placed along the pipe.")]
        public bool support;

        [Tooltip("Tick to give this node its own height. Left off, it takes the pipe's height.")]
        public bool overrideHeight;

        [Tooltip("How far the pipe's centre line stands above the ground under this node, when " +
                 "Override Height is on. Below 0 sinks it.")]
        public float height = 0.5f;

        [Tooltip("Tick to give this node its own Height Above Water. Left off, it takes the pipe's. " +
                 "Only counts while the pipe's Use Height Above Water is ticked and this node is over the water.")]
        public bool overrideHeightAboveWater;

        [Tooltip("How far the pipe's centre line stands above the flat water surface at this node, when " +
                 "Override Height Above Water is on.")]
        public float heightAboveWater = 0.5f;

        [Tooltip("The lollipop Pipe Connector socket this end node is linked into (its PipeSockets key), " +
                 "or empty. Linked, the node sits at the socket's mouth and the pipe runs straight out of it. " +
                 "Only the first and last nodes link.")]
        public string socketKey;

        [Tooltip("Tick to give this node its own pipe thickness. Left off, it takes the pipe's. " +
                 "The pipe eases from one node's thickness to the next.")]
        public bool overrideThickness;

        [Tooltip("The pipe's thickness across the outside at this node, when Override Thickness is on.")]
        [Min(0.01f)] public float thickness = 0.2f;

        [Tooltip("Tick to make this node a hub: a sleeve round the pipe with a ring standing out of " +
                 "it at a right angle, which a soul juice tank's intake can be linked into.")]
        public bool hub;

        [Tooltip("Which hub this is for good, whatever its place in the list — what a soul juice " +
                 "tank links to. Given when Hub is first ticked.")]
        public string hubId;

        [Tooltip("Tick to put a lead-in either side of the hub, so the pipe runs straight through it.")]
        public bool hubLeadIns;

        [Tooltip("How far each lead-in is from the hub, along the pipe.")]
        [Min(0f)] public float hubLeadInDistance = 0.3f;

        [Tooltip("Radius of the sleeve round the pipe, out to its outside.")]
        [Min(0.001f)] public float hubSleeveRadius = 0.13f;

        [Tooltip("Thickness of the sleeve — how long it is along the pipe.")]
        [Min(0.001f)] public float hubSleeveThickness = 0.14f;

        [Tooltip("Radius of the ring standing out of the sleeve, the intake goes into.")]
        [Min(0.001f)] public float hubRingRadius = 0.06f;

        [Tooltip("Thickness of the ring — how far it stands out past the sleeve.")]
        [Min(0f)] public float hubRingThickness = 0.05f;

        [Tooltip("Tick to put the ring on the other side of the pipe.")]
        public bool hubFlip;
    }

    /// <summary>A support on a pipe: which leg it is on (node i to node i + 1), and how far along it.</summary>
    [Serializable]
    public class PipeSupport
    {
        public int leg;
        [Range(0f, 1f)] public float along = 0.5f;
    }

    /// <summary>
    /// A pipe standing over the map on support stems — drawn node by node in Pipe mode, with
    /// supports placed along it. Rounded at every bend; hollow, open at both ends. Only for
    /// looks: nothing travels along it, and it has no collider.
    /// </summary>
    [Serializable]
    public class DesignerPipe
    {
        public string pipeId;
        public List<PipeNode>    nodes    = new();
        public List<PipeSupport> supports = new();

        [Tooltip("The pipe preset this pipe's settings come from — linked, so editing it changes every " +
                 "pipe using it. None = the settings are this pipe's own.")]
        public PipePreset pipePreset;

        [Tooltip("How far the pipe's centre line stands above the ground under each node that " +
                 "doesn't override it. Below 0 sinks it.")]
        public float height = 0.5f;

        [Tooltip("Ticked, Height counts up from the ground under each node, so the pipe rises and falls " +
                 "with the landscape. Unticked, Height counts up from the flat water surface everywhere, " +
                 "so the pipe runs level and can go straight through hills and mountains.")]
        public bool followLandscape = true;

        [Tooltip("Tick so the nodes over the water (ground under them below the water surface) stand " +
                 "Height Above Water above the flat water surface, not Height above the ground. Nodes " +
                 "over land keep Height. Only counts while Follow Landscape is ticked.")]
        public bool useHeightAboveWater;

        [Tooltip("How far the pipe's centre line stands above the flat water surface at each node over " +
                 "the water, when Use Height Above Water is ticked.")]
        public float heightAboveWater = 0.5f;

        [Tooltip("The pipe's thickness, across the outside. The bends are rounded to match it.")]
        [Min(0.01f)] public float pipeThickness = 0.2f;

        [Tooltip("Thickness of the pipe's wall — the hollow is what is left inside it.")]
        [Min(0f)] public float wallThickness = 0.03f;

        [Tooltip("Thickness of each support stem. Each ring is as long as this.")]
        [Min(0.005f)] public float supportThickness = 0.06f;

        [Tooltip("How far each ring stands out beyond the pipe.")]
        [Min(0f)] public float ringOverhang = 0.02f;

        [Tooltip("Fades it when it stands between the camera and the boat. Its colliders are " +
                 "kept either way — unticked, the camera just looks past it.")]
        public bool occlusion = true;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("A Soul Juice Pipe: its stone takes the Soul Juice Pipes Designation in the NomKabar " +
                 "Structure Material Tuner instead of the Pipes one.")]
        public bool soulJuicePipe;

        [Tooltip("Ticked, this pipe's stone takes Texture Scale in place of its Designation's Scale (Pipes, " +
                 "or Soul Juice Pipes) in the NomKabar Structure Material Tuner. Live — no rebuild. Kept " +
                 "with this pipe, not saved into the preset.")]
        public bool textureScaleOverride;

        [Tooltip("The stone Scale this pipe takes while its Texture Scale Override is ticked.")]
        [Min(0.01f)] public float textureScale = 1f;

        /// <summary>The Designation this pipe's stone is built as.</summary>
        public StoneDesignation Designation =>
            soulJuicePipe ? StoneDesignation.SoulJuicePipes : StoneDesignation.Pipes;

        public float HeightAt(int node) =>
            nodes[node].overrideHeight ? nodes[node].height : height;

        public float HeightAboveWaterAt(int node) =>
            nodes[node].overrideHeightAboveWater ? nodes[node].heightAboveWater : heightAboveWater;

        public float ThicknessAt(int node) =>
            nodes[node].overrideThickness ? nodes[node].thickness : pipeThickness;

        /// <summary>True when any node has its own thickness, so the pipe isn't one thickness all along.</summary>
        public bool HasThicknessOverride => nodes.Exists(n => n != null && n.overrideThickness);
    }

    /// <summary>
    /// One node of a wall: where it is on the map, its own height if it has one, how the wall
    /// runs on to the next node, and whether a lollipop tower stands on top of it.
    /// </summary>
    [Serializable]
    public class WallNode
    {
        // Which node this is for good, whatever its place in the list — what the Seam Clean Up
        // Tool's spots remember it by. Given out by DesignerWall.SyncSpotNodes.
        [HideInInspector] public string nodeId;

        public Vector2 positionXZ;

        [Tooltip("Tick to give this node its own height. Left off, it takes the wall's height.")]
        public bool overrideHeight;

        [Tooltip("How far the wall's top stands above the water here, when Override Height is on.")]
        [Min(0f)] public float height = 0.3f;

        [Tooltip("The wall from this node to the next one bends through its neighbours. Off, it " +
                 "runs straight.")]
        public bool curvedToNext = true;

        [Tooltip("Leave out the wall from this node to the next one.")]
        public bool gapToNext;

        [Tooltip("Make this node a round column: a cylinder from the wall's base up past its " +
                 "top. Anything standing on the node stands on the column's top.")]
        public bool hasColumn;

        [Tooltip("The column's radius.")]
        [Min(0.001f)] public float columnRadius = 0.08f;

        [Tooltip("How far the column's top stands above the wall's top at this node — above the " +
                 "lip's top, when the wall has a lip.")]
        [Min(0f)] public float columnHeight = 0.05f;

        [Tooltip("Stand a lollipop tower on top of the wall at this node.")]
        public bool hasTower;

        [Tooltip("The tower standing on this node — stem and orb sizes.")]
        public LollipopTower tower = new LollipopTower();

        [Tooltip("The tower preset this tower is built from — edit it with Edit in the designer, " +
                 "and this tower changes with it.")]
        public LollipopTowerPreset towerPreset;

        [Tooltip("Which tower stands on this node: a lollipop, or a turret.")]
        public TowerKind towerKind = TowerKind.Lollipop;

        [Tooltip("The turret standing on this node, when Kind is Turret.")]
        public TurretTower turret = new TurretTower();

        [Tooltip("The turret preset this turret is built from — edit it with Edit in the designer, " +
                 "and this turret changes with it.")]
        public TurretTowerPreset turretPreset;

        [Tooltip("Scales the whole tower where it stands here. Kept with this placement, not " +
                 "saved into the tower preset.")]
        [Min(0.001f)] public float towerScale = 1f;

        [Tooltip("Texture Scale Override: on, this tower's stone takes the Scale beside it in place of its " +
                 "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seam " +
                 "extent. Live. Kept with this placement, not saved into the preset.")]
        public bool towerTextureScaleOverride;

        [Tooltip("The Scale this tower's stone takes while Texture Scale Override is on.")]
        [Min(0.01f)] public float towerTextureScale = 1f;

        [Tooltip("Power Warp Effect: ticked, the screen pinches or bulges round this tower's orb — the tower " +
                 "itself, the boat and the angel left unbent. How it bends is its Power Warp Preset, under the " +
                 "tick. Kept with this placement, not saved into the preset.")]
        public bool towerPowerWarpEffect;

        [Tooltip("How this tower's Power Warp bends the screen — pinch or bulge, radius, feather, " +
                 "strength, brightness, fade time. Shared: every tower wearing it changes with it. None = no " +
                 "warp. Kept with this placement, not saved into the preset.")]
        public PowerWarpPreset towerPowerWarpPreset;

        [Tooltip("Whether the angel lands on top of the tower on this node.")]
        public DesignerPerch towerPerch = new DesignerPerch();

        [Tooltip("Cut an archway through the wall here, centred on this node.")]
        public bool hasArchway;

        [Tooltip("How wide the archway is, measured along the wall.")]
        [Min(0f)] public float archWidth = 0.1f;

        [Tooltip("How high the top of the archway's round is, above the baseline (Canvas World Y). " +
                 "The opening runs down to the wall's base; the Drop never moves it.")]
        public float archHeight = 0.2f;

        [Tooltip("Bore a round hole straight across the wall here, centred on this node.")]
        public bool hasPorthole;

        [Tooltip("The porthole's radius.")]
        [Min(0f)] public float portholeRadius = 0.08f;

        [Tooltip("How high the porthole's centre is, above the baseline (Canvas World Y); the Drop " +
                 "never moves it.")]
        public float portholeHeight = 0.2f;

        [Tooltip("Porthole Light Rays: a round beam the size of the hole, leading out of it away from " +
                 "the Level Select Light, and turning with it when the light moves. How it looks is its " +
                 "Light Rays Preset.")]
        public bool portholeLightRays;

        [Tooltip("How this porthole's light rays look — length, brightness, gradient ramp, opacity. " +
                 "Shared: every porthole wearing it changes with it. None = no rays drawn.")]
        public PortholeLightRayPreset portholeLightRaysPreset;

        [Tooltip("Draw a bespoke carving from the Wall Carving Library on one face of the wall here. " +
                 "Inside its shape it takes the place of the tiled grid normal map.")]
        public bool hasCarving;

        [Tooltip("Which carving, by its name in the Wall Carving Library.")]
        public string carvingName = "";

        [Tooltip("Which face of the wall the carving is on: Left or Right looking along the wall " +
                 "from its first node.")]
        public WallCarvingSide carvingSide;

        [Tooltip("How high the carving's middle is, measured like the porthole's height.")]
        public float carvingHeight = 0.15f;

        [Tooltip("How far along the wall the carving's middle sits from this node — either way.")]
        public float carvingOffsetAlong;

        [Tooltip("How wide the carving is. Its height follows from the picture's shape.")]
        [Min(0.0001f)] public float carvingScale = 0.15f;

        [Tooltip("How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper.")]
        [Min(0f)] public float carvingStrength = 1f;

        [Tooltip("How far the carving is turned about its middle, in degrees: clockwise as seen standing in front of the face, 0 upright.")]
        public float carvingRotation;

        [Tooltip("Set a giant NomKabar face (FaceNomKabarMesh1) on one face of the wall here, its flat " +
                 "back against the wall.")]
        public bool hasFace;

        [Tooltip("Which face of the wall the face is on: Left or Right looking along the wall from its " +
                 "first node.")]
        public WallCarvingSide faceSide;

        [Tooltip("How high the face's middle is, measured like the porthole's height.")]
        public float faceHeight = 15f;

        [Tooltip("How far along the wall the face's middle sits from this node — either way.")]
        public float faceOffsetAlong;

        [Tooltip("How big the face is: 1 = its size in Blender (about 9 wide, 11 tall, 4 deep).")]
        [Min(0.001f)] public float faceScale = 1f;

        [Tooltip("Ticked, this face's stone takes Face Texture Scale in place of the Walls Designation's " +
                 "Scale in the NomKabar Structure Material Tuner. Live — no rebuild.")]
        public bool faceTextureScaleOverride;

        [Tooltip("The stone Scale this face takes while its Texture Scale Override is ticked.")]
        [Min(0.01f)] public float faceTextureScale = 1f;

        [Tooltip("Breaks a hole down into the wall from its top here, through the lip too. Not on a " +
                 "node with a column, a tower or a porthole.")]
        public bool destruction;

        [Tooltip("How far along the wall the hole's middle sits from this node — either way.")]
        public float holeOffset;

        [Tooltip("How wide the hole is across its top, measured along the wall, before the edge's " +
                 "rounded shapes.")]
        [Min(0f)] public float holeWidth = 0.15f;

        [Tooltip("How far the hole reaches down from the wall's very top — the lip's top, when the " +
                 "wall has a lip — before the edge's rounded shapes.")]
        [Min(0f)] public float holeHeight = 0.12f;

        [Tooltip("How many spikes of wall run evenly along the hole's whole edge, curved corners " +
                 "included, each pointing out from the edge into the hole. 0 = a plain round hole.")]
        [Range(0, 16)] public int holeEdgeComplexity = 5;

        [Tooltip("How far the spikes reach into the hole: at 1 each is as long as it is wide.")]
        [Range(0f, 1f)] public float holeEdgeDepth = 0.35f;

        [Tooltip("How much the spikes differ from each other in length, width, spacing and where " +
                 "their tips sit. 0 = all alike.")]
        [Range(0f, 1f)] public float holeEdgeUnevenness = 0.6f;

        [Tooltip("How smooth the spikes are: 0 = sharp points with sharp dips between, 1 = smooth waves.")]
        [Range(0f, 1f)] public float holeEdgeRoundness = 0.5f;

        [Tooltip("How far each top corner of the hole curves away: out along the wall's top by up to " +
                 "Hole Width, down the hole's side by up to Hole Height. 0 = sharp corners.")]
        [Range(0f, 1f)] public float holeCornerCurve;

        [Tooltip("A grid of square bars inside the wall, left showing where the hole broke it: each " +
                 "bar comes out of the hole's edge and reaches into the hole.")]
        public bool holeGrid;

        [Tooltip("How far apart the grid's bars are, along the wall and up it.")]
        [Min(0.001f)] public float holeGridSpacing = 0.03f;

        [Tooltip("How thick each of the grid's square bars is.")]
        [Min(0.0005f)] public float holeGridThickness = 0.005f;

        [Tooltip("How far the grid's bars reach out of the hole's edge into the hole. Big enough, " +
                 "they meet across it and the grid fills the hole.")]
        [Min(0f)] public float holeGridReach = 0.04f;

        [Tooltip("How much the bars' reach differs from bar to bar. 0 = all reach the same.")]
        [Range(0f, 1f)] public float holeGridReachUnevenness = 0.5f;

        // ── Entrance: a way into a level at this node, as an arena door is (Level Select only) ──

        [Tooltip("Make this node a way into a level: press E near it and the level loads. With an " +
                 "archway here, the door stands in it.")]
        public bool hasEntrance;

        [Tooltip("The level this entrance leads into.")]
        public GridData entranceGridData;

        [Tooltip("Which of the level's entrances (GridData.entrances) the boat comes in by.")]
        public int entranceIndex;

        [Tooltip("The Level Designer level this entrance leads into, and the door there the boat comes out of.")]
        public DesignerDoorLink doorLink = new DesignerDoorLink();

        [Tooltip("What the Enter prompt reads at this door. Empty = \"Enter\" and the level's name.")]
        public string enterPrompt = "";

        [Tooltip("How near the boat has to be to this door to be offered Enter, flat across the " +
                 "water. Also the door's trigger sphere, where souls are counted into the level.")]
        [Min(0f)] public float enterReach = 2.87f;

        [Tooltip("Which side of the wall the boat comes back out on when it leaves the level by " +
                 "this door: Left or Right looking along the wall from its first node.")]
        public WallCarvingSide boatExitSide;

        [Tooltip("How far out from the wall's face the boat appears, facing away from the wall.")]
        [Min(0f)] public float boatSpawnDistance = 3f;

        [Tooltip("The door preset this door wears — edit it with Edit, and this door changes with it. " +
                 "None = the default door (the first Arena Door preset).")]
        public ArenaDoorPreset doorPreset;

        [Tooltip("Whether this door is locked, and what unlocks it.")]
        public DesignerDoorLock doorLock = new DesignerDoorLock();

        /// <summary>Whether this node's hole is built: Destruction on, and nothing on the node it can't share with.</summary>
        public bool HasDestruction => destruction && !hasColumn && !hasTower && !hasPorthole;
    }

    /// <summary>
    /// A wall standing out of the water — a plain slab drawn node by node in Wall mode, built as
    /// one mesh along its nodes, in the river material, with a collider of the same shape. Each
    /// stretch between two nodes is curved or straight, or left out as a gap.
    /// </summary>
    [Serializable]
    public class DesignerWall
    {
        public string wallId;
        public List<WallNode> nodes = new();

        [Tooltip("Join the last node back to the first.")]
        public bool closed;

        [Tooltip("How big the wall's node layout is: changing it moves every node out from, or in " +
                 "towards, the nodes' middle. 1 = the size it was drawn.")]
        [Min(0.01f)] public float scale = 1f;

        [Tooltip("Free Shape runs the wall through its nodes as drawn. Round makes it a circle round " +
                 "its centre, its nodes standing on the circle — open (Closed off) it is an arc from " +
                 "the first node to the last.")]
        public OutlineShape shape;

        [Tooltip("Round only: the circle's middle on the map, world X and Z.")]
        public Vector2 roundCentre;

        [Tooltip("Round only: the circle's radius.")]
        [Min(0.01f)] public float roundRadius = 1f;

        // Round only: which way round the circle the nodes run, first to last, seen from above.
        [HideInInspector] public bool roundClockwise;

        [Tooltip("Fades it when it stands between the camera and the boat. Its colliders are " +
                 "kept either way — unticked, the camera just looks past it.")]
        public bool occlusion = true;
        [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a " +
                 "soft circle round the boat on screen.")]
        public OcclusionStyle occlusionStyle;

        [Tooltip("How far the wall's top stands above the water, at every node that doesn't " +
                 "override it.")]
        [Min(0f)] public float height = 0.3f;

        [Tooltip("The wall's thickness, across.")]
        [Min(0.001f)] public float thickness = 0.09f;

        [Tooltip("Stand a square lip on the wall's top all the way along.")]
        public bool hasLip;

        [Tooltip("The lip's sizes — height, thickness and its ring round columns.")]
        public WallLip lip = new WallLip();

        [Tooltip("The wall preset this wall's height, thickness and lip come from — edit it with Edit " +
                 "in the designer, and this wall changes with it.")]
        public WallPreset wallPreset;

        /// <summary>How far the lip stands above the wall's top — 0 with no lip.</summary>
        public float LipHeight => hasLip && lip != null ? Mathf.Max(0f, lip.height) : 0f;

        [Tooltip("Seam lines left undrawn on this wall — edited in Tools > Level Design > Seam Clean Up Tool.")]
        public List<WallSeamSpot> removedSeams = new();

        [Tooltip("Surfaces of this wall treated as one, so their seam fades come out even — edited in " +
                 "Tools > Level Design > Seam Clean Up Tool.")]
        public List<WallFaceGroup> faceGroups = new();

        public float HeightAt(int node) =>
            nodes[node].overrideHeight ? nodes[node].height : height;

        /// <summary>
        /// Gives every node its permanent id — one carrying another's, a copy, gets a fresh one —
        /// and points every removed seam and face group spot at the place its node has now, so
        /// adding or deleting nodes never moves a spot onto another node. A spot from before ids
        /// takes the id of the node at its place; a spot whose node is gone points nowhere and
        /// shows as Not Found. Hands back whether anything changed.
        /// </summary>
        public bool SyncSpotNodes()
        {
            bool changed = false;
            var  placeOf = new Dictionary<string, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (node == null) continue;
                if (string.IsNullOrEmpty(node.nodeId) || placeOf.ContainsKey(node.nodeId))
                {
                    node.nodeId = Guid.NewGuid().ToString();
                    changed = true;
                }
                placeOf.Add(node.nodeId, i);
            }

            void Sync(List<WallSeamSpot> spots)
            {
                if (spots == null) return;
                foreach (var spot in spots)
                {
                    if (spot == null) continue;
                    if (string.IsNullOrEmpty(spot.nodeId))
                    {
                        if (spot.node < 0 || spot.node >= nodes.Count || nodes[spot.node] == null) continue;
                        spot.nodeId = nodes[spot.node].nodeId;
                        changed = true;
                    }
                    int place = placeOf.TryGetValue(spot.nodeId, out int at) ? at : -1;
                    if (spot.node == place) continue;
                    spot.node = place;
                    changed = true;
                }
            }

            Sync(removedSeams);
            if (faceGroups != null) foreach (var group in faceGroups) Sync(group?.surfaces);
            return changed;
        }
    }

    public List<LandscapeHillPoint> hillPoints = new();

    public List<DesignerNode>     nodes     = new();
    public List<DesignerPath>     paths     = new();
    public List<DesignerJunction> junctions = new();
    public List<DesignerRiverJoin> riverJoins = new();
    public List<DesignerShop>     shops     = new();
    public List<DesignerObstacle> obstacles = new();
    public List<DesignerArena>    arenas    = new();
    public List<DesignerPool>     pools     = new();
    public List<DesignerOutpost>  outposts  = new();
    public List<DesignerRimNode>  rimNodes  = new();
    public List<DesignerWalkway>  walkways  = new();
    [Tooltip("River Walkway 2 — a second walkway set on nodes, built the same way, out past " +
             "the first walkway where one runs beside it.")]
    public List<DesignerWalkway>  walkways2 = new();
    [Tooltip("Rim walls set on nodes — a wall up off the run's rim to the next node with one.")]
    public List<DesignerRimWall>  rimWalls  = new();
    public List<DesignerBridge>   bridges   = new();
    public List<DesignerArchway>  archways  = new();
    [Tooltip("River width overrides set on nodes — the channel's width at that node.")]
    public List<DesignerRiverWidth> riverWidths = new();
    [Tooltip("River portholes set on nodes — a round hole bored across the run under its channel.")]
    public List<DesignerRiverPorthole> riverPortholes = new();
    [Tooltip("River carvings set on nodes — a Wall Carving Library normal map on one of the run's outer walls.")]
    public List<DesignerRiverCarving> riverCarvings = new();
    public List<DesignerPipe>    pipes     = new();
    public List<DesignerWall>     walls     = new();

    [Tooltip("Set once wall archway and porthole heights are measured up from the baseline (Canvas " +
             "World Y). Older data measured them up from the wall's base; the designer converts it on open.")]
    [HideInInspector] public bool wallOpeningsFromBaseline;

    [Tooltip("Perches standing on nothing generated — dropped where you like, for the angel to " +
             "land on whatever has no perch block of its own.")]
    public List<DesignerPerchMarker> perchMarkers = new();

    [Tooltip("Orbs of Omalon dropped on the map — each one the Orb of Omalon prefab, sat on the water.")]
    public List<DesignerOrbOfOmalon> orbsOfOmalon = new();

    [Tooltip("What each Orb of Omalon is built from — the OrbOfOmalon collectable prefab.")]
    public GameObject orbOfOmalonPrefab;

    [Tooltip("Lighting Zones dropped on the map — each changes the light's Strength and Shadow Darkness " +
             "while the boat is in it.")]
    public List<DesignerLightingZone> lightingZones = new();

    [Tooltip("Procedural spikes standing in the landscape, on its baseline.")]
    public List<DesignerSpike> spikes = new();

    [Tooltip("What the spikes are drawn with — LevelSelectSpikeMat, shaded by the landscape tuner.")]
    public Material spikeMaterial;

    [Tooltip("NomKabarTrees standing in the landscape, on its surface — natural features in the " +
             "landscape's material.")]
    public List<DesignerNomKabarTree> nomKabarTrees = new();

    [Tooltip("BlobStructures standing in the landscape, on its surface — rounded slabs with holes " +
             "through them, in the landscape's material.")]
    public List<DesignerBlobStructure> blobStructures = new();

    [Tooltip("Structure Spheres standing in the landscape, sunk into its surface — lollipop orbs on their " +
             "own, whole or damaged.")]
    public List<DesignerStructureSphere> structureSpheres = new();

    [Tooltip("Freestanding structures — a block or round column dropped anywhere on the landscape, " +
             "with a lollipop, a turret or an outpost on top.")]
    public List<DesignerStructure> structures = new();

    [Tooltip("Shot cameras clamped to something on the map — picked on a camera symbol in Select mode.")]
    public List<CameraClamp> cameraClamps = new();

    // Tool settings
    // Retired with the on-rails boat. Kept so designer assets written before that still
    // load without complaint; nothing reads it, and nothing is spawned from it.
    public GameObject junctionScriptObject;
    // Retired 2026-11-21: Generate builds each arena and its doors itself now (no prefab). Kept so
    // designer assets written before that still load; nothing reads them. Old prefabs in
    // Archive/ArenaPrefabs.
    public GameObject arenaPrefab;
    public GameObject arenaEntrancePrefab;

    [Tooltip("The scene every arena door loads (must be in Build Settings). Was set on the old " +
             "arena entrance prefab.")]
    public string arenaDoorScene = "Waves1";

    public GameObject obstaclePrefab;
    public GameObject shopPrefab;
    // River shape — blocks and junctions are both built from these, so they always mate.
    public Material           riverMaterial;
    public Material           waterMaterial;

    [Tooltip("Material on the generated arena walls. Falls back to the river material when " +
             "left empty, so a wall is never generated unshaded.")]
    public Material           arenaWallMaterial;

    [Tooltip("Material on the door filling each archway's opening. Falls back to the wall " +
             "material when left empty.")]
    public Material           arenaDoorMaterial;

    [Tooltip("The material every arena's numeral is shown on. Each numeral gets its own variant " +
             "of it carrying that drawing, so this one holds the look and nothing else. Left " +
             "empty, the discs are left blank.")]
    public Material           arenaNumeralMaterial;

    [Tooltip("Every poster the map's display points can show. One asset, so art is swapped " +
             "or added there rather than on each display in turn.")]
    public LevelSelectPosterLibrary posterLibrary;

    [Tooltip("Water is generated as permanent mesh sitting in every river channel. Untick and " +
             "no water is generated at all.")]
    public bool               waterFilled = true;

    [Tooltip("How far the water surface sits below the rim top — the same distance on every " +
             "river, so a run that climbs or drops carries its water with it. The surface is " +
             "the run's full inner width, so its edges bury themselves in the channel wall.")]
    [Min(0f)] public float     waterLevel  = 0f;

    // Every water surface in the world is generated to BUTT onto its neighbours — a branch's
    // ribbon stops on the edge of the river it leaves, a pool's sheet stops on the line each of
    // its rivers ends on. Nothing overlaps, so nothing z-fights.

    // Where those butting waters open into one another, for the lines drawn on them — written by
    // the designer's Generate and Rebuild Runs, never by hand. See RiverWaterMouth.
    [HideInInspector]
    public List<RiverWaterMouth> waterMouths = new();

    [Tooltip("How far every generated piece carries on below the water surface — runs, pools " +
             "and arena walls alike, so they all end at the same height and the world reads as " +
             "bottomless. One number for the lot; nothing overrides it.")]
    [Min(0f)] public float     generatedDrop = 8f;

    [Tooltip("The side, ring and step counts the generated pieces are built with — Procedural " +
             "Generation > Complexity.")]
    public GeneratedMeshComplexity complexity = new GeneratedMeshComplexity();

    public RiverProfile       defaultRiverProfile = new RiverProfile();
    public List<RiverProfile> riverProfiles       = new();

    [Tooltip("Shape every pool takes unless it overrides it.")]
    public PoolShape          defaultPoolShape    = new PoolShape();

    [Tooltip("How far a pool's lead-in nodes stand out past the point its rivers are cut off " +
             "at (the rim, plus the collar). 0 puts them right on the cut.")]
    [Min(0f)] public float    poolLeadInDistance  = 0.5f;

    [Tooltip("How far an arena's lead-in nodes stand out from the entrance they lead to. " +
             "0 puts them right on the entrance.")]
    [Min(0f)] public float    arenaLeadInDistance = 0.5f;

    [Tooltip("How far a junction's lead-in nodes stand out past the junction's mouth — along " +
             "the river from the edge of the opening, and along the branch from where it is " +
             "cut off. 0 puts them right on the edge.")]
    [Min(0f)] public float    junctionLeadInDistance = 0.5f;

    [Tooltip("Shape every arena wall takes unless it overrides it.")]
    public ArenaWallProfile   defaultArenaWall    = new ArenaWallProfile();

    [Tooltip("Shape every entrance archway takes unless its arena overrides it.")]
    public ArenaArchwayProfile defaultArchway     = new ArenaArchwayProfile();

    [Tooltip("Shape every archway's door takes unless its arena overrides it.")]
    public ArenaDoorProfile    defaultDoor        = new ArenaDoorProfile();

    [Tooltip("The door preset last loaded onto the default shape or saved from it. Its settings " +
             "are copied, not shared, so editing them here does not touch the preset.")]
    public ArenaDoorPreset     defaultDoorPreset;

    [Tooltip("Where every entrance prefab stands inside its archway, unless that entrance " +
             "overrides it. Measured in the archway's own frame.")]
    public ArenaEntranceAlignment defaultEntranceAlignment = new ArenaEntranceAlignment();

    [Tooltip("How far a river pushes INTO an arena past its wall's inner face. Every run is put " +
             "on that face first — carried on when it stops short, pulled back when its arena is " +
             "wide enough to have swallowed it — so 0 leaves them all ending flush with the " +
             "inside of the wall, having filled the archway on the way through.")]
    [Min(0f)] public float arenaRunOverlap = 0f;

    public float      splineInstantiateSpacing = 0.15f;
    public float      arenaHeadOffset          = 5f;
    public float      shopHeadOffset           = 5f;

    // Landscape tile settings
    public GameObject landscapeTilePrefab;
    public float landscapeTileSize = 41.62f;
    public int landscapeTilesX = 5;
    public int landscapeTilesZ = 5;

    [Tooltip("Grid squares along each side of every landscape tile. The hills are raised in the " +
             "shader, so more squares give smoother hill shapes at the cost of more vertices.")]
    [Range(1, 100)] public int landscapeTileSubdivisions = 20;

    public Vector2 landscapeOffset = new Vector2(-97.9f, -130.9f);
    public float landscapeWorldY = -1.65f;

    [Tooltip("Lifts or drops the whole tile family off the World Y base. Hill points and dips " +
             "keep their heights measured from the tile base, so the landscape shape rides with " +
             "the tiles unchanged.")]
    public float landscapeHeightOffset = 0f;

    [Tooltip("How fine the rocky noise on hills is — its frequency across the world. Only hills " +
             "with a Rocky Noise amount show it.")]
    public float landscapeNoiseScale = 0.25f;

    [Tooltip("Off: every hill point is left out of the ground (kept in the list, so it can come " +
             "back). Spikes, fog zones and the canvas map all read the ground without them.")]
    public bool hillPointsOn = true;

    [Tooltip("The painted base height map and rocky noise map this world's landscape wears. " +
             "Painted in the Landscape Maps Tuner; picked in ScenePresets.")]
    public LandscapeMapsPreset landscapeMapsPreset;

    /// <summary>
    /// How wide the tile family is, corner to corner on its longer side. Tiles are laid from
    /// their pivot outward, so the family runs from the offset for Tiles x Tile Size, and this
    /// is what the fog sheet is sized to — one square that covers the whole landscape.
    /// </summary>
    public float LandscapeSpan => Mathf.Max(
        landscapeTileSize * Mathf.Max(landscapeTilesX, 0),
        landscapeTileSize * Mathf.Max(landscapeTilesZ, 0));

    /// <summary>
    /// The middle of the tile family, at the tile surface. Tile meshes are corner-origin, so the
    /// centre is half a family past the offset rather than the offset itself.
    /// </summary>
    public Vector3 LandscapeCentre => new Vector3(
        landscapeOffset.x + landscapeTileSize * Mathf.Max(landscapeTilesX, 0) * 0.5f,
        landscapeWorldY + landscapeHeightOffset,
        landscapeOffset.y + landscapeTileSize * Mathf.Max(landscapeTilesZ, 0) * 0.5f);

    // ─────────────────────────────────────────────
    // FOG
    // One map for the whole world, the same arrangement GridData uses inside a level: a switch
    // and a map, with no fallback behind them. The map is the only thing that decides where fog
    // sits, so fog on with no map is a world that gets no fog and says so.
    //
    // Out here the fog is decoration hovering over the landscape rather than weather lying on
    // water, so the sheet is sized and placed from the landscape tiles above, not from a wave
    // plane — there is no wave plane in a level select scene.
    // ─────────────────────────────────────────────

    [Header("Fog")]
    [Tooltip("Fog over this world at all. On requires a Fog Map — there is no fallback, so on " +
             "with no map means no fog.")]
    public bool fogEnabled = false;

    [Tooltip("What the fog is and how much of it there is, for the whole world. Authored in " +
             "Waves > Fog Arena Map, the same asset the interior levels use.")]
    public FogMap fogMap;

    [Tooltip("How far the fog sheet hovers above the landscape surface. The landscape has hills " +
             "standing off its base, so this is the one number that decides whether fog lies in " +
             "the valleys with the hills through it or floats clear over the top of everything.")]
    public float fogHeightOffset = 2f;

    [Tooltip("Single: one fog sheet over the whole landscape at Height Offset — the default. " +
             "Zones: a sheet per authored fog zone, each at its own height, fading in and out " +
             "as the boat enters and leaves the zone's bounds. Either way the fog itself is " +
             "generated once and every sheet shows the same fog.")]
    public FogPlaneMode fogPlaneMode = FogPlaneMode.Single;

    [Tooltip("Seconds a fog zone's sheet takes to fade in when the boat enters its bounds, and " +
             "out when it leaves. Shared by every zone.")]
    [Min(0f)] public float fogZoneFadeTime = 1f;

    [Tooltip("The fog zones, used when Fog Plane Mode is Zones.")]
    public List<DesignerFogZone> fogZones = new();

    // ─────────────────────────────────────────────
    // AESTHETICS
    // How the world LOOKS, as opposed to what is generated in it. These are driven into the
    // shaders as globals, not written onto any one material — every generated piece out here
    // (hills, river runs) reads the same uniform, so the look is authored once for the world.
    //
    // The shaders declare them as bare $Globals with no property block entry, so there is no
    // material value sitting behind them: until something pushes the number the shaders see 0,
    // and a material reimport puts them back to 0. That push is
    // LevelSelectDataController.Update in play mode, and LevelSelectAestheticsPump out of it.
    // ─────────────────────────────────────────────

    [Header("Aesthetics")]
    [Tooltip("Where the white gradient sits on the landscape hills and the river runs — the " +
             "_WhiteGradientPos global. Nothing else drives it, so what is set here is what the " +
             "whole world uses.")]
    public float whiteGradientPos = 0f;

    // Two presets rather than one, because the water and the stone it runs through are two
    // materials on two pieces of geometry, authored in two tuners against two different sets of
    // questions. Held together on one asset they only had somewhere to drift: each tuner
    // remembers its own active preset, so the two halves ended up tuned on two different copies
    // of the same combined asset, with the world reading one of them and a live tuner hiding the
    // difference until a build.
    //
    // FormerlySerializedAs because this field was riverPreset, holding both. A world already
    // pointed at one of those combined assets keeps that reference, and the asset it points at
    // was converted to a water preset in place.

    [Tooltip("How the WATER looks — the ripple lines along the rivers' banks and in rings out " +
             "of a pool's middle. Authored in Tools > Waves > Level Select River Tuner. No " +
             "preset means no ripples: these are bare globals, so there is nothing behind them " +
             "to fall back on.")]
    [FormerlySerializedAs("riverPreset")]
    public LevelSelectRiverWaterPreset waterPreset;

    [Tooltip("How the STRUCTURES look — the generated stone the rivers run through: the colour " +
             "of each part of a run, its grain, the dark along its seams and the white off the " +
             "waterline. Authored in Tools > Tuners > NomKabar Structure Material Tuner. No preset " +
             "means bare unlit stone, for the same reason as above.")]
    public LevelSelectRiverStructurePreset structurePreset;

    [Tooltip("How the LANDSCAPE hills look — three stone variants and which part of the landscape " +
             "(ground, tops, cliffs, holes) wears each. Authored in Tools > Waves > Level Select " +
             "Landscape Tuner. No preset means plain unlit stone.")]
    public LevelSelectLandscapePreset landscapePreset;

    // The Distant Fade Planes (once the White Fade preset here) belong to the lighting now: the
    // scene's LevelSelectLight, kept in a LevelSelectLightingPreset, pushed by LevelSelectLight.Push.

    [Tooltip("This world's lighting — the preset the Level Select Lighting tuner loads onto the scene's " +
             "light whenever this level's scene is the open one. The light itself still carries the " +
             "values; this only says which preset they belong to. None leaves the tuner on its own row.")]
    public LevelSelectLightingPreset lightingPreset;

    [Tooltip("How this world's boat drives, turns, sits on the water and leans — authored in Tools > " +
             "Level Design > Boat Control Tuner. Picking one puts it in the scene's boat control Preset " +
             "slot (saved with the scene). None leaves the boat control as it is.")]
    public LevelSelectBoatControlPreset boatControlPreset;

    [Tooltip("This world's sonar — its key and the see-through circle it opens on the river water round " +
             "the boat — authored in Tools > Level Design > Sonar Tuner. Picking one puts it in the boat's " +
             "LevelSelectSonar Preset slot (saved with the scene). None leaves the sonar as it is.")]
    public LevelSelectSonarPreset sonarPreset;

    [Tooltip("This world's sky — a gradient and drifting clouds, authored in Tools > Level Design " +
             "> Skybox Generator. Picking one in the designer puts its material on the scene's " +
             "skybox (saved with the scene). None leaves the scene's skybox as it is.")]
    public SkyboxPreset skyboxPreset;

    [Tooltip("This world's screen effects — so far the Power Warp round each lollipop with Power Warp " +
             "Effect ticked. Its list fills itself from the ticked towers; each entry carries that " +
             "tower's settings. None means no effects.")]
    public EffectsPreset effectsPreset;

    // No longer the light: that is the scene's LevelSelectLight object now. Kept only as where
    // Spawn Light first stands the object, so a world spawns its light exactly where it was lit
    // from before.
    [HideInInspector]
    public Vector3 lightPosition = new Vector3(362.3f, 259.8f, -3.2f);

    [Tooltip("Draws the frame each water surface was generated in instead of the water itself — " +
             "which way its lines are lying, and how much of it is really there under an " +
             "overlap. A way of reading the water rather than a way it looks, so it lives here " +
             "and not on the preset. Needs the RiverEdgeRipples subgraph's Debug and DebugMix " +
             "outputs wired into the water graph. Off for anything but tuning.")]
    public RiverRippleDebugView rippleDebugView = RiverRippleDebugView.Off;

    [Tooltip("How far from the camera the river runs fade out — the _DistanceFadeRadius the run " +
             "shader reads. Unlike the gradient above this one is EXPOSED on RiverRunShader, so " +
             "the run material carries its own copy and that copy wins over a global. Written " +
             "both ways below; the number here is the authority either way.")]
    public float distanceFadeRadius = 10f;

    private static readonly int WhiteGradientPosId    = Shader.PropertyToID("_WhiteGradientPos");
    private static readonly int DistanceFadeRadiusId  = Shader.PropertyToID("_DistanceFadeRadius");

    /// <summary>
    /// Publishes this world's look to the shaders. Called every frame rather than once: these
    /// are bare globals with nothing behind them, so a set-once push is undone by the next
    /// material or shader reimport and never comes back.
    /// </summary>
    public void ApplyAesthetics()
    {
        Shader.SetGlobalFloat(WhiteGradientPosId, whiteGradientPos);

        // Dual-written, and for the opposite reason to the usual one. _DistanceFadeRadius is an
        // exposed property on RiverRunShader, so the run material holds a serialized value and a
        // material value BEATS a global — the material write is the one that lands today. The
        // global write is what carries on working if the property is ever flipped to Global on
        // the graph, at which point the material write becomes a silent no-op rather than a bug.
        Shader.SetGlobalFloat(DistanceFadeRadiusId, distanceFadeRadius);
        if (riverMaterial != null) riverMaterial.SetFloat(DistanceFadeRadiusId, distanceFadeRadius);

        // The river's own look, from this world's two presets — the water from one and the
        // stone from the other — or a tuner's numbers instead while it is driving, which is
        // decided inside each Push rather than here so both routes stay one route into the
        // globals.
        RiverEdgeRippleSettings.Push(waterPreset     != null ? waterPreset.edgeRipples    : null);
        RiverWaterMouth.Push(waterMouths);
        RippleAreas.Push(lakes, waterPreset != null ? waterPreset.edgeRipples : null);
        RiverSoulZoneSettings.Push(waterPreset       != null ? waterPreset.soulZone       : null);
        RiverDepthSettings.Push(waterPreset          != null ? waterPreset.depth          : null);
        BoatTrailSettings.Push(waterPreset           != null ? waterPreset.boatTrail      : null);
        if (waterPreset != null) waterPreset.TakeReflectionsFromLightOnce(LevelSelectLight.Current);
        RiverReflectionSettings.Push(waterPreset     != null ? waterPreset.reflections    : null);
        RiverRunShadingSettings.Push(structurePreset != null ? structurePreset.runShading : null);
        LandscapeShadingSettings.Push(landscapePreset != null ? landscapePreset.landscapeShading : null);

        // The screen effects. Also where each Power Warp's fade on and off moves on.
        PowerWarp.Push(effectsPreset);

        // The one light the runs, the hills and the spikes are turned against — the scene's
        // LevelSelectLight object, its position and strength both — and the Distant Fade Planes.
        // The wave bands' Boat Light Bump moved from the water preset onto the light (2026-12-06):
        // a light from before then takes it off the water preset once.
        if (waterPreset != null && LevelSelectLight.Current != null)
            LevelSelectLight.Current.TakeBumpFromWaterOnce(waterPreset.edgeRipples);
        LevelSelectLight.Push();

        // Where the water lies, which is what places the waterline band on the stone. Pushed from
        // the world rather than carried on the preset: it is already authored once as Water Level,
        // and a second copy would only give the band somewhere to drift off the water.
        RiverRunShadingSettings.PushWaterDepth(WaterSurfaceDrop);

        // Separate from the preset on purpose: the debug view belongs to whoever is looking, not
        // to how the world is meant to look, so no preset can carry it on by accident. The tuner
        // overrides it while its window is open, which is decided inside PushDebug.
        RiverEdgeRippleSettings.PushDebug(rippleDebugView);
    }

    // Scene-level references (persistent — survive Respawn)
    public LandscapeTool       landscapeTool;

    // Extended scene object references — managed by Scene Deploy panel
    public LevelSelectDataController   dataController;
    public FogFieldManager             fogFieldManager;
    public LevelSelectBoatControl      boatControl;
    public LevelSelectCameraController cameraController;
    public SoulDisplaySlotManager      soulDisplaySlotManager;
    public PauseManager                pauseManager;
    public PauseMenuUI                 pauseMenuUI;
    public PortalConfirmUI             portalConfirmUI;
    public SoulsOnBoatDisplayManager   soulsOnBoatDisplayManager;
    public VideoPlayerController       videoPlayerController;

    // Script object prefabs (from Prefab/ScriptPrefabs)
    public GameObject cameraPrefab;
    public GameObject dataControllerPrefab;
    public GameObject pauseManagerScriptPrefab;
    public GameObject portalConfirmUIScriptPrefab;
    public GameObject soulsOnBoatDisplayScriptPrefab;
    public GameObject arenaSoulsWindowPrefab;
    public GameObject videoPlayerControllerPrefab;
    // boatPrefab removed 2026-11-21 — the boat is built by script (LevelDesigner.PlayerBoat.cs).

    // UI Canvas prefabs
    public GameObject canvasParentPrefab;
    public GameObject pauseMenuPrefab;
    public GameObject boatHUDPrefab;
    public GameObject soulsOnBoatDisplayPrefab;
    public GameObject orbsCounterPrefab;
    public GameObject shopTooltipPrefab;

    // Music
    [Tooltip("Plays from the start of the level select until the boat reaches a node with Audio on.")]
    [FormerlySerializedAs("windLoop")] public AudioClip startingAudio;
    [Tooltip("Off = the starting audio plays through once.")]
    public bool  startingAudioLooped = true;
    [Tooltip("Seconds the starting audio takes to fade in. 0 = straight in.")]
    [Min(0f)] public float startingAudioFadeIn = 0f;

    // Scene-level music reference
    public LevelSelectMusicController musicController;

    // Linked scene
    public string targetScenePath = "";

    // Where a new world's main river is seeded from (kept under its old name so saved data still loads)
    public Vector3   openingSequenceStartPos   = Vector3.zero;

    // Node the boat starts at on a save that has never seen the map. Empty → head of the main river.
    public string boatStartNodeId = "";

    // The door the boat starts out of on a save that has never seen the map — out at that door's
    // boat exit, facing away from it. An arena door (the arena's node id + its entrance) or a wall
    // entrance (the wall's id + its node's id). Empty → the start node, lake spot or main river.
    public string boatStartDoorArena    = "";
    public int    boatStartDoorEntrance;
    public string boatStartDoorWall     = "";
    public string boatStartDoorWallNode = "";

    /// <summary>Whether the boat starts out of a door (Setup &gt; Start Door).</summary>
    public bool HasBoatStartDoor => !string.IsNullOrEmpty(boatStartDoorArena) ||
                                    !string.IsNullOrEmpty(boatStartDoorWall);

    [Tooltip("Which way the boat faces at its start, in degrees turned from the way it would face " +
             "anyway — down the river, or in toward the lake's middle. 0 leaves it facing that way.")]
    [Range(-180f, 180f)] public float boatStartFacing;

    [Tooltip("The boat's design: the Boat Design Model on the boat builds its parts from this preset. " +
             "None leaves the boat as it is.")]
    public BoatDesignPreset boatDesignPreset;

    // Node the boat starts at when the designer's "Play From Playtest Position" launches the
    // scene. Editor playtesting only — a build never reads it. Empty → none set.
    public string playtestBoatNodeId = "";

    // Canvas state
public float canvasOriginX      = 0f;
    public float canvasOriginZ      = 0f;
    public float canvasUnitsPerPixel = 0.1f;
    public float canvasWorldY        = 0f;


    // ─────────────────────────────────────────────
    // SOUL ROUTES
    // The journey souls make across the map: an origin pool, then an ordered chain of legs
    // alternating river stretches and levels. Shared, not per-soul — every fish on a route
    // follows the same chain, and the player opens it leg by leg.
    //
    // A leg is a REFERENCE to something the designer already holds (a path, an arena), so a
    // route adds no geometry of its own and cannot drift out of step with the river.
    // ─────────────────────────────────────────────

    [Serializable]
    public class SoulRoutePoint
    {
        public enum PointKind { Node, Arena, Lake, Tower }

        [Tooltip("Node = a point on the river. Arena = a level the souls pass through. Lake = a point " +
                 "anywhere on a lake's water. Tower = a freestanding lollipop tower the fish circle.")]
        public PointKind kind = PointKind.Node;

        [Tooltip("DesignerNode.id for a river point, or DesignerArena.nodeId for an arena. A lake point " +
                 "or tower point carries an id of its own here (LakeRoutePointPrefix / TowerRoutePointPrefix), " +
                 "so the route's walk names it like any node.")]
        public string nodeId = "";

        [Tooltip("Lake point only: where it stands on the lake's water, world X and Z.")]
        public Vector2 lakePositionXZ;

        [Tooltip("Lake point only: the lake it stands on (DesignerLake.id).")]
        public string lakeId = "";

        [Tooltip("Lake point only: how rounded the route runs through this point — 0 a sharp corner, " +
                 "1 fully rounded.")]
        [Range(0f, 1f)] public float curve = 1f;

        [Tooltip("Tower point only: the freestanding structure (DesignerStructure.structureId) whose " +
                 "lollipop tower the route goes round.")]
        public string structureId = "";

        [Tooltip("Tower point only: radius of the ring round the tower — the soul juice goes round it and " +
                 "the fish circle on it.")]
        [Min(0.1f)] public float ringRadius = 1.5f;

        [Tooltip("Arena only: index into GridData.entrances for the door souls arrive at. -1 = unset.")]
        public int entranceIn = -1;

        [Tooltip("Arena only: index into GridData.entrances for the door souls leave by. -1 = unset.")]
        public int entranceOut = -1;

        [Tooltip("Authored but unread in v1 — what the player must do to open the stretch that " +
                 "ENDS at this point. Empty means it opens as soon as the point before it does.")]
        public string gateCondition = "";

        [Tooltip("Soul juice path, pool point only: the soul juice goes right round the pool and " +
                 "holds there, and the fish on it circle the pool, until its Needs Event is triggered.")]
        public bool stop;

        [Tooltip("The Event (EventLibrary id) the soul juice and fish wait at this destination for. " +
                 "Empty = they don't wait — except at a stop off point, where they hold for good.")]
        public string needsEvent = "";

        [Tooltip("The Event (EventLibrary id) triggered when the soul juice reaches this destination " +
                 "(a stop off point: once it has gone right round the pool). Empty = none.")]
        public string triggersEvent = "";
    }

    [Serializable]
    public class SoulRoute
    {
        public string routeId = "";
        public string displayName = "New Route";

        [Tooltip("The node the route's origin pool sits on — where these souls begin on the map.")]
        public string originNodeId = "";

        [Tooltip("World-unit radius of the origin pool.")]
        public float originRadius = 2f;

        [Tooltip("World-unit half-width of the band drawn along the route — the swim band, " +
                 "the same meaning as a soul zone's radius inside a level.")]
        public float bandWidth = 0.6f;

        public Color editorColor = new Color(0.45f, 0.85f, 1f);

        [Tooltip("Soul identities waiting in this route's origin pool — the souls that begin here " +
                 "and travel this route. Same authoring idea as a GridData soul zone's souls list: " +
                 "one slot per soul, filled by Auto-Assign or by hand.")]
        public List<SoulData> souls = new List<SoulData>();

        [Tooltip("The waypoints the fish take, in order. Between two waypoints the route follows " +
                 "the shortest way along the rivers — through junctions, pools and river joins — " +
                 "so it hugs the river rather than cutting across it.")]
        public List<SoulRoutePoint> points = new List<SoulRoutePoint>();
    }

    public List<SoulRoute> soulRoutes = new List<SoulRoute>();

    /// <summary>
    /// The node ids a soul route passes through, in travel order: the origin pool, then every
    /// authored waypoint with the rivers' own nodes filled in between — the shortest way along the
    /// rivers from each waypoint to the next. This is the ONE definition of a route's shape — the
    /// designer draws it and the runtime swims it, so the two cannot disagree. Callers turn ids
    /// into positions themselves.
    /// </summary>
    public List<string> BuildSoulRouteNodeIds(SoulRoute route) => BuildSoulRouteNodeIds(route, null);

    /// <summary>
    /// As above, also filling <paramref name="pointIdIndex"/> with where each authored point sits
    /// in the returned ids (a point with no node takes the id before it), so a caller never has to
    /// re-walk the fill to find its waypoints.
    /// </summary>
    public List<string> BuildSoulRouteNodeIds(SoulRoute route, List<int> pointIdIndex)
    {
        var ids = new List<string>();
        pointIdIndex?.Clear();
        if (route == null) return ids;

        var    graph    = new RiverGraph(this);
        string previous = null;

        if (!string.IsNullOrEmpty(route.originNodeId))
        {
            ids.Add(route.originNodeId);
            previous = route.originNodeId;
        }

        for (int i = 0; i < route.points.Count; i++)
        {
            string nodeId = route.points[i].nodeId;
            if (string.IsNullOrEmpty(nodeId))
            {
                pointIdIndex?.Add(Mathf.Max(ids.Count - 1, 0));
                continue;
            }

            if (previous != null) FillRouteStep(graph, ids, previous, nodeId);

            pointIdIndex?.Add(ids.Count);
            ids.Add(nodeId);
            previous = nodeId;
        }

        return ids;
    }

    // ─────────────────────────────────────────────
    // SOUL FISH POOL PATHS
    // A Soul Fish Area pool's way out: a route drawn from the pool to a point on a soul juice
    // path. Once the pool's gate is open and the soul juice has reached that point, the pool's
    // fish swim it and carry on down the soul juice path.
    // ─────────────────────────────────────────────

    /// <summary>True when the route begins at a pool ticked Soul Fish Area — that pool's path out.</summary>
    public bool RouteStartsAtSoulFishArea(SoulRoute route)
        => route != null && PoolAt(route.originNodeId) is { soulFishArea: true };

    /// <summary>The path drawn out of the Soul Fish Area pool on <paramref name="poolNodeId"/>, or none.</summary>
    public SoulRoute SoulFishPathOf(string poolNodeId)
    {
        if (string.IsNullOrEmpty(poolNodeId)) return null;
        return soulRoutes.Find(r => r != null && r.originNodeId == poolNodeId && RouteStartsAtSoulFishArea(r));
    }

    /// <summary>
    /// The soul juice path a Soul Fish Area pool's path joins: the first soul juice tank's route
    /// whose walk passes through the path's last point. <paramref name="joinIdIndex"/> is where in
    /// that route's walk (<see cref="BuildSoulRouteNodeIds(SoulRoute)"/>) the join is. Null when
    /// the last point is on no soul juice path.
    /// </summary>
    public SoulRoute SoulFishPathJoins(SoulRoute path, out int joinIdIndex)
    {
        joinIdIndex = -1;
        if (path == null || path.points.Count == 0) return null;

        string join = path.points[path.points.Count - 1].nodeId;
        if (string.IsNullOrEmpty(join)) return null;

        foreach (var route in soulRoutes)
        {
            if (route == null || route == path || !RouteStartsAtSoulJuiceTank(route)) continue;

            joinIdIndex = BuildSoulRouteNodeIds(route).IndexOf(join);
            if (joinIdIndex >= 0) return route;
        }
        return null;
    }

    /// <summary>
    /// A Soul Fish Area pool's path as its fish swim it: a copy carrying on past the join with
    /// every point of the soul juice path still ahead there, so the fish go on to where the soul
    /// juice goes. Its souls are the pool's; its band is as wide as the soul juice path's.
    /// <paramref name="ownPoints"/> is how many of its points are the pool path's own — the last of
    /// them is the join. Null when it joins no soul juice path.
    /// </summary>
    public SoulRoute BuildJoinedSoulFishPath(SoulRoute path, out SoulRoute joins, out int joinIdIndex,
                                             out int ownPoints)
    {
        ownPoints = 0;
        joins     = SoulFishPathJoins(path, out joinIdIndex);
        if (joins == null) return null;

        var pool   = PoolAt(path.originNodeId);
        var joined = new SoulRoute
        {
            routeId      = path.routeId,
            displayName  = path.displayName,
            originNodeId = path.originNodeId,
            originRadius = path.originRadius,
            bandWidth    = joins.bandWidth,
            editorColor  = path.editorColor,
            souls        = pool?.soulFishAreaSouls ?? new List<SoulData>(),
            points       = new List<SoulRoutePoint>(path.points),
        };
        ownPoints = joined.points.Count;

        var joinsPointIds = new List<int>();
        BuildSoulRouteNodeIds(joins, joinsPointIds);
        for (int i = 0; i < joins.points.Count && i < joinsPointIds.Count; i++)
            if (joinsPointIds[i] > joinIdIndex) joined.points.Add(joins.points[i]);

        return joined;
    }

    /// <summary>
    /// The rivers' own nodes strictly between two nodes, in order from <paramref name="a"/> — the
    /// shortest way along the rivers, on through junctions, pools and river joins. Null when no
    /// river links them.
    /// </summary>
    public List<string> NodesBetween(string a, string b) => new RiverGraph(this).NodesBetween(a, b);

    /// <summary>
    /// True when a route can get from <paramref name="a"/> to <paramref name="b"/>: along the
    /// rivers, across a lake both stand in, or along the rivers to and from a lake's mouths.
    /// </summary>
    public bool RouteStepConnects(string a, string b) => FillRouteStep(new RiverGraph(this), null, a, b);

    /// <summary>
    /// Every river as one network: a link between each pair of neighbouring nodes on a path. Rivers
    /// meet where they share a node — a junction, a pool, a river join — so no extra links are
    /// needed. Built once per route walk; links are weighed by distance on the ground.
    /// </summary>
    private class RiverGraph
    {
        private readonly Dictionary<string, List<string>> _links  = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, Vector3>      _pos    = new Dictionary<string, Vector3>();
        private readonly HashSet<string>                  _arenas = new HashSet<string>();

        public RiverGraph(LevelSelectDesignerData data)
        {
            foreach (var node in data.nodes)
                if (node != null && !string.IsNullOrEmpty(node.id)) _pos[node.id] = node.worldPosition;

            foreach (var arena in data.arenas)
                if (arena != null && !string.IsNullOrEmpty(arena.nodeId)) _arenas.Add(arena.nodeId);

            foreach (var path in data.paths)
            {
                if (path?.nodeIds == null) continue;
                for (int i = 1; i < path.nodeIds.Count; i++)
                {
                    Link(path.nodeIds[i - 1], path.nodeIds[i]);
                    Link(path.nodeIds[i], path.nodeIds[i - 1]);
                }
            }

            // A level's other doors start rivers of their own, which never touch the arena's node.
            // The souls cross the level, so the arena links straight to each of those doors and to
            // the first node out of it — the steps a route authored node by node already takes.
            foreach (var arena in data.arenas)
            {
                if (arena?.secondaryEntrances == null || string.IsNullOrEmpty(arena.nodeId)) continue;
                foreach (var entrance in arena.secondaryEntrances)
                {
                    if (entrance == null || string.IsNullOrEmpty(entrance.nodeId)) continue;

                    var outs = _links.TryGetValue(entrance.nodeId, out var list) ? list.ToArray() : new string[0];
                    Link(arena.nodeId, entrance.nodeId);
                    Link(entrance.nodeId, arena.nodeId);
                    foreach (string n in outs)
                    {
                        Link(arena.nodeId, n);
                        Link(n, arena.nodeId);
                    }
                }
            }
        }

        private void Link(string from, string to)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to) return;
            if (!_links.TryGetValue(from, out var list)) _links[from] = list = new List<string>();
            if (!list.Contains(to)) list.Add(to);
        }

        /// <summary>True when a river runs from this node — a lake outline node that is a river's mouth.</summary>
        public bool HasRiver(string id) => !string.IsNullOrEmpty(id) && _links.ContainsKey(id);

        /// <summary>
        /// As <see cref="NodesBetween(string, string)"/>, with how far that is along the rivers.
        /// </summary>
        public List<string> NodesBetween(string a, string b, out float distance)
        {
            var list = NodesBetween(a, b);
            distance = float.MaxValue;
            if (list == null) return null;

            distance = 0f;
            string previous = a;
            foreach (string n in list) { distance += Distance(previous, n); previous = n; }
            distance += Distance(previous, b);
            return list;
        }

        private float Distance(string a, string b)
        {
            _pos.TryGetValue(a, out var pa);
            _pos.TryGetValue(b, out var pb);
            return Vector2.Distance(new Vector2(pa.x, pa.z), new Vector2(pb.x, pb.z));
        }

        /// <summary>
        /// Shortest way along the rivers. An arena is never passed THROUGH on the way — souls
        /// entering a level is a waypoint's job, not the fill's.
        /// </summary>
        public List<string> NodesBetween(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return null;
            if (a == b) return new List<string>();

            var dist     = new Dictionary<string, float> { [a] = 0f };
            var cameFrom = new Dictionary<string, string>();
            var frontier = new SortedSet<(float d, int seq, string id)>();
            int seq      = 0;
            frontier.Add((0f, seq++, a));

            while (frontier.Count > 0)
            {
                var here = frontier.Min;
                frontier.Remove(here);
                if (here.id == b) break;
                if (here.d > dist[here.id]) continue;
                if (here.id != a && _arenas.Contains(here.id)) continue;
                if (!_links.TryGetValue(here.id, out var next)) continue;

                foreach (string n in next)
                {
                    float d = here.d + Distance(here.id, n);
                    if (dist.TryGetValue(n, out float best) && best <= d) continue;
                    dist[n]     = d;
                    cameFrom[n] = here.id;
                    frontier.Add((d, seq++, n));
                }
            }

            if (!cameFrom.ContainsKey(b)) return null;

            var list = new List<string>();
            for (string n = cameFrom[b]; n != a; n = cameFrom[n])
                list.Add(n);
            list.Reverse();
            return list;
        }
    }

    /// <summary>The first river path carrying both nodes, or null when they share none.</summary>
    public DesignerPath FindPathContaining(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return null;

        foreach (var path in paths)
            if (path.nodeIds.Contains(a) && path.nodeIds.Contains(b))
                return path;

        return null;
    }

    /// <summary>
    /// World position of a node by id, or Vector3.zero when it is unknown. A soul route's lake
    /// point or tower point answers too, by the id it carries (see <see cref="FreeRoutePointPosition"/>).
    /// </summary>
    public Vector3 NodeWorldPosition(string nodeId)
    {
        var node = nodes.Find(n => n.id == nodeId);
        if (node != null) return node.worldPosition;
        return FreeRoutePointPosition(nodeId, out Vector3 free) ? free : Vector3.zero;
    }

    /// <summary>The river join set on a node, or null when it carries none.</summary>
    public DesignerRiverJoin RiverJoinAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || riverJoins == null) return null;
        return riverJoins.Find(j => j != null && j.nodeId == nodeId);
    }

    /// <summary>
    /// The two rivers meeting at a river join: the one ending on it and the one starting from
    /// it. False when the node is not a join, or no longer reads as one — a third river drawn
    /// to it, one of the two deleted or turned round — and it is then left alone.
    /// </summary>
    public bool RiverJoinPaths(string nodeId, out DesignerPath ending, out DesignerPath starting)
    {
        ending = starting = null;
        if (RiverJoinAt(nodeId) == null) return false;

        foreach (var p in paths)
        {
            if (p == null || p.nodeIds.Count < 2 || !p.nodeIds.Contains(nodeId)) continue;

            if      (p.nodeIds[p.nodeIds.Count - 1] == nodeId && ending   == null) ending   = p;
            else if (p.nodeIds[0]                   == nodeId && starting == null) starting = p;
            else return false;
        }
        return ending != null && starting != null && ending != starting;
    }

    /// <summary>The rim node set on a node, or null when it carries none.</summary>
    public DesignerRimNode RimNodeAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || rimNodes == null) return null;
        return rimNodes.Find(r => r != null && r.nodeId == nodeId);
    }

    /// <summary>The walkway set on a node — on or off — or null when it has never had one.</summary>
    public DesignerWalkway WalkwayAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || walkways == null) return null;
        return walkways.Find(w => w != null && w.nodeId == nodeId);
    }

    /// <summary>The rim wall set on a node — on or off — or null when it has never had one.</summary>
    public DesignerRimWall RimWallAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || rimWalls == null) return null;
        return rimWalls.Find(w => w != null && w.nodeId == nodeId);
    }

    /// <summary>The River Walkway 2 set on a node — on or off — or null when it has never had one.</summary>
    public DesignerWalkway Walkway2At(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || walkways2 == null) return null;
        return walkways2.Find(w => w != null && w.nodeId == nodeId);
    }

    /// <summary>The river width override set on a node — on or off — or null when it has never had one.</summary>
    public DesignerRiverWidth RiverWidthAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || riverWidths == null) return null;
        return riverWidths.Find(w => w != null && w.nodeId == nodeId);
    }

    /// <summary>The river porthole set on a node — on or off — or null when it has never had one.</summary>
    public DesignerRiverPorthole RiverPortholeAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || riverPortholes == null) return null;
        return riverPortholes.Find(p => p != null && p.nodeId == nodeId);
    }

    /// <summary>The river carving set on a node — on or off — or null when it has never had one.</summary>
    public DesignerRiverCarving RiverCarvingAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || riverCarvings == null) return null;
        return riverCarvings.Find(c => c != null && c.nodeId == nodeId);
    }

    /// <summary>The bridge across the river at a node, or null when it carries none.</summary>
    public DesignerBridge BridgeAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || bridges == null) return null;
        return bridges.Find(b => b != null && b.nodeId == nodeId);
    }

    /// <summary>The archway across one river at a node, or null when it carries none.</summary>
    public DesignerArchway ArchwayAt(string nodeId, string pathId)
    {
        if (string.IsNullOrEmpty(nodeId) || archways == null) return null;
        return archways.Find(a => a != null && a.nodeId == nodeId && a.pathId == pathId);
    }

    /// <summary>The pool sitting on a node, or null when it carries none.</summary>
    public DesignerPool PoolAt(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        return pools.Find(p => p != null && p.nodeId == nodeId);
    }

    /// <summary>The pool a node is a lead-in of, or null when it is not one.</summary>
    public DesignerPool PoolOfLeadIn(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        return pools.Find(p => p?.leadIns != null && p.leadIns.Exists(l => l.nodeId == nodeId));
    }

    /// <summary>The arena a node is a lead-in of, or null when it is not one.</summary>
    public DesignerArena ArenaOfLeadIn(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        return arenas.Find(a => a?.leadIns != null && a.leadIns.Exists(l => l.nodeId == nodeId));
    }

    /// <summary>The junction a node is a lead-in of, or null when it is not one.</summary>
    public DesignerJunction JunctionOfLeadIn(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        return junctions.Find(j => j?.leadIns != null && j.leadIns.Exists(l => l.nodeId == nodeId));
    }

    /// <summary>Flat world direction of a compass point.</summary>
    public static Vector3 CompassDirection(Compass c) => c switch
    {
        Compass.North => Vector3.forward,
        Compass.East  => Vector3.right,
        Compass.South => Vector3.back,
        _             => Vector3.left,
    };

    /// <summary>
    /// Every river meeting a pool, one entry per mouth, paired with the node it comes in from.
    /// A path meets a pool on every side of the pool's node it has a neighbour: once where it
    /// starts or ends there, twice where it is drawn straight THROUGH the pool — in on one side,
    /// out on the other. Any number of rivers can meet the same pool, and none of them owns it.
    /// </summary>
    public List<(DesignerPath path, string neighbourId)> PathsAtPool(DesignerPool pool)
    {
        var arrivals = new List<(DesignerPath, string)>();
        if (pool == null || string.IsNullOrEmpty(pool.nodeId)) return arrivals;

        foreach (var path in paths)
        {
            int n = path.nodeIds.Count;
            if (n < 2) continue;

            for (int i = 0; i < n; i++)
            {
                if (path.nodeIds[i] != pool.nodeId) continue;
                if (i > 0)     arrivals.Add((path, path.nodeIds[i - 1]));
                if (i < n - 1) arrivals.Add((path, path.nodeIds[i + 1]));
            }
        }

        return arrivals;
    }

    /// <summary>
    /// The river a pool takes its shape from: the one that runs into it. A pool is a widening
    /// of the river it sits on, so it is never authored separately — the rim width and the
    /// depths come from whichever river arrives, and the two always mate.
    /// </summary>
    public string PoolRiverName(DesignerPool pool)
    {
        var arrivals = PathsAtPool(pool);
        return arrivals.Count > 0 ? arrivals[0].path.riverName : null;
    }

    /// <summary>
    /// Shape for a pool, falling back to the default when it does not override it.
    ///
    /// The three numbers stay on the pool itself whether it overrides or not, so the ones it
    /// was last authored with are still there to come back to when the override goes back on.
    /// </summary>
    public PoolShape PoolShapeFor(DesignerPool pool)
    {
        if (pool == null) return defaultPoolShape;
        if (!pool.overrideShape) return defaultPoolShape;

        return new PoolShape
        {
            poolRadius   = pool.poolRadius,
            islandRadius = pool.islandRadius,
            floorDepth   = pool.floorDepth,
        };
    }

    /// <summary>Writes a shape back onto a pool, so an override starts from what it had.</summary>
    public static void ApplyPoolShape(DesignerPool pool, PoolShape shape)
    {
        if (pool == null || shape == null) return;
        pool.poolRadius   = shape.poolRadius;
        pool.islandRadius = shape.islandRadius;
        pool.floorDepth   = shape.floorDepth;
    }

    /// <summary>The main river — the trunk every other river hangs off.</summary>
    public DesignerPath MainRiver()
        => paths.Find(p => p != null && p.segmentType == SegmentType.MainRiver)
        ?? paths.Find(p => p != null && p.segmentId == "MainRiver");

    /// <summary>
    /// Where the boat is put down on a save that has never seen the map: the head of the main
    /// river, or the water of the pool that head sits in when it has one.
    ///
    /// The pool has to be answered for here rather than left to the river's own curve. A river
    /// meeting a pool is cut off outside that pool's rim, so the head of the curve stands out
    /// on the river with the pool still ahead of it — put down there, the boat starts beside
    /// the pool rather than on it.
    ///
    /// <paramref name="inPool"/> says which of the two came back, so a caller that only wants
    /// to know about the pool can leave the river to the spline it already reads.
    /// </summary>
    public bool TryGetBoatStart(out Vector3 position, out Vector3 forward, out bool inPool)
    {
        bool found = TryGetBoatStartUnturned(out position, out forward, out inPool);
        // Turned by the Facing Direction the start was given.
        if (found) forward = Quaternion.Euler(0f, boatStartFacing, 0f) * forward;
        return found;
    }

    bool TryGetBoatStartUnturned(out Vector3 position, out Vector3 forward, out bool inPool)
    {
        position = Vector3.zero;
        forward  = Vector3.forward;
        inPool   = false;

        // Put down anywhere on a lake's water, when that is where it was set.
        var startLake = boatStartOnLake ? LakeAt(boatStartLakePosition) : null;
        if (startLake != null)
        {
            inPool = true;
            return LakePose(startLake, boatStartLakePosition, boatStartLakeForward, out position, out forward);
        }

        if (!TryGetBoatStartNode(out string startId, out string aheadId)) return false;

        return TryGetBoatPose(startId, aheadId, out position, out forward, out inPool);
    }

    /// <summary>
    /// Where the boat is put down standing on <paramref name="nodeId"/>, facing the way
    /// <see cref="TryGetBoatStartNode"/> would face it there — the playtest start. False when
    /// that node no longer stands on a river.
    /// </summary>
    public bool TryGetBoatPoseAtNode(string nodeId, out Vector3 position, out Vector3 forward, out bool inPool)
    {
        position = Vector3.zero;
        forward  = Vector3.forward;
        inPool   = false;

        // The playtest boat put down anywhere on a lake.
        if (nodeId == PlaytestLakeMarker)
        {
            var playLake = playtestBoatOnLake ? LakeAt(playtestLakePosition) : null;
            if (playLake == null) return false;
            inPool = true;
            return LakePose(playLake, playtestLakePosition, playtestLakeForward, out position, out forward);
        }

        if (!TryGetNodeAhead(nodeId, out string aheadId)) return false;

        return TryGetBoatPose(nodeId, aheadId, out position, out forward, out inPool);
    }

    /// <summary>Whether a playtest start node has been set and still stands on a river — or the
    /// playtest boat stands on a lake.</summary>
    public bool HasPlaytestBoatNode => playtestBoatOnLake
        ? LakeAt(playtestLakePosition) != null
        : TryGetNodeAhead(playtestBoatNodeId, out _);

    // The boat on startId facing aheadId, or on the water of the pool startId sits in.
    bool TryGetBoatPose(string startId, string aheadId, out Vector3 position, out Vector3 forward, out bool inPool)
    {
        position = Vector3.zero;
        forward  = Vector3.forward;
        inPool   = false;

        var head = nodes.Find(n => n != null && n.id == startId);
        if (head == null) return false;

        position = head.worldPosition;

        // Facing the way the river runs from here, which is the way the boat sets off.
        Vector3 dir = NodeWorldPosition(aheadId) - position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 1e-6f) forward = dir.normalized;

        var pool = PoolAt(startId);
        if (pool == null) return true;

        inPool = true;

        // An open bowl is started in the middle of. One with a plinth has no middle to sit in,
        // so the boat waits on the ring it would travel, at the mouth its river leaves by.
        var   shape = PoolShapeFor(pool);
        float ring  = RiverMeshBuilder.PoolChannelRadius(shape.poolRadius, shape.islandRadius);
        if (ring > 0.001f) position += forward * ring;

        return true;
    }

    /// <summary>Whether a start node has been set by hand and still stands on a river.</summary>
    public bool HasBoatStartNode
        => !string.IsNullOrEmpty(boatStartNodeId) &&
           paths.Exists(p => p != null && p.nodeIds.Count >= 2 && p.nodeIds.Contains(boatStartNodeId));

    /// <summary>
    /// The node the boat starts on and the one it faces. The hand-set start node when there is
    /// one, otherwise the head of the main river.
    ///
    /// A hand-set node faces the next node along the first river it stands on — the main river
    /// if it is on it — or back along that river when it is the last node there.
    /// </summary>
    public bool TryGetBoatStartNode(out string startId, out string aheadId)
    {
        startId = null;
        aheadId = null;

        if (TryGetNodeAhead(boatStartNodeId, out aheadId))
        {
            startId = boatStartNodeId;
            return true;
        }

        var river = MainRiver();
        if (river == null || river.nodeIds.Count < 2) return false;

        startId = river.nodeIds[0];
        aheadId = river.nodeIds[1];
        return true;
    }

    /// <summary>
    /// The node a boat standing on <paramref name="nodeId"/> faces: the next node along the first
    /// river it stands on — the main river if it is on it — or back along that river when it is
    /// the last node there. False when the node stands on no river.
    /// </summary>
    public bool TryGetNodeAhead(string nodeId, out string aheadId)
    {
        aheadId = null;
        if (string.IsNullOrEmpty(nodeId)) return false;

        var main = MainRiver();
        var on   = main != null && main.nodeIds.Count >= 2 && main.nodeIds.Contains(nodeId)
            ? main
            : paths.Find(p => p != null && p.nodeIds.Count >= 2 && p.nodeIds.Contains(nodeId));
        if (on == null) return false;

        int i   = on.nodeIds.IndexOf(nodeId);
        aheadId = i < on.nodeIds.Count - 1 ? on.nodeIds[i + 1] : on.nodeIds[i - 1];
        return true;
    }

    /// <summary>
    /// Archway shape for an arena, falling back to the default when it does not override it.
    ///
    /// Still unresolved — the width and thickness it inherits from the river, and the depth it
    /// inherits from the wall, are settled by <see cref="ArenaArchwayProfile.Resolve"/> at the
    /// point of building, where the river arriving at that particular entrance is known.
    /// </summary>
    public ArenaArchwayProfile ArchwayFor(DesignerArena arena)
    {
        if (arena == null) return defaultArchway;
        return (arena.overrideArchway ? arena.archwayProfile : defaultArchway) ?? defaultArchway;
    }

    /// <summary>
    /// Door shape for an arena, falling back to the default when it does not override it.
    ///
    /// Still unresolved — the height and base width it inherits from the arch it stands in are
    /// settled by <see cref="ArenaDoorProfile.Resolve"/> at the point of building, where the
    /// arch at that particular entrance is known.
    /// </summary>
    public ArenaDoorProfile DoorFor(DesignerArena arena)
    {
        if (arena == null) return defaultDoor;
        return (arena.overrideDoor ? arena.doorProfile : defaultDoor) ?? defaultDoor;
    }

    /// <summary>
    /// How far the water surface sits below the rim top. 0 when no water is generated, so the
    /// rim top is the surface and everything is measured from there either way.
    /// </summary>
    public float WaterSurfaceDrop => waterFilled ? waterLevel : 0f;

    /// <summary>
    /// Total height of a run, rim top down to its underside. A run is built from its rim top and
    /// a wall from the water surface, so the run takes the water level on top of
    /// <see cref="generatedDrop"/> and the two undersides land at the same height.
    /// </summary>
    public float RunDepth => Mathf.Max(0.001f, generatedDrop + WaterSurfaceDrop);

    /// <summary>
    /// The wall shape an arena is authored against, exactly as written — no radius settled.
    /// A radius of 0 here means the arena was never given one, which is what tells the designer
    /// to keep whatever size the arena already carries.
    ///
    /// The drop is not authored here at all: it is stamped from <see cref="generatedDrop"/>, so
    /// a wall ends at the same height as every other generated piece.
    /// </summary>
    public ArenaWallProfile ArenaWallShapeOf(DesignerArena arena)
    {
        var shape = (arena == null || !arena.overrideWall ? defaultArenaWall : arena.wallProfile)
                 ?? defaultArenaWall;
        shape.drop = generatedDrop;
        return shape;
    }

    /// <summary>
    /// Wall shape for an arena, falling back to the default when it does not override it.
    ///
    /// A radius of 0 means "the radius this arena already carries" — arenas were sized before
    /// the wall had a shape of its own, and that size is still what the entrance nodes orbit.
    /// </summary>
    public ArenaWallProfile ArenaWallFor(DesignerArena arena)
    {
        var shape = ArenaWallShapeOf(arena);
        if (shape == null) return defaultArenaWall;

        if (shape.radius > 0.05f) return shape;

        var settled = shape.Clone();
        settled.radius = arena.arenaRadius > 0.05f ? arena.arenaRadius : 10f;
        return settled;
    }

    /// <summary>
    /// The arena an entrance node belongs to — its primary node or any of the secondary
    /// entrances orbiting it — or null when the node is not an arena entrance at all.
    /// </summary>
    public DesignerArena ArenaAtEntrance(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId)) return null;
        return arenas.Find(a => a != null &&
            (a.nodeId == nodeId ||
             (a.secondaryEntrances != null &&
              a.secondaryEntrances.Exists(e => e != null && e.nodeId == nodeId))));
    }

    /// <summary>
    /// How far the river arriving at one entrance pushes into the arena past the wall's inner
    /// face. How much is wanted varies from arena to arena and from one side of an arena to
    /// another, so any entrance can be given its own number; the rest follow
    /// <see cref="arenaRunOverlap"/>.
    /// </summary>
    public float RunOverlapFor(DesignerArena arena, string entranceNodeId)
    {
        if (arena == null) return arenaRunOverlap;

        if (arena.nodeId == entranceNodeId)
            return arena.overrideRunOverlap ? arena.runOverlap : arenaRunOverlap;

        var entrance = arena.secondaryEntrances?.Find(e => e != null && e.nodeId == entranceNodeId);
        if (entrance != null)
            return entrance.overrideRunOverlap ? entrance.runOverlap : arenaRunOverlap;

        return arenaRunOverlap;
    }

    /// <summary>
    /// Where one entrance's door stands inside its archway. Every entrance carries its own;
    /// <see cref="defaultEntranceAlignment"/> is only a fallback for one that has none.
    /// The override flags are no longer read, and are kept only so saved data loads.
    /// </summary>
    public ArenaEntranceAlignment EntranceAlignmentFor(DesignerArena arena, string entranceNodeId)
    {
        if (arena == null) return defaultEntranceAlignment;

        if (arena.nodeId == entranceNodeId)
            return arena.entranceAlignment ?? defaultEntranceAlignment;

        var entrance = arena.secondaryEntrances?.Find(e => e != null && e.nodeId == entranceNodeId);
        if (entrance != null)
            return entrance.alignment ?? defaultEntranceAlignment;

        return defaultEntranceAlignment;
    }

    /// <summary>
    /// How far out past one door the boat appears when the player leaves the level by it. Every
    /// door carries its own — the primary on the arena, the rest on their entrance.
    /// </summary>
    public float BoatSpawnDistanceFor(DesignerArena arena, string entranceNodeId)
    {
        if (arena == null) return 0f;
        if (arena.nodeId == entranceNodeId) return Mathf.Max(0f, arena.boatSpawnDistance);

        var entrance = arena.secondaryEntrances?.Find(e => e != null && e.nodeId == entranceNodeId);
        return entrance != null ? Mathf.Max(0f, entrance.boatSpawnDistance) : 0f;
    }

    /// <summary>
    /// Shape for a named river, falling back to the default when it has no entry of its own.
    ///
    /// The depth is not authored per river: it is stamped from <see cref="RunDepth"/>, so every
    /// run and every pool ends at the same height as the arena walls.
    /// </summary>
    public RiverProfile ProfileFor(string riverName)
    {
        if (defaultRiverProfile == null) defaultRiverProfile = new RiverProfile();

        var profile = defaultRiverProfile;
        if (!string.IsNullOrEmpty(riverName))
        {
            var match = riverProfiles.Find(p => p != null && p.riverName == riverName);
            if (match != null) profile = match;
        }

        profile.depth = RunDepth;
        return profile;
    }
}
