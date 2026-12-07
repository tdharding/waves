using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR

/// <summary>
/// The toolbar's New: a new level that starts as LevelSelectWorld2's norm, with nothing drawn yet.
///
/// • Scene — a blank scene holding World2's working parts, moved across from a copy of World2
///   opened alongside (World2's own file is never saved, so it is untouched): the script objects,
///   the boat, the cameras, the canvas and the EventSystem. World2's render and lighting settings
///   come with it. The opening shots and the Camera Sequence's shots are cleared (Clear Cameras).
/// • Data — World2's data with every setting kept and everything drawn cleared: rivers, nodes,
///   pools, lakes, arenas, walls, spikes, fog zones, soul routes and the rest. Painted maps start
///   empty (no Landscape Maps preset) so painting here can never reach World2's.
/// • Presets — the main tuners' presets (water, structure, landscape, sky, effects, boat control,
///   fog map, lighting) are
///   copied with the level's name in front, and the level wears the copies.
///
/// Then the scene is wired to the new data (Auto-Find + Wire All), and the open main tuners
/// switch to the new presets.
/// </summary>
public partial class LevelDesigner
{
    private const string TemplateDataPath = DataDir + "/LevelSelectWorld2Data.asset";
    private const string NewLevelLog      = "[NewLevel]";

    // World2's scene roots a level needs to run. Everything else in World2 is built by GENERATE
    // from the data, or is World2's own content.
    private static readonly string[] EssentialRoots =
        { "LEVELSELECT_SCRIPTS", "SCRIPTS2", "CAMERA", "LevelSelectCamera", "CANVAS", "EventSystem", "PlayerBoat" };

    private void CreateNewDataAsset()
    {
        var template = AssetDatabase.LoadAssetAtPath<LevelSelectDesignerData>(TemplateDataPath);
        if (template == null || string.IsNullOrEmpty(template.targetScenePath) ||
            !System.IO.File.Exists(template.targetScenePath))
        {
            EditorUtility.DisplayDialog("New Level",
                $"New starts from LevelSelectWorld2, but its data ({TemplateDataPath}) or its scene could not be found.",
                "OK");
            return;
        }

        string dataPath = EditorUtility.SaveFilePanelInProject(
            "New Level", "NewLevelData", "asset",
            "Name the new level's data asset. The scene and presets are named from it (a trailing \"Data\" is dropped).",
            DataDir);
        if (string.IsNullOrEmpty(dataPath)) return;

        string baseName  = System.IO.Path.GetFileNameWithoutExtension(dataPath);
        string levelName = baseName.EndsWith("Data") && baseName.Length > 4 ? baseName.Substring(0, baseName.Length - 4) : baseName;
        string scenePath = $"{ScenesDir}/{levelName}.unity";

        if (AssetDatabase.LoadAssetAtPath<Object>(dataPath) != null || System.IO.File.Exists(scenePath))
        {
            EditorUtility.DisplayDialog("New Level",
                $"'{levelName}' already exists ({(System.IO.File.Exists(scenePath) ? scenePath : dataPath)}). " +
                "Pick another name — New never overwrites a level.", "OK");
            return;
        }

        // World2's unsaved edits: saved first, so the new level starts from them, or left behind.
        if (hasUnsavedChanges)
        {
            int pick = EditorUtility.DisplayDialogComplex("New Level",
                $"{(_sourceData != null ? _sourceData.name : "This level")} has unsaved changes. Save them first?",
                "Save", "Cancel", "Don't Save");
            if (pick == 1) return;
            if (pick == 0) SaveChanges();
            hasUnsavedChanges = false;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Debug.Log($"{NewLevelLog} Making '{levelName}' from {template.name} ({template.targetScenePath}).");
        try
        {
            MakeNewLevel(template, levelName, dataPath, scenePath);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"{NewLevelLog} Stopped part way: {e.Message}. Anything already made for '{levelName}' " +
                           "is listed above in [NewLevel] lines; World2's files were not changed.");
            Debug.LogException(e);
        }
    }

