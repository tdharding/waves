using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-50)]
public class LevelSelectDataController : MonoBehaviour
{
    [Header("Cursor")]
    [SerializeField] private bool unlockCursor = true;
    [SerializeField] private bool showCursor = true;

    [Header("Collision Material")]
    [SerializeField] private Material collisionMaterial;

    [Header("Time")]
    [SerializeField] private float timeScale = 1f;

    [Header("Audio")]
    [SerializeField] private bool resumeAudio = true;

    [Header("Event System")]
    [SerializeField] private bool enforceEventSystem = true;

    [Header("Boat Position")]
    [SerializeField] private LevelSelectBoatControl boatControl;

    [Header("World Data")]
    [Tooltip("The world's designer data, which carries this world's fog switch and fog map, and " +
             "its aesthetic settings. Wired by the Level Designer's Scene Deploy panel. " +
             "Null means no fog and no look pushed.")]
    [SerializeField] private LevelSelectDesignerData designerData;

    /// <summary>The world this scene was built from, for editor tools that need to read it.</summary>
    public LevelSelectDesignerData DesignerData => designerData;


    void Awake()
    {
        LevelSelectionCache.CurrentWorldScene = SceneManager.GetActiveScene().name;

        if (boatControl == null)
            boatControl = FindObjectOfType<LevelSelectBoatControl>();

        ResetTime();
        ResetCursor();
        ResetAudio();
        EnsureEventSystem();
        RemoveUnlockedObstacles();
        ResetCollisionMaterial();
        WireBoatReferences();
        WireBoatHUD();
    }

    /// <summary>
    /// Publishes the world's look every frame. The aesthetic uniforms are bare globals with no
    /// material value behind them, so this cannot be a set-once call in Awake: a shader or
    /// material reimport drops them back to 0 and only a per-frame push brings them back.
    /// </summary>
    void Update()
    {
        if (designerData != null) designerData.ApplyAesthetics();
    }

    void Start()
    {
        RestoreBoatPosition();
        WireCameraFollowTarget();   // after RestoreBoatPosition so the camera locks on where the boat now is
        ApplyWorldFog();            // also after RestoreBoatPosition — the first fill lands around the boat
    }

    /// <summary>
    /// Hand this world's fog to the field, the same way a level hands over its own in
    /// LevelDataController.ApplyLevelFog: the map when fog is on, null when it is not, and no
    /// fallback behind either. Fog appearing where nobody put it is worse than no fog, because it
    /// looks like the map is working when it is not.
    ///
    /// In Start rather than Awake, and deliberately. This controller runs at -50 and the fog
    /// manager at 50, so every one of these statics would find a null instance in Awake and no-op
    /// without saying anything. By Start the manager exists — and so does the boat, which matters
    /// because handing over a map primes a burst of fog around wherever the boat is standing.
    ///
    /// Two things a level does not have to do, because a level select scene is not an arena:
    /// there is no BoatToWaterMaterial pushing _BoatWorldCenter out here, so the boat is named
    /// explicitly; and there is no arena width, so the sheet is sized to the landscape instead.
    /// </summary>
    void ApplyWorldFog()
    {
        // The boat first, and outside the data check. The field centres on it whether the map
        // comes from here or from what the scene was deployed with, and a field centred on world
        // zero paints its window in a corner of the map — which looks exactly like fog that is
        // switched off.
        var boatGo = GameObject.Find("LevelSelectBoat");
        if (boatGo != null) FogFieldManager.SetBoat(boatGo.transform);
        else Debug.LogWarning("[Fog] No LevelSelectBoat in the scene, so the fog field has nothing " +
                              "to centre on and will paint its window at world zero.");

        // No data wired is NOT the same as no fog authored, and the difference only shows up in a
        // build. This used to hand over a null map, which WIPED the map the Fog Field was deployed
        // with — a scene with a perfectly good rig shipped with no fog and nothing said why.
        // Left alone, the field runs on what the scene holds and primes itself on Start.
        if (designerData == null)
        {
            Debug.LogError("[Fog] LevelSelectDataController has no designer data, so this world's " +
                           "fog map cannot be handed over. Run Wire All in the Level Select " +
                           "Designer and save the scene. The fog field is left on the map it was " +
                           "deployed with.", this);
            return;
        }

        bool on = designerData.fogEnabled && designerData.fogMap != null;

        if (designerData.fogEnabled && designerData.fogMap == null)
            Debug.LogWarning($"[Fog] {designerData.name} has fog enabled but no Fog Map assigned, " +
                             $"so this world gets no fog. Assign one in the Level Select " +
                             $"Designer's Fog section.", designerData);

        // The sheet is static geometry covering the whole landscape, so it needs the landscape's
        // real span. Re-sent here as well as at deploy so resizing the tile family and pressing
        // play does not leave the sheet at the size it was deployed at.
        if (designerData.LandscapeSpan > 0f)
            FogFieldManager.SetArenaWidth(designerData.LandscapeSpan);

        FogFieldManager.SetEnabled(on);

        // ApplyArenaMap seeds density from the map's own numbers, so the order matters: enable
        // first, then hand over the map, and the density arrives with it.
        FogFieldManager.ApplyArenaMap(on ? designerData.fogMap : null);
    }

