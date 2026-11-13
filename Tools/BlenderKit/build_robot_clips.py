# build_robot_clips.py - C11: Morph_Melt / Morph_Puff / Morph_Rise / Morph_Condense / Carry_Hold.
# Re-runnable in Blender via exec(open(".../build_robot_clips.py").read()). Opens robot_rig.blend (the rig source),
# bakes every pose bone on every frame, saves actions back, exports armature-only FBX, renders evidence strips.
#
# Animation approach: each clip is authored as a few KEY POSES (body, hand targets, foot targets). Every channel group
# has its own timing offset (overlapping action: hips lead, spine/chest/head/arms follow and settle after) and is
# interpolated with monotone cubic curves (eased, no linear segments, no overshoot except where a key is authored as an
# overshoot). Hands and feet are solved with analytic two-bone IK every frame so feet stay planted and never go below z=0.
import bpy, os, math
import numpy as np
from mathutils import Vector, Matrix

ROOT = "D:/Unity/Unity Code/Stateless/"
BLEND = ROOT + "Tools/BlenderKit/robot_rig.blend"
EVID = ROOT + "Tools/BlenderKit/"
OUTDIR = ROOT + "Assets/Animations/Robot/"
os.makedirs(OUTDIR, exist_ok=True)

STAGE = globals().get("STAGE", "build")   # "build" bakes + strips + saves; "export" (run in a 2nd exec) writes the FBX files
if STAGE == "build":
    bpy.ops.wm.open_mainfile(filepath=BLEND)
arm = bpy.data.objects['Armature']
mesh = bpy.data.objects['char1']
sc = bpy.context.scene
sc.render.fps = 30
if STAGE == "build":
    for a in list(bpy.data.actions):
        if a.users == 0 or not a.name.startswith(("Morph_", "Carry_", "Idle_", "Refuse")):
            bpy.data.actions.remove(a)

def upd(): bpy.context.view_layer.update()
def pb(n): return arm.pose.bones[n]
def reset_pose():
    for b in arm.pose.bones: b.matrix_basis = Matrix.Identity(4)
    upd()
def head_w(n): return pb(n).head.copy()

def rot_about_head(n, axis, deg):
    b = pb(n); h = b.head.copy()
    b.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h) @ b.matrix; upd()
def aim(n, target):
    b = pb(n)
    cur = (b.tail - b.head).normalized(); want = (Vector(target) - b.head).normalized()
    q = cur.rotation_difference(want); h = b.head.copy()
    b.matrix = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h) @ b.matrix; upd()
def hips_move(d):
    b = pb('Hips'); m = b.matrix.copy(); m.translation += Vector(d); b.matrix = m; upd()

reset_pose()
BONE = arm.data.bones
REST_ANKLE = {s: Vector(BONE[s + 'Foot'].head_local) for s in ('Left', 'Right')}
REST_TOE = {s: (Vector(BONE[s + 'Foot'].tail_local) - Vector(BONE[s + 'Foot'].head_local)) for s in ('Left', 'Right')}
L_ARM = (BONE['LeftForeArm'].head_local - BONE['LeftArm'].head_local).length
L_FORE = (BONE['LeftHand'].head_local - BONE['LeftForeArm'].head_local).length
L_UP = (BONE['LeftLeg'].head_local - BONE['LeftUpLeg'].head_local).length
L_SHIN = (BONE['LeftFoot'].head_local - BONE['LeftLeg'].head_local).length

def mir(v): return Vector((-v[0], v[1], v[2]))
def Rx(d): return Matrix.Rotation(math.radians(d), 3, 'X')
def Ry(d): return Matrix.Rotation(math.radians(d), 3, 'Y')
def Rz(d): return Matrix.Rotation(math.radians(d), 3, 'Z')

