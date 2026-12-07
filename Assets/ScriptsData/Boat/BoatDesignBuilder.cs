using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the procedural boat from a <see cref="BoatDesign"/> — one mesh per part, so each part
/// can be its own object and move on its own later (the arms into the shoulder, the mast down).
///
/// Every part is built in the boat's own space (Y up, front toward +Z, the bottom of the hull at
/// Y = 0, the middle of the boat at X = Z = 0), so the parts all stand at the boat's origin.
///
///   Hull        — the bowl under the rim, and the deck sunk inside the rim.
///   Rim         — the straight-up band round the top of the hull along both sides: outside,
///                 flat top, and the inside facing the deck.
///   Front Point / Back Point
///               — the triangular caps closing the rim at each end, rim-tall, out to the tips.
///   Ramp        — flares from the centre circle on the deck in to the stem.
///   Stem        — the column, up to the shoulder.
///   Shoulder    — the band on top of the stem, with a round hole straight through it side to
///                 side for the arms, and a flat top.
///   Left / Right Arm, Left / Right Hand
///               — out of the hole, each ending in a ball.
///   Neck, Head  — the thin stem neck on top of the shoulder, and the ball it runs into.
///   Soul Fish   — in their place when the Top is Soul Fish: standing on the shoulder, tail down,
///                 a cone body narrowing up from a flat round tail to a ball head on top.
///
/// The geometry is worked out as plain lists (<see cref="Piece"/>) before any Mesh is made, so it
/// can be checked outside Unity.
/// </summary>
public static class BoatDesignBuilder
{
    public enum Part
    {
        Hull, Rim, FrontPoint, BackPoint,
        Ramp, Stem, Shoulder,
        LeftArm, RightArm, LeftHand, RightHand,
        Neck, Head,
        SoulFish,
    }

    public static readonly Part[] AllParts = (Part[])Enum.GetValues(typeof(Part));

    /// <summary>The name a part's object and mesh go by — what the hierarchy shows.</summary>
    public static string PartName(Part part) => part switch
    {
        Part.FrontPoint => "Front Point",
        Part.BackPoint  => "Back Point",
        Part.LeftArm    => "Left Arm",
        Part.RightArm   => "Right Arm",
        Part.LeftHand   => "Left Hand",
        Part.RightHand  => "Right Hand",
        Part.SoulFish   => "Soul Fish",
        _               => part.ToString(),
    };

    /// <summary>One part's geometry, before it is a Mesh.</summary>
    public class Piece
    {
        public readonly List<Vector3> verts   = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<int>     tris    = new List<int>();

        /// <summary>
        /// Which bit each triangle is, in order, for a part whose bits take their own stone — the
        /// soul fish's <see cref="SoulFishBit"/>. Empty for every other part.
        /// </summary>
        public readonly List<int> faceBits = new List<int>();

        public int TriangleCount => tris.Count / 3;

        /// <param name="scale">Every position multiplied by this — see <see cref="StonePassScale"/>.</param>
        public Mesh ToMesh(string name, float scale = 1f)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            if (scale == 1f) mesh.SetVertices(verts);
            else
            {
                var scaled = new List<Vector3>(verts.Count);
                foreach (var v in verts) scaled.Add(v * scale);
                mesh.SetVertices(scaled);
            }
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // The rim the stone's waterline is placed off, far under the boat: the boat bobs on the water,
    // so a band baked at one height would sit in the wrong place — and none is drawn.
    const float NoWaterlineRimY = -1000f;

    // The stone pass is made for pieces metres across. It joins corners on a millimetre grid, and
    // a face under about 3 mm across comes out with no facing at all (Vector3.Normalize hands back
    // zero below 0.00001), which the shader draws black — the hands, the head's top and bottom and
    // the rings round the shoulder's hole, at the boat's own size. So the boat goes through it this
    // many times bigger — divided by its Overall Scale, so it always goes through at the same size —
    // and every length it bakes is brought back down after.
    const float StonePassScale = 100f;

    /// <summary>The soul fish's bits, each with its own stone in the Boat Soul Fish Designation.</summary>
    public enum SoulFishBit { Head = 0, Body = 1, Tail = 2 }

