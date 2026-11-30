"""Reduce Band - thin a band of quads with a clean all-quad transition.

Edit Mode: select the faces of a band that runs along the mesh border
(e.g. everything outside a loop), then Edge > Reduce Band.
The side touching the rest of the mesh keeps every vertex; the band's
first row (or two rows for 2:1) carries the transition; the rows out to
the border keep the reduced count.

Reduce Centre: select one clean rectangle of quads anywhere in the mesh,
then Edge > Reduce Centre. The rectangle's whole outline keeps every
vertex; the rows/columns step down inside it to a coarse middle (a hill).
Direction Both thins both ways (corners stay plain); One Way thins one way
only (the longer side's lines by default, Flip for the other).

Reduce Rings: select one solid patch of faces (one outline, no holes),
then Edge > Reduce Rings. The outline keeps every vertex; the inside is
rebuilt as rings that follow the outline inward, each with fewer points
(3-into-1 steps spread round each ring, staggered between rings), sitting
on the old surface, with a small quad grid in the centre.
"""

bl_info = {
    "name": "Reduce Band",
    "author": "Tom Harding",
    "version": (1, 2, 0),
    "blender": (4, 2, 0),
    "location": "View3D > Edit Mode > Edge > Reduce Band / Reduce Centre / Reduce Rings",
    "description": "Thin a border band, or a rectangle in the middle of a mesh, "
                   "3:1 or 2:1 with a clean quad transition",
    "category": "Mesh",
}

import math
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc


class BandError(Exception):
    pass


# ---------------------------------------------------------------- grid parse

def _other_corner(face, v, not_v):
    """Vertex next to v in face that isn't not_v."""
    for loop in face.loops:
        if loop.vert == v:
            a, b = loop.link_loop_next.vert, loop.link_loop_prev.vert
            return b if a == not_v else a
    raise BandError("Face/vertex mismatch while walking the band")


def _border_chain(sel):
    """Ordered mesh-border vertices of the selection. Returns (verts, edges, closed)."""
    edges = {e for f in sel for e in f.edges if len(e.link_faces) == 1}
    if not edges:
        raise BandError("The selection doesn't touch the mesh border")
    vmap = {}
    for e in edges:
        for v in e.verts:
            vmap.setdefault(v, []).append(e)
    if any(len(es) > 2 for es in vmap.values()):
        raise BandError("The selection's border edges branch - select one simple band")
    ends = [v for v, es in vmap.items() if len(es) == 1]
    if len(ends) not in (0, 2):
        raise BandError("The selection touches the border in more than one place")
    closed = not ends
    start = ends[0] if ends else next(iter(vmap))

    verts, chain, used, v = [start], [], set(), start
    while True:
        nxt = [e for e in vmap[v] if e not in used]
        if not nxt:
            break
        e = nxt[0]
        used.add(e)
        chain.append(e)
        v = e.other_vert(v)
        if closed and v == start:
            break
        verts.append(v)
    if len(chain) != len(edges):
        raise BandError("The selection touches the border in more than one place")
    return verts, chain, closed


def parse_band(sel):
    """Return V[r][k] (r=0 inner line ... r=R border), C columns, closed, face winding."""
    chain_verts, chain_edges, closed = _border_chain(sel)
    C = len(chain_edges)
    ncols = C if closed else C + 1
    G = []          # G[d][k], d=0 is the border line
    depth = None
    for i, e in enumerate(chain_edges):
        va, vb = chain_verts[i], chain_verts[(i + 1) % ncols]
        f = e.link_faces[0]
        d = 0
        while True:
            if len(f.verts) != 4:
                raise BandError("The band must be all quads")
            if d == len(G):
                G.append([None] * ncols)
            for k, v in ((i, va), ((i + 1) % ncols, vb)):
                if G[d][k] is None:
                    G[d][k] = v
                elif G[d][k] != v:
                    raise BandError("The band's rows don't line up into a clean grid")
            na, nb = _other_corner(f, va, vb), _other_corner(f, vb, va)
            d += 1
            if d == len(G):
                G.append([None] * ncols)
            nxt_edge = None
            for e2 in f.edges:
                if set(e2.verts) == {na, nb}:
                    nxt_edge = e2
            va, vb = na, nb
            nf = [g for g in nxt_edge.link_faces if g != f] if nxt_edge else []
            if len(nf) == 1 and nf[0] in sel and d < len(sel) + 1:
                f = nf[0]
                continue
            break
        # record the inner end of this column
        for k, v in ((i, va), ((i + 1) % ncols, vb)):
            if G[d][k] is None:
                G[d][k] = v
            elif G[d][k] != v:
                raise BandError("The band's rows don't line up into a clean grid")
        if depth is None:
            depth = d
        elif depth != d:
            raise BandError("The band isn't the same number of rows deep all along "
                            "(%d vs %d) - select an even band" % (depth, d))
    R = depth
    if R * C != len(sel):
        raise BandError("The selection has faces outside one clean band "
                        "(%d faces, band is %d x %d)" % (len(sel), C, R))
    V = [G[R - r] for r in range(R + 1)]   # r=0 inner line, r=R border

    # winding: does the original face run V[r][k] -> V[r][k+1]?
    f0 = chain_edges[0].link_faces[0]
    a, b = V[R - 1][0], V[R - 1][1 % ncols]
    same = any(l.vert == a and l.link_loop_next.vert == b for l in f0.loops)
    return V, C, R, closed, same