def two_bone(root, tgt, l1, l2, pole):
    """returns (mid joint, end) for root->tgt with segment lengths, bending toward pole."""
    d = tgt - root; D = min(d.length, l1 + l2 - 1e-4); D = max(D, abs(l1 - l2) + 1e-4)
    n = d.normalized()
    a = (l1 * l1 - l2 * l2 + D * D) / (2 * D); h = math.sqrt(max(l1 * l1 - a * a, 0))
    perp = Vector(pole) - n * Vector(pole).dot(n)
    perp = perp.normalized() if perp.length > 1e-5 else Vector((0, 0, 1))
    return root + n * a + perp * h, root + n * D

ARM_POLE = Vector((0.35, 0.65, -0.55))   # elbows point back, down, out
LEG_POLE = Vector((0, -1, 0.1))          # knees point forward

# ---------------------------------------------------------------- pose application (channels -> skeleton)
# channel vector layout (dict of tuples): hips(3) sp(2) ch(2) hd(2) shr(1: shoulder shrug deg) hL(3) hR(3) fL(3) fR(3)
CH = ['h', 'sp', 'ch', 'hd', 'shr', 'hL', 'hR', 'fL', 'fR']

def apply_channels(c):
    reset_pose()
    hips_move(c['h'])
    for bone, key in (('Spine', 'sp'), ('Chest', 'ch'), ('Head', 'hd')):
        x, z = c[key]
        if abs(z) > 1e-4: rot_about_head(bone, 'Z', z)
        if abs(x) > 1e-4: rot_about_head(bone, 'X', x)
    s = c['shr'][0]
    if abs(s) > 1e-4:
        rot_about_head('LeftShoulder', 'Y', -s); rot_about_head('RightShoulder', 'Y', s)
    for side, key, sg in (('Left', 'hL', 1), ('Right', 'hR', -1)):
        S = head_w(side + 'Arm')
        pole = ARM_POLE.copy(); pole.x *= sg
        el, hand = two_bone(S, Vector(c[key]), L_ARM, L_FORE, pole)
        aim(side + 'Arm', el); aim(side + 'ForeArm', hand)
    for side, key in (('Left', 'fL'), ('Right', 'fR')):
        H = head_w(side + 'UpLeg'); A = Vector(c[key])
        knee, ank = two_bone(H, A, L_UP, L_SHIN, LEG_POLE)
        aim(side + 'UpLeg', knee); aim(side + 'Leg', ank)
        aim(side + 'Foot', pb(side + 'Foot').head + REST_TOE[side])

def arm_pts(lower, swing, elbow, spread=0.0):
    """hand targets (L, R) for a 'lowered arm' spec, evaluated against the CURRENT posed shoulders."""
    out = []
    for side, sg in (('Left', 1), ('Right', -1)):
        S = head_w(side + 'Arm')
        u = Ry(lower) @ Rz(-swing + spread) @ Vector((1, 0, 0))
        f = Rx(-elbow) @ u
        if sg < 0: u = mir(u); f = mir(f)
        out.append(S + u * L_ARM + f * L_FORE)
    return out

def feet_pts(lift=0.0, back=0.0, lift_r=None, back_r=None):
    lr = lift if lift_r is None else lift_r
    br = back if back_r is None else back_r
    return (REST_ANKLE['Left'] + Vector((0, back, lift)), REST_ANKLE['Right'] + Vector((0, br, lr)))