    /// <summary>
    /// Every part's mesh, built from <paramref name="design"/> and shaded as NomKabar stone — the
    /// design's Boat Stone Type on every face, with the seams, grain and decals laid off the boat
    /// itself so they go with it as it moves. The soul fish is the Boat Soul Fish Designation
    /// instead, and takes its Head, Body and Tail stone from <paramref name="shading"/> — the
    /// NomKabar Structure Material Tuner's (its defaults when there is none).
    /// A boat with a Boat Material Preset wears its own stone instead of the Boat Stone Type: its
    /// faces are baked as the boat's stone slot, which that preset's stone is pushed into. Every part
    /// but the soul fish also carries the soul's light, baked (<see cref="BakeSoulLight"/>).
    /// </summary>
    public static Dictionary<Part, Mesh> Build(BoatDesign design, RiverRunShadingSettings shading = null)
    {
        var   d      = design ?? new BoatDesign();
        float stone  = d.boatMaterialPreset != null ? RiverRunShadingSettings.BoatStoneSlot + 1
                                                    : (float)d.boatStoneType;
        float pass   = StonePassScale / Mathf.Max(0.001f, d.boatOverallScale);
        var   fishBy = shading ?? new RiverRunShadingSettings();
        var   fish   = new[] { (float)fishBy.boatSoulFishHead, (float)fishBy.boatSoulFishBody, (float)fishBy.boatSoulFishTail };
        var   meshes = new Dictionary<Part, Mesh>();
        foreach (var pair in BuildPieces(d))
        {
            var  piece  = pair.Value;
            bool isFish = pair.Key == Part.SoulFish;
            var  mesh   = piece.ToMesh("Boat Design " + PartName(pair.Key), pass);
            var  kinds  = new float[piece.TriangleCount];
            for (int i = 0; i < kinds.Length; i++)
                kinds[i] = isFish && i < piece.faceBits.Count ? fish[piece.faceBits[i]] : stone;
            var shaded = RiverMeshBuilder.ShadeAsStone(mesh, NoWaterlineRimY * pass, null, kinds,
                                                       designation: isFish ? StoneDesignation.BoatSoulFish
                                                                           : StoneDesignation.Boat,
                                                       followsObject: true);
            BackToBoatSize(shaded, pass);
            if (!isFish) BakeSoulLight(shaded, d);
            meshes[pair.Key] = shaded;
        }
        return meshes;
    }

    /// <summary>
    /// The soul fish's light, baked into a part's corners as UV4 for LevelSelectBoatShader: xyz the
    /// way from the corner to the middle of the soul fish's head, in the part's own space and the
    /// boat's own size; w 1 where baked. Being a straight line from the corner, it comes across each
    /// face exact, so the shader has the true distance and direction at every pixel — and lights the
    /// face by its normal map's bent normal, as the scene's lights do. The head stands on the mast's
    /// line, so the Shoulder turning never moves it. A boat with no soul fish on top bakes all
    /// zeros — no light. Always written: a channel a mesh hasn't got doesn't read as zero.
    /// </summary>
    public static void BakeSoulLight(Mesh mesh, BoatDesign design)
    {
        var  d    = design ?? new BoatDesign();
        bool soul = d.boatMastTop == BoatTop.SoulFish;
        var  head = SoulFishHeadCentre(d);

        var verts = new List<Vector3>();
        mesh.GetVertices(verts);

        var light = new List<Vector4>(verts.Count);
        for (int i = 0; i < verts.Count; i++)
        {
            if (!soul) { light.Add(Vector4.zero); continue; }

            Vector3 to = head - verts[i];
            light.Add(new Vector4(to.x, to.y, to.z, 1f));
        }
        mesh.SetUVs(4, light);
    }

    // Brings a part shaded <paramref name="pass"/> times bigger back to the boat's size: its corners,
    // and every length the stone baked — the grain's coordinates (UV0), how far each corner is from
    // its seams and from the rim (UV1), and the width of the surface it is on (UV2.y). Its facing is
    // unchanged.
    static void BackToBoatSize(Mesh mesh, float pass)
    {
        float down = 1f / pass;

        var verts = new List<Vector3>();
        mesh.GetVertices(verts);
        for (int i = 0; i < verts.Count; i++) verts[i] *= down;
        mesh.SetVertices(verts);

        var grain = new List<Vector2>();
        mesh.GetUVs(0, grain);
        for (int i = 0; i < grain.Count; i++) grain[i] *= down;
        if (grain.Count == verts.Count) mesh.SetUVs(0, grain);

        var seams = new List<Vector4>();
        mesh.GetUVs(1, seams);
        for (int i = 0; i < seams.Count; i++) seams[i] *= down;
        if (seams.Count == verts.Count) mesh.SetUVs(1, seams);

        var faces = new List<Vector4>();
        mesh.GetUVs(2, faces);
        for (int i = 0; i < faces.Count; i++)
        {
            var f = faces[i];
            f.y *= down;
            faces[i] = f;
        }
        if (faces.Count == verts.Count) mesh.SetUVs(2, faces);

        mesh.RecalculateBounds();
    }

    /// <summary>Every part's geometry, built from <paramref name="design"/>.</summary>
    public static Dictionary<Part, Piece> BuildPieces(BoatDesign design)
    {
        var d = design ?? new BoatDesign();
        var s = new Shape(d);
        var pieces = new Dictionary<Part, Piece>();
        foreach (var part in AllParts) pieces[part] = new Piece();

        BuildHull(pieces[Part.Hull], s);
        BuildRim(pieces[Part.Rim], s);
        BuildPoint(pieces[Part.FrontPoint], s, front: true);
        BuildPoint(pieces[Part.BackPoint],  s, front: false);
        BuildMast(pieces, s);

        // The Overall Scale about the bottom of the hull, then the Height Offset on top. The
        // facing of every face is unchanged by either.
        float   scale = Mathf.Max(0.001f, d.boatOverallScale);
        Vector3 lift  = new Vector3(0f, d.boatHeightOffset, 0f);
        if (scale != 1f || lift.y != 0f)
            foreach (var piece in pieces.Values)
                for (int i = 0; i < piece.verts.Count; i++)
                    piece.verts[i] = piece.verts[i] * scale + lift;
        return pieces;
    }

