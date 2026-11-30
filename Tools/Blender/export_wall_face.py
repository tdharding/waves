"""
Exports a face mesh from a .blend into the JSON the Waves wall builder reads (Wall Face), and bakes
its normal map.

    blender.exe -b Assets/Setpieces/FaceNomKabarMesh1.blend --python Tools/Blender/export_wall_face.py -- <out.json>

Takes the first mesh object (modifiers applied, its rotation and scale baked in) and writes it in
the face's own frame, in Blender metres:
    r = across, to the right standing in front of the face (Blender X)
    u = up (Blender Z)
    o = out of the face, towards you (Blender -Y)
centred across and up on the mesh's bounds, with o = 0 at its flat open back — the plane that sits
on the wall. Triangles are wound for Unity (clockwise seen from the front).

The normal map: the same object at Subdivision level 2 (BAKE_LEVELS), baked onto the exported mesh
through a fresh Smart UV Project, written beside the JSON as <name>_WallFaceNormal.png. It is an
OBJECT-space map in the face's own frame — red along r, green along u, blue along o, each
0.5 + 0.5 * the normal — so Unity needs no tangents: the stone shader turns it back into the world
with the face's own facing. The UVs go into the JSON per point ("uvs"); a point on a UV seam is
written once for each side. Nothing is saved back into the .blend.
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Matrix

BAKE_LEVELS = 2
BAKE_SIZE   = 2048

out = sys.argv[sys.argv.index("--") + 1]
png = os.path.splitext(out)[0]
png = (png[:-len("_WallFace")] if png.endswith("_WallFace") else png) + "_WallFaceNormal.png"

scene = bpy.context.scene
obj   = next(o for o in bpy.data.objects if o.type == 'MESH')

# ── The low mesh: modifiers as the .blend has them, rotation and scale baked in ──
deps = bpy.context.evaluated_depsgraph_get()
low_me = bpy.data.meshes.new_from_object(obj.evaluated_get(deps))
lin    = obj.matrix_world.to_3x3()
low_me.transform(lin.to_4x4())
low = bpy.data.objects.new("WallFaceLow", low_me)
low.matrix_world = Matrix.Translation(obj.matrix_world.translation)   # its axes are the world's
scene.collection.objects.link(low)

# A fresh UV layout of its own, so whatever the .blend's UVs are, nothing overlaps.
bm = bmesh.new(); bm.from_mesh(low_me); bm.to_mesh(low_me); bm.free()
for o in scene.objects: o.select_set(False)
bpy.context.view_layer.objects.active = low
low.select_set(True)
uv = low_me.uv_layers.new(name="WallFaceBake")
low_me.uv_layers.active = uv
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
bpy.ops.object.mode_set(mode='OBJECT')

# ── The high mesh: the object itself, Subdivision turned up ──
sub = next((m for m in obj.modifiers if m.type == 'SUBSURF'), None)
if sub is None: sub = obj.modifiers.new("BakeSubdivision", 'SUBSURF')
sub.levels = BAKE_LEVELS
sub.render_levels = BAKE_LEVELS

# ── Bake ──
img = bpy.data.images.new("WallFaceNormal", BAKE_SIZE, BAKE_SIZE, alpha=False, float_buffer=False)
img.colorspace_settings.name = 'Non-Color'
mat = bpy.data.materials.new("WallFaceBake")
mat.use_nodes = True
node = mat.node_tree.nodes.new('ShaderNodeTexImage')
node.image = img
mat.node_tree.nodes.active = node
low_me.materials.clear()
low_me.materials.append(mat)

scene.render.engine = 'CYCLES'
scene.cycles.device  = 'CPU'
scene.cycles.samples = 16

size = max(low.dimensions)
obj.hide_render = False
obj.hide_set(False)
obj.select_set(True)
low.select_set(True)
bpy.context.view_layer.objects.active = low
bpy.ops.object.bake(type='NORMAL', normal_space='OBJECT',
                    normal_r='POS_X', normal_g='POS_Z', normal_b='NEG_Y',
                    use_selected_to_active=True,
                    cage_extrusion=0.02 * size, max_ray_distance=0.08 * size,
                    margin=16, use_clear=True)
img.filepath_raw = png
img.file_format  = 'PNG'
img.save()
print("BAKED", BAKE_SIZE, "x", BAKE_SIZE, "at Subdivision", BAKE_LEVELS, "->", png)

# ── Export the low mesh, one point per (corner, UV) ──
low_me.calc_loop_triangles()
uvd = low_me.uv_layers["WallFaceBake"].data

raw = [(v.co.x, v.co.z, -v.co.y) for v in low_me.vertices]

# The open back: the outline the mesh's boundary edges run round.
uses = {}
for p in low_me.polygons:
    for k in p.edge_keys:
        uses[k] = uses.get(k, 0) + 1
rim = {i for k, n in uses.items() if n == 1 for i in k}
back = min(raw[i][2] for i in rim) if rim else min(p[2] for p in raw)

rs = [p[0] for p in raw]; us = [p[1] for p in raw]
cr = (min(rs) + max(rs)) / 2; cu = (min(us) + max(us)) / 2
raw = [(p[0] - cr, p[1] - cu, p[2] - back) for p in raw]

pts, uvs, index, tris = [], [], {}, []
def point(loop):
    vi = low_me.loops[loop].vertex_index
    u, v = uvd[loop].uv
    key = (vi, round(u, 6), round(v, 6))
    if key not in index:
        index[key] = len(pts)
        pts.append(raw[vi]); uvs.append((u, v))
    return index[key]

for t in low_me.loop_triangles:
    a, b, c = (point(l) for l in t.loops)
    tris += [a, c, b]   # Blender is counter-clockwise; Unity wants clockwise

# Check: in Unity, with the face looking down -Z (r -> +X, u -> +Y, o -> -Z), cross(b-a, c-a)
# of a front face points at the viewer, -Z.
def U(i): return (pts[i][0], pts[i][1], -pts[i][2])
sz = 0.0
for i in range(0, len(tris), 3):
    a, b, c = U(tris[i]), U(tris[i + 1]), U(tris[i + 2])
    e1 = [b[j] - a[j] for j in range(3)]; e2 = [c[j] - a[j] for j in range(3)]
    sz += e1[0] * e2[1] - e1[1] * e2[0]
print("WINDING-CHECK z sum (want < 0):", round(sz, 3))

flat = [round(x, 5) for p in pts for x in p]
flatuv = [round(x, 6) for p in uvs for x in p]
size3 = [max(rs) - min(rs), max(us) - min(us), max(p[2] for p in pts)]
with open(out, "w") as f:
    json.dump({"source": bpy.path.basename(bpy.data.filepath), "object": obj.name,
               "width": round(size3[0], 5), "height": round(size3[1], 5), "depth": round(size3[2], 5),
               "normalMap": os.path.basename(png),
               "positions": flat, "uvs": flatuv, "triangles": tris}, f, separators=(",", ":"))
print("EXPORTED", obj.name, len(raw), "verts", len(pts), "points with UV seams", len(tris) // 3, "tris",
      "size", [round(s, 3) for s in size3], "->", out)
