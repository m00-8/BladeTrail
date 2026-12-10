# 12/7 39차 3회 펜던트 무늬 따기 (기획 "무늬가 아직 좀 별로다. 좀 더 완벽하게")
# 예시 사진(ref1)에서 매듭 줄을 직접 딴다. 결과는 pendant_bake.py가 읽는다:
#  pendant_knots.json: 팔 셋(트리퀘트라)·아래 팔 매듭의 줄 중심선(사진 px), 줄 반폭, 엇갈림(어느 줄이 위인지), 뾰족한 끝
#  고리 매듭: 오른쪽 아래 사분면 줄 중심선 + 네 사분면이 그것을 돌리거나 뒤집은 꼴인지(평균 무늬 맞추기로 판정) + 사진 테두리 사이 빈 띠
# 방법:
#  1) 사진 밝기를 국소 대비로 나눠 밝은 띠(줄 윗면)를 고르고, 그 거리 변환 능선 = 줄 가운데
#  2) 줄마다 사진 3~9배 확대에서 읽은 점(아래 WAY_*)을 곡선으로 잇고, 법선 ±4px 안 능선으로 옮긴 뒤 길이 따라 매끈하게
#     (엇갈림 근처·끝은 옮기지 않음. 좌우 대칭 평균은 안 한다: 사진의 대칭 중심이 부위마다 386.5~390.5px라 평균하면 줄이 2px 벗어났다)
#  3) 엇갈림 위아래 = 상대 줄 몸통 바로 바깥(틈 자리)에 사진 띠가 이어지면 위
#  4) 고리 무늬: 네 사분면이 오른쪽 아래를 돌리거나(오른 위) 좌우로 뒤집은(왼쪽 둘) 꼴인지 극좌표로 펴서 맞춰 보고, 줄은 오른쪽 아래에서 손으로 읽는다
# 사용: python pendant_trace.py <ref1.png> <Src 폴더> [미리보기 폴더]
import json, os, sys
import numpy as np, cv2
from scipy import ndimage as ndi

REF, OUT = sys.argv[1], sys.argv[2]
PREV = sys.argv[3] if len(sys.argv) > 3 else None
S, CX, CY = 0.01162, 388.0, 646.0          # 사진 1px = S cm, 십자가 가운데 (pendant_bake.py와 같음)
Z = 3                                       # 사진 3배 칸에서 계산
D = dict(Top=2.67, Bottom=5.33, Side=2.80, HalfTopEnd=0.82, HalfSideEnd=0.81, HalfBottomEnd=0.94,
         HalfCenter=0.60, Fillet=0.33, RingIn=1.60, RingOut=2.21)

# ── 사진 줄 나누기 ──
ph = cv2.imread(REF)
H, W = ph.shape[:2]
HZ, WZ = H * Z, W * Z
L = cv2.resize(cv2.cvtColor(ph, cv2.COLOR_BGR2LAB)[:, :, 0].astype(np.float32), (WZ, HZ), interpolation=cv2.INTER_CUBIC)


def local_norm(sig_px, blur_px):
    mu = cv2.GaussianBlur(L, (0, 0), sig_px * Z)
    sd = np.sqrt(cv2.GaussianBlur((L - mu) ** 2, (0, 0), sig_px * Z)) + 4
    return cv2.GaussianBlur((L - mu) / sd, (0, 0), blur_px * Z)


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


nrm = local_norm(12, 0.8)
poly = np.array([((CX + x / S + 0.5) * Z - 0.5, (CY - y / S + 0.5) * Z - 0.5) for x, y in outline()], np.float32)
cross = np.zeros((HZ, WZ), np.uint8); cv2.fillPoly(cross, [np.round(poly * 16).astype(np.int32)], 1, cv2.LINE_8, 4); cross = cross > 0
dc = ndi.distance_transform_edt(cross) / Z * S * 10
jj, ii = np.meshgrid((np.arange(WZ) + 0.5) / Z - 0.5, (np.arange(HZ) + 0.5) / Z - 0.5)
Rmm = np.hypot((jj - CX) * S, (CY - ii) * S) * 10
del jj, ii
field = cross & (dc > 1.9) & (Rmm > 7.2)       # 팔 테두리 띠 안쪽, 가운데 받침 밖
seg = (nrm > 0.0) & field
seg = ndi.binary_opening(seg, np.ones((3, 3)))
lab, n = ndi.label(seg); sz = ndi.sum(seg, lab, range(1, n + 1))
seg = np.isin(lab, 1 + np.nonzero(sz >= 60 * Z * Z)[0])
dt = ndi.distance_transform_edt(seg).astype(np.float32)
dts = cv2.GaussianBlur(dt, (0, 0), 0.7 * Z)
segf = seg.astype(np.float32)