    // ─────────────────────────────────────────────
    // THE SHAPE
    // ─────────────────────────────────────────────

    /// <summary>The design's sizes worked out into where things stand.</summary>
    struct Shape
    {
        public BoatDesign d;

        public float halfWidth, halfLength;
        public float arcRadius, arcOffset;   // each side of the outline is an arc of this circle
        public float deckY, rimTopY;         // the deck (= the rim's bottom) and the rim's top
        public float rimWidth;
        public float backEndZ, frontEndZ;    // where the rim stops and the points start
        public int   along, down;

        public Shape(BoatDesign design)
        {
            d = design;
            halfWidth  = Mathf.Max(0.0005f, d.boatWidth  * 0.5f);
            halfLength = Mathf.Max(0.0005f, d.boatLength * 0.5f);

            // Seen from above the boat is an eye: two arcs meeting at the tips. The circle each
            // side is drawn from passes through both tips and the widest point.
            arcRadius = (halfLength * halfLength + halfWidth * halfWidth) / (2f * halfWidth);
            arcOffset = arcRadius - halfWidth;

            float height    = Mathf.Max(0.001f, d.boatHeight);
            float rimHeight = Mathf.Clamp(d.boatRimHeight, 0f, height);
            rimTopY = height;
            deckY   = height - rimHeight;
            rimWidth = Mathf.Max(0f, d.boatRimWidth);

            // The points take the ends; held just short of meeting, so the rim keeps a length.
            float front = Mathf.Max(0f, d.boatFrontPointLength);
            float back  = Mathf.Max(0f, d.boatBackPointLength);
            float most  = halfLength * 2f * 0.98f;
            if (front + back > most)
            {
                float k = most / (front + back);
                front *= k;
                back  *= k;
            }
            frontEndZ =  halfLength - front;
            backEndZ  = -halfLength + back;

            along = Mathf.Max(1, d.hullStepsAlong);
            down  = Mathf.Max(1, d.hullStepsDown);
        }

        /// <summary>Half the boat's width at <paramref name="z"/> along it, on the outline seen from above.</summary>
        public float HalfWidthAt(float z)
        {
            float under = arcRadius * arcRadius - z * z;
            return under <= 0f ? 0f : Mathf.Max(0f, Mathf.Sqrt(under) - arcOffset);
        }

        /// <summary>The <paramref name="i"/>th step along the rim, from the back point to the front point.</summary>
        public float AlongZ(int i) => Mathf.Lerp(backEndZ, frontEndZ, i / (float)along);

        public float InnerHalfWidthAt(float z) => Mathf.Max(0f, HalfWidthAt(z) - rimWidth);
    }

    // ─────────────────────────────────────────────
    // HULL
    // ─────────────────────────────────────────────

    // The bowl: the outline under the rim (both sides, straight across each end where a point
    // sits on it), drawn smaller and lower step by step down a quarter curve to a single point
    // at the bottom. Then the deck, flat inside the rim at the rim's bottom.
    static void BuildHull(Piece pc, Shape s)
    {
        int n = s.along, m = s.down;
        float wBack  = s.HalfWidthAt(s.backEndZ);
        float wFront = s.HalfWidthAt(s.frontEndZ);

        var right = new Vector3[m + 1, n + 1];
        var left  = new Vector3[m + 1, n + 1];
        var front = new Vector3[m + 1, 2];
        var back  = new Vector3[m + 1, 2];

        for (int k = 0; k <= m; k++)
        {
            float theta = k / (float)m * Mathf.PI * 0.5f;
            float scale = k == m ? 0f : Mathf.Cos(theta);
            float y     = k == m ? 0f : s.deckY * (1f - Mathf.Sin(theta));

            for (int i = 0; i <= n; i++)
            {
                float z = s.AlongZ(i);
                float w = s.HalfWidthAt(z);
                right[k, i]     = new Vector3( w * scale, y, z * scale);
                left[k, n - i]  = new Vector3(-w * scale, y, z * scale);
            }
            front[k, 0] = new Vector3( wFront * scale, y, s.frontEndZ * scale);
            front[k, 1] = new Vector3(-wFront * scale, y, s.frontEndZ * scale);
            back[k, 0]  = new Vector3(-wBack  * scale, y, s.backEndZ  * scale);
            back[k, 1]  = new Vector3( wBack  * scale, y, s.backEndZ  * scale);
        }

        // Each run of the bowl is its own surface, so its ends stay crisp where they turn the
        // corner; the bottom point faces straight down from all four.
        foreach (var grid in new[] { right, front, left, back })
        {
            int first = pc.verts.Count;
            AddGrid(pc, grid, closed: false, flip: false);
            int cols = grid.GetLength(1);
            for (int c = 0; c < cols; c++) pc.normals[first + m * cols + c] = Vector3.down;
        }

        // The deck.
        var deck = new Vector3[n + 1, 2];
        for (int i = 0; i <= n; i++)
        {
            float z  = s.AlongZ(i);
            float wi = s.InnerHalfWidthAt(z);
            deck[i, 0] = new Vector3( wi, s.deckY, z);
            deck[i, 1] = new Vector3(-wi, s.deckY, z);
        }
        AddGrid(pc, deck, closed: false, flip: false);
    }

