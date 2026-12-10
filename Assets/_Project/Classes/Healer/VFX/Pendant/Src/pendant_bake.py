# 12/7 39차 펜던트 무늬 굽기 (2회 기획 "로우폴리 뒤진다. 무조건 내가 준 사진느낌으로", 3회 "무늬가 아직 좀 별로다. 좀 더 완벽하게")
# 3회: 매듭은 사진에서 직접 딴 것(pendant_trace.py → Src/pendant_knots.json)을 읽는다.
#  팔 셋 트리퀘트라·아래 긴 팔·고리 사분면 매듭 = 사진 능선에 붙인 줄 중심선 (엇갈림 위아래도 사진에서 판정)
#  고리는 오른쪽 아래 매듭을 네 사분면에 돌리거나 뒤집어 찍고, 사진 테두리 사이 빈 띠 가운데를 모델 고리 띠 가운데에 맞춘다
#  줄은 윗면이 판판하고 어깨만 둥근 띠. 뾰족한 끝은 두 줄을 늘여 가운데 축에서 잘라 날카롭게.
#  엇갈림: 위 줄 둘레 GAP(0.15mm)만 아래 줄을 자르고 그 틈은 바닥까지 안 파고(NOTCH_Z), 아래 줄은 엇갈림 둘레에서 살짝 낮아진다
#  (2회는 틈 0.4mm를 바닥까지 파서, 엇갈림이 몰린 트리퀘트라 가운데가 토막나고 점처럼 남았다)
#  테두리 = 팔 외곽 안쪽 띠 + 가운데 받침 둘레 + 고리 안·밖 테두리
# 출력(Pendant 폴더): T_HealerPendantNormal.png, T_HealerPendantMask.png(R 윗면 G 그늘 B 닳은 모서리 A 윗면 결/바닥 얼룩 밝기), Src/pendant_field.bytes(gzip: 헤더 + 메시용 높이·외곽 거리)
# 미리보기: 사진에 윗면 경계 겹치기, 간이 셰이딩을 사진 옆에
# 사용: python pendant_bake.py <ref1.png> <Pendant 폴더> <미리보기 폴더>  (먼저 python pendant_trace.py <ref1.png> <Src 폴더>)
import gzip, json, os, sys
import numpy as np
import cv2
from scipy import ndimage as ndi
from PIL import Image, ImageDraw

REF, OUT, PREV = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(os.path.join(OUT, 'Src'), exist_ok=True)
os.makedirs(PREV, exist_ok=True)

# ── 사진 좌표 (px) ↔ cm: 십자가 가운데 (CX, CY), 1px = S cm (옆 팔 끝까지 241px = 2.8cm) ──
CX, CY, S = 388.0, 646.0, 0.01162
def cm(px, py): return ((px - CX) * S, (CY - py) * S)

# ── 치수 (cm). HealerPendantVisual과 같아야 한다 (헤더로 확인) ──
D = dict(Top=2.67, Bottom=5.33, Side=2.80, HalfTopEnd=0.82, HalfSideEnd=0.81, HalfBottomEnd=0.94,
         HalfCenter=0.60, Fillet=0.33, RingIn=1.60, RingOut=2.21, CollarOut=0.50,
         TexX0=-4.3, TexY0=-5.6, TexSpan=8.6, N=1024)
N = D['N']
M = N * 2                       # 무늬는 2배로 계산해 줄인다
PX = D['TexSpan'] / N * 10.0    # 텍셀 mm
P2 = PX / 2
Z_FIELD = -1.00                 # 바닥 (테두리 윗면 0, mm. 12/7 2회 -0.8은 옆에서 무늬가 덜 솟아 보였다)
RE = 0.45                       # 바깥 모서리 둥글기 (mm)
W_BORDER = 1.55                 # 팔 테두리 띠 폭 (mm, 사진 12~13px)
W_RIM = 0.90                    # 고리 안·밖 테두리 (사진 8px)
R_HUB = 6.6                     # 가운데 받침 둘레 솟은 자리 반지름 (mm, 사진 0.65cm. 처음 8.0은 넓은 원판처럼 보였다)
RING_DROP = 0.20                # 고리는 십자가보다 낮다 (mm)
SAME = 1.0                      # 같은 줄로 보는 높낮이 차


