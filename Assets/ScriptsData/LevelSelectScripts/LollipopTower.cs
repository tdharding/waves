using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A lollipop tower: a cylinder stem with an orb on top. Stands on installation outposts, and
/// optionally in the middle of a pool's island.
///
///         o
///         |       <- top lollipop (a linked preset, at top lollipop scale), when ticked
///        /_\      <- cap (cap radius in to cap top radius, cap height), 0 height = none
///        ___
///       /   \     <- orb (orb radius) — a sphere, or a doughnut standing upright (orb shape)
///       \___/
///        \_/      <- orb seat (stem radius out to orb seat radius, orb seat height), 0 height = none
///         |
///         |       <- stem (stem radius, stem height)
///        _|_
///       |___|     <- second base (base 2 radius, base 2 height), 0 height = none
///      /_____\    <- upper ramp (base radius in to base 2 radius, ramp height), 0 height = none
///     |_______|   <- base (base radius, base height)
///    /_________\  <- lower ramp (lower ramp radius in to base radius, lower ramp height),
///                    standing at y = 0; 0 height = none
///
/// The orb is seated where the stem's top edge — or the orb seat's, when there is one — meets its
/// surface, so the stem runs its full height into the orb with no ledge and no gap.
/// </summary>
[Serializable]
public class LollipopTower
{
    [Tooltip("Radius of the cylinder stem.")]
    [Min(0.001f)] public float stemRadius = 0.02f;

    [Tooltip("Height of the cylinder stem, from its base up to where it meets the orb.")]
    [Min(0f)] public float stemHeight = 0.35f;

    [Tooltip("Radius of the orb on top.")]
    [Min(0.001f)] public float orbRadius = 0.1f;

    [Tooltip("Radius of the round base the stem stands on.")]
    [Min(0.001f)] public float baseRadius = 0.05f;

    [Tooltip("Height of the round base. 0 = no base, and the stem stands on the ground.")]
    [Min(0f)] public float baseHeight = 0.03f;

    [Tooltip("Height of the lower ramp under the base, flaring out from the base's radius to the " +
             "lower ramp radius on the ground. 0 = no lower ramp.")]
    [Min(0f)] public float lowerRampHeight = 0f;

    [Tooltip("Radius of the lower ramp's foot on the ground — the radius it flares out to from the base.")]
    [Min(0.001f)] public float lowerRampRadius = 0.08f;

    [Tooltip("Height of the upper ramp on top of the base, sloping in from the base's radius to the " +
             "second base's radius. 0 = no upper ramp.")]
    [Min(0f)] public float rampHeight = 0f;

    [Tooltip("Radius of the second base, on top of the upper ramp — and the radius the upper ramp slopes in to.")]
    [Min(0.001f)] public float base2Radius = 0.03f;

    [Tooltip("Height of the second base, on top of the ramp. 0 = no second base.")]
    [Min(0f)] public float base2Height = 0f;

    [Tooltip("Height of the orb seat — a cone on top of the stem, from the stem's radius out to the orb " +
             "seat radius, that the orb sits in. 0 = no orb seat, and the orb sits on the stem.")]
    [Min(0f)] public float orbSeatHeight = 0f;

    [Tooltip("Radius of the orb seat's top, where the orb sits in it.")]
    [Min(0.001f)] public float orbSeatRadius = 0.05f;

    /// <summary>What stands on top of the stem. Never reorder — saved as a number.</summary>
    public enum OrbShape { Sphere = 0, Doughnut = 1 }

    [Tooltip("The shape on top: a sphere, or a doughnut standing upright like a wheel, its hole looking " +
             "forward. Destruction is for the sphere only.")]
    public OrbShape orbShape = OrbShape.Sphere;

    [Tooltip("How thick the doughnut's ring is, from its outside in to its hole. Orb Radius is its outside.")]
    [Min(0.001f)] public float doughnutThickness = 0.04f;

    [Tooltip("The doughnut's hole size, as a share of what Doughnut Thickness leaves. 1 = as Thickness " +
             "leaves it; bigger opens the hole (the ring goes thinner round it, its outside stays at Orb " +
             "Radius and its depth at Thickness); 0 closes it.")]
    [Min(0f)] public float doughnutHoleScale = 1f;

    [Tooltip("Which way the doughnut's hole faces, in degrees round the upright. 0 = looking forward.")]
    public float doughnutHoleAngle = 0f;

    [Tooltip("Stands a small lollipop on top of the orb, on its cap — built from Top Lollipop Preset.")]
    public bool topLollipop = false;

    [Tooltip("The lollipop tower preset the top lollipop is built from — linked, so editing it changes " +
             "every top lollipop built from it. Built whole: its own Destruction, Inner Lollipop and Top " +
             "Lollipop are left off.")]
    public LollipopTowerPreset topLollipopPreset;

    [Tooltip("The top lollipop's size, as a share of its preset's. Filled in to suit the orb when a preset " +
             "is picked.")]
    [Min(0.001f)] public float topLollipopScale = 0.3f;

    [Tooltip("Height of the cap — a cone on top of the orb, from the cap radius on the orb in to the cap " +
             "top radius, that the top lollipop stands on. 0 = no cap, and the top lollipop stands on the orb.")]
    [Min(0f)] public float capHeight = 0f;

    [Tooltip("Radius of the cap's foot, where it sits on the orb.")]
    [Min(0.001f)] public float capRadius = 0.05f;

    [Tooltip("Radius of the cap's flat top, where the top lollipop stands.")]
    [Min(0.001f)] public float capTopRadius = 0.03f;

    [Tooltip("Breaks holes into the orb. The orb becomes a hollow shell, seen inside through the holes.")]
    public bool destruction = false;

    /// <summary>One hole broken into the orb, with its own rounded shapes round its edge.</summary>
    [Serializable]
    public class Hole
    {
        [Tooltip("Where the hole sits round the orb, in degrees.")]
        public float around = 0f;

        [Tooltip("How far the hole sits above (+) or below (−) the orb's middle, in degrees. 90 = right on top.")]
        [Range(-90f, 90f)] public float upDown = 20f;

        [Tooltip("How big the hole is: degrees from its middle out to its edge, before the edge's rounded shapes.")]
        [Range(1f, 150f)] public float size = 35f;

        [Tooltip("How many rounded shapes run round the hole's edge. 0 = a plain round hole.")]
        [Range(0, 16)] public int edgeComplexity = 5;

        [Tooltip("How far the edge's rounded shapes reach out past the hole, as a share of Size.")]
        [Range(0f, 1f)] public float edgeDepth = 0.35f;

        [Tooltip("How much the edge's rounded shapes differ from each other in length, width and spacing. 0 = all alike.")]
        [Range(0f, 1f)] public float edgeUnevenness = 0.6f;

        [Tooltip("The shape of each rounded shape on the edge: low = broad gentle waves, high = full rounded tips.")]
        [Range(0f, 1f)] public float edgeRoundness = 0.5f;

        public Hole Clone() => (Hole)MemberwiseClone();

        /// <summary>The hole's middle, from the orb's centre.</summary>
        public Vector3 Middle
        {
            get
            {
                float yaw   = around * Mathf.Deg2Rad;
                float pitch = Mathf.Clamp(upDown, -90f, 90f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Cos(pitch) * Mathf.Cos(yaw), Mathf.Sin(pitch),
                                   Mathf.Cos(pitch) * Mathf.Sin(yaw));
            }
        }

        /// <summary>Two directions across the hole's middle that its edge is measured round from.</summary>
        public void Across(out Vector3 e1, out Vector3 e2)
        {
            Vector3 d = Middle;
            e1 = Vector3.Cross(d, Vector3.up);
            e1 = e1.sqrMagnitude > 1e-8f ? e1.normalized : Vector3.right;
            e2 = Vector3.Cross(d, e1);
        }

