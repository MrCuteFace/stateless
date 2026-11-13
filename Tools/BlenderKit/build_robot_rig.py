# build_robot_rig.py - C03: re-rig Robot_Base.fbx mesh with a clean 23-bone humanoid skeleton.
# Re-runnable: exec(open(".../build_robot_rig.py").read()). Never modifies Robot_Base.fbx.
import bpy, os, math
import numpy as np
from mathutils import Vector, Matrix, Quaternion

ROOT = "D:/Unity/Unity Code/Stateless/"
SRC = ROOT + "Assets/Art/Models/Robot/Robot_Base.fbx"
OUT_FBX = globals().get("OUT_FBX_OVERRIDE", ROOT + "Assets/Art/Models/Robot/Robot_Rigged.fbx")  # C03b: set OUT_FBX_OVERRIDE to export elsewhere
OUT_BLEND = ROOT + "Tools/BlenderKit/robot_rig.blend"
EVID = ROOT + "Tools/BlenderKit/"
REPORT = []

def log(*a):
    s = " ".join(str(x) for x in a)
    REPORT.append(s)
    print(s)

def wipe():
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.actions, bpy.data.images, bpy.data.cameras, bpy.data.lights):
        for d in list(coll):
            coll.remove(d)
    sc = bpy.context.scene
    sc.unit_settings.system = 'METRIC'
    sc.unit_settings.scale_length = 1.0
    sc.render.fps = 30

def sel_only(objs, active=None):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]

# ---------------------------------------------------------------- steps 1-3
wipe()
bpy.ops.import_scene.fbx(filepath=SRC)
mesh = next(o for o in bpy.data.objects if o.type == 'MESH')
arm_old = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
sel_only([mesh])
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
for m in list(mesh.modifiers):
    mesh.modifiers.remove(m)
mesh.vertex_groups.clear()
bpy.data.objects.remove(arm_old, do_unlink=True)
sel_only([mesh])
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

def bounds(o):
    v = np.array([(o.matrix_world @ Vector(c)) for c in [v.co for v in o.data.vertices]])
    return v.min(0), v.max(0)

bmin, bmax = bounds(mesh)
log("raw bounds", bmin.round(3), bmax.round(3))
mesh.name = "char1"
# 1.65 scale about world origin
for v in mesh.data.vertices:
    v.co *= 1.65
bmin, bmax = bounds(mesh)
log("scaled bounds", bmin.round(3), bmax.round(3), "verts", len(mesh.data.vertices))
mesh.data.update()
if mesh.data.materials:
    mesh.data.materials[0].name = "M_Robot"
P = np.array([v.co[:] for v in mesh.data.vertices])  # world == local now

# ---------------------------------------------------------------- step 4: skeleton table + measured shifts
TABLE = {
    # name: (head, tail, parent, deform)
    "Hips": ((0, 0, .693), (0, 0, .825), None, True),
    "Spine": ((0, 0, .825), (0, 0, .957), "Hips", True),
    "Chest": ((0, 0, .957), (0, 0, 1.213), "Spine", True),
    "Neck": ((0, 0, 1.213), (0, 0, 1.279), "Chest", True),
    "Head": ((0, 0, 1.279), (0, 0, 1.650), "Neck", True),
    "EyeL": ((.091, -.195, 1.444), (.091, -.277, 1.444), "Head", False),
    "EyeR": ((-.091, -.195, 1.444), (-.091, -.277, 1.444), "Head", False),
}
LEFT = {
    "Shoulder": ((.050, 0, 1.094), (.223, 0, 1.094), "Chest"),
    "Arm": ((.223, 0, 1.094), (.421, 0, 1.094), "LeftShoulder"),
    "ForeArm": ((.421, 0, 1.094), (.619, 0, 1.094), "LeftArm"),
    "Hand": ((.619, 0, 1.094), (.743, 0, 1.094), "LeftForeArm"),
    "UpLeg": ((.140, 0, .619), (.140, -.013, .355), "Hips"),
    "Leg": ((.140, -.013, .355), (.140, 0, .099), "LeftUpLeg"),
    "Foot": ((.140, 0, .099), (.140, -.099, .020), "LeftLeg"),
    "ToeBase": ((.140, -.099, .020), (.140, -.165, .020), "LeftFoot"),
}
for k, (h, t, p) in LEFT.items():
    TABLE["Left" + k] = (h, t, p, True)
    mir = lambda v: (-v[0], v[1], v[2])
    pr = p.replace("Left", "Right") if p.startswith("Left") else p
    TABLE["Right" + k] = (mir(h), mir(t), pr, True)