def author(frame, h=(0, 0, 0), sp=(0, 0), ch=(0, 0), hd=(0, 0), shr=0.0, arms=(70, 0, 0), spread=0.0,
           hands=None, feet=None, feet_abs=None):
    """Resolve a key pose into channel values. arms=(lower,swing,elbow) or hands=((x,y,z) left; right mirrored)."""
    # body first so shoulder positions are right
    c = dict(h=tuple(h), sp=tuple(sp), ch=tuple(ch), hd=tuple(hd), shr=(shr,))
    zero = {k: REST_ANKLE['Left'] for k in ('fL', 'fR')}
    tmp = dict(c, hL=tuple(REST_ANKLE['Left']), hR=tuple(REST_ANKLE['Right']), fL=tuple(REST_ANKLE['Left']), fR=tuple(REST_ANKLE['Right']))
    apply_channels(tmp)
    if hands is not None:
        hl = Vector(hands); hr = mir(hl)
    else:
        hl, hr = arm_pts(*arms, spread=spread)
    c['hL'] = tuple(hl); c['hR'] = tuple(hr)
    fl, fr = (feet_abs if feet_abs else feet_pts(*(feet or ())) if isinstance(feet, tuple) else feet_pts())
    c['fL'] = tuple(fl); c['fR'] = tuple(fr)
    return frame, c

# ---------------------------------------------------------------- timing: per-group lag, monotone cubic interpolation
LAG = dict(h=0.0, sp=0.5, ch=0.9, hd=1.4, shr=1.0, hL=1.5, hR=1.7, fL=0.2, fR=0.4)   # frames; shift = lag*sin(pi*f/last)

def pchip(ts, ys, x):
    ts = np.asarray(ts, float); ys = np.asarray(ys, float)
    if x <= ts[0]: return ys[0]
    if x >= ts[-1]: return ys[-1]
    n = len(ts); hk = np.diff(ts); dl = np.diff(ys) / hk
    m = np.zeros(n)
    for i in range(1, n - 1):
        if dl[i - 1] * dl[i] > 0:
            w1 = 2 * hk[i] + hk[i - 1]; w2 = hk[i] + 2 * hk[i - 1]
            m[i] = (w1 + w2) / (w1 / dl[i - 1] + w2 / dl[i])
    i = int(np.searchsorted(ts, x) - 1); t = (x - ts[i]) / hk[i]
    h00 = 2 * t**3 - 3 * t**2 + 1; h10 = t**3 - 2 * t**2 + t; h01 = -2 * t**3 + 3 * t**2; h11 = t**3 - t**2
    return h00 * ys[i] + h10 * hk[i] * m[i] + h01 * ys[i + 1] + h11 * hk[i] * m[i + 1]

def sample(keys, f, last, lag=LAG):
    out = {}
    for ch in CH:
        fr = [k[0] for k in keys]
        ts = [k[0] + lag[ch] * math.sin(math.pi * k[0] / last) for k in keys]
        vals = np.array([k[1][ch] for k in keys], float)
        out[ch] = tuple(float(pchip(ts, vals[:, j], f)) for j in range(vals.shape[1]))
    return out

# ---------------------------------------------------------------- key poses
N = dict(arms=(70, 0, 0))
CLIPS = {}

def melt():
    return 9, [
        author(0, **N),
        # anticipation: draw up and tense before the collapse
        author(1, h=(0, 0, 0.025), sp=(-3, 0), ch=(-5, 0), hd=(-5, 0), arms=(60, 0, 12), shr=6),
        author(3, h=(0, 0, -0.10), sp=(10, 0), ch=(10, 0), hd=(10, 0), arms=(78, 0, 0), shr=-4),
        author(5, h=(0, -0.02, -0.23), sp=(16, 0), ch=(17, 0), hd=(19, 0), arms=(68, 8, 14)),
        author(7, h=(0, -0.03, -0.32), sp=(21, 0), ch=(22, 0), hd=(25, 0), arms=(60, 20, 26), spread=6),
        author(8, h=(0, -0.03, -0.345), sp=(23, 0), ch=(23, 0), hd=(27, 0), arms=(58, 24, 32), spread=8),   # slump overshoot
        author(9, h=(0, -0.03, -0.335), sp=(22, 0), ch=(22, 0), hd=(25, 0), arms=(60, 20, 30), spread=6),
    ]