def outline():
    T, B, Sd = D['Top'], D['Bottom'], D['Side']
    w, r = D['HalfCenter'], D['Fillet']; c = w + r
    p = []
    def arc(cx, cy, a0, a1, n=12):
        for i in range(1, n):
            a = a0 + (a1 - a0) * i / n
            p.append((cx + r * np.cos(a), cy + r * np.sin(a)))
    p += [(D['HalfTopEnd'], T), (-D['HalfTopEnd'], T), (-w, c)]; arc(-c, c, 0, -np.pi / 2); p.append((-c, w))
    p += [(-Sd, D['HalfSideEnd']), (-Sd, -D['HalfSideEnd']), (-c, -w)]; arc(-c, -c, np.pi / 2, 0); p.append((-w, -c))
    p += [(-D['HalfBottomEnd'], -B), (D['HalfBottomEnd'], -B), (w, -c)]; arc(c, -c, np.pi, np.pi / 2); p.append((c, -w))
    p += [(Sd, -D['HalfSideEnd']), (Sd, D['HalfSideEnd']), (c, w)]; arc(c, c, -np.pi / 2, -np.pi); p.append((w, c))
    return p


def sdf_of(mask, px_mm):
    return (ndi.distance_transform_edt(mask) - ndi.distance_transform_edt(~mask)) * px_mm


def down(a, k):
    n = a.shape[0] // k
    return a.reshape(n, k, n, k).mean(axis=(1, 3))


def to_px(x, y, m):
    return ((x - D['TexX0']) / D['TexSpan'] * m - 0.5, (y - D['TexY0']) / D['TexSpan'] * m - 0.5)


# ── 1) 외곽 거리 (4배로 그려 2배로) ──
M4 = N * 4
img = Image.new('L', (M4, M4), 0)
ImageDraw.Draw(img).polygon([to_px(x, y, M4) for x, y in outline()], fill=255)
cross4 = np.array(img) > 0
g4 = (np.arange(M4) + 0.5) / M4 * D['TexSpan']
r4 = np.hypot((D['TexX0'] + g4)[None, :], (D['TexY0'] + g4)[:, None])
ring4 = (r4 >= D['RingIn']) & (r4 <= D['RingOut'])
d_u = down(sdf_of(cross4 | ring4, PX / 4), 2).astype(np.float32)    # 2배 칸, mm, 안 +
d_c = down(sdf_of(cross4, PX / 4), 2).astype(np.float32)
del cross4, ring4, r4, g4
g2 = (np.arange(M) + 0.5) / M * D['TexSpan']
X = np.broadcast_to((D['TexX0'] + g2)[None, :], (M, M)); Y = np.broadcast_to((D['TexY0'] + g2)[:, None], (M, M))
Rmm = np.hypot(X, Y) * 10.0

# ── 2) 매듭 (12/7 3회: 사진에서 딴 pendant_knots.json을 읽는다, pendant_trace.py가 만든다) ──
KN = json.load(open(os.path.join(OUT, 'Src', 'pendant_knots.json'), encoding='utf-8'))
PS, PCX, PCY = KN['photo']['S'], KN['photo']['CX'], KN['photo']['CY']
assert abs(PS - S) < 1e-9 and PCX == CX and PCY == CY, 'pendant_knots.json 사진 좌표가 굽기와 다르다'
HW_KNOT = 0.74                  # 줄 반폭 (mm). 사진 위 팔 띠 반폭 5.2~5.4px = 0.60~0.63mm인데, 윗면(R>0.5) 경계가 e=+0.04mm이고 사진 띠가 어깨까지 밝아
                                # 사진 띠와 겹침(IoU)이 0.62→0.66→0.70→0.74에서 위 팔 0.721→0.755→0.777→0.782로 올랐다 (0.62는 윗면 넓이가 사진의 79%)
GAP = 0.15                      # 엇갈림 틈 (mm). 2회 0.40은 아래 줄이 굵게 잘려 끊겨 보였다 (사진은 가는 그림자 줄)
NOTCH_Z = -0.55                 # 엇갈림 틈 바닥 (mm). 바닥(-1)까지 파지 않는다
DIP, DIP_R = 0.12, 1.2          # 아래로 지나가는 줄이 엇갈림 둘레에서 살짝 낮아짐 (mm)
TIP_CAP = 0.55                  # 뾰족한 끝이 줄 가운데 만남점 너머로 나가는 길이 (mm)


def px2cm(P):
    P = np.asarray(P, float); return np.stack([(P[:, 0] - CX) * S, (CY - P[:, 1]) * S], 1)