def samp(a, x, y):
    x = np.asarray(x, float); y = np.asarray(y, float); sh = x.shape
    return ndi.map_coordinates(a, [(y.ravel() + 0.5) * Z - 0.5, (x.ravel() + 0.5) * Z - 0.5], order=1, mode='nearest').reshape(sh)


def catmull(pts, step=0.5):
    P = np.array(pts, float); P = np.vstack([P[0] * 2 - P[1], P, P[-1] * 2 - P[-2]]); out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        k = max(int(np.linalg.norm(p2 - p1) / step), 2)
        for tt in np.linspace(0, 1, k, endpoint=False):
            t2, t3 = tt * tt, tt ** 3
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * tt + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(P[-2]); return np.array(out)


def resample(P, step=0.5):
    sl = np.hypot(*np.diff(P, axis=0).T); t = np.concatenate([[0], np.cumsum(sl)])
    k = max(int(t[-1] / step), 2); u = np.linspace(0, t[-1], k + 1)
    return np.stack([np.interp(u, t, P[:, 0]), np.interp(u, t, P[:, 1])], 1)


def smooth_path(P, sigma):
    P = resample(P, 0.5); k = sigma / 0.5
    Q = np.stack([ndi.gaussian_filter1d(P[:, i], k, mode='nearest') for i in range(2)], 1)
    w = np.clip(np.minimum(np.arange(len(P)), np.arange(len(P))[::-1]) / (2 * k), 0, 1)[:, None]
    return P * (1 - w) + Q * w


def fit_smooth(P, spacing, tol, rounds=4):
    """능선에 붙인 점을 최소제곱 3차 스플라인으로 다시 맞춘다. 마디는 spacing px마다, 맞춘 선이 tol px 넘게 벗어나는 구간에만 마디를 더 (양 끝 고정).
    (12/7 기획 "무늬들이 매끈하지 않고 삐뚤빼뚤": 점마다 사진 능선을 따라가서 사진 얼룩·반사 때문에 30~40px 길이로 1~2px 출렁였다.
     가우스로 문지르면 고리·뾰족한 끝이 오그라들고, 마디 10px 고르게는 출렁임이 그대로 남아서 성긴 마디 + 꺾이는 곳만 촘촘히)"""
    from scipy.interpolate import make_lsq_spline
    P = resample(np.asarray(P, float), 0.5)
    sl = np.hypot(*np.diff(P, axis=0).T); t = np.concatenate([[0], np.cumsum(sl)]); Lt = t[-1]
    inner = list(np.linspace(0, Lt, max(int(round(Lt / spacing)), 1) + 1)[1:-1])
    w = np.ones(len(t)); w[0] = w[-1] = 1e4
    for r in range(rounds + 1):
        kn = np.concatenate([[0.0] * 4, sorted(inner), [Lt] * 4])
        sx = make_lsq_spline(t, P[:, 0], kn, k=3, w=w); sy = make_lsq_spline(t, P[:, 1], kn, k=3, w=w)
        dev = np.hypot(sx(t) - P[:, 0], sy(t) - P[:, 1])
        edges = np.concatenate([[0], sorted(inner), [Lt]])
        add = [(a + b) / 2 for a, b in zip(edges[:-1], edges[1:]) if b - a > 4 and dev[(t >= a) & (t <= b)].max() > tol]
        if not add or r == rounds: break
        inner += add
    u = np.linspace(0, Lt, max(int(Lt / 0.5), 2) + 1)
    Q = np.stack([sx(u), sy(u)], 1); Q[0], Q[-1] = P[0], P[-1]
    return Q


def smooth01(x):
    x = np.clip(x, 0, 1); return x * x * (3 - 2 * x)