def puff():
    return 9, [
        author(0, **N),
        author(1, h=(0, 0, -0.035), sp=(4, 0), ch=(5, 0), hd=(4, 0), arms=(79, 0, 8)),                    # inhale squat
        author(2, h=(0, 0, 0.03), sp=(-6, 0), ch=(-8, 0), hd=(-10, 0), arms=(50, 0, 6), feet=(0.03,)),      # pop
        author(4, h=(0, 0, 0.075), sp=(-7, 0), ch=(-10, 0), hd=(-15, 0), arms=(30, 4, 6), feet=(0.09, 0.02)),
        author(6, h=(0, 0, 0.105), sp=(-9, 0), ch=(-13, 0), hd=(-20, 0), arms=(16, 6, 10), feet=(0.15, 0.05)),  # overshoot
        author(9, h=(0, 0, 0.08), sp=(-8, 0), ch=(-12, 0), hd=(-18, 0), arms=(25, 4, 10), feet=(0.12, 0.04)),   # float
    ]

def rise():
    return 9, [
        author(0, h=(0, -0.03, -0.34), sp=(25, 0), ch=(20, 0), hd=(15, 0), hands=(0.16, -0.22, 0.55)),
        author(1, h=(0, -0.03, -0.345), sp=(27, 0), ch=(22, 0), hd=(14, 0), hands=(0.19, -0.2, 0.5)),       # load the spring
        author(3, h=(0, -0.01, -0.18), sp=(15, 0), ch=(10, 0), hd=(8, 0), arms=(70, 0, 12)),
        author(4, h=(0, 0, -0.08), sp=(8, 0), ch=(4, 0), hd=(4, 0), arms=(60, 0, 6)),
        author(6, h=(0, 0, 0.04), sp=(-5, 0), ch=(-7, 0), hd=(-8, 0), arms=(38, 4, 4), shr=-3),              # set + flick out
        author(7, h=(0, 0, 0.01), sp=(-2, 0), ch=(-3, 0), hd=(-3, 0), arms=(50, 0, 4)),
        author(8, h=(0, 0, -0.012), sp=(1, 0), ch=(1, 0), hd=(1, 0), arms=(64, 0, 0)),
        author(9, **N),
    ]

def condense():
    tuck = dict(sp=(30, 0), ch=(25, 0), hd=(25, 0))
    return 9, [
        author(0, h=(0, 0, -0.04), hands=(0.14, -0.24, 0.80), feet_abs=(Vector((0.10, -0.12, 0.42)), Vector((-0.10, -0.12, 0.42))), **tuck),
        author(1, h=(0, 0, -0.05), hands=(0.13, -0.25, 0.80), feet_abs=(Vector((0.10, -0.13, 0.41)), Vector((-0.10, -0.13, 0.41))),
               sp=(33, 0), ch=(27, 0), hd=(27, 0)),                                                          # tighten, coil
        author(3, h=(0, 0, 0.0), sp=(18, 0), ch=(12, 0), hd=(6, 0), arms=(52, 0, 40), feet_abs=(Vector((0.12, -0.05, 0.30)), Vector((-0.12, -0.05, 0.30)))),
        author(4, h=(0, 0, 0.03), sp=(5, 0), ch=(0, 0), hd=(-8, 0), arms=(32, 0, 6), feet=(0.07,)),            # unfurl
        author(5, h=(0, 0, 0.02), sp=(-1, 0), ch=(-3, 0), hd=(-8, 0), arms=(30, 0, 4), feet=(0.025,)),         # reach for floor
        author(6, h=(0, 0, -0.09), sp=(9, 0), ch=(7, 0), hd=(4, 0), arms=(58, 0, 8)),                          # land + absorb
        author(7, h=(0, 0, -0.05), sp=(5, 0), ch=(3, 0), hd=(2, 0), arms=(66, 0, 4)),
        author(8, h=(0, 0, 0.012), sp=(-1, 0), ch=(-1, 0), hd=(-1, 0), arms=(72, 0, 0)),
        author(9, **N),
    ]

