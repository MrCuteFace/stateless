# build_props.py - T12 props + signage kit (PLAN 5.4). Run in Blender via exec(open(path).read()).
# Authors in Unity coordinates through kit_common. Every asset asserts bbox (+-1 cm), tri budget, materials, names.
# Pivots (not fixed by PLAN, chosen here): Pipe_2m axis centre; Pipe_Elbow start-ring centre (tube runs +X then bends to +Y);
# Pipe_Bracket / WallLight / Signs: back plate at z = 0 (mounted on a wall, face toward +Z), centred in x and y;
# Console / Canister / Locker / Barrier / CableTray / HazardStripe: bottom centre of footprint.
# NOTE: viewed from +Z (the way a sign is read) Unity +X is on the viewer's LEFT. Layout code uses scr() = screen-right.
import sys, math, bpy, bmesh
KIT_DIR = "D:/Unity/Unity Code/Stateless/Tools/BlenderKit"
if KIT_DIR not in sys.path:
    sys.path.insert(0, KIT_DIR)
import importlib, kit_common
importlib.reload(kit_common)
from kit_common import *
from kit_common import _apply_xform, _select
from mathutils import Vector

SEG = 2


def bv(o, w, seg=None):
    return bevel(o, w, SEG if seg is None else seg)


def scr(x):           # screen-right coordinate (viewer at Unity +Z) -> Unity x
    return -x


def drop_faces(obj, pred):
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if pred(f)], context='FACES')
    bm.to_mesh(obj.data); bm.free()


def hidden_bottom(obj):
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


def _mkobj(name, bm, mats):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    for m in mats:
        me.materials.append(mat(m))
    return o