def snap(P, excl, excl_r=8.0, iters=5, lat=4.0, sig=9.0, field=None, ramp=18.0, sig_in=1.5, sig_out=3.0, edge_ok=False):
    """줄 가운데를 사진 능선으로: 법선 ±lat 안 최대, 엇갈림 근처·끝은 빼고, 변위를 길이 따라 부드럽게 (한 번에 1.2px까지)
    고리 매듭은 팔의 반 크기라 lat·sig·ramp·마지막 매끈함을 줄여 부른다 (그대로 쓰면 옆 줄로 뛰고 반지름 6px 고리가 쪼그라든다)"""
    fld = dts if field is None else field
    P = resample(np.asarray(P, float), 0.5)
    offs = np.arange(-lat, lat + 1e-6, 0.25)
    for _ in range(iters):
        T = np.gradient(P, axis=0); T /= np.linalg.norm(T, axis=1, keepdims=True); N = np.stack([-T[:, 1], T[:, 0]], 1)
        prof = samp(fld, P[:, 0:1] + N[:, 0:1] * offs[None], P[:, 1:2] + N[:, 1:2] * offs[None]) - 0.15 * Z * (offs[None] / lat) ** 2
        k = np.argmax(prof, 1); o = offs[k]
        w = (prof[np.arange(len(P)), k] > 1.0 * Z).astype(float)
        if not edge_ok: w[(k == 0) | (k == len(offs) - 1)] = 0      # 고리는 끝에 걸려도 그쪽으로 조금씩 (손으로 읽은 점이 2~3px 빗나가 있었다)
        for c in excl: w[np.hypot(P[:, 0] - c[0], P[:, 1] - c[1]) < excl_r] = 0
        w[:3] = 0; w[-3:] = 0; o[:3] = 0; o[-3:] = 0
        kk = sig / 0.5
        dl = ndi.gaussian_filter1d(o * w, kk, mode='nearest') / (ndi.gaussian_filter1d(w, kk, mode='nearest') + 1e-6)
        dl *= smooth01(np.minimum(np.arange(len(P)), np.arange(len(P))[::-1]) / ramp)   # 끝 9px에 걸쳐 0으로 (3px로 하면 끝이 갈고리처럼 휘었다)
        P = smooth_path(resample(P + N * np.clip(dl, -1.2, 1.2)[:, None], 0.5), sig_in)
    return smooth_path(P, sig_out)


def seg_x(P, Q):
    a = P[:-1][:, None, :]; b = P[1:][:, None, :]; c = Q[:-1][None, :, :]; d = Q[1:][None, :, :]
    r = b - a; sv = d - c; den = r[..., 0] * sv[..., 1] - r[..., 1] * sv[..., 0]; qp = c - a
    with np.errstate(divide='ignore', invalid='ignore'):
        t = (qp[..., 0] * sv[..., 1] - qp[..., 1] * sv[..., 0]) / den; u = (qp[..., 0] * r[..., 1] - qp[..., 1] * r[..., 0]) / den
    ok = (np.abs(den) > 1e-12) & (t >= 0) & (t <= 1) & (u >= 0) & (u <= 1)
    I, J = np.nonzero(ok)
    return [(a[i, 0] + r[i, 0] * t[i, j], i + t[i, j], j + u[i, j]) for i, j in zip(I, J)]


def crossings(st, end_skip=10.0):
    out = []
    for i in range(len(st)):
        for j in range(i + 1, len(st)):
            for pt, fi, fj in seg_x(st[i], st[j]):
                li, lj = fi * 0.5, fj * 0.5
                if min(li, (len(st[i]) - 1) * 0.5 - li) < end_skip or min(lj, (len(st[j]) - 1) * 0.5 - lj) < end_skip: continue
                out.append((pt, i, j, fi, fj))
    return out


def tangent(P, f):
    k = int(round(f)); T = P[min(k + 2, len(P) - 1)] - P[max(k - 2, 0)]; return T / np.linalg.norm(T)


