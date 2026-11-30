"""Better Measurements - draw measurements across geometry in the 3D view.

Sidebar (N) > Measure > Add Measurement, then in the 3D view:
  LMB          place a point (snaps to vertices and edges, else the surface)
  Backspace    remove the last point
  Enter/Space  finish
  Esc/RMB      cancel

Each finished measurement is a mesh of points + edges, parented under one
"Measurements" empty in the Scene Collection. Segment lengths are drawn at
the middle of every edge of every measurement.
"""

bl_info = {
    "name": "Better Measurements",
    "author": "Tom Harding",
    "version": (0, 1, 0),
    "blender": (4, 2, 0),
    "location": "View3D > Sidebar > Measure",
    "description": "Draw measurements across existing geometry, kept under a Measurements object",
    "category": "3D View",
}

import math
import re
import numpy as np
import bpy
import blf
from bpy.app.handlers import persistent
import gpu
from gpu_extras.batch import batch_for_shader
from bpy_extras import view3d_utils
from mathutils import Matrix, Vector
from mathutils.geometry import intersect_point_line

SNAP_PX = 12
ROOT_PROP = "bm_measurements_root"
MEAS_PROP = "bm_measurement"

_saved_labels_handle = None
_model_edges_handle = None
_edge_batches = {}   # object name -> (vertex count, edge count, batch) in local space
_keymaps = []        # (keymap, keymap item) added on register
_outer_cache = {}    # object name -> Outer Only edge data (see _outer_edge_data)
OUTER_ANGLE = 30.0   # degrees: faces meeting at more than this make a corner line
OUTER_COS = math.cos(math.radians(OUTER_ANGLE))


# ---------------------------------------------------------------- helpers

def format_length(scene, value):
    units = scene.unit_settings
    if units.system == 'NONE':
        return f"{value:.3f}"
    return bpy.utils.units.to_string(
        units.system, 'LENGTH', value * units.scale_length, precision=3)


def draw_label(region, rv3d, co, text):
    p = view3d_utils.location_3d_to_region_2d(region, rv3d, co)
    if p is None:
        return
    fid = 0
    blf.size(fid, 13 * bpy.context.preferences.view.ui_scale)
    w, h = blf.dimensions(fid, text)
    blf.position(fid, p.x - w / 2, p.y - h / 2, 0)
    blf.color(fid, 1.0, 1.0, 1.0, 1.0)
    blf.enable(fid, blf.SHADOW)
    blf.shadow(fid, 3, 0.0, 0.0, 0.0, 0.9)
    blf.shadow_offset(fid, 1, -1)
    blf.draw(fid, text)
    blf.disable(fid, blf.SHADOW)


def draw_segment_labels(context, region, rv3d, coords):
    for a, b in zip(coords, coords[1:]):
        draw_label(region, rv3d, (a + b) / 2,
                   format_length(context.scene, (b - a).length))


def get_root(scene):
    for ob in scene.objects:
        if ob.get(ROOT_PROP):
            return ob
    root = bpy.data.objects.new("Measurements", None)
    root[ROOT_PROP] = True
    scene.collection.objects.link(root)
    return root


def create_measurement(context, points):
    scene = context.scene
    root = get_root(scene)
    total = sum((b - a).length for a, b in zip(points, points[1:]))
    name = format_length(scene, total)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(p) for p in points],
                     [(i, i + 1) for i in range(len(points) - 1)], [])
    ob = bpy.data.objects.new(name, mesh)
    ob[MEAS_PROP] = True
    ob.show_in_front = True
    scene.collection.objects.link(ob)
    ob.parent = root
    ob.matrix_parent_inverse = root.matrix_world.inverted()
    # A new measurement brings the hidden ones back with it.
    if not scene.bm_show_measurements:
        scene.bm_show_measurements = True
    return ob


def _show_measurements_update(scene, context):
    """Show / hide every measurement and the Measurements empty (the eye icon)."""
    hide = not scene.bm_show_measurements
    view_layer = context.view_layer
    for ob in scene.objects:
        if ob.get(MEAS_PROP) or ob.get(ROOT_PROP):
            try:
                ob.hide_set(hide, view_layer=view_layer)
            except RuntimeError:
                pass  # not in this view layer


def measurement_length(ob):
    """Total world-space length of a measurement's edges."""
    mw, vs = ob.matrix_world, ob.data.vertices
    return sum((mw @ vs[e.vertices[1]].co - mw @ vs[e.vertices[0]].co).length
               for e in ob.data.edges)


