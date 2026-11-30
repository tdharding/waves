using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Sits on a generated river run and records everything needed to rebuild it: the path
/// it was swept along, the river whose section it uses, and where its branches cut into it.
///
/// The designer's spline is split at junctions for the boat's routing, which destroys the
/// unbroken curve the run was swept along — so the curve is kept here instead, and the
/// Level Select Designer can rebuild the mesh from it whenever a river's shape changes,
/// without a full regenerate.
/// </summary>
[ExecuteAlways]
public class RiverRunMesh : MonoBehaviour
{
    [Serializable]
    public class Knot
    {
        public Vector3 position;
        public Vector3 tangentIn;
        public Vector3 tangentOut;

        /// <summary>
        /// The knot's own frame. A <see cref="BezierKnot"/> holds its tangents in this frame —
        /// an auto-smoothed knot carries nothing but a length along local forward and keeps
        /// the whole heading here — so the curve only comes back if this comes back with it.
        /// </summary>
        public Quaternion rotation;

        /// <summary>Records written before the frame was kept carry none.</summary>
        public bool HasRotation =>
            rotation.x * rotation.x + rotation.y * rotation.y +
            rotation.z * rotation.z + rotation.w * rotation.w > 0.0001f;
    }

    /// <summary>A branch meeting this run: its river, and where it arrives in local space.</summary>
    [Serializable]
    public class Mouth
    {
        public string  riverName;
        public Vector3 centre;
        public Vector3 direction;

        /// <summary>How far out along <see cref="direction"/> the branch's own run stops, so
        /// the mouth patch starts on the ring that run really ends with.</summary>
        public float   collar;
    }

    /// <summary>One node of the path the run was swept along, and where it stands.</summary>
    [Serializable]
    public class PathNode
    {
        public string  nodeId;
        public Vector3 position;
    }

    [Tooltip("River whose Run Shape this run is built from.")]
    public string riverName;

    [Tooltip("The designer path this run was built from. A path cut into legs at a pool carries " +
             "a '#pool' suffix on each leg. Empty on runs generated before it was recorded.")]
    public string pathId;

    [Tooltip("Set on a crossroads hub — the square piece where four rivers meet — to the junction " +
             "node it stands on. Empty on every ordinary run.")]
    public string crossroadsNodeId;

    [Tooltip("Name of the generated mesh asset this run writes to.")]
    public string meshAssetName;

    [Tooltip("Name of the generated water mesh asset, when this river is water filled.")]
    public string waterMeshAssetName;

    [Tooltip("Whether this run's water wears its own Water Colour rather than the Level Select " +
             "River Tuner's. Stamped by the designer from the path's Water Colour Override.")]
    public bool waterColourOverride;

    [Tooltip("This run's water colour, while Water Colour Override is on.")]
    public Color waterColour = new Color(0.836478f, 0.836478f, 0.836478f, 1f);

    [Tooltip("How far back past the start of this run its water reaches, so a branch's water " +
             "carries across the mouth to meet the water of the river it joins.")]
    public float waterLeadIn;

    [Tooltip("How far past the end of this run its water carries on, so a river arriving at a " +
             "pool reaches across the rim it was trimmed against and meets the water inside.")]
    public float waterLeadOut;

    [Tooltip("Whether the start of this run meets a pool. Its water is then held level with the " +
             "pool's where the pool's water laps out over it.")]
    public bool poolAtStart;

    [Tooltip("World height of the rim top of the pool this run's start meets.")]
    public float poolRimYStart;

    [Tooltip("Whether the end of this run meets a pool. Its water is then held level with the " +
             "pool's where the pool's water laps out over it.")]
    public bool poolAtEnd;

    [Tooltip("World height of the rim top of the pool this run's end meets.")]
    public float poolRimYEnd;

    [Tooltip("The river this run branches off, when it starts at a junction — empty otherwise. " +
             "Its water carries that river's banks, so its lines take on that river's Reach " +
             "where the two meet. The name rather than a width, so Rebuild Runs reads that " +
             "river's shape as it is now.")]
    public string joinRiver;

    [Tooltip("A point on the centreline of the river this run branches off, at the junction, " +
             "in this object's local space.")]
    public Vector3 joinPoint;

    [Tooltip("Flat direction across that river at the junction, facing out toward this branch, " +
             "in this object's local space.")]
    public Vector3 joinAcross;

