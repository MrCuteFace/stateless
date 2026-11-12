# build_structure.py - T07 structural kit (PLAN 5.2). Run in Blender via exec(open(path).read()).
# Authors in Unity coordinates through kit_common. One function per asset. Asserts bbox + tri budget.
# Depth note: the recipe's skirting (0.54) / cap (0.56) / frame (0.62) / lip (0.58) make some assets deeper than the
# 0.5 m collider box; asserts allow depth in [table, 0.66]. Colliders stay as in the table (added by T09).
import sys, math, bpy, bmesh
KIT_DIR = "D:/Unity/Unity Code/Stateless/Tools/BlenderKit"
if KIT_DIR not in sys.path:
    sys.path.insert(0, KIT_DIR)
import importlib, kit_common
importlib.reload(kit_common)
from kit_common import *
from kit_common import _apply_xform, _select

SEG = 2  # bevel segments; build() retries with 1 when over the triangle budget


def bv(o, w, seg=None):
    return bevel(o, w, SEG if seg is None else seg)


def drop_faces(obj, pred):
    me = obj.data
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if pred(f)], context='FACES')
    bm.to_mesh(me); bm.free()


def hidden_bottom(obj):
    """Remove the (never visible) downward face resting at the lowest point of an un-bevelled box."""
    zmin = min(v.co.z for v in obj.data.vertices)
    drop_faces(obj, lambda f: f.normal.z < -0.99 and all(abs(v.co.z - zmin) < 1e-5 for v in f.verts))


def shade(obj):
    _select(obj)
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=0.5235988)
    except Exception:
        bpy.ops.object.shade_smooth()
    w = obj.modifiers.new("wn", 'WEIGHTED_NORMAL'); w.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=w.name)


def bevel_edges(obj, width, pred, seg=None):
    """Bevel only edges selected by pred(edge) (Blender-space verts), then smooth by angle + weighted normals."""
    bm = bmesh.new(); bm.from_mesh(obj.data)
    es = [e for e in bm.edges if pred(e)]
    bmesh.ops.bevel(bm, geom=es, offset=width, segments=SEG if seg is None else seg, affect='EDGES', profile=0.5)
    bm.to_mesh(obj.data); bm.free()
    shade(obj)
    return obj


