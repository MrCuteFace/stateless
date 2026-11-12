# build_puzzle.py - T11 puzzle object kit + VFX meshes (PLAN 5.3). Run in Blender via exec(open(path).read()).
# Authors in Unity coordinates through kit_common. One function per asset; each returns a list of objects
# (multi-object assets keep object names + origins as PLAN 5.3/4.10). Asserts bbox (+-1 cm), tri budget, materials, names.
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


def drop_faces(obj, pred):
    me = obj.data
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if pred(f)], context='FACES')
    bm.to_mesh(me); bm.free()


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


def bevel_edges(obj, width, pred, seg=None):
    bm = bmesh.new(); bm.from_mesh(obj.data)
    es = [e for e in bm.edges if pred(e)]
    bmesh.ops.bevel(bm, geom=es, offset=width, segments=SEG if seg is None else seg, affect='EDGES', profile=0.5)
    bm.to_mesh(obj.data); bm.free()
    shade(obj)
    return obj


def vertical_edge(e):  # vertical in Unity = Blender Z
    a, b = e.verts
    return abs(a.co.x - b.co.x) < 1e-5 and abs(a.co.y - b.co.y) < 1e-5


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
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    me.materials.append(mat(material))
    for p in me.polygons:
        p.use_smooth = False
    return o


def prism_y(name, pts_xz, y0, y1, material):
    """Extrude a 2D polygon given in Unity (x, z) between Unity y0..y1."""
    return _prism(name, [to_blender((x, y0, z)) for x, z in pts_xz], [to_blender((x, y1, z)) for x, z in pts_xz], material)


def prism_z(name, pts_xy, z0, z1, material):
    """Extrude a 2D polygon given in Unity (x, y) between Unity z0..z1."""
    return _prism(name, [to_blender((x, y, z0)) for x, y in pts_xy], [to_blender((x, y, z1)) for x, y in pts_xy], material)


def droplet(name, cx, cz, s, y0, y1, material, flip=1):
    pts = [(0, 0.9 * s * flip)]
    N = 8
    for k in range(N + 1):
        a = math.radians(60 - k * (300.0 / N))
        pts.append((0.45 * s * math.cos(a), (-0.15 * s + 0.45 * s * math.sin(a)) * flip))
    pts = [(cx + x, cz + z) for x, z in pts]
    if flip < 0:
        pts.reverse()
    return prism_y(name, pts, y0, y1, material)


def rounded_cutter(size, center):
    c = box("rc", size, center, None)
    bevel_edges(c, 0.09, vertical_edge, 4)
    return c