    private void MakeNewLevel(LevelSelectDesignerData template, string levelName, string dataPath, string scenePath)
    {
        // World2 has never named its lighting preset (the Lighting tuner kept it in its own row);
        // record that one on World2 so the tuner goes back to it when World2 is picked again.
        var templateLighting = template.lightingPreset != null ? template.lightingPreset : LightingTunerRowPreset();
        if (template.lightingPreset == null && templateLighting != null)
        {
            template.lightingPreset = templateLighting;
            EditorUtility.SetDirty(template);
            AssetDatabase.SaveAssetIfDirty(template);
            if (_sourceData == template && _data != null) _data.lightingPreset = templateLighting;
            Debug.Log($"{NewLevelLog} {template.name} now names its lighting preset: '{templateLighting.name}' " +
                      "(the Lighting tuner's Active Preset).");
        }

        // ── Presets: level-named copies ──
        var made = new List<string>();
        var remap = new Dictionary<Object, Object>();
        T Copy<T>(T source, string folder) where T : ScriptableObject
        {
            var copy = CopyPresetForLevel(source, levelName, folder, made);
            if (copy != null) remap[source] = copy;
            return copy;
        }

        var water     = Copy(template.waterPreset,     LevelSelectRiverPresetLibrary.WaterFolder);
        var structure = Copy(template.structurePreset, LevelSelectRiverPresetLibrary.StructureFolder);
        var landscape = Copy(template.landscapePreset, LevelSelectRiverPresetLibrary.LandscapeFolder);
        var sky       = Copy(template.skyboxPreset,    SkyboxGeneratorWindow.Folder);
        var effects   = Copy(template.effectsPreset,   LevelSelectRiverPresetLibrary.EffectsFolder);
        var boat      = Copy(template.boatControlPreset, LevelSelectBoatControlTuner.Folder);
        var sonar     = Copy(template.sonarPreset,     LevelSelectSonarTuner.Folder);
        var fog       = Copy(template.fogMap,          FogMapPicker.Folder);

        // ── Data: World2's settings, nothing drawn ──
        var data = Object.Instantiate(template);
        data.hideFlags       = HideFlags.None;
        ClearDrawnContent(data);
        data.waterPreset     = water;
        data.structurePreset = structure;
        data.landscapePreset = landscape;
        data.skyboxPreset    = sky;
        data.effectsPreset   = effects;
        data.boatControlPreset = boat;
        data.sonarPreset     = sonar;
        data.fogMap          = fog;
        data.lightingPreset  = null;   // made from the scene's light below
        data.targetScenePath = scenePath;
        SeedMainRiverStartNode(data);

        AssetDatabase.CreateAsset(data, dataPath);
        AssetDatabase.SaveAssets();
        remap[template] = data;
        Debug.Log($"{NewLevelLog} Data → {dataPath} (World2's settings, drawn content cleared, main river stub seeded).");

        // ── Scene: blank, with World2's working parts ──
        var scene = BuildBlankScene(template.targetScenePath, scenePath);

        // Lighting: a preset of the light that came across — World2's light as it stands.
        var light = Object.FindAnyObjectByType<LevelSelectLight>();
        if (light != null)
        {
            var lighting = ScriptableObject.CreateInstance<LevelSelectLightingPreset>();
            lighting.CopyFrom(light);
            string from = templateLighting != null ? templateLighting.name : "LevelSelectLightingPreset";
            string dir  = LevelSelectRiverPresetLibrary.EnsureFolder(LevelSelectRiverPresetLibrary.LightingFolder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{levelName}_{from}.asset");
            AssetDatabase.CreateAsset(lighting, path);
            TunerSave.RecordNew(lighting, nameof(LevelDesigner));
            made.Add(path);
            data.lightingPreset = lighting;
            if (templateLighting != null) remap[templateLighting] = lighting;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);

            // World2's bakes are World2's geometry — and holding them loaded (an 8192 shadow map plus
            // the reflection maps) is what ran the first bake here out of memory. The new level starts
            // unbaked; every slot below falls back to "nothing baked" in LevelSelectLight.
            ClearBakedMaps(light);
            Debug.Log($"{NewLevelLog} Light's baked maps cleared (shadows, reflections, river glow, soul path glow) — bake them for {levelName}.");
        }
        else Debug.LogWarning($"{NewLevelLog} No LevelSelectLight came across from World2 — no lighting preset made.");

        foreach (var p in made) Debug.Log($"{NewLevelLog} Preset → {p}");

        // Scene objects that pointed at World2's data or presets point at the new level's.
        int repointed = RemapReferences(scene, remap);
        Debug.Log($"{NewLevelLog} {repointed} reference(s) in the scene repointed from World2's data/presets to {levelName}'s.");

        if (sky != null && sky.material != null) RenderSettings.skybox = sky.material;

        EditorSceneManager.SaveScene(scene, scenePath);
        AddSceneToBuildSettings(scenePath);
        Debug.Log($"{NewLevelLog} Scene → {scenePath} (in Build Settings, switched off — switch it on when ready).");

        // ── The designer takes the new level, and the scene is wired to it ──
        SetData(data);
        TryAutoFillPrefabs();
        AutoFindAll();
        WireAllSceneObjects();
        SaveChanges();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        _levelOptions = null;   // the Levels drop down lists it next time
        _consoleStatusMsg = $"New level '{levelName}' made from {template.name} — GENERATE to build its river.";
        Debug.Log($"{NewLevelLog} Done: '{levelName}'.");

        TunerFreshLoad.FollowLevel(data);
        Repaint();
    }