# ---------------------------------------------------------------- rebuild

def reduce_band(bm, ratio):
    sel = {f for f in bm.faces if f.select}
    if not sel:
        raise BandError("Select the band's faces first")
    V, C, R, closed, same = parse_band(sel)
    span = 3 if ratio == '3' else 4
    rows_used = 1 if ratio == '3' else 2
    if R < rows_used:
        raise BandError("2:1 needs the band to be at least two rows deep")
    units = C // span
    if units == 0:
        raise BandError("The band is too short for %s:1 (needs %d columns, has %d)"
                        % (ratio, span, C))
    ncols = C if closed else C + 1

    def at(r, k):
        return V[r][k % ncols]

    # remember look of the band before it goes
    sample = next(iter(sel))
    mat, smooth = sample.material_index, sample.smooth
    uv_layers = list(bm.loops.layers.uv.values())
    uv = [{} for _ in uv_layers]
    for f in sel:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                uv[i].setdefault(l.vert, l[lay].uv.copy())

    # faces of the reduced columns go; leftover columns stay as they were
    doomed = []
    for u in range(units):
        k0 = u * span
        for k in range(k0, k0 + span):
            for r in range(R):
                a, b, c, d = at(r, k), at(r, k + 1), at(r + 1, k + 1), at(r + 1, k)
                for f in a.link_faces:
                    if f in sel and set(f.verts) == {a, b, c, d}:
                        doomed.append(f)
    band_edges = {e for f in doomed for e in f.edges}
    band_verts = {v for f in doomed for v in f.verts}
    bmesh.ops.delete(bm, geom=doomed, context='FACES_ONLY')

    new_faces, ngons = [], 0

    def face(*vs):
        vs = list(vs) if same else list(reversed(vs))
        f = bm.faces.new(vs)
        f.material_index, f.smooth = mat, smooth
        new_faces.append(f)
        return f

    def mid(v1, v2):
        v = bm.verts.new((v1.co + v2.co) * 0.5)
        for i in range(len(uv_layers)):
            if v1 in uv[i] and v2 in uv[i]:
                uv[i][v] = (uv[i][v1] + uv[i][v2]) * 0.5
        return v

    reduced = range(units)
    for u in reduced:
        k = u * span
        t = [at(0, k + i) for i in range(span + 1)]
        if ratio == '3':
            b0, b1 = at(1, k), at(1, k + 3)
            p, q = mid(t[1], at(1, k + 1)), mid(t[2], at(1, k + 2))
            face(t[0], t[1], p, b0)
            face(t[1], t[2], q, p)
            face(t[2], t[3], b1, q)
            face(p, q, b1, b0)
            outer = [(k, k + 3)]
        else:
            a, m, c = at(1, k + 1), at(1, k + 2), at(1, k + 3)
            B0, B2, B4 = at(2, k), at(2, k + 2), at(2, k + 4)
            L0, L4 = at(1, k), at(1, k + 4)
            # a midline vertex at the unit's side stays if a face outside the
            # reduced groups (rest of mesh, or leftover columns) still uses it
            pin_l, pin_r = bool(L0.link_faces), bool(L4.link_faces)
            face(t[1], t[2], m, a)
            face(t[2], t[3], c, m)
            if pin_l and pin_r:
                face(t[0], t[1], a, L0)
                face(t[3], t[4], L4, c)
                face(L0, a, B2, B0)
                face(a, m, c, B2)
                face(c, L4, B4, B2)
            else:
                if pin_l:
                    face(t[0], t[1], a, L0)
                    face(a, m, B2, B0, L0)
                    ngons += 1
                else:
                    face(t[0], t[1], a, B0)
                    face(a, m, B2, B0)
                if pin_r:
                    face(t[3], t[4], L4, c)
                    face(m, c, L4, B4, B2)
                    ngons += 1
                else:
                    face(t[3], t[4], B4, c)
                    face(m, c, B4, B2)
            outer = [(k, k + 2), (k + 2, k + 4)]
        for r in range(rows_used, R):
            for k0, k1 in outer:
                face(at(r, k0), at(r, k1), at(r + 1, k1), at(r + 1, k0))

    # clear what's left loose
    loose_e = [e for e in band_edges if e.is_valid and not e.link_faces]
    if loose_e:
        bmesh.ops.delete(bm, geom=loose_e, context='EDGES')
    loose_v = [v for v in band_verts if v.is_valid and not v.link_edges]
    if loose_v:
        bmesh.ops.delete(bm, geom=loose_v, context='VERTS')

    # carry UVs across
    for f in new_faces:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                if l.vert in uv[i]:
                    l[lay].uv = uv[i][l.vert]

    for f in bm.faces:
        f.select = False
    for e in bm.edges:
        e.select = False
    for v in bm.verts:
        v.select = False
    for f in new_faces:
        f.select = True
    bm.select_flush_mode()
    return units, C - units * span, R, ngons