        /// <summary>
        /// The hole's edge, in radians from its middle, at <paramref name="columns"/> even steps round
        /// it: Size plus Edge Complexity rounded shapes reaching out past it by up to Edge Depth of
        /// Size. Each shape is a smooth hump, flat where it meets the next, so the edge never comes
        /// to a point. Edge Unevenness varies their length, width and spacing — the same way every
        /// time for the same settings.
        /// </summary>
        public float[] EdgeAngles(int columns)
        {
            float holeSize = Mathf.Clamp(size, 1f, 150f) * Mathf.Deg2Rad;
            float most     = 170f * Mathf.Deg2Rad;
            int   count    = Mathf.Max(0, edgeComplexity);
            float uneven   = Mathf.Clamp01(edgeUnevenness);
            float power    = Mathf.Lerp(2f, 5f, Mathf.Clamp01(edgeRoundness));
            float depth    = Mathf.Clamp01(edgeDepth);

            var middles = new float[count];
            var halves  = new float[count];
            var lengths = new float[count];
            float spacing = count > 0 ? Mathf.PI * 2f / count : 0f;
            for (int i = 0; i < count; i++)
            {
                middles[i] = (i + (Hash(i, 1) - 0.5f) * 0.5f * uneven) * spacing;
                halves[i]  = 0.5f * spacing * (1f + uneven * (Hash(i, 2) * 0.9f - 0.45f));
                lengths[i] = 1f - uneven * 0.75f * Hash(i, 3);
            }

            var angles = new float[columns];
            for (int k = 0; k < columns; k++)
            {
                float phi   = k * Mathf.PI * 2f / columns;
                float reach = 0f;
                for (int i = 0; i < count; i++)
                {
                    float gap = Mathf.Abs(Mathf.DeltaAngle(phi * Mathf.Rad2Deg, middles[i] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    float t   = gap / halves[i];
                    if (t >= 1f) continue;
                    float hump = 1f - Mathf.Pow(t, power);
                    reach += lengths[i] * hump * hump;
                }
                angles[k] = Mathf.Min(most, holeSize * (1f + depth * reach));
            }
            return angles;
        }
    }

    [Tooltip("The holes broken into the orb — only with Destruction on. Holes that overlap join into one.")]
    public List<Hole> holes = new List<Hole>();

    [Tooltip("Set once the Holes list holds the orb's holes. Until then the single hole below is the " +
             "orb's only hole, so towers made before the list keep theirs.")]
    [HideInInspector] public bool holesInList = false;

    /// <summary>
    /// The orb's holes: the Holes list, or — for a tower made before it — the single hole its old
    /// settings describe.
    /// </summary>
    public List<Hole> Holes => holesInList ? (holes ?? new List<Hole>()) : new List<Hole> { OldHole() };

    /// <summary>
    /// Moves the single hole into the Holes list as Hole 1, once. The old settings are left as they
    /// were and no longer read.
    /// </summary>
    public void ListHoles()
    {
        if (holesInList) return;
        holes = new List<Hole> { OldHole() };
        holesInList = true;
    }

    Hole OldHole() => new Hole
    {
        around = holeAround, upDown = holeUpDown, size = holeSize,
        edgeComplexity = holeEdgeComplexity, edgeDepth = holeEdgeDepth,
        edgeUnevenness = holeEdgeUnevenness, edgeRoundness = holeEdgeRoundness,
    };

    // The single hole from before the Holes list — read only until ListHoles moves it into the list.

    [Tooltip("Where the hole sits round the orb, in degrees.")]
    public float holeAround = 0f;

    [Tooltip("How far the hole sits above (+) or below (−) the orb's middle, in degrees. 90 = right on top.")]
    [Range(-90f, 90f)] public float holeUpDown = 20f;

    [Tooltip("How big the hole is: degrees from its middle out to its edge, before the edge's rounded shapes.")]
    [Range(1f, 150f)] public float holeSize = 35f;

    [Tooltip("How many rounded shapes run round the hole's edge. 0 = a plain round hole.")]
    [Range(0, 16)] public int holeEdgeComplexity = 5;

    [Tooltip("How far the edge's rounded shapes reach out past the hole, as a share of Hole Size.")]
    [Range(0f, 1f)] public float holeEdgeDepth = 0.35f;

    [Tooltip("How much the edge's rounded shapes differ from each other in length, width and spacing. 0 = all alike.")]
    [Range(0f, 1f)] public float holeEdgeUnevenness = 0.6f;

    [Tooltip("The shape of each rounded shape on the edge: low = broad gentle waves, high = full rounded tips.")]
    [Range(0f, 1f)] public float holeEdgeRoundness = 0.5f;

    [Tooltip("How thick the orb's shell is — the band you see round the hole's edge.")]
    [Min(0.001f)] public float holeEdgeThickness = 0.015f;

    [Tooltip("Stands a small lollipop inside the broken orb, on the lowest point of its floor — only with Destruction on.")]
    public bool innerLollipop = false;

    [Tooltip("The lollipop tower preset the inner lollipop is built from — linked, so editing it changes " +
             "every inner lollipop using it. Always built whole: its own Destruction and Inner Lollipop are ignored.")]
    public LollipopTowerPreset innerLollipopPreset;

    [Tooltip("How tall the inner lollipop stands, as a share of the space inside the orb above where it stands. " +
             "1 = its orb touches the top of the hollow.")]
    [Range(0.05f, 1f)] public float innerLollipopSize = 0.6f;

    /// <summary>
    /// A Pipe Connector: a sleeve round the stem, and a hollow socket standing out of it level,
    /// that a pipe's end can be linked into (the pipe's end node's Socket, in the Pipe panel).
    ///
    ///          ___________
    ///     ____|           |____________
    ///    |    |   sleeve  |  socket  ==|   <- mouth: where a linked pipe's end sits
    ///    |____|           |____________|
    ///         |___________|
    ///           stem
    /// </summary>
    [Serializable]
    public class PipeConnector
    {
        [Tooltip("How high the middle of the sleeve and socket stand up the stem, from the stem's foot " +
                 "(the top of the ramps and bases).")]
        public float height = 0.15f;

        [Tooltip("Which way the socket stands out, in degrees round the stem.")]
        public float around = 0f;

        [Tooltip("Radius of the sleeve round the stem, out to its outside.")]
        [Min(0.001f)] public float sleeveRadius = 0.035f;

        [Tooltip("How long the sleeve is, up the stem.")]
        [Min(0.001f)] public float sleeveLength = 0.05f;

        [Tooltip("Radius of the socket, out to its outside.")]
        [Min(0.001f)] public float socketRadius = 0.015f;

        [Tooltip("How far the socket stands out past the sleeve.")]
        [Min(0f)] public float socketLength = 0.03f;

        [Tooltip("Thickness of the socket's wall — the bore is what is left inside it. 0 = solid.")]
        [Min(0f)] public float socketWall = 0.004f;

        [Tooltip("Which way each socket after the first stands out, in degrees round the stem — up to " +
                 "two more, the same size as the first.")]
        public List<float> moreSockets = new List<float>();

        /// <summary>The most sockets one sleeve can carry.</summary>
        public const int MaxSockets = 3;

        public PipeConnector Clone()
        {
            var copy = (PipeConnector)MemberwiseClone();
            copy.moreSockets = moreSockets != null ? new List<float>(moreSockets) : new List<float>();
            return copy;
        }

        /// <summary>How many sockets stand out of this sleeve: the first, and up to two more.</summary>
        public int SocketCount => 1 + Mathf.Min(moreSockets?.Count ?? 0, MaxSockets - 1);

        /// <summary>Which way socket <paramref name="socket"/> stands out, in degrees round the stem.</summary>
        public float SocketAround(int socket) => socket <= 0 ? around : moreSockets[socket - 1];

        /// <summary>The way socket <paramref name="socket"/> stands out, level.</summary>
        public Vector3 SocketDirection(int socket)
        {
            float a = SocketAround(socket) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        /// <summary>The way the first socket stands out, level.</summary>
        public Vector3 Direction => SocketDirection(0);
    }

    [Tooltip("Pipe Connectors on the stem — each a sleeve round it with a socket a pipe's end can be linked into.")]
    public List<PipeConnector> pipeConnectors = new List<PipeConnector>();

    /// <summary>
    /// Where Pipe Connector <paramref name="index"/>'s socket mouth is, up from the tower's base
    /// (the middle of its open end), the way it faces, and its radius. False when there is none.
    /// A connector's Height counts from the stem's foot, so the tiers under it are added — the
    /// same place <see cref="Append"/> builds it.
    /// </summary>
    public bool PipeSocket(int index, out Vector3 mouth, out Vector3 facing, out float radius) =>
        PipeSocket(index, 0, out mouth, out facing, out radius);

    /// <summary>The same, for socket <paramref name="socket"/> of connector <paramref name="index"/> (0 = its first).</summary>
    public bool PipeSocket(int index, int socket, out Vector3 mouth, out Vector3 facing, out float radius)
    {
        mouth = facing = default; radius = 0f;
        if (pipeConnectors == null || index < 0 || index >= pipeConnectors.Count || pipeConnectors[index] == null)
            return false;

        var c = pipeConnectors[index];
        if (socket < 0 || socket >= c.SocketCount) return false;
        facing = c.SocketDirection(socket);
        radius = Mathf.Max(0.001f, c.socketRadius);
        mouth  = Vector3.up * (TiersHeight + c.height) + facing * (SleeveOuter(c) + Mathf.Max(0f, c.socketLength));
        return true;
    }

    /// <summary>How tall the lower ramp, base, upper ramp and second base stand together — where the stem's foot is.</summary>
    public float TiersHeight => Mathf.Max(0f, lowerRampHeight) + Mathf.Max(0f, baseHeight) +
                                Mathf.Max(0f, rampHeight) + Mathf.Max(0f, base2Height);

    // The sleeve's outside — never inside the stem.
    float SleeveOuter(PipeConnector c) => Mathf.Max(Mathf.Max(0.001f, stemRadius) + 0.0005f, c.sleeveRadius);

    /// <summary>
    /// The very top of the tower, measured up from its base — the orb's top, or the top lollipop's
    /// (or its cap's, before a preset is picked). The angel lands here, so it is worked out the same
    /// way the mesh is built.
    /// </summary>
    public float TopY
    {
        get
        {
            float orbTop = OrbCentreY + Mathf.Max(0.001f, orbRadius);
            if (!topLollipop) return orbTop;

            var top = TopLollipop();
            return top != null ? TopLollipopFootY(top) + top.TopY : Mathf.Max(orbTop, TopLollipopFootY(null));
        }
    }

    /// <summary>
    /// The orb's centre, measured up from the tower's base: the tiers stacked bottom up, then the
    /// stem, then the orb seat, then the orb seated where the top edge under it meets its surface.
    /// A turret's head turns about this point.
    /// </summary>
    public float OrbCentreY
    {
        get
        {
            float tiers = Mathf.Max(0f, lowerRampHeight) + Mathf.Max(0f, baseHeight) + Mathf.Max(0f, rampHeight) + Mathf.Max(0f, base2Height);
            return tiers + Mathf.Max(0f, stemHeight) + Mathf.Max(0f, orbSeatHeight) + OrbLift(SeatedRadius);
        }
    }

    /// <summary>
    /// The top lollipop as it is built: its preset whole — its own Destruction, Inner Lollipop and
    /// Top Lollipop left off, so nothing nests — at Top Lollipop Scale. Null when it is off or has
    /// no preset.
    /// </summary>
    LollipopTower TopLollipop()
    {
        if (!topLollipop || topLollipopPreset == null || topLollipopPreset.tower == null) return null;
        return WholeFrom(topLollipopPreset).Scaled(Mathf.Max(0.001f, topLollipopScale));
    }

    /// <summary><paramref name="preset"/>'s tower with its Destruction, Inner Lollipop and Top Lollipop off.</summary>
    static LollipopTower WholeFrom(LollipopTowerPreset preset)
    {
        var tower = preset.Build();
        tower.destruction   = false;
        tower.innerLollipop = false;
        tower.topLollipop   = false;
        tower.pipeConnectors = new List<PipeConnector>();   // a nested lollipop is never piped into
        return tower;
    }

    /// <summary>
    /// Where the top lollipop's base stands, up from the tower's base: the cap's flat top, or — with
    /// no cap — sunk into the orb so the rim of <paramref name="top"/>'s foot lies on its surface.
    /// </summary>
    float TopLollipopFootY(LollipopTower top)
    {
        if (capHeight > 0f)
            return OrbCentreY + OrbLift(Mathf.Max(0.001f, capRadius)) + capHeight;
        return OrbCentreY + OrbLift(top != null ? Mathf.Max(0.001f, top.FootRadius) : 0f);
    }

    /// <summary>
    /// A Top Lollipop Scale that suits this orb for <paramref name="preset"/>: the top lollipop
    /// stands as tall as the orb's radius. Filled in when a preset is picked; edited freely after.
    /// </summary>
    public float TopLollipopFitScale(LollipopTowerPreset preset)
    {
        if (preset == null || preset.tower == null) return topLollipopScale;
        return Mathf.Max(0.001f, Mathf.Max(0.001f, orbRadius) / Mathf.Max(0.001f, WholeFrom(preset).TopY));
    }

    /// <summary>The radius of the top edge the orb sits on: the orb seat's, or the stem's when there is none.</summary>
    float SeatedRadius => orbSeatHeight > 0f ? Mathf.Max(0.001f, orbSeatRadius) : Mathf.Max(0.001f, stemRadius);

    /// <summary>Half the doughnut's thickness: half its ring's depth, front to back.</summary>
    float DoughnutTube => Mathf.Clamp(doughnutThickness, 0.001f, Mathf.Max(0.001f, orbRadius)) * 0.5f;

    /// <summary>The radius of the doughnut's hole: what Thickness leaves, times Hole Scale.</summary>
    float DoughnutHole
    {
        get
        {
            float R = Mathf.Max(0.001f, orbRadius);
            return Mathf.Clamp((R - DoughnutTube * 2f) * Mathf.Max(0f, doughnutHoleScale), 0f, R * 0.98f);
        }
    }

    /// <summary>Half the doughnut ring's width, from its hole out to its outside.</summary>
    float DoughnutTubeWide => (Mathf.Max(0.001f, orbRadius) - DoughnutHole) * 0.5f;

    /// <summary>
    /// The widest top edge the orb closes over — the sphere's radius, or the doughnut ring's, cut
    /// across. A stem or orb seat this wide or wider pokes out past it, so it is capped.
    /// </summary>
    float OrbMeetRadius => orbShape == OrbShape.Doughnut ? DoughnutTube : Mathf.Max(0.001f, orbRadius);

    /// <summary>
    /// How far above a top edge of radius <paramref name="r"/> the orb's centre sits, so that edge
    /// lies on its surface. A doughnut's underside curves two ways, so the edge is lifted only as
    /// far as its shallowest point allows: it meets the doughnut across the ring and sinks just
    /// inside it along the ring. The orb is the same above as below, so this is also how far above
    /// the centre a cap's foot of radius <paramref name="r"/> sits on its top.
    /// </summary>
    float OrbLift(float r)
    {
        float R = Mathf.Max(0.001f, orbRadius);
        if (orbShape != OrbShape.Doughnut) return Mathf.Sqrt(Mathf.Max(0f, R * R - r * r));

        float t  = DoughnutTube;                           // half its depth, across the ring
        float tw = DoughnutTubeWide;                       // half its width, hole to outside
        float Rm = R - tw;                                 // out to the middle of the ring
        r = Mathf.Min(r, t);

        // The edge is round, so which way the hole faces never changes how far up it sits.
        float lift = float.MaxValue;
        for (int i = 0; i <= 32; i++)
        {
            float a     = i * Mathf.PI * 0.5f / 32;
            float along = r * Mathf.Cos(a);                // along the ring
            float cross = r * Mathf.Sin(a);                // across it
            float c     = cross / t;
            float reach = Rm + tw * Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
            lift = Mathf.Min(lift, Mathf.Sqrt(Mathf.Max(0f, reach * reach - along * along)));
        }
        return lift;
    }

    /// <summary>
    /// How far the tower reaches out at its foot — the lower ramp's radius when there is one and it
    /// is wider, otherwise the base's.
    /// </summary>
    public float FootRadius
        => lowerRampHeight > 0f ? Mathf.Max(baseRadius, lowerRampRadius) : baseRadius;

    public LollipopTower Clone()
    {
        var copy = (LollipopTower)MemberwiseClone();
        copy.holes = holes?.ConvertAll(h => h?.Clone()) ?? new List<Hole>();
        copy.pipeConnectors = pipeConnectors?.ConvertAll(c => c?.Clone()) ?? new List<PipeConnector>();
        return copy;
    }

    /// <summary>
    /// A copy with every size multiplied by <paramref name="scale"/> — the placement's own scale,
    /// which is kept on the placement and never saved into a preset. 0 or below counts as 1, so
    /// placements saved before the scale existed keep their size.
    /// </summary>
    public LollipopTower Scaled(float scale)
    {
        var copy = Clone();
        if (scale <= 0f || Mathf.Approximately(scale, 1f)) return copy;
        float s = scale;

        copy.stemRadius  *= s;
        copy.stemHeight  *= s;
        copy.orbRadius   *= s;
        copy.lowerRampHeight *= s;
        copy.lowerRampRadius *= s;
        copy.baseRadius  *= s;
        copy.baseHeight  *= s;
        copy.rampHeight  *= s;
        copy.base2Radius *= s;
        copy.base2Height *= s;
        copy.orbSeatHeight *= s;
        copy.orbSeatRadius *= s;
        copy.doughnutThickness *= s;
        copy.topLollipopScale *= s;
        copy.capHeight    *= s;
        copy.capRadius    *= s;
        copy.capTopRadius *= s;
        copy.holeEdgeThickness *= s;
        foreach (var c in copy.pipeConnectors)
        {
            if (c == null) continue;
            c.height       *= s;
            c.sleeveRadius *= s;
            c.sleeveLength *= s;
            c.socketRadius *= s;
            c.socketLength *= s;
            c.socketWall   *= s;
        }
        return copy;
    }

    // Procedural Generation > Complexity (GeneratedMeshComplexity) — were fixed at 24 and 16.
    static int Sides    => GeneratedMeshComplexity.Current.TowerSides;
    static int OrbRings => GeneratedMeshComplexity.Current.TowerOrbRings;

    /// <summary>
    /// The tower on its own, base at the origin, carrying the river run stone shading. Each part
    /// takes the stone colour <paramref name="shading"/> gives it; null leaves them worked out.
    /// <paramref name="rimTopY"/> is the rivers' rim top above the base — 0 for a tower standing
    /// on a rim, the water's depth for one standing on the water.
    /// </summary>
    public Mesh Build(RiverRunShadingSettings shading = null, float rimTopY = 0f)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();
        var kinds = new List<float>();
        var parts = new List<int>();
        var towerParts = new List<TowerScalePart>();
        var designations = new List<StoneDesignation>();

        Append(verts, norms, uvs, tris, Vector3.zero, kinds, shading, parts, towerParts: towerParts,
               designations: designations);

        var mesh = new Mesh { name = "LollipopTower" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        // River run stone shading, read off its base, with each part's colour as the settings say.
        // The Pipe Connectors carry their own Designation; everything else the tower's.
        return RiverMeshBuilder.ShadeAsStone(mesh, rimTopY, 0f, kinds, parts,
                                             designation: RiverRunShadingSettings.TowerAs(shading),
                                             faceDesignations: designations,
                                             faceTowerParts: towerParts);
    }

    /// <summary>
    /// Adds the tower into a mesh being built, its base standing at <paramref name="basePos"/>.
    /// <paramref name="kinds"/>, when given, is filled to one entry per triangle in
    /// <paramref name="tris"/> — any triangles already there get Auto (worked out as usual), and the
    /// tower's own get the stone colour <paramref name="shading"/> names for their part.
    /// <paramref name="parts"/>, when given, is filled the same way with which tier each face is
    /// on — lower ramp, base, upper ramp, second base — so the stone shading draws a seam at every join between
    /// them, however steep the ramp. Faces already there, and the stem and orb, are part 0.
    /// <paramref name="towerParts"/>, when given, is filled the same way with which faces are the
    /// orb and the stem, for their Scale Overrides; everything else is None.
    /// </summary>
    public void Append(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                       Vector3 basePos, List<float> kinds = null, RiverRunShadingSettings shading = null,
                       List<int> parts = null, bool withOrb = true,
                       string upperRampLabel = "Upper Ramp", string stemLabel = "Stem",
                       string tierLabel = null, string orbLabel = "Orb",
                       List<TowerScalePart> towerParts = null,
                       string seatLabel = "Orb Seat", string doughnutLabel = "Doughnut",
                       List<StoneDesignation> designations = null)
    {
        // With <designations>, the tower's faces are marked the tower's Designation and its Pipe
        // Connectors their own. A caller with faces of its own designates them before calling.
        var towerAs = RiverRunShadingSettings.TowerAs(shading);

        var sideKind = shading != null ? shading.towerBaseSides : StoneFaceKind.Auto;
        var capKind  = shading != null ? shading.towerBaseTop   : StoneFaceKind.Auto;
        var stemKind = shading != null ? shading.towerStem : StoneFaceKind.Auto;
        var lowerRampKind = shading != null ? shading.towerLowerRamp : StoneFaceKind.Auto;
        var upperRampKind = shading != null ? shading.towerUpperRamp : StoneFaceKind.Auto;
        var lowerRampTopKind = shading != null ? shading.towerLowerRampTop    : StoneFaceKind.Auto;
        var upperRampTopKind = shading != null ? shading.towerUpperRampTop    : StoneFaceKind.Auto;
        var base2SideKind    = shading != null ? shading.towerSecondBaseSides : StoneFaceKind.Auto;
        var base2CapKind     = shading != null ? shading.towerSecondBaseTop   : StoneFaceKind.Auto;
        var seatKind         = shading != null ? shading.towerOrbSeat         : StoneFaceKind.D;
        var doughnutKind     = shading != null ? shading.towerDoughnut        : StoneFaceKind.D;

        StoneFaces.Tag(kinds, tris, StoneFaceKind.Auto);
        StoneFaces.Part(parts, tris, 0);
        PartLabels.Mark(null, verts, tris);

        float r     = Mathf.Max(0.001f, stemRadius);
        float h     = Mathf.Max(0f, stemHeight);
        float seatH = Mathf.Max(0f, orbSeatHeight);
        float seatR = Mathf.Max(0.001f, orbSeatRadius);
        float meet  = OrbMeetRadius;

        // ── Lower ramp, base, upper ramp and second base, bottom up — each off at zero height. A
        //    tier is capped unless the one on it covers its whole top ──
        float lh  = Mathf.Max(0f, lowerRampHeight);
        float lr  = Mathf.Max(0.001f, lowerRampRadius);
        float bh  = Mathf.Max(0f, baseHeight);
        float br  = Mathf.Max(0.001f, baseRadius);
        float rh  = Mathf.Max(0f, rampHeight);
        float b2h = Mathf.Max(0f, base2Height);
        float b2r = Mathf.Max(0.001f, base2Radius);

        // The base's top is open only when the upper ramp, or a second base at least as wide,
        // stands on it — and the lower ramp's top the same, when there is no base between.
        bool baseCapped = rh <= 0f && (b2h <= 0f || b2r < br);

        if (lh > 0f)
            AppendRing(verts, norms, uvs, tris, kinds, parts, 4, ref basePos, lr, br, lh,
                       bh <= 0f && baseCapped, lowerRampKind, lowerRampTopKind, tierLabel ?? "Lower Ramp");
        if (bh > 0f)
            AppendRing(verts, norms, uvs, tris, kinds, parts, 1, ref basePos, br, br, bh,
                       baseCapped, sideKind, capKind, tierLabel ?? "Base");
        if (rh > 0f)
            AppendRing(verts, norms, uvs, tris, kinds, parts, 2, ref basePos, br, b2r, rh,
                       b2h <= 0f, upperRampKind, upperRampTopKind, tierLabel ?? upperRampLabel);
        if (b2h > 0f)
            AppendRing(verts, norms, uvs, tris, kinds, parts, 3, ref basePos, b2r, b2r, b2h,
                       true, base2SideKind, base2CapKind, tierLabel ?? "Base 2");

        // ── Stem: smooth sides, one column doubled at the seam so u runs round unbroken ──
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        if (h > 0f)
        {
            int start = verts.Count;
            for (int i = 0; i <= Sides; i++)
            {
                float   a = i * Mathf.PI * 2f / Sides;
                Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float   u = a * r;

                verts.Add(basePos + n * r);                   norms.Add(n); uvs.Add(new Vector2(u, 0f));
                verts.Add(basePos + n * r + Vector3.up * h);  norms.Add(n); uvs.Add(new Vector2(u, h));
            }
            for (int i = 0; i < Sides; i++)
            {
                int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                AddTri(tris, verts, norms, b0, t0, t1);
                AddTri(tris, verts, norms, b0, t1, b1);
            }

            // A stem wider than its orb pokes out past it, so it is capped. An orb seat on it
            // closes it instead.
            if (seatH <= 0f && r >= meet)
            {
                int centre = verts.Count;
                verts.Add(basePos + Vector3.up * h); norms.Add(Vector3.up); uvs.Add(Vector2.zero);
                for (int i = 0; i <= Sides; i++)
                {
                    float a = i * Mathf.PI * 2f / Sides;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    verts.Add(basePos + d + Vector3.up * h); norms.Add(Vector3.up); uvs.Add(new Vector2(d.x, d.z));
                }
                for (int i = 0; i < Sides; i++)
                    AddTri(tris, verts, norms, centre, centre + 1 + i, centre + 2 + i);
            }

            StoneFaces.Tag(kinds, tris, stemKind);
            StoneFaces.Part(parts, tris, 0);
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.Stem);
            PartLabels.Mark(stemLabel, verts, tris);
        }

        // ── Pipe Connectors: a sleeve round the stem and a socket standing out of it, each their
        //    own Designation ──
        if (pipeConnectors != null && pipeConnectors.Count > 0)
        {
            StoneFaces.Designate(designations, tris, towerAs);
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
            foreach (var c in pipeConnectors)
                if (c != null) AppendPipeConnector(verts, norms, uvs, tris, kinds, parts, towerParts, shading,
                                                   basePos, c);   // basePos has climbed the tiers: the stem's foot
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
            StoneFaces.Designate(designations, tris, StoneDesignation.PipeConnectors);
        }

        // ── Orb seat: a cone from the stem's top edge out to the orb seat radius, its own part so
        //    a seam runs where it meets the stem. Capped when it is wider than the orb closes over ──
        Vector3 top = basePos + Vector3.up * h;
        if (seatH > 0f)
        {
            AppendRing(verts, norms, uvs, tris, kinds, parts, 5, ref top, r, seatR, seatH,
                       seatR >= meet, seatKind, seatKind, seatLabel);
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        }

        // ── Orb: seated so the top edge under it lies on its surface. A turret builds its own,
        //    as a separate piece that turns ──
        if (!withOrb) { StoneFaces.Designate(designations, tris, towerAs); return; }

        Vector3 orbCentre = top + Vector3.up * OrbLift(seatH > 0f ? seatR : r);
        if (orbShape == OrbShape.Doughnut)
            AppendDoughnut(verts, norms, uvs, tris, kinds, parts, towerParts, orbCentre, doughnutKind, doughnutLabel);
        else
            AppendOrbPart(verts, norms, uvs, tris, kinds, parts, shading, orbCentre,
                          Mathf.Max(0.001f, orbRadius), orbLabel, towerParts);

        if (topLollipop)
            AppendTopLollipop(verts, norms, uvs, tris, kinds, parts, towerParts, shading, orbCentre, meet);

        StoneFaces.Designate(designations, tris, towerAs);
    }

    /// <summary>
    /// One Pipe Connector, round a stem standing at <paramref name="basePos"/>: the sleeve — a short
    /// drum round the stem, closed top and bottom — and the socket — a tube standing out of it
    /// level, starting inside the stem so no gap shows, open at its mouth with a bore down to the
    /// sleeve's face when it has a wall. Sizes are the user's own: nothing is held to the stem's.
    /// </summary>
    void AppendPipeConnector(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                             List<float> kinds, List<int> parts, List<TowerScalePart> towerParts,
                             RiverRunShadingSettings shading, Vector3 basePos, PipeConnector c)
    {
        var sleeveKind = shading != null ? shading.pipeConnectorSleeve       : StoneFaceKind.D;
        var socketKind = shading != null ? shading.pipeConnectorSocket       : StoneFaceKind.D;
        var insideKind = shading != null ? shading.pipeConnectorSocketInside : StoneFaceKind.D;

        float   r      = Mathf.Max(0.001f, stemRadius);
        float   R      = SleeveOuter(c);
        float   half   = Mathf.Max(0.001f, c.sleeveLength) * 0.5f;
        Vector3 middle = basePos + Vector3.up * c.height;

        // ── Sleeve: round side, then its top and underside from the stem out ──
        Vector3 foot = middle + Vector3.down * half;
        AppendRing(verts, norms, uvs, tris, kinds, parts, 7, ref foot, R, R, half * 2f, false,
                   sleeveKind, sleeveKind, "Sleeve");
        AppendFlatRing(verts, norms, uvs, tris, middle + Vector3.up * half,   Vector3.up,   r, R);
        AppendFlatRing(verts, norms, uvs, tris, middle + Vector3.down * half, Vector3.down, r, R);
        StoneFaces.Tag(kinds, tris, sleeveKind);
        StoneFaces.Part(parts, tris, 7);
        PartLabels.Mark("Sleeve", verts, tris);

        // ── Sockets: the first, and up to two more round the sleeve, all the same size ──
        float rs     = Mathf.Max(0.001f, c.socketRadius);
        float rb     = rs - Mathf.Max(0f, c.socketWall);
        bool  bored  = c.socketWall > 0f && rb > 0.0005f && c.socketLength > 0f;
        float mouthT = R + Mathf.Max(0f, c.socketLength);

        for (int s = 0; s < c.SocketCount; s++)
        {
            Vector3 d      = c.SocketDirection(s);
            Vector3 across = Vector3.Cross(Vector3.up, d).normalized;

            // Its outside, from the stem's middle out to the mouth — the stem and sleeve hide its back.
            AppendTube(verts, norms, uvs, tris, middle, d, across, rs, 0f, mouthT, outward: true);
            AppendDisc(verts, norms, uvs, tris, middle, -d, across, rs);
            if (bored) AppendFlatRing(verts, norms, uvs, tris, middle + d * mouthT, d, rb, rs, across);
            else       AppendDisc(verts, norms, uvs, tris, middle + d * mouthT, d, across, rs);
            StoneFaces.Tag(kinds, tris, socketKind);
            StoneFaces.Part(parts, tris, 8);
            PartLabels.Mark("Socket", verts, tris);

            if (!bored) continue;

            // Its bore, from the mouth back to the sleeve's face, and the back it ends at.
            AppendTube(verts, norms, uvs, tris, middle, d, across, rb, R, mouthT, outward: false);
            AppendDisc(verts, norms, uvs, tris, middle + d * R, d, across, rb);
            StoneFaces.Tag(kinds, tris, insideKind);
            StoneFaces.Part(parts, tris, 9);
            PartLabels.Mark("Socket Inside", verts, tris);
        }
    }

    // A flat ring facing <normal>, from radius <inner> out to <outer> round <centre>. <across> is
    // one direction in its plane (any level one when the ring lies flat).
    static void AppendFlatRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                               Vector3 centre, Vector3 normal, float inner, float outer, Vector3? across = null)
    {
        Vector3 e1 = across ?? Vector3.right;
        Vector3 e2 = Vector3.Cross(normal, e1).normalized;
        int start = verts.Count;
        for (int i = 0; i <= Sides; i++)
        {
            float   a = i * Mathf.PI * 2f / Sides;
            Vector3 o = e1 * Mathf.Cos(a) + e2 * Mathf.Sin(a);
            verts.Add(centre + o * inner); norms.Add(normal); uvs.Add(new Vector2(o.x * inner, o.z * inner));
            verts.Add(centre + o * outer); norms.Add(normal); uvs.Add(new Vector2(o.x * outer, o.z * outer));
        }
        for (int i = 0; i < Sides; i++)
        {
            int i0 = start + i * 2, o0 = i0 + 1, i1 = i0 + 2, o1 = i0 + 3;
            AddTri(tris, verts, norms, i0, o0, o1);
            AddTri(tris, verts, norms, i0, o1, i1);
        }
    }