def apply_length_name(ob, scene):
    name = format_length(scene, measurement_length(ob))
    if ob.name == name or re.fullmatch(re.escape(name) + r"\.\d{3}", ob.name):
        return
    ob.name = name
    ob.data.name = name


def name_measurements():
    """Name every measurement by its total length (for ones made before naming)."""
    for scene in bpy.data.scenes:
        for ob in scene.objects:
            if ob.get(MEAS_PROP) and ob.type == 'MESH':
                apply_length_name(ob, scene)


def _get_length(ob):
    if not ob.get(MEAS_PROP) or ob.type != 'MESH':
        return 0.0
    return measurement_length(ob)


def stretch_measurement(ob, value, move_first=False):
    """Stretch the line so its total length = value. The last point moves
    (first point stays put), or with move_first the first point moves."""
    if not ob.get(MEAS_PROP) or ob.type != 'MESH' or len(ob.data.vertices) < 2:
        return
    old = measurement_length(ob)
    if old <= 0.0 or value <= 0.0:
        return
    factor = value / old
    mw = ob.matrix_world
    inv = mw.inverted()
    fixed = mw @ ob.data.vertices[-1 if move_first else 0].co
    for v in ob.data.vertices:
        v.co = inv @ (fixed + (mw @ v.co - fixed) * factor)
    ob.data.update()
    apply_length_name(ob, bpy.context.scene)


def _set_length(ob, value):
    stretch_measurement(ob, value)


@persistent
def _on_load(_dummy):
    name_measurements()


def snap_point(context, region, rv3d, mouse):
    """Return (world point, kind) under the mouse, kind = VERT/EDGE/FACE."""
    origin = view3d_utils.region_2d_to_origin_3d(region, rv3d, mouse)
    direction = view3d_utils.region_2d_to_vector_3d(region, rv3d, mouse)
    depsgraph = context.evaluated_depsgraph_get()
    hit, loc, _normal, index, ob, matrix = context.scene.ray_cast(
        depsgraph, origin, direction)
    if not hit:
        return None, None

    if ob.type != 'MESH':
        return loc, 'FACE'
    mesh = ob.evaluated_get(depsgraph).data
    if index < 0 or index >= len(mesh.polygons):
        return loc, 'FACE'
    verts = [matrix @ mesh.vertices[i].co for i in mesh.polygons[index].vertices]

    def px_dist(co):
        p = view3d_utils.location_3d_to_region_2d(region, rv3d, co)
        return (p - mouse).length if p is not None else float("inf")

    # vertices first
    best, best_d = None, SNAP_PX
    for co in verts:
        d = px_dist(co)
        if d < best_d:
            best, best_d = co, d
    if best is not None:
        return best.copy(), 'VERT'

    # then edges of the hit face
    for a, b in zip(verts, verts[1:] + verts[:1]):
        _q, t = intersect_point_line(loc, a, b)
        co = a.lerp(b, min(max(t, 0.0), 1.0))
        d = px_dist(co)
        if d < best_d:
            best, best_d = co, d
    if best is not None:
        return best, 'EDGE'

    return loc, 'FACE'


# ---------------------------------------------------------------- drawing

def draw_dots(points_2d):
    """Filled circles at region pixel positions: white with a dark edge."""
    scale = bpy.context.preferences.view.ui_scale
    shader = gpu.shader.from_builtin('POINT_UNIFORM_COLOR')
    batch = batch_for_shader(shader, 'POINTS', {"pos": [(p.x, p.y, 0.0) for p in points_2d]})
    gpu.state.blend_set('ALPHA')
    for size, color in ((10.0, (0.0, 0.0, 0.0, 0.9)), (7.0, (1.0, 1.0, 1.0, 1.0))):
        gpu.state.point_size_set(size * scale)
        shader.uniform_float("color", color)
        batch.draw(shader)
    gpu.state.point_size_set(1.0)
    gpu.state.blend_set('NONE')