# ---------------------------------------------------------------- centre: grid parse

def parse_rect(sel):
    """Selection as a W x H grid: V[j][i], j=0..H, i=0..W. Returns V, W, H, outline, s0."""
    def nsel(x):
        return sum(1 for f in x.link_faces if f in sel)

    bnd = {e for f in sel for e in f.edges if nsel(e) == 1}
    if not bnd:
        raise BandError("The selection has no outline - select a rectangle of faces")
    bverts = {v for e in bnd for v in e.verts}
    corners = set()
    for v in bverts:
        if sum(1 for e in v.link_edges if e in bnd) != 2:
            raise BandError("The selection's outline touches itself - select one rectangle")
        n = nsel(v)
        if n == 1:
            corners.add(v)
        elif n != 2:
            raise BandError("The selection isn't a rectangle (its outline has an inward corner)")
    if len(corners) != 4:
        raise BandError("The selection isn't a rectangle (outline has %d corners, needs 4)"
                        % len(corners))

    def walk(start, e):
        out, v = [start], start
        while True:
            v = e.other_vert(v)
            out.append(v)
            if v in corners:
                return out
            e = next(e2 for e2 in v.link_edges if e2 in bnd and e2 != e)

    c0 = next(iter(corners))
    ex, ey = [e for e in c0.link_edges if e in bnd]
    row0, col0 = walk(c0, ex), walk(c0, ey)
    W, H = len(row0) - 1, len(col0) - 1

    V = [row0] + [[None] * (W + 1) for _ in range(H)]
    prev = [None] * W
    used = set()
    for j in range(H):
        cur = []
        for i in range(W):
            a, b = V[j][i], V[j][i + 1]
            e = next((e2 for e2 in a.link_edges if e2.other_vert(a) == b), None)
            fs = [f for f in (e.link_faces if e else ()) if f in sel and f != prev[i]]
            if len(fs) != 1 or fs[0] in used:
                raise BandError("The selection's rows don't line up into a clean grid")
            f = fs[0]
            if len(f.verts) != 4:
                raise BandError("The selection must be all quads")
            used.add(f)
            cur.append(f)
            for k, v, o in ((i, a, b), (i + 1, b, a)):
                n = _other_corner(f, v, o)
                if V[j + 1][k] is None:
                    V[j + 1][k] = n
                elif V[j + 1][k] != n:
                    raise BandError("The selection's rows don't line up into a clean grid")
        prev = cur
        if V[j + 1][0] != col0[j + 1]:
            raise BandError("The selection's rows don't line up into a clean grid")
    if len(used) != len(sel):
        raise BandError("The selection has faces outside one clean rectangle "
                        "(%d faces, rectangle is %d x %d)" % (len(sel), W, H))

    outline = set(bverts)
    f00 = next(f for f in V[0][0].link_faces if f in sel)
    s0 = 1 if any(l.vert == V[0][0] and l.link_loop_next.vert == V[0][1]
                  for l in f00.loops) else -1
    return V, W, H, outline, s0


# ---------------------------------------------------------------- centre: rebuild