def over_under(st, X, hw_px, sf=None):
    sf = segf if sf is None else sf
    res = []
    for pt, i, j, fi, fj in X:
        Ti, Tj = tangent(st[i], fi), tangent(st[j], fj)
        sn = max(abs(Ti[0] * Tj[1] - Ti[1] * Tj[0]), 0.3)
        sc = []
        for T in (Ti, Tj):
            ds = np.linspace(hw_px * 0.9, hw_px * 1.6, 6) / sn
            sc.append(float(np.mean([samp(sf, pt[0] + g * d * T[0], pt[1] + g * d * T[1]) for g in (-1, 1) for d in ds])))
        o, u = (i, j) if sc[0] >= sc[1] else (j, i)
        res.append(dict(p=[float(pt[0]), float(pt[1])], over=int(o), under=int(u), conf=round(abs(sc[0] - sc[1]), 3)))
    return res


def tips(st):
    """줄 끝 둘이 1.5px 안에서 만나면 뾰족한 끝"""
    ends = [(i, e, st[i][0 if e == 0 else -1]) for i in range(len(st)) for e in (0, 1)]
    out = []
    for a in range(len(ends)):
        for b in range(a + 1, len(ends)):
            if ends[a][0] != ends[b][0] and np.hypot(*(ends[a][2] - ends[b][2])) < 1.5:
                out.append(dict(a=[ends[a][0], ends[a][1]], b=[ends[b][0], ends[b][1]], p=[float(v) for v in (ends[a][2] + ends[b][2]) / 2]))
    return out