def draw_saved_labels():
    context = bpy.context
    space = context.space_data
    if space is None or not space.overlay.show_overlays:
        return
    region, rv3d = context.region, context.region_data
    if rv3d is None:
        return
    shown = [ob for ob in context.scene.objects
             if ob.get(MEAS_PROP) and ob.type == 'MESH' and ob.visible_get()
             and len(ob.data.vertices) >= 2]

    # Filled dots at both ends of every measurement.
    ends = []
    for ob in shown:
        mw, vs = ob.matrix_world, ob.data.vertices
        for co in (mw @ vs[0].co, mw @ vs[-1].co):
            p = view3d_utils.location_3d_to_region_2d(region, rv3d, co)
            if p is not None:
                ends.append(p)
    if ends:
        draw_dots(ends)

    for ob in shown:
        mw = ob.matrix_world
        vs = ob.data.vertices
        for e in ob.data.edges:
            draw_segment_labels(context, region, rv3d,
                                [mw @ vs[e.vertices[0]].co, mw @ vs[e.vertices[1]].co])


def _edge_batch(ob, depsgraph, shader):
    """Cached LINES batch of a model's edges (with modifiers), in object space."""
    me = ob.evaluated_get(depsgraph).data
    nv, ne = len(me.vertices), len(me.edges)
    cached = _edge_batches.get(ob.name)
    if cached is not None and cached[0] == nv and cached[1] == ne:
        return cached[2]
    if ne == 0:
        return None
    co = np.empty(nv * 3, dtype=np.float32)
    me.vertices.foreach_get("co", co)
    ed = np.empty(ne * 2, dtype=np.int32)
    me.edges.foreach_get("vertices", ed)
    pos = co.reshape(-1, 3)[ed]
    batch = batch_for_shader(shader, 'LINES', {"pos": pos})
    _edge_batches[ob.name] = (nv, ne, batch)
    return batch