    // ─────────────────────────────────────────────
    // RIM
    // ─────────────────────────────────────────────

    // Along each side, from the back point to the front point: the outside straight up from the
    // bowl's top, the flat top, and the inside straight down to the deck. The left side is the
    // right side seen in a mirror. Its ends are closed by the points.
    static void BuildRim(Piece pc, Shape s)
    {
        int n = s.along;
        var outside = new Vector3[2, n + 1];
        var top     = new Vector3[2, n + 1];
        var inside  = new Vector3[2, n + 1];

        for (int i = 0; i <= n; i++)
        {
            float z  = s.AlongZ(i);
            float w  = s.HalfWidthAt(z);
            float wi = s.InnerHalfWidthAt(z);
            outside[0, i] = new Vector3(w,  s.rimTopY, z);
            outside[1, i] = new Vector3(w,  s.deckY,   z);
            top[0, i]     = new Vector3(wi, s.rimTopY, z);
            top[1, i]     = new Vector3(w,  s.rimTopY, z);
            inside[0, i]  = new Vector3(wi, s.deckY,   z);
            inside[1, i]  = new Vector3(wi, s.rimTopY, z);
        }

        var side = new Piece();
        AddGrid(side, outside, closed: false, flip: false);
        AddGrid(side, top,     closed: false, flip: false);
        AddGrid(side, inside,  closed: false, flip: false);

        Append(pc, side, Vector3.one);
        Append(pc, side, new Vector3(-1f, 1f, 1f));
    }

    // ─────────────────────────────────────────────
    // POINTS
    // ─────────────────────────────────────────────

    // A triangle seen from above — across the rim's end, out to the tip — standing rim-tall:
    // top, underside, its two outer faces, and the face it turns to the deck. Flat faces.
    // The back point is built as a front one and seen in a mirror.
    static void BuildPoint(Piece pc, Shape s, bool front)
    {
        float endZ = front ? s.frontEndZ : -s.backEndZ;
        float w    = s.HalfWidthAt(endZ);
        float tipZ = s.halfLength;
        float lo = s.deckY, hi = s.rimTopY;

        var piece = new Piece();
        Vector3 aLo = new Vector3( w, lo, endZ), aHi = new Vector3( w, hi, endZ);
        Vector3 bLo = new Vector3(-w, lo, endZ), bHi = new Vector3(-w, hi, endZ);
        Vector3 tLo = new Vector3( 0, lo, tipZ), tHi = new Vector3( 0, hi, tipZ);

        AddTri(piece, aHi, bHi, tHi);              // top
        AddTri(piece, aLo, tLo, bLo);              // underside
        AddQuad(piece, aLo, aHi, tHi, tLo);        // right face
        AddQuad(piece, tLo, tHi, bHi, bLo);        // left face
        AddQuad(piece, bLo, bHi, aHi, aLo);        // the face toward the deck

        Append(pc, piece, front ? Vector3.one : new Vector3(1f, 1f, -1f));
    }

    // ─────────────────────────────────────────────
    // MAST
    // ─────────────────────────────────────────────