def to_ij(x, y):   # cm → 2배 칸 (열, 행) 실수
    return (x - D['TexX0']) / D['TexSpan'] * M - 0.5, (y - D['TexY0']) / D['TexSpan'] * M - 0.5


def seg_dist(P, sl, R_mm):
    """꺾은선 P(cm)까지 거리(mm), 칸 조각 sl 안. 선분마다 둘레 R_mm만 계산"""
    xs, ys = X[sl], Y[sl]
    d = np.full(xs.shape, np.inf, np.float32)
    j0, i0 = sl[0].start, sl[1].start
    R = R_mm / 10.0
    for k in range(len(P) - 1):
        a, b = P[k], P[k + 1]
        ci0, cj0 = to_ij(min(a[0], b[0]) - R, min(a[1], b[1]) - R); ci1, cj1 = to_ij(max(a[0], b[0]) + R, max(a[1], b[1]) + R)
        r0, r1 = max(int(cj0) - j0, 0), min(int(cj1) + 2 - j0, xs.shape[0]); c0, c1 = max(int(ci0) - i0, 0), min(int(ci1) + 2 - i0, xs.shape[1])
        if r0 >= r1 or c0 >= c1: continue
        xx, yy = xs[r0:r1, c0:c1], ys[r0:r1, c0:c1]
        ab = b - a; L2 = max(ab @ ab, 1e-12)
        t = np.clip(((xx - a[0]) * ab[0] + (yy - a[1]) * ab[1]) / L2, 0, 1)
        dd = np.hypot(xx - (a[0] + ab[0] * t), yy - (a[1] + ab[1] * t)) * 10.0
        d[r0:r1, c0:c1] = np.minimum(d[r0:r1, c0:c1], dd)
    return d


def unit(v): return v / np.linalg.norm(v)