def carry():
    hands = (0.14, -0.25, 0.985)
    return 1, [author(0, sp=(3, 0), hands=hands), author(1, sp=(3, 0), hands=hands)]

# ---- C18: personality clips. Neutral stand N at both ends so they loop/blend with locomotion.
def idle_fidget():
    # A curious glance left, a weight shift while the head drifts, a quick check right, then a small shoulder
    # roll as a settle. Head leads, chest follows (LAG); every glance is preceded by a small counter-move.
    return 59, [
        author(0, **N),
        author(5, h=(0.004, 0, 0.0), hd=(0, -4), ch=(0, -1), arms=(70, 0, 0)),                         # anticipation: tiny counter-turn
        author(10, h=(0.012, 0, -0.004), hd=(-2, 28), ch=(0, 8), arms=(70, 0, 0)),                     # glance left (head tilts up a touch)
        author(17, h=(0.022, 0, -0.008), hd=(-3, 30), ch=(0, 9), sp=(0, 3), arms=(68, 0, 0)),          # moving hold: weight shifts right
        author(24, h=(0.020, 0, -0.006), hd=(-1, 28), ch=(0, 8), sp=(0, 2), arms=(69, 0, 0)),
        author(29, h=(0.010, 0, -0.002), hd=(0, 4), ch=(0, 0), arms=(70, 0, 0)),                        # whip back through centre
        author(34, h=(-0.012, 0, -0.004), hd=(1, -28), ch=(0, -8), arms=(70, 0, 0)),                   # check right
        author(40, h=(-0.020, 0, -0.008), hd=(-1, -30), ch=(0, -9), sp=(0, -3), arms=(68, 0, 0)),      # weight shifts left
        author(46, h=(-0.014, 0, -0.004), hd=(0, -28), ch=(0, -8), arms=(70, 0, 0)),
        author(49, h=(-0.006, 0, 0.004), hd=(2, -8), ch=(0, -2), shr=4, arms=(70, 0, 0)),
        author(52, h=(0, 0, 0.012), hd=(0, 0), ch=(0, 0), shr=10, arms=(70, 0, 0)),                    # shoulders lift
        author(56, h=(0, 0, -0.004), shr=-2, arms=(70, 0, 0)),                                         # drop with a small overshoot
        author(59, **N),
    ]

def refuse():
    return 8, [
        author(0, **N),
        author(1, hd=(0, -4), ch=(-1, 0), arms=(70, 0, 0)),                    # anticipation: tiny wind-up the other way
        author(2, hd=(0, 20), ch=(-4, 0), arms=(70, 0, 0)),
        author(4, hd=(0, -20), ch=(-4, 0), arms=(70, 0, 0)),
        author(6, hd=(0, 12), ch=(-4, 0), arms=(70, 0, 0)),
        author(7, hd=(0, -3), ch=(-1.5, 0), arms=(70, 0, 0)),
        author(8, **N),
    ]

CLIPS = {"Morph_Melt": melt, "Morph_Puff": puff, "Morph_Rise": rise, "Morph_Condense": condense, "Carry_Hold": carry,
         "Idle_Fidget": idle_fidget, "Refuse": refuse}
CLIP_LAG = {"Refuse": dict(LAG, hd=0.3, ch=0.2, sp=0.1, h=0.0), "Idle_Fidget": dict(LAG, hd=2.0, ch=3.0, sp=2.0, shr=1.5)}
NEW_CLIPS = ("Idle_Fidget", "Refuse")