    static void BuildMast(Dictionary<Part, Piece> pieces, Shape s)
    {
        var d = s.d;
        int sides    = Mathf.Max(4, Mathf.CeilToInt(Mathf.Max(4, d.mastSides) / 4f) * 4);
        int armSides = Mathf.Max(3, d.armSides);

        float stemR     = Mathf.Max(0.0005f, d.boatMastStemRadius);
        float rampFoot  = Mathf.Max(0.0005f, d.boatCenterRadius);
        float rampTop   = s.deckY + Mathf.Max(0f, d.boatMastRamp);
        float stemTop   = rampTop + Mathf.Max(0f, d.boatMastStemHeight);
        float shoulderH = Mathf.Max(0.0005f, d.boatMastShoulderSegment);
        float shoulderTop = ShoulderTop(s);
        float armY      = (stemTop + shoulderTop) * 0.5f;

        // Ramp and stem.
        if (rampTop > s.deckY)
            Lathe(pieces[Part.Ramp], Vector3.zero, Vector3.up, Vector3.right, sides,
                  new[] { new Vector2(stemR, rampTop), new Vector2(rampFoot, s.deckY) });
        if (stemTop > rampTop)
            Lathe(pieces[Part.Stem], Vector3.zero, Vector3.up, Vector3.right, sides,
                  new[] { new Vector2(stemR, stemTop), new Vector2(stemR, rampTop) });

        // Shoulder: its wall (with the hole through it, when there is one) and its flat top.
        var shoulder = pieces[Part.Shoulder];
        float hole = Mathf.Min(Mathf.Max(0f, d.boatMastShoulderInsetHoleRadius),
                               0.98f * Mathf.Min(stemR, shoulderH * 0.5f));
        if (hole > 0f)
            BuildShoulderWithHole(shoulder, stemR, stemTop, shoulderTop, hole, sides,
                                  Mathf.Max(1, d.shoulderStepsUp), Mathf.Max(1, d.shoulderHoleRings));
        else
            Lathe(shoulder, Vector3.zero, Vector3.up, Vector3.right, sides,
                  new[] { new Vector2(stemR, shoulderTop), new Vector2(stemR, stemTop) });
        AddCap(shoulder, new Vector3(0f, shoulderTop, 0f), Vector3.up, Vector3.right, stemR, sides, facingAxis: true);

        // Arms, out of the shoulder's middle to the hands.
        float reach = stemR + Mathf.Max(0f, d.boatMastArmLength);
        float armR  = Mathf.Max(0.0005f, d.boatMastArmRadius);
        float handR = Mathf.Max(0.0005f, d.boatMastHandRadius);
        var armRoot = new Vector3(0f, armY, 0f);
        foreach (var (arm, hand, axis) in new[]
                 {
                     (Part.RightArm, Part.RightHand, Vector3.right),
                     (Part.LeftArm,  Part.LeftHand,  Vector3.left),
                 })
        {
            Lathe(pieces[arm], armRoot, axis, Vector3.up, armSides,
                  new[] { new Vector2(armR, reach), new Vector2(armR, 0f) });
            AddCap(pieces[arm], armRoot + axis * reach, axis, Vector3.up, armR, armSides, facingAxis: true);
            Ball(pieces[hand], armRoot + axis * reach, handR, d);
        }

        // Neck and head — the head sits where the neck's top edge meets it. A soul fish on top
        // takes their place, and they are left empty.
        if (d.boatMastTop == BoatTop.SoulFish)
        {
            BuildSoulFish(pieces[Part.SoulFish], d, shoulderTop, armSides);
            return;
        }
        float neckR = Mathf.Max(0.0005f, d.boatMastStemNeckRadius);
        float neckTop = shoulderTop + Mathf.Max(0f, d.boatMastStemNeckHeight);
        if (neckTop > shoulderTop)
            Lathe(pieces[Part.Neck], Vector3.zero, Vector3.up, Vector3.right, armSides,
                  new[] { new Vector2(neckR, neckTop), new Vector2(neckR, shoulderTop) });
        float headR = Mathf.Max(0.0005f, d.boatMastHeadRadius);
        float seat  = Mathf.Sqrt(Mathf.Max(0f, headR * headR - neckR * neckR));
        Ball(pieces[Part.Head], new Vector3(0f, neckTop + seat, 0f), headR, d);
    }

    // The soul fish standing on top of the shoulder where the head would be: its flat round tail
    // end down, Soul Fish Height above the shoulder's top, a cone body narrowing up from it, and a
    // ball head on top. Stood on the mast and turned round it by the Soul Fish Facing. Each
    // triangle is marked Head, Body or Tail (faceBits), for the stone each takes.
    static void BuildSoulFish(Piece pc, BoatDesign d, float shoulderTop, int sides)
    {
        SoulFishShape(pc, d.soulFishHeadRadius, d.soulFishNeckRadius, d.soulFishBodyLength,
                      d.soulFishTailRadius, sides, d.ballSides, d.ballRings);

        // Turned round Y by hand (as Quaternion.Euler would), so the geometry still builds outside Unity.
        float   a    = d.soulFishFacing * Mathf.Deg2Rad;
        float   cos  = Mathf.Cos(a), sin = Mathf.Sin(a);
        Vector3 lift = new Vector3(0f, shoulderTop + d.soulFishHeight, 0f);
        Vector3 Turn(Vector3 v) => new Vector3(v.x * cos + v.z * sin, v.y, -v.x * sin + v.z * cos);
        for (int i = 0; i < pc.verts.Count; i++)
        {
            pc.verts[i]   = Turn(pc.verts[i]) + lift;
            pc.normals[i] = Turn(pc.normals[i]);
        }
    }

    // The top of the shoulder — where the neck or the soul fish stands.
    static float ShoulderTop(Shape s)
    {
        var d = s.d;
        float rampTop = s.deckY + Mathf.Max(0f, d.boatMastRamp);
        float stemTop = rampTop + Mathf.Max(0f, d.boatMastStemHeight);
        return stemTop + Mathf.Max(0.0005f, d.boatMastShoulderSegment);
    }

