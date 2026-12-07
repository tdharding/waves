using UnityEngine;

/// <summary>
/// Starts an interior level — the interior scenes' own start-up, in place of the grid levels'
/// LevelDataController. There is no GridData and no LevelSpawner: the Interior Designer has already
/// baked the level into the scene, and its <see cref="InteriorLevel"/> says where the water, the
/// whirlpools and the boat's start are.
///
/// At the start of play it lays the wave plane over the interior, plays the level's wave preset,
/// starts the whirlpools, puts the boat at its start and hands over to the boat, camera and UI.
/// Every frame it pushes the stone's look (Level Select's stone shading and light), so the walls and
/// pieces shade as they do outside.
///
/// It is also what the boat, fishing, the catapult and the rest ask for the water and the boat
/// (<see cref="LevelScene"/>), so they work here exactly as they do in a grid level.
///
/// The references are the same ones LevelDataController takes: right-click the component >
/// Copy References From Level Data Controller fills them from one in the open scene.
/// </summary>
public class InteriorDataController : MonoBehaviour, ILevelScene
{
    [Header("Level")]
    [Tooltip("The interior as GENERATE baked it. Found in the scene when left empty.")]
    [SerializeField] private InteriorLevel level;

    [Header("Wave System")]
    [SerializeField] private WaveMaterialController waveController;
    [SerializeField] private GameObject wavePlaneObject;
    [SerializeField] private Transform  sonarGridParent;

    [Header("Gameplay Camera")]
    [SerializeField] private GameObject     gameplayFollowCamera;
    [SerializeField] private BoatCameraZoom zoomController;

    [Header("Gameplay Boat")]
    [SerializeField] private GameObject   gameplayBoat;
    [SerializeField] private BoatMovement boatMovement;
    [SerializeField] private BoatVisual   boatVisual;
    [SerializeField] private float        gameplayExtraYOffset = 0.05f;

    [Header("UI")]
    [SerializeField] private UIOverlayCameraController uiOverlay;
    [SerializeField] private SteeringWheelControllerV2 steeringWheel;
    [SerializeField] private GameObject mapUI;
    [SerializeField] private GameObject skipInstructionUI;

    [Header("Sonar")]
    [SerializeField] private SonarController sonarController;

    [Header("Fishing")]
    [SerializeField] private FishingController fishingController;
    [SerializeField] private bool enableVideoPlayback = true;

    private WavePreset _activePresetOverride;

    // ─────────────────────────────────────────────
    // ENTRY
    // ─────────────────────────────────────────────

    private void Awake()
    {
        LevelScene.Current = this;
        if (level == null) level = FindAnyObjectByType<InteriorLevel>();
    }

    private void Start()
    {
        if (level == null)
        {
            Debug.LogError("[InteriorDataController] No InteriorLevel in the scene — GENERATE the interior " +
                           "in the Internal Environment Designer first.", this);
            return;
        }

        SetUpWater();
        SetUpWhirlpools();

        // An interior has no fog yet. Handed over regardless, so the last level's fog is cleared.
        FogFieldManager.SetEnabled(false);
        FogFieldManager.ApplyArenaMap(null);

        BeginGameplay();
    }

    /// <summary>The stone's look, every frame — bare shader globals that a reimport drops back to 0.</summary>
    private void Update()
    {
        PushStoneLook(level != null ? level.structurePreset : null);
    }

    static readonly int BoatLightCentreId = Shader.PropertyToID("_LevelSelectBoatPosition");
    static readonly int BoatLightSoulId   = Shader.PropertyToID("_LevelSelectBoatLightCentre");

    /// <summary>
    /// Where the boat's light on the stone is centred — the job LevelSelectBoatToShaders does on the
    /// map, which can't run here (it needs the map's boat). In LateUpdate so the boat has finished
    /// moving for the frame.
    /// </summary>
    private void LateUpdate()
    {
        if (gameplayBoat != null && gameplayBoat.activeInHierarchy)
        {
            Vector3 at = gameplayBoat.transform.position;
            Shader.SetGlobalVector(BoatLightCentreId, at);
            // The light's own centre (on the map, the soul's) — here simply the boat, fully lit.
            Shader.SetGlobalVector(BoatLightSoulId, new Vector4(at.x, at.y, at.z, 1f));
        }
    }