# measurement: arm centreline and leg centre
moved = []
ARM = ("Shoulder", "Arm", "ForeArm", "Hand")
LEG = ("UpLeg", "Leg", "Foot", "ToeBase")
shift = {}  # bone name -> Vector offset
for side, sg, pre in (("L", 1, "Left"), ("R", -1, "Right")):
    sel = P[(np.abs(P[:, 0]) >= .50) & (np.abs(P[:, 0]) <= .90) & (np.sign(P[:, 0]) == sg)]
    if len(sel):
        my, mz = sel[:, 1].mean(), sel[:, 2].mean()
        dy, dz = my - 0.0, mz - 1.094
        log(f"{pre} arm centreline measured y={my:.3f} z={mz:.3f} (table y=0 z=1.094)")
        if abs(dy) > .03 or abs(dz) > .03:
            for b in ARM:
                shift[pre + b] = shift.get(pre + b, Vector()) + Vector((0, dy if abs(dy) > .03 else 0, dz if abs(dz) > .03 else 0))
            moved.append(f"{pre} arm chain shifted y{dy:+.3f} z{dz:+.3f}")
    sel = P[(P[:, 2] < .50) & (np.sign(P[:, 0]) == sg)]
    mx = sel[:, 0].mean()
    dx = mx - sg * .140
    log(f"{pre} leg centre x measured {mx:.3f} (table {sg * .14:.3f})")
    if abs(dx) > .03:
        for b in LEG:
            shift[pre + b] = shift.get(pre + b, Vector()) + Vector((dx, 0, 0))
        moved.append(f"{pre} leg chain shifted x{dx:+.3f}")
log("JOINTS MOVED:", moved if moved else "none")

# build armature
arm_data = bpy.data.armatures.new("Armature")
arm = bpy.data.objects.new("Armature", arm_data)
bpy.context.scene.collection.objects.link(arm)
sel_only([arm])
bpy.ops.object.mode_set(mode='EDIT')
order = ["Hips", "Spine", "Chest", "Neck", "Head", "EyeL", "EyeR"] + [s + b for s in ("Left", "Right") for b in ARM + LEG]
eb = {}
for name in order:
    h, t, par, dfm = TABLE[name]
    b = arm_data.edit_bones.new(name)
    off = shift.get(name, Vector())
    b.head = Vector(h) + off
    b.tail = Vector(t) + off
    b.roll = 0
    b.use_deform = dfm
    eb[name] = b
for name in order:
    par = TABLE[name][2]
    if par:
        eb[name].parent = eb[par]
        eb[name].use_connect = (eb[name].head - eb[par].tail).length < 1e-5
bpy.ops.object.mode_set(mode='OBJECT')
log("bones", len(arm_data.bones))

# ---------------------------------------------------------------- step 5: weights
DEF = [n for n in order if TABLE[n][3]]
seg = {n: (arm.data.bones[n].head_local.copy(), arm.data.bones[n].tail_local.copy()) for n in DEF}

def dist_weights():
    W = np.zeros((len(P), len(DEF)))
    for j, n in enumerate(DEF):
        a, b = (np.array(x) for x in seg[n])
        ab = b - a
        t = np.clip(((P - a) @ ab) / (ab @ ab), 0, 1)
        d = np.linalg.norm(P - (a + t[:, None] * ab), axis=1)
        W[:, j] = 1.0 / (d + 1e-3) ** 4
    return W

sel_only([mesh, arm], active=arm)
ok = True
try:
    r = bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    log("auto weights:", r)
except Exception as e:
    ok = False
    log("auto weights failed:", e)

idx = {n: i for i, n in enumerate(DEF)}
W = np.zeros((len(P), len(DEF)))
if ok:
    gname = {g.index: g.name for g in mesh.vertex_groups}
    for v in mesh.data.vertices:
        for g in v.groups:
            n = gname[g.group]
            if n in idx:
                W[v.index, idx[n]] = g.weight
    unweighted = int((W.sum(1) < 1e-6).sum())
    log("unweighted after auto:", unweighted)
    if unweighted:
        ok = False
if not ok:
    log("falling back to distance weights")
    W = dist_weights()
Wd = None  # lazily computed fallback

def chain_bones(cname):
    if cname == "torso": return ["Hips", "Spine", "Chest"]
    if cname == "head": return ["Neck", "Head"]
    side = "Left" if cname.endswith("L") else "Right"
    return [side + b for b in (ARM if cname.startswith("arm") else LEG)]

