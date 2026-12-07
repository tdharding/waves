using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — Pipes: hollow pipes standing over the map on support stems, with a
/// ring round the pipe at every support. Only for looks — nothing travels along them, but they
/// carry capsule colliders so the camera and the glows can tell when a pipe is in front of
/// something. The same tool in every designer — map, panel and building — so a change to it
/// reaches them all.
///
/// The Pipes tool draws them. Click empty space to start a pipe and keep clicking to lay its
/// nodes; Enter, Esc or a double-click finishes it. Shift-click on a pipe puts a support there.
/// Drag a node or a support to move it; right-click one, or select it and press Delete, to remove
/// it. Delete with only the pipe selected removes the whole pipe.
///
/// Height is measured from the ground under each node up to the pipe's centre line (the landscape
/// in Level Select, as structures stand on it; the water in a designer with no landscape): one
/// height for the whole pipe, which any node can override, and below 0 sinks it. The stems go
/// down to the ground under them. Pipes are built in the walls' frame (<see cref="WallRimTopY"/>),
/// in the stone.
///
/// A pipe's first or last node can be linked into a lollipop's Pipe Connector socket: it then sits
/// at the socket's mouth and the pipe runs straight out of it, following the lollipop when it is
/// rebuilt. Its settings can come from a linked Pipe Preset, like a wall's.
///
/// What each designer gives: its pipes, where they're parented, how to switch to its Pipes tool,
/// and — Level Select's — the soul juice tanks a hub can feed.
///
/// Moved out of the Level Select Designer (its Pipes, PipeSelect and NodePing partials) with the
/// same names, so its code goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER GIVES
    // ─────────────────────────────────────────────

    /// <summary>The designer's pipes.</summary>
    protected abstract List<LevelSelectDesignerData.DesignerPipe> DesignerPipes { get; }

    /// <summary>The object the pipes are built under, or null when there is none yet (a pipe then waits for GENERATE).</summary>
    protected abstract GameObject FindPipesParent();

    /// <summary>Switches to the designer's Pipes tool — a pipe node clicked in Select drops into it.</summary>
    protected abstract void UsePipeTool();

    /// <summary>False while pipes can't be built live — the designer's scene isn't the open one.</summary>
    protected virtual bool CanBuildPipesLive => CanBuildWallsLive;

    /// <summary>False while the pipe panel isn't shown (in a tool with nothing to do with pipes).</summary>
    protected virtual bool PipePanelShown => true;

    /// <summary>
    /// Where a soul juice tank fed by hub <paramref name="hubId"/> has its top hub, so the hub's
    /// ring stands out on its side. False when no tank is linked (Level Select's tanks).
    /// </summary>
    protected virtual bool PipeHubTankTop(string hubId, out Vector3 top) { top = default; return false; }

    /// <summary>The designer's own line under a hub's settings (which tank it feeds).</summary>
    protected virtual void DrawPipeHubNote(LevelSelectDesignerData.PipeNode node) { }

    /// <summary>After a pipe is built or taken away — Level Select lays its tanks' intakes again.</summary>
    protected virtual void AfterPipesChanged() { }

    // ─────────────────────────────────────────────
    // STATE
    // ─────────────────────────────────────────────

    protected string  _selectedPipeId;
    protected int     _selectedPipeNode    = -1;
    protected int     _selectedPipeSupport = -1;
    protected bool    _isDrawingPipe;
    protected bool    _isDraggingPipe;
    // Set once a held pipe node or support really moves, so a click that only selects it doesn't rebuild.
    protected bool    _pipeNodeMoved;
    protected Vector2 _pipeDragOffset;
    /// The line a pipe node is sliding along (Alt+drag), flat world XZ; null when dragged freely.
    protected List<Vector2> _pipeSlideLine;

    protected static float PipeNodeRadius => LevelSelectDesignerSettings.PipeNodeSize;
    protected const float PipeHitReach    = 7f;

    protected LevelSelectDesignerData.DesignerPipe SelectedPipe => PipeById(_selectedPipeId);

    protected LevelSelectDesignerData.DesignerPipe PipeById(string id) =>
        id == null ? null : DesignerPipes?.Find(p => p != null && p.pipeId == id);

    // ─────────────────────────────────────────────
    // HEIGHTS AND SHAPE
    // ─────────────────────────────────────────────

    // Where the pipes are built from in the world — the walls' rim top. Pipes are built from it,
    // the same as walls and runs.
    protected float PipeRimTopY => WallRimTopY;

    // ─────────────────────────────────────────────
    // THE GROUND UNDER A PIPE
    // ─────────────────────────────────────────────

    /// <summary>
    /// The ground's height in the world under a point on the map — what a pipe's Height counts up
    /// from. A designer with no landscape (the Interior Designer) keeps the water surface.
    /// </summary>
    protected virtual float PipeGroundWorldY(Vector2 xz) => PipeRimTopY + WallWaterY;

    /// <summary>
    /// Where a support stem's foot is under a point on the map, in the pipe's frame (y up from the
    /// rim top). The designer's base, unless it has ground for the stems to stand on.
    /// </summary>
    protected virtual float PipeStemFootY(Vector2 xz) => -WallBaseDepth;

    // The ground read once per point — the canvas asks for it on every repaint. Forgotten whenever
    // a pipe is built, so a reshaped landscape is read again then.
    readonly Dictionary<Vector2, float> _pipeGroundCache = new Dictionary<Vector2, float>();

    /// <summary>The ground's height in the world under <paramref name="xz"/>, read once and kept.</summary>
    protected float PipeGround(Vector2 xz)
    {
        if (_pipeGroundCache.TryGetValue(xz, out float y)) return y;
        if (_pipeGroundCache.Count > 4096) _pipeGroundCache.Clear();
        y = PipeGroundWorldY(xz);
        _pipeGroundCache[xz] = y;
        return y;
    }

    /// <summary>Forgets the ground and sockets read so far, so the next build reads them afresh.</summary>
    protected void ForgetPipeGround()
    {
        _pipeGroundCache.Clear();
        _pipeSocketCache = null;
    }

    // ─────────────────────────────────────────────
    // SOCKETS — a pipe's end linked into a lollipop's Pipe Connector
    // ─────────────────────────────────────────────

    protected struct PipeSocketWorld
    {
        public Vector3 mouth, facing;
        public float   radius;
        public string  label;
    }

    // Every socket in the open scene by key, read off the PipeSockets markers; read again when it's
    // forgotten (a lollipop or pipe built), or a key isn't found and a second has passed.
    Dictionary<string, PipeSocketWorld> _pipeSocketCache;
    double _pipeSocketScanAt;

    /// <summary>Every Pipe Connector socket built in the open scene, by key.</summary>
    protected Dictionary<string, PipeSocketWorld> PipeSocketsInScene()
    {
        if (_pipeSocketCache != null) return _pipeSocketCache;

        _pipeSocketCache  = new Dictionary<string, PipeSocketWorld>();
        _pipeSocketScanAt = EditorApplication.timeSinceStartup;
        foreach (var mark in FindObjectsByType<PipeSockets>(FindObjectsInactive.Exclude))
        {
            if (mark == null || mark.sockets == null || EditorUtility.IsPersistent(mark)) continue;
            foreach (var s in mark.sockets)
            {
                if (s == null || string.IsNullOrEmpty(s.key)) continue;
                if (!mark.TryWorld(s.key, out Vector3 mouth, out Vector3 facing, out float radius)) continue;
                _pipeSocketCache[s.key] = new PipeSocketWorld
                    { mouth = mouth, facing = facing, radius = radius, label = s.label };
            }
        }
        return _pipeSocketCache;
    }

    /// <summary>Socket <paramref name="key"/> as built in the scene now. False when it isn't there.</summary>
    protected bool TryPipeSocket(string key, out PipeSocketWorld socket)
    {
        socket = default;
        if (string.IsNullOrEmpty(key)) return false;
        if (PipeSocketsInScene().TryGetValue(key, out socket)) return true;

        // Not there: look again, at most once a second, in case it was built since.
        if (EditorApplication.timeSinceStartup - _pipeSocketScanAt < 1.0) return false;
        _pipeSocketCache = null;
        return PipeSocketsInScene().TryGetValue(key, out socket);
    }

    /// <summary>True for a pipe's first or last node — the only ones that link into a socket.</summary>
    protected static bool IsPipeEnd(LevelSelectDesignerData.DesignerPipe pipe, int index)
        => pipe != null && pipe.nodes.Count >= 2 && (index == 0 || index == pipe.nodes.Count - 1);

    /// <summary>The socket end node <paramref name="index"/> sits in, when it is linked to one that is built.</summary>
    protected bool TryPipeNodeSocket(LevelSelectDesignerData.DesignerPipe pipe, int index, out PipeSocketWorld socket)
    {
        socket = default;
        return IsPipeEnd(pipe, index) && TryPipeSocket(pipe.nodes[index].socketKey, out socket);
    }

    /// <summary>True when end node <paramref name="index"/> is linked to a socket — held there, so it isn't dragged.</summary>
    protected static bool IsPipeNodeLinked(LevelSelectDesignerData.DesignerPipe pipe, int index)
        => IsPipeEnd(pipe, index) && !string.IsNullOrEmpty(pipe.nodes[index].socketKey);

    /// <summary>
    /// Moves each linked end node onto its socket's mouth on the map, so the canvas draws it where
    /// it is built. A socket not built leaves the node where it was.
    /// </summary>
    protected void SyncPipeSocketEnds(LevelSelectDesignerData.DesignerPipe pipe)
    {
        if (pipe == null || pipe.nodes.Count < 2) return;
        foreach (int i in new[] { 0, pipe.nodes.Count - 1 })
        {
            if (!TryPipeNodeSocket(pipe, i, out var socket)) continue;
            var xz = new Vector2(socket.mouth.x, socket.mouth.z);
            if ((pipe.nodes[i].positionXZ - xz).sqrMagnitude < 1e-10f) continue;
            pipe.nodes[i].positionXZ = xz;
            MarkDirty();
        }
    }

    // Pipes waiting to be laid again because a lollipop they're linked into was just rebuilt.
    readonly HashSet<string> _pipesFollowingSockets = new HashSet<string>();

    /// <summary>
    /// A lollipop's sockets were just marked (<see cref="MarkPipeSockets"/>): every pipe linked into
    /// one of them is laid again to meet it, once the build in hand is done.
    /// </summary>
    protected void PipesFollowSockets(PipeSockets mark)
    {
        _pipeSocketCache = null;
        var pipes = DesignerPipes;
        if (pipes == null || mark?.sockets == null) return;

        var keys = new HashSet<string>(mark.sockets.Where(s => s != null).Select(s => s.key));
        bool waiting = _pipesFollowingSockets.Count > 0;
        foreach (var pipe in pipes)
        {
            if (pipe == null || pipe.nodes.Count < 2) continue;
            if (keys.Contains(pipe.nodes[0].socketKey ?? "") ||
                keys.Contains(pipe.nodes[pipe.nodes.Count - 1].socketKey ?? ""))
                _pipesFollowingSockets.Add(pipe.pipeId);
        }
        if (!waiting && _pipesFollowingSockets.Count > 0) EditorApplication.delayCall += LayPipesFollowingSockets;
    }

    void LayPipesFollowingSockets()
    {
        if (this == null) return;
        var ids = _pipesFollowingSockets.ToList();
        _pipesFollowingSockets.Clear();
        _pipeSocketCache = null;
        foreach (var id in ids) RebuildPipe(PipeById(id));
    }

    /// <summary>
    /// The way the pipe runs out of a linked end's socket, in its own frame: a point straight out
    /// from the mouth, twice the pipe's thickness there along — so the bend after it is clear of
    /// the socket.
    /// </summary>
    bool PipeSocketLeadIn(LevelSelectDesignerData.DesignerPipe pipe, int index, List<Vector3> nodes, out Vector3 lead)
    {
        lead = default;
        if (!TryPipeNodeSocket(pipe, index, out var socket)) return false;
        Vector3 facing = socket.facing.sqrMagnitude > 1e-8f ? socket.facing.normalized : Vector3.forward;
        lead = nodes[index] + facing * (pipe.ThicknessAt(index) * 2f);
        return true;
    }

    // ─────────────────────────────────────────────
    // NODE POSITIONS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A pipe's nodes in its mesh's frame: world x and z, y up from the rim top — Height above the
    /// ground under each, or a linked end at its socket's mouth.
    /// </summary>
    protected List<Vector3> PipeNodePoints(LevelSelectDesignerData.DesignerPipe pipe)
    {
        float rimTop = PipeRimTopY;
        float water  = PipeRimTopY + WallWaterY;                        // the flat water surface, in the world
        var   pts    = new List<Vector3>(pipe.nodes.Count);
        for (int i = 0; i < pipe.nodes.Count; i++)
        {
            if (TryPipeNodeSocket(pipe, i, out var socket))
            {
                pts.Add(socket.mouth - Vector3.up * rimTop);
                continue;
            }
            // Height counts up from the ground under the node — or, with Use Height Above Water
            // ticked and the ground below the water, Height Above Water counts up from the water.
            // With Follow Landscape off, Height counts up from the water everywhere.
            var   n = pipe.nodes[i];
            float y;
            if (!pipe.followLandscape) y = water + pipe.HeightAt(i);
            else
            {
                float ground = PipeGround(n.positionXZ);
                y = pipe.useHeightAboveWater && ground < water
                    ? water  + pipe.HeightAboveWaterAt(i)
                    : ground + pipe.HeightAt(i);
            }
            pts.Add(new Vector3(n.positionXZ.x, y - rimTop, n.positionXZ.y));
        }
        return pts;
    }

    protected static Vector3 PipeNodeWorldFlat(LevelSelectDesignerData.PipeNode node)
        => new Vector3(node.positionXZ.x, 0f, node.positionXZ.y);

    /// <summary>Where a pipe's node stands in the world — for the ◎ ping.</summary>
    protected Vector3 PipeNodeWorld(LevelSelectDesignerData.DesignerPipe pipe, int index)
        => PipeNodePoints(pipe)[index] + Vector3.up * PipeRimTopY;

    /// <summary>
    /// What the pipe's centre line runs through: its nodes, with a lead-in either side of every
    /// hub that has Lead-ins ticked, so the pipe runs straight through the hub — and one straight
    /// out of each linked end's socket.
    /// </summary>
    protected List<Vector3> PipeLinePoints(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var nodes     = PipeNodePoints(pipe);
        var leadIns   = new List<int>();
        var distances = new List<float>();
        for (int i = 0; i < pipe.nodes.Count; i++)
        {
            var n = pipe.nodes[i];
            if (!n.hub || !n.hubLeadIns) continue;
            leadIns.Add(i);
            distances.Add(n.hubLeadInDistance);
        }
        var line = leadIns.Count == 0 ? nodes : PipeMesh.WithLeadIns(nodes, leadIns, distances);
        if (nodes.Count < 2) return line;

        if (line == nodes) line = new List<Vector3>(nodes);
        if (PipeSocketLeadIn(pipe, 0, nodes, out Vector3 first)) line.Insert(1, first);
        if (PipeSocketLeadIn(pipe, nodes.Count - 1, nodes, out Vector3 last)) line.Insert(line.Count - 1, last);
        return line;
    }

    /// <summary>The pipe's thickness at each node — its own where it overrides it.</summary>
    protected static List<float> PipeNodeThicknesses(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var thick = new List<float>(pipe.nodes.Count);
        for (int i = 0; i < pipe.nodes.Count; i++) thick.Add(pipe.ThicknessAt(i));
        return thick;
    }

    /// <summary>
    /// The thickness at each of <see cref="PipeLinePoints"/>' points, a hub's lead-ins taking
    /// the hub's — or null when no node overrides it, so the pipe is built one thickness all along.
    /// </summary>
    protected List<float> PipeLineThicknesses(LevelSelectDesignerData.DesignerPipe pipe)
    {
        if (!pipe.HasThicknessOverride) return null;
        var leadIns = new List<int>();
        for (int i = 0; i < pipe.nodes.Count; i++)
            if (pipe.nodes[i].hub && pipe.nodes[i].hubLeadIns) leadIns.Add(i);
        var thick = PipeMesh.ThicknessesWithLeadIns(PipeNodeThicknesses(pipe), pipe.nodes.Count, leadIns);
        if (pipe.nodes.Count < 2) return thick;

        // A linked end's lead-in out of its socket takes the end's thickness, as PipeLinePoints puts it in.
        int last = pipe.nodes.Count - 1;
        if (TryPipeNodeSocket(pipe, 0, out _))    thick.Insert(1, pipe.ThicknessAt(0));
        if (TryPipeNodeSocket(pipe, last, out _)) thick.Insert(thick.Count - 1, pipe.ThicknessAt(last));
        return thick;
    }

    /// <summary>
    /// The pipe's rounded centre line as the build draws it, and the thickness at each of its
    /// points — the pipe's own all along when no node overrides it.
    /// </summary>
    protected List<Vector3> PipeCentreLine(LevelSelectDesignerData.DesignerPipe pipe, out List<float> thickness)
    {
        var points = PipeLinePoints(pipe);
        var lineThick = PipeLineThicknesses(pipe);
        if (lineThick != null) return PipeMesh.CentreLine(points, lineThick, out thickness);

        var line = PipeMesh.CentreLine(points, pipe.pipeThickness);
        thickness = Enumerable.Repeat(pipe.pipeThickness, line.Count).ToList();
        return line;
    }

    // ─────────────────────────────────────────────
    // HUBS
    // ─────────────────────────────────────────────

    /// <summary>The pipe and node index of the hub <paramref name="hubId"/>, if it is still a hub.</summary>
    protected bool FindPipeHub(string hubId, out LevelSelectDesignerData.DesignerPipe pipe, out int node)
    {
        pipe = null; node = -1;
        var pipes = DesignerPipes;
        if (string.IsNullOrEmpty(hubId) || pipes == null) return false;
        foreach (var p in pipes)
        {
            if (p?.nodes == null) continue;
            int i = p.nodes.FindIndex(n => n != null && n.hub && n.hubId == hubId);
            if (i < 0) continue;
            pipe = p; node = i;
            return true;
        }
        return false;
    }

    /// <summary>
    /// A hub in the pipe's own frame (world x and z, y up from the rim top). Its ring stands out
    /// level and square to the pipe, on the side of the tank linked to it — or on the right-hand
    /// side looking along the pipe when no tank is linked.
    /// </summary>
    protected PipeMesh.Hub PipeHubLocal(LevelSelectDesignerData.DesignerPipe pipe, int node)
    {
        var nodes = PipeNodePoints(pipe);
        var n     = pipe.nodes[node];
        var hub   = new PipeMesh.Hub
        {
            centre          = nodes[node],
            axis            = PipeMesh.AxisAt(nodes, node),
            sleeveRadius    = n.hubSleeveRadius,
            sleeveThickness = n.hubSleeveThickness,
            ringRadius      = n.hubRingRadius,
            ringThickness   = n.hubRingThickness,
        };

        // Always level, square to the pipe — so the intake comes up and turns one right angle into
        // it, the way the tap turns down. It stands out on the linked tank's side; with none, on
        // the right-hand side looking along the pipe.
        Vector3 dir = Vector3.Cross(hub.axis, Vector3.up);
        if (PipeHubTankTop(n.hubId, out Vector3 top))
        {
            Vector3 toward = top - (hub.centre + Vector3.up * PipeRimTopY);
            toward.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) dir = toward;           // a pipe running straight up
            else if (Vector3.Dot(dir, toward) < 0f) dir = -dir;
        }
        if (dir.sqrMagnitude < 1e-8f) dir = Vector3.forward;
        if (n.hubFlip) dir = -dir;
        dir.y = 0f;
        hub.ringDir = dir.normalized;
        return hub;
    }

    /// <summary>A hub as <see cref="PipeHubLocal"/> gives it, moved into the world.</summary>
    protected bool TryPipeHubWorld(LevelSelectDesignerData.DesignerPipe pipe, int node, out PipeMesh.Hub hub)
    {
        hub = default;
        if (pipe == null || node < 0 || node >= pipe.nodes.Count) return false;
        hub = PipeHubLocal(pipe, node);
        hub.centre += Vector3.up * PipeRimTopY;
        return true;
    }

    // ─────────────────────────────────────────────
    // CANVAS — DRAWING
    // ─────────────────────────────────────────────

    // The pipe itself (band, bore, supports, nodes) at the Pipes settings' Opacity, on top of any mode fade.
    // (Pipes' Opacity is now its Gizmo Visibility slider, applied as the layer's — see DrawLayer.)
    protected static Color PipeFaded(Color c) => Faded(c);

    protected void DrawPipes()
    {
        var pipes = DesignerPipes;
        if (Event.current.type != EventType.Repaint || pipes == null) return;

        foreach (var pipe in pipes)
        {
            if (pipe == null || pipe.nodes.Count == 0) continue;
            bool selected = pipe.pipeId == _selectedPipeId || IsPicked(PipeKind, pipe.pipeId);

            var body = selected ? LevelSelectDesignerSettings.PipeSelBodyColour : LevelSelectDesignerSettings.PipeBodyColour;
            var bore = selected ? LevelSelectDesignerSettings.PipeSelBoreColour : LevelSelectDesignerSettings.PipeBoreColour;

            // The pipe as a solid band its own thickness, rounded where it will be rounded, with
            // a darker line down the middle for the hollow.
            if (pipe.nodes.Count >= 2)
            {
                var line = PipeCentreLine(pipe, out var thick);
                if (pipe.HasThicknessOverride)
                {
                    // A pipe that changes thickness: the band laid piece by piece, each as wide as
                    // the pipe is there.
                    float px = 1f / Mathf.Max(1e-4f, _zoom);
                    Handles.color = PipeFaded(body);
                    DrawPipeBand(line, i => Mathf.Max(3f * px, thick[i]) * 0.5f);
                    if (thick.Exists(t => (t - pipe.wallThickness * 2f) * _zoom > 1f))
                    {
                        Handles.color = PipeFaded(bore);
                        DrawPipeBand(line, i => Mathf.Max(0f, thick[i] - pipe.wallThickness * 2f) * 0.5f);
                    }
                }
                else
                {
                    var canvas = line.Select(p => (Vector3)WorldToCanvas(p)).ToArray();
                    float width = Mathf.Max(3f, pipe.pipeThickness * _zoom);

                    Handles.color = PipeFaded(body);
                    DrawSolidLine(width, canvas);
                    float hollow = Mathf.Max(0f, pipe.pipeThickness - pipe.wallThickness * 2f) * _zoom;
                    if (hollow > 1f)
                    {
                        Handles.color = PipeFaded(bore);
                        DrawSolidLine(Mathf.Max(1f, hollow), canvas);
                    }
                }

                DrawPipeSupports(pipe, line, thick, selected);
                DrawPipeHubs(pipe);
            }

            // Nodes: solid dots, orange where the node has its own height.
            for (int i = 0; i < pipe.nodes.Count; i++)
            {
                Vector2 at     = WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[i]));
                bool    nodeOn = (selected && pipe.pipeId == _selectedPipeId && i == _selectedPipeNode) ||
                                 IsPicked(PipeNodeKind, NodeRef(pipe.pipeId, i));
                Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeOutlineColour);
                Handles.DrawSolidDisc(at, Vector3.forward, PipeNodeRadius + 1.5f);
                Handles.color = PipeFaded(nodeOn                         ? LevelSelectDesignerSettings.PipeSelColour
                              : pipe.nodes[i].overrideHeight || pipe.nodes[i].overrideHeightAboveWater
                                                                   ? LevelSelectDesignerSettings.PipeOwnHeightColour
                              : body);
                Handles.DrawSolidDisc(at, Vector3.forward, PipeNodeRadius);
            }
        }

        // The ghost leg out to the cursor while a pipe is being laid.
        var drawing = _isDrawingPipe ? SelectedPipe : null;
        if (drawing != null && drawing.nodes.Count > 0 && _canvasRect.Contains(Event.current.mousePosition))
        {
            Handles.color = Faded(LevelSelectDesignerSettings.PipeGhostColour, 0.3f);   // its old alpha
            Handles.DrawDottedLine(WorldToCanvas(PipeNodeWorldFlat(drawing.nodes[drawing.nodes.Count - 1])),
                                   Event.current.mousePosition, 5f);
        }
    }

    // Each hub as its sleeve seen from above — a bar across the pipe as wide as the sleeve and as
    // long as it is thick — and each lead-in as a small dot on the pipe.
    private void DrawPipeHubs(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var nodes = PipeNodePoints(pipe);
        for (int i = 0; i < pipe.nodes.Count; i++)
        {
            var n = pipe.nodes[i];
            if (!n.hub) continue;

            Vector3 axis   = PipeMesh.AxisAt(nodes, i);
            Vector2 at     = WorldToCanvas(PipeNodeWorldFlat(n));
            Vector2 along  = WorldToCanvas(PipeNodeWorldFlat(n) + axis) - at;
            if (along.sqrMagnitude < 1e-8f) along = Vector2.right;
            along.Normalize();
            Vector2 across = new Vector2(-along.y, along.x);

            float half  = Mathf.Max(PipeNodeRadius + 3f, n.hubSleeveRadius * _zoom);
            float thick = Mathf.Max(3f, n.hubSleeveThickness * _zoom);
            Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeOutlineColour);
            DrawSolidLine(thick + 2f, at - across * (half + 1f), at + across * (half + 1f));
            Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeSupportColour);
            DrawSolidLine(thick, at - across * half, at + across * half);

            if (!n.hubLeadIns) continue;
            float d = Mathf.Max(0f, n.hubLeadInDistance);
            Vector3 flat = PipeNodeWorldFlat(n), flatAxis = new Vector3(axis.x, 0f, axis.z);
            for (int side = -1; side <= 1; side += 2)
            {
                if ((side < 0 && i == 0) || (side > 0 && i == pipe.nodes.Count - 1)) continue;
                Vector2 lead = WorldToCanvas(flat + flatAxis * (d * side));
                Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeOutlineColour);
                Handles.DrawSolidDisc(lead, Vector3.forward, PipeNodeRadius * 0.6f + 1.5f);
                Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeSupportColour);
                Handles.DrawSolidDisc(lead, Vector3.forward, PipeNodeRadius * 0.6f);
            }
        }
    }

    // A band down the centre line, halfWidth(i) world units either side of point i, drawn as
    // one quad per piece in the current Handles.color.
    private void DrawPipeBand(List<Vector3> line, Func<int, float> halfWidth)
    {
        var left  = RimCanvasPoints(line, i =>  halfWidth(i));
        var right = RimCanvasPoints(line, i => -halfWidth(i));
        for (int i = 0; i < line.Count - 1; i++)
            Handles.DrawAAConvexPolygon(left[i], left[i + 1], right[i + 1], right[i]);
    }

    // Each support as a short bar laid across the pipe, as wide as the ring and as thick as the stem.
    private void DrawPipeSupports(LevelSelectDesignerData.DesignerPipe pipe, List<Vector3> line,
                                  List<float> lineThick, bool selected)
    {
        var nodes = PipeNodePoints(pipe);
        for (int i = 0; i < pipe.supports.Count; i++)
        {
            if (!TryPipeSupportCanvas(pipe, nodes, line, lineThick, i, out Vector2 at, out Vector2 across,
                                      out float thickness)) continue;

            float half  = Mathf.Max(8f, (thickness * 0.5f + pipe.ringOverhang) * _zoom + 3f);
            float thick = Mathf.Max(2.5f, pipe.supportThickness * _zoom);

            Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeOutlineColour);
            DrawSolidLine(thick + 2f, at - across * (half + 1f), at + across * (half + 1f));
            Handles.color = PipeFaded(selected && pipe.pipeId == _selectedPipeId && i == _selectedPipeSupport
                                      ? LevelSelectDesignerSettings.PipeSelColour
                                      : LevelSelectDesignerSettings.PipeSupportColour);
            DrawSolidLine(thick, at - across * half, at + across * half);
        }

        // The supports ticked on nodes — the same bar, under the node's dot. Picked with the node.
        foreach (int n in PipeSupportNodes(pipe))
        {
            if (!TryPipeSupportCanvas(nodes, line, lineThick, NodeSupport(pipe, n), pipe.pipeThickness,
                                      out Vector2 at, out Vector2 across, out float thickness)) continue;

            float half  = Mathf.Max(8f, (thickness * 0.5f + pipe.ringOverhang) * _zoom + 3f);
            float thick = Mathf.Max(2.5f, pipe.supportThickness * _zoom);

            Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeOutlineColour);
            DrawSolidLine(thick + 2f, at - across * (half + 1f), at + across * (half + 1f));
            Handles.color = PipeFaded(LevelSelectDesignerSettings.PipeSupportColour);
            DrawSolidLine(thick, at - across * half, at + across * half);
        }
    }

    /// <summary>
    /// Canvas position of a support, the canvas direction straight across the pipe there, and
    /// the pipe's thickness there.
    /// </summary>
    private bool TryPipeSupportCanvas(LevelSelectDesignerData.DesignerPipe pipe, List<Vector3> nodes,
                                      List<Vector3> line, List<float> thick, int index,
                                      out Vector2 at, out Vector2 across, out float thickness)
    {
        at = across = default;
        thickness = pipe.pipeThickness;
        if (pipe.nodes.Count < 2 || index < 0 || index >= pipe.supports.Count) return false;
        return TryPipeSupportCanvas(nodes, line, thick, ToMeshSupport(pipe.supports[index]), pipe.pipeThickness,
                                    out at, out across, out thickness);
    }

    // The same for any support on the pipe, placed or ticked on a node.
    private bool TryPipeSupportCanvas(List<Vector3> nodes, List<Vector3> line, List<float> thick,
                                      PipeMesh.Support support, float pipeThickness,
                                      out Vector2 at, out Vector2 across, out float thickness)
    {
        at = across = default;
        thickness = pipeThickness;
        if (nodes == null || nodes.Count < 2 || line == null || line.Count < 2) return false;

        PipeMesh.SupportOnLine(nodes, line, thick, support, out Vector3 p, out Vector3 t, out thickness);
        at = WorldToCanvas(p);
        Vector2 dir = WorldToCanvas(p + t) - at;
        if (dir.sqrMagnitude < 1e-8f) dir = Vector2.right;
        dir.Normalize();
        across = new Vector2(-dir.y, dir.x);
        return true;
    }

    private static PipeMesh.Support ToMeshSupport(LevelSelectDesignerData.PipeSupport s)
        => new PipeMesh.Support { leg = s.leg, along = s.along };

    /// <summary>A support standing at node <paramref name="node"/>: the start of its leg, or the end of the last one.</summary>
    private static PipeMesh.Support NodeSupport(LevelSelectDesignerData.DesignerPipe pipe, int node)
    {
        int last = pipe.nodes.Count - 1;
        return node >= last ? new PipeMesh.Support { leg = Mathf.Max(0, last - 1), along = 1f }
                            : new PipeMesh.Support { leg = node, along = 0f };
    }

    /// <summary>The nodes with Support ticked.</summary>
    private static IEnumerable<int> PipeSupportNodes(LevelSelectDesignerData.DesignerPipe pipe)
    {
        for (int i = 0; i < pipe.nodes.Count; i++)
            if (pipe.nodes[i] != null && pipe.nodes[i].support) yield return i;
    }

    /// <summary>
    /// Every support the pipe is built with: the ones placed along it, then one at each node with
    /// Support ticked. <see cref="PipeSupportFeet"/> lists their feet in the same order.
    /// </summary>
    private static List<PipeMesh.Support> PipeMeshSupports(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var all = pipe.supports.Select(ToMeshSupport).ToList();
        if (pipe.nodes.Count >= 2)
            foreach (int i in PipeSupportNodes(pipe)) all.Add(NodeSupport(pipe, i));
        return all;
    }

    /// <summary>How many supports the pipe has — placed along it, and ticked on its nodes.</summary>
    protected static int PipeSupportCount(LevelSelectDesignerData.DesignerPipe pipe)
        => pipe.supports.Count + (pipe.nodes.Count >= 2 ? PipeSupportNodes(pipe).Count() : 0);

    // ─────────────────────────────────────────────
    // CANVAS — HIT TESTING
    // ─────────────────────────────────────────────

    protected bool FindPipeNodeAtCanvas(Vector2 canvas, out string pipeId, out int node)
    {
        pipeId = null; node = -1;
        foreach (var hit in PipeNodesAtCanvas(canvas))
        {
            pipeId = hit.pipeId; node = hit.node;
            return true;
        }
        return false;
    }

    /// <summary>Every pipe node under the cursor, top-most first — the first is <see cref="FindPipeNodeAtCanvas"/>'s.</summary>
    protected IEnumerable<(string pipeId, int node)> PipeNodesAtCanvas(Vector2 canvas)
    {
        var pipes = DesignerPipes;
        if (pipes == null) yield break;
        float reach = PipeHitReach * PipeHitReach;
        for (int p = pipes.Count - 1; p >= 0; p--)
        {
            var pipe = pipes[p];
            if (pipe == null) continue;
            for (int i = pipe.nodes.Count - 1; i >= 0; i--)
            {
                if ((canvas - WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[i]))).sqrMagnitude > reach) continue;
                yield return (pipe.pipeId, i);
            }
        }
    }

    protected bool FindPipeSupportAtCanvas(Vector2 canvas, out string pipeId, out int support)
    {
        pipeId = null; support = -1;
        var pipes = DesignerPipes;
        if (pipes == null) return false;
        for (int p = pipes.Count - 1; p >= 0; p--)
        {
            var pipe = pipes[p];
            if (pipe == null || pipe.nodes.Count < 2 || pipe.supports.Count == 0) continue;

            var nodes = PipeNodePoints(pipe);
            var line  = PipeCentreLine(pipe, out var thick);

            for (int i = pipe.supports.Count - 1; i >= 0; i--)
            {
                if (!TryPipeSupportCanvas(pipe, nodes, line, thick, i, out Vector2 at, out Vector2 across,
                                          out float thickness)) continue;
                float half = Mathf.Max(8f, (thickness * 0.5f + pipe.ringOverhang) * _zoom + 3f);
                if (PipeSegmentDistance(canvas, at - across * half, at + across * half) > PipeHitReach * 0.6f) continue;
                pipeId = pipe.pipeId; support = i;
                return true;
            }
        }
        return false;
    }

    /// <summary>The pipe under the cursor, and the leg and fraction along it nearest the cursor.</summary>
    protected bool FindPipeAtCanvas(Vector2 canvas, out string pipeId, out int leg, out float along)
    {
        pipeId = null; leg = -1; along = 0f;
        var pipes = DesignerPipes;
        if (pipes == null) return false;
        for (int p = pipes.Count - 1; p >= 0; p--)
        {
            var pipe = pipes[p];
            if (pipe == null || pipe.nodes.Count < 2) continue;

            NearestPipeLeg(pipe, canvas, out int l, out float t, out float dist);
            float thickest = Mathf.Max(pipe.ThicknessAt(l), pipe.ThicknessAt(l + 1));
            if (dist > Mathf.Max(PipeHitReach, thickest * _zoom * 0.5f + 3f)) continue;
            pipeId = pipe.pipeId; leg = l; along = t;
            return true;
        }
        return false;
    }

    // Nearest point on the pipe's straight legs, in canvas space.
    protected void NearestPipeLeg(LevelSelectDesignerData.DesignerPipe pipe, Vector2 canvas,
                                  out int leg, out float along, out float dist)
    {
        leg = 0; along = 0f; dist = float.MaxValue;
        for (int i = 0; i < pipe.nodes.Count - 1; i++)
        {
            Vector2 a = WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[i]));
            Vector2 b = WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[i + 1]));
            Vector2 ab = b - a;
            float   t  = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(canvas - a, ab) / ab.sqrMagnitude) : 0f;
            float   d  = (canvas - (a + ab * t)).magnitude;
            if (d >= dist) continue;
            dist = d; leg = i; along = t;
        }
    }

    private static float PipeSegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float   t  = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return (p - (a + ab * t)).magnitude;
    }

    // ─────────────────────────────────────────────
    // CANVAS — EDITING
    // ─────────────────────────────────────────────

    /// <summary>The Pipes tool on the map.</summary>
    protected void HandlePipeMode(Event e)
    {
        if (e.type == EventType.KeyDown)
        {
            if (_isDrawingPipe && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter ||
                                   e.keyCode == KeyCode.Escape))
            {
                FinishDrawingPipe();
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)
            {
                DeleteSelectedPipePart();
                e.Use();
                return;
            }
            // D with the whole pipe picked (not one of its nodes or supports): a copy beside it.
            if (e.keyCode == KeyCode.D && GUIUtility.keyboardControl == 0 && !_isDrawingPipe &&
                _selectedPipeNode < 0 && _selectedPipeSupport < 0 && SelectedPipe != null)
            {
                DuplicatePipe(SelectedPipe);
                e.Use();
                return;
            }
        }

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            var pipes = DesignerPipes;
            if (pipes == null) return;

            if (_isDrawingPipe)
            {
                if (e.clickCount >= 2) FinishDrawingPipe();
                else                   AddPipeNode(SelectedPipe, e.mousePosition);
                e.Use();
                return;
            }

            if (FindPipeNodeAtCanvas(e.mousePosition, out string nodePipe, out int node))
            {
                SelectPipe(nodePipe, node, -1);
                var pipe = SelectedPipe;
                _pipeDragOffset = e.mousePosition - WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[node]));
                BeginPipeNodeSlide(e, pipe, node);   // Alt+drag slides it along the pipe
                _isDraggingPipe = true;
                _pipeNodeMoved  = false;
                e.Use();
                return;
            }

            if (FindPipeSupportAtCanvas(e.mousePosition, out string supportPipe, out int support))
            {
                SelectPipe(supportPipe, -1, support);
                _isDraggingPipe = true;
                _pipeNodeMoved  = false;
                e.Use();
                return;
            }

            if (FindPipeAtCanvas(e.mousePosition, out string pipeId, out int leg, out float along))
            {
                if (e.shift)
                {
                    var pipe = PipeById(pipeId);
                    Undo.RecordObject(DesignData, "Add Pipe Support");
                    pipe.supports.Add(new LevelSelectDesignerData.PipeSupport { leg = leg, along = along });
                    SelectPipe(pipeId, -1, pipe.supports.Count - 1);
                    _isDraggingPipe = true;
                    _pipeNodeMoved  = false;
                    MarkDirty();
                    RebuildPipe(pipe);
                }
                else
                {
                    SelectPipe(pipeId, -1, -1);
                }
                e.Use();
                return;
            }

            // Empty space: a new pipe starts here.
            Undo.RecordObject(DesignData, "Add Pipe");
            var fresh = new LevelSelectDesignerData.DesignerPipe { pipeId = Guid.NewGuid().ToString() };
            pipes.Add(fresh);
            SelectPipe(fresh.pipeId, -1, -1);
            _isDrawingPipe = true;
            AddPipeNode(fresh, e.mousePosition);
            e.Use();
            return;
        }

        // Right-click a pipe node, support or line: its menu (NodeMenuCoreModule.cs).
        if (HandleNodeMenu(e, NodeMenuPaths.Pipes)) return;

        HandlePipeDrag(e);
    }

    /// <summary>A held pipe node or support following the mouse, and its pipe rebuilt once it is let go.</summary>
    protected void HandlePipeDrag(Event e)
    {
        if (e.type == EventType.MouseDrag && _isDraggingPipe)
        {
            var pipe = SelectedPipe;
            if (pipe != null && _selectedPipeNode >= 0 && _selectedPipeNode < pipe.nodes.Count)
            {
                // A linked end is held by its socket: set its Socket to None to move it freely.
                if (IsPipeNodeLinked(pipe, _selectedPipeNode)) { e.Use(); return; }

                Undo.RecordObject(DesignData, "Move Pipe Node");
                Vector2 xz = NodeSlideDragTo(_pipeSlideLine, e.mousePosition - _pipeDragOffset);
                pipe.nodes[_selectedPipeNode].positionXZ = xz;
                _pipeNodeMoved = true;
                MarkDirty();
            }
            else if (pipe != null && _selectedPipeSupport >= 0 && _selectedPipeSupport < pipe.supports.Count)
            {
                Undo.RecordObject(DesignData, "Move Pipe Support");
                NearestPipeLeg(pipe, e.mousePosition, out int leg, out float along, out _);
                pipe.supports[_selectedPipeSupport].leg   = leg;
                pipe.supports[_selectedPipeSupport].along = along;
                _pipeNodeMoved = true;
                MarkDirty();
            }
            Repaint();
            e.Use();
            return;
        }

        if (e.type == EventType.MouseUp && _isDraggingPipe)
        {
            _isDraggingPipe = false;
            _pipeSlideLine  = null;
            if (_pipeNodeMoved) RebuildPipe(SelectedPipe);
            e.Use();
        }
    }

    /// <summary>
    /// Called on every pipe node pick: Alt held on a middle node sets up a slide along the straight
    /// legs either side of it, stopping short of the nodes either side by the same gap as walls.
    /// Only XZ moves; its height stays its own. A pipe's end nodes don't slide — Alt+click just
    /// picks them and drags them as usual.
    /// </summary>
    protected void BeginPipeNodeSlide(Event e, LevelSelectDesignerData.DesignerPipe pipe, int i)
    {
        _pipeSlideLine = null;
        if (!e.alt || e.shift || pipe == null) return;
        int n = pipe.nodes.Count;
        if (i <= 0 || i >= n - 1) return;

        Vector2 a = pipe.nodes[i - 1].positionXZ, b = pipe.nodes[i].positionXZ, c = pipe.nodes[i + 1].positionXZ;
        _pipeSlideLine = new List<Vector2>
        {
            Vector2.Lerp(a, b, NodeSlideEndGap),
            b,
            Vector2.Lerp(b, c, 1f - NodeSlideEndGap),
        };
    }

    /// <summary>Shows a pipe (and its node or support) in the panel. A designer may follow it with its own picking.</summary>
    protected virtual void SelectPipe(string pipeId, int node, int support)
    {
        _selectedPipeId      = pipeId;
        _selectedPipeNode    = node;
        _selectedPipeSupport = support;
        GUI.FocusControl(null);
        Repaint();
    }

    protected void AddPipeNode(LevelSelectDesignerData.DesignerPipe pipe, Vector2 canvas)
    {
        if (pipe == null) return;
        Undo.RecordObject(DesignData, "Add Pipe Node");
        pipe.nodes.Add(new LevelSelectDesignerData.PipeNode { positionXZ = CanvasToWorld2D(canvas) });
        _selectedPipeNode = pipe.nodes.Count - 1;
        MarkDirty();
        Repaint();
    }

    // A pipe needs two nodes to be a pipe; one finished with fewer is taken away again.
    protected void FinishDrawingPipe()
    {
        _isDrawingPipe = false;
        var pipe = SelectedPipe;
        if (pipe != null && pipe.nodes.Count < 2)
        {
            Undo.RecordObject(DesignData, "Remove Pipe");
            DesignerPipes.Remove(pipe);
            _selectedPipeId = null;
            MarkDirty();
        }
        else
        {
            RebuildPipe(pipe);
        }
        _selectedPipeNode = -1;
        Repaint();
    }

    /// <summary>Removes the selected support, else the selected node, else the whole selected pipe.</summary>
    protected void DeleteSelectedPipePart()
    {
        var pipe = SelectedPipe;
        if (pipe == null) return;

        if (_selectedPipeSupport >= 0 && _selectedPipeSupport < pipe.supports.Count)
        {
            Undo.RecordObject(DesignData, "Delete Pipe Support");
            pipe.supports.RemoveAt(_selectedPipeSupport);
            _selectedPipeSupport = -1;
            MarkDirty();
            RebuildPipe(pipe);
        }
        else if (_selectedPipeNode >= 0 && _selectedPipeNode < pipe.nodes.Count)
        {
            Undo.RecordObject(DesignData, "Delete Pipe Node");
            RemovePipeNode(pipe, _selectedPipeNode);
            _selectedPipeNode = -1;
            if (pipe.nodes.Count < 2 && !_isDrawingPipe) RemovePipe(pipe);
            else                                         RebuildPipe(pipe);
            MarkDirty();
        }
        else
        {
            Undo.RecordObject(DesignData, "Delete Pipe");
            RemovePipe(pipe);
            MarkDirty();
        }
        Repaint();
    }

    /// <summary>
    /// D on a whole pipe: a copy of it — nodes, supports, settings, still linked to the same Pipe
    /// Preset — set down a short way off to its side, and shown in the panel. A socket takes one
    /// pipe end, so the copy's ends are left free; its hubs get their own ids, so a tank stays fed
    /// by the original. Hands back the copy's id, or null when there was nothing to copy.
    /// </summary>
    protected string DuplicatePipe(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var pipes = DesignerPipes;
        if (pipe == null || pipes == null || pipe.nodes.Count < 2) return null;

        Undo.RecordObject(DesignData, "Duplicate Pipe");

        // Off to its side — square to its run from first node to last — by four of its thickest
        // part, or a little way on the map if that would leave it touching.
        Vector2 run  = pipe.nodes[pipe.nodes.Count - 1].positionXZ - pipe.nodes[0].positionXZ;
        Vector2 side = run.sqrMagnitude > 1e-8f ? new Vector2(-run.y, run.x).normalized : Vector2.right;
        float thickest = pipe.pipeThickness;
        for (int i = 0; i < pipe.nodes.Count; i++) thickest = Mathf.Max(thickest, pipe.ThicknessAt(i));
        Vector2 shift = side * Mathf.Max(thickest * 4f, 24f / Mathf.Max(1e-4f, _zoom));

        var copy = JsonUtility.FromJson<LevelSelectDesignerData.DesignerPipe>(JsonUtility.ToJson(pipe));
        copy.pipeId     = Guid.NewGuid().ToString();
        copy.pipePreset = pipe.pipePreset;   // still linked to the same preset
        foreach (var node in copy.nodes)
        {
            if (node == null) continue;
            node.positionXZ += shift;
            node.socketKey   = null;
            if (node.hub) node.hubId = Guid.NewGuid().ToString();
        }

        pipes.Insert(pipes.IndexOf(pipe) + 1, copy);
        _isDrawingPipe  = false;
        _isDraggingPipe = false;
        SelectPipe(copy.pipeId, -1, -1);
        MarkDirty();
        RebuildPipe(copy);
        Repaint();
        return copy.pipeId;
    }

    // Takes a node out and puts every support back on the nearest point of the legs left, so a
    // support stays where it stood on the map rather than jumping with the leg numbering.
    protected static void RemovePipeNode(LevelSelectDesignerData.DesignerPipe pipe, int index)
    {
        var standing = pipe.supports.Select(s => SupportFlat(pipe, s)).ToList();
        pipe.nodes.RemoveAt(index);
        if (pipe.nodes.Count < 2) { pipe.supports.Clear(); return; }

        for (int i = 0; i < pipe.supports.Count; i++)
        {
            Vector2 p = standing[i];
            float best = float.MaxValue;
            for (int leg = 0; leg < pipe.nodes.Count - 1; leg++)
            {
                Vector2 a = pipe.nodes[leg].positionXZ, ab = pipe.nodes[leg + 1].positionXZ - a;
                float   t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float   d = (p - (a + ab * t)).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                pipe.supports[i].leg   = leg;
                pipe.supports[i].along = t;
            }
        }
    }

    /// <summary>
    /// Adds a node at `at` (0 = off the start, Count = off the end, else between at-1 and at):
    /// halfway between the two nodes either side, or off an end by half the end leg's length.
    /// Supports keep where they stand — a leg split in half hands its supports to whichever half
    /// they are on, and the legs after it are renumbered.
    /// </summary>
    protected static void InsertPipeNode(LevelSelectDesignerData.DesignerPipe pipe, int at)
    {
        var nodes = pipe.nodes;
        int count = nodes.Count;
        LevelSelectDesignerData.PipeNode fresh;

        if (at > 0 && at < count)
        {
            int prev = at - 1;
            fresh = new LevelSelectDesignerData.PipeNode
                { positionXZ = (nodes[prev].positionXZ + nodes[at].positionXZ) * 0.5f };

            // A new node between two with their own heights sits between those heights.
            if (nodes[prev].overrideHeight || nodes[at].overrideHeight)
            {
                fresh.overrideHeight = true;
                fresh.height         = (pipe.HeightAt(prev) + pipe.HeightAt(at)) * 0.5f;
            }
            if (nodes[prev].overrideHeightAboveWater || nodes[at].overrideHeightAboveWater)
            {
                fresh.overrideHeightAboveWater = true;
                fresh.heightAboveWater         = (pipe.HeightAboveWaterAt(prev) + pipe.HeightAboveWaterAt(at)) * 0.5f;
            }

            // And between two with their own thicknesses, between those thicknesses.
            if (nodes[prev].overrideThickness || nodes[at].overrideThickness)
            {
                fresh.overrideThickness = true;
                fresh.thickness         = (pipe.ThicknessAt(prev) + pipe.ThicknessAt(at)) * 0.5f;
            }

            foreach (var s in pipe.supports)
            {
                if (s.leg > prev) s.leg++;
                else if (s.leg == prev)
                {
                    if (s.along < 0.5f) s.along *= 2f;
                    else { s.leg++; s.along = s.along * 2f - 1f; }
                }
            }
        }
        else
        {
            bool    atStart = at <= 0;
            var     endNode = nodes[atStart ? 0 : count - 1];
            Vector2 inner   = nodes[atStart ? 1 : count - 2].positionXZ;
            fresh = new LevelSelectDesignerData.PipeNode
            {
                positionXZ     = endNode.positionXZ + (endNode.positionXZ - inner) * 0.5f,
                overrideHeight    = endNode.overrideHeight,
                height            = endNode.height,
                overrideHeightAboveWater = endNode.overrideHeightAboveWater,
                heightAboveWater         = endNode.heightAboveWater,
                overrideThickness = endNode.overrideThickness,
                thickness         = endNode.thickness,
            };

            // The new node is the end now, so it takes the socket link: the pipe stays in its
            // socket, and the old end becomes a node along the way.
            fresh.socketKey   = endNode.socketKey;
            endNode.socketKey = null;
            if (atStart) foreach (var s in pipe.supports) s.leg++;
            at = atStart ? 0 : count;
        }

        nodes.Insert(at, fresh);
    }

    private static Vector2 SupportFlat(LevelSelectDesignerData.DesignerPipe pipe, LevelSelectDesignerData.PipeSupport s)
    {
        int leg = Mathf.Clamp(s.leg, 0, Mathf.Max(0, pipe.nodes.Count - 2));
        if (pipe.nodes.Count < 2) return pipe.nodes.Count == 1 ? pipe.nodes[0].positionXZ : Vector2.zero;
        return Vector2.Lerp(pipe.nodes[leg].positionXZ, pipe.nodes[leg + 1].positionXZ, s.along);
    }

    protected void RemovePipe(LevelSelectDesignerData.DesignerPipe pipe)
    {
        DesignerPipes.Remove(pipe);
        var record = FindObjectsOfType<PipeMesh>().FirstOrDefault(r => r.pipeId == pipe.pipeId);
        if (record != null) Undo.DestroyObjectImmediate(record.gameObject);
        _selectedPipeId      = null;
        _selectedPipeNode    = -1;
        _selectedPipeSupport = -1;
        _isDrawingPipe       = false;

        // A tank whose hub went with the pipe loses its intake.
        AfterPipesChanged();
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    protected void DrawSelectedPipeProps()
    {
        if (!PipePanelShown) return;
        var pipe = SelectedPipe;
        if (pipe == null) return;

        EditorGUILayout.Space(6);
        SelectionHeading("Pipe");
        EditorGUILayout.LabelField($"{pipe.nodes.Count} nodes, {PipeSupportCount(pipe)} supports",
                                   EditorStyles.miniLabel);

        DrawPipeSettings(pipe);

        if (OcclusionToggle(ref pipe.occlusion, ref pipe.occlusionStyle)) RebuildPipe(pipe);

        bool  texOn    = pipe.textureScaleOverride;
        float texScale = pipe.textureScale;
        if (DrawTextureScaleOverrideField(ref texOn, ref texScale, pipe.Designation))
        {
            Undo.RecordObject(DesignData, "Edit Texture Scale Override");
            pipe.textureScaleOverride = texOn;
            pipe.textureScale         = texScale;
            MarkDirty();
            ApplyTextureScaleOverrideLive(PipeMeshName(pipe), texOn, texScale);
        }

        DrawPipeNodeList(pipe);

        EditorGUILayout.Space(2);
        GUI.backgroundColor = new Color(1f, 0.4f, 0.4f);
        if (GUILayout.Button("Delete Pipe"))
        {
            Undo.RecordObject(DesignData, "Delete Pipe");
            RemovePipe(pipe);
            MarkDirty();
        }
        GUI.backgroundColor = Color.white;
    }

    /// <summary>
    /// Every node in order, one box each, as a wall's node list: open a node and its rows show
    /// inside its box. Only one is open at a time — the selected node, drawn first under
    /// "Selected:", and again in its own place in the list, highlighted but closed.
    /// </summary>
    protected void DrawPipeNodeList(LevelSelectDesignerData.DesignerPipe pipe)
    {
        int count = pipe.nodes.Count;
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Nodes  ({count})", EditorStyles.miniBoldLabel);

        int insertAt = -1;
        foreach (var (i, atTop) in SelectedFirst(count, _selectedPipeNode))
        {
            var  node       = pipe.nodes[i];
            bool isSelected = i == _selectedPipeNode;
            bool isOpen     = atTop;

            if (atTop) EditorGUILayout.LabelField("Selected:", EditorStyles.miniBoldLabel);

            var prevBg = GUI.backgroundColor;
            if (isSelected) GUI.backgroundColor = new Color(0.3f, 0.7f, 1f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUI.backgroundColor = prevBg;

            using (var row = BeginPanelRow())
            {
                string label = $"{(isOpen ? "▼" : "▶")} Node {i + 1}" +
                               (IsPipeNodeLinked(pipe, i) ? "  ⊙ socket" : "") +
                               (node.support ? "  support" : "") +
                               (node.hub ? "  ◎ hub" : "") +
                               (node.overrideHeight    ? $"  h {node.height:0.##}"    : "") +
                               (node.overrideHeightAboveWater ? $"  w {node.heightAboveWater:0.##}" : "") +
                               (node.overrideThickness ? $"  t {node.thickness:0.##}" : "");
                if (row.Button(label, EditorStyles.label))
                    SelectPipe(pipe.pipeId, isSelected ? -1 : i, -1);

                // Ping and Before/After only on the open node, to keep the list readable.
                if (isOpen)
                {
                    DrawNodePingButton(PipeNodeWorld(pipe, i), row);
                    if (count >= 2)
                    {
                        row.Fit(58 + 52);   // + Before and + After stay together
                        if (GUILayout.Button(new GUIContent("+ Before", "Add a node between this one and the one before it."),
                                             EditorStyles.miniButtonLeft, GUILayout.Width(58)))
                            insertAt = i;
                        if (GUILayout.Button(new GUIContent("+ After", "Add a node between this one and the one after it."),
                                             EditorStyles.miniButtonRight, GUILayout.Width(52)))
                            insertAt = i + 1;
                    }
                }
            }

            if (isOpen)
            {
                EditorGUI.indentLevel++;
                DrawPipeNodeProps(pipe, i);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
            if (isOpen) EditorGUILayout.Space(6);
        }

        // Carried out once the list has finished drawing rather than changing it half way down.
        if (insertAt >= 0)
        {
            Undo.RecordObject(DesignData, "Add Pipe Node");
            InsertPipeNode(pipe, insertAt);
            SelectPipe(pipe.pipeId, insertAt, -1);
            MarkDirty();
            RebuildPipe(pipe);
        }
    }

    /// <summary>A node's socket, own height and thickness, and Hub — drawn inside its box in the node list.</summary>
    protected void DrawPipeNodeProps(LevelSelectDesignerData.DesignerPipe pipe, int index)
    {
        var node = pipe.nodes[index];

        // An end node can sit in a lollipop's Pipe Connector socket.
        bool linked = false;
        if (IsPipeEnd(pipe, index))
        {
            DrawPipeSocketField(pipe, index);
            linked = IsPipeNodeLinked(pipe, index);
        }

        EditorGUI.BeginChangeCheck();
        bool support = EditorGUILayout.Toggle(
            new GUIContent("Support", "Stand a support at this node: a stem down to the ground and a ring round " +
                                      "the pipe, the same as a support placed along the pipe."),
            node.support);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Pipe");
            node.support = support;
            MarkDirty();
            RebuildPipe(pipe);
        }

        EditorGUI.BeginChangeCheck();

        bool  nodeOverride, waterOverride, thickOverride, hub, hubLeadIns, hubFlip;
        float nodeHeight, nodeWaterHeight, nodeThickness;
        float hubLeadInDistance = node.hubLeadInDistance, sleeveRadius = node.hubSleeveRadius,
              sleeveThickness = node.hubSleeveThickness, ringRadius = node.hubRingRadius,
              ringThickness = node.hubRingThickness;
        hubLeadIns = node.hubLeadIns;
        hubFlip    = node.hubFlip;

        using (new EditorGUI.DisabledScope(linked))
        {
            nodeOverride = EditorGUILayout.Toggle(
                new GUIContent("Override Height", "Give this node its own height. Left off, it takes the pipe's. " +
                                                  "A node in a socket takes the socket's height."),
                node.overrideHeight);
            using (new EditorGUI.DisabledScope(!nodeOverride))
                nodeHeight = EditorGUILayout.FloatField(
                    new GUIContent("Height", "How far the pipe's centre line stands above the ground under this " +
                                             "node — above the flat water surface while the pipe's Follow " +
                                             "Landscape is off. Below 0 sinks it."),
                    nodeOverride ? node.height : pipe.height);

            // Only counts while the pipe follows the landscape and uses Height Above Water — greyed otherwise.
            using (new EditorGUI.DisabledScope(!pipe.followLandscape || !pipe.useHeightAboveWater))
            {
                waterOverride = EditorGUILayout.Toggle(
                    new GUIContent("Override Height Above Water", "Give this node its own Height Above Water. Left " +
                                                                  "off, it takes the pipe's. Only counts while the " +
                                                                  "pipe's Follow Landscape and Use Height Above Water " +
                                                                  "are ticked and this node is over the water."),
                    node.overrideHeightAboveWater);
                using (new EditorGUI.DisabledScope(!waterOverride))
                    nodeWaterHeight = EditorGUILayout.FloatField(
                        new GUIContent("Height Above Water", "How far the pipe's centre line stands above the flat " +
                                                             "water surface at this node."),
                        waterOverride ? node.heightAboveWater : pipe.heightAboveWater);
            }
        }

        thickOverride = EditorGUILayout.Toggle(
            new GUIContent("Override Thickness", "Give this node its own pipe thickness. Left off, it takes " +
                                                 "the pipe's. The pipe eases from one node's thickness to the next."),
            node.overrideThickness);
        using (new EditorGUI.DisabledScope(!thickOverride))
            nodeThickness = EditorGUILayout.FloatField(
                new GUIContent("Thickness", "The pipe's thickness across the outside at this node."),
                thickOverride ? node.thickness : pipe.pipeThickness);

        hub = EditorGUILayout.Toggle(
            new GUIContent("Hub", "Make this node a hub: a sleeve round the pipe with a ring standing out of it " +
                                  "at a right angle, which a soul juice tank's intake can be linked into."),
            node.hub);
        if (hub)
        {
            EditorGUI.indentLevel++;
            hubLeadIns = EditorGUILayout.Toggle(
                new GUIContent("Lead-ins", "Put a lead-in either side of the hub, so the pipe runs straight " +
                                           "through it and bends at the lead-ins instead."),
                node.hubLeadIns);
            using (new EditorGUI.DisabledScope(!hubLeadIns))
                hubLeadInDistance = EditorGUILayout.FloatField(
                    new GUIContent("Lead-in Distance", "How far each lead-in is from the hub, along the pipe."),
                    node.hubLeadInDistance);
            sleeveRadius = EditorGUILayout.FloatField(
                new GUIContent("Sleeve Radius", "Radius of the sleeve round the pipe, out to its outside."),
                node.hubSleeveRadius);
            sleeveThickness = EditorGUILayout.FloatField(
                new GUIContent("Sleeve Thickness", "How long the sleeve is along the pipe."),
                node.hubSleeveThickness);
            ringRadius = EditorGUILayout.FloatField(
                new GUIContent("Ring Radius", "Radius of the ring standing out of the sleeve, the intake goes into."),
                node.hubRingRadius);
            ringThickness = EditorGUILayout.FloatField(
                new GUIContent("Ring Thickness", "How far the ring stands out past the sleeve. It stands out " +
                                                 "level, on the linked tank's side (the right-hand side " +
                                                 "looking along the pipe with none)."),
                node.hubRingThickness);
            hubFlip = EditorGUILayout.Toggle(
                new GUIContent("Flip Side", "Put the ring on the other side of the pipe."), node.hubFlip);

            DrawPipeHubNote(node);
            EditorGUI.indentLevel--;
        }

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Pipe");
            // Switching the override on starts it from the height the node already had.
            if (nodeOverride && !node.overrideHeight) nodeHeight = pipe.height;
            node.overrideHeight = nodeOverride;
            if (nodeOverride) node.height = nodeHeight;

            if (waterOverride && !node.overrideHeightAboveWater) nodeWaterHeight = pipe.heightAboveWater;
            node.overrideHeightAboveWater = waterOverride;
            if (waterOverride) node.heightAboveWater = nodeWaterHeight;

            if (thickOverride && !node.overrideThickness) nodeThickness = pipe.pipeThickness;
            node.overrideThickness = thickOverride;
            if (thickOverride) node.thickness = Mathf.Max(0.01f, nodeThickness);

            node.hub = hub;
            if (hub && string.IsNullOrEmpty(node.hubId)) node.hubId = Guid.NewGuid().ToString();
            node.hubLeadIns         = hubLeadIns;
            node.hubLeadInDistance  = Mathf.Max(0f, hubLeadInDistance);
            node.hubSleeveRadius    = Mathf.Max(0.001f, sleeveRadius);
            node.hubSleeveThickness = Mathf.Max(0.001f, sleeveThickness);
            node.hubRingRadius      = Mathf.Max(0.001f, ringRadius);
            node.hubRingThickness   = Mathf.Max(0f, ringThickness);
            node.hubFlip            = hubFlip;
            MarkDirty();
            RebuildAfterEdit(pipe, () => RebuildPipe(pipe));
        }
    }

    internal const string PipePresetFolder = "Assets/ScriptsData/DataScripts/PipePresets";

    /// <summary>
    /// The pipe's Height (its own, never in the preset), then its preset and the settings it
    /// carries — thicknesses, ring, Soul Juice Pipe.
    /// Pick a preset from the dropdown to put its settings on this pipe, Edit to open it in the
    /// Preset Editor (every pipe using it changes with it), or New to save this pipe's settings as
    /// one. Linked, the settings show here greyed and are changed in the preset; with no preset
    /// they're edited here.
    /// </summary>
    protected void DrawPipeSettings(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var picked = DrawPresetRow(
            new GUIContent("Pipe Preset", "The pipe presets kept in " + PipePresetFolder +
                                          ". Picking one puts its settings on this pipe; Edit changes them."),
            pipe.pipePreset, PipePresetFolder, "Pipe",
            () =>
            {
                var made = CreateInstance<PipePreset>();
                made.CopyFrom(PipeSettings.Of(pipe));
                return made;
            },
            made =>
            {
                if (DesignData == null) return;
                Undo.RecordObject(DesignData, "New Pipe Preset");
                pipe.pipePreset = made;
                MarkDirty();
                Repaint();
            });

        if (picked != pipe.pipePreset)
        {
            Undo.RecordObject(DesignData, "Load Pipe Preset");
            pipe.pipePreset = picked;
            if (picked != null) picked.Build().ApplyTo(pipe);
            MarkDirty();
            GUI.FocusControl(null);
            RebuildPipe(pipe);
        }

        // Height is the pipe's own — never in the preset, so it stays editable while linked.
        EditorGUI.BeginChangeCheck();
        float height = EditorGUILayout.FloatField(
            new GUIContent("Height", "How far the pipe's centre line stands above the ground under each node " +
                                     "that doesn't override it — above the flat water surface with Follow " +
                                     "Landscape off. Below 0 sinks it. The pipe's own — not in the preset."),
            pipe.height);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Pipe Height");
            pipe.height = height;
            MarkDirty();
            RebuildAfterEdit(pipe, () => RebuildPipe(pipe));
        }

        if (pipe.pipePreset != null)
        {
            using (new EditorGUI.DisabledScope(true))
                DrawPipeSettingsFields(PipeSettings.Of(pipe));
            EditorGUILayout.LabelField("Set in the preset — Edit changes every pipe using it.",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }

        EditorGUI.BeginChangeCheck();
        var edited = DrawPipeSettingsFields(PipeSettings.Of(pipe));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Pipe");
            edited.ApplyTo(pipe);
            MarkDirty();
            RebuildAfterEdit(pipe, () => RebuildPipe(pipe));
        }
    }

    /// <summary>
    /// A pipe's settings fields — the designer's panel and the Preset Editor's Pipe page. Hands
    /// back an edited copy, so the caller writes it only inside its own change check.
    /// </summary>
    internal static PipeSettings DrawPipeSettingsFields(PipeSettings settings)
    {
        var edited = (settings ?? new PipeSettings()).Clone();
        edited.followLandscape = EditorGUILayout.Toggle(
            new GUIContent("Follow Landscape", "Ticked, Height counts up from the ground under each node, so the " +
                                               "pipe rises and falls with the landscape. Unticked, Height counts up " +
                                               "from the flat water surface everywhere, so the pipe runs level and " +
                                               "can go straight through hills and mountains. Support stems still " +
                                               "stand on the ground (none where the ground is above the pipe); " +
                                               "linked ends stay in their sockets."),
            edited.followLandscape);
        // Use Height Above Water only changes anything while the pipe follows the landscape.
        using (new EditorGUI.DisabledScope(!edited.followLandscape))
        {
            edited.useHeightAboveWater = EditorGUILayout.Toggle(
                new GUIContent("Use Height Above Water", "Nodes over the water (the ground under them below the water " +
                                                         "surface) stand Height Above Water above the flat water surface, " +
                                                         "not Height above the ground. Nodes over land keep Height; " +
                                                         "between the two the pipe slopes. Support stems still stand on " +
                                                         "the ground; linked ends stay in their sockets. Only counts " +
                                                         "while Follow Landscape is ticked."),
                edited.useHeightAboveWater);
        }
        using (new EditorGUI.DisabledScope(!edited.followLandscape || !edited.useHeightAboveWater))
            edited.heightAboveWater = EditorGUILayout.FloatField(
                new GUIContent("Height Above Water", "How far the pipe's centre line stands above the flat water " +
                                                     "surface at each node over the water that doesn't override it."),
                edited.heightAboveWater);
        edited.pipeThickness = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Pipe Thickness", "The pipe's thickness, across the outside. The bends are " +
                                             "rounded to match it."), edited.pipeThickness));
        edited.wallThickness = Mathf.Clamp(EditorGUILayout.FloatField(
            new GUIContent("Wall Thickness", "Thickness of the pipe's wall — the hollow is what is left " +
                                             "inside it."), edited.wallThickness), 0f, edited.pipeThickness * 0.5f);
        edited.supportThickness = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Support Thickness", "Thickness of each support stem. Each ring is as long as this."),
            edited.supportThickness));
        edited.ringOverhang = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Ring Overhang", "How far each ring stands out beyond the pipe."), edited.ringOverhang));
        edited.soulJuicePipe = EditorGUILayout.Toggle(
            new GUIContent("Soul Juice Pipe", "A Soul Juice Pipe: its stone takes the Soul Juice Pipes Designation " +
                                              "in the NomKabar Structure Material Tuner instead of the Pipes one."),
            edited.soulJuicePipe);
        return edited;
    }

    /// <summary>
    /// A preset was just edited in the Preset Editor: every pipe linked to it takes its settings
    /// again, and is put on <paramref name="rebuilds"/>. Call inside an Undo record of the data.
    /// </summary>
    protected void TakePipePresets(ScriptableObject preset, Dictionary<object, Action> rebuilds)
    {
        var pipes = DesignerPipes;
        if (pipes == null || !(preset is PipePreset pp)) return;
        foreach (var pipe in pipes)
        {
            if (pipe == null || pipe.pipePreset != pp) continue;
            var p = pipe;
            pp.Build().ApplyTo(p);
            rebuilds[p] = () => RebuildPipe(p);
        }
    }

    /// <summary>
    /// The Socket drop down for a pipe's end node: None, then every Pipe Connector socket built in
    /// the scene within Hub Reach (Level Select Settings > Pipes) of the node, nearest first. A
    /// socket another pipe's end is in isn't offered. Linked, the node sits at the socket's mouth.
    /// </summary>
    void DrawPipeSocketField(LevelSelectDesignerData.DesignerPipe pipe, int index)
    {
        var node    = pipe.nodes[index];
        var sockets = PipeSocketsInScene();
        float reach = LevelSelectDesignerSettings.PipeHubReach;

        // Sockets other pipe ends are already in.
        var taken = new HashSet<string>();
        foreach (var other in DesignerPipes ?? new List<LevelSelectDesignerData.DesignerPipe>())
        {
            if (other == null || other.nodes.Count < 2) continue;
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : other.nodes.Count - 1;
                if (other == pipe && i == index) continue;
                if (!string.IsNullOrEmpty(other.nodes[i].socketKey)) taken.Add(other.nodes[i].socketKey);
            }
        }

        var near = new List<(string key, string label, float dist)>();
        foreach (var pair in sockets)
        {
            if (taken.Contains(pair.Key)) continue;
            float dist = Vector2.Distance(node.positionXZ, new Vector2(pair.Value.mouth.x, pair.Value.mouth.z));
            if (dist > reach && pair.Key != node.socketKey) continue;
            near.Add((pair.Key, $"{pair.Value.label}  ({dist:F2} m)", dist));
        }
        near.Sort((a, b) => a.dist.CompareTo(b.dist));

        // Linked to one that isn't built just now: it stays offered, so it isn't lost.
        bool missing = !string.IsNullOrEmpty(node.socketKey) && !sockets.ContainsKey(node.socketKey);
        if (missing) near.Insert(0, (node.socketKey, $"{node.socketKey}  (not built)", 0f));

        var labels = new List<GUIContent> { new GUIContent("None") };
        labels.AddRange(near.Select(s => new GUIContent(s.label)));
        int current = string.IsNullOrEmpty(node.socketKey) ? 0 : near.FindIndex(s => s.key == node.socketKey) + 1;

        bool outer = GUI.changed;
        int picked = EditorGUILayout.Popup(
            new GUIContent("Socket", "A lollipop's Pipe Connector socket for this end to sit in — sockets built " +
                                     "within Hub Reach (Level Select Settings > Pipes), nearest first. Linked, the " +
                                     "end sits at the socket's mouth and the pipe runs straight out of it; it follows " +
                                     "the lollipop when that is rebuilt. None frees it to be moved."),
            Mathf.Max(0, current), labels.ToArray());
        GUI.changed = outer;

        if (near.Count == 0 && string.IsNullOrEmpty(node.socketKey))
            EditorGUILayout.LabelField($"No free socket within {reach:F1} m. Lollipops' Pipe Connectors are set in " +
                                       "their preset; Generate builds them.", EditorStyles.wordWrappedMiniLabel);
        else if (missing)
            EditorGUILayout.LabelField("Its lollipop isn't built in the scene — the end stays where it was.",
                                       EditorStyles.wordWrappedMiniLabel);

        string key = picked <= 0 ? null : near[picked - 1].key;
        if (key == (string.IsNullOrEmpty(node.socketKey) ? null : node.socketKey)) return;

        Undo.RecordObject(DesignData, key == null ? "Unlink Pipe From Socket" : "Link Pipe To Socket");
        node.socketKey = key;
        if (key != null && sockets.TryGetValue(key, out var socket))
            node.positionXZ = new Vector2(socket.mouth.x, socket.mouth.z);
        MarkDirty();
        RebuildPipe(pipe);
        Repaint();
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>Builds every pipe under <paramref name="pipesParent"/> — a full GENERATE.</summary>
    protected void GeneratePipes(GameObject pipesParent)
    {
        var pipes = DesignerPipes;
        if (pipes == null) return;
        ForgetPipeGround();

        foreach (var pipe in pipes)
        {
            if (pipe == null || string.IsNullOrEmpty(pipe.pipeId) || pipe.nodes.Count < 2) continue;

            var existing = FindObjectsOfType<PipeMesh>().FirstOrDefault(r => r.pipeId == pipe.pipeId);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(PipeMeshName(pipe));
                Undo.RegisterCreatedObjectUndo(go, "Generate Pipe");
                go.transform.SetParent(pipesParent.transform, false);
                go.AddComponent<PipeMesh>();
            }

            BuildPipe(pipe, go);
        }

        AfterPipesChanged();
    }

    /// <summary>
    /// Rebuilds one pipe in the scene. A pipe not generated yet is built now, once the pipes'
    /// parent is there — so a pipe drawn after the last Generate still shows up as it is drawn.
    /// </summary>
    protected void RebuildPipe(LevelSelectDesignerData.DesignerPipe pipe)
    {
        if (!CanBuildPipesLive) return;
        if (HeldByGenerateLock("RebuildPipe", pipe?.pipeId)) return;
        if (pipe == null || pipe.nodes.Count < 2) return;
        ForgetPipeGround();

        var record = FindObjectsOfType<PipeMesh>().FirstOrDefault(r => r.pipeId == pipe.pipeId);
        if (record != null)
        {
            BuildPipe(pipe, record.gameObject);
        }
        else
        {
            var parent = FindPipesParent();
            if (parent == null) return;
            var go = new GameObject(PipeMeshName(pipe));
            Undo.RegisterCreatedObjectUndo(go, "Generate Pipe");
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<PipeMesh>();
            BuildPipe(pipe, go);
        }

        // A tank's intake reaches this pipe's hub, so it is laid again to meet it.
        AfterPipesChanged();
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Rebuilds one pipe already in the scene, and nothing else — for when a tank linked to one
    /// of its hubs moves, and the hub's ring only needs turning to face it.
    /// </summary>
    protected void BuildPipeIfGenerated(LevelSelectDesignerData.DesignerPipe pipe)
    {
        if (!CanBuildPipesLive || pipe == null || pipe.nodes.Count < 2) return;
        var record = FindObjectsOfType<PipeMesh>().FirstOrDefault(r => r.pipeId == pipe.pipeId);
        if (record != null) BuildPipe(pipe, record.gameObject);
    }

    protected void BuildPipe(LevelSelectDesignerData.DesignerPipe pipe, GameObject go)
    {
        string name = PipeMeshName(pipe);

        // Linked ends onto their sockets as built now, so the map draws them there too.
        SyncPipeSocketEnds(pipe);

        // Built in world x and z, with y measured from the rim top, so the stone shading places
        // its waterline off the same rim the rivers use.
        Undo.RecordObject(go.transform, "Place Pipe");
        go.name                 = name;
        go.transform.position   = new Vector3(0f, PipeRimTopY, 0f);
        go.transform.rotation   = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        var hubs = new List<PipeMesh.Hub>();
        for (int i = 0; i < pipe.nodes.Count; i++)
            if (pipe.nodes[i].hub) hubs.Add(PipeHubLocal(pipe, i));

        var mesh = SaveGeneratedMesh(name, PipeMesh.Build(
            PipeNodePoints(pipe), PipeMeshSupports(pipe),
            pipe.pipeThickness, pipe.wallThickness, pipe.supportThickness, pipe.ringOverhang,
            -WallBaseDepth, StoneShadingForBuild, PipeLinePoints(pipe), hubs, PipeLineThicknesses(pipe),
            pipe.soulJuicePipe, PipeSupportFeet(pipe)), pipe.pipePreset);
        if (mesh == null) return;

        var filter = go.GetComponent<MeshFilter>();
        if (filter == null) filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        EditorUtility.SetDirty(filter);

        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = StoneMaterial;
        EditorUtility.SetDirty(renderer);

        var record = go.GetComponent<PipeMesh>();
        record.pipeId        = pipe.pipeId;
        record.meshAssetName = name;
        EditorUtility.SetDirty(record);

        EnsurePipeColliders(pipe, go);

        MarkTextureScaleOverride(go, name, pipe.textureScaleOverride, pipe.textureScale, pipe.Designation);

        // Its rods are found by the camera already — the toggle only says whether it fades.
        ApplyOcclusion(go, pipe.occlusion, pipe.occlusionStyle, addColliders: false);
    }

    /// <summary>
    /// Each support stem's foot in the pipe's frame — the ground under where it stands on the map.
    /// In <see cref="PipeMeshSupports"/>'s order: the placed supports, then the ticked nodes.
    /// </summary>
    private List<float> PipeSupportFeet(LevelSelectDesignerData.DesignerPipe pipe)
    {
        var feet = pipe.supports.Select(s => PipeStemFootY(SupportFlat(pipe, s))).ToList();
        if (pipe.nodes.Count >= 2)
            foreach (int i in PipeSupportNodes(pipe)) feet.Add(PipeStemFootY(pipe.nodes[i].positionXZ));
        return feet;
    }

    private const string PipeColliderName = "PipeCollider";

    /// <summary>
    /// Gives a pipe something to be hit by: a capsule down each leg and each support stem,
    /// rather than a collider shaped like the mesh. What wants them is the camera and the
    /// glows, which cast rays to find out what is standing in front of what, so a shape
    /// roughly the size of the pipe is all they ask for and a cheap one is worth having.
    ///
    /// Each capsule is a child of its own, because a capsule can only run along one of its
    /// object's axes and a pipe's legs run every which way. They are laid out again from
    /// scratch on every rebuild, since a pipe redrawn has a different number of them.
    /// </summary>
    private void EnsurePipeColliders(LevelSelectDesignerData.DesignerPipe pipe, GameObject go)
    {
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name.StartsWith(PipeColliderName))
                Undo.DestroyObjectImmediate(child.gameObject);
        }

        var rods = PipeMesh.CollisionRods(
            PipeNodePoints(pipe), PipeMeshSupports(pipe),
            pipe.pipeThickness, pipe.supportThickness, -WallBaseDepth,
            pipe.HasThicknessOverride ? PipeNodeThicknesses(pipe) : null, PipeSupportFeet(pipe));

        for (int i = 0; i < rods.Count; i++)
        {
            var     rod    = rods[i];
            Vector3 along  = rod.to - rod.from;
            float   length = along.magnitude;
            if (length < 1e-4f) continue;

            var child = new GameObject($"{PipeColliderName}_{i}");
            Undo.RegisterCreatedObjectUndo(child, "Generate Pipe");
            child.transform.SetParent(go.transform, false);
            child.layer = go.layer;

            // The pipe sits unrotated at the rim top, so a rod's points are already the
            // child's local ones. The capsule runs up its own y, turned onto the rod.
            child.transform.localPosition = (rod.from + rod.to) * 0.5f;
            child.transform.localRotation = Quaternion.FromToRotation(Vector3.up, along / length);
            child.transform.localScale    = Vector3.one;

            var col       = child.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius    = rod.radius;

            // Height counts the two rounded ends in, so the straight part is the rod itself
            // and the ends round off past it the way the pipe does at a bend.
            col.height    = length + rod.radius * 2f;
            EditorUtility.SetDirty(col);
        }
    }

    // Named off the pipe's id, which survives every regenerate — so the mesh asset is reused.
    protected static string PipeMeshName(LevelSelectDesignerData.DesignerPipe pipe)
        => $"Pipe_{SanitiseAssetName(pipe.pipeId)}";
}

#endif