def motif(kn, report, hw=None, dip_r=DIP_R):
    """줄 → 칸 조각 sl과 (높이 z 후보, 솟음 e, 틈 바닥) — 뾰족한 끝은 날카롭게, 엇갈림은 위 줄 둘레 GAP만 아래 줄을 판다
    hw: 줄마다 반폭 mm (없으면 HW_KNOT). 고리 매듭은 팔의 반 크기라 줄 폭·낮아지는 둘레(dip_r)를 따로 준다"""
    st = [px2cm(P) for P in kn['strands']]
    hw = [HW_KNOT] * len(st) if hw is None else list(hw)
    # 뾰족한 끝: 두 줄을 끝 너머로 곧게 늘이고, 끝의 가운데 축에서 자른다 (둥근 끝 → 바깥 모서리가 축에서 만나는 뾰족한 끝)
    clips = []
    TIP_STRAIGHT = 12            # 끝 6px(점 12개)는 곧게: 사진 능선에 붙인 뒤 끝을 고정해서 마지막 1~2px가 갈고리처럼 휘었다
    for tp in kn['tips']:
        for i, e in (tp['a'], tp['b']):
            P = st[i]; k = TIP_STRAIGHT
            if e == 0: P[:k] = P[0] + (P[k] - P[0]) * np.linspace(0, 1, k, endpoint=False)[:, None]
            else: P[-k:] = P[-1] + (P[-k - 1] - P[-1]) * np.linspace(0, 1, k, endpoint=False)[::-1, None]
    ext = [list(map(np.array, P)) for P in st]
    for tp in kn['tips']:
        (ia, ea), (ib, eb) = tp['a'], tp['b']
        T = px2cm([tp['p']])[0]
        def outdir(i, e):
            P = st[i]; return unit(P[0] - P[TIP_STRAIGHT]) if e == 0 else unit(P[-1] - P[-1 - TIP_STRAIGHT])
        da, db = outdir(ia, ea), outdir(ib, eb)
        a = unit(da + db)
        ang = np.arccos(np.clip(-da @ -db, -1, 1))          # 끝의 벌어진 각
        Lx = min(HW_KNOT / 10 / max(np.tan(ang / 2), 0.2), 4 * HW_KNOT / 10) + 0.01
        for i, e, d_ in ((ia, ea, da), (ib, eb, db)):
            extra = [T + d_ * Lx * f for f in (0.5, 1.0)]
            if e == 0: ext[i] = extra[::-1] + ext[i]
            else: ext[i] = ext[i] + extra
            side = np.sign(a[0] * (-d_[1]) - a[1] * (-d_[0]))
            clips.append((i, T, a, side, Lx + HW_KNOT / 10 + 0.03))
    ext = [np.array(P) for P in ext]
    allp = np.vstack(ext); pad = 0.2
    i0, j0 = to_ij(allp[:, 0].min() - pad, allp[:, 1].min() - pad); i1, j1 = to_ij(allp[:, 0].max() + pad, allp[:, 1].max() + pad)
    sl = (slice(max(int(j0), 0), min(int(j1) + 2, M)), slice(max(int(i0), 0), min(int(i1) + 2, M)))
    xs, ys = X[sl], Y[sl]
    dist = [seg_dist(P, sl, h + 1.2) for P, h in zip(ext, hw)]
    es = [h - d for h, d in zip(hw, dist)]
    for i, T, a, side, rr in clips:
        near = np.hypot(xs - T[0], ys - T[1]) < rr
        sd = side * (a[0] * (ys - T[1]) - a[1] * (xs - T[0])) * 10.0 + 0.12   # 축 너머 0.12mm 겹쳐서 두 줄 사이에 금이 안 생기게
        cap = TIP_CAP - ((xs - T[0]) * a[0] + (ys - T[1]) * a[1]) * 10.0     # 끝 너머 TIP_CAP에서 막는다 (사진 끝은 줄 가운데 만남점에서 5~6px)
        es[i] = np.where(near, np.minimum(np.minimum(es[i], sd), cap), es[i])
    tops = [np.zeros(xs.shape, np.float32) for _ in st]
    notch = np.full(xs.shape, -9.0, np.float32)
    for c in kn['crossings']:
        o, u = c['over'], c['under']; p = px2cm([c['p']])[0]
        def tdir(P):
            k = int(np.argmin(np.hypot(P[:, 0] - p[0], P[:, 1] - p[1]))); return unit(P[min(k + 3, len(P) - 1)] - P[max(k - 3, 0)])
        to_, tu_ = tdir(st[o]), tdir(st[u]); sn = max(abs(to_[0] * tu_[1] - to_[1] * tu_[0]), 0.25)
        rr = ((hw[o] + GAP) / sn + hw[u] + 0.3) / 10.0
        dp = np.hypot(xs - p[0], ys - p[1])
        win = dp < rr
        eu0 = es[u].copy()
        cut = dist[o] - (hw[o] + GAP)
        es[u] = np.where(win, np.minimum(es[u], cut), es[u])
        notch = np.where(win & (eu0 > -0.04) & (dist[o] > hw[o] - 0.1), NOTCH_Z, notch)
        tops[u] = tops[u] - DIP * np.exp(-(dp * 10.0 / dip_r) ** 2)
    zc = np.full(xs.shape, Z_FIELD, np.float32)
    for e_, t_ in zip(es, tops):
        zc = np.maximum(zc, Z_FIELD + (t_ - Z_FIELD) * up(e_))
    report.append(len(kn['crossings']))
    return sl, zc, np.max(np.stack(es), axis=0), notch


def smoothstep(a, b, x):
    k = np.clip((x - a) / (b - a), 0, 1); return k * k * (3 - 2 * k)


def up(e): return smoothstep(-0.06, 0.14, e)   # 윗면이 넓고 어깨가 좁은 주물 띠 (사진)


z_knot = np.full((M, M), -9.0, np.float32)
e_knot = np.full((M, M), -9.0, np.float32)
notch_all = np.full((M, M), -9.0, np.float32)
crossings = []
for name, kn in KN['knots'].items():
    sl, zc, em, nt = motif(kn, crossings)
    z_knot[sl] = np.maximum(z_knot[sl], zc); e_knot[sl] = np.maximum(e_knot[sl], em); notch_all[sl] = np.maximum(notch_all[sl], nt)
print('crossings per motif', dict(zip(KN['knots'].keys(), crossings)))