    /// <summary>
    /// Level Select's stone shading and light, as an interior's pieces take them. The water is the
    /// pieces' rim top, so the waterline band sits on the water. Also used by the Interior Designer
    /// while it is open, so the scene shows the stone as the game will.
    /// </summary>
    public static void PushStoneLook(LevelSelectRiverStructurePreset preset)
    {
        RiverRunShadingSettings.Push(preset != null ? preset.runShading : null);
        RiverRunShadingSettings.PushWaterDepth(0f);
        LevelSelectLight.Push();
    }

    // ─────────────────────────────────────────────
    // WATER
    // ─────────────────────────────────────────────

    private void SetUpWater()
    {
        level.ApplyWater(wavePlaneObject);

        if (sonarGridParent != null)
        {
            sonarGridParent.position = new Vector3(level.waterCentre.x, level.waterlineY, level.waterCentre.y);
            level.SetWaterMask(GetSonarGridMaterial(), "_ArenaRadius");
        }

        if (wavePlaneObject != null) wavePlaneObject.SetActive(true);

        if (waveController != null && level.wavePreset != null)
        {
            waveController.ApplyPresetInstant(level.wavePreset);
            waveController.ApplySoulFishMaskSettings();
        }
    }

    private void SetUpWhirlpools()
    {
        var manager = FindAnyObjectByType<WhirlpoolManager>();
        if (manager == null) return;

        if (wavePlaneObject != null) manager.wavePlaneTransform = wavePlaneObject.transform;
        if (level.whirlpools != null) manager.whirlpoolHandlesParent = level.whirlpools;
        manager.globalDepth = level.whirlpoolDepth;
        manager.globalSwirl = level.whirlpoolSwirl;
    }

    // ─────────────────────────────────────────────
    // GAMEPLAY
    // ─────────────────────────────────────────────

    private void BeginGameplay()
    {
        if (gameplayFollowCamera != null) gameplayFollowCamera.SetActive(true);

        if (zoomController != null)
        {
            zoomController.defaultFOV = level.cameraProfile != null ? level.cameraProfile.fieldOfView : 7f;
            zoomController.ResetToDefaultFOV();
        }

        if (CameraController.Instance != null)
        {
            CameraController.Instance.ApplyProfile(level.cameraProfile);

            GameObject centre = GameObject.FindGameObjectWithTag("LevelCenter");
            if (gameplayBoat != null)
                CameraController.Instance.SetTargets(centre != null ? centre.transform : level.transform,
                                                     gameplayBoat.transform);
        }

        if (boatVisual != null) boatVisual.extraYOffset = gameplayExtraYOffset;

        uiOverlay?.ShowUI();
        steeringWheel?.EnableWheel();

        // The map is drawn from a grid level's data; an interior has none to give it yet.
        mapUI?.SetActive(false);

        if (gameplayBoat == null) return;

        gameplayBoat.transform.position = level.BoatStartPosition(gameplayBoat.transform.position.y);
        gameplayBoat.transform.rotation = level.BoatStartRotation;
        gameplayBoat.SetActive(true);

        sonarController?.SetBoat(gameplayBoat.transform);
        FindAnyObjectByType<BoatHUD>()?.SetBoatTransform(gameplayBoat.transform);
        gameplayBoat.GetComponent<BoatStartupCoordinator>()?.BeginStartup();
    }

    // ─────────────────────────────────────────────
    // WHAT THE GAME'S SCRIPTS ASK FOR
    // ─────────────────────────────────────────────

    public Transform GetWaveTransform() => wavePlaneObject != null ? wavePlaneObject.transform : null;

    public Material GetWaveMaterial()
    {
        var rend = wavePlaneObject != null ? wavePlaneObject.GetComponent<Renderer>() : null;
        return rend != null ? rend.sharedMaterial : null;
    }

    public Transform GetSonarGridParent() => sonarGridParent;

    public Material GetSonarGridMaterial()
    {
        if (sonarGridParent == null) return null;
        var sonarGen = sonarGridParent.GetComponentInChildren<SonarPlaneGenerator>(true);
        return sonarGen != null && sonarGen.GridType != null ? sonarGen.GridType.planeMaterial : null;
    }

    public Transform    GetBoatRoot()     => gameplayBoat != null ? gameplayBoat.transform : null;
    public BoatMovement GetBoatMovement() => boatMovement;

    public FishingController FishingController => fishingController;
    public bool EnableVideoPlayback => enableVideoPlayback;

    public float GetArenaRadius() => level != null ? level.waterRadius : 0f;

