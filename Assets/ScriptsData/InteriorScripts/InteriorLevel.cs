using UnityEngine;

/// <summary>
/// An interior level as GENERATE baked it into the scene — on the INTERIOR root, above everything
/// the Interior Designer built. It carries what the level needs while it plays, so play never reads
/// the designer's data: whatever was last generated is what the game gets.
///
/// <see cref="InteriorDataController"/> reads it at the start of play to lay the water out, start
/// the whirlpools and put the boat at its start.
/// </summary>
public class InteriorLevel : MonoBehaviour
{
    [Tooltip("The designer data this was generated from — for the Internal Environment Designer to find it again.")]
    public InteriorDesignerData designerData;

    [Header("Water")]
    [Tooltip("World height of the water.")]
    public float waterlineY;

    [Tooltip("Centre of the water on the map (world X and Z).")]
    public Vector2 waterCentre;

    [Tooltip("Side of the square wave plane — wide enough to cover the outer wall.")]
    [Min(0f)] public float waterWidth;

    [Tooltip("How far the water reaches from its centre before it is masked off — just outside the outer wall.")]
    [Min(0f)] public float waterRadius;

    public WavePreset wavePreset;

    [Header("Look")]
    public LevelSelectRiverStructurePreset structurePreset;

    [Header("Camera")]
    public CameraProfile cameraProfile;

    [Header("Boat Start")]
    public Vector2 boatStart;
    public float   boatHeading;

    [Header("Whirlpools")]
    [Tooltip("Holds one child per whirlpool, its scale the whirlpool's radius.")]
    public Transform whirlpools;
    public float whirlpoolDepth = 5f;
    public float whirlpoolSwirl = 2f;

    /// <summary>
    /// Lays the wave plane over the interior: centred on the water, at the water's height, sized to
    /// cover the outer wall, and masked just outside it. Used by GENERATE and again at the start of
    /// play, so the scene and the game agree.
    /// </summary>
    public void ApplyWater(GameObject wavePlane)
    {
        if (wavePlane == null) return;

        wavePlane.transform.position   = new Vector3(waterCentre.x, waterlineY, waterCentre.y);
        wavePlane.transform.localScale = Vector3.one;

        var meshGen = wavePlane.GetComponent<WaveMeshGenerator>();
        if (meshGen != null && waterWidth > 0f) meshGen.UpdateMeshSize(waterWidth);

        var rend = wavePlane.GetComponent<Renderer>();
        if (rend != null && rend.sharedMaterial != null) SetWaterMask(rend.sharedMaterial);
    }

    /// <summary>The same water mask on any material that takes one — the wave plane's or the sonar grid's.</summary>
    public void SetWaterMask(Material material, string radiusProperty = "_ArenaRadius1")
    {
        if (material == null) return;
        material.SetFloat(radiusProperty, waterRadius);
        material.SetVector("_ArenaMask", new Vector4(waterCentre.x, waterlineY, waterCentre.y, 0f));
    }

    public Vector3 BoatStartPosition(float y) => new Vector3(boatStart.x, y, boatStart.y);
    public Quaternion BoatStartRotation      => Quaternion.Euler(0f, boatHeading, 0f);
}