# 고리 사분면 매듭: 오른쪽 아래에서 딴 줄을 사분면 가운데 각도로 돌리고(왼쪽 둘은 각도를 뒤집어) 찍는다 (정확히 90도 대칭)
#  지름: 사진 고리 테두리 사이 빈 띠 가운데 → 모델 테두리 사이 가운데 (사진 테두리가 모델보다 2px쯤 바깥이라)
#  (12/7 처음엔 사진 평균 무늬 PNG를 문턱으로 찍었는데, 문턱 모양이 얼룩지고 안쪽 테두리까지 무게중심에 들어가 2px 바깥으로 밀렸다)
RG = KN['ring']; RK = RG['knot']
r_mm_in, r_mm_out = D['RingIn'] * 10, D['RingOut'] * 10
mz = ((r_mm_in + W_RIM) + (r_mm_out - W_RIM)) / 2 / 10 / S
r_shift = mz - (RG['zone_px'][0] + RG['zone_px'][1]) / 2


def ring_map(P, c, flip):
    P = np.asarray(P, float)
    r = np.hypot(P[:, 0] - CX, CY - P[:, 1]) + r_shift
    th = np.degrees(np.arctan2(CY - P[:, 1], P[:, 0] - CX)) - RG['ref_center_deg']
    th = np.radians(c - th if flip else c + th)
    return np.stack([CX + r * np.cos(th), CY - r * np.sin(th)], 1)


HW_RING_K = [max(h, 2.0) * S * 10 + 0.12 for h in RK['hw_px']]      # 사진 띠 반폭 + 0.12 (팔과 같은 이유, 오른쪽 아래 겹침 0.69→0.74→0.77). 가운데 지그재그 줄은 사진에서 가늘고 어두워 2px 아래로 재진다
z_ring = np.full((M, M), -9.0, np.float32)
e_ring = np.full((M, M), -9.0, np.float32)
notch_ring = np.full((M, M), -9.0, np.float32)
rcount = []
for q, rq in RG['quadrants'].items():
    kq = dict(strands=[ring_map(P, rq['center'], rq['flip']) for P in RK['strands']],
              crossings=[dict(c, p=ring_map([c['p']], rq['center'], rq['flip'])[0]) for c in RK['crossings']], tips=[])
    sl, zc, em, nt = motif(kq, rcount, hw=HW_RING_K, dip_r=0.6)
    z_ring[sl] = np.maximum(z_ring[sl], zc); e_ring[sl] = np.maximum(e_ring[sl], em); notch_ring[sl] = np.maximum(notch_ring[sl], nt)
print('ring knot r shift px', round(r_shift, 2), 'hw mm', np.round(HW_RING_K, 3).tolist(), 'junctions per quadrant', rcount)


# ── 4) 높이 (mm) ──
in_cross = d_c > 0
ring_only = (d_u > 0) & ~in_cross
e = np.full((M, M), -9.0, np.float32)
e = np.maximum(e, np.where(in_cross, W_BORDER - d_c, -9))                       # 팔 테두리
e = np.maximum(e, R_HUB - Rmm)                                                   # 가운데 받침 둘레
e = np.maximum(e, np.where(ring_only, W_RIM - (Rmm - r_mm_in), -9))             # 고리 안 테두리
e = np.maximum(e, np.where(ring_only, W_RIM - (r_mm_out - Rmm), -9))            # 고리 밖 테두리
z = Z_FIELD + (0 - Z_FIELD) * up(e)
z = np.maximum(z, np.where(in_cross, z_knot, -9))                               # 팔 매듭 (줄마다 높이)
z = np.maximum(z, np.where(in_cross, notch_all, -9))                            # 엇갈림 틈 바닥
e = np.maximum(e, np.where(in_cross, e_knot, -9))
z = np.maximum(z, np.where(ring_only, z_ring, -9))                              # 고리 매듭
z = np.maximum(z, np.where(ring_only, notch_ring, -9))
e = np.maximum(e, np.where(ring_only, e_ring, -9))
up_k = up(e)
# 십자가가 고리 위에 얹힌 단차 + 이음매 홈
z -= RING_DROP * (1 - smoothstep(0.0, 0.12, d_c))
seam = (d_u > 0.3) & (np.abs(d_c) < 0.18)
z = np.where(seam, np.minimum(z, -0.45 + np.abs(d_c) * 1.5), z)
zm = z.copy()
rng = np.random.default_rng(39)
def noise(cells, m):
    return cv2.resize(rng.random((cells, cells)).astype(np.float32), (m, m), interpolation=cv2.INTER_CUBIC)
