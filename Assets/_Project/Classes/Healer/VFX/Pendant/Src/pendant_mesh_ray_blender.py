# 12/7 5회: Blender 안에서 OBJ를 직접 읽어(.blend는 안 엶) BVH, 앞(-Y→+Y)·뒤(+Y→-Y)에서 격자 광선 → 높이 지도 npz (front/back = 맞은 y, NaN = 빈 곳)
# 사용: blender -b --factory-startup --python pendant_mesh_ray_blender.py -- <모델.obj> <출력.npz> <칸 mm, 0.02>  → 다음은 pendant_from_mesh.py
import sys, time
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
argv = sys.argv[sys.argv.index('--') + 1:]
obj, out, step = argv[0], argv[1], float(argv[2])
t0 = time.time()
V = []; F = []
with open(obj, 'r', errors='replace') as f:
    for line in f:
        if line.startswith('v '):
            p = line.split(); V.append((float(p[1]), float(p[2]), float(p[3])))
        elif line.startswith('f '):
            p = line.split()[1:]
            F.append(tuple(int(q.split('/')[0]) - 1 for q in p))
print('parsed', len(V), len(F), round(time.time() - t0, 1), 's', flush=True)
bvh = BVHTree.FromPolygons(V, F, all_triangles=True)
Va = np.array(V)
mn, mx = Va.min(0), Va.max(0)
x0, z0 = mn[0] - 0.5, mn[2] - 0.5
nx = int((mx[0] + 0.5 - x0) / step) + 1; nz = int((mx[2] + 0.5 - z0) / step) + 1
print('grid', nx, nz, flush=True)
res = {}
for name, y0, dy in (('front', mn[1] - 5.0, 1.0), ('back', mx[1] + 5.0, -1.0)):
    t1 = time.time()
    H = np.full((nz, nx), np.nan, np.float32)
    d = Vector((0.0, dy, 0.0))
    rc = bvh.ray_cast
    for j in range(nz):
        z = z0 + (j + 0.5) * step
        row = H[j]
        for i in range(nx):
            loc, nrm, idx, dist = rc(Vector((x0 + (i + 0.5) * step, y0, z)), d, 20.0)
            if loc is not None:
                row[i] = loc[1]
    res[name] = H
    print(name, 'hits', int(np.isfinite(H).sum()), round(time.time() - t1, 1), 's', flush=True)
np.savez_compressed(out, front=res['front'], back=res['back'], x0=x0, z0=z0, step=step, mn=mn, mx=mx)
print('saved', out, round(time.time() - t0, 1), 's')