chain_idx = {c: [idx[b] for b in chain_bones(c)] for c in ("torso", "head", "armL", "armR", "legL", "legR")}
chosen = []
for i, p in enumerate(P):
    x, z = p[0], p[2]
    s = "L" if x >= 0 else "R"
    if z >= 1.214: c = "head"
    elif abs(x) >= .248: c = "arm" + s
    elif z <= .569: c = "leg" + s
    else:
        cands = ["torso", "leg" + s]  # arm excluded here: egg verts with |x|<0.248 must not follow the shoulder (tore the chest)
        c = max(cands, key=lambda cc: W[i, chain_idx[cc]].sum())
    chosen.append(c)
chosen = np.array(chosen)
Wd = dist_weights()
W2 = np.zeros_like(W)
for c, ids in chain_idx.items():
    m = chosen == c
    W2[np.ix_(m, ids)] = W[np.ix_(m, ids)]
    empty = m & (W2.sum(1) < 1e-6)
    if empty.any():
        W2[np.ix_(empty, ids)] = Wd[np.ix_(empty, ids)]
# rigid overrides
def setrigid(mask, bone):
    W2[mask, :] = 0
    W2[mask, idx[bone]] = 1.0
for c in ("L", "R"):
    pre = "Left" if c == "L" else "Right"
    sg = (P[:, 0] >= 0) if c == "L" else (P[:, 0] < 0)
    setrigid((chosen == "arm" + c) & (np.abs(P[:, 0]) >= .635), pre + "Hand")
    setrigid((chosen == "leg" + c) & (P[:, 2] <= .099), pre + "Foot")
setrigid(P[:, 2] >= 1.280, "Head")
setrigid((P[:, 2] >= 1.214) & (P[:, 2] < 1.280), "Neck")
# limit 4 and normalise
for i in range(len(P)):
    row = W2[i]
    if (row > 0).sum() > 4:
        keep = np.argsort(row)[-4:]
        r2 = np.zeros_like(row); r2[keep] = row[keep]; W2[i] = r2
W2 /= W2.sum(1, keepdims=True)
# write
mesh.vertex_groups.clear()
vg = {n: mesh.vertex_groups.new(name=n) for n in DEF}
for i in range(len(P)):
    for j in np.nonzero(W2[i] > 1e-4)[0]:
        vg[DEF[j]].add([i], float(W2[i, j]), 'REPLACE')
# make sure armature modifier + parent exist
if not mesh.modifiers or mesh.parent != arm:
    mesh.parent = arm
    mod = mesh.modifiers.new("Armature", 'ARMATURE'); mod.object = arm
log("chains:", {c: int((chosen == c).sum()) for c in chain_idx})
mw = [len([1 for g in v.groups if g.weight > 1e-4]) for v in mesh.data.vertices]
log("max influences", max(mw), "min", min(mw))
# C03b: smooth Chest -> Shoulder -> Arm gradient across the shoulder cap + soft Chest/Neck collar blend
exec(open(ROOT + "Tools/BlenderKit/fix_shoulders.py").read())

# ---------------------------------------------------------------- step 6: pose tests
def upd(): bpy.context.view_layer.update()
def pb(n): return arm.pose.bones[n]
def reset_pose():
    for b in arm.pose.bones:
        b.matrix_basis = Matrix.Identity(4)
    upd()
def head_w(n): return (arm.matrix_world @ pb(n).head).copy()
def rot_about_head(n, axis, deg):
    b = pb(n); h = b.head.copy()
    R = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h)
    b.matrix = R @ b.matrix; upd()
def rot_about_point(n, point, axis, deg):
    b = pb(n)
    R = Matrix.Translation(point) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-point)
    b.matrix = R @ b.matrix; upd()
def aim(n, target):
    b = pb(n)
    cur = (b.tail - b.head).normalized(); want = (Vector(target) - b.head).normalized()
    q = cur.rotation_difference(want); h = b.head.copy()
    b.matrix = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h) @ b.matrix; upd()

cam_ob = None
def setup_render():
    global cam_ob
    sc = bpy.context.scene
    try: sc.render.engine = 'BLENDER_WORKBENCH'
    except TypeError: pass
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'SINGLE'
    sc.display.shading.single_color = (.8, .82, .9)
    sc.render.resolution_x = 700; sc.render.resolution_y = 900
    cd = bpy.data.cameras.new("EvCam"); cd.type = 'ORTHO'; cd.ortho_scale = 2.4
    cam_ob = bpy.data.objects.new("EvCam", cd); bpy.context.scene.collection.objects.link(cam_ob)
    sc.camera = cam_ob

