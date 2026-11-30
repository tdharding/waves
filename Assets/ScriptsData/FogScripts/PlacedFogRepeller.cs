using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Holds fog off a placed piece whose Fog Repeller is ticked in a designer — NomKabar trees, blob
/// structures, structure spheres and lake islands on the Level Select, and the interior's
/// structures, outposts and fish bowl towers.
///
/// Pushes as a spike does: every number but the shape is the FogMap's Rock numbers, and the Adopt
/// Rocks switch turns these off with the rest (see <see cref="SpikeFogRepeller"/>).
///
/// A repeller is a circle everywhere in the fog system, so the piece's shape seen from above is
/// covered by a few overlapping circles, measured off its own meshes by the designer at generation
/// (DesignerCore's FogRepelCoreModule). The mask multiplies overlapping obstacles, so the circles
/// clear their shared ground completely — the same reason a river run is a chain of them.
///
/// Each circle stands from the piece's lowest point to its highest, so the Fog Map's height window
/// tests the whole piece rather than one point (see <see cref="IFogRepellerSpan"/>).
///
/// The circles are kept in the piece's own frame, so it can be moved or turned without being
/// measured again.
/// </summary>
[DisallowMultipleComponent]
public class PlacedFogRepeller : MonoBehaviour
{
    [Serializable]
    public struct Circle
    {
        [Tooltip("Its centre in the piece's own frame, at the piece's lowest point.")]
        public Vector3 localCentre;

        [Tooltip("Its radius.")]
        public float radius;
    }

    [Tooltip("The circles covering the piece seen from above. Written by the designer.")]
    [SerializeField] List<Circle> circles = new List<Circle>();

    [Tooltip("How far the piece's top stands above its lowest point. Written by the designer.")]
    [SerializeField] float topHeight;

    /// <summary>
    /// One circle as the fog sees it. Not a MonoBehaviour, as a run's chain points are not: its
    /// numbers are read live off the map, so tuning the fog map moves the fog while you watch.
    /// </summary>
    class Part : IFogRepeller, IFogRepellerSpan
    {
        public PlacedFogRepeller Owner;
        public Circle            Circle;

        public Vector3 RepelCentre      => Owner.transform.TransformPoint(Circle.localCentre);
        public float   RepelBottomY     => RepelCentre.y;
        public float   RepelTopY        => RepelCentre.y + Owner.topHeight;

        public float   RepelRadius      => Circle.radius;
        public float   RepelClearRadius => FogFieldManager.RockRepelRadius;
        public float   RepelStrength    => FogFieldManager.RockRepelStrength;
        public float   MaskClearRadius  => FogFieldManager.RockMaskRadius;
        public float   MaskFeather      => FogFieldManager.RockMaskFeather;

        public bool    RepelActive      => Owner != null && FogFieldManager.AdoptRocks && Owner.isActiveAndEnabled
                                        && Circle.radius + RepelClearRadius > 0.0001f;
    }

    readonly List<Part> _parts = new List<Part>();

    /// <summary>How many circles it covers the piece with.</summary>
    public int CircleCount => circles.Count;

    /// <summary>Written by the designer at generation.</summary>
    public void Configure(List<Circle> covering, float top)
    {
        circles   = covering != null ? new List<Circle>(covering) : new List<Circle>();
        topHeight = Mathf.Max(top, 0f);

        // Rebuilt during play: the fog takes the new circles now. Out of play it registers on
        // enable, as every other repeller does.
        if (Application.isPlaying && isActiveAndEnabled) { Clear(); Register(); }
    }

    void OnEnable()  => Register();
    void OnDisable() => Clear();

    void Register()
    {
        for (int i = 0; i < circles.Count; i++)
        {
            var part = new Part { Owner = this, Circle = circles[i] };
            _parts.Add(part);
            FogFieldManager.Register(part);
        }
    }

    void Clear()
    {
        for (int i = 0; i < _parts.Count; i++) FogFieldManager.Unregister(_parts[i]);
        _parts.Clear();
    }
}