    // A round disc of <radius> round <centre>, facing <normal>.
    static void AppendDisc(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                           Vector3 centre, Vector3 normal, Vector3 across, float radius)
    {
        Vector3 e2 = Vector3.Cross(normal, across).normalized;
        int c0 = verts.Count;
        verts.Add(centre); norms.Add(normal); uvs.Add(Vector2.zero);
        for (int i = 0; i <= Sides; i++)
        {
            float   a = i * Mathf.PI * 2f / Sides;
            Vector3 o = (across * Mathf.Cos(a) + e2 * Mathf.Sin(a)) * radius;
            verts.Add(centre + o); norms.Add(normal); uvs.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
        }
        for (int i = 0; i < Sides; i++)
            AddTri(tris, verts, norms, c0, c0 + 1 + i, c0 + 2 + i);
    }

    // A tube of <radius> along <axis> from <from> to <to> past <centre>, its faces looking out
    // (or in, for a bore).
    static void AppendTube(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                           Vector3 centre, Vector3 axis, Vector3 across, float radius, float from, float to,
                           bool outward)
    {
        Vector3 e2 = Vector3.Cross(axis, across).normalized;
        int start = verts.Count;
        for (int i = 0; i <= Sides; i++)
        {
            float   a = i * Mathf.PI * 2f / Sides;
            Vector3 o = across * Mathf.Cos(a) + e2 * Mathf.Sin(a);
            Vector3 n = outward ? o : -o;
            float   u = a * radius;
            verts.Add(centre + axis * from + o * radius); norms.Add(n); uvs.Add(new Vector2(u, from));
            verts.Add(centre + axis * to   + o * radius); norms.Add(n); uvs.Add(new Vector2(u, to));
        }
        for (int i = 0; i < Sides; i++)
        {
            int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            AddTri(tris, verts, norms, b0, t0, t1);
            AddTri(tris, verts, norms, b0, t1, b1);
        }
    }