    [Tooltip("Sorting Group order for this run's water, on the Default layer: 0 for the main " +
             "river, one higher for each branch deep, so a branch draws over the river it leaves. " +
             "Worked out from the paths on Generate, so Rebuild Runs keeps it.")]
    public int waterSortingOrder;

    [Tooltip("Arena node this run's start carries on into, when it leads to one. The node rather " +
             "than a distance, so a rebuild reaches whatever size that arena's wall is now.")]
    public string arenaAtStart;

    [Tooltip("Arena node this run's end carries on into, when it leads to one.")]
    public string arenaAtEnd;

    [Tooltip("Whether the start of the run is closed off. An end that runs into a pool is left " +
             "open — the pool's mouth patch picks the section up there and carries it round.")]
    public bool capStart = true;

    [Tooltip("Whether the end of the run is closed off. An end that runs into a pool is left " +
             "open — the pool's mouth patch picks the section up there and carries it round.")]
    public bool capEnd = true;

    [Tooltip("Whether this run was built as a Landscape Natural River Run. Stamped by the designer " +
             "on generate and on every rebuild; read by the fog chain, so the FogMap can leave " +
             "natural runs out of the fog repellers.")]
    public bool naturalRun;

    [Tooltip("The unbroken curve the run was swept along, in this object's local space.")]
    public List<Knot> knots = new List<Knot>();

    public List<Mouth> mouths = new List<Mouth>();

    [Tooltip("Every node of the path this run was swept along, in this object's local space — " +
             "where a rim node set on any of them stands. Kept for all of them, not just the ones " +
             "carrying a rim node, so rim nodes can be added, changed and taken away without a " +
             "regenerate.")]
    public List<PathNode> pathNodes = new List<PathNode>();

    [Tooltip("Name of the generated rim node mesh asset, when this run carries any.")]
    public string rimNodesMeshAssetName;

    [Tooltip("Name of the generated river walkway mesh asset, when this run carries any.")]
    public string walkwaysMeshAssetName;

    private static readonly int WaterColourId = Shader.PropertyToID("_RiverWaterColour");

    // A property block is not saved with the scene, so it goes back on every time the run loads.
    private void OnEnable() => ApplyWaterColour();

    // Undo puts the stamped colour back without the designer hearing of it.
    private void OnValidate() => ApplyWaterColour();

    /// <summary>
    /// Puts this run's Water Colour on its water, over the River Tuner's global one — or takes it
    /// off again, so the water goes back to the global, when the override is off.
    /// </summary>
    public void ApplyWaterColour()
        => ApplyWaterColour(transform, waterMeshAssetName, waterColourOverride, waterColour);

    /// <summary>
    /// Puts a Water Colour on the water child named <paramref name="waterName"/>, or takes it off
    /// when <paramref name="on"/> is false. Shared with <see cref="RiverPoolMesh"/>.
    /// </summary>
    public static void ApplyWaterColour(Transform owner, string waterName, bool on, Color colour)
    {
        if (string.IsNullOrEmpty(waterName)) return;
        var water    = owner.Find(waterName);
        var renderer = water != null ? water.GetComponent<MeshRenderer>() : null;
        if (renderer == null) return;

        if (!on)
        {
            if (renderer.HasPropertyBlock()) renderer.SetPropertyBlock(null);
            return;
        }

        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        block.SetColor(WaterColourId, colour);
        renderer.SetPropertyBlock(block);
    }

    /// <summary>
    /// Rebuilds the curve the run was swept along.
    ///
    /// A knot's tangents are held in its own frame, so they are only worth replaying with the
    /// frame they were written in. A record that carries none — written before the frame was
    /// kept — is auto-smoothed from its positions instead, which is how it was built in the
    /// first place; taking its tangents at face value would point every one of them along
    /// local forward and throw the run off its own path.
    /// </summary>
    public Spline ToSpline()
    {
        var spline = new Spline();
        foreach (var k in knots)
        {
            if (k.HasRotation)
                spline.Add(new BezierKnot(k.position, k.tangentIn, k.tangentOut, k.rotation),
                           TangentMode.Broken);
            else
                spline.Add(new BezierKnot(k.position), TangentMode.AutoSmooth);
        }
        return spline;
    }

    public void RecordSpline(Spline spline)
    {
        knots.Clear();
        if (spline == null) return;

        for (int i = 0; i < spline.Count; i++)
        {
            var k = spline[i];
            knots.Add(new Knot
            {
                position   = k.Position,
                tangentIn  = k.TangentIn,
                tangentOut = k.TangentOut,
                rotation   = (Quaternion)k.Rotation,
            });
        }
    }
}
