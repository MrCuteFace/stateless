# fix_shoulders.py - C03b: smooth Chest -> Shoulder -> Arm weight gradient across the shoulder cap/plate.
# Idempotent. Works on the live objects "char1" (mesh) and "Armature" in the open scene, so it can be run
# on robot_rig.blend directly (exec(open(".../fix_shoulders.py").read())) and build_robot_rig.py execs it
# right after writing the weights. Does not touch bones, rest pose or the export.
#
# Problem (C10): arm-weighted cap/plate verts at |x| 0.20-0.40 (inside/at the torso shell) followed the upper
# arm 1:1. Raising the arm hinged the cap about the joint at |x| 0.223 so one edge swung out through the shell.
# Fix: inner cap follows the torso, outer part follows the arm, smooth blend in between (all verts stay on the
# arm chain or the chest, so nothing is orphaned).
import bpy
import numpy as np

def _sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)

def fix_shoulders(mesh=None, arm=None, c0=0.20, c1=0.27, a0=0.27, a1=0.40, verbose=True):
    mesh = mesh or bpy.data.objects["char1"]
    arm = arm or bpy.data.objects["Armature"]
    vg = mesh.vertex_groups
    n = len(mesh.data.vertices)
    P = np.array([v.co[:] for v in mesh.data.vertices])
    names = [g.name for g in vg]
    gi = {g.name: g.index for g in vg}
    W = np.zeros((n, len(names)))
    for v in mesh.data.vertices:
        for g in v.groups:
            W[v.index, g.group] = g.weight
    changed = 0
    ax_all = np.abs(P[:, 0])
    armw_all = sum(W[:, gi[sd + b]] for sd in ("Left", "Right") for b in ("Shoulder", "Arm", "ForeArm", "Hand"))
    # torso template: nearest pure-torso vertex just inside the cap (so cap verts carry the same Hips/Spine/Chest mix)
    tsrc = np.nonzero((armw_all < 1e-4) & (ax_all > 0.10) & (ax_all < 0.20) & (P[:, 2] > 0.9) & (P[:, 2] < 1.3))[0]
    torso_cols = [gi["Hips"], gi["Spine"], gi["Chest"]]
    T_tree = None
    for side, sg in (("Left", 1), ("Right", -1)):
        sh, ua, fa, ha, ch = (gi[side + "Shoulder"], gi[side + "Arm"], gi[side + "ForeArm"], gi[side + "Hand"], gi["Chest"])
        ax = np.abs(P[:, 0])
        # vertices of this arm: any weight on the arm chain, correct side, below the head, above the legs
        armw = W[:, [sh, ua, fa, ha]].sum(1)
        m = (armw > 1e-4) & (np.sign(P[:, 0]) == sg) & (ax < 0.60) & (P[:, 2] > 0.9) & (P[:, 2] < 1.3)
        # limb part of the original row (Shoulder/Chest ignored so the result is idempotent)
        L = np.zeros((n, 3))
        L[:, 0], L[:, 1], L[:, 2] = W[:, ua], W[:, fa], W[:, ha]
        ls = L.sum(1)
        L[m & (ls < 1e-6), 0] = 1.0
        ls = L.sum(1)
        L[m] /= ls[m, None]
        t_c = _sstep(c0, c1, ax)          # 0 = chest, 1 = shoulder-or-further
        t_a = _sstep(a0, a1, ax)          # 0 = shoulder, 1 = arm
        w_ch = 1 - t_c
        w_sh = t_c * (1 - t_a)
        w_limb = t_c * t_a
        for i in np.nonzero(m)[0]:
            W[i, [sh, ua, fa, ha, ch]] = 0
            W[i, torso_cols] = 0
            same = tsrc[np.sign(P[tsrc, 0]) == sg]
            j = same[np.argmin(np.linalg.norm(P[same] - P[i], axis=1))]
            tmpl = W[j, torso_cols] / max(W[j, torso_cols].sum(), 1e-9)
            share = 0.5 * t_c[i] * (1 - t_a[i])          # Shoulder bone share (rides with Chest)
            for c_, tw in zip(torso_cols, tmpl):
                W[i, c_] = tw * (1 - w_limb[i] - share)
            W[i, sh] = share
            W[i, ua] = w_limb[i] * L[i, 0]
            W[i, fa] = w_limb[i] * L[i, 1]
            W[i, ha] = w_limb[i] * L[i, 2]
            changed += 1
    # collar: torso verts under the neck follow the Neck bone smoothly (no hard Chest/Neck tear at z 1.214)
    nk = gi["Neck"]
    r = np.hypot(P[:, 0], P[:, 1])
    f = (1 - _sstep(0.10, 0.20, r)) * _sstep(1.14, 1.214, P[:, 2])
    tor = (armw_all < 1e-4) & (P[:, 2] < 1.214) & (P[:, 2] > 1.1) & (f > 0)
    for i in np.nonzero(tor)[0]:
        W[i, nk] = 0
        sm = W[i].sum()
        if sm > 0:
            W[i] = W[i] / sm * (1 - f[i])
        W[i, nk] = f[i]
    # clean: 4 influences max, normalise (Chest might push some rows past 4)
    for i in range(n):
        row = W[i]
        if (row > 1e-4).sum() > 4:
            keep = np.argsort(row)[-4:]
            r2 = np.zeros_like(row); r2[keep] = row[keep]; W[i] = r2
    s = W.sum(1, keepdims=True); s[s == 0] = 1
    W /= s
    for g in vg:
        g.remove(list(range(n)))
    for i in range(n):
        for j in np.nonzero(W[i] > 1e-4)[0]:
            vg[names[j]].add([i], float(W[i, j]), 'REPLACE')
    if verbose:
        print("fix_shoulders: reweighted", changed, "verts; max influences", int((W > 1e-4).sum(1).max()))
    return changed

fix_shoulders()