    public Vector3 GetArenaCentre()
        => level != null ? new Vector3(level.waterCentre.x, 0f, level.waterCentre.y) : Vector3.zero;

    public void SetActiveWavePreset(WavePreset preset) => _activePresetOverride = preset;

    public WavePreset GetActiveWavePreset()
        => _activePresetOverride != null ? _activePresetOverride : level != null ? level.wavePreset : null;

    public void ShowSkipInstruction() => skipInstructionUI?.SetActive(true);
    public void HideSkipInstruction() => skipInstructionUI?.SetActive(false);

    // ─────────────────────────────────────────────
    // SETTING UP AN INTERIOR SCENE
    // ─────────────────────────────────────────────

#if UNITY_EDITOR
    private static readonly string[] SharedReferences =
    {
        "waveController", "wavePlaneObject", "sonarGridParent",
        "gameplayFollowCamera", "zoomController",
        "gameplayBoat", "boatMovement", "boatVisual", "gameplayExtraYOffset",
        "uiOverlay", "steeringWheel", "mapUI", "skipInstructionUI",
        "sonarController", "fishingController", "enableVideoPlayback",
    };

    /// <summary>
    /// Takes every reference this shares with a LevelDataController in the open scene — for an
    /// interior scene made from a copy of a grid level scene, before its LevelDataController and
    /// LevelSpawner are removed.
    /// </summary>
    [ContextMenu("Wire References From Scene")]
    private void WireReferencesFromSceneMenu() => WireReferencesFromScene();

    /// <summary>
    /// Fills this controller's EMPTY references from the one object of each kind the scene holds —
    /// the interior, the water, the boat, the camera zoom, the UI, sonar and fishing. Anything already
    /// set is left alone. The follow camera, map UI, skip instruction and sonar grid parent can't be
    /// told apart by kind, so they are left to set by hand. Right-click the component to use it (on the
    /// interior template, so every new interior's scene arrives wired), or the Interior Designer's
    /// Scene Deploy > Wire Controller References. Returns how many it filled.
    /// </summary>
    public int WireReferencesFromScene()
    {
        var so     = new UnityEditor.SerializedObject(this);
        int filled = 0;

        void Fill(string name, Object found)
        {
            var p = so.FindProperty(name);
            if (p == null || p.objectReferenceValue != null || found == null) return;
            p.objectReferenceValue = found;
            filled++;
        }

        T Find<T>() where T : Object => FindAnyObjectByType<T>(FindObjectsInactive.Include);

        Fill("level",             Find<InteriorLevel>());
        Fill("waveController",    Find<WaveMaterialController>());
        var wave = Find<WaveMeshGenerator>();
        Fill("wavePlaneObject",   wave != null ? wave.gameObject : null);
        Fill("zoomController",    Find<BoatCameraZoom>());
        var boat = Find<BoatStartupCoordinator>();   // on the boat's own root, which play switches on
        Fill("gameplayBoat",      boat != null ? boat.gameObject : null);
        Fill("boatMovement",      Find<BoatMovement>());
        Fill("boatVisual",        Find<BoatVisual>());
        Fill("uiOverlay",         Find<UIOverlayCameraController>());
        Fill("steeringWheel",     Find<SteeringWheelControllerV2>());
        Fill("sonarController",   Find<SonarController>());
        Fill("fishingController", Find<FishingController>());

        so.ApplyModifiedProperties();   // undoable
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"[InteriorDataController] Wired {filled} empty reference(s) from the scene. Set Gameplay Follow Camera, " +
                  "Map UI, Skip Instruction UI and Sonar Grid Parent by hand.", this);
        return filled;
    }

    [ContextMenu("Copy References From Level Data Controller")]
    private void CopyReferencesFromLevelDataController()
    {
        var source = FindAnyObjectByType<LevelDataController>(FindObjectsInactive.Include);
        if (source == null)
        {
            Debug.LogWarning("[InteriorDataController] No LevelDataController in the open scene to copy from.", this);
            return;
        }

        var from = new UnityEditor.SerializedObject(source);
        var to   = new UnityEditor.SerializedObject(this);
        foreach (var name in SharedReferences)
        {
            var a = from.FindProperty(name);
            var b = to.FindProperty(name);
            if (a == null || b == null || a.propertyType != b.propertyType) continue;
            to.CopyFromSerializedProperty(a);
        }
        to.ApplyModifiedProperties();
        Debug.Log($"[InteriorDataController] Copied references from '{source.name}'.", this);
    }
#endif
}
