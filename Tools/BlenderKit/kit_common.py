# VERIFIED (T06): with the FBX export in PLAN 5.1, Blender (x,y,z) arrives in Unity as (-x, z, -y);
# to_blender((x,y,z)) = (-x,-z,y) therefore round-trips. SM_AxisTest markers matched within 0.001,
# all transforms rotation identity and scale 1.
# kit_common.py - shared helpers for Stateless Blender kit build scripts.
# Build scripts author in UNITY coordinates (X right, Y up, Z depth, metres).
import bpy, os
from mathutils import Vector

KIT_ROOT = "D:/Unity/Unity Code/Stateless/Assets/Art/Kit/"

PALETTE = {
    "M_Wall": "#D9DEE4", "M_Trim": "#2B3440", "M_Floor": "#3A4553", "M_FloorAlt": "#445062",
    "M_Metal": "#8A94A3", "M_Door": "#56616F", "M_Glass": "#BFE9F5", "M_Hazard": "#F2C230",
    "M_AccentSolid": "#FF9B2F", "M_Crate": "#E88A2A", "M_AccentLiquid": "#25C8F2",
    "M_AccentGas": "#B68CFF", "M_Heater": "#FF3B30", "M_Cooler": "#9FE8FF",
    "M_Electric": "#FFE14A", "M_SignalOff": "#3B4350", "M_LightWarm": "#FFF2D6",
    "M_Screen": "#0F2A33", "M_RobotShell": "#F2F2F7", "M_RobotJoint": "#3A3560",
    "M_RobotVisor": "#0B1020", "M_PlayerLiquid": "#25C8F2", "M_PlayerGas": "#D9CCFF",
    "M_Void": "#0C1016",
}

def _srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def _hex(h):
    h = h.lstrip("#")
    return tuple(_srgb_to_lin(int(h[i:i + 2], 16) / 255.0) for i in (0, 2, 4)) + (1.0,)

def to_blender(p):
    """Unity (x,y,z) -> Blender. With the FBX export below, Blender (x,y,z) arrives in Unity as (-x, z, -y)."""
    ux, uy, uz = p
    return (-ux, -uz, uy)

def _size_to_blender(s):
    w, h, d = s
    return (w, d, h)

def reset_scene():
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.curves, bpy.data.materials):
        for d in list(coll):
            coll.remove(d)
    us = bpy.context.scene.unit_settings
    us.system = 'METRIC'
    us.scale_length = 1.0

def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
    node = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    node.inputs["Base Color"].default_value = _hex(PALETTE[name])
    m.diffuse_color = _hex(PALETTE[name])
    return m

def _assign(obj, material):
    obj.data.materials.clear()
    if material:
        obj.data.materials.append(mat(material) if isinstance(material, str) else material)

def _select(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

def _apply_xform(obj):
    _select(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

def box(name, size, center, material):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=to_blender(center))
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    o.scale = _size_to_blender(size)
    _apply_xform(o)
    _assign(o, material)
    return o

def cyl(name, radius, length, axis, center, material, segments=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=segments, radius=radius, depth=length,
                                        location=to_blender(center))
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    # primitive runs along Blender Z (= Unity Y). Unity X = Blender -X, Unity Z = Blender -Y.
    if axis == 'X':
        o.rotation_euler = (0, 1.5707963, 0)
    elif axis == 'Z':
        o.rotation_euler = (1.5707963, 0, 0)
    _apply_xform(o)
    _assign(o, material)
    return o

def cut(target, cutter):
    mod = target.modifiers.new("cut", 'BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = cutter
    mod.solver = 'EXACT'
    _select(target)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter, do_unlink=True)
    return target

def bevel(obj, width, segments=2):
    _select(obj)
    b = obj.modifiers.new("bevel", 'BEVEL')
    b.width = width
    b.segments = segments
    b.limit_method = 'ANGLE'
    b.angle_limit = 0.5235988  # 30 deg
    bpy.ops.object.modifier_apply(modifier=b.name)
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=0.5235988)
    except Exception:
        bpy.ops.object.shade_smooth()
    w = obj.modifiers.new("wn", 'WEIGHTED_NORMAL')
    w.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=w.name)
    return obj

def set_origin(obj, unity_xyz):
    cur = bpy.context.scene.cursor.location.copy()
    bpy.context.scene.cursor.location = to_blender(unity_xyz)
    _select(obj)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.context.scene.cursor.location = cur
    return obj

def join(name, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    set_origin(o, (0, 0, 0))
    return o

def text_mesh(name, text, height, depth, material):
    bpy.ops.object.text_add()
    t = bpy.context.active_object
    t.data.body = text
    t.data.size = height
    t.data.extrude = depth / 2.0
    t.data.align_x = 'CENTER'
    t.data.align_y = 'CENTER'
    t.name = name
    _select(t)
    bpy.ops.object.convert(target='MESH')
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    # text faces Blender +Z; rotate to face Blender -Y (= Unity +Z). Reading direction Blender +X = Unity -X,
    # which is left-to-right for a viewer standing at Unity +Z looking toward -Z.
    o.rotation_euler = (1.5707963, 0, 0)
    _apply_xform(o)
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
    _assign(o, material)
    return o

def tri_count(obj):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(dg)
    me = ev.to_mesh()
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    ev.to_mesh_clear()
    return n

def unity_bbox(obj):
    """World bbox of obj in Unity axes: (min, max). Blender (x,y,z) -> Unity (-x, z, -y)."""
    pts = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    u = [(-p.x, p.z, -p.y) for p in pts]
    return tuple(min(p[i] for p in u) for i in range(3)), tuple(max(p[i] for p in u) for i in range(3))

def export(objs, rel_path):
    path = os.path.join(KIT_ROOT, rel_path).replace("\\", "/")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0,
        axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
    return path