def reduce_centre(bm, ratio, direction, flip):
    sel = {f for f in bm.faces if f.select}
    if not sel:
        raise BandError("Select a rectangle of faces first")
    V, W, H, outline, s0 = parse_rect(sel)
    S = 3 if ratio == '3' else 4         # outer edges per group
    D = 1 if ratio == '3' else 2         # rows the step-down takes

    if direction == 'BOTH':
        thin_x = thin_y = True
    else:
        thin_x = (W >= H) != flip       # default: thin the longer side's lines
        thin_y = not thin_x

    # strips that thin x run along the top/bottom, so they need H rows of room
    if thin_x and H < 2 * D:
        raise BandError("%s:1 needs the rectangle at least %d rows deep that way (it's %d)"
                        % (ratio, 2 * D, H))
    if thin_y and W < 2 * D:
        raise BandError("%s:1 needs the rectangle at least %d rows deep that way (it's %d)"
                        % (ratio, 2 * D, W))

    def layout(r0, r1, thin):
        """Segments ('unit'|'cell', start) over [r0, r1] and the lines kept there."""
        if not thin:
            return [('cell', a) for a in range(r0, r1)], list(range(r0, r1 + 1))
        segs, cuts, a = [], [r0], r0
        while a + S <= r1:
            segs.append(('unit', a))
            cuts += [a + 3] if S == 3 else [a + 2, a + 4]
            a += S
        while a < r1:
            segs.append(('cell', a))
            cuts.append(a + 1)
            a += 1
        return segs, cuts

    xr = (D, W - D) if thin_y else (0, W)
    yr = (D, H - D) if thin_x else (0, H)
    segx, CX = layout(xr[0], xr[1], thin_x)
    segy, CY = layout(yr[0], yr[1], thin_y)
    units = (sum(1 for s in segx if s[0] == 'unit') if thin_x else 0,
             sum(1 for s in segy if s[0] == 'unit') if thin_y else 0)
    if not any(units):
        raise BandError("The rectangle is too small to thin at %s:1 (%d x %d faces)"
                        % (ratio, W, H))

    # remember the look before it goes
    sample = next(iter(sel))
    mat, smooth = sample.material_index, sample.smooth
    uv_layers = list(bm.loops.layers.uv.values())
    uv = [{} for _ in uv_layers]
    for f in sel:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                uv[i].setdefault(l.vert, l[lay].uv.copy())
    gc = {}                              # vertex -> (i, j) in the grid, for winding
    for j in range(H + 1):
        for i in range(W + 1):
            gc[V[j][i]] = (float(i), float(j))
    old_edges = {e for f in sel for e in f.edges}
    old_verts = {v for f in sel for v in f.verts}
    bmesh.ops.delete(bm, geom=list(sel), context='FACES_ONLY')

    new_faces = []
    ngons = 0
    mids = {}

    def face(*vs):
        nonlocal ngons
        pts = [gc[v] for v in vs]
        area = sum(pts[k][0] * pts[k - 1][1] - pts[k - 1][0] * pts[k][1]
                   for k in range(len(pts)))
        # shoelace above runs backwards, so negate
        vs = list(vs) if (-area > 0) == (s0 > 0) else list(reversed(vs))
        f = bm.faces.new(vs)
        f.material_index, f.smooth = mat, smooth
        new_faces.append(f)
        if len(vs) > 4:
            ngons += 1

    def mid(v1, v2):
        key = (v1, v2) if id(v1) < id(v2) else (v2, v1)
        if key in mids:
            return mids[key]
        v = bm.verts.new((v1.co + v2.co) * 0.5)
        gc[v] = ((gc[v1][0] + gc[v2][0]) * 0.5, (gc[v1][1] + gc[v2][1]) * 0.5)
        for i in range(len(uv_layers)):
            if v1 in uv[i] and v2 in uv[i]:
                uv[i][v] = (uv[i][v1] + uv[i][v2]) * 0.5
        mids[key] = v
        return v

    def strip(get, segs):
        """One side's step-down. get(a, d): a along the side, d=0 on the outline."""
        for kind, a in segs:
            if kind == 'cell':
                if D == 1:
                    face(get(a, 0), get(a + 1, 0), get(a + 1, 1), get(a, 1))
                    continue
                l, r = get(a, 1), get(a + 1, 1)
                pl, pr = l in outline, r in outline
                t0, t1, b0, b1 = get(a, 0), get(a + 1, 0), get(a, 2), get(a + 1, 2)
                if pl and pr:
                    face(t0, t1, r, l)
                    face(l, r, b1, b0)
                elif pl:
                    face(t0, t1, b1, b0, l)
                elif pr:
                    face(t0, t1, r, b1, b0)
                else:
                    face(t0, t1, b1, b0)
                continue
            t = [get(a + i, 0) for i in range(S + 1)]
            if S == 3:
                b0, b1 = get(a, 1), get(a + 3, 1)
                p, q = mid(t[1], get(a + 1, 1)), mid(t[2], get(a + 2, 1))
                face(t[0], t[1], p, b0)
                face(t[1], t[2], q, p)
                face(t[2], t[3], b1, q)
                face(p, q, b1, b0)
                continue
            am, m, c = get(a + 1, 1), get(a + 2, 1), get(a + 3, 1)
            B0, B2, B4 = get(a, 2), get(a + 2, 2), get(a + 4, 2)
            L0, L4 = get(a, 1), get(a + 4, 1)
            pin_l, pin_r = L0 in outline, L4 in outline
            face(t[1], t[2], m, am)
            face(t[2], t[3], c, m)
            if pin_l:
                face(t[0], t[1], am, L0)
                face(am, m, B2, B0, L0)
            else:
                face(t[0], t[1], am, B0)
                face(am, m, B2, B0)
            if pin_r:
                face(t[3], t[4], L4, c)
                face(m, c, L4, B4, B2)
            else:
                face(t[3], t[4], B4, c)
                face(m, c, B4, B2)

    if thin_x:
        strip(lambda a, d: V[d][a], segx)
        strip(lambda a, d: V[H - d][a], segx)
    if thin_y:
        strip(lambda a, d: V[a][d], segy)
        strip(lambda a, d: V[a][W - d], segy)
    if thin_x and thin_y:
        for ci, cj, di, dj in ((0, 0, 1, 1), (W, 0, -1, 1), (0, H, 1, -1), (W, H, -1, -1)):
            def c(u, v):
                return V[cj + dj * v][ci + di * u]
            if D == 1:
                face(c(0, 0), c(1, 0), c(1, 1), c(0, 1))
            else:
                face(c(0, 0), c(1, 0), c(1, 1), c(0, 1))
                face(c(1, 0), c(2, 0), c(2, 2), c(1, 1))
                face(c(0, 1), c(1, 1), c(2, 2), c(0, 2))
    for y0, y1 in zip(CY, CY[1:]):
        for x0, x1 in zip(CX, CX[1:]):
            face(V[y0][x0], V[y0][x1], V[y1][x1], V[y1][x0])

    # clear what's left loose
    loose_e = [e for e in old_edges if e.is_valid and not e.link_faces]
    if loose_e:
        bmesh.ops.delete(bm, geom=loose_e, context='EDGES')
    loose_v = [v for v in old_verts if v.is_valid and not v.link_edges]
    if loose_v:
        bmesh.ops.delete(bm, geom=loose_v, context='VERTS')

    for f in new_faces:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                if l.vert in uv[i]:
                    l[lay].uv = uv[i][l.vert]

    for f in bm.faces:
        f.select = False
    for e in bm.edges:
        e.select = False
    for v in bm.verts:
        v.select = False
    for f in new_faces:
        f.select = True
    bm.select_flush_mode()

    left = (sum(1 for s in segx if s[0] == 'cell') if thin_x else 0,
            sum(1 for s in segy if s[0] == 'cell') if thin_y else 0)
    return W * H, len(new_faces), units, left, ngons, thin_x, thin_y


