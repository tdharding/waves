using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The procedural boat: builds every part of a <see cref="BoatDesignPreset"/> as its own child
/// object, so each one can move on its own later (the arms back into the shoulder, the mast down).
///
///   Boat Design (this)
///     Hull, Rim, Front Point, Back Point, Ramp
///     Stem
///       Shoulder
///         Left Arm  → Left Hand
///         Right Arm → Right Hand
///         Neck      → Head
///         Soul Fish             (built in place of the neck and head when the Top is Soul Fish)
///
/// Every part stands at this object's origin, built in its space: Y up, the front toward +Z, the
/// bottom of the hull at the origin. Move or turn this object to seat the boat on the water.
///
/// The meshes are never saved — the parts are rebuilt from the preset whenever this wakes (scene
/// open, play, a script reload), so the scene only ever keeps the part objects, the preset and
/// the material.
/// The Level Designer sets the preset (Setup › Boat Design Preset) and rebuilds
/// the boat when it is edited.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class BoatDesignModel : MonoBehaviour, IInstancedLight
{
    [Tooltip("The design the boat is built from. Set by the Level Designer " +
             "(Setup › Boat Design Preset).")]
    public BoatDesignPreset preset;

    [Tooltip("The material every part wears — but the soul fish, when the preset gives it a Soul Fish Material.")]
    public Material material;

    [Tooltip("The world's structure material preset (the NomKabar Structure Material Tuner's) — the " +
             "soul fish's stone comes from its Boat Soul Fish Designation. Set by the Level Designer.")]
    public LevelSelectRiverStructurePreset structurePreset;

    // Which part sits under which. Parts not listed sit straight under this object.
    static readonly Dictionary<BoatDesignBuilder.Part, BoatDesignBuilder.Part> s_parentOf =
        new Dictionary<BoatDesignBuilder.Part, BoatDesignBuilder.Part>
        {
            [BoatDesignBuilder.Part.Shoulder]  = BoatDesignBuilder.Part.Stem,
            [BoatDesignBuilder.Part.LeftArm]   = BoatDesignBuilder.Part.Shoulder,
            [BoatDesignBuilder.Part.RightArm]  = BoatDesignBuilder.Part.Shoulder,
            [BoatDesignBuilder.Part.Neck]      = BoatDesignBuilder.Part.Shoulder,
            [BoatDesignBuilder.Part.LeftHand]  = BoatDesignBuilder.Part.LeftArm,
            [BoatDesignBuilder.Part.RightHand] = BoatDesignBuilder.Part.RightArm,
            [BoatDesignBuilder.Part.Head]      = BoatDesignBuilder.Part.Neck,
            [BoatDesignBuilder.Part.SoulFish]  = BoatDesignBuilder.Part.Shoulder,
        };

    readonly Dictionary<BoatDesignBuilder.Part, Transform> _parts = new Dictionary<BoatDesignBuilder.Part, Transform>();

    /// <summary>The object a part is built on, or null before the boat has been built.</summary>
    public Transform PartTransform(BoatDesignBuilder.Part part)
        => _parts.TryGetValue(part, out var t) ? t : null;

    void OnEnable()
    {
        Rebuild();
#if UNITY_EDITOR
        _alone = UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene);
        if (_alone) s_aloneShowing++;
#endif
        InstancedLightManager.Register(this);
    }

    void OnDisable()
    {
        InstancedLightManager.Unregister(this);
        LetGoOfBoatStone();
#if UNITY_EDITOR
        if (_alone) s_aloneShowing--;
        _alone = false;
#endif
    }

    // ── The soul fish's light ──────────────────────────────────────────────
    // One instanced light (like a street light) in the middle of the soul fish's head, sized by the
    // preset's Soul Fish Light Radius. Off when the Top isn't the Soul Fish or the radius is 0.

    BoatDesign _lightDesign;   // the design last built — the Preset Editor's copy while the boat is alone

    // A boat shown on its own stands where the scene's boat stands, so while one is showing only it
    // lights — the scene's boat would light the same spot again.
    static int s_aloneShowing;
    bool _alone;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => s_aloneShowing = 0;

    public Vector3 InstLightPosition
    {
        get
        {
            var fish = PartTransform(BoatDesignBuilder.Part.SoulFish);
            var centre = BoatDesignBuilder.SoulFishHeadCentre(_lightDesign);
            return fish != null ? fish.TransformPoint(centre) : transform.TransformPoint(centre);
        }
    }

    public float InstLightRadius => _lightDesign != null ? _lightDesign.soulFishLightRadius * SoulLightShare : 0f;

    public float InstLightBrightness => 1f;

    /// <summary>How much of the soul fish's light is lit, 1 to 0 — let down to 0 as the soul sinks
    /// after being knocked off the boat (<see cref="BoatKnockOff"/>).</summary>
    public float SoulLightShare { get; set; } = 1f;

    /// <summary>False while the soul fish is off the boat — the boat's own Soul Light, which comes
    /// from the fish's head, goes out with it.</summary>
    public bool SoulOnBoat { get; set; } = true;

    /// <summary>True when the design's Top is the Soul Fish and it is built — the boat light
    /// (<see cref="LevelSelectBoatToShaders"/>) is then centred on it.</summary>
    public bool HasSoulFish =>
        _lightDesign != null && _lightDesign.boatMastTop == BoatTop.SoulFish &&
        PartTransform(BoatDesignBuilder.Part.SoulFish) != null;

    public bool InstLightActive =>
        this != null && isActiveAndEnabled && _lightDesign != null &&
        _lightDesign.boatMastTop == BoatTop.SoulFish && _lightDesign.soulFishLightRadius > 0f &&
        (_alone || s_aloneShowing <= 0);

    void OnDestroy()
    {
        foreach (var t in _parts.Values)
            if (t != null) DropMesh(t.GetComponent<MeshFilter>());
    }