grain = 0.5 * noise(48, M) + 0.3 * noise(180, M) + 0.2 * ndi.gaussian_filter(rng.random((M, M)).astype(np.float32), 1.0) * 2.5
grain = (grain - grain.min()) / (grain.max() - grain.min())
z = z + (1 - up_k) * (grain - 0.5) * 0.07 + up_k * (grain - 0.5) * 0.012
# 바닥 얼룩 (4회 기획 "깊은 부분이 사진은 사실감 있는데 너가 만든건 갈색 통일"): 사진 바닥은 갈색이 아니라 거의 무채색 산화은.
#  솟은 벽에서 0.45~0.8mm는 짙고(L 중앙 16.5), 트인 바닥 가운데로 갈수록 닦여 밝다(1.1~1.6mm 28, 그 너머 34). 그 위에 밝은 얼룩이 군데군데.
#  벽 거리는 부드럽게만 쓰고(줄 모양 자국 X) 얼룩은 펜던트 전체에 깐 노이즈(3·1.2·0.5mm). 마스크 A에 바닥은 이 값, 윗면은 결(grain)
PXM = D['TexSpan'] * 10.0 / M
dwall = ndi.distance_transform_edt(up_k < 0.5) * PXM
open_t = smoothstep(0.3, 1.8, dwall)
blt = 0.5 * noise(29, M) + 0.3 * noise(72, M) + 0.2 * noise(170, M)
blt = (blt - blt.mean()) / blt.std()
patch = smoothstep(-0.9, 1.8, blt + 1.2 * (open_t - 0.5))                     # 경계 없는 구름 얼룩 (0.1~1.3은 하얀 반점처럼 딱딱했다)
tone = np.clip(0.1 + 0.3 * open_t + 0.45 * patch + 0.2 * (grain - 0.5), 0, 1).astype(np.float32)


def round_edge(zz, dd_full):
    dd = np.clip(dd_full, 0, RE)
    cap = -RE + np.sqrt(np.maximum(RE * RE - (RE - dd) ** 2, 0))
    return np.where(dd_full > 0, np.minimum(zz, cap), -RE)


z = round_edge(z, d_u)
zm = round_edge(ndi.gaussian_filter(zm, 2.0), d_u)

# ── 5) 1024로 줄여 노멀·마스크 ──
z1 = down(z, 2).astype(np.float32); zm1 = down(zm, 2).astype(np.float32); du1 = down(d_u, 2).astype(np.float32)
g1 = down(grain, 2); upk1 = down(up_k, 2); tone1 = down(tone, 2)
gy, gx = np.gradient(z1, PX)
gx = np.clip(gx, -8, 8); gy = np.clip(gy, -8, 8)
nrm = np.dstack([-gx, -gy, np.ones_like(z1)]); nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
raised = smoothstep(-0.62, -0.15, z1)
cav = np.maximum(0, ndi.gaussian_filter(z1, 0.25 / PX) - z1) * 1.3 + np.maximum(0, ndi.gaussian_filter(z1, 0.9 / PX) - z1) * 0.45
ao = np.clip(1 - cav, 0.2, 1)
wear = np.clip((z1 - ndi.gaussian_filter(z1, 0.15 / PX)) * 7, 0, 1)
a_ch = raised * g1 + (1 - raised) * tone1                                      # 윗면 결 / 바닥 얼룩 밝기
mask = np.dstack([raised, ao, wear, a_ch])
outside = du1 <= -0.3
mask[outside] = [1, 1, 0, 0.5]; nrm[outside] = [0, 0, 1]
mask[:64, :64] = [1, 1, 0, 0.5]; nrm[:64, :64] = [0, 0, 1]


def save_rgb(path, a):
    a8 = np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
    Image.fromarray(np.flipud(a8)).save(path)


save_rgb(os.path.join(OUT, 'T_HealerPendantNormal.png'), nrm * 0.5 + 0.5)
save_rgb(os.path.join(OUT, 'T_HealerPendantMask.png'), mask)
hdr = dict(D); hdr.update(PX=PX, Z_FIELD=Z_FIELD, RE=RE, ZQ=10000, DQ=500, note='rows from bottom (v up); int16 height mm*ZQ (rim top 0) then int16 outline distance mm*DQ (inside +)')
with gzip.open(os.path.join(OUT, 'Src', 'pendant_field.bytes'), 'wb') as f:
    hb = json.dumps(hdr).encode('utf-8')
    f.write(len(hb).to_bytes(4, 'little')); f.write(hb)
    f.write(np.clip(np.round(zm1 * 10000), -32767, 32767).astype('<i2').tobytes())
    f.write(np.clip(np.round(du1 * 500), -32767, 32767).astype('<i2').tobytes())