# ---------------------------------------------------------------- rings

def _patch_outline(sel):
    """Ordered outline of a solid patch, running the same way as the faces' winding."""
    def nsel(e):
        return sum(1 for f in e.link_faces if f in sel)

    bnd = {e for f in sel for e in f.edges if nsel(e) == 1}
    if not bnd:
        raise BandError("The selection has no outline - select one solid patch of faces")
    vmap = {}
    for e in bnd:
        for v in e.verts:
            vmap.setdefault(v, []).append(e)
    if any(len(es) != 2 for es in vmap.values()):
        raise BandError("The selection's outline touches itself - select one solid patch")
    start = next(iter(vmap))
    loop, v, e = [start], start, vmap[start][0]
    while True:
        v = e.other_vert(v)
        if v == start:
            break
        loop.append(v)
        e = vmap[v][1] if vmap[v][0] == e else vmap[v][0]
    if len(loop) != len(bnd):
        raise BandError("The selection has more than one outline (a hole, or two patches) "
                        "- select one solid patch")
    sv = {v for f in sel for v in f.verts}
    se = {e for f in sel for e in f.edges}
    if len(sv) - len(se) + len(sel) != 1:
        raise BandError("The selection isn't one solid patch (it has a hole or wraps round)")
    f = next(f for f in loop[0].link_faces if f in sel and loop[1] in f.verts)
    if not any(l.vert == loop[0] and l.link_loop_next.vert == loop[1] for l in f.loops):
        loop = [loop[0]] + loop[:0:-1]
    return loop