def prism(name, pts, z0, z1, material, shear=0.0):
    """Extrude 2D polygon pts[(x,y)] (Unity space) between Unity z0..z1. shear shifts the top y-edge in x (for stripes)."""
    bm = bmesh.new()
    def v(p, z):
        x, y = p
        return bm.verts.new(to_blender((x, y, z)))
    a = [v(p, z0) for p in pts]; b = [v(p, z1) for p in pts]
    n = len(pts)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new([a[i], a[j], b[j], b[i]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    me.materials.append(mat(material))
    for p in me.polygons:
        p.use_smooth = False
    return o


def stripe(name, cx, cy, w, h, z0, z1, mat_name, skew=0.10):
    pts = [(cx - w / 2, cy - h / 2), (cx + w / 2, cy - h / 2), (cx + w / 2 + skew, cy + h / 2), (cx - w / 2 + skew, cy + h / 2)]
    return prism(name, pts, z0, z1, mat_name)


def chevron(name, cx, cy, z0, z1, material):
    pts = [(cx - 0.2, cy + 0.1), (cx, cy - 0.02), (cx + 0.2, cy + 0.1), (cx + 0.2, cy), (cx, cy - 0.12), (cx - 0.2, cy)]
    return prism(name, pts, z0, z1, material)


def wall_parts(W, tag):
    body = box(tag + "_body", (W, 3.48, 0.5), (0, 0.4 + 1.74, 0), "M_Wall")
    skirt = box(tag + "_skirt", (W, 0.4, 0.54), (0, 0.2, 0), "M_Trim")
    cap = box(tag + "_cap", (W, 0.12, 0.56), (0, 3.94, 0), "M_Trim")
    for o in (body, skirt, cap):
        bv(o, 0.02)
    return body, skirt, cap


def groove_h(body, W):
    for s in (1, -1):
        cut(body, box("g", (W + 0.2, 0.02, 0.04), (0, 2.2, 0.25 * s), None))


def groove_v(body, x):
    for s in (1, -1):
        cut(body, box("g", (0.02, 3.2, 0.04), (x, 0.4 + 1.74, 0.25 * s), None))


def wedges(tag, ys, mat_name):
    out = []
    for s in (1, -1):
        for i, y in enumerate(ys):
            z0, z1 = (0.24, 0.27) if s > 0 else (-0.27, -0.24)
            out.append(chevron("%s_ch%d_%d" % (tag, s, i), 0, y, z0, z1, mat_name))
    return out


# ---------------------------------------------------------------- assets
def wall_2m():
    b, s, c = wall_parts(2.0, "W2")
    groove_h(b, 2.0)
    return join("SM_Wall_2m", [b, s, c])


def wall_4m():
    b, s, c = wall_parts(4.0, "W4")
    groove_h(b, 4.0); groove_v(b, 0.0)
    return join("SM_Wall_4m", [b, s, c])


def wall_door_4m():
    b, s, c = wall_parts(4.0, "D")
    groove_h(b, 4.0)
    for o in (b, s):  # opening is cut 2 cm oversize; the frame jambs hide the reveal (no coplanar faces)
        cut(o, box("c", (2.04, 3.12, 1.0), (0, 1.46, 0), None))
    parts = [b, s, c]
    for sx in (1, -1):
        j = box("jamb%d" % sx, (0.18, 3.0, 0.62), (1.09 * sx, 1.5, 0), "M_Trim"); bv(j, 0.02); parts.append(j)
    h = box("head", (2.36, 0.18, 0.62), (0, 3.09, 0), "M_Trim"); bv(h, 0.02); parts.append(h)
    for i in range(4):  # 4 hazard blocks + the trim head between them = 8 alternating blocks, both faces
        cx = -0.875 + i * 0.5 - 0.05
        parts.append(stripe("hz+%d" % i, cx, 3.09, 0.25, 0.14, 0.30, 0.325, "M_Hazard"))
        parts.append(stripe("hz-%d" % i, cx, 3.09, 0.25, 0.14, -0.325, -0.30, "M_Hazard"))
    for x in (-1, 0, 1):
        parts.append(cyl("lamp%d" % x, 0.15, 0.08, 'Z', (x, 3.4, 0.27), "M_Trim", 16))
    return join("SM_Wall_Door_4m", parts)


def lip_bars(x_half, y_bot, y_top, material="M_AccentLiquid"):
    """Frame lip around an opening, full depth 0.58, 1 cm overlapping the opening so no reveal faces are coplanar."""
    parts = []
    top = box("lip_t", (2 * x_half, 0.07, 0.58), (0, y_top - 0.035 + 0.0, 0), material)
    parts.append(top)
    return parts


def wall_slot_2m():
    b, s, c = wall_parts(2.0, "S")
    groove_h(b, 2.0)
    for o in (b, s):
        cut(o, box("c", (1.6, 0.8, 1.0), (0, 0.3, 0), None))
    parts = [b, s, c]
    top = box("lip_t", (1.72, 0.07, 0.58), (0, 0.725, 0), "M_AccentLiquid"); bv(top, 0.015, 1); parts.append(top)
    for sx in (1, -1):
        sb = box("lip_s%d" % sx, (0.07, 0.69, 0.58), (0.825 * sx, 0.345, 0), "M_AccentLiquid"); bv(sb, 0.015, 1); parts.append(sb)
    parts += wedges("sl", (1.0, 1.35, 1.7), "M_AccentLiquid")
    return join("SM_Wall_Slot_2m", parts)


def wall_vent_2m():
    b, s, c = wall_parts(2.0, "V")
    groove_h(b, 2.0)
    cut(b, box("c", (1.6, 1.2, 1.0), (0, 3.2, 0), None))
    parts = [b, s, c]
    for nm, yc in (("lip_t", 3.825), ("lip_b", 2.575)):
        p = box(nm, (1.72, 0.07, 0.58), (0, yc, 0), "M_AccentGas"); bv(p, 0.015, 1); parts.append(p)
    for sx in (1, -1):
        sb = box("lip_s%d" % sx, (0.07, 1.18, 0.58), (0.825 * sx, 3.2, 0), "M_AccentGas"); bv(sb, 0.015, 1); parts.append(sb)
    for i, yc in enumerate((3.72, 3.62)):
        f = box("fin%d" % i, (1.6, 0.03, 0.34), (0, yc, 0), "M_Trim")
        f.rotation_euler = (math.radians(28), 0, 0)
        _apply_xform(f)
        parts.append(f)
    return join("SM_Wall_Vent_2m", parts)


def wall_glass_2m():
    parts = []
    for nm, size, ctr in (("sill", (2.0, 0.4, 0.54), (0, 0.2, 0)),
                          ("toprail", (2.0, 0.12, 0.56), (0, 3.94, 0)),
                          ("midrail", (1.76, 0.12, 0.5), (0, 2.2, 0)),
                          ("postL", (0.12, 3.48, 0.5), (0.94, 2.14, 0)),
                          ("postR", (0.12, 3.48, 0.5), (-0.94, 2.14, 0))):
        o = box(nm, size, ctr, "M_Trim"); bv(o, 0.02); parts.append(o)
    parts.append(box("pane", (1.80, 3.50, 0.06), (0, 2.14, 0), "M_Glass"))
    return join("SM_Wall_Glass_2m", parts)


def pillar():
    parts = []
    base = box("base", (0.6, 0.12, 0.6), (0, 0.06, 0), "M_Trim"); bv(base, 0.03)
    body = box("body", (0.52, 3.83, 0.52), (0, 2.035, 0), "M_Trim"); bv(body, 0.04)
    capp = box("cap", (0.6, 0.10, 0.6), (0, 4.0, 0), "M_Trim"); bv(capp, 0.03)
    return join("SM_Pillar", [base, body, capp])


def tile(name, material, groove):
    t = box(name + "_t", (1.98, 0.1, 1.98), (0, -0.05, 0), material)
    zt = max(v.co.z for v in t.data.vertices)
    bevel_edges(t, 0.015, lambda e: not all(abs(v.co.z - (zt - 0.1)) < 1e-5 for v in e.verts))
    if groove:
        for size in ((1.98 + 0.1, 0.04, 0.02), (0.02, 0.04, 1.98 + 0.1)):
            cut(t, box("g", size, (0, 0.0, 0), None))
    return join(name, [t])


def tile_a():
    return tile("SM_Floor_Tile_A", "M_Floor", False)


def tile_b():
    return tile("SM_Floor_Tile_B", "M_FloorAlt", True)


def platform(name, S, n, pitch, blen):
    H = 2.5
    parts = []
    base = box("base", (S, 0.12, S), (0, 0.06, 0), "M_Trim"); bv(base, 0.03)
    body = box("body", (S - 0.08, H - 0.24, S - 0.08), (0, 0.12 + (H - 0.24) / 2, 0), "M_Trim"); bv(body, 0.03)
    slab = box("slab", (S, 0.10, S), (0, H - 0.07, 0), "M_Wall"); bv(slab, 0.03)
    parts += [base, body, slab]
    off = S / 2 - 0.10
    for i in range(n):
        c = (i - (n - 1) / 2) * pitch
        for sgn in (1, -1):
            for kind, (bx, bz, sx, sz) in (("x", (c, sgn * off, blen, 0.12)), ("z", (sgn * off, c, 0.12, blen))):
                bl = box("hz%s%d%d" % (kind, i, sgn), (sx, 0.04, sz), (bx, H - 0.02, bz), "M_Hazard")
                hidden_bottom(bl)
                parts.append(bl)
    return join(name, parts)


def pedestal():
    return platform("SM_Pedestal_2", 2.0, 3, 0.5, 0.25)


def loft():
    return platform("SM_Loft_35", 3.5, 4, 0.6, 0.3)


def plinth():
    b = box("pb", (0.6, 0.5, 0.6), (0, 0.25, 0), "M_Trim"); bv(b, 0.02)
    cut(b, box("pc", (0.44, 0.06, 0.44), (0, 0.5, 0), None))
    inlay = box("inlay", (0.44, 0.03, 0.44), (0, 0.485, 0), "M_AccentSolid")
    return join("SM_Plinth", [b, inlay])


# name, builder, size (W,H,D), tri budget, y-min expected, materials
ASSETS = [
    ("SM_Wall_2m", wall_2m, (2.0, 4.0, 0.5), 300),
    ("SM_Wall_4m", wall_4m, (4.0, 4.0, 0.5), 400),
    ("SM_Wall_Door_4m", wall_door_4m, (4.0, 4.0, 0.5), 900),
    ("SM_Wall_Slot_2m", wall_slot_2m, (2.0, 4.0, 0.5), 600),
    ("SM_Wall_Vent_2m", wall_vent_2m, (2.0, 4.0, 0.5), 700),
    ("SM_Wall_Glass_2m", wall_glass_2m, (2.0, 4.0, 0.5), 400),
    ("SM_Pillar", pillar, (0.6, 4.05, 0.6), 150),
    ("SM_Floor_Tile_A", tile_a, (1.98, 0.1, 1.98), 60),
    ("SM_Floor_Tile_B", tile_b, (1.98, 0.1, 1.98), 120),
    ("SM_Pedestal_2", pedestal, (2.0, 2.5, 2.0), 300),
    ("SM_Loft_35", loft, (3.5, 2.5, 3.5), 300),
    ("SM_Plinth", plinth, (0.6, 0.5, 0.6), 100),
]
ALLOWED = set(PALETTE)


def check(obj, size, budget):
    mn, mx = unity_bbox(obj)
    got = tuple(mx[i] - mn[i] for i in range(3))
    ok = abs(got[0] - size[0]) <= 0.01 and abs(got[1] - size[1]) <= 0.01 and size[2] - 0.01 <= got[2] <= max(0.66, size[2] + 0.01)
    if obj.name.startswith("SM_Floor"):
        ok = ok and abs(mx[1]) <= 0.01
    else:
        ok = ok and abs(mn[1]) <= 0.01
    ok = ok and abs((mn[0] + mx[0]) / 2) <= 0.01 and abs((mn[2] + mx[2]) / 2) <= 0.01
    tris = tri_count(obj)
    mats = [m.name for m in obj.data.materials if m]
    ok = ok and tris <= budget and all(m in ALLOWED for m in mats)
    return ok, got, tris, mats


def build_all(export_files=True):
    global SEG
    reset_scene()
    results, objs = [], []
    for name, fn, size, budget in ASSETS:
        for seg in (2, 1):
            SEG = seg
            before = set(bpy.data.objects)
            o = fn()
            ok, got, tris, mats = check(o, size, budget)
            if ok or seg == 1:
                break
            for x in set(bpy.data.objects) - before:
                bpy.data.objects.remove(x, do_unlink=True)
        path = export([o], "Structure/%s.fbx" % name) if export_files else ""
        results.append((name, ok, seg, tris, budget, tuple(round(g, 3) for g in got), mats))
        objs.append(o)
        print("%-18s ok=%s seg=%d tris=%d/%d bbox=%s mats=%s" % results[-1])
    assert all(r[1] for r in results), "assertions failed:" + chr(10).join(str(r) for r in results)
    return objs


def lay_out_row(objs):
    x = 0.0
    for o in objs:
        mn, mx = unity_bbox(o)
        w = mx[0] - mn[0]
        x += w / 2
        o.location = (x, 0, 0)  # Blender +X, so the row reads left to right on the sheet
        x += w / 2 + 1.0
    return x


def render_sheet(objs, out_path):
    total = lay_out_row(objs)
    sc = bpy.context.scene
    for n in ("T07_cam", "T07_sun", "T07_fill", "T07_tgt"):
        if n in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
    cd = bpy.data.cameras.new("T07_cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("T07_cam", cd); sc.collection.objects.link(cam)
    cx = total / 2
    # Blender x = -Unity x, so row occupies Blender x in [-total, 0]
    tgt = bpy.data.objects.new("T07_tgt", None); sc.collection.objects.link(tgt); tgt.location = (cx, 0, 0.6)
    cam.location = (cx - 10.0, -30.0, 24.0)
    tc = cam.constraints.new('TRACK_TO'); tc.target = tgt; tc.track_axis = 'TRACK_NEGATIVE_Z'; tc.up_axis = 'UP_Y'
    cd.ortho_scale = total * 1.12
    sc.camera = cam
    sd = bpy.data.lights.new("T07_sun", 'SUN'); sd.energy = 3.5
    sun = bpy.data.objects.new("T07_sun", sd); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    fd = bpy.data.lights.new("T07_fill", 'SUN'); fd.energy = 0.8; fd.color = (0.5, 0.65, 1.0)
    fill = bpy.data.objects.new("T07_fill", fd); sc.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(60), 0, math.radians(150))
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.use_nodes = True
    bg = next(n for n in sc.world.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs["Color"].default_value = (0.09, 0.11, 0.14, 1); bg.inputs["Strength"].default_value = 1.0
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            sc.render.engine = eng; break
        except TypeError:
            pass
    sc.render.resolution_x = 3600; sc.render.resolution_y = 1100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__" or True:
    objs = build_all(True)