# ── 읽은 점 (사진 px). 끝을 같은 점으로 두면 뾰족한 끝이 된다 ──
# 위 팔: 0 = V(왼위 끝 → 아래 꼭지 → 오른위 끝), 1 = 왼위 끝 → 윗변 → 짧은 토막 → 오른 렌즈 변 → 아래 끝, 2 = 오른위 끝 → 윗변 → 왼 렌즈 변 → 아래 끝
WAY = {
 'top': [[(341, 439), (344, 450), (350, 463), (357, 476), (366, 488), (376, 498), (387, 506), (398, 497), (407, 486), (416, 472), (424, 457), (430, 445), (432, 439)],
         [(341, 439), (352, 440), (364, 441), (374, 444), (382, 449), (387, 454), (392, 461), (397, 468), (402, 476), (407, 486), (411, 497), (413, 510), (412, 522), (408, 535), (402, 547), (394, 558), (386, 566)],
         [(432, 439), (422, 441), (410, 445), (398, 449), (388, 455), (379, 462), (371, 470), (364, 480), (358, 492), (357, 505), (359, 520), (364, 537), (371, 551), (379, 561), (386, 566)]],
 # 옆 팔은 위 팔을 돌린 꼴이 아니다 (렌즈가 더 길다): 따로 읽음. 0 = V, 1·2 = 바깥 변 → 렌즈 변
 'left': [[(171, 601), (176, 603), (193, 608), (210, 613), (222, 621), (232, 630), (239, 639), (243, 647), (238, 656), (223, 667), (201, 678), (184, 685), (174, 688), (170, 691)],
          [(171, 601), (174, 606), (175.6, 620), (179, 632), (186, 641), (196, 648), (208, 656), (216, 661), (220, 665), (227, 671), (240, 673.6), (260, 671.6), (280, 665), (298, 655), (310, 649), (314, 647)],
          [(170, 691), (173, 684), (176, 672), (180, 658), (187, 646), (196, 636), (208, 629), (218, 625), (224, 623), (234, 618), (250, 617), (270, 620), (290, 630), (306, 642), (314, 647)]],
 'right': [[(601, 599), (595, 601), (585, 604), (565, 612), (549, 622), (539, 634), (535.4, 645.6), (541, 658), (557, 672), (577, 682), (597, 686), (605, 688)],
           [(601, 599), (600, 606), (600, 616), (597, 630), (591, 640), (583, 646), (573, 652), (563, 659), (554, 664), (545, 669), (525, 668), (505, 664), (485, 657), (471, 651), (467, 649)],
           [(605, 688), (604, 680), (603, 670), (599, 656), (593, 644), (585, 638), (573, 630), (565, 625), (556, 619), (545, 616), (525, 615), (505, 619), (485, 630), (473, 642), (467, 649)]],
 # 아래 긴 팔 (사진 5~9배로 다시 읽음): 닫힌 줄 하나가 뾰족한 점 넷(위 고리 끝 726, 둘째 아치 끝 796, 아래 두 모서리)에서 꺾인다. 엇갈림 9곳.
 #  둘째 아치 두 다리가 양옆으로 불룩 나갔다 가운데(943)서 엇갈려 반대편 모서리로 가고, 위 고리 다리는 아치 밑을 지나 가운데 대각선이 되어
 #  846에서 엇갈린 뒤 양옆 바깥 줄로 나가 아래(1050)에서 다시 엇갈려 반대편 모서리로 간다 (그래서 옆선이 일자가 아니라 물결)
 #  4회: 아래 두 모서리는 줄 폭이 15~20px로 넓어서 사진 능선(밝은 윗가장자리 쪽으로 쏠림)이 가운데에서 3~5px 벗어나고, 모서리 안쪽 대각선으로 휜다.
 #   → 끝점·모서리 근처 점은 밝기 단면으로 줄 양 가장자리를 재서 가운데로 찍고(왼 끝 335.5,1077 / 오른 끝 436,1071.5), 끝에서 30px까지는 능선에 붙이지 않는다(BOT_RAMP)
 #  A = 위 고리 끝 → 왼 다리 → '\' → 오른 바깥 → 왼 아래 모서리, B = 왼 아래 모서리 → 왼쪽 → '/' → 오른 다리 위로 → 아치 끝,
 #  C = 아치 끝 → 왼 다리 아래로 → '\' → 오른쪽 → 오른 아래 모서리, D = 오른 아래 모서리 → 아래 → 왼 바깥 위로 → '/' → 위 고리 오른 다리 → 위 고리 끝
 'bottom': [[(386, 726), (379, 733), (373, 743), (369, 755), (366, 768), (365, 782), (365, 795), (366, 806), (368, 816), (372, 826), (377, 836), (384, 848), (391, 860), (399, 872), (409, 884), (417, 896), (424, 910), (429, 926), (431, 945), (431, 968), (428, 988), (424, 1004), (416, 1020), (406, 1036), (394, 1048), (382, 1057), (370, 1063.5), (360, 1067.5), (352, 1072), (344, 1075.5), (335.5, 1077)],
            [(335.5, 1077), (336, 1068), (336.5, 1060), (337.5, 1050), (340, 1040), (342.5, 1030), (344.5, 1022), (346, 1012), (348, 1003), (350, 995), (357, 984), (366, 974), (375, 965), (384, 955), (392, 945), (400, 935), (408, 924), (415, 910), (420, 896), (424, 880), (425, 862), (424, 845), (420, 828), (414, 815), (406, 805), (397, 798), (389, 796)],
            [(389, 796), (380, 799), (371, 806), (362, 816), (355, 830), (351, 846), (350, 862), (351, 878), (354, 893), (359, 908), (366, 922), (374, 936), (383, 948), (392, 958), (401, 968), (410, 980), (418, 995), (425, 1010), (431.5, 1022), (433.8, 1030), (436, 1040), (436, 1050), (436.2, 1060), (436, 1071.5)],
            [(436, 1071.5), (430, 1070.3), (424, 1069.4), (418, 1068.3), (410, 1066), (402, 1062.5), (393, 1057), (384, 1050), (375, 1042), (366, 1031), (358, 1017), (352, 1003), (348, 988), (345, 970), (344, 950), (345, 932), (347, 918), (351, 906), (356, 895), (361, 885), (368, 874), (376, 862), (384, 850), (392, 839), (399, 829), (404, 821), (408, 810), (409, 800), (409, 788), (408, 775), (405, 762), (401, 750), (395, 738), (390, 730), (386, 726)]],
}