def reduce_rings(bm, rings, centre):
    sel = {f for f in bm.faces if f.select}
    if not sel:
        raise BandError("Select a patch of faces first")
    loop = _patch_outline(sel)
    N = len(loop)
    if N % 2:
        raise BandError("The outline has %d points - an odd outline can't be filled "
                        "with quads; add or remove one point on it" % N)
    if centre % 2 or centre < 4:
        raise BandError("Centre must be an even number, 4 or more")
    if centre > N:
        raise BandError("Centre (%d) is more than the outline has (%d)" % (centre, N))
    # each ring keeps the same share of the ring outside it
    counts = [N] + [2 * int(N * (centre / N) ** (k / rings) / 2 + 0.5)
                    for k in range(1, rings)] + [centre]
    for k in range(1, rings + 1):
        counts[k] = max(centre, min(counts[k], counts[k - 1]))
    for k in range(1, rings + 1):
        u = (counts[k - 1] - counts[k]) // 2
        if 3 * u > counts[k - 1]:
            raise BandError("Not enough rings to step %d points down to %d - add rings "
                            "or raise Centre" % (N, centre))
    ga = centre // 4
    gb = centre // 2 - ga

    # ------------------------------------------------ old surface, kept to sit on
    sv = list({v for f in sel for v in f.verts})
    vidx = {v: i for i, v in enumerate(sv)}
    coords = [v.co.copy() for v in sv]
    uv_layers = list(bm.loops.layers.uv.values())
    tris, tri_uv = [], []
    for f in sel:
        ls = list(f.loops)
        for i in range(1, len(ls) - 1):
            tri = (ls[0], ls[i], ls[i + 1])
            tris.append(tuple(vidx[l.vert] for l in tri))
            tri_uv.append([[l[lay].uv.copy() for l in tri] for lay in uv_layers])
    bvh = BVHTree.FromPolygons(coords, tris, all_triangles=True)
    bm.normal_update()
    nrm = Vector((0.0, 0.0, 0.0))
    for f in sel:
        nrm += f.normal * f.calc_area()
    nrm = nrm.normalized() if nrm.length > 1e-12 else Vector((0.0, 0.0, 1.0))
    outline_co = [v.co.copy() for v in loop]
    C = sum(outline_co, Vector((0.0, 0.0, 0.0))) / N

    uv = [{} for _ in uv_layers]
    for f in sel:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                uv[i].setdefault(l.vert, l[lay].uv.copy())
    sample = next(iter(sel))
    mat, smooth = sample.material_index, sample.smooth
    old_edges = {e for f in sel for e in f.edges}
    old_verts = set(sv)
    bmesh.ops.delete(bm, geom=list(sel), context='FACES_ONLY')

    def project(p):
        best = None
        for d in (nrm, -nrm):
            loc, _n, idx, dist = bvh.ray_cast(p, d)
            if loc is not None and (best is None or dist < best[2]):
                best = (loc, idx, dist)
        if best is None:
            loc, _n, idx, _d = bvh.find_nearest(p)
            best = (loc, idx, 0.0)
        return best[0], best[1]

    def new_vert(p):
        loc, ti = project(p)
        v = bm.verts.new(loc)
        if ti is not None:
            w = poly_3d_calc([coords[i] for i in tris[ti]], loc)
            for i in range(len(uv_layers)):
                c = tri_uv[ti][i]
                uv[i][v] = c[0] * w[0] + c[1] * w[1] + c[2] * w[2]
        return v

    # a smooth copy of the outline (its broad shape only); rings lean on it
    # more the further in they sit, so a ragged outline gives round rings
    H = min(3, (N - 1) // 2)
    coef = []
    for h in range(H + 1):
        cs = sum((outline_co[i] * math.cos(2 * math.pi * h * i / N) for i in range(N)),
                 Vector((0.0, 0.0, 0.0)))
        sn = sum((outline_co[i] * math.sin(2 * math.pi * h * i / N) for i in range(N)),
                 Vector((0.0, 0.0, 0.0)))
        coef.append((cs * (1.0 if h == 0 else 2.0) / N, sn * 2.0 / N))
    smooth_co = [sum((coef[h][0] * math.cos(2 * math.pi * h * i / N) +
                      coef[h][1] * math.sin(2 * math.pi * h * i / N) for h in range(H + 1)),
                     Vector((0.0, 0.0, 0.0))) for i in range(N)]

    def outline_at(s, w):
        s %= N
        i = int(s)
        j = (i + 1) % N
        a = outline_co[i].lerp(outline_co[j], s - i)
        b = smooth_co[i].lerp(smooth_co[j], s - i)
        return a.lerp(b, w)

    def near(a, b):
        """b shifted by whole turns to sit closest to a."""
        return b + N * round((a - b) / N)

    # ring k sits at t[k] of the way from the outline to the middle; the
    # centre grid takes about half its cell count of further spacing
    g = max(0.5, (ga + gb) / 4.0)
    t = [k / (rings + g) for k in range(rings + 1)]

    def wt(x):
        return min(1.0, x / t[rings]) ** 0.5

    new_faces = []

    def face(*vs):
        f = bm.faces.new(vs)
        f.material_index, f.smooth = mat, smooth
        new_faces.append(f)

    Ov, Op = list(loop), [float(i) for i in range(N)]
    prev_units = []
    for k in range(1, rings + 1):
        M = len(Ov)
        u = (counts[k - 1] - counts[k]) // 2
        starts = []
        if u:
            sp = M / u
            best = None
            for c in range(12):            # stagger against the ring outside
                off = sp * c / 12.0
                st = sorted({int(off + i * sp) % M for i in range(u)})
                mids = [Op[(s + 1) % M] for s in st]
                score = min((abs(near(a, b) - a) for a in mids for b in prev_units),
                            default=0.0)
                if best is None or score > best[0]:
                    best = (score, st)
            starts = best[1]
        S = set(starts)
        first = starts[0] if starts else 0
        src, segs, pos = [], [], 0
        while pos < M:
            kk = (first + pos) % M
            src.append(kk)
            if kk in S:
                segs.append(('unit', kk, len(src) - 1))
                pos += 3
            else:
                segs.append(('plain', kk, len(src) - 1))
                pos += 1
        if pos != M:
            raise BandError("Internal: ring %d steps overlap (%d of %d)" % (k, pos, M))
        # inner params: unwrap, then even them out a little so the rings flow
        ip = [Op[src[0]]]
        for s in src[1:]:
            q = Op[s]
            while q <= ip[-1]:
                q += N
            ip.append(q)
        Mi = len(ip)
        for _ in range(8):
            ip = [0.5 * ip[j] + 0.25 * ((ip[j - 1] if j else ip[-1] - N) +
                                        (ip[j + 1] if j + 1 < Mi else ip[0] + N))
                  for j in range(Mi)]
        Iv = [new_vert(outline_at(p, wt(t[k])).lerp(C, t[k])) for p in ip]
        tm = (t[k - 1] + t[k]) * 0.5
        unit_mids = []
        for kind, kk, j in segs:
            j1 = (j + 1) % Mi
            if kind == 'plain':
                face(Ov[kk], Ov[(kk + 1) % M], Iv[j1], Iv[j])
                continue
            o = [Ov[(kk + i) % M] for i in range(4)]
            a, b = ip[j], near(ip[j], ip[j1] if j1 else ip[0] + N)
            pp = 0.5 * (near(a, Op[(kk + 1) % M]) + a + (b - a) / 3.0)
            pq = 0.5 * (near(a, Op[(kk + 2) % M]) + a + 2.0 * (b - a) / 3.0)
            p = new_vert(outline_at(pp, wt(tm)).lerp(C, tm))
            q = new_vert(outline_at(pq, wt(tm)).lerp(C, tm))
            face(o[0], o[1], p, Iv[j])
            face(o[1], o[2], q, p)
            face(o[2], o[3], Iv[j1], q)
            face(p, q, Iv[j1], Iv[j])
            unit_mids.append(Op[(kk + 1) % M])
        prev_units = unit_mids
        Ov, Op = Iv, [p % N for p in ip]

    # ------------------------------------------------ centre: ga x gb quad grid
    M = len(Ov)
    best = None
    for s0 in range(M):
        cs = [Ov[(s0 + i) % M].co for i in (0, ga, ga + gb, 2 * ga + gb)]
        area = ((cs[2] - cs[0]).cross(cs[3] - cs[1])).length
        if best is None or area > best[0]:
            best = (area, s0)
    v = [Ov[(best[1] + i) % M] for i in range(M)]

    def Bs(i): return v[i].co
    def Rs(j): return v[ga + j].co
    def Ts(i): return v[2 * ga + gb - i].co
    def Ls(j): return v[(2 * ga + 2 * gb - j) % M].co

    G = {}
    for i in range(ga + 1):
        G[(i, 0)] = v[i]
        G[(i, gb)] = v[2 * ga + gb - i]
    for j in range(gb + 1):
        G[(0, j)] = v[(2 * ga + 2 * gb - j) % M]
        G[(ga, j)] = v[ga + j]
    c00, c10, c11, c01 = v[0].co, v[ga].co, v[ga + gb].co, v[2 * ga + gb].co
    for i in range(1, ga):
        for j in range(1, gb):
            s, r = i / ga, j / gb
            p = ((1 - r) * Bs(i) + r * Ts(i) + (1 - s) * Ls(j) + s * Rs(j)
                 - ((1 - s) * (1 - r) * c00 + s * (1 - r) * c10
                    + (1 - s) * r * c01 + s * r * c11))
            G[(i, j)] = new_vert(p)
    for i in range(ga):
        for j in range(gb):
            face(G[(i, j)], G[(i + 1, j)], G[(i + 1, j + 1)], G[(i, j + 1)])

    # clear what's left loose
    loose_e = [e for e in old_edges if e.is_valid and not e.link_faces]
    if loose_e:
        bmesh.ops.delete(bm, geom=loose_e, context='EDGES')
    loose_v = [v for v in old_verts if v.is_valid and not v.link_edges]
    if loose_v:
        bmesh.ops.delete(bm, geom=loose_v, context='VERTS')

    for f in new_faces:
        for l in f.loops:
            for i, lay in enumerate(uv_layers):
                if l.vert in uv[i]:
                    l[lay].uv = uv[i][l.vert]

    for f in bm.faces:
        f.select = False
    for e in bm.edges:
        e.select = False
    for vv in bm.verts:
        vv.select = False
    for f in new_faces:
        f.select = True
    bm.select_flush_mode()
    bm.normal_update()
    return len(sel), len(new_faces), counts, (ga, gb)


# ---------------------------------------------------------------- operator

class MESH_OT_reduce_band(bpy.types.Operator):
    bl_idname = "mesh.reduce_band"
    bl_label = "Reduce Band"
    bl_description = ("Thin the selected border band of quads, keeping every vertex on its "
                      "inner side and building a clean quad transition")
    bl_options = {'REGISTER', 'UNDO'}

    ratio: bpy.props.EnumProperty(
        name="Ratio",
        items=[('3', "3:1", "Every 3 edges become 1 - transition in one row"),
               ('2', "2:1", "Every 2 edges become 1 - transition over two rows")],
        default='3',
    )

    @classmethod
    def poll(cls, context):
        ob = context.edit_object
        return ob is not None and ob.type == 'MESH'

    def execute(self, context):
        ob = context.edit_object
        bm = bmesh.from_edit_mesh(ob.data)
        try:
            units, left, rows, ngons = reduce_band(bm, self.ratio)
        except BandError as ex:
            self.report({'ERROR'}, str(ex))
            return {'CANCELLED'}
        bmesh.update_edit_mesh(ob.data)
        msg = "Reduced %d group%s over %d row%s" % (units, "" if units == 1 else "s",
                                                rows, "" if rows == 1 else "s")
        if left:
            msg += "; %d column%s at the end left as they were" % (left, "" if left == 1 else "s")
        if ngons:
            msg += "; %d five-sided face%s where the band meets kept geometry" % (
                ngons, "" if ngons == 1 else "s")
        self.report({'INFO'}, msg)
        return {'FINISHED'}


class MESH_OT_reduce_centre(bpy.types.Operator):
    bl_idname = "mesh.reduce_centre"
    bl_label = "Reduce Centre"
    bl_description = ("Thin the selected rectangle of quads towards its middle, keeping every "
                      "vertex on its outline and building a clean quad transition")
    bl_options = {'REGISTER', 'UNDO'}

    direction: bpy.props.EnumProperty(
        name="Direction",
        items=[('BOTH', "Both", "Step down from all four sides into a coarse middle"),
               ('ONE', "One Way", "Step down from two opposite sides only")],
        default='BOTH',
    )
    flip: bpy.props.BoolProperty(
        name="Flip",
        description="One Way: thin the other set of lines",
        default=False,
    )
    ratio: bpy.props.EnumProperty(
        name="Ratio",
        items=[('3', "3:1", "Every 3 edges become 1 - transition in one row"),
               ('2', "2:1", "Every 2 edges become 1 - transition over two rows")],
        default='3',
    )

    @classmethod
    def poll(cls, context):
        ob = context.edit_object
        return ob is not None and ob.type == 'MESH'

    def draw(self, context):
        lay = self.layout
        lay.prop(self, "direction")
        row = lay.row()
        row.active = self.direction == 'ONE'
        row.prop(self, "flip")
        lay.prop(self, "ratio")

    def execute(self, context):
        ob = context.edit_object
        bm = bmesh.from_edit_mesh(ob.data)
        try:
            before, after, units, left, ngons, tx, ty = reduce_centre(
                bm, self.ratio, self.direction, self.flip)
        except BandError as ex:
            self.report({'ERROR'}, str(ex))
            return {'CANCELLED'}
        bmesh.update_edit_mesh(ob.data)
        msg = "%d faces -> %d" % (before, after)
        if left[0] or left[1]:
            msg += "; %d column%s left as they were" % (
                left[0] + left[1], "" if left[0] + left[1] == 1 else "s")
        if ngons:
            msg += "; %d five-sided face%s where it meets the outline" % (
                ngons, "" if ngons == 1 else "s")
        self.report({'INFO'}, msg)
        return {'FINISHED'}


class MESH_OT_reduce_rings(bpy.types.Operator):
    bl_idname = "mesh.reduce_rings"
    bl_label = "Reduce Rings"
    bl_description = ("Rebuild the selected patch as rings that follow its outline inward, "
                      "each with fewer points, keeping every vertex on the outline")
    bl_options = {'REGISTER', 'UNDO'}

    rings: bpy.props.IntProperty(
        name="Rings",
        description="How many rings inside the outline (the last one holds the centre grid)",
        default=3, min=1, max=64,
    )
    centre: bpy.props.IntProperty(
        name="Centre",
        description="How many points the innermost ring keeps (even, 4 or more)",
        default=8, min=4, max=1000,
    )

    @classmethod
    def poll(cls, context):
        ob = context.edit_object
        return ob is not None and ob.type == 'MESH'

    def execute(self, context):
        ob = context.edit_object
        bm = bmesh.from_edit_mesh(ob.data)
        try:
            before, after, counts, grid = reduce_rings(bm, self.rings, self.centre)
        except BandError as ex:
            self.report({'ERROR'}, str(ex))
            return {'CANCELLED'}
        bmesh.update_edit_mesh(ob.data)
        self.report({'INFO'}, "%d faces -> %d; ring points %s; centre grid %d x %d" % (
            before, after, " > ".join(str(c) for c in counts), grid[0], grid[1]))
        return {'FINISHED'}


def _menu(self, context):
    self.layout.operator(MESH_OT_reduce_band.bl_idname)
    self.layout.operator(MESH_OT_reduce_centre.bl_idname)
    self.layout.operator(MESH_OT_reduce_rings.bl_idname)


def register():
    bpy.utils.register_class(MESH_OT_reduce_band)
    bpy.utils.register_class(MESH_OT_reduce_centre)
    bpy.utils.register_class(MESH_OT_reduce_rings)
    bpy.types.VIEW3D_MT_edit_mesh_edges.append(_menu)


def unregister():
    bpy.types.VIEW3D_MT_edit_mesh_edges.remove(_menu)
    bpy.utils.unregister_class(MESH_OT_reduce_rings)
    bpy.utils.unregister_class(MESH_OT_reduce_centre)
    bpy.utils.unregister_class(MESH_OT_reduce_band)


if __name__ == "__main__":
    register()