    /// <summary>
    /// The cap on top of the orb — the orb seat the other way up: its foot of Cap Radius sitting on
    /// the orb's surface, in to Cap Top Radius at its flat top — and the top lollipop standing on
    /// it, or sunk into the orb by its foot's rim when there is no cap. A cap wider than the orb
    /// closes over is closed underneath too.
    /// </summary>
    void AppendTopLollipop(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                           List<float> kinds, List<int> parts, List<TowerScalePart> towerParts,
                           RiverRunShadingSettings shading, Vector3 orbCentre, float meet)
    {
        const string capLabel = "Cap", stemLabel = "Top Lollipop Stem", baseLabel = "Top Lollipop Base",
                     orbLabel = "Top Lollipop Orb";
        var capKind = shading != null ? shading.towerCap : StoneFaceKind.D;
        var top     = TopLollipop();
        float orbY  = OrbCentreY;

        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        if (capHeight > 0f)
        {
            float   capR = Mathf.Max(0.001f, capRadius);
            Vector3 foot = orbCentre + Vector3.up * OrbLift(capR);
            if (capR >= meet)
            {
                int centre = verts.Count;
                verts.Add(foot); norms.Add(Vector3.down); uvs.Add(Vector2.zero);
                for (int i = 0; i <= Sides; i++)
                {
                    float   a = i * Mathf.PI * 2f / Sides;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * capR;
                    verts.Add(foot + d); norms.Add(Vector3.down); uvs.Add(new Vector2(d.x, d.z));
                }
                for (int i = 0; i < Sides; i++)
                    AddTri(tris, verts, norms, centre, centre + 1 + i, centre + 2 + i);
                StoneFaces.Tag(kinds, tris, capKind);
                StoneFaces.Part(parts, tris, 6);
                PartLabels.Mark(capLabel, verts, tris);
            }
            AppendRing(verts, norms, uvs, tris, kinds, parts, 6, ref foot, capR, Mathf.Max(0.001f, capTopRadius),
                       capHeight, true, capKind, capKind, capLabel);
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        }

        if (top == null) return;
        Vector3 basePos = orbCentre + Vector3.up * (TopLollipopFootY(top) - orbY);
        top.Append(verts, norms, uvs, tris, basePos, kinds, RiverRunShadingSettings.ForTopLollipop(shading), parts,
                   stemLabel: stemLabel, tierLabel: baseLabel, orbLabel: orbLabel,
                   seatLabel: stemLabel, doughnutLabel: orbLabel);
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
    }