def _prism(name, a_pts, b_pts, material):
    bm = bmesh.new()
    a = [bm.verts.new(p) for p in a_pts]
    b = [bm.verts.new(p) for p in b_pts]
    n = len(a)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new([a[i], a[j], b[j], b[i]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces, ngon_method='EAR_CLIP')
    o = _mkobj(name, bm, [material])
    for p in o.data.polygons:
        p.use_smooth = False
    return o


def prism_z(name, pts_xy, z0, z1, material):
    """Extrude a 2D polygon given in Unity (x, y) between Unity z0..z1."""
    return _prism(name, [to_blender((x, y, z0)) for x, y in pts_xy], [to_blender((x, y, z1)) for x, y in pts_xy], material)


def prism_x(name, pts_zy, x0, x1, material):
    """Extrude a 2D polygon given in Unity (z, y) between Unity x0..x1."""
    return _prism(name, [to_blender((x0, y, z)) for z, y in pts_zy], [to_blender((x1, y, z)) for z, y in pts_zy], material)


def _axpt(axis, t, r, ph, piv):
    c, s = r * math.cos(ph), r * math.sin(ph)
    p = {'X': (t, c, s), 'Y': (c, t, s), 'Z': (c, s, t)}[axis]
    return (p[0] + piv[0], p[1] + piv[1], p[2] + piv[2])


def _axvec(axis, t, r, ph):
    c, s = math.cos(ph), math.sin(ph)
    return {'X': (t, r * c, r * s), 'Y': (r * c, t, r * s), 'Z': (r * c, r * s, t)}[axis]


def lathe(name, axis, prof, mats, segs, piv=(0, 0, 0)):
    """Revolve profile [(t, r), ...] about a Unity axis. mats[i] is the material of strip i. r == 0 gives an apex/fan."""
    uniq = []
    for m in mats:
        if m not in uniq:
            uniq.append(m)
    bm = bmesh.new()
    rings = []
    for t, r in prof:
        if r < 1e-9:
            rings.append([bm.verts.new(to_blender(_axpt(axis, t, 0, 0, piv)))])
        else:
            rings.append([bm.verts.new(to_blender(_axpt(axis, t, r, math.tau * k / segs, piv))) for k in range(segs)])
    pairs = []
    for i in range(len(prof) - 1):
        (t0, r0), (t1, r1) = prof[i], prof[i + 1]
        A, B = rings[i], rings[i + 1]
        for k in range(segs):
            k1 = (k + 1) % segs
            if len(A) == 1 and len(B) == 1:
                continue
            if len(A) == 1:
                vs = [A[0], B[k1], B[k]]
            elif len(B) == 1:
                vs = [A[k], A[k1], B[0]]
            else:
                vs = [A[k], A[k1], B[k1], B[k]]
            f = bm.faces.new(vs)
            f.material_index = uniq.index(mats[i])
            ph = math.tau * (k + 0.5) / segs
            # outward = right of travel in (t, r): (n_t, n_r) = (-dr, dt)
            ex = _axvec(axis, -(r1 - r0), (t1 - t0), ph)
            ex = Vector(to_blender(ex))
            pairs.append((f, ex))
    bm.normal_update()
    for f, ex in pairs:
        if f.normal.dot(ex) < 0:
            f.normal_flip()
    return _mkobj(name, bm, uniq)


def sweep(name, centres, tangents, up, radius, segs, material):
    """Open tube along a polyline of Unity points. up = a fixed Unity vector not parallel to the tangents."""
    bm = bmesh.new()
    rings, cens = [], []
    for c, t in zip(centres, tangents):
        t = Vector(t).normalized(); u = Vector(up)
        n = u.cross(t).normalized(); b = t.cross(n).normalized()
        ring = []
        for k in range(segs):
            ph = math.tau * k / segs
            p = Vector(c) + radius * (math.cos(ph) * n + math.sin(ph) * b)
            ring.append(bm.verts.new(to_blender(tuple(p))))
        rings.append(ring); cens.append(Vector(to_blender(c)))
    pairs = []
    for i in range(len(rings) - 1):
        for k in range(segs):
            k1 = (k + 1) % segs
            f = bm.faces.new([rings[i][k], rings[i][k1], rings[i + 1][k1], rings[i + 1][k]])
            cen = (rings[i][k].co + rings[i][k1].co + rings[i + 1][k1].co + rings[i + 1][k].co) / 4
            pairs.append((f, cen - (cens[i] + cens[i + 1]) / 2))
    bm.normal_update()
    for f, ex in pairs:
        if f.normal.dot(ex) < 0:
            f.normal_flip()
    return _mkobj(name, bm, [material])


def circle_pts(cx, cy, r, n=12, a0=0.0):
    return [(cx + r * math.cos(a0 + math.tau * k / n), cy + r * math.sin(a0 + math.tau * k / n)) for k in range(n)]


def rect_pts(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def sbox(name, sx0, sy0, sx1, sy1, z0, z1, material):
    """Screen-space rectangle prism: sx is screen-right (Unity x = -sx)."""
    return prism_z(name, [(scr(x), y) for x, y in rect_pts(sx0, sy0, sx1, sy1)], z0, z1, material)


def spoly(name, pts, z0, z1, material):
    return prism_z(name, [(scr(x), y) for x, y in pts], z0, z1, material)


def txt(name, text, height, max_w, sx, sy, zc, depth, material, res=2):
    """Blender built-in font -> mesh. Fitted to `height` (cap height of the string) and `max_w`; centre at screen (sx, sy), z centre zc."""
    bpy.ops.object.text_add()
    t = bpy.context.active_object
    t.data.body = text
    t.data.size = 1.0
    t.data.extrude = 0.0
    t.data.resolution_u = res
    t.data.align_x = 'CENTER'
    t.data.align_y = 'CENTER'
    bpy.context.view_layer.update()
    w0, h0 = t.dimensions.x, t.dimensions.y
    s = height / h0
    if w0 * s > max_w:
        s = max_w / w0
    t.data.size = s
    t.data.extrude = depth / 2.0
    t.name = name
    _select(t)
    bpy.ops.object.convert(target='MESH')
    o = bpy.context.active_object
    o.name = name; o.data.name = name
    o.rotation_euler = (1.5707963, 0, 0)       # face Blender -Y (= Unity +Z)
    _apply_xform(o)
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
    o.location = to_blender((scr(sx), sy, zc))
    _apply_xform(o)
    o.data.materials.clear(); o.data.materials.append(mat(material))
    return o


# ================================================================= props
def pipe2m():
    prof = [(-1.0, 0.1), (-0.94, 0.1), (-0.94, 0.085), (0.94, 0.085), (0.94, 0.1), (1.0, 0.1)]
    return [lathe("SM_Pipe_2m", 'X', prof, ["M_Trim", "M_Trim", "M_Metal", "M_Trim", "M_Trim"], 10)]


def pipe_elbow():
    R, r, N = 0.4, 0.085, 6
    cs, ts = [], []
    for i in range(N + 1):
        th = math.radians(90.0 * i / N)
        cs.append((R * math.sin(th), R - R * math.cos(th), 0.0))
        ts.append((math.cos(th), math.sin(th), 0.0))
    return [sweep("SM_Pipe_Elbow", cs, ts, (0, 0, 1), r, 12, "M_Metal")]


def pipe_bracket():
    # back plate on the wall (z 0..0.03) + a saddle block with a half-open clamp bore
    plate = box("pl", (0.3, 0.3, 0.03), (0, 0, 0.015), "M_Trim")
    strap = box("st", (0.3, 0.12, 0.1), (0, 0, 0.05), "M_Trim")
    bore = cyl("bore", 0.055, 0.5, 'X', (0, 0, 0.105), None, 8)
    cut(strap, bore)
    return [join("SM_Pipe_Bracket", [plate, strap])]


def cabletray():
    parts = [box("bot", (2.0, 0.02, 0.3), (0, 0.01, 0), "M_Trim"),
             box("sl", (2.0, 0.08, 0.02), (0, 0.04, 0.14), "M_Trim"),
             box("sr", (2.0, 0.08, 0.02), (0, 0.04, -0.14), "M_Trim")]
    for x in (-0.7, 0.7):
        parts.append(box("rung", (0.03, 0.012, 0.26), (x, 0.026, 0), "M_Metal"))
    for z in (-0.06, 0.0, 0.06):
        parts.append(cyl("cab", 0.016, 1.94, 'X', (0, 0.048, z), "M_Metal", 6))
    return [join("SM_CableTray_2m", parts)]


def walllight():
    h = box("h", (1.2, 0.15, 0.06), (0, 0, 0.03), "M_Trim"); bv(h, 0.012, 1)
    s = box("s", (1.1, 0.08, 0.03), (0, 0, 0.065), "M_LightWarm")
    return [join("SM_WallLight", [h, s])]


def console():
    plinth = box("pl", (1.1, 0.15, 0.5), (0, 0.075, 0), "M_Trim")
    wedge = prism_x("wd", [(0.3, 0.15), (0.3, 0.75), (-0.05, 0.85), (-0.3, 0.85), (-0.3, 0.15)], -0.6, 0.6, "M_Trim")
    bv(wedge, 0.018, 1)
    hous = prism_x("hs", [(-0.02, 0.85), (-0.3, 0.85), (-0.3, 1.1), (-0.18, 1.1)], -0.6, 0.6, "M_Trim")
    bv(hous, 0.018, 1)
    # screen: thin slab following the slanted front (direction (-0.16, 0.25) in (z, y)); normal (0.842, 0.539)
    n = (0.842, 0.539)
    def sp(t, side, off):
        z = -0.02 + (-0.16) * t; y = 0.85 + 0.25 * t
        return (z + n[0] * off, y + n[1] * off)
    scr_pts = [sp(0.12, 0, 0.0), sp(0.88, 0, 0.0), sp(0.88, 0, 0.012), sp(0.12, 0, 0.012)]
    screen = prism_x("sc", scr_pts, -0.5, 0.5, "M_Screen")
    deck = box("keys", (0.8, 0.035, 0.2), (0, 0.835, 0.14), "M_Metal"); bv(deck, 0.008, 1)
    parts = [plinth, wedge, hous, screen, deck]
    for x in (-0.38, 0.0, 0.38):
        parts.append(cyl("kn", 0.035, 0.03, 'Y', (x, 0.867, 0.2), "M_Metal", 8))
    return [join("SM_Console", parts)]


def canister():
    prof = [(0.0, 0.0), (0.0, 0.235), (0.02, 0.245), (0.55, 0.245), (0.55, 0.25), (0.63, 0.25), (0.63, 0.245), (0.78, 0.245),
            (0.86, 0.2), (0.92, 0.1), (0.92, 0.035), (0.97, 0.035), (0.97, 0.09), (1.0, 0.09), (1.0, 0.0)]
    mats = ["M_Metal"] * 14
    mats[0] = "M_Trim"; mats[4] = "M_AccentGas"; mats[5] = "M_Metal"
    # strip 3 = r .245 -> .25 step, 4 = band outer, 5 = step back; rewrite explicitly
    prof = prof[1:]
    mats = ["M_Metal", "M_Metal"] + ["M_AccentGas"] * 3 + ["M_Metal"] * 4 + ["M_Metal"] + ["M_Trim"] * 3
    return [lathe("SM_Canister", 'Y', prof, mats, 12)]


def locker():
    body = box("b", (0.8, 2.0, 0.46), (0, 1.0, -0.02), "M_Trim"); bv(body, 0.02, 1)
    parts = [body]
    for sx in (-0.2, 0.2):
        d = box("d", (0.37, 1.9, 0.05), (sx, 1.0, 0.215), "M_Wall"); bv(d, 0.01, 1)
        parts.append(d)
        for k in range(3):
            parts.append(box("v", (0.2, 0.025, 0.006), (sx, 1.75 - k * 0.07, 0.247), "M_Trim"))
        parts.append(box("hd", (0.03, 0.18, 0.012), (-0.04 if sx < 0 else 0.04, 1.0, 0.244), "M_Trim"))
    return [join("SM_Locker", parts)]


def barrier():
    parts = [box("p1", (0.1, 0.9, 0.1), (0.7, 0.45, 0), "M_Trim"), box("p2", (0.1, 0.9, 0.1), (-0.7, 0.45, 0), "M_Trim")]
    L = 1.3 / 8
    for i in range(8):
        parts.append(box("r", (L, 0.3, 0.06), (-0.65 + L * (i + 0.5), 0.65, 0), "M_Hazard" if i % 2 == 0 else "M_Trim"))
    return [join("SM_Barrier", parts)]


def hazardstripe():
    H = 0.005
    bm = bmesh.new()
    mats = ["M_Hazard", "M_Trim"]
    for i in range(8):
        x0 = -1.0 + 0.25 * i
        pts = [to_blender((x0, H, -0.1)), to_blender((x0 + 0.25, H, -0.1)), to_blender((x0 + 0.25, H, 0.1)), to_blender((x0, H, 0.1))]
        f = bm.faces.new([bm.verts.new(p) for p in pts]); f.material_index = i % 2
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    # thin Trim skirt so the strip has a real 5 mm height
    for (a, b) in [((-1, -0.1), (1, -0.1)), ((1, 0.1), (-1, 0.1)), ((-1, 0.1), (-1, -0.1)), ((1, -0.1), (1, 0.1))]:
        vs = [bm.verts.new(to_blender((a[0], 0, a[1]))), bm.verts.new(to_blender((b[0], 0, b[1]))),
              bm.verts.new(to_blender((b[0], H, b[1]))), bm.verts.new(to_blender((a[0], H, a[1])))]
        f = bm.faces.new(vs); f.material_index = 1
    bm.normal_update()
    o = _mkobj("SM_HazardStripe_2m", bm, mats)
    return [o]


# ================================================================= signs
PLATE_Z = 0.03


def plate(w, h, bw=0.008):
    p = box("plate", (w, h, PLATE_Z), (0, 0, PLATE_Z / 2), "M_Trim")
    bv(p, bw, 1)
    return p


def frame_bars(w, h, inset, th, z0, z1, material):
    x0, x1, y0, y1 = -w / 2 + inset, w / 2 - inset, -h / 2 + inset, h / 2 - inset
    return [sbox("f", x0, y1 - th, x1, y1, z0, z1, material), sbox("f", x0, y0, x1, y0 + th, z0, z1, material),
            sbox("f", x0, y0 + th, x0 + th, y1 - th, z0, z1, material), sbox("f", x1 - th, y0 + th, x1, y1 - th, z0, z1, material)]


def icon_weight(cx, cy, mat_):
    s = lambda pts: [(cx + x, cy + y) for x, y in pts]
    return [spoly("w", s([(-0.14, -0.15), (0.14, -0.15), (0.095, 0.05), (-0.095, 0.05)]), 0.03, 0.05, mat_),
            spoly("w", s(rect_pts(-0.075, 0.05, -0.04, 0.17)), 0.03, 0.05, mat_),
            spoly("w", s(rect_pts(0.04, 0.05, 0.075, 0.17)), 0.03, 0.05, mat_),
            spoly("w", s(rect_pts(-0.075, 0.135, 0.075, 0.17)), 0.03, 0.05, mat_)]


def icon_drop(cx, cy, mat_):
    c, r, T = (0.0, -0.05), 0.115, (0.0, 0.2)
    d = math.hypot(T[0] - c[0], T[1] - c[1])
    beta = math.acos(r / d)
    a_start = math.pi / 2 - beta
    a_end = math.pi / 2 + beta - math.tau
    pts = [T]
    N = 14
    for k in range(N + 1):
        a = a_start + (a_end - a_start) * k / N
        pts.append((c[0] + r * math.cos(a), c[1] + r * math.sin(a)))
    return [spoly("d", [(cx + x, cy + y) for x, y in pts], 0.03, 0.05, mat_)]


def icon_cloud(cx, cy, mat_):
    out = []
    for (x, y, r) in [(-0.085, -0.05, 0.075), (0.0, 0.01, 0.1), (0.085, -0.05, 0.075)]:
        out.append(spoly("c", [(cx + px, cy + py) for px, py in circle_pts(x, y, r, 12)], 0.03, 0.05, mat_))
    out.append(spoly("c", [(cx + x, cy + y) for x, y in rect_pts(-0.085, -0.125, 0.085, -0.04)], 0.03, 0.05, mat_))
    return out


def sign_num(name, num, accent, icon):
    parts = [plate(0.8, 0.8)] + frame_bars(0.8, 0.8, 0.045, 0.022, PLATE_Z, 0.04, accent)
    parts.append(txt("n", num, 0.45, 0.3, -0.2, 0.0, 0.04, 0.02, accent, 3))
    parts += icon(0.18, 0.0, accent)
    return [join(name, parts)]


def tri_up(cx, cy, hw, hh, mat_):
    return spoly("tri", [(cx - hw, cy - hh), (cx + hw, cy - hh), (cx, cy + hh)], 0.03, 0.05, mat_)


def sign_space():
    parts = [plate(1.2, 0.4)]
    parts.append(txt("t", "SPACE", 0.16, 0.7, -0.12, 0.0, 0.04, 0.02, "M_Wall", 3))
    parts.append(tri_up(0.43, 0.0, 0.1, 0.095, "M_Wall"))
    return [join("SM_Sign_Space", parts)]


def sign_key(name, key, label):
    parts = [plate(1.2, 0.4)]
    parts.append(sbox("cap", -0.57, -0.12, -0.33, 0.12, PLATE_Z, 0.04, "M_Wall"))
    parts.append(txt("k", key, 0.15, 0.2, -0.45, 0.0, 0.045, 0.01, "M_Trim", 3))
    t = txt("t", label, 0.14, 0.78, 0.15, 0.0, 0.04, 0.02, "M_Wall", 1)
    t.location.x += -0.25 - (t.location.x + min(v.co.x for v in t.data.vertices))
    parts.append(t)
    return [join(name, parts)]


def sign_wingb():
    parts = [plate(2.4, 0.6)] + frame_bars(2.4, 0.6, 0.05, 0.02, PLATE_Z, 0.04, "M_Wall")
    parts.append(txt("t", "WING B", 0.27, 1.3, 0.0, 0.0, 0.04, 0.02, "M_Wall", 3))
    for sx in (-1.0, 0.85):     # forward chevrons
        for dx in (0.0, 0.16):
            x = sx + dx
            parts.append(spoly("ch", [(x - 0.05, -0.12), (x, -0.12), (x + 0.07, 0.0), (x, 0.12), (x - 0.05, 0.12), (x + 0.02, 0.0)], 0.03, 0.04, "M_Wall"))
    return [join("SM_Sign_WingB", parts)]


# name, builder, expected Unity bbox (min, max), tri budget, expected object names, export folder
ASSETS = [
    ("SM_Pipe_2m", pipe2m, ((-1, -0.1, -0.1), (1, 0.1, 0.1)), 100, ["SM_Pipe_2m"], "Props"),
    ("SM_Pipe_Elbow", pipe_elbow, ((0, -0.085, -0.085), (0.485, 0.4, 0.085)), 200, ["SM_Pipe_Elbow"], "Props"),
    ("SM_Pipe_Bracket", pipe_bracket, ((-0.15, -0.15, 0), (0.15, 0.15, 0.1)), 60, ["SM_Pipe_Bracket"], "Props"),
    ("SM_CableTray_2m", cabletray, ((-1, 0, -0.15), (1, 0.08, 0.15)), 150, ["SM_CableTray_2m"], "Props"),
    ("SM_WallLight", walllight, ((-0.6, -0.075, 0), (0.6, 0.075, 0.08)), 80, ["SM_WallLight"], "Props"),
    ("SM_Console", console, ((-0.6, 0, -0.3), (0.6, 1.1, 0.3)), 400, ["SM_Console"], "Props"),
    ("SM_Canister", canister, ((-0.25, 0, -0.25), (0.25, 1.0, 0.25)), 300, ["SM_Canister"], "Props"),
    ("SM_Locker", locker, ((-0.4, 0, -0.25), (0.4, 2.0, 0.25)), 250, ["SM_Locker"], "Props"),
    ("SM_Barrier", barrier, ((-0.75, 0, -0.05), (0.75, 0.9, 0.05)), 150, ["SM_Barrier"], "Props"),
    ("SM_HazardStripe_2m", hazardstripe, ((-1, 0, -0.1), (1, 0.005, 0.1)), 40, ["SM_HazardStripe_2m"], "Props"),
    ("SM_Sign_1", lambda: sign_num("SM_Sign_1", "1", "M_AccentSolid", icon_weight), ((-0.4, -0.4, 0), (0.4, 0.4, 0.05)), 500, ["SM_Sign_1"], "Props"),
    ("SM_Sign_2", lambda: sign_num("SM_Sign_2", "2", "M_AccentLiquid", icon_drop), ((-0.4, -0.4, 0), (0.4, 0.4, 0.05)), 500, ["SM_Sign_2"], "Props"),
    ("SM_Sign_3", lambda: sign_num("SM_Sign_3", "3", "M_AccentGas", icon_cloud), ((-0.4, -0.4, 0), (0.4, 0.4, 0.05)), 500, ["SM_Sign_3"], "Props"),
    ("SM_Sign_Space", sign_space, ((-0.6, -0.2, 0), (0.6, 0.2, 0.05)), 600, ["SM_Sign_Space"], "Props"),
    ("SM_Sign_E", lambda: sign_key("SM_Sign_E", "E", "PICK UP"), ((-0.6, -0.2, 0), (0.6, 0.2, 0.05)), 600, ["SM_Sign_E"], "Props"),
    ("SM_Sign_Q", lambda: sign_key("SM_Sign_Q", "Q", "USE"), ((-0.6, -0.2, 0), (0.6, 0.2, 0.05)), 600, ["SM_Sign_Q"], "Props"),
    ("SM_Sign_R", lambda: sign_key("SM_Sign_R", "R", "RESET ROOM"), ((-0.6, -0.2, 0), (0.6, 0.2, 0.05)), 600, ["SM_Sign_R"], "Props"),
    ("SM_Sign_WingB", sign_wingb, ((-1.2, -0.3, 0), (1.2, 0.3, 0.05)), 600, ["SM_Sign_WingB"], "Props"),
]
ALLOWED = set(PALETTE)


def union_bbox(objs):
    mn = [1e9] * 3; mx = [-1e9] * 3
    for o in objs:
        a, b = unity_bbox(o)
        for i in range(3):
            mn[i] = min(mn[i], a[i]); mx[i] = max(mx[i], b[i])
    return mn, mx


def check(objs, bbox, budget, names):
    mn, mx = union_bbox(objs)
    ok = all(abs(mn[i] - bbox[0][i]) <= 0.011 and abs(mx[i] - bbox[1][i]) <= 0.011 for i in range(3))
    tris = sum(tri_count(o) for o in objs)
    mats = sorted({m.name for o in objs for m in o.data.materials if m})
    ok_names = [o.name for o in objs] == names
    ok = ok and tris <= budget and all(m in ALLOWED for m in mats) and ok_names
    return ok, (tuple(round(v, 3) for v in mn), tuple(round(v, 3) for v in mx)), tris, mats


def build_all(export_files=True, only=None):
    global SEG
    reset_scene()
    results, sets = [], []
    for name, fn, bbox, budget, names, folder in ASSETS:
        if only and name not in only:
            continue
        before = set(bpy.data.objects)
        objs = fn()
        for o in objs:
            shade(o)
        ok, got, tris, mats = check(objs, bbox, budget, names)
        if export_files:
            export(objs, "%s/%s.fbx" % (folder, name))
        for o in objs:
            o.name = name + "__" + o.name
        results.append((name, ok, tris, budget, got, mats))
        sets.append((name, objs))
        print("%-20s ok=%s tris=%d/%d bbox=%s mats=%s" % results[-1])
    bad = [r for r in results if not r[1]]
    assert not bad, "assertions failed:\n" + "\n".join(str(r) for r in bad)
    return sets


# ================================================================= contact sheet
def _clear_stage():
    for n in list(bpy.data.objects.keys()):
        if n.startswith("T12_"):
            bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)


def _stage(cam_loc, look_at, ortho, rot=None, floor=None, backdrop=None):
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("T12_cam"); cd.type = 'ORTHO'; cd.ortho_scale = ortho; cd.clip_end = 200
    cam = bpy.data.objects.new("T12_cam", cd); sc.collection.objects.link(cam)
    cam.location = cam_loc
    if rot is None:
        tgt = bpy.data.objects.new("T12_tgt", None); sc.collection.objects.link(tgt); tgt.location = look_at
        tc = cam.constraints.new('TRACK_TO'); tc.target = tgt; tc.track_axis = 'TRACK_NEGATIVE_Z'; tc.up_axis = 'UP_Y'
    else:
        cam.rotation_euler = rot
    sc.camera = cam
    if floor:
        bmf = bmesh.new(); bmesh.ops.create_cube(bmf, size=1.0)
        fb = bpy.data.meshes.new("T12_floor"); bmf.to_mesh(fb); bmf.free()
        fl = bpy.data.objects.new("T12_floor", fb); sc.collection.objects.link(fl)
        fl.scale = floor[0]; fl.location = floor[1]
        fb.materials.append(mat("M_Floor"))
    if backdrop:
        bmf = bmesh.new(); bmesh.ops.create_cube(bmf, size=1.0)
        bb = bpy.data.meshes.new("T12_wall"); bmf.to_mesh(bb); bmf.free()
        bw = bpy.data.objects.new("T12_wall", bb); sc.collection.objects.link(bw)
        bw.scale = backdrop[0]; bw.location = backdrop[1]
        bb.materials.append(mat("M_Wall"))
    sd = bpy.data.lights.new("T12_sun", 'SUN'); sd.energy = 3.5
    sun = bpy.data.objects.new("T12_sun", sd); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    fd = bpy.data.lights.new("T12_fill", 'SUN'); fd.energy = 0.8; fd.color = (0.5, 0.65, 1.0)
    fill = bpy.data.objects.new("T12_fill", fd); sc.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(60), 0, math.radians(150))
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.use_nodes = True
    bg = next(n for n in sc.world.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs["Color"].default_value = (0.05, 0.06, 0.08, 1); bg.inputs["Strength"].default_value = 1.0
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            sc.render.engine = eng; break
        except TypeError:
            pass
    sc.render.image_settings.file_format = 'PNG'


LIFT = {"SM_Pipe_2m": 0.1, "SM_Pipe_Elbow": 0.1, "SM_Pipe_Bracket": 0.15, "SM_WallLight": 0.075}


def render_props(sets, out_path, cols=5, cell=2.4):
    _clear_stage()
    for o in bpy.data.objects: o.hide_render = o.name.startswith("SM_Sign")
    sc = bpy.context.scene
    rows = (len(sets) + cols - 1) // cols
    rs = cell * 1.15
    for i, (name, objs) in enumerate(sets):
        r, c = divmod(i, cols)
        ux, uz = c * cell, -r * rs
        for o in objs:
            o.location = Vector((-ux, -uz, LIFT.get(name, 0.0)))
    W = cols * cell
    cx, cy = -(cols - 1) * cell / 2, (rows - 1) * rs / 2
    _stage((cx - 10, cy - 24, 20), (cx, cy, 0.5), W * 1.08, floor=((W + 1, rows * rs + 1, 0.2), (cx, cy, -0.102)))
    sc.render.resolution_x = 3600; sc.render.resolution_y = 1500
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)