# ---------------------------------------------------------------- bake
def bake(name, last, keys):
    reset_pose()
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    if arm.animation_data is None: arm.animation_data_create()
    arm.animation_data.action = act
    sc.frame_start, sc.frame_end = 0, last
    log = []
    for f in range(last + 1):
        c = sample(keys, f, last, CLIP_LAG.get(name, LAG)) if last > 1 else dict(keys[min(f, len(keys) - 1)][1])
        apply_channels(c)
        mz = min(head_w(s + 'Foot').z for s in ('Left', 'Right'))
        log.append(round(mz - 0.099, 3))
        for b in arm.pose.bones:
            b.keyframe_insert('location', frame=f, group=b.name)
            b.keyframe_insert('rotation_quaternion', frame=f, group=b.name)
    print(name, "frames", last + 1, "min ankle offset vs rest", min(log), "hips z", )
    reset_pose()
    return act

actions = {}
if STAGE == "build":
    for name, fn in CLIPS.items():
        last, keys = fn()
        actions[name] = bake(name, last, keys)
else:
    actions = {n: bpy.data.actions[n] for n in CLIPS}

# ---------------------------------------------------------------- evidence strips (3/4 high camera, Workbench)
def evidence(name, act):
    arm.animation_data.action = act
    last = int(act.frame_range[1])
    sc.render.resolution_x, sc.render.resolution_y = 320, 400
    try: sc.render.engine = 'BLENDER_WORKBENCH'
    except TypeError: pass
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'SINGLE'; sc.display.shading.single_color = (.85, .87, .95)
    cd = bpy.data.cameras.new("EvCam"); cd.type = 'ORTHO'; cd.ortho_scale = 2.8
    cam = bpy.data.objects.new("EvCam", cd); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = (2.6, -3.4, 3.1); cam.rotation_euler = (math.radians(55), 0, math.radians(37))
    bpy.ops.mesh.primitive_plane_add(size=1.6, location=(0, 0, -0.002)); fl = bpy.context.view_layer.objects.active
    prev = sc.frame_current
    cells = []
    frames = list(range(last + 1)) if last <= 20 else sorted(set(range(0, last + 1, 5)) | {last})
    for f in frames:
        sc.frame_set(f)
        cam.location = (2.6, -3.4, 3.1)
        tmp = EVID + "_tmp.png"; sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(tmp); w, h = im.size
        cells.append(np.array(im.pixels[:]).reshape(h, w, 4)); bpy.data.images.remove(im); os.remove(tmp)
    per = 5 if len(cells) > 5 else len(cells)
    rows = [np.concatenate(cells[i:i + per] + [np.ones_like(cells[0])] * (per - len(cells[i:i + per])), axis=1) for i in range(0, len(cells), per)]
    both = np.concatenate(rows[::-1], axis=0)   # image rows are bottom-up
    out = bpy.data.images.new("ev", width=both.shape[1], height=both.shape[0], alpha=True)
    out.pixels = both.ravel().tolist(); out.filepath_raw = EVID + f"C18_{name}.png"; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)
    bpy.data.objects.remove(fl, do_unlink=True); bpy.data.objects.remove(cam, do_unlink=True)
    sc.frame_set(prev)

if STAGE == "build":
    for name, act in actions.items():
        if name in NEW_CLIPS: evidence(name, act)
    arm.animation_data.action = actions["Morph_Melt"]
    reset_pose()
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    print("BUILD DONE; now exec with STAGE='export'")

# ---------------------------------------------------------------- save + export
if STAGE == "export":
  for o in bpy.data.objects: o.select_set(False)
  for name, act in actions.items():
      arm.animation_data.action = act
      last = int(act.frame_range[1]); sc.frame_start, sc.frame_end = 0, last
      bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); bpy.context.view_layer.objects.active = arm
      bpy.ops.export_scene.fbx(filepath=OUTDIR + "Robot@" + name + ".fbx", use_selection=True, object_types={'ARMATURE'},
          apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0, axis_forward='-Z', axis_up='Y',
          bake_space_transform=False, use_armature_deform_only=False, add_leaf_bones=False, primary_bone_axis='Y',
          secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
          bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
      print("exported", name, last + 1, "frames")
  print("C11 EXPORT DONE")