    // Procedural Generation > Complexity — were fixed at 20 (round the doughnut) and 10 (round its ring).
    static int DoughnutSides     => GeneratedMeshComplexity.Current.TowerDoughnutSides;
    static int DoughnutTubeSides => GeneratedMeshComplexity.Current.TowerDoughnutTubeSides;

    /// <summary>
    /// The doughnut in place of the orb: a ring standing upright like a wheel round
    /// <paramref name="centre"/>, its hole looking forward (along z) turned by Hole Angle round the
    /// upright, Orb Radius out to its outside, Doughnut Thickness its depth, and Hole Scale sizing
    /// the hole (the ring's cut goes oval when the hole is scaled). Its seam runs round the ring at
    /// the very bottom, where the stem comes in. Never broken — Destruction is the sphere's.
    /// </summary>
    void AppendDoughnut(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                        List<float> kinds, List<int> parts, List<TowerScalePart> towerParts,
                        Vector3 centre, StoneFaceKind kind, string label)
    {
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);

        float t  = DoughnutTube;                           // half its depth, front to back
        float tw = DoughnutTubeWide;                       // half its width, hole to outside
        float Rm = Mathf.Max(0.001f, orbRadius) - tw;      // out to the middle of the ring
        float uvT = (t + tw) * 0.5f;