    // How far the middle of the soul fish's head sits above its flat tail end. The body meets the
    // head where the head is as wide as the neck — no ledge, no gap.
    static float SoulFishHeadAboveTail(BoatDesign d)
        => SoulFishHeadAboveTail(d.soulFishHeadRadius, d.soulFishNeckRadius, d.soulFishBodyLength);

    /// <summary>How far the middle of a soul fish's head sits above its flat tail end.</summary>
    public static float SoulFishHeadAboveTail(float headRadius, float neckRadius, float bodyLength)
    {
        float headR = Mathf.Max(0.0005f, headRadius);
        float neckR = Mathf.Min(Mathf.Max(0.0005f, neckRadius), 0.98f * headR);
        float body  = Mathf.Max(0f, bodyLength);
        return body + Mathf.Sqrt(Mathf.Max(0f, headR * headR - neckR * neckR));
    }

    /// <summary>
    /// A soul fish's shape, added to <paramref name="pc"/>: its flat round tail end at the origin,
    /// facing down; a cone body narrowing up from it; a ball head on top (its middle
    /// <see cref="SoulFishHeadAboveTail(float, float, float)"/> up). Each triangle is marked Head,
    /// Body or Tail (faceBits). The boat's soul fish and a Soul Fish Figure are both built from this.
    /// </summary>
    public static void SoulFishShape(Piece pc, float headRadius, float neckRadius, float bodyLength,
                                     float tailRadius, int sides, int ballSides, int ballRings)
    {
        float headR = Mathf.Max(0.0005f, headRadius);
        float neckR = Mathf.Min(Mathf.Max(0.0005f, neckRadius), 0.98f * headR);
        float tailR = Mathf.Max(0.0005f, tailRadius);
        float body  = Mathf.Max(0f, bodyLength);
        sides = Mathf.Max(3, sides);

        Ball(pc, new Vector3(0f, SoulFishHeadAboveTail(headR, neckR, body), 0f), headR,
             ballSides, ballRings, Vector3.up, Vector3.right);
        MarkBits(pc, SoulFishBit.Head);
        if (body > 0f)
        {
            Lathe(pc, Vector3.zero, Vector3.up, Vector3.right, sides,
                  new[] { new Vector2(neckR, body), new Vector2(tailR, 0f) });
            MarkBits(pc, SoulFishBit.Body);
            AddCap(pc, Vector3.zero, Vector3.up, Vector3.right, tailR, sides, facingAxis: false);
            MarkBits(pc, SoulFishBit.Tail);
        }
    }

    /// <summary>
    /// The middle of the soul fish's head in the boat's space (after the Overall Scale and Height
    /// Offset), as the Soul Fish part is built — where its light stands. On the mast's line, so the
    /// Soul Fish Facing and the shoulder's turn never move it.
    /// </summary>
    public static Vector3 SoulFishHeadCentre(BoatDesign design)
    {
        var d = design ?? new BoatDesign();
        float y = ShoulderTop(new Shape(d)) + d.soulFishHeight + SoulFishHeadAboveTail(d);
        return new Vector3(0f, y * Mathf.Max(0.001f, d.boatOverallScale) + d.boatHeightOffset, 0f);
    }

    // Marks every triangle added since the last mark as <paramref name="bit"/>.
    static void MarkBits(Piece pc, SoulFishBit bit)
    {
        while (pc.faceBits.Count < pc.TriangleCount) pc.faceBits.Add((int)bit);
    }

    // The shoulder's wall with a round hole straight through it along X, and the hole's lining.
    //
    // Each half of the wall (+X, −X) is worked out flat, as it looks from that side: the
    // shoulder's band as a rectangle (Z across, Y up) with the hole a circle in its middle. Rings
    // run from the hole's edge out to the band's edge, then every point is laid back onto the
    // round wall. The band's top and bottom edges take the stem's own sides, so they meet it with
    // no gap.
    static void BuildShoulderWithHole(Piece pc, float radius, float bottomY, float topY, float hole,
                                      int sides, int stepsUp, int rings)
    {
        float midY = (bottomY + topY) * 0.5f;
        float half = (topY - bottomY) * 0.5f;
        int quarter = sides / 4;

        // The band's edge, anticlockwise round the hole as seen from +X (Z to the right, Y up).
        var edge = new List<Vector2>();
        for (int j = -quarter; j <= quarter; j++)                       // bottom, left to right
            edge.Add(new Vector2(radius * Mathf.Sin(2f * Mathf.PI * j / sides), -half));
        for (int k = 1; k < stepsUp; k++)                               // right side, going up
            edge.Add(new Vector2(radius, -half + 2f * half * k / stepsUp));
        for (int j = quarter; j >= -quarter; j--)                       // top, right to left
            edge.Add(new Vector2(radius * Mathf.Sin(2f * Mathf.PI * j / sides), half));
        for (int k = 1; k < stepsUp; k++)                               // left side, going down
            edge.Add(new Vector2(-radius, half - 2f * half * k / stepsUp));
        int count = edge.Count;

        // The hole's edge: as many points, evenly round, starting toward the band's first corner.
        float start = Mathf.Atan2(edge[0].y, edge[0].x);
        var rim = new Vector2[count];
        for (int j = 0; j < count; j++)
        {
            float a = start + 2f * Mathf.PI * j / count;
            rim[j] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * hole;
        }

        // Laid back onto the round wall, on the +X side.
        Vector3 OnWall(Vector2 p)
        {
            float x = Mathf.Sqrt(Mathf.Max(0f, radius * radius - p.x * p.x));
            return new Vector3(x, midY + p.y, p.x);
        }

        var wall = new Vector3[rings + 1, count];
        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            for (int j = 0; j < count; j++)
                wall[r, j] = OnWall(r == rings ? edge[j] : Vector2.Lerp(rim[j], edge[j], t));
        }

