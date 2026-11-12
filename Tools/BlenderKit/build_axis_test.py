import sys
KIT = "D:/Unity/Unity Code/Stateless/Tools/BlenderKit"
if KIT not in sys.path:
    sys.path.insert(0, KIT)
import importlib
import kit_common as kc
importlib.reload(kc)

kc.reset_scene()
body = kc.box("Body", (1, 1, 1), (0, 0.5, 0), "M_Wall")
mx = kc.box("MarkX", (0.2, 0.2, 0.2), (0.8, 0.5, 0), "M_AccentSolid")
my = kc.box("MarkY", (0.2, 0.2, 0.2), (0, 1.3, 0), "M_AccentLiquid")
mz = kc.box("MarkZ", (0.2, 0.2, 0.2), (0, 0.5, 0.8), "M_AccentGas")
centers = {"Body": (0, 0.5, 0), "MarkX": (0.8, 0.5, 0), "MarkY": (0, 1.3, 0), "MarkZ": (0, 0.5, 0.8)}
objs = [body, mx, my, mz]
for o in objs:
    kc.set_origin(o, centers[o.name])
bmin, bmax = kc.unity_bbox(body)
dims = tuple(round(bmax[i] - bmin[i], 4) for i in range(3))
assert all(abs(d - 1.0) < 0.01 for d in dims), dims
print("Body dims (Unity axes)", dims, "Blender dimensions", tuple(round(v, 4) for v in body.dimensions))
for o in objs:
    print(o.name, "blender loc", tuple(round(v, 3) for v in o.location), "tris", kc.tri_count(o))
print("exported", kc.export(objs, "Structure/SM_AxisTest.fbx"))