def render_signs(sets, out_path):
    _clear_stage()
    for o in bpy.data.objects:
        o.hide_render = not o.name.startswith("SM_Sign")
    sc = bpy.context.scene
    layout = {   # name: (screen-right x, y centre) in metres
        "SM_Sign_1": (-2.2, 0.8), "SM_Sign_2": (-1.2, 0.8), "SM_Sign_3": (-0.2, 0.8), "SM_Sign_WingB": (1.7, 0.8),
        "SM_Sign_Space": (-2.3, -0.35), "SM_Sign_E": (-0.9, -0.35), "SM_Sign_Q": (0.5, -0.35), "SM_Sign_R": (1.9, -0.35)}
    for name, objs in sets:
        if name in layout:
            x, y = layout[name]
            for o in objs:
                o.location = Vector((x, 0, y))     # Blender +X = screen right for the front camera
    _stage((0.0, -20, 0.2), None, 6.4, rot=(1.5707963, 0, 0), backdrop=((8.0, 0.1, 3.0), (0, 0.06, 0.2)))
    sc.render.resolution_x = 3600; sc.render.resolution_y = int(3600 * 2.45 / 6.4)
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)


def make_sheet(sets, out_path):
    import numpy as np, tempfile, os
    tmp = bpy.app.tempdir or tempfile.gettempdir()
    a, b = os.path.join(tmp, "t12_props.png"), os.path.join(tmp, "t12_signs.png")
    render_props([s for s in sets if "Sign" not in s[0]], a)
    render_signs([s for s in sets if "Sign" in s[0]], b)
    ia, ib = bpy.data.images.load(a), bpy.data.images.load(b)
    w = ia.size[0]
    pa = np.array(ia.pixels[:]).reshape(ia.size[1], w, 4)
    pb = np.array(ib.pixels[:]).reshape(ib.size[1], w, 4)
    out = np.concatenate([pb, pa], axis=0)          # image rows are bottom-up: signs below props
    img = bpy.data.images.new("T12_sheet", width=w, height=out.shape[0], alpha=True)
    img.pixels = out.ravel().tolist()
    img.filepath_raw = out_path; img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(ia); bpy.data.images.remove(ib)


SHEET_PATH = "D:/Unity/Unity Code/Stateless/Screenshots/WingA/T12_props_blender.png"
if __name__ == "__main__" or True:
    SETS = build_all(True)
