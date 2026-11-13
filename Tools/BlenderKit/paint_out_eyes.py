"""C06: paint the baked cyan eyes out of the robot texture (plan section 6.3).
Run inside Blender:  exec(open(r"<this file>").read())
Writes texture_0_noeyes.png and robot_eye_anchors.json. Never touches texture_0.png. Re-runnable.
"""
import bpy, json, os
import numpy as np

ROOT = r"D:\Unity\Unity Code\Stateless"
FBX = ROOT + r"\Assets\Art\Models\Robot\Robot_Base.fbx"
SRC = ROOT + r"\Assets\Art\Models\Robot\Textures\texture_0.png"
DST = ROOT + r"\Assets\Art\Models\Robot\Textures\texture_0_noeyes.png"
JSN = ROOT + r"\Tools\BlenderKit\robot_eye_anchors.json"
SCALE = 1.65

def dilate(m, r):
    out = m.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dy * dy <= r * r:
                out |= np.roll(np.roll(m, dy, 0), dx, 1)
    return out

def blur(a, sigma):
    k = int(sigma * 3)
    x = np.arange(-k, k + 1); g = np.exp(-x * x / (2 * sigma * sigma)); g /= g.sum()
    for ax in (0, 1):
        a = sum(np.roll(a, i, ax) * w for i, w in zip(x, g))
    return a

before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=FBX)
new = [o for o in bpy.data.objects if o not in before]
mesh_o = next(o for o in new if o.type == 'MESH')
me = mesh_o.data; mw = mesh_o.matrix_world
uv = me.uv_layers.active.data

img = bpy.data.images.load(SRC, check_existing=False)
W, H = img.size
px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)  # row 0 = bottom
R, G, B = px[..., 0], px[..., 1], px[..., 2]

# 1. visor faces -> uv mask
tris = []
vis_verts = set()
for p in me.polygons:
    c = mw @ p.center
    if c.y < -0.09 and 0.80 < c.z < 0.95 and abs(c.x) < 0.12:
        idx = list(p.loop_indices)
        for i in range(1, len(idx) - 1):
            tris.append([uv[idx[0]].uv[:], uv[idx[i]].uv[:], uv[idx[i + 1]].uv[:]])
        vis_verts.update(p.vertices)
mask = np.zeros((H, W), bool)
yy, xx = np.mgrid[0:H, 0:W]
for t in tris:
    t = np.array(t) * [W, H] - 0.5
    x0, y0 = np.floor(t.min(0)).astype(int) - 1; x1, y1 = np.ceil(t.max(0)).astype(int) + 1
    x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, W - 1), min(y1, H - 1)
    gx, gy = xx[y0:y1 + 1, x0:x1 + 1], yy[y0:y1 + 1, x0:x1 + 1]
    (ax, ay), (bx, by), (cx, cy) = t
    d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(d) < 1e-9: continue
    l1 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / d
    l2 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / d
    inside = (l1 >= -0.02) & (l2 >= -0.02) & (1 - l1 - l2 >= -0.02)
    mask[y0:y1 + 1, x0:x1 + 1] |= inside
mask = dilate(mask, 2)
wide = dilate(mask, 4)   # also catches texels in UV gaps between visor triangles

# 2. eye texels
eye = wide & ((np.minimum(G, B) - R) > 0.20) & (np.maximum(G, B) > 0.40)
eye = dilate(eye, 4) & wide
eye_core = eye
lum0 = px[..., :3].mean(-1)
# halo/glow and painted scribbles around the eyes: widen the paint-out region
region = dilate(eye, 14) & wide
# 3. fill = dark visor glass: darkest 30% of mask texels away from the eyes
cand = mask & ~dilate(eye, 20)
lum = px[..., :3].mean(-1)
sel = cand & (lum <= np.percentile(lum[cand], 30))
fill = np.median(px[sel][:, :3], axis=0)
out = px.copy()
out[region, :3] = fill
band = dilate(region, 6) & wide
blurred = np.stack([blur(out[..., c], 2.0) for c in range(3)], -1)
out[band, :3] = blurred[band]
eye = region
# keep unchanged outside the mask
out[~wide] = px[~wide]

res = bpy.data.images.new("noeyes_tmp", W, H, alpha=True)
res.pixels = out.ravel().tolist()
res.filepath_raw = DST; res.file_format = 'PNG'; res.save()

# 5. anchors: group eye vertices by uv containment and x sign
eye_uv_ok = lambda u: eye_core[min(max(int(u[1] * H), 0), H - 1), min(max(int(u[0] * W), 0), W - 1)]
pts = {}
for p in me.polygons:
    for li in p.loop_indices:
        if p.vertices[li - p.loop_start] in vis_verts and eye_uv_ok(uv[li].uv):
            v = mw @ me.vertices[me.loops[li].vertex_index].co
            pts[me.loops[li].vertex_index] = v * SCALE
res_json = {}
for name, sign in (("EyeL", 1), ("EyeR", -1)):
    P = np.array([tuple(v) for v in pts.values() if (v.x > 0) == (sign > 0)])
    res_json[name] = {"count": int(len(P)), "centre": P.mean(0).round(4).tolist(),
                      "min": P.min(0).round(4).tolist(), "max": P.max(0).round(4).tolist(),
                      "extent": (P.max(0) - P.min(0)).round(4).tolist()}
res_json["note"] = "model space x1.65, Blender coords (x right-of-model = EyeL +x, front = -y)"
json.dump(res_json, open(JSN, "w"), indent=2)
print("eye texels", int(eye.sum()), "fill", fill.tolist()); print(json.dumps(res_json))

bpy.data.images.remove(res); bpy.data.images.remove(img)
for o in new: bpy.data.objects.remove(o, do_unlink=True)