FIT_ARM, FIT_RING = (20.0, 1.0), (8.0, 0.6)   # 스플라인 (마디 간격, 허용 벗어남) px. 팔: 곡률 출렁임 1/4, 사진에서 평균 0.2·최대 0.9px 벗어남
# 아래 긴 팔 (4회 기획 "아랫쪽 문양이 쪼까 꾸불"): 마디 20px는 능선 붙이기(snap)가 만든 40px 넘는 물결을 그대로 남겼다(곡률 부호 바뀜 6~13번, 손 점은 3~5번).
#  35px 고르게·더하기 없음 → 1~5번, 능선에서 평균 0.8·최대 3px(줄 반폭 6.4px 안), 엇갈림 9곳 위아래·뾰족 끝 4개 그대로. 짧고 굽은 팔 셋·고리는 뻣뻣하면 고리가 펴져서 그대로
FIT_BOTTOM = (35.0, 99.0)
BOT_RAMP = 60.0   # 능선 붙이기를 끝에서 0.5px 칸 60개(30px)에 걸쳐 0으로 (기본 18 = 9px)
knots = {}
for name, Ws in WAY.items():
    st0 = [catmull(w) for w in Ws]
    st = [snap(P, [c[0] for c in crossings(st0)], **(dict(ramp=BOT_RAMP) if name == 'bottom' else {})) for P in st0]
    st = [fit_smooth(P, *(FIT_BOTTOM if name == 'bottom' else FIT_ARM)) for P in st]
    X = crossings(st)
    hw = []
    for P in st:
        keep = np.ones(len(P), bool)
        for c in X: keep &= np.hypot(P[:, 0] - c[0][0], P[:, 1] - c[0][1]) > 10
        keep[:16] = False; keep[-16:] = False
        hw.append(round(float(np.median(samp(dt, P[keep, 0], P[keep, 1]) / Z)), 3))
    knots[name] = dict(strands=[np.round(P, 3).tolist() for P in st], hw_px=hw, crossings=over_under(st, X, 5.5), tips=tips(st))
    print(name, 'hw px', hw, 'crossings', [(np.round(c['p'], 1).tolist(), c['over'], c['under'], c['conf']) for c in knots[name]['crossings']], 'tips', len(knots[name]['tips']))

# ── 고리 사분면 무늬 ──
n2 = local_norm(5, 0.6)
R0, R1, DR, DT, HALF = 141.0, 186.0, 0.25, 0.2, 38.0
rs = np.arange(R0, R1 + 1e-6, DR); th = np.arange(-180, 180, DT)
TT, RR = np.meshgrid(np.radians(th), rs)
pol = ndi.map_coordinates(n2, [(CY - RR * np.sin(TT) + 0.5) * Z - 0.5, (CX + RR * np.cos(TT) + 0.5) * Z - 0.5], order=1)


def win(c):
    i0 = int(round((c - HALF + 180) / DT)); return pol[:, i0:i0 + int(round(2 * HALF / DT))]


def ncc(a, b):
    a = a - a.mean(); b = b - b.mean(); return float((a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum()))


ref = win(-45.0)          # 오른쪽 아래 (가장 선명)
stack = [ref]; rel = {'lr': dict(center=-45.0, flip=False, dth=0.0, dr=0.0, score=1.0)}
for q, c in (('ll', -135.0), ('ul', 135.0), ('ur', 45.0)):
    best = None
    for flip in (False, True):
        for dth in np.arange(-4, 4.01, 0.4):
            for drr in np.arange(-3, 3.01, 0.5):
                w = win(c + dth)
                if flip: w = w[:, ::-1]
                w = np.roll(w, int(round(drr / DR)), 0)
                sc = ncc(ref[12:-12], w[12:-12])
                if best is None or sc > best[0]: best = (sc, flip, float(dth), float(drr), w)
    stack.append(best[4]); rel[q] = dict(center=c, flip=bool(best[1]), dth=best[2], dr=best[3], score=round(best[0], 3))
    print('ring', q, rel[q])
avg = np.mean(stack, 0)