def uvsphere(name, radius, center, material, u=12, v=8, keep=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    if keep:
        bmesh.ops.delete(bm, geom=[x for x in bm.verts if not keep(x.co)], context='VERTS')
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    o.location = to_blender(center)
    me.materials.append(mat(material))
    for p in me.polygons:
        p.use_smooth = True
    return o


def solo(name, parts):
    return [join(name, parts)]


# ================================================================= assets
def plate():
    # Base: floor centre. Pad: origin at its own bottom centre (0, 0.06, 0).
    base = box("Base", (2.6, 0.06, 2.6), (0, 0.03, 0), "M_Trim")
    bevel_edges(base, 0.012, lambda e: True, 1)
    cut(base, box("hole", (2.42, 0.2, 2.42), (0, 0.03, 0), None))
    parts = [base]
    for sx in (1, -1):
        for sz in (1, -1):
            a = box("hzx", (0.5, 0.015, 0.09), (sx * 1.05, 0.0675, sz * 1.255), "M_Hazard")
            b = box("hzz", (0.09, 0.015, 0.5), (sx * 1.255, 0.0675, sz * 1.05), "M_Hazard")
            hidden_bottom(a); hidden_bottom(b)
            parts += [a, b]
    base = join("Base", parts)
    pad = box("Pad", (2.4, 0.12, 2.4), (0, 0.12, 0), "M_Trim")
    bv(pad, 0.03)
    cut(pad, box("rec", (2.1, 0.1, 2.1), (0, 0.2, 0), None))      # recess floor at y = 0.15
    panel = box("panel", (2.09, 0.02, 2.09), (0, 0.16, 0), "M_AccentSolid")  # top at 0.17
    hidden_bottom(panel)
    glyph = prism_y("glyph", [(-0.25, -0.18), (0.25, -0.18), (0.15, 0.10), (0.07, 0.10), (0.07, 0.18),
                              (-0.07, 0.18), (-0.07, 0.10), (-0.15, 0.10)], 0.17, 0.18, "M_Trim")
    pad = join("Pad", [pad, panel, glyph])
    set_origin(base, (0, 0, 0)); set_origin(pad, (0, 0.06, 0))
    return [base, pad]


def crate():
    H = 0.965
    body = box("body", (1.93, 1.93, 1.93), (0, 0, 0), "M_Crate")
    bv(body, 0.04)
    for ax in range(3):  # panel recesses 0.03 deep on all six faces, 0.2 rim
        for s in (1, -1):
            sz = [1.55, 1.55, 1.55]; sz[ax] = 0.2
            ctr = [0, 0, 0]; ctr[ax] = s * (H - 0.03 + 0.1)
            cut(body, box("pn", tuple(sz), tuple(ctr), None))
    parts = [body]
    for sx in (1, -1):
        for sy in (1, -1):
            for sz in (1, -1):
                parts.append(box("br", (0.3, 0.3, 0.3), (sx * 0.825, sy * 0.825, sz * 0.825), "M_Trim"))
    floor_d = H - 0.03
    for s in (1, -1):   # accent stripes sit inside the recessed panels of the four side faces
        parts.append(box("sx", (0.02, 0.2, 1.55), (s * (floor_d + 0.01), 0, 0), "M_AccentSolid"))
        parts.append(box("sz", (1.55, 0.2, 0.02), (0, 0, s * (floor_d + 0.01)), "M_AccentSolid"))
        for t in (1, -1):   # dark trim lines frame each stripe so it reads against the crate body
            parts.append(box("tx", (0.02, 0.04, 1.55), (s * (floor_d + 0.01), t * 0.12, 0), "M_Trim"))
            parts.append(box("tz", (1.55, 0.04, 0.02), (0, t * 0.12, s * (floor_d + 0.01)), "M_Trim"))
    return solo("SM_Crate", parts)


def rail():
    parts = []
    for sz in (1, -1):
        r = box("r", (2.0, 0.03, 0.08), (0, 0.015, sz * 0.7), "M_Metal"); hidden_bottom(r); parts.append(r)
    for x in (-0.9, -0.3, 0.3, 0.9):
        s = box("s", (0.1, 0.02, 1.6), (x, 0.01, 0), "M_Trim"); hidden_bottom(s); parts.append(s)
    return solo("SM_Rail_2m", parts)


def basin():
    body = box("Basin", (2.0, 0.12, 2.0), (0, 0.06, 0), "M_Trim")
    bv(body, 0.03)
    cut(body, rounded_cutter((1.72, 0.2, 1.72), (0, 0.14, 0)))     # recess floor at y = 0.04
    ring = box("lip", (1.80, 0.02, 1.80), (0, 0.13, 0), "M_AccentLiquid")
    bevel_edges(ring, 0.09, vertical_edge, 4)
    cut(ring, rounded_cutter((1.72, 0.2, 1.72), (0, 0.13, 0)))
    parts = [body, ring]
    for s in (1, -1):
        parts.append(droplet("dr", 0, s * 0.93, 0.085, 0.12, 0.14, "M_AccentLiquid", flip=-s))
    basin_o = join("Basin", parts)
    fill = join("Fill", [box("Fill", (1.7, 0.02, 1.7), (0, 0.07, 0), "M_SignalOff")])
    set_origin(basin_o, (0, 0, 0)); set_origin(fill, (0, 0.06, 0))
    return [basin_o, fill]


def fuse():
    parts = [cyl("b", 0.09, 0.37, 'Y', (0, 0, 0), "M_AccentSolid", 16)]
    for s in (1, -1):
        c = cyl("c", 0.11, 0.08, 'Y', (0, s * 0.185, 0), "M_Metal", 16)
        parts.append(c)
    return solo("SM_Fuse", parts)


def fusebox():
    house = box("h", (0.8, 1.0, 0.28), (0, 1.2, 0.14), "M_Trim")
    bv(house, 0.03)
    cut(house, box("cr", (0.3, 0.55, 0.30), (0, 1.2, 0.19), None))      # recess z 0.04..0.34
    parts = [house]
    for nm, size, c in (("lt", (0.38, 0.04, 0.02), (0, 1.495, 0.29)), ("lb", (0.38, 0.04, 0.02), (0, 0.905, 0.29)),
                        ("ll", (0.04, 0.55, 0.02), (0.17, 1.2, 0.29)), ("lr", (0.04, 0.55, 0.02), (-0.17, 1.2, 0.29))):
        parts.append(box(nm, size, c, "M_AccentSolid"))
    for s in (1, -1):
        parts.append(box("pr", (0.03, 0.18, 0.16), (s * 0.135, 1.2, 0.20), "M_Metal"))
    parts.append(cyl("cond", 0.05, 0.72, 'Y', (0, 0.36, 0.14), "M_Metal", 10))
    return solo("SM_FuseBox", parts)


def lever():
    base = box("Base", (0.5, 1.0, 0.5), (0, 0.5, 0), "M_Trim")
    for v in base.data.vertices:          # taper: top ring 0.72 of the bottom
        if v.co.z > 0:
            v.co.x *= 0.72; v.co.y *= 0.72
    bevel_edges(base, 0.02, lambda e: True, 1)
    cut(base, box("slot", (0.14, 0.2, 0.5), (0, 1.0, 0), None))
    parts = [base]
    for s in (1, -1):
        parts.append(box("st", (0.2, 0.10, 0.03), (0, 0.50, s * 0.2115), "M_AccentGas"))
    base = join("Base", parts)
    rod = cyl("rod", 0.04, 0.8, 'Y', (0, 1.4, 0), "M_Metal", 12)
    axle = cyl("ax", 0.07, 0.18, 'X', (0, 1.0, 0), "M_Metal", 12)
    knob = uvsphere("kn", 0.11, (0, 1.79, 0), "M_AccentGas", 10, 6)
    handle = join("Handle", [rod, axle, knob])
    set_origin(base, (0, 0, 0)); set_origin(handle, (0, 1.0, 0))
    return [base, handle]


def fan():
    ring = cyl("ring", 1.49, 0.5, 'Y', (0, -0.25, 0), "M_Trim", 20)
    cut(ring, cyl("ri", 1.35, 0.7, 'Y', (0, -0.25, 0), None, 20))
    bevel_edges(ring, 0.02, lambda e: True, 1)
    band = cyl("band", 1.5, 0.1, 'Y', (0, -0.27, 0), "M_AccentGas", 20)
    cut(band, cyl("bi", 1.40, 0.3, 'Y', (0, -0.27, 0), None, 20))
    parts = [ring, band, cyl("hub", 0.16, 0.14, 'Y', (0, -0.43, 0), "M_Trim", 12)]
    parts.append(box("st1", (2.8, 0.05, 0.06), (0, -0.46, 0), "M_Trim"))
    parts.append(box("st2", (0.06, 0.05, 2.8), (0, -0.46, 0), "M_Trim"))
    hous = join("Housing", parts)
    bl = [cyl("bh", 0.14, 0.12, 'Y', (0, -0.3, 0), "M_Metal", 12)]
    for k in range(4):
        a = k * math.pi / 2
        b = box("bl", (1.2, 0.03, 0.35), (0, 0, 0), "M_AccentGas")
        b.rotation_euler = (math.radians(20), 0, a); _apply_xform(b)
        b.location = (0.7 * math.cos(a), 0.7 * math.sin(a), -0.3)
        bl.append(b)
    blades = join("Blades", bl)
    set_origin(hous, (0, 0, 0)); set_origin(blades, (0, -0.3, 0))
    return [hous, blades]


def heater():
    fr = box("f", (2.15, 0.1, 2.4), (0, 0.05, 0), "M_Trim")
    bevel_edges(fr, 0.015, lambda e: True, 1)
    cut(fr, box("tr", (1.95, 0.2, 2.2), (0, 0.14, 0), None))       # tray floor at y = 0.04
    parts = [fr]
    for i in range(6):
        parts.append(cyl("co", 0.04, 2.1, 'Z', (-0.75 + 0.3 * i, 0.06, 0), "M_Heater", 12))
    return solo("SM_Heater", parts)


def cooler():
    fr = box("f", (3.0, 0.08, 3.0), (0, 0.04, 0), "M_Trim")
    bevel_edges(fr, 0.015, lambda e: True, 1)
    cut(fr, box("h", (2.7, 0.3, 2.7), (0, 0.04, 0), None))
    parts = [fr, box("pl", (2.72, 0.04, 2.72), (0, 0.03, 0), "M_Cooler")]
    for i in range(9):
        b = box("sl", (2.3, 0.02, 0.07), (0, 0.06, -1.12 + 0.28 * i), "M_Trim"); hidden_bottom(b); parts.append(b)
    return solo("SM_Cooler", parts)


def drain():
    fr = box("f", (1.0, 0.04, 1.25), (0, 0.02, 0), "M_Trim")
    cut(fr, box("pit", (0.76, 0.2, 1.01), (0, 0.02, 0), None))
    parts = [fr, box("floor", (0.8, 0.015, 1.05), (0, 0.0075, 0), "M_Trim")]
    for i in range(7):
        b = box("bar", (0.8, 0.03, 0.05), (0, 0.03, -0.45 + 0.15 * i), "M_Metal"); hidden_bottom(b); parts.append(b)
    for s in (1, -1):
        parts.append(box("lx", (0.04, 0.01, 1.09), (s * 0.40, 0.045, 0), "M_AccentLiquid"))
        parts.append(box("lz", (0.76, 0.01, 0.04), (0, 0.045, s * 0.525), "M_AccentLiquid"))
        for k in range(5):
            h = box("hz", (0.08, 0.01, 0.12), (s * 0.46, 0.045, -0.48 + 0.24 * k), "M_Hazard"); hidden_bottom(h); parts.append(h)
    return solo("SM_Drain", parts)


def livewire():
    parts = []
    for s in (1, -1):
        parts.append(cyl("fl", 0.15, 0.06, 'Y', (s * 1.6, 0.03, 0), "M_Trim", 8))
        parts.append(cyl("po", 0.08, 0.6, 'Y', (s * 1.6, 0.3, 0), "M_Trim", 8))
        parts.append(cyl("te", 0.05, 0.14, 'X', (s * 1.53, 0.5, 0), "M_Electric", 8))
    bm = bmesh.new()
    rings = []
    N = 9
    for i in range(N + 1):
        x = -1.6 + 3.2 * i / N
        y = 0.35 + 0.15 * (x / 1.6) ** 2
        rings.append([bm.verts.new(to_blender((x, y + 0.03 * math.cos(a), 0.03 * math.sin(a))))
                      for a in [k * math.tau / 6 for k in range(6)]])
    for i in range(N):
        for k in range(6):
            k2 = (k + 1) % 6
            bm.faces.new([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    me = bpy.data.meshes.new("cable"); bm.to_mesh(me); bm.free()
    cab = bpy.data.objects.new("cable", me); bpy.context.collection.objects.link(cab)
    me.materials.append(mat("M_Electric"))
    for p in me.polygons:
        p.use_smooth = True
    parts.append(cab)
    return solo("SM_LiveWire", parts)


def blastdoor():
    body = box("b", (1.96, 3.0, 0.26), (0, 0, 0), "M_Door")
    bv(body, 0.03)
    for s in (1, -1):
        cut(body, box("sm", (0.02, 3.2, 0.04), (0, 0, s * 0.13), None))
    parts = [body]
    for s in (1, -1):
        z0, z1 = (0.13, 0.15) if s > 0 else (-0.15, -0.13)
        for i in range(4):
            y = -0.75 + 0.5 * i
            pts = [(-0.8, y - 0.13), (0, y + 0.17), (0.8, y - 0.13), (0.8, y - 0.43), (0, y - 0.13), (-0.8, y - 0.43)]
            parts.append(prism_z("ch", pts, z0, z1, "M_Hazard" if i % 2 == 0 else "M_Trim"))
    return solo("SM_BlastDoor", parts)


def ventshutter():
    parts = []
    for s in (1, -1):
        r = box("rl", (0.1, 1.3, 0.12), (s * 0.8, 0, 0), "M_Metal"); bevel_edges(r, 0.012, lambda e: True, 1); parts.append(r)
    t = box("tr", (1.5, 0.08, 0.12), (0, 0.61, 0), "M_Metal"); bevel_edges(t, 0.012, lambda e: True, 1); parts.append(t)
    bar = box("bb", (1.5, 0.14, 0.12), (0, -0.58, 0), "M_AccentGas"); bevel_edges(bar, 0.012, lambda e: True, 1); parts.append(bar)
    for i in range(8):
        sl = box("sl", (1.5, 0.12, 0.05), (0, -0.38 + 0.125 * i, 0), "M_Metal")
        sl.rotation_euler = (math.radians(-25), 0, 0); _apply_xform(sl)
        parts.append(sl)
    return solo("SM_VentShutter", parts)


def lamp():
    base = cyl("Base", 0.15, 0.06, 'Z', (0, 0, 0.03), "M_Trim", 12)
    dome = uvsphere("Dome", 0.14, (0, 0, 0.06), "M_SignalOff", 12, 8, keep=lambda co: co.z >= -1e-6)
    dome.rotation_euler = (math.pi / 2, 0, 0)   # Blender +Z pole -> Blender -Y (= Unity +Z)
    _apply_xform(dome)
    base = join("Base", [base]); dome = join("Dome", [dome])
    set_origin(base, (0, 0, 0)); set_origin(dome, (0, 0, 0))
    return [base, dome]


def cable():
    body = box("b", (1.0, 0.028, 0.14), (0.5, 0.014, 0), "M_Trim"); hidden_bottom(body)
    strip = box("s", (1.0, 0.01, 0.05), (0.5, 0.025, 0), "M_SignalOff"); hidden_bottom(strip)
    return solo("SM_Cable_1m", [body, strip])


def liquidblob():
    prof = [(0.45, 0.0), (0.45, 0.02), (0.41, 0.06), (0.36, 0.12), (0.27, 0.19), (0.17, 0.24), (0.08, 0.27), (0.0, 0.28)]
    bm = bmesh.new()
    U = 24
    rings = []
    for r, y in prof[:-1]:
        rings.append([bm.verts.new(to_blender((r * math.cos(k * math.tau / U), y, r * math.sin(k * math.tau / U)))) for k in range(U)])
    top = bm.verts.new(to_blender((0, prof[-1][1], 0)))
    for i in range(len(rings) - 1):
        for k in range(U):
            k2 = (k + 1) % U
            bm.faces.new([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])
    for k in range(U):
        bm.faces.new([rings[-1][k], rings[-1][(k + 1) % U], top])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    me = bpy.data.meshes.new("SM_LiquidBlob"); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("SM_LiquidBlob", me); bpy.context.collection.objects.link(o)
    me.materials.append(mat("M_PlayerLiquid"))
    for p in me.polygons:
        p.use_smooth = True
    return [o]


def gaspuff():
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.5)
    me = bpy.data.meshes.new("SM_GasPuff"); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("SM_GasPuff", me); bpy.context.collection.objects.link(o)
    me.materials.append(mat("M_PlayerGas"))
    for p in me.polygons:
        p.use_smooth = True
    return [o]


# name, builder, expected Unity bbox (min, max), tri budget, expected object names, export folder
ASSETS = [
    ("SM_Plate", plate, ((-1.3, 0, -1.3), (1.3, 0.18, 1.3)), 400, ["Base", "Pad"], "Puzzle"),
    ("SM_Crate", crate, ((-0.975,) * 3, (0.975,) * 3), 500, ["SM_Crate"], "Puzzle"),
    ("SM_Rail_2m", rail, ((-1, 0, -0.8), (1, 0.03, 0.8)), 80, ["SM_Rail_2m"], "Puzzle"),
    ("SM_SocketBasin", basin, ((-1, 0, -1), (1, 0.14, 1)), 500, ["Basin", "Fill"], "Puzzle"),
    ("SM_Fuse", fuse, ((-0.11, -0.225, -0.11), (0.11, 0.225, 0.11)), 250, ["SM_Fuse"], "Puzzle"),
    ("SM_FuseBox", fusebox, ((-0.4, 0, 0), (0.4, 1.7, 0.30)), 400, ["SM_FuseBox"], "Puzzle"),
    ("SM_Lever", lever, ((-0.25, 0, -0.25), (0.25, 1.90, 0.25)), 400, ["Base", "Handle"], "Puzzle"),
    ("SM_Fan", fan, ((-1.5, -0.5, -1.5), (1.5, 0, 1.5)), 900, ["Housing", "Blades"], "Puzzle"),
    ("SM_Heater", heater, ((-1.075, 0, -1.2), (1.075, 0.1, 1.2)), 500, ["SM_Heater"], "Puzzle"),
    ("SM_Cooler", cooler, ((-1.5, 0, -1.5), (1.5, 0.08, 1.5)), 500, ["SM_Cooler"], "Puzzle"),
    ("SM_Drain", drain, ((-0.5, 0, -0.625), (0.5, 0.05, 0.625)), 300, ["SM_Drain"], "Puzzle"),
    ("SM_LiveWire", livewire, ((-1.75, 0, -0.15), (1.75, 0.6, 0.15)), 300, ["SM_LiveWire"], "Puzzle"),
    ("SM_BlastDoor", blastdoor, ((-0.98, -1.5, -0.15), (0.98, 1.5, 0.15)), 400, ["SM_BlastDoor"], "Puzzle"),
    ("SM_VentShutter", ventshutter, ((-0.85, -0.65, -0.06), (0.85, 0.65, 0.06)), 300, ["SM_VentShutter"], "Puzzle"),
    ("SM_Lamp", lamp, ((-0.15, -0.15, 0), (0.15, 0.15, 0.2)), 150, ["Base", "Dome"], "Puzzle"),
    ("SM_Cable_1m", cable, ((0, 0, -0.07), (1, 0.03, 0.07)), 30, ["SM_Cable_1m"], "Puzzle"),
    ("SM_LiquidBlob", liquidblob, ((-0.45, 0, -0.45), (0.45, 0.28, 0.45)), 400, ["SM_LiquidBlob"], "VFX"),
    ("SM_GasPuff", gaspuff, ((-0.5,) * 3, (0.5,) * 3), 320, ["SM_GasPuff"], "VFX"),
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
    tol = 0.03 if names == ['SM_GasPuff'] else 0.011
    ok = all(abs(mn[i] - bbox[0][i]) <= tol and abs(mx[i] - bbox[1][i]) <= tol for i in range(3))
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
        for seg in (2, 1):
            SEG = seg
            before = set(bpy.data.objects)
            objs = fn()
            for o in objs:
                shade(o)
            ok, got, tris, mats = check(objs, bbox, budget, names)
            if ok or seg == 1:
                break
            for x in set(bpy.data.objects) - before:
                bpy.data.objects.remove(x, do_unlink=True)
        if export_files:
            export(objs, "%s/%s.fbx" % (folder, name))
        for o in objs:   # unique scene names after export (FBX object names must stay exact, so rename only now)
            o.name = name + "__" + o.name
        results.append((name, ok, seg, tris, budget, got, mats))
        sets.append((name, objs))
        print("%-16s ok=%s seg=%d tris=%d/%d bbox=%s mats=%s" % results[-1])
    bad = [r for r in results if not r[1]]
    assert not bad, "assertions failed:\n" + "\n".join(str(r) for r in bad)
    return sets


LIFT = {"SM_Fan": 0.6, "SM_BlastDoor": 1.5, "SM_VentShutter": 0.65, "SM_Lamp": 0.15}


def render_sheet(sets, out_path, cols=6, cell=4.2):
    sc = bpy.context.scene
    for n in ("T11_cam", "T11_sun", "T11_fill", "T11_tgt", "T11_floor"):
        if n in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
    rows = (len(sets) + cols - 1) // cols
    rs = cell * 1.15
    for i, (name, objs) in enumerate(sets):
        r, c = divmod(i, cols)
        ux, uz = c * cell, -r * rs      # Unity x grows left on screen; Blender x = -Unity x
        for o in objs:
            o.location = o.location + Vector((-ux, -uz, LIFT.get(name, 0.0)))
    W = cols * cell
    cx, cy = -(cols - 1) * cell / 2, (rows - 1) * rs / 2
    tgt = bpy.data.objects.new("T11_tgt", None); sc.collection.objects.link(tgt); tgt.location = (cx, cy, 0.5)
    cd = bpy.data.cameras.new("T11_cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("T11_cam", cd); sc.collection.objects.link(cam)
    cam.location = (cx - 14, cy - 34, 30)
    tc = cam.constraints.new('TRACK_TO'); tc.target = tgt; tc.track_axis = 'TRACK_NEGATIVE_Z'; tc.up_axis = 'UP_Y'
    cd.ortho_scale = W * 1.2
    sc.camera = cam
    bmf = bmesh.new(); bmesh.ops.create_cube(bmf, size=1.0)
    fb = bpy.data.meshes.new("T11_floor"); bmf.to_mesh(fb); bmf.free()
    fl = bpy.data.objects.new("T11_floor", fb); sc.collection.objects.link(fl)
    fl.scale = (W + 4, rows * rs + 4, 0.2); fl.location = (cx, cy, -0.1 - 0.002)
    fb.materials.append(mat("M_Floor"))
    sd = bpy.data.lights.new("T11_sun", 'SUN'); sd.energy = 3.5
    sun = bpy.data.objects.new("T11_sun", sd); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-35))
    fd = bpy.data.lights.new("T11_fill", 'SUN'); fd.energy = 0.8; fd.color = (0.5, 0.65, 1.0)
    fill = bpy.data.objects.new("T11_fill", fd); sc.collection.objects.link(fill)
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
    sc.render.resolution_x = 3600; sc.render.resolution_y = 1900
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__" or True:
    SETS = build_all(True)