        var halfWall = new Piece();
        AddGrid(halfWall, wall, closed: true, flip: false,
                normalAt: p => Unit(new Vector3(p.x, 0f, p.z)));
        Append(pc, halfWall, Vector3.one);
        Append(pc, halfWall, new Vector3(-1f, 1f, 1f));

        // The hole's lining, from its edge on the +X side straight through to the −X side.
        var lining = new Vector3[2, count];
        for (int j = 0; j < count; j++)
        {
            Vector3 p = OnWall(rim[j]);
            lining[0, j] = p;
            lining[1, j] = new Vector3(-p.x, p.y, p.z);
        }
        AddGrid(pc, lining, closed: true, flip: true,
                normalAt: p => -Unit(new Vector3(0f, p.y - midY, p.z)));
    }

    // A ball: rings from its top to its bottom.
    static void Ball(Piece pc, Vector3 centre, float radius, BoatDesign d)
        => Ball(pc, centre, radius, d, Vector3.up, Vector3.right);

    // A ball with its poles along <paramref name="axis"/>.
    static void Ball(Piece pc, Vector3 centre, float radius, BoatDesign d, Vector3 axis, Vector3 across)
        => Ball(pc, centre, radius, d.ballSides, d.ballRings, axis, across);

    static void Ball(Piece pc, Vector3 centre, float radius, int sides, int rings, Vector3 axis, Vector3 across)
    {
        sides = Mathf.Max(3, sides);
        rings = Mathf.Max(2, rings);
        var profile = new Vector2[rings + 1];
        for (int k = 0; k <= rings; k++)
        {
            float theta = Mathf.PI * k / rings;
            float r = k == 0 || k == rings ? 0f : radius * Mathf.Sin(theta);
            profile[k] = new Vector2(r, radius * Mathf.Cos(theta));
        }
        Lathe(pc, centre, axis, across, sides, profile,
              normalAt: p => Unit(p - centre));
    }

    // ─────────────────────────────────────────────
    // SURFACE HELPERS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A round surface about <paramref name="axis"/> through <paramref name="origin"/>: each
    /// profile point is (radius, distance along the axis), listed from the axis's far end back —
    /// so the faces look outward.
    /// </summary>
    static void Lathe(Piece pc, Vector3 origin, Vector3 axis, Vector3 across, int sides, Vector2[] profile,
                      Func<Vector3, Vector3> normalAt = null)
    {
        Vector3 v = Vector3.Cross(across, axis);
        var grid = new Vector3[profile.Length, sides];
        for (int r = 0; r < profile.Length; r++)
            for (int j = 0; j < sides; j++)
            {
                float a = 2f * Mathf.PI * j / sides;
                grid[r, j] = origin + axis * profile[r].y
                           + profile[r].x * (across * Mathf.Cos(a) + v * Mathf.Sin(a));
            }
        AddGrid(pc, grid, closed: true, flip: false, normalAt: normalAt);
    }

    /// <summary>A flat round end, facing along <paramref name="axis"/> (or against it).</summary>
    static void AddCap(Piece pc, Vector3 centre, Vector3 axis, Vector3 across, float radius, int sides, bool facingAxis)
    {
        Vector3 v = Vector3.Cross(across, axis);
        Vector3 normal = facingAxis ? axis : -axis;
        int first = pc.verts.Count;
        pc.verts.Add(centre);
        pc.normals.Add(normal);
        for (int j = 0; j < sides; j++)
        {
            float a = 2f * Mathf.PI * j / sides;
            pc.verts.Add(centre + radius * (across * Mathf.Cos(a) + v * Mathf.Sin(a)));
            pc.normals.Add(normal);
        }
        for (int j = 0; j < sides; j++)
        {
            int p = first + 1 + j, q = first + 1 + (j + 1) % sides;
            if (facingAxis) { pc.tris.Add(first); pc.tris.Add(q); pc.tris.Add(p); }
            else            { pc.tris.Add(first); pc.tris.Add(p); pc.tris.Add(q); }
        }
    }