    /// <summary>
    /// <paramref name="source"/> copied beside itself as "&lt;level&gt;_&lt;name&gt;" — the same copy the
    /// preset row's New makes (the sky gets its own material and textures). Null in, null out.
    /// </summary>
    private static T CopyPresetForLevel<T>(T source, string levelName, string fallbackFolder, List<string> made)
        where T : ScriptableObject
    {
        if (source == null) return null;

        string srcPath = AssetDatabase.GetAssetPath(source);
        string dir = !string.IsNullOrEmpty(srcPath)
            ? System.IO.Path.GetDirectoryName(srcPath).Replace('\\', '/')
            : LevelSelectRiverPresetLibrary.EnsureFolder(fallbackFolder);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{levelName}_{source.name}.asset");

        var copy = Object.Instantiate(source);
        copy.hideFlags = HideFlags.None;
        copy.name      = System.IO.Path.GetFileNameWithoutExtension(path);
        AssetDatabase.CreateAsset(copy, path);
        PresetEditing.MadeAsNew(copy);
        TunerSave.RecordNew(copy, nameof(LevelDesigner));
        AssetDatabase.SaveAssets();
        made.Add(path);
        return copy;
    }

    /// <summary>Everything drawn on the map, and what was wired to World2's scene, taken off a copy of its data.</summary>
    private static void ClearDrawnContent(LevelSelectDesignerData d)
    {
        d.hillPoints.Clear();
        d.nodes.Clear();          d.paths.Clear();          d.junctions.Clear();     d.riverJoins.Clear();
        d.shops.Clear();          d.obstacles.Clear();      d.arenas.Clear();        d.pools.Clear();
        d.outposts.Clear();       d.rimNodes.Clear();       d.walkways.Clear();      d.walkways2.Clear();
        d.rimWalls.Clear();       d.bridges.Clear();        d.archways.Clear();      d.riverWidths.Clear();
        d.riverPortholes.Clear(); d.riverCarvings.Clear();  d.pipes.Clear();         d.walls.Clear();
        d.perchMarkers.Clear();   d.orbsOfOmalon.Clear();   d.spikes.Clear();        d.nomKabarTrees.Clear();
        d.blobStructures.Clear(); d.structureSpheres.Clear(); d.structures.Clear();  d.cameraClamps.Clear();
        d.waterMouths.Clear();    d.fogZones.Clear();       d.soulRoutes.Clear();    d.lakes.Clear();

        d.boatStartNodeId    = "";
        d.playtestBoatNodeId = "";
        d.boatStartOnLake    = false;
        d.boatStartDoorArena = "";
        d.boatStartDoorWall  = "";
        d.playtestBoatOnLake = false;

        // Painted maps: none, so nothing painted here reaches World2's. (The fog map is not one:
        // the new level gets its own copy of World2's, like the other presets.)
        d.landscapeMapsPreset = null;

        // World2's scene objects — found again in the new scene by Auto-Find.
        d.landscapeTool = null;  d.dataController = null;  d.fogFieldManager = null;  d.boatControl = null;
        d.cameraController = null;  d.soulDisplaySlotManager = null;  d.pauseManager = null;
        d.pauseMenuUI = null;  d.portalConfirmUI = null;  d.soulsOnBoatDisplayManager = null;
        d.videoPlayerController = null;  d.musicController = null;

        // Any list of drawn things added to the data after this was written would come across
        // full — say so, rather than quietly carry World2's content over.
        foreach (var f in typeof(LevelSelectDesignerData).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!(f.GetValue(d) is System.Collections.IList list) || list.Count == 0) continue;
            if (f.Name == nameof(LevelSelectDesignerData.riverProfiles)) continue;   // settings, kept
            if (f.Name == nameof(LevelSelectDesignerData.paths) || f.Name == nameof(LevelSelectDesignerData.nodes)) continue;
            Debug.LogWarning($"{NewLevelLog} Kept World2's '{f.Name}' ({list.Count} entries) — New doesn't know whether " +
                             "it is drawn content or a setting.");
        }
    }

    /// <summary>
    /// A blank scene at <paramref name="destPath"/> with World2's working parts moved into it from
    /// World2 opened alongside. World2 is closed again WITHOUT saving, whatever happens, so its
    /// file never changes. Returns the new scene, open and active (not yet saved).
    /// </summary>
    private static Scene BuildBlankScene(string templatePath, string destPath)
    {
        var scene    = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var template = EditorSceneManager.OpenScene(templatePath, OpenSceneMode.Additive);
        try
        {
            // Render settings (skybox, ambient, fog) and the lighting settings asset come across:
            // both belong to the active scene, so read World2's while it is active.
            SceneManager.SetActiveScene(template);
            var templateRender = RenderSettingsObject();
            Lightmapping.TryGetLightingSettings(out var lightingSettings);
            SceneManager.SetActiveScene(scene);
            var newRender = RenderSettingsObject();
            if (templateRender != null && newRender != null) EditorUtility.CopySerialized(templateRender, newRender);
            else Debug.LogWarning($"{NewLevelLog} Couldn't reach the scenes' render settings — the new scene keeps Unity's defaults.");
            if (lightingSettings != null) Lightmapping.lightingSettings = lightingSettings;

            var moved = new List<string>();
            foreach (var root in template.GetRootGameObjects())
            {
                if (System.Array.IndexOf(EssentialRoots, root.name) < 0 || moved.Contains(root.name)) continue;
                SceneManager.MoveGameObjectToScene(root, scene);
                moved.Add(root.name);
            }
            foreach (var name in EssentialRoots)
                if (!moved.Contains(name)) Debug.LogWarning($"{NewLevelLog} World2 has no '{name}' at its top level — not brought across.");
            Debug.Log($"{NewLevelLog} Brought across from World2: {string.Join(", ", moved)}.");
        }
        finally
        {
            if (template.IsValid() && template.isLoaded) EditorSceneManager.CloseScene(template, true);
        }

        // The opening shots under CAMERA, then every hand-set camera and the sequence's shots.
        var cameraRoot = System.Array.Find(scene.GetRootGameObjects(), g => g.name == "CAMERA");
        if (cameraRoot != null)
        {
            var shots = new List<GameObject>();
            foreach (Transform child in cameraRoot.transform)
                if (child.name.StartsWith("OpeningShot")) shots.Add(child.gameObject);
            foreach (var g in shots) Object.DestroyImmediate(g);
            if (shots.Count > 0) Debug.Log($"{NewLevelLog} Removed {shots.Count} opening shot(s) under CAMERA.");
        }
        LevelSelectDesignerSettingsWindow.ClearCameras(scene, ask: false);

        return scene;
    }

    // The active scene's RenderSettings object (Unity keeps the getter internal).
    private static Object RenderSettingsObject()
    {
        var getter = typeof(RenderSettings).GetMethod("GetRenderSettings", BindingFlags.NonPublic | BindingFlags.Static);
        return getter != null ? getter.Invoke(null, null) as Object : null;
    }

    /// <summary>Every reference in the scene's components to a key of <paramref name="map"/> swapped for its value.</summary>
    /// <summary>Empties every slot a Lighting-window or reflection bake writes on <paramref name="light"/>.</summary>
    private static void ClearBakedMaps(LevelSelectLight light)
    {
        light.shadowMap       = null;
        light.shadowBakedFrom = Vector3.zero;

        light.reflectionHeightMap      = null;
        light.reflectionShadeMap       = null;
        light.reflectionColourMap      = null;
        light.reflectionGapMap         = null;
        light.reflectionUnderShadeMap  = null;
        light.reflectionBelowColourMap = null;
        light.reflectionSideMap        = null;
        light.reflectionSideParams     = Vector4.zero;
        light.reflectionBakedFrom      = Vector3.zero;

        light.riverGlowAtlas      = null;
        light.riverGlowBricks     = null;
        light.riverGlowFarBricks  = null;
        light.riverGlowOrigin     = Vector4.zero;
        light.riverGlowFarOrigin  = Vector4.zero;
        light.riverGlowBakedReach = 0f;

        light.soulGlowAtlas      = null;
        light.soulGlowRoutes     = null;
        light.soulGlowBricks     = null;
        light.soulGlowOrigin     = Vector4.zero;
        light.soulGlowBakedReach = 0f;
        light.soulGlowRouteIds.Clear();

        EditorUtility.SetDirty(light);
    }

    private static int RemapReferences(Scene scene, Dictionary<Object, Object> map)
    {
        int count = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform) continue;   // missing scripts, transforms
                var so = new SerializedObject(c);
                var it = so.GetIterator();
                bool changed = false;
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var value = it.objectReferenceValue;
                    if (value == null || !map.TryGetValue(value, out var to)) continue;
                    it.objectReferenceValue = to;
                    changed = true;
                    count++;
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
        return count;
    }

    // The preset in the Lighting tuner's Active Preset row (it remembers it by GUID).
    private static LevelSelectLightingPreset LightingTunerRowPreset()
    {
        string guid = EditorPrefs.GetString("LevelSelectLightingWindow_PresetGUID", "");
        if (string.IsNullOrEmpty(guid)) return null;
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<LevelSelectLightingPreset>(path);
    }
}

#endif