def shot(path_png):
    """front and side side-by-side"""
    sc = bpy.context.scene
    imgs = []
    for k, (loc, rot) in enumerate((((0, -6, .75), (math.pi / 2, 0, 0)), ((6, 0, .75), (math.pi / 2, 0, math.pi / 2)))):
        cam_ob.location = loc; cam_ob.rotation_euler = rot
        tmp = EVID + f"_tmp{k}.png"
        sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(tmp)
        w, h = im.size; imgs.append((w, h, np.array(im.pixels[:]).reshape(h, w, 4)))
        bpy.data.images.remove(im); os.remove(tmp)
    both = np.concatenate([imgs[0][2], imgs[1][2]], axis=1)
    out = bpy.data.images.new("ev", width=both.shape[1], height=both.shape[0], alpha=True)
    out.pixels = both.ravel().tolist(); out.filepath_raw = path_png; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)

setup_render()
reset_pose()
shot(EVID + "C03_pose_a.png")
# pose b
rot_about_head("LeftArm", 'Y', 75); rot_about_head("RightArm", 'Y', -75)
rot_about_head("LeftUpLeg", 'X', -60)
rot_about_head("LeftLeg", 'X', 70)
rot_about_head("Chest", 'Z', 25)
shot(EVID + "C03_pose_b.png")
reset_pose()
# pose c: crouch, feet held (analytic two-bone IK)
rest_foot = {s: head_w(s + "Foot") for s in ("Left", "Right")}
rest_toe_dir = {s: (pb(s + "Foot").tail - pb(s + "Foot").head).normalized() for s in ("Left", "Right")}
rest_foot_len = {s: (pb(s + "Foot").tail - pb(s + "Foot").head).length for s in ("Left", "Right")}
m = pb("Hips").matrix.copy(); m.translation.z -= .35; pb("Hips").matrix = m; upd()
for s in ("Left", "Right"):
    H = head_w(s + "UpLeg"); A = rest_foot[s]
    L1 = (pb(s + "Leg").head - pb(s + "UpLeg").head).length  # rest-length preserved by rigid bones
    L2 = (A - Vector(arm.data.bones[s + "Leg"].head_local)).length
    L2 = (arm.data.bones[s + "Foot"].head_local - arm.data.bones[s + "Leg"].head_local).length
    d = (A - H); D = min(d.length, L1 + L2 - 1e-4)
    a = (L1 * L1 - L2 * L2 + D * D) / (2 * D); hh = math.sqrt(max(L1 * L1 - a * a, 0))
    dirn = d.normalized()
    perp = Vector((0, -1, 0)) - dirn * Vector((0, -1, 0)).dot(dirn); perp.normalize()
    knee = H + dirn * a + perp * hh
    aim(s + "UpLeg", knee)
    aim(s + "Leg", A)
    aim(s + "Foot", pb(s + "Foot").head + rest_toe_dir[s] * rest_foot_len[s])
shot(EVID + "C03_pose_c.png")
log("crouch feet drift L/R:", (head_w("LeftFoot") - rest_foot["Left"]).length, (head_w("RightFoot") - rest_foot["Right"]).length)
reset_pose()
# pose stats: max vertex displacement/edge stretch check for tearing in pose b is visual; also report in b
bpy.data.objects.remove(cam_ob, do_unlink=True)

# ---------------------------------------------------------------- step 7: save + export
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
sel_only([arm, mesh], active=arm)
os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=True, object_types={'ARMATURE', 'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0,
    axis_forward='-Z', axis_up='Y', bake_space_transform=False,
    use_armature_deform_only=False, add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
    use_mesh_modifiers=False, mesh_smooth_type='FACE', bake_anim=False, path_mode='AUTO', embed_textures=False)
log("exported", OUT_FBX)

# ---------------------------------------------------------------- step 8: re-import assertions
wipe()
bpy.ops.import_scene.fbx(filepath=OUT_FBX)
a2 = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
m2 = next(o for o in bpy.data.objects if o.type == 'MESH')
nb = len(a2.data.bones)
vw = np.array([(m2.matrix_world @ v.co)[:] for v in m2.data.vertices])
# Unity-style axes in the FBX: height may be on any world axis after import; take the max extent
ext = vw.max(0) - vw.min(0)
hi = int(np.argmax(ext))
height = ext[hi]
feet = vw[:, hi].min()
log("REIMPORT bones", nb, "height", round(float(height), 4), "feet", round(float(feet), 4), "verts", len(m2.data.vertices), "names ok",
    all(n in a2.data.bones for n in order))
assert nb == 23, nb
assert abs(height - 1.65) <= .01, height
assert abs(feet) <= .01, feet
assert len(m2.data.vertices) == 15595, len(m2.data.vertices)
log("ASSERTIONS PASS")