    /// <summary>
    /// Rows × columns of points joined into quads, each split in two. Faces look along
    /// (column direction × row direction) — flip turns them round. Normals are smoothed across
    /// the grid unless <paramref name="normalAt"/> gives them; a row squeezed to one point (the
    /// top or bottom of a ball) shares one normal.
    /// </summary>
    static void AddGrid(Piece pc, Vector3[,] p, bool closed, bool flip, Func<Vector3, Vector3> normalAt = null)
    {
        int rows = p.GetLength(0), cols = p.GetLength(1);
        int first = pc.verts.Count;
        var sum = new Vector3[rows * cols];

        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                pc.verts.Add(p[r, c]);

        void Tri(int a, int b, int c)
        {
            Vector3 n = Vector3.Cross(pc.verts[first + b] - pc.verts[first + a],
                                      pc.verts[first + c] - pc.verts[first + a]);
            if (n.sqrMagnitude <= 1e-24f) return;   // squeezed to nothing
            pc.tris.Add(first + a); pc.tris.Add(first + b); pc.tris.Add(first + c);
            sum[a] += n; sum[b] += n; sum[c] += n;
        }

        int across = closed ? cols : cols - 1;
        for (int r = 0; r < rows - 1; r++)
            for (int c = 0; c < across; c++)
            {
                int c1 = (c + 1) % cols;
                int i00 = r * cols + c, i01 = r * cols + c1;
                int i10 = (r + 1) * cols + c, i11 = (r + 1) * cols + c1;
                if (!flip) { Tri(i00, i01, i11); Tri(i00, i11, i10); }
                else       { Tri(i00, i11, i01); Tri(i00, i10, i11); }
            }

        // A row squeezed to a single point shares the normal of everything round it.
        for (int r = 0; r < rows; r++)
        {
            bool point = true;
            for (int c = 1; c < cols && point; c++)
                point = (p[r, c] - p[r, 0]).sqrMagnitude < 1e-18f;
            if (!point) continue;
            Vector3 all = Vector3.zero;
            for (int c = 0; c < cols; c++) all += sum[r * cols + c];
            for (int c = 0; c < cols; c++) sum[r * cols + c] = all;
        }

        for (int i = 0; i < rows * cols; i++)
        {
            Vector3 n = normalAt != null ? normalAt(pc.verts[first + i]) : sum[i];
            n = Unit(n);
            pc.normals.Add(n.sqrMagnitude > 0.5f ? n : Vector3.up);
        }
    }

    // A direction of length 1 — however small the boat. Vector3.normalized gives up (returns zero)
    // below a length of 1e-5, which this boat's smallest faces fall under.
    static Vector3 Unit(Vector3 v)
    {
        double length = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);
        return length > 1e-30 ? new Vector3((float)(v.x / length), (float)(v.y / length), (float)(v.z / length))
                              : Vector3.zero;
    }

    static void AddTri(Piece pc, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = Unit(Vector3.Cross(b - a, c - a));
        int first = pc.verts.Count;
        pc.verts.Add(a); pc.verts.Add(b); pc.verts.Add(c);
        pc.normals.Add(n); pc.normals.Add(n); pc.normals.Add(n);
        pc.tris.Add(first); pc.tris.Add(first + 1); pc.tris.Add(first + 2);
    }

    // Faces look along (b − a) × (c − a).
    static void AddQuad(Piece pc, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 n = Unit(Vector3.Cross(b - a, c - a));
        int first = pc.verts.Count;
        pc.verts.Add(a); pc.verts.Add(b); pc.verts.Add(c); pc.verts.Add(d);
        for (int i = 0; i < 4; i++) pc.normals.Add(n);
        pc.tris.Add(first); pc.tris.Add(first + 1); pc.tris.Add(first + 2);
        pc.tris.Add(first); pc.tris.Add(first + 2); pc.tris.Add(first + 3);
    }

    /// <summary>
    /// Adds <paramref name="from"/> into <paramref name="to"/>, scaled by <paramref name="mirror"/>
    /// (each axis 1 or −1). A mirror turns faces inside out, so their order is turned back.
    /// </summary>
    static void Append(Piece to, Piece from, Vector3 mirror)
    {
        int first = to.verts.Count;
        bool flips = mirror.x * mirror.y * mirror.z < 0f;
        for (int i = 0; i < from.verts.Count; i++)
        {
            to.verts.Add(Vector3.Scale(from.verts[i], mirror));
            to.normals.Add(Vector3.Scale(from.normals[i], mirror));
        }
        for (int t = 0; t < from.tris.Count; t += 3)
        {
            to.tris.Add(first + from.tris[t]);
            if (flips) { to.tris.Add(first + from.tris[t + 2]); to.tris.Add(first + from.tris[t + 1]); }
            else       { to.tris.Add(first + from.tris[t + 1]); to.tris.Add(first + from.tris[t + 2]); }
        }
    }
}