    void ResetCollisionMaterial()
{
    if (collisionMaterial == null) return;
    collisionMaterial.SetFloat(Shader.PropertyToID("_Factor"), 0f);
    collisionMaterial.SetVector(Shader.PropertyToID("_Offset"), Vector2.zero);
}

    /// <summary>
    /// Puts the boat back where the player left it.
    ///
    /// In order: the door it has just come in by from another level, out in front of the door
    /// that one leads to here. The door it has just come out of a level by, if that is the last
    /// thing written. Then where the boat actually got to in this level, if it has been anywhere
    /// here. Then the start — the hand-set start door or node, or the head of the main river.
    /// </summary>
    void RestoreBoatPosition()
    {
        if (boatControl == null)
        {
            Debug.LogWarning("LevelSelectDataController: No boatControl assigned.");
            return;
        }

#if UNITY_EDITOR
        if (TryPlaceAtPlaytestPosition()) return;
#endif

        string thisScene = gameObject.scene.name;

        if (TryPlaceAtArrivalDoor(thisScene)) return;

        if (GameProgressData.TryGetBoatDoor(out string doorLevelID, out int doorIndex))
        {
            if (LevelSelectArenaController.TryFindBoatExit(doorLevelID, doorIndex,
                                                           out Vector3 exitPos, out Quaternion exitRot))
            {
                boatControl.PlaceAt(exitPos, exitRot);
                Debug.Log($"LevelSelectDataController: Boat put out at door {doorIndex} of " +
                          $"'{doorLevelID}', {exitPos}.");
                return;
            }
            Debug.LogWarning($"LevelSelectDataController: No door {doorIndex} of '{doorLevelID}' " +
                             "with a boat exit in this scene (Generate in the Level Designer " +
                             "writes them) — falling back to where the boat went in.");
        }

        // Where it got to — in this level. A pose from another level means nothing here; one from
        // before levels were linked by doors names no level, and is taken as this one's.
        string poseScene = GameProgressData.GetBoatScene();
        if (GameProgressData.TryGetBoatPose(out Vector3 pose, out float heading) &&
            (string.IsNullOrEmpty(poseScene) || poseScene == thisScene))
        {
            boatControl.PlaceAt(pose, Quaternion.Euler(0f, heading, 0f));
            Debug.Log($"LevelSelectDataController: Boat restored to {pose}, heading {heading:F1}.");
            return;
        }

        // Started out of a door: at that door's boat exit, as if just come back through it,
        // turned by the start's Facing Direction.
        if (designerData != null && designerData.HasBoatStartDoor)
        {
            string startKey = !string.IsNullOrEmpty(designerData.boatStartDoorArena)
                ? LevelSelectDoors.ArenaKey(designerData.boatStartDoorArena, designerData.boatStartDoorEntrance)
                : LevelSelectDoors.WallKey(designerData.boatStartDoorWall, designerData.boatStartDoorWallNode);
            if (LevelSelectDoors.TryFindBoatExit(startKey, out Vector3 doorPos, out Quaternion doorRot))
            {
                doorRot = Quaternion.Euler(0f, designerData.boatStartFacing, 0f) * doorRot;
                boatControl.PlaceAt(doorPos, doorRot);
                Debug.Log($"LevelSelectDataController: Nothing saved here — boat placed at its start door, {doorPos}.");
                return;
            }
            Debug.LogWarning("LevelSelectDataController: The boat starts at a door, but that door has no boat " +
                             "exit in this scene (Generate in the Level Designer writes them) — falling back " +
                             "to the river start.");
        }

        // A main river that begins in a pool never has its head on the water the pool holds:
        // the run is cut off outside that pool's rim. The designer knows where the pool is, so
        // a boat that has never been anywhere is put straight on it.
        if (designerData != null &&
            designerData.TryGetBoatStart(out Vector3 startPos, out Vector3 startForward,
                                         out bool startInPool))
        {
            boatControl.PlaceAt(startPos, Quaternion.LookRotation(startForward, Vector3.up));
            Debug.Log($"LevelSelectDataController: Nothing saved here — boat placed at its start " +
                      $"(set node: {designerData.HasBoatStartNode}, in pool: {startInPool}), {startPos}.");
            return;
        }

        Debug.LogWarning("LevelSelectDataController: No saved place and no start node or main river — boat stays where the scene put it.");
    }