        Quaternion turn    = Quaternion.Euler(0f, doughnutHoleAngle, 0f);
        Vector3    right   = turn * Vector3.right;
        Vector3    forward = turn * Vector3.forward;

        int start = verts.Count, cols = DoughnutTubeSides + 1;
        for (int i = 0; i <= DoughnutSides; i++)
        {
            float   a   = i * Mathf.PI * 2f / DoughnutSides;                  // 0 at the bottom
            Vector3 outward = right * Mathf.Sin(a) + Vector3.down * Mathf.Cos(a); // out from the hole
            for (int j = 0; j <= DoughnutTubeSides; j++)
            {
                float   b  = j * Mathf.PI * 2f / DoughnutTubeSides;
                float   cb = Mathf.Cos(b), sb = Mathf.Sin(b);
                Vector3 n  = (outward * (cb * t) + forward * (sb * tw)).normalized;
                verts.Add(centre + outward * (Rm + cb * tw) + forward * (sb * t));
                norms.Add(n);
                uvs.Add(new Vector2(a * Rm, b * uvT));
            }
        }
        for (int i = 0; i < DoughnutSides; i++)
        {
            for (int j = 0; j < DoughnutTubeSides; j++)
            {
                int p = start + i * cols + j, q = p + 1;
                int s = p + cols,             u = s + 1;
                AddTri(tris, verts, norms, p, q, u);
                AddTri(tris, verts, norms, p, u, s);
            }
        }

        StoneFaces.Tag(kinds, tris, kind);
        StoneFaces.Part(parts, tris, 0);
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        PartLabels.Mark(label, verts, tris);
    }

    /// <summary>
    /// The orb on its own — no tiers, no stem — centred on the origin, carrying the river run stone
    /// shading: a Structure Sphere. Whole, or broken with its holes when Destruction is on.
    /// <paramref name="rimTopY"/> is the rivers' rim top above the orb's centre.
    /// </summary>
    public Mesh BuildOrbAlone(RiverRunShadingSettings shading = null, float rimTopY = 0f)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();
        var kinds = new List<float>();
        var parts = new List<int>();

        AppendOrbPart(verts, norms, uvs, tris, kinds, parts, shading, Vector3.zero,
                      Mathf.Max(0.001f, orbRadius), "Orb");

        var mesh = new Mesh { name = "StructureSphere" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        return RiverMeshBuilder.ShadeAsStone(mesh, rimTopY, 0f, kinds, parts,
                                             designation: RiverRunShadingSettings.TowerAs(shading));
    }

    /// <summary>
    /// The orb, centred on <paramref name="orbCentre"/>: whole, or — with Destruction on — the
    /// hollow shell with its holes, and the inner lollipop when that is on. Only the orb's outside
    /// is marked Orb in <paramref name="towerParts"/>: the inside, the hole edge and the inner
    /// lollipop are parts of their own.
    /// </summary>
    void AppendOrbPart(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                       List<float> kinds, List<int> parts, RiverRunShadingSettings shading,
                       Vector3 orbCentre, float R, string orbLabel,
                       List<TowerScalePart> towerParts = null)
    {
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);

        var orbKind = shading != null ? shading.towerOrb : StoneFaceKind.Auto;
        if (!destruction)
        {
            AppendOrb(verts, norms, uvs, tris, orbCentre, R);

            StoneFaces.Tag(kinds, tris, orbKind);
            StoneFaces.Part(parts, tris, 0);
            StoneFaces.TowerPart(towerParts, tris, TowerScalePart.Orb);
            PartLabels.Mark(orbLabel, verts, tris);
            return;
        }

        var insideKind = shading != null ? shading.towerOrbInside   : StoneFaceKind.D;
        var edgeKind   = shading != null ? shading.towerOrbHoleEdge : StoneFaceKind.D;
        AppendBrokenOrb(verts, norms, uvs, tris, kinds, parts, orbCentre, R, orbKind, insideKind, edgeKind,
                        towerParts);