def _outer_edge_data(ob, depsgraph, shader):
    """Split a model's edges for Outer Only (cached, object space):
    corners - edges with 1, 3+ or no faces, or where the two faces meet at
              more than OUTER_ANGLE (always drawn, as one batch)
    outline candidates - the other edges; drawn only where one face looks
              toward the camera and the other away."""
    me = ob.evaluated_get(depsgraph).data
    nv, ne = len(me.vertices), len(me.edges)
    cached = _outer_cache.get(ob.name)
    if cached is not None and cached["nv"] == nv and cached["ne"] == ne:
        return cached
    np_ = len(me.polygons)
    co = np.empty(nv * 3, dtype=np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    ed = np.empty(ne * 2, dtype=np.int32)
    me.edges.foreach_get("vertices", ed)
    ed = ed.reshape(-1, 2)
    normals = np.empty(np_ * 3, dtype=np.float32)
    me.polygons.foreach_get("normal", normals)
    normals = normals.reshape(-1, 3)
    centers = np.empty(np_ * 3, dtype=np.float32)
    me.polygons.foreach_get("center", centers)
    centers = centers.reshape(-1, 3)
    totals = np.empty(np_, dtype=np.int32)
    me.polygons.foreach_get("loop_total", totals)
    loop_edge = np.empty(len(me.loops), dtype=np.int32)
    me.loops.foreach_get("edge_index", loop_edge)
    loop_face = np.repeat(np.arange(np_, dtype=np.int32), totals)

    counts = np.bincount(loop_edge, minlength=ne)
    order = np.argsort(loop_edge, kind="stable")
    faces_sorted = loop_face[order]
    starts = np.cumsum(counts) - counts
    two = np.nonzero(counts == 2)[0]
    f0 = faces_sorted[starts[two]]
    f1 = faces_sorted[starts[two] + 1]
    smooth = np.einsum("ij,ij->i", normals[f0], normals[f1]) >= OUTER_COS

    corner = np.ones(ne, dtype=bool)
    corner[two[smooth]] = False
    corner_pos = co[ed[corner]].reshape(-1, 3)
    data = {
        "nv": nv, "ne": ne,
        "corners": batch_for_shader(shader, 'LINES', {"pos": corner_pos})
        if len(corner_pos) else None,
        "co": co, "cand": ed[two[smooth]],
        "f0": f0[smooth], "f1": f1[smooth],
        "normals": normals, "centers": centers,
    }
    _outer_cache[ob.name] = data
    return data


def _outer_edge_batches(ob, depsgraph, shader, perspective, eye, toward_eye):
    data = _outer_edge_data(ob, depsgraph, shader)
    batches = [data["corners"]]
    if len(data["cand"]):
        inv = ob.matrix_world.inverted()
        if perspective:
            to_eye = np.array(inv @ eye, dtype=np.float32) - data["centers"]
            facing = np.einsum("ij,ij->i", data["normals"], to_eye) > 0.0
        else:
            d = np.array(inv.to_3x3() @ toward_eye, dtype=np.float32)
            facing = data["normals"] @ d > 0.0
        outline = facing[data["f0"]] != facing[data["f1"]]
        if outline.any():
            pos = data["co"][data["cand"][outline]].reshape(-1, 3)
            batches.append(batch_for_shader(shader, 'LINES', {"pos": pos}))
    return batches


def draw_model_edges():
    """Every visible model's edges as thick lines (Show Model Edges)."""
    context = bpy.context
    scene = context.scene
    if not scene.bm_show_model_edges:
        return
    space = context.space_data
    rv3d = context.region_data
    if space is None or rv3d is None or not space.overlay.show_overlays:
        return
    models = [ob for ob in scene.objects
              if ob.type == 'MESH' and not ob.get(MEAS_PROP) and ob.visible_get()]
    if not models:
        return

    shader = gpu.shader.from_builtin('POLYLINE_UNIFORM_COLOR')
    shader.uniform_float("viewportSize", gpu.state.viewport_get()[2:])
    shader.uniform_float("lineWidth", scene.bm_model_edge_thickness)
    shader.uniform_float("color", (0.0, 0.0, 0.0, 1.0))
    gpu.state.depth_test_set('LESS_EQUAL')
    gpu.state.depth_mask_set(False)
    gpu.state.blend_set('ALPHA')

    # Lift the lines a touch toward the camera so faces don't swallow half of them.
    perspective = rv3d.window_matrix[3][3] == 0.0
    if perspective:
        lift = Matrix.Diagonal((0.998, 0.998, 0.998, 1.0))
    else:
        lift = Matrix.Translation((0.0, 0.0, rv3d.view_distance * 0.002))
    view_inv = rv3d.view_matrix.inverted()
    eye = view_inv.translation
    toward_eye = view_inv.to_3x3() @ Vector((0.0, 0.0, 1.0))

    depsgraph = context.evaluated_depsgraph_get()
    outer = scene.bm_model_edges_outer
    with gpu.matrix.push_pop():
        gpu.matrix.load_matrix(lift @ rv3d.view_matrix)
        for ob in models:
            if outer:
                batches = _outer_edge_batches(ob, depsgraph, shader,
                                              perspective, eye, toward_eye)
            else:
                batches = [_edge_batch(ob, depsgraph, shader)]
            batches = [b for b in batches if b is not None]
            if not batches:
                continue
            with gpu.matrix.push_pop():
                gpu.matrix.multiply_matrix(ob.matrix_world)
                for batch in batches:
                    batch.draw(shader)

    gpu.state.blend_set('NONE')
    gpu.state.depth_mask_set(True)
    gpu.state.depth_test_set('NONE')


@persistent
def _on_depsgraph_update(_scene, depsgraph):
    for u in depsgraph.updates:
        if u.is_updated_geometry:
            _edge_batches.clear()
            _outer_cache.clear()
            return


def _draw_preview_3d(op):
    coords = list(op.points)
    if op.snap is not None:
        coords.append(op.snap)
    if not coords:
        return
    gpu.state.depth_test_set('NONE')
    gpu.state.blend_set('ALPHA')

    if len(coords) > 1:
        shader = gpu.shader.from_builtin('POLYLINE_UNIFORM_COLOR')
        batch = batch_for_shader(shader, 'LINE_STRIP', {"pos": coords})
        shader.uniform_float("viewportSize", gpu.state.viewport_get()[2:])
        shader.uniform_float("lineWidth", 2.0)
        shader.uniform_float("color", (1.0, 1.0, 1.0, 1.0))
        batch.draw(shader)

    shader = gpu.shader.from_builtin('POINT_UNIFORM_COLOR')
    if op.points:
        gpu.state.point_size_set(7.0)
        batch = batch_for_shader(shader, 'POINTS', {"pos": list(op.points)})
        shader.uniform_float("color", (1.0, 1.0, 1.0, 1.0))
        batch.draw(shader)
    if op.snap is not None:
        gpu.state.point_size_set({'VERT': 12.0, 'EDGE': 9.0}.get(op.snap_kind, 6.0))
        batch = batch_for_shader(shader, 'POINTS', {"pos": [op.snap]})
        shader.uniform_float("color", (1.0, 0.6, 0.1, 1.0))
        batch.draw(shader)

    gpu.state.point_size_set(1.0)
    gpu.state.blend_set('NONE')


def _draw_preview_2d(op):
    context = bpy.context
    if context.region_data is None:
        return
    coords = list(op.points)
    if op.snap is not None:
        coords.append(op.snap)
    draw_segment_labels(context, context.region, context.region_data, coords)


# ---------------------------------------------------------------- operator

class VIEW3D_OT_add_measurement(bpy.types.Operator):
    bl_idname = "view3d.bm_add_measurement"
    bl_label = "Add Measurement"
    bl_description = "Click points across geometry to measure between them"
    bl_options = {'REGISTER', 'UNDO'}

    PASS_THROUGH = {
        'MIDDLEMOUSE', 'WHEELUPMOUSE', 'WHEELDOWNMOUSE', 'TRACKPADPAN',
        'TRACKPADZOOM', 'MOUSEROTATE', 'NDOF_MOTION',
        'NUMPAD_0', 'NUMPAD_1', 'NUMPAD_2', 'NUMPAD_3', 'NUMPAD_4',
        'NUMPAD_5', 'NUMPAD_6', 'NUMPAD_7', 'NUMPAD_8', 'NUMPAD_9',
        'NUMPAD_PERIOD', 'NUMPAD_PLUS', 'NUMPAD_MINUS',
    }

    @classmethod
    def poll(cls, context):
        return context.area is not None and context.area.type == 'VIEW_3D' \
            and context.mode == 'OBJECT'

    def invoke(self, context, event):
        self.area = context.area
        self.region = next((r for r in self.area.regions if r.type == 'WINDOW'), None)
        self.rv3d = self.area.spaces.active.region_3d
        if self.region is None or self.rv3d is None:
            return {'CANCELLED'}
        self.points = []
        self.snap = None
        self.snap_kind = None
        self._h3d = bpy.types.SpaceView3D.draw_handler_add(
            _draw_preview_3d, (self,), 'WINDOW', 'POST_VIEW')
        self._h2d = bpy.types.SpaceView3D.draw_handler_add(
            _draw_preview_2d, (self,), 'WINDOW', 'POST_PIXEL')
        context.workspace.status_text_set(
            "LMB: place point   Backspace: remove last   "
            "Enter/Space: finish   Esc/RMB: cancel")
        context.window_manager.modal_handler_add(self)
        return {'RUNNING_MODAL'}

    def _mouse(self, event):
        x = event.mouse_x - self.region.x
        y = event.mouse_y - self.region.y
        inside = 0 <= x < self.region.width and 0 <= y < self.region.height
        return Vector((x, y)), inside

    def _finish(self, context):
        bpy.types.SpaceView3D.draw_handler_remove(self._h3d, 'WINDOW')
        bpy.types.SpaceView3D.draw_handler_remove(self._h2d, 'WINDOW')
        context.workspace.status_text_set(None)
        self.area.tag_redraw()

    def modal(self, context, event):
        self.area.tag_redraw()
        mouse, inside = self._mouse(event)

        if event.type in self.PASS_THROUGH or not inside:
            return {'PASS_THROUGH'}

        if event.type == 'MOUSEMOVE':
            self.snap, self.snap_kind = snap_point(context, self.region, self.rv3d, mouse)

        elif event.type == 'LEFTMOUSE' and event.value == 'PRESS':
            if self.snap is not None:
                self.points.append(self.snap.copy())

        elif event.type == 'BACK_SPACE' and event.value == 'PRESS':
            if self.points:
                self.points.pop()

        elif event.type in {'RET', 'NUMPAD_ENTER', 'SPACE'} and event.value == 'PRESS':
            self._finish(context)
            if len(self.points) < 2:
                self.report({'WARNING'}, "A measurement needs at least two points")
                return {'CANCELLED'}
            ob = create_measurement(context, self.points)
            for other in context.selected_objects:
                other.select_set(False)
            ob.select_set(True)
            context.view_layer.objects.active = ob
            return {'FINISHED'}

        elif event.type in {'ESC', 'RIGHTMOUSE'} and event.value == 'PRESS':
            self._finish(context)
            return {'CANCELLED'}

        return {'RUNNING_MODAL'}


class VIEW3D_OT_delete_measurement(bpy.types.Operator):
    bl_idname = "view3d.bm_delete_measurement"
    bl_label = "Delete Measurement"
    bl_description = "Delete this measurement"
    bl_options = {'REGISTER', 'UNDO'}

    name: bpy.props.StringProperty()

    def execute(self, context):
        ob = bpy.data.objects.get(self.name)
        if ob is None or not ob.get(MEAS_PROP):
            return {'CANCELLED'}
        mesh = ob.data
        bpy.data.objects.remove(ob)
        if mesh is not None and mesh.users == 0:
            bpy.data.meshes.remove(mesh)
        return {'FINISHED'}


class VIEW3D_OT_edit_measurement_length(bpy.types.Operator):
    bl_idname = "view3d.bm_edit_measurement_length"
    bl_label = "Edit Measurement Length"
    bl_description = "Set the selected measurement's length and choose which end moves"
    bl_options = {'REGISTER', 'UNDO'}

    length: bpy.props.FloatProperty(
        name="Length", subtype='DISTANCE', unit='LENGTH', min=0.0, precision=3)
    move_end: bpy.props.EnumProperty(
        name="Move End",
        items=(('LAST', "Last Point", "Keep the first point still and move the last one"),
               ('FIRST', "First Point", "Keep the last point still and move the first one")),
        default='LAST')

    @classmethod
    def poll(cls, context):
        ob = context.active_object
        return context.mode == 'OBJECT' and ob is not None and ob.get(MEAS_PROP) \
            and ob.type == 'MESH' and len(ob.data.vertices) >= 2

    def invoke(self, context, event):
        self.length = measurement_length(context.active_object)
        return context.window_manager.invoke_props_dialog(self)

    def draw(self, context):
        layout = self.layout
        layout.prop(self, "length")
        layout.prop(self, "move_end", expand=True)

    def execute(self, context):
        stretch_measurement(context.active_object, self.length,
                            move_first=self.move_end == 'FIRST')
        return {'FINISHED'}


class VIEW3D_OT_pick_measurement(bpy.types.Operator):
    """Right-click on a measurement line: select it and edit its length.
    Anywhere else the click passes on to Blender's own right-click."""
    bl_idname = "view3d.bm_pick_measurement"
    bl_label = "Pick Measurement"
    bl_options = {'INTERNAL'}

    @classmethod
    def poll(cls, context):
        return context.mode == 'OBJECT' and context.region_data is not None

    def invoke(self, context, event):
        region, rv3d = context.region, context.region_data
        mouse = Vector((event.mouse_region_x, event.mouse_region_y))
        best, best_d = None, SNAP_PX
        for ob in context.scene.objects:
            if not (ob.get(MEAS_PROP) and ob.type == 'MESH' and ob.visible_get()):
                continue
            mw, vs = ob.matrix_world, ob.data.vertices
            for e in ob.data.edges:
                a = view3d_utils.location_3d_to_region_2d(region, rv3d, mw @ vs[e.vertices[0]].co)
                b = view3d_utils.location_3d_to_region_2d(region, rv3d, mw @ vs[e.vertices[1]].co)
                if a is None or b is None:
                    continue
                _q, t = intersect_point_line(mouse, a, b)
                d = (a.lerp(b, min(max(t, 0.0), 1.0)) - mouse).length
                if d < best_d:
                    best, best_d = ob, d
        if best is None:
            return {'PASS_THROUGH'}
        for other in context.selected_objects:
            other.select_set(False)
        best.select_set(True)
        context.view_layer.objects.active = best
        bpy.ops.view3d.bm_edit_measurement_length('INVOKE_DEFAULT')
        return {'FINISHED'}


def _context_menu(self, context):
    if VIEW3D_OT_edit_measurement_length.poll(context):
        self.layout.separator()
        self.layout.operator(VIEW3D_OT_edit_measurement_length.bl_idname,
                             text="Edit Measurement Length...", icon='DRIVER_DISTANCE')


class VIEW3D_OT_square_up_measurements(bpy.types.Operator):
    bl_idname = "view3d.bm_square_up_measurements"
    bl_label = "Square Up"
    bl_description = ("Keep the selected measurement as it is and turn every other one "
                      "to be parallel or at exactly 90 degrees to it, keeping lengths "
                      "and first points")
    bl_options = {'REGISTER', 'UNDO'}

    @classmethod
    def poll(cls, context):
        return context.mode == 'OBJECT'

    def execute(self, context):
        measurements = [ob for ob in context.scene.objects
                        if ob.get(MEAS_PROP) and ob.type == 'MESH'
                        and len(ob.data.vertices) >= 2]
        ref = context.active_object
        if ref not in measurements:
            self.report({'WARNING'}, "Select the measurement to square up to")
            return {'CANCELLED'}
        others = [ob for ob in measurements if ob != ref]
        if not others:
            self.report({'WARNING'}, "Needs at least two measurements")
            return {'CANCELLED'}

        def world_points(ob):
            return [ob.matrix_world @ v.co for v in ob.data.vertices]

        # Axis 1: the reference line's first segment.
        rp = world_points(ref)
        a = (rp[1] - rp[0]).normalized()

        # Axis 2: the other segment closest to 90 degrees from it, made exactly 90.
        second, best = None, 2.0
        for ob in others:
            pts = world_points(ob)
            for i in range(len(pts) - 1):
                d = (pts[i + 1] - pts[i]).normalized()
                if d.length and abs(d.dot(a)) < best:
                    second, best = (ob, i), abs(d.dot(a))
        if second is not None and best < 0.9999:
            pts = world_points(second[0])
            d = (pts[second[1] + 1] - pts[second[1]]).normalized()
            b = (d - a * d.dot(a)).normalized()
        else:
            b = a.orthogonal().normalized()
        # Axis 3: square to both.
        c = a.cross(b)

        for ob in others:
            forced = {second[1]: b} if second is not None and second[0] == ob else {}
            square_segments(ob, (a, b, c), forced)
        return {'FINISHED'}


def square_segments(ob, axes, forced=None):
    """Turn each segment to its nearest axis, keeping its length and the first point."""
    forced = forced or {}
    mw = ob.matrix_world
    pts = [mw @ v.co for v in ob.data.vertices]
    new = [pts[0]]
    for i in range(len(pts) - 1):
        s = pts[i + 1] - pts[i]
        if i in forced:
            axis = forced[i]
        else:
            axis = max(axes, key=lambda ax: abs(s.dot(ax)))
            if s.dot(axis) < 0:
                axis = -axis
        new.append(new[-1] + axis * s.length)
    inv = mw.inverted()
    for v, p in zip(ob.data.vertices, new):
        v.co = inv @ p
    ob.data.update()


class VIEW3D_OT_square_to_grid(bpy.types.Operator):
    bl_idname = "view3d.bm_square_to_grid"
    bl_label = "Square to Grid"
    bl_description = ("Turn every measurement's segments to the nearest world axis "
                      "(X, Y or Z), keeping lengths and first points")
    bl_options = {'REGISTER', 'UNDO'}

    @classmethod
    def poll(cls, context):
        return context.mode == 'OBJECT'

    def execute(self, context):
        axes = (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
        for ob in context.scene.objects:
            if ob.get(MEAS_PROP) and ob.type == 'MESH' and len(ob.data.vertices) >= 2:
                square_segments(ob, axes)
        return {'FINISHED'}


# ---------------------------------------------------------------- panel

class VIEW3D_PT_better_measurements(bpy.types.Panel):
    bl_label = "Better Measurements"
    bl_space_type = 'VIEW_3D'
    bl_region_type = 'UI'
    bl_category = "Measure"

    def draw(self, context):
        layout = self.layout
        layout.operator(VIEW3D_OT_add_measurement.bl_idname, icon='DRIVER_DISTANCE')
        show = context.scene.bm_show_measurements
        layout.prop(context.scene, "bm_show_measurements", toggle=True,
                    text="Hide Measurements" if show else "Show Measurements",
                    icon='HIDE_OFF' if show else 'HIDE_ON')

        row = layout.row(align=True)
        row.prop(context.scene, "bm_show_model_edges", toggle=True, icon='MOD_WIREFRAME')
        sub = row.row(align=True)
        sub.active = context.scene.bm_show_model_edges
        sub.prop(context.scene, "bm_model_edge_thickness", text="Thickness")
        row = layout.row()
        row.active = context.scene.bm_show_model_edges
        row.prop(context.scene, "bm_model_edges_outer", toggle=True, icon='MESH_CUBE')

        measurements = sorted((ob for ob in context.scene.objects if ob.get(MEAS_PROP)),
                              key=lambda ob: ob.name)
        if not measurements:
            return
        row = layout.row(align=True)
        row.operator(VIEW3D_OT_square_up_measurements.bl_idname, icon='SNAP_PERPENDICULAR')
        row.operator(VIEW3D_OT_square_to_grid.bl_idname, icon='GRID')
        col = layout.column(align=True)
        for ob in measurements:
            row = col.row(align=True)
            row.prop(ob, "bm_length", text="")
            op = row.operator(VIEW3D_OT_delete_measurement.bl_idname, text="", icon='X')
            op.name = ob.name


# ---------------------------------------------------------------- register

classes = (VIEW3D_OT_add_measurement, VIEW3D_OT_delete_measurement,
           VIEW3D_OT_edit_measurement_length, VIEW3D_OT_pick_measurement,
           VIEW3D_OT_square_up_measurements, VIEW3D_OT_square_to_grid,
           VIEW3D_PT_better_measurements)


def register():
    global _saved_labels_handle, _model_edges_handle
    for cls in classes:
        bpy.utils.register_class(cls)
    bpy.types.Object.bm_length = bpy.props.FloatProperty(
        name="Length", description="Measured length; edit to stretch the line from its first point",
        subtype='DISTANCE', unit='LENGTH', min=0.0, precision=3,
        get=_get_length, set=_set_length)
    bpy.types.Scene.bm_show_measurements = bpy.props.BoolProperty(
        name="Show Measurements", description="Show or hide every measurement",
        default=True, update=_show_measurements_update)
    bpy.types.Scene.bm_show_model_edges = bpy.props.BoolProperty(
        name="Show Model Edges", description="Draw every visible model's edges as thick lines",
        default=False)
    bpy.types.Scene.bm_model_edge_thickness = bpy.props.FloatProperty(
        name="Edge Thickness", description="Thickness of the model edge lines, in pixels",
        subtype='PIXEL', default=3.0, min=1.0, soft_max=20.0, precision=1)
    bpy.types.Scene.bm_model_edges_outer = bpy.props.BoolProperty(
        name="Outer Only",
        description="Only the outline seen from the camera and the corners where faces "
                    "meet at an angle - no lines across flat surfaces or along curves",
        default=False)
    _saved_labels_handle = bpy.types.SpaceView3D.draw_handler_add(
        draw_saved_labels, (), 'WINDOW', 'POST_PIXEL')
    _model_edges_handle = bpy.types.SpaceView3D.draw_handler_add(
        draw_model_edges, (), 'WINDOW', 'POST_VIEW')
    bpy.app.handlers.depsgraph_update_post.append(_on_depsgraph_update)
    bpy.app.handlers.load_post.append(_on_load)
    bpy.types.VIEW3D_MT_object_context_menu.append(_context_menu)
    kc = bpy.context.window_manager.keyconfigs.addon
    if kc is not None:
        km = kc.keymaps.new(name="3D View", space_type='VIEW_3D')
        _keymaps.append((km, km.keymap_items.new(
            VIEW3D_OT_pick_measurement.bl_idname, 'RIGHTMOUSE', 'PRESS')))
    # Data can't be touched during register at startup, so rename just after.
    bpy.app.timers.register(lambda: name_measurements(), first_interval=0.0)


def unregister():
    global _saved_labels_handle, _model_edges_handle
    bpy.types.VIEW3D_MT_object_context_menu.remove(_context_menu)
    for km, kmi in _keymaps:
        km.keymap_items.remove(kmi)
    _keymaps.clear()
    if _on_load in bpy.app.handlers.load_post:
        bpy.app.handlers.load_post.remove(_on_load)
    if _on_depsgraph_update in bpy.app.handlers.depsgraph_update_post:
        bpy.app.handlers.depsgraph_update_post.remove(_on_depsgraph_update)
    if _model_edges_handle is not None:
        bpy.types.SpaceView3D.draw_handler_remove(_model_edges_handle, 'WINDOW')
        _model_edges_handle = None
    _edge_batches.clear()
    _outer_cache.clear()
    del bpy.types.Scene.bm_show_measurements
    del bpy.types.Scene.bm_model_edges_outer
    del bpy.types.Scene.bm_show_model_edges
    del bpy.types.Scene.bm_model_edge_thickness
    if _saved_labels_handle is not None:
        bpy.types.SpaceView3D.draw_handler_remove(_saved_labels_handle, 'WINDOW')
        _saved_labels_handle = None
    del bpy.types.Object.bm_length
    for cls in reversed(classes):
        bpy.utils.unregister_class(cls)


if __name__ == "__main__":
    register()