#if UNITY_EDITOR
    // A preset or material swapped in the Inspector — rebuilt once the Inspector has finished,
    // since a mesh can't be handed over from inside OnValidate.
    void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && isActiveAndEnabled) Rebuild();
        };
    }
#endif

    /// <summary>Builds every part again from the preset. No preset, and the parts are left empty.</summary>
    public void Rebuild() => Rebuild(preset);

    /// <summary>
    /// Builds every part from <paramref name="from"/> — the Preset Editor hands over its copy
    /// being edited this way, for the boat shown on its own.
    /// </summary>
    public void Rebuild(BoatDesignPreset from)
    {
        var shading = RiverRunShadingSettings.ForBuild(structurePreset != null ? structurePreset.runShading : null);
        var meshes  = from != null ? BoatDesignBuilder.Build(from.design, shading) : null;
        _lightDesign = from != null ? from.design : null;

        // The soul fish wears its own material when the preset gives it one.
        var fishMaterial = _lightDesign != null && _lightDesign.soulFishMaterial != null
                         ? _lightDesign.soulFishMaterial : material;
        // (Its look — the Soul Fish Preset — goes on in WriteFishLook, every frame.)

        // The Boat Stone Scale, taking the place of a Designation Scale on the boat's faces — the
        // same per-renderer override a placed lollipop's Texture Scale Override writes.
        var stoneScale = from != null && from.design != null
                       ? new Vector4(Mathf.Max(0.01f, from.design.boatStoneScale), (float)StoneDesignation.Boat, 0f, 0f)
                       : Vector4.zero;

        foreach (var part in BoatDesignBuilder.AllParts)
        {
            Transform t = FindOrMakePart(part);
            var filter   = t.GetComponent<MeshFilter>();
            var renderer = t.GetComponent<MeshRenderer>();

            DropMesh(filter);
            if (meshes != null && meshes.TryGetValue(part, out var mesh))
            {
                mesh.hideFlags    = HideFlags.DontSave;
                filter.sharedMesh = mesh;
            }
            var wears = part == BoatDesignBuilder.Part.SoulFish ? fishMaterial : material;
            if (renderer.sharedMaterial != wears) renderer.sharedMaterial = wears;
            WriteStoneScale(renderer, stoneScale);

            // The soul fish gets its own outer glow (Brightness Glow Controller › Soul Fish Glow).
            if (part == BoatDesignBuilder.Part.SoulFish &&
                (renderer.renderingLayerMask & RendererPresetEntry.SoulFishGlowLayerDefault) == 0)
                renderer.renderingLayerMask |= RendererPresetEntry.SoulFishGlowLayerDefault;
        }

        WriteFishLook();
        WriteBoatLook();
    }

    // ── The boat's own material ──
    // The Boat Material preset's stone, pushed into the stone arrays' boat slot (which a boat wearing
    // a preset bakes its faces as), and its Soul Light written onto every part but the fish, for
    // LevelSelectBoatShader. Every frame, so the Boat Material Tuner's Apply Live shows straight away.

    StoneType _pushedStone;   // the stone this boat last handed the slot, so it only clears its own

    void WriteBoatLook()
    {
        var look = _lightDesign != null ? BoatMaterialPreset.Resolve(_lightDesign.boatMaterialPreset) : null;
        if (look == null)
        {
            LetGoOfBoatStone();
            return;
        }

        // While a boat is shown on its own, it is the one whose stone the slot shows.
        if (_alone || s_aloneShowing <= 0)
        {
            RiverRunShadingSettings.BoatStone = look.stone;
            _pushedStone = look.stone;
        }

        Vector3 centre = BoatDesignBuilder.SoulFishHeadCentre(_lightDesign);
        var     soul   = new Vector4(centre.x, centre.y, centre.z,
                                     _lightDesign.boatMastTop == BoatTop.SoulFish && SoulOnBoat ? 1f : 0f);

        _block ??= new MaterialPropertyBlock();
        foreach (var pair in _parts)
        {
            if (pair.Key == BoatDesignBuilder.Part.SoulFish || pair.Value == null) continue;
            if (!pair.Value.TryGetComponent<MeshRenderer>(out var renderer)) continue;

            renderer.GetPropertyBlock(_block);
            look.ApplyTo(_block, soul);
            renderer.SetPropertyBlock(_block);
        }
    }

    void LetGoOfBoatStone()
    {
        if (_pushedStone != null && RiverRunShadingSettings.BoatStone == _pushedStone)
            RiverRunShadingSettings.BoatStone = null;
        _pushedStone = null;
    }

    // ── The soul fish's look ──
    // The Soul Fish Preset's values, written onto the fish's renderer for SoulFishShader. Every
    // frame (Update runs in edit mode too, whenever the tuner asks for a refresh), so the Soul Fish
    // Material Tuner's Apply Live shows straight away and nothing has to be pushed by hand.

    void Update()
    {
        WriteFishLook();
        WriteBoatLook();
        BoatMaterialPreset.PushDebugView();   // TEMP — Gizmo Manager's Boat Light view
    }

    void WriteFishLook()
    {
        if (_lightDesign == null || _lightDesign.boatMastTop != BoatTop.SoulFish) return;
        var fish = PartTransform(BoatDesignBuilder.Part.SoulFish);
        if (fish == null || !fish.TryGetComponent<MeshRenderer>(out var renderer)) return;

        // The head in the fish's own space — its parts are built at this object's origin.
        Vector3 centre = BoatDesignBuilder.SoulFishHeadCentre(_lightDesign);
        float   radius = _lightDesign.soulFishHeadRadius * Mathf.Max(0.001f, _lightDesign.boatOverallScale);

        _block ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(_block);
        SoulFishPreset.Resolve(_lightDesign.soulFishPreset).ApplyTo(_block, new Vector4(centre.x, centre.y, centre.z, radius));
        renderer.SetPropertyBlock(_block);
    }

    static readonly int StoneScaleId = Shader.PropertyToID("_RiverRunTextureScaleOverride");
    MaterialPropertyBlock _block;

    // Read first, so any other per-renderer value on the part (an occluder fade) survives.
    void WriteStoneScale(Renderer renderer, Vector4 value)
    {
        if (value == Vector4.zero && !renderer.HasPropertyBlock()) return;
        _block ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(_block);
        _block.SetVector(StoneScaleId, value);
        renderer.SetPropertyBlock(_block);
    }

    // The part's object — found under its parent by name, or made there.
    Transform FindOrMakePart(BoatDesignBuilder.Part part)
    {
        if (_parts.TryGetValue(part, out var known) && known != null) return known;

        Transform parent = s_parentOf.TryGetValue(part, out var above) ? FindOrMakePart(above) : transform;
        string name = BoatDesignBuilder.PartName(part);

        Transform t = parent.Find(name);
        if (t == null)
        {
            var go = new GameObject(name);
            // Into this boat's own scene first — a boat shown on its own stands in a scene of its own.
            if (go.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            go.layer = gameObject.layer;
            t = go.transform;
            t.SetParent(parent, false);
        }
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale    = Vector3.one;

        if (!t.TryGetComponent<MeshFilter>(out _))   t.gameObject.AddComponent<MeshFilter>();
        if (!t.TryGetComponent<MeshRenderer>(out _)) t.gameObject.AddComponent<MeshRenderer>();

        _parts[part] = t;
        return t;
    }

    // Lets go of a mesh this built (never a saved one someone put there by hand).
    static void DropMesh(MeshFilter filter)
    {
        if (filter == null) return;
        var old = filter.sharedMesh;
        filter.sharedMesh = null;
        if (old != null && (old.hideFlags & HideFlags.DontSave) != 0)
        {
            if (Application.isPlaying) Destroy(old);
            else                       DestroyImmediate(old);
        }
    }
}