        if (innerLollipop)
            AppendInnerLollipop(verts, norms, uvs, tris, kinds, parts, shading, orbCentre, R);
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
    }

    /// <summary>
    /// The small lollipop standing inside the broken orb: <see cref="innerLollipopPreset"/>, built
    /// whole (its own Destruction and Inner Lollipop ignored, so nothing nests again), scaled to
    /// Inner Lollipop Size of the hollow's height above where it stands. It stands on the lowest
    /// point of the hollow, raised just enough that the rim of its foot sits on the curved floor
    /// all the way round.
    /// </summary>
    void AppendInnerLollipop(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                             List<float> kinds, List<int> parts, RiverRunShadingSettings shading,
                             Vector3 centre, float R)
    {
        if (innerLollipopPreset == null || innerLollipopPreset.tower == null) return;

        var inner = innerLollipopPreset.Build();
        inner.destruction   = false;
        inner.innerLollipop = false;
        inner.topLollipop   = false;
        inner.pipeConnectors = new List<PipeConnector>();

        float Ri     = R - Mathf.Clamp(holeEdgeThickness, 0.001f, R * 0.9f);
        float height = Mathf.Max(0.001f, inner.TopY);
        float foot   = Mathf.Max(0.001f, inner.FootRadius);
        float size   = Mathf.Clamp(innerLollipopSize, 0.05f, 1f);

        // The wider it stands, the higher its foot's rim meets the floor, and the less room above
        // it — so the scale and the lift are settled together.
        float scale = size * 2f * Ri / height, lift = 0f;
        for (int i = 0; i < 8; i++)
        {
            float f = Mathf.Min(foot * scale, Ri);
            lift  = Ri - Mathf.Sqrt(Mathf.Max(0f, Ri * Ri - f * f));
            scale = size * (2f * Ri - lift) / height;
        }

        Vector3 basePos = centre + Vector3.up * (lift - Ri);
        inner.Scaled(scale).Append(verts, norms, uvs, tris, basePos, kinds,
                                   RiverRunShadingSettings.ForInnerLollipop(shading), parts,
                                   stemLabel: "Inner Lollipop Stem", tierLabel: "Inner Lollipop Base",
                                   orbLabel: "Inner Lollipop Orb",
                                   seatLabel: "Inner Lollipop Stem", doughnutLabel: "Inner Lollipop Orb");
    }

    // Procedural Generation > Complexity — were fixed at 96, 48 and 256.
    static int ShellSides => GeneratedMeshComplexity.Current.TowerBrokenOrbSides;   // the broken orb's grid, round it
    static int ShellRings => GeneratedMeshComplexity.Current.TowerBrokenOrbRings;   // and top to bottom
    static int EdgeSteps  => GeneratedMeshComplexity.Current.TowerHoleEdgeSteps;    // each hole's edge, looked up round it

    /// <summary>
    /// The orb with Destruction on: a hollow shell of radius <paramref name="R"/>, its inside
    /// Hole Edge Thickness in, with every hole broken through it. The shell is a grid of rings and
    /// columns over the orb. Where a hole's edge crosses a grid line, the edge point is found on it
    /// exactly, so the edge follows each hole's rounded shapes whatever the grid. Holes that overlap
    /// join into one. The edge band joins the outside to the inside straight in towards the centre,
    /// all the way round each opening.
    /// </summary>
    void AppendBrokenOrb(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                         List<float> kinds, List<int> parts, Vector3 centre, float R,
                         StoneFaceKind orbKind, StoneFaceKind insideKind, StoneFaceKind edgeKind,
                         List<TowerScalePart> towerParts = null)
    {
        float Ri  = R - Mathf.Clamp(holeEdgeThickness, 0.001f, R * 0.9f);
        var   cut = new HoleCut(Holes);

        // ── The grid: each point's direction from the centre, its round-and-down for the uvs, and
        //    how far it is from the nearest hole (below 0 = in one) ──
        int cols   = ShellSides + 1;
        var dirs   = new List<Vector3>();
        var lonLat = new List<Vector2>();
        var away   = new List<float>();
        for (int ring = 0; ring <= ShellRings; ring++)
        {
            float lat = Mathf.PI * ring / ShellRings;           // 0 at the top, pi at the bottom
            for (int i = 0; i <= ShellSides; i++)
            {
                // The seam's two columns and each pole's points are the very same directions, so the
                // edge points found beside them land on the same spot too.
                float   lon = i * Mathf.PI * 2f / ShellSides;
                float   way = i % ShellSides * Mathf.PI * 2f / ShellSides;
                Vector3 n   = ring == 0          ? Vector3.up
                            : ring == ShellRings ? Vector3.down
                            : new Vector3(Mathf.Sin(lat) * Mathf.Cos(way), Mathf.Cos(lat),
                                          Mathf.Sin(lat) * Mathf.Sin(way));
                dirs.Add(n);
                lonLat.Add(new Vector2(lon, Mathf.PI - lat));
                away.Add(cut.Away(n));
            }
        }

        var shell     = new List<int>();                       // the shell's triangles, in points
        var onSide    = new Dictionary<long, int>();           // grid side → the edge point on it
        var sidePoint = new Dictionary<long, int>();           // the same, sides at the seam as one
        var next      = new Dictionary<long, long>();          // edge point → the next one round its opening
        var poly      = new List<(int point, long side)>();    // side −1 = a grid point
        var piece     = new List<(int point, long side)>();

        int  Grid(int ring, int i) => ring * cols + i;
        long Seamless(int ring, int i) => ring * ShellSides + i % ShellSides;
        long Pair(long a, long b)      => Math.Min(a, b) * 100000L + Math.Max(a, b);

        var cr = new int[4];
        var ci = new int[4];
        var solid = new bool[4];
        for (int ring = 0; ring < ShellRings; ring++)
        {
            for (int i = 0; i < ShellSides; i++)
            {
                cr[0] = ring;     ci[0] = i;
                cr[1] = ring;     ci[1] = i + 1;
                cr[2] = ring + 1; ci[2] = i + 1;
                cr[3] = ring + 1; ci[3] = i;

                int count = 0;
                for (int k = 0; k < 4; k++)
                {
                    solid[k] = away[Grid(cr[k], ci[k])] > 0f;
                    if (solid[k]) count++;
                }
                if (count == 0) continue;

                // Round the cell: its shell corners, and an edge point on every side a hole's edge crosses.
                poly.Clear();
                for (int k = 0; k < 4; k++)
                {
                    int b = (k + 1) & 3;
                    if (solid[k]) poly.Add((Grid(cr[k], ci[k]), -1));
                    if (solid[k] != solid[b]) poly.Add(EdgePoint(cr[k], ci[k], cr[b], ci[b]));
                }

                // Two shell corners facing each other across the cell: joined through its middle
                // unless the middle is in a hole, then each on its own.
                bool facing = count == 2 && solid[0] == solid[2];
                Vector3 middle = (dirs[Grid(cr[0], ci[0])] + dirs[Grid(cr[1], ci[1])] +
                                  dirs[Grid(cr[2], ci[2])] + dirs[Grid(cr[3], ci[3])]).normalized;
                if (facing && cut.Away(middle) <= 0f)
                {
                    for (int k = 0; k < poly.Count; k++)
                    {
                        if (poly[k].side != -1) continue;
                        piece.Clear();
                        piece.Add(poly[(k + poly.Count - 1) % poly.Count]);
                        piece.Add(poly[k]);
                        piece.Add(poly[(k + 1) % poly.Count]);
                        Fill(piece);
                    }
                }
                else Fill(poly);
            }
        }

        // ── Outside, then inside: the same shell, the inside facing in ──
        AppendShell(R, 1f);
        StoneFaces.Tag(kinds, tris, orbKind);
        StoneFaces.Part(parts, tris, 0);
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.Orb);
        PartLabels.Mark("Orb", verts, tris);

        AppendShell(Ri, -1f);
        StoneFaces.Tag(kinds, tris, insideKind);
        StoneFaces.Part(parts, tris, 0);
        StoneFaces.TowerPart(towerParts, tris, TowerScalePart.None);
        PartLabels.Mark("Orb Inside", verts, tris);

        // ── Edge band: walked round each opening, outside edge to inside edge, facing into the hole ──
        var walked = new HashSet<long>();
        foreach (long first in new List<long>(next.Keys))
        {
            if (walked.Contains(first)) continue;

            var  loop   = new List<long> { first };
            bool closed = false;
            walked.Add(first);
            for (long at = first; next.TryGetValue(at, out long ahead); at = ahead)
            {
                if (ahead == first) { closed = true; break; }
                if (!walked.Add(ahead)) break;
                loop.Add(ahead);
            }
            if (loop.Count < 2) continue;

            int     n     = loop.Count;
            int     steps = closed ? n + 1 : n;
            int     start = verts.Count;
            float   u     = 0f;
            Vector3 last  = Vector3.zero;
            for (int j = 0; j < steps; j++)
            {
                Vector3 p      = dirs[sidePoint[loop[j % n]]];
                Vector3 before = dirs[sidePoint[loop[closed ? (j + n - 1) % n : Mathf.Max(0, j - 1)]]];
                Vector3 after  = dirs[sidePoint[loop[closed ? (j + 1) % n : Mathf.Min(n - 1, j + 1)]]];
                if (j > 0) u += Vector3.Distance(p, last) * R;
                last = p;

                // Facing straight down the slope into the hole, read off the holes themselves so it
                // turns smoothly however unevenly the edge points fall. Where that can't be read, the
                // way round instead: walked with the shell on the left, the hole is on the right.
                Vector3 t1 = Vector3.Cross(p, Mathf.Abs(p.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 t2 = Vector3.Cross(p, t1);
                const float Step = 5e-4f;
                Vector3 face = -(t1 * (cut.Away((p + t1 * Step).normalized) - cut.Away((p - t1 * Step).normalized)) +
                                 t2 * (cut.Away((p + t2 * Step).normalized) - cut.Away((p - t2 * Step).normalized)));
                if (face.sqrMagnitude < 1e-14f) face = Vector3.Cross(after - before, p);
                face = face.sqrMagnitude > 1e-14f ? face.normalized : p;

                verts.Add(centre + p * R);  norms.Add(face); uvs.Add(new Vector2(u, R));
                verts.Add(centre + p * Ri); norms.Add(face); uvs.Add(new Vector2(u, Ri));
            }
            // Wound by each step's own facing, not its corners' smoothed normals — at a sharp turn in
            // the edge those can lean far enough to turn a step round.
            for (int j = 0; j < steps - 1; j++)
            {
                int     o0     = start + j * 2, i0 = o0 + 1, o1 = o0 + 2, i1 = o0 + 3;
                Vector3 facing = Vector3.Cross(verts[o1] - verts[o0], verts[o0] - centre);
                AddTriFacing(o0, i0, i1, facing);
                AddTriFacing(o0, i1, o1, facing);
            }
        }
        StoneFaces.Tag(kinds, tris, edgeKind);
        StoneFaces.Part(parts, tris, 0);
        PartLabels.Mark("Orb Hole Edge", verts, tris);

        // The edge point on the grid side from (ra, ia) to (rb, ib), found once and shared by both
        // cells beside it: halved in on until it is within a hair of the hole's edge.
        (int point, long side) EdgePoint(int ra, int ia, int rb, int ib)
        {
            // Searched from the same end whichever cell asks — the seam's two columns are different
            // sides with the same points, and must find the very same spot.
            if (Seamless(ra, ia) > Seamless(rb, ib)) { (ra, rb) = (rb, ra); (ia, ib) = (ib, ia); }

            int  ga  = Grid(ra, ia), gb = Grid(rb, ib);
            long key = Pair(ga, gb);
            long seamless = Pair(Seamless(ra, ia), Seamless(rb, ib));
            if (onSide.TryGetValue(key, out int found)) return (found, seamless);

            Vector3 a = dirs[ga], b = dirs[gb];
            bool  aSolid = away[ga] > 0f;
            float lo = 0f, hi = 1f;
            for (int step = 0; step < 20; step++)
            {
                float mid = (lo + hi) * 0.5f;
                if (cut.Away(Vector3.Lerp(a, b, mid).normalized) > 0f == aSolid) lo = mid;
                else                                                             hi = mid;
            }
            // Never right on a grid point, or the cells beside it get slivers next to nothing.
            float t = Mathf.Clamp((lo + hi) * 0.5f, 0.02f, 0.98f);

            int point = dirs.Count;
            dirs.Add(Vector3.Lerp(a, b, t).normalized);
            lonLat.Add(Vector2.Lerp(lonLat[ga], lonLat[gb], t));
            away.Add(0f);
            onSide[key] = point;
            if (!sidePoint.ContainsKey(seamless)) sidePoint[seamless] = point;
            return (point, seamless);
        }

        // One convex piece of a cell, fanned into triangles. Its outline runs round the cell the
        // same way every time — anticlockwise seen from outside — so each side of it from one edge
        // point to the next runs along a hole's edge with the shell on its left.
        void Fill(List<(int point, long side)> outline)
        {
            for (int k = 1; k + 1 < outline.Count; k++)
            {
                int a = outline[0].point, b = outline[k].point, c = outline[k + 1].point;
                if (Vector3.Cross(dirs[b] - dirs[a], dirs[c] - dirs[a]).sqrMagnitude < 1e-14f) continue;
                shell.Add(a); shell.Add(b); shell.Add(c);
            }
            for (int k = 0; k < outline.Count; k++)
            {
                long a = outline[k].side, b = outline[(k + 1) % outline.Count].side;
                if (a == -1 || b == -1 || a == b) continue;
                next[a] = b;
            }
        }

        void AddTriFacing(int a, int b, int c, Vector3 facing)
        {
            if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), facing) >= 0f)
                 { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }

        // The shell at `radius`, its normals out (+1) or in (−1) — only the points it uses.
        void AppendShell(float radius, float facing)
        {
            var index = new Dictionary<int, int>();
            for (int k = 0; k < shell.Count; k += 3)
            {
                int a = Vertex(shell[k]), b = Vertex(shell[k + 1]), c = Vertex(shell[k + 2]);
                AddTri(tris, verts, norms, a, b, c);
            }

            int Vertex(int point)
            {
                if (index.TryGetValue(point, out int v)) return v;
                v = verts.Count;
                verts.Add(centre + dirs[point] * radius);
                norms.Add(dirs[point] * facing);
                uvs.Add(lonLat[point] * radius);
                index[point] = v;
                return v;
            }
        }
    }

    /// <summary>
    /// The orb's holes, ready to ask of any direction from the orb's centre how far it is from the
    /// nearest hole's edge.
    /// </summary>
    sealed class HoleCut
    {
        readonly List<(Vector3 middle, Vector3 e1, Vector3 e2, float[] edge)> _holes =
            new List<(Vector3, Vector3, Vector3, float[])>();

        public HoleCut(List<Hole> holes)
        {
            foreach (var hole in holes)
            {
                if (hole == null) continue;
                hole.Across(out var e1, out var e2);
                _holes.Add((hole.Middle, e1, e2, hole.EdgeAngles(EdgeSteps)));
            }
        }

        /// <summary>
        /// Radians from the nearest hole's edge, measured out from that hole's middle: below 0 inside
        /// a hole, above 0 on the shell.
        /// </summary>
        public float Away(Vector3 n)
        {
            float nearest = float.MaxValue;
            foreach (var (middle, e1, e2, edge) in _holes)
            {
                float theta = Mathf.Acos(Mathf.Clamp(Vector3.Dot(n, middle), -1f, 1f));
                float phi   = Mathf.Atan2(Vector3.Dot(n, e2), Vector3.Dot(n, e1));
                if (phi < 0f) phi += Mathf.PI * 2f;

                float f = phi / (Mathf.PI * 2f) * EdgeSteps;
                int   k = Mathf.Min((int)f, EdgeSteps - 1);
                float at = Mathf.Lerp(edge[k], edge[(k + 1) % EdgeSteps], f - k);
                nearest = Mathf.Min(nearest, theta - at);
            }
            return nearest;
        }
    }

    // A fixed number in [0, 1) for shape `i` — the same every build.
    static float Hash(int i, int salt)
    {
        float x = Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.5453f;
        return x - Mathf.Floor(x);
    }


    /// <summary>A sphere of radius <paramref name="R"/> round <paramref name="centre"/>.</summary>
    public static void AppendOrb(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                                 Vector3 centre, float R)
    {
        int orbStart = verts.Count;
        for (int ring = 0; ring <= OrbRings; ring++)
        {
            float lat = Mathf.PI * ring / OrbRings;           // 0 at the top, pi at the bottom
            for (int i = 0; i <= Sides; i++)
            {
                float   lon = i * Mathf.PI * 2f / Sides;
                Vector3 n   = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat),
                                          Mathf.Sin(lat) * Mathf.Sin(lon));
                verts.Add(centre + n * R);
                norms.Add(n);
                uvs.Add(new Vector2(lon * R, (Mathf.PI - lat) * R));
            }
        }
        int cols = Sides + 1;
        for (int ring = 0; ring < OrbRings; ring++)
        {
            for (int i = 0; i < Sides; i++)
            {
                int a = orbStart + ring * cols + i, b = a + 1;
                int c = a + cols,                   d = c + 1;
                if (ring > 0)            AddTri(tris, verts, norms, a, b, d);
                if (ring < OrbRings - 1) AddTri(tris, verts, norms, a, d, c);
            }
        }
    }

    // One round tier of the base: sides running from the bottom radius to the top radius (a
    // cylinder when they match, a ramp when they don't), capped on top when nothing stands on it.
    // Moves basePos up to its top. Every face of it, cap included, is tagged as tier `part`.
    static void AppendRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                           List<float> kinds, List<int> parts, int part, ref Vector3 basePos, float bottomR, float topR, float height,
                           bool cap, StoneFaceKind sideKind, StoneFaceKind capKind, string label)
    {
        float slant = Mathf.Sqrt(height * height + (bottomR - topR) * (bottomR - topR));
        float midR  = (bottomR + topR) * 0.5f;

        int start = verts.Count;
        for (int i = 0; i <= Sides; i++)
        {
            float   a   = i * Mathf.PI * 2f / Sides;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 n   = (dir * height + Vector3.up * (bottomR - topR)).normalized;
            float   u   = a * midR;

            verts.Add(basePos + dir * bottomR);                      norms.Add(n); uvs.Add(new Vector2(u, 0f));
            verts.Add(basePos + dir * topR + Vector3.up * height);   norms.Add(n); uvs.Add(new Vector2(u, slant));
        }
        for (int i = 0; i < Sides; i++)
        {
            int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            AddTri(tris, verts, norms, b0, t0, t1);
            AddTri(tris, verts, norms, b0, t1, b1);
        }
        StoneFaces.Tag(kinds, tris, sideKind);
        StoneFaces.Part(parts, tris, part);
        PartLabels.Mark(label, verts, tris);

        basePos += Vector3.up * height;
        if (!cap) return;

        int centre = verts.Count;
        verts.Add(basePos); norms.Add(Vector3.up); uvs.Add(Vector2.zero);
        for (int i = 0; i <= Sides; i++)
        {
            float   a = i * Mathf.PI * 2f / Sides;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * topR;
            verts.Add(basePos + d); norms.Add(Vector3.up); uvs.Add(new Vector2(d.x, d.z));
        }
        for (int i = 0; i < Sides; i++)
            AddTri(tris, verts, norms, centre, centre + 1 + i, centre + 2 + i);

        StoneFaces.Tag(kinds, tris, capKind);
        StoneFaces.Part(parts, tris, part);
        PartLabels.Mark(label, verts, tris);
    }

    // One triangle, wound so its face points the way its vertices' normals do — Unity's front
    // face is the winding whose Cross(v1-v0, v2-v0) points along the normal.
    internal static void AddTri(List<int> tris, List<Vector3> verts, List<Vector3> norms, int a, int b, int c)
    {
        Vector3 face = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        Vector3 n    = norms[a] + norms[b] + norms[c];
        if (Vector3.Dot(face, n) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
        else                            { tris.Add(a); tris.Add(c); tris.Add(b); }
    }
}