# ── 고리 매듭: 오른쪽 아래 사분면(네 사분면 중 가장 선명)에서 손으로 읽은 줄. 굽기가 네 사분면에 돌리거나 뒤집어 찍는다 ──
# (12/7 문턱 모양·뼈대 자동 추출은 엇갈림에서 줄이 끊기고 안쪽 테두리까지 잡혀서 버림. 사진 8~16배 + 국소 대비 띠 윤곽으로 읽음)
# 꼴(180도 돌림 대칭에 가깝다):
#  0 = 꼬리 끝 → 위 띠 → 위 고리 바깥 → 꼭대기, 1 = 꼭대기 → 고리 안쪽 다리 → 띠 밑으로 (한 줄이 자기 밑으로 들어가면 굽기 깎기가 자기를 지워서 둘로 나눔)
#  2 = 띠 밑에서 나와 오른쪽 세로 → 아래 모서리 → 대각선 위 왼쪽 → 위 모서리 → 왼쪽 줄 아래로 → 아래 몸통 밑으로
#  3 = 머리 끝 → 아래 몸통 왼쪽으로 → 아래 고리 → 안으로 말린 끝 (꼬리·머리·말린 끝은 둥근 끝)
WAY_RING = [
    [(499, 754.8), (502, 753.2), (506.5, 750.5), (511.5, 748), (516.5, 746), (521.5, 744), (526.5, 741.7), (531.5, 739), (536.5, 735.7), (540.5, 732), (543.3, 727.5), (543.8, 722.5), (541.5, 718.3), (537.2, 715.8), (532.5, 715.8)],
    [(532.5, 715.8), (527.8, 717.5), (524, 721), (521.5, 726.5), (519.8, 732.5), (519, 738.5), (519.2, 745)],
    [(522.5, 746.5), (522.3, 751), (521.8, 756.5), (520.6, 761.5), (518.3, 765.3), (514.8, 767), (510.5, 766.3), (505.5, 764.2), (500.5, 761.3), (496.8, 759.3), (494, 760), (492.3, 763), (490.7, 767.3), (489, 771.5), (487.6, 775.5), (486.8, 777.5)],
    [(510, 773.5), (506.5, 773.9), (503.5, 774.8), (497.5, 776), (491, 776.8), (484, 777.5), (477, 778.2), (470.5, 779.2), (465, 781), (460.7, 784.3), (458, 789), (457.8, 794.2), (460, 798.5), (464.5, 800.8), (469.5, 800.8), (474.3, 798.8), (478.5, 795.5), (482, 791.8), (483.6, 787.3)],
]
# 끝이 다른 줄 몸통에 닿는 자리: (위 줄, 아래 줄, (끝이 닿는 줄, 끝 0/1)). 굽기가 위 줄 둘레 GAP만 아래 줄을 판다
RING_JUNC = [(0, 1, (1, 1)), (0, 2, (2, 0)), (3, 2, (2, 1)), (0, 2, (0, 0))]

# 사진 고리 테두리 사이 빈 띠 (오른쪽 아래, 반지름 px): 굽기가 이 띠 가운데를 모델 고리 테두리 사이 가운데에 맞춘다
rs_ = np.arange(130, 196, 0.25); th_ = np.radians(np.arange(-75, -15, 0.25))
TT_, RR_ = np.meshgrid(th_, rs_)
cov = (ndi.map_coordinates(n2, [(CY - RR_ * np.sin(TT_) + 0.5) * Z - 0.5, (CX + RR_ * np.cos(TT_) + 0.5) * Z - 0.5], order=1) > 0.15).mean(1)
zone = [float(rs_[np.nonzero((cov > 0.5) & (rs_ < 152))[0].max()]), float(rs_[np.nonzero((cov > 0.5) & (rs_ > 178))[0].min()])]
print('ring photo clear zone px', zone)

Rpx_z = Rmm / (S * 10)
rseg = (n2 > 0.15) & (Rpx_z > zone[0]) & (Rpx_z < zone[1])
rseg = ndi.binary_opening(rseg, np.ones((3, 3)))
rdt = ndi.distance_transform_edt(rseg).astype(np.float32)
rdts = cv2.GaussianBlur(rdt, (0, 0), 0.5 * Z)
rsegf = rseg.astype(np.float32)
del Rpx_z

rst0 = [catmull(w) for w in WAY_RING]
jp = [rst0[s][0 if e == 0 else -1] for o, u, (s, e) in RING_JUNC]
rst = [snap(P, jp, excl_r=4.0, iters=10, lat=2.0, sig=4.0, field=rdts, ramp=8.0, sig_in=0.8, sig_out=1.0, edge_ok=True) for P in rst0]
# 0·1은 한 줄(꼭대기에서 나눴을 뿐)이라 이어서 맞춘 뒤 다시 나눈다 (따로 맞추면 꼭대기가 꺾인다)
j01 = np.vstack([rst[0], rst[1][1:]]); f01 = fit_smooth(j01, *FIT_RING)
k01 = int(np.argmin(np.hypot(*(f01 - rst[0][-1]).T)))
rst = [f01[:k01 + 1], f01[k01:]] + [fit_smooth(P, *FIT_RING) for P in rst[2:]]
rX = crossings(rst, end_skip=4.0)
rhw = []
for P in rst:
    keep = np.ones(len(P), bool)
    for c in jp: keep &= np.hypot(P[:, 0] - c[0], P[:, 1] - c[1]) > 5
    keep[:8] = False; keep[-8:] = False
    rhw.append(round(float(np.median(samp(rdt, P[keep, 0], P[keep, 1]) / Z)), 3))