    /// <summary>
    /// Just come in by a door from another level: out in front of the door it leads to in this
    /// one, facing away from it — and that written down at once as where the boat is, so the save
    /// is in this level from here on. Read once and forgotten.
    /// </summary>
    bool TryPlaceAtArrivalDoor(string thisScene)
    {
        string scene = LevelSelectionCache.ArrivalScene;
        string door  = LevelSelectionCache.ArrivalDoorKey;
        LevelSelectionCache.ArrivalScene   = null;
        LevelSelectionCache.ArrivalDoorKey = null;
        if (string.IsNullOrEmpty(scene) || scene != thisScene) return false;

        if (!LevelSelectDoors.TryFindBoatExit(door, out Vector3 position, out Quaternion rotation))
        {
            Debug.LogWarning($"LevelSelectDataController: Came in by a door leading to '{door}', but this level has " +
                             "no such door with a boat exit (Generate in the Level Designer writes them) — " +
                             "falling back to the start.");
            return false;
        }

        boatControl.PlaceAt(position, rotation);
        GameProgressData.SaveBoatPose(position, rotation.eulerAngles.y, thisScene);
        Debug.Log($"LevelSelectDataController: Came in from another level — boat put out at door '{door}', {position}.");
        return true;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Set by the Level Select Designer's "Play From Playtest Position" just before it enters play
    /// mode: the node the boat starts on this once, ahead of anything the save says.
    /// </summary>
    public const string PlaytestBoatNodeKey = "LevelSelectDesigner_PlaytestBoatNode";

    /// <summary>
    /// The designer's playtest start, read once and forgotten — so coming back out of a level in
    /// the same play puts the boat where the save says, as usual. The save itself is not touched.
    /// </summary>
    bool TryPlaceAtPlaytestPosition()
    {
        string nodeId = UnityEditor.SessionState.GetString(PlaytestBoatNodeKey, "");
        if (string.IsNullOrEmpty(nodeId)) return false;
        UnityEditor.SessionState.EraseString(PlaytestBoatNodeKey);

        if (designerData == null ||
            !designerData.TryGetBoatPoseAtNode(nodeId, out Vector3 pos, out Vector3 forward, out bool inPool))
        {
            Debug.LogWarning($"LevelSelectDataController: Playtest node '{nodeId}' is not on a river " +
                             "in this world's designer data — starting from the save instead.");
            return false;
        }

        boatControl.PlaceAt(pos, Quaternion.LookRotation(forward, Vector3.up));
        Debug.Log($"LevelSelectDataController: Playtest — boat placed at node '{nodeId}' " +
                  $"(in pool: {inPool}), {pos}.");
        return true;
    }
#endif

    void ResetTime()
    {
        Time.timeScale = timeScale;
    }

    void ResetCursor()
    {
        if (!unlockCursor) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = showCursor;
    }

    void ResetAudio()
    {
        if (!resumeAudio) return;
        AudioListener.pause = false;
    }

    void EnsureEventSystem()
    {
        if (!enforceEventSystem) return;
        if (EventSystem.current != null) return;

        GameObject es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();

#if ENABLE_INPUT_SYSTEM
        es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        es.AddComponent<StandaloneInputModule>();
#endif
    }

    void WireBoatHUD()
    {
        var hud = FindObjectOfType<BoatHUD>();
        if (hud == null) return;

        var boat = GameObject.Find("LevelSelectBoat");
        if (boat == null) return;

        hud.SetBoatTransform(boat.transform);
        Debug.Log("[LevelSelectDataController] BoatHUD wired to LevelSelectBoat.");
    }

    void WireBoatReferences()
    {
        if (boatControl == null) return;

        var boatGo = GameObject.Find("LevelSelectBoat");
        if (boatGo == null) return;

        // The body has to be on the boat itself, not on something hanging off it: the camera,
        // the map and every trigger read the boat's own transform, and a body on a child would
        // drive the child away and leave all of them looking at a boat that never moved.
        var body = boatGo.GetComponent<Rigidbody>();
        if (body == null)
        {
            var onChild = boatGo.GetComponentInChildren<Rigidbody>();
            if (onChild != null)
                Debug.LogError($"[LevelSelectDataController] LevelSelectBoat's Rigidbody is on " +
                               $"'{onChild.name}', not on the boat itself. Move the Rigidbody and " +
                               $"its collider up onto LevelSelectBoat, and give it the BoatPrefab " +
                               $"tag, or the boat will not move.", onChild);
            else
                Debug.LogError("[LevelSelectDataController] LevelSelectBoat has no Rigidbody — " +
                               "it cannot be driven, and the banks cannot stop it.", boatGo);
        }

        // The Lean the hull sits under, as the designer's Player Boat deploy builds it.
        Transform meshTransform = boatGo.transform.Find(LevelSelectBoatControl.LeanName);
        if (meshTransform == null)
            Debug.LogError($"[LevelSelectDataController] LevelSelectBoat has no '{LevelSelectBoatControl.LeanName}' " +
                           "child — the hull won't lean. Press Deploy on the designer's Player Boat row " +
                           "to rebuild the boat.", boatGo);

        boatControl.WireBoatReferences(boatGo.transform, body, meshTransform);
        Debug.Log("[LevelSelectDataController] Boat references wired from PlayerBoat.");
    }

    void WireCameraFollowTarget()
    {
        var camController = FindObjectOfType<LevelSelectCameraController>();
        if (camController == null)
        {
            Debug.LogWarning("[LevelSelectDataController] WireCameraFollowTarget: No LevelSelectCameraController found in scene.");
            return;
        }
        if (camController.cam == null)
        {
            Debug.LogWarning("[LevelSelectDataController] WireCameraFollowTarget: CameraController found but 'cam' (CinemachineCamera) is null.");
            return;
        }

        Transform followTarget = GameObject.Find("LevelSelectBoat")?.transform;
        if (followTarget != null)
        {
            Debug.Log($"[LevelSelectDataController] WireCameraFollowTarget: found boat at {followTarget.position}, calling SetFollowTarget.");
            camController.SetFollowTarget(followTarget);
        }
        else
        {
            Debug.LogWarning("[LevelSelectDataController] WireCameraFollowTarget: No GameObject named 'LevelSelectBoat' found in scene.");
        }
    }

    void RemoveUnlockedObstacles()
    {
        LevelSelectPathObstacleObject[] obstacles =
            FindObjectsOfType<LevelSelectPathObstacleObject>();

        foreach (var obstacle in obstacles)
        {
            if (GameProgressData.IsUnlocked(obstacle.obstacleID))
            {
                Debug.Log($"Removing unlocked obstacle: {obstacle.obstacleID}");
                Destroy(obstacle.gameObject);
            }
        }
    }
}