print('z range', float(z1[du1 > 0].min()), float(z1[du1 > 0].max()), 'raised share', round(float(raised[du1 > 0].mean()), 3))

# ── 미리보기 ──
ph = cv2.imread(REF, cv2.IMREAD_COLOR)
crop = (100, 270, 680, 1120)
ov = ph.copy()
# 윗면(R>0.5) 경계를 사진 위에 (초록)
inv_x0 = ((np.arange(ph.shape[1]) - CX) * S - D['TexX0']) / D['TexSpan'] * N - 0.5
inv_y0 = ((CY - np.arange(ph.shape[0])) * S - D['TexY0']) / D['TexSpan'] * N - 0.5
mx0, my0 = np.meshgrid(inv_x0.astype(np.float32), inv_y0.astype(np.float32))
rp = cv2.remap(raised.astype(np.float32), mx0, my0, cv2.INTER_LINEAR) > 0.5
edge = rp ^ cv2.erode(rp.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)
ov[edge] = (0, 255, 0)
for kn in list(KN['knots'].values()) + [dict(strands=[ring_map(P, rq['center'], rq['flip']) for P in RK['strands']]) for rq in RG['quadrants'].values()]:
    for P in kn['strands']:
        cv2.polylines(ov, [np.round(np.array(P)).astype(np.int32)], False, (255, 0, 255), 1, cv2.LINE_AA)
ol = np.array([(CX + x / S, CY - y / S) for x, y in outline()], np.int32)
cv2.polylines(ov, [ol], True, (0, 0, 255), 1, cv2.LINE_AA)
cv2.imwrite(os.path.join(PREV, 'overlay.png'), ov[crop[1]:crop[3], crop[0]:crop[2]])
np.save(os.path.join(PREV, 'raised_on_photo.npy'), rp)
# 간이 셰이딩 (위 왼쪽 빛, 은)
Lv = np.array([-0.4, 0.5, 0.77]); Lv /= np.linalg.norm(Lv)
Hv = Lv + np.array([0, 0, 1]); Hv /= np.linalg.norm(Hv)
ndl = np.clip((nrm * Lv).sum(2), 0, 1); ndh = np.clip((nrm * Hv).sum(2), 0, 1)
alb = 0.2 * (0.45 + 1.1 * tone1) * (1 - raised) + 0.85 * (0.9 + 0.1 * g1) * raised
sh = (alb * (0.25 + 0.75 * ndl) + raised * 0.9 * ndh ** 60 + 0.15 * ndh ** 8) * ao
sh = np.where(du1 > 0, sh, 0.35).astype(np.float32)
inv_x = ((np.arange(ph.shape[1]) - CX) * S - D['TexX0']) / D['TexSpan'] * N - 0.5
inv_y = ((CY - np.arange(ph.shape[0])) * S - D['TexY0']) / D['TexSpan'] * N - 0.5
mx, my = np.meshgrid(inv_x.astype(np.float32), inv_y.astype(np.float32))
sh_ph = cv2.remap(sh, mx, my, cv2.INTER_LINEAR, borderValue=0.35)
sh_rgb = cv2.cvtColor(np.clip(sh_ph * 255, 0, 255).astype(np.uint8), cv2.COLOR_GRAY2BGR)
side = np.concatenate([ph[crop[1]:crop[3], crop[0]:crop[2]], sh_rgb[crop[1]:crop[3], crop[0]:crop[2]]], axis=1)
cv2.imwrite(os.path.join(PREV, 'shade_vs_ref.png'), side)
tn_ph = cv2.remap(np.where(du1 > 0, a_ch * (1 - raised), 0).astype(np.float32), mx, my, cv2.INTER_LINEAR, borderValue=0)
tn_rgb = cv2.cvtColor(np.clip(tn_ph * 255, 0, 255).astype(np.uint8), cv2.COLOR_GRAY2BGR)
cv2.imwrite(os.path.join(PREV, 'floor_tone_vs_ref.png'), np.concatenate([ph[crop[1]:crop[3], crop[0]:crop[2]], tn_rgb[crop[1]:crop[3], crop[0]:crop[2]]], axis=1))
fl_ = (du1 > 0.6) & (raised < 0.1)
print('floor tone pct 5/25/50/75/95', np.percentile(tone1[fl_], [5, 25, 50, 75, 95]).round(2))
print('previews ->', PREV)