rcross = over_under(rst, rX, 2.7, rsegf)
for o, u, (s, e) in RING_JUNC:
    q = rst[s][0 if e == 0 else -1]
    rcross.append(dict(p=[float(q[0]), float(q[1])], over=o, under=u, conf=-1.0))
print('ring knot hw px', rhw, 'crossings', [(np.round(c['p'], 1).tolist(), c['over'], c['under'], c['conf']) for c in rcross])
ring = dict(R0_px=R0, R1_px=R1, DR_px=DR, DT_deg=DT, HALF_deg=HALF, ref_center_deg=-45.0, quadrants=rel, zone_px=zone,
            knot=dict(strands=[np.round(P, 3).tolist() for P in rst], hw_px=rhw, crossings=rcross, tips=[]),
            note='knot: ring knot in the ref (lower right) quadrant, photo px; conf -1 = end tucked under another strand. '
                 'Quadrant q = ref turned to its center (+flip: angle mirrored). zone_px = photo clear band between ring rims (radius px)')
json.dump(dict(photo=dict(S=S, CX=CX, CY=CY), knots=knots, ring=ring), open(os.path.join(OUT, 'pendant_knots.json'), 'w'), indent=1)
print('->', os.path.join(OUT, 'pendant_knots.json'))

if PREV:
    os.makedirs(PREV, exist_ok=True)
    cols = [(0, 0, 255), (0, 200, 0), (255, 0, 0), (0, 200, 255)]
    for name, box, K in (('top', (330, 425, 450, 580), 5), ('left', (150, 580, 330, 715), 5), ('right', (445, 580, 625, 715), 5), ('bottom', (330, 712, 448, 1092), 3)):
        x0, y0, x1, y1 = box
        big = cv2.resize(ph[y0:y1, x0:x1], None, fx=K, fy=K, interpolation=cv2.INTER_CUBIC)
        for i, P in enumerate(knots[name]['strands']):
            cv2.polylines(big, [np.round((np.array(P) - [x0, y0] + 0.5) * K).astype(np.int32)], False, cols[i % 4], 2, cv2.LINE_AA)
        for c in knots[name]['crossings']:
            q = np.round((np.array(c['p']) - [x0, y0] + 0.5) * K).astype(int)
            cv2.circle(big, tuple(q), 6, cols[c['over'] % 4], 2)
        cv2.imwrite(os.path.join(PREV, f'trace_{name}.png'), big)
    # 고리: 사진(오른쪽 아래) | 네 사분면 평균 무늬, 같은 줄
    x0, y0, x1, y1, K = 452, 705, 552, 810, 8
    gx = x0 + (np.arange((x1 - x0) * K) + 0.5) / K - 0.5; gy = y0 + (np.arange((y1 - y0) * K) + 0.5) / K - 0.5
    GX, GY = np.meshgrid(gx, gy)
    gr = np.hypot(GX - CX, CY - GY); gth = np.degrees(np.arctan2(CY - GY, GX - CX))
    cv_ = ndi.map_coordinates(avg, [(gr - R0) / DR, (gth + 45.0 + HALF) / DT], order=1, cval=-2)
    pics = [cv2.resize(ph[y0:y1, x0:x1], None, fx=K, fy=K, interpolation=cv2.INTER_CUBIC),
            cv2.cvtColor(np.clip((cv_ + 1.2) / 2.4 * 255, 0, 255).astype(np.uint8), cv2.COLOR_GRAY2BGR)]
    for big in pics:
        for i, P in enumerate(rst):
            cv2.polylines(big, [np.round((P - [x0, y0] + 0.5) * K).astype(np.int32)], False, cols[i % 4], 1, cv2.LINE_AA)
        for c in rcross:
            q = np.round((np.array(c['p']) - [x0, y0] + 0.5) * K).astype(int)
            cv2.circle(big, tuple(q), 5, cols[c['over'] % 4], 1)
    cv2.imwrite(os.path.join(PREV, 'trace_ring.png'), np.hstack(pics))
