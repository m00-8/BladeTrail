# 12/8 가드 빛 방패 시안 텍스처 (기획 "B에 십자 문양을 펜던트 4개를 머리가 맞대는 모양으로 만들어. 그리고 모양은 방패처럼 보이기")
# 펜던트 무늬 원본(Pendant/Src/pendant_field.bytes: 높이 mm, 외곽 거리 mm)을 90도씩 4번 돌려 윗머리가 문양 가운데에서 만나게 놓고
# (긴 아랫팔은 바깥으로), 방패 윤곽 후보마다 부호 거리와 함께 굽는다.
# 텍스처 가운데 = 문양 가운데 = 프리팹 원점(두 손날이 닿는 자리). 한 변 SPAN cm.
# 채널(선형 데이터, sRGB 끔): R 문양 솟은 줄(0~1) / G 문양 몸(펜던트 외곽 안 0.6mm부터 1) / B 방패 부호 거리 0.5 + d/16cm (안 +) / A 장식(빈 곳 무늬·안쪽 테두리, 0~1)
#  (12/8 2회 전까지 A는 가운데 거리 /60cm. 펼침은 이제 셰이더가 uv로 잰다)
# 장식 (12/8 기획 "60으로 하고 십자만 있으니까 좀 심심하네. 빈곳에 채울 무늬 생각해줘. 아니면 안쪽 테두리에 뭘 하던가"): A 기사 방패에만
#  knot 안쪽 테두리 두 가닥 꼰 매듭 띠 / triq 빈 네 칸에 삼위일체 매듭(트리퀘트라, 펜던트 원본 이름도 trinity knotwork) / rays 문양 뒤 빛살 + 안쪽 테두리 징 / knottriq 매듭 띠 + 트리퀘트라
# 사용: python barrier_bake.py <pendant_field.bytes> <Barrier 폴더> [N=2048] [미리보기 폴더]
import gzip, json, sys, os
import numpy as np
from scipy import ndimage as ndi
from PIL import Image, ImageDraw

FIELD, OUT = sys.argv[1], sys.argv[2]
N = int(sys.argv[3]) if len(sys.argv) > 3 else 2048
PREV = sys.argv[4] if len(sys.argv) > 4 else None
os.makedirs(os.path.join(OUT, 'Src'), exist_ok=True)
if PREV: os.makedirs(PREV, exist_ok=True)

b = gzip.open(FIELD, 'rb').read()
hn = int.from_bytes(b[:4], 'little'); H = json.loads(b[4:4 + hn])
FN = H['N']
z = np.frombuffer(b[4 + hn:4 + hn + FN * FN * 2], '<i2').reshape(FN, FN).astype(np.float32) / H['ZQ']        # 행 0 = 아래(v 위로)
du = np.frombuffer(b[4 + hn + FN * FN * 2:4 + hn + FN * FN * 4], '<i2').reshape(FN, FN).astype(np.float32) / H['DQ']
TOP, BOT = H['Top'], H['Bottom']   # cm, 펜던트 십자 가운데에서 윗끝·아랫끝

# 텍스처 한 변 (cm). 12/8 3회 ③ 연 방패(D_kite, 높이 92cm)의 끝 + 번짐 4.5cm가 들어가게 100 → 116 (셰이더 _SpanCm 기본값도 같이)
SPAN = 116.0
# B 채널 거리 범위 (cm, ±SD_RANGE/2). 12/8 4회 "일렁임을 더 키워": 바깥 광채가 8cm에서 잘려서 16 → 24(±12cm).
# 셰이더는 머티리얼 _SdRangeCm으로 받고 HealerBarrierDev가 barrier_tex.json 값을 넣는다
SD_RANGE = 24.0


def sample(a, px, py):
    """펜던트 좌표 cm → 필드 값 (필드 바깥은 아주 낮은 값)"""
    fx = (px - H['TexX0']) / H['TexSpan'] * FN - 0.5
    fy = (py - H['TexY0']) / H['TexSpan'] * FN - 0.5
    return ndi.map_coordinates(a, [fy, fx], order=1, mode='constant', cval=-9.0)


def emblem(X, Y, s):
    """문양 좌표 (cm, 가운데 0) → 솟음 0~1, 외곽 거리 mm (펜던트 기준, 4개 중 가장 안쪽)"""
    raised = np.zeros_like(X); inside = np.full_like(X, -9.0)
    for k in range(4):
        th = np.pi / 2 * k
        c, sn = np.cos(-th), np.sin(-th)
        qx, qy = c * X - sn * Y, sn * X + c * Y      # 이 펜던트가 아래쪽에 서고 머리(+y)가 가운데를 보게
        px, py = qx / s, qy / s + TOP                 # 머리 끝 = 가운데 (0,0)
        zz = sample(z, px, py); dd = sample(du, px, py)
        r = np.clip((zz - H['Z_FIELD'] * 0.55) / (-H['Z_FIELD'] * 0.55 + 1e-6), 0, 1) * (dd > 0)
        raised = np.maximum(raised, r)
        inside = np.maximum(inside, dd)
    return raised, inside


def poly_sdf(poly, X, Y, px_cm):
    img = Image.new('L', (N, N), 0)
    to = lambda x, y: ((x / SPAN + 0.5) * N, (0.5 - y / SPAN) * N)
    ImageDraw.Draw(img).polygon([to(x, y) for x, y in poly], fill=255)
    m = np.flipud(np.asarray(img) > 127)   # 행 0 = 아래
    return (ndi.distance_transform_edt(m) - ndi.distance_transform_edt(~m)) * px_cm


def arc(cx, cy, r, a0, a1, n=48):
    return [(cx + r * np.cos(np.radians(a0 + (a1 - a0) * i / n)), cy + r * np.sin(np.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


# 후보 윤곽 (cm, 문양 가운데 0). 너비 60cm 기준 (프리팹 크기로 줄이고 늘린다)
W = 60.0
def heater(cy):   # A 기사 방패: 위 평평(어깨 살짝 둥금), 옆 곧게 내려오다 두 원호가 만나 아래 뾰족
    top, hw, R = 34.0 - cy, W / 2, 47.3   # 아래 끝이 윤곽 -40cm (옆선 끝 4cm에서 44cm 아래)
    sh = [(hw - 3 + 3 * np.cos(np.radians(a)), top - 3 + 3 * np.sin(np.radians(a))) for a in np.linspace(90, 0, 10)]
    cxr = hw - R
    a_end = np.degrees(np.arccos(-cxr / R))
    side = [(cxr + R * np.cos(np.radians(-a)), 4.0 - cy + R * np.sin(np.radians(-a))) for a in np.linspace(0, a_end, 48)]
    right = sh + [(hw, 4.0 - cy)] + side[1:]
    left = [(-x, y) for x, y in right[::-1]][1:-1]
    return right + left


def roundel(cy):  # B 둥근 방패
    return arc(0, -cy, W / 2 + 2, 0, 360, 160)[:-1]


def escutcheon(cy):   # C 아래가 둥근 문장 방패
    top, hw = 34.0 - cy, W / 2
    bot = arc(0, -6 - cy, hw, 0, -180, 72)
    return [(-hw, top), (hw, top)] + bot[:]


# 12/8 3회 (기획 "3번 가로로 조금 늘리고 하고싶은데" = 레퍼런스 ③ 켈틱 십자 장식 방패): 위 뾰족 · 어깨 · 옆 곧게 · 아래로 좁아지는 연 방패
#  ③ 실측(폭/높이 0.56): 꼭대기→어깨 v 0~0.215, 옆 곧게 v ~0.40, 그 아래 옆선에 접하고 아래 끝을 지나는 원호. 폭 60 고정, 높이 92(비 0.65)·82(비 0.73)
#  문양은 ③처럼 위아래에 매듭 둘 자리를 내려고 펜던트 26.8 → 23cm(십자 46cm)로 줄임. 꼭대기 = 문양 가운데 위 40cm
KITE_TOP = 40.0
KITE_PENDANT_CM = 23.0
KITE_VS, KITE_VT = 0.215, 0.40


def kite3_geom(Hs, cy=0.0):
    """연 방패 윤곽(꼭대기에서 시작, 오른쪽으로 돌아 아래 끝 → 왼쪽 → 꼭대기 앞)과 모서리 번호(꼭대기·오른 어깨·아래 끝·왼 어깨)"""
    w = W / 2
    yp = KITE_TOP - cy
    roof = []
    for v in np.linspace(0, KITE_VS, 41):
        q = v / KITE_VS
        roof.append((w * (0.5 * q + 0.5 * np.sin(np.pi / 2 * q)), yp - v * Hs))
    yt = yp - KITE_VT * Hs
    Lt = (1 - KITE_VT) * Hs
    R = (w * w + Lt * Lt) / (2 * w)
    te = np.arccos((R - w) / R)
    og = [((w - R) + R * np.cos(t), yt - R * np.sin(t)) for t in np.linspace(0, te, 72)]
    right = roof + [(w, yp - KITE_VS * Hs + 0.0)] + og          # roof[-1]이 오른 어깨 (x = w)
    right = [right[0]] + [p for i, p in enumerate(right[1:], 1) if np.hypot(p[0] - right[i - 1][0], p[1] - right[i - 1][1]) > 1e-6]
    tip_i = len(right) - 1
    sh_i = 40
    left = [(-x, y) for x, y in right[1:-1][::-1]]
    poly = right + left
    n = len(poly)
    return poly, dict(peak=0, sh_r=sh_i, tip=tip_i, sh_l=n - sh_i)


# 매듭 가운데: 십자 끝(±23)에서 2cm 띄운 위아래 (매듭 높이 7.6cm). 위 매듭 꼭대기는 꼭대기 쪽 안쪽 줄보다 1.8cm 아래
KITE = {'D_kite65': dict(H=92.0, knots=((0.0, 28.8), (0.0, -28.8))), 'D_kite73': dict(H=82.0, knots=((0.0, 28.8), (0.0, -28.8)))}


# (윤곽, 문양 가운데 높이 cm(윤곽 좌표), 펜던트 배율)
CANDS = {'A_heater': (heater, 6.0, 3.35), 'B_round': (roundel, 0.0, 3.55), 'C_escut': (escutcheon, 5.0, 3.45)}
for _k, _v in KITE.items():
    CANDS[_k] = ((lambda H: (lambda cy: kite3_geom(H, cy)[0]))(_v['H']), 0.0, KITE_PENDANT_CM / (TOP + BOT))

px_cm = SPAN / N
g = (np.arange(N) + 0.5) / N * SPAN - SPAN / 2
X, Y = np.meshgrid(g, g)   # 행 0 = 아래, 문양 가운데 (0,0)


def smooth_line(dist, hw, aa):
    return np.clip((hw + aa - dist) / (2 * aa), 0, 1)


def arc_param(poly, X, Y, mask):
    """mask 칸마다 윤곽(닫힌 꺾은선)에서 가장 가까운 점까지의 둘레 길이 s (cm). 둘레 P도 돌려준다"""
    P = np.array(poly + [poly[0]], np.float64)
    A, B = P[:-1], P[1:]
    seg = B - A
    L = np.hypot(seg[:, 0], seg[:, 1])
    cum = np.concatenate([[0], np.cumsum(L)])[:-1]
    idx = np.nonzero(mask)
    px, py = X[idx], Y[idx]
    best = np.full(px.shape, 1e9); sval = np.zeros(px.shape)
    for k in range(len(A)):
        if L[k] < 1e-9: continue
        t = np.clip(((px - A[k, 0]) * seg[k, 0] + (py - A[k, 1]) * seg[k, 1]) / (L[k] ** 2), 0, 1)
        qx, qy = A[k, 0] + t * seg[k, 0], A[k, 1] + t * seg[k, 1]
        d2 = (px - qx) ** 2 + (py - qy) ** 2
        b = d2 < best
        best[b] = d2[b]; sval[b] = cum[k] + t[b] * L[k]
    out = np.zeros_like(X); out[idx] = sval
    return out, float(L.sum())


def decor_knot(poly, sd):
    """안쪽 테두리 두 가닥 꼰 띠: 테두리 띠(1.6cm) 안쪽 3.4cm를 가운데로, 가닥 폭 0.62cm, 진폭 0.75cm, 엇갈릴 때 위 가닥이 번갈아 바뀌고 아래 가닥은 끊김"""
    d0, amp, hw, aa = 3.4, 0.75, 0.31, 0.06
    band = (sd > d0 - 2.0) & (sd < d0 + 2.0)
    sv, P = arc_param(poly, X, Y, band)
    n = int(round(P / 4.6 / 2)) * 2           # 한 바퀴 반복 수 (짝수라 이음매에서 위아래가 맞음)
    Lp = P / n
    ph = 2 * np.pi * sv / Lp
    v = sd - d0
    y1 = amp * np.sin(ph); sl = amp * 2 * np.pi / Lp * np.cos(ph)
    nrm = np.sqrt(1 + sl ** 2)
    d1 = np.abs(v - y1) / nrm; d2 = np.abs(v + y1) / nrm
    k = np.round(sv / (Lp / 2)).astype(int)    # 가까운 엇갈림 번호
    top1 = (k % 2) == 0
    s1 = smooth_line(d1, hw, aa); s2 = smooth_line(d2, hw, aa)
    gap = 0.22
    s2 = np.where(top1, s2 * (1 - smooth_line(d1, hw + gap, aa)), s2)
    s1 = np.where(~top1, s1 * (1 - smooth_line(d2, hw + gap, aa)), s1)
    rib = np.maximum(s1, s2)
    edge = amp + hw + 0.45                     # 띠 양쪽 가는 줄
    lines = np.maximum(smooth_line(np.abs(v - edge), 0.07, 0.05), smooth_line(np.abs(v + edge), 0.07, 0.05)) * 0.8
    return np.maximum(rib, lines) * band


def vesica_line(X, Y, cx, cy, ux, uy, k, hw, aa):
    """원 둘(반지름 k, 가운데 거리 k)이 겹친 잎 모양의 테두리 선. 잎 가운데 (cx,cy), 긴 축 (ux,uy)"""
    px, py = -uy, ux
    a = np.hypot(X - (cx + px * k / 2), Y - (cy + py * k / 2)) - k
    b = np.hypot(X - (cx - px * k / 2), Y - (cy - py * k / 2)) - k
    return smooth_line(np.abs(np.maximum(a, b)), hw, aa)


def triquetra(X, Y, ox, oy, size, rot_deg=90.0):
    """삼위일체 매듭: 잎 셋(가운데에서 0.5k 떨어짐, 120도 간격) + 그 둘레 원. size = 가운데에서 잎 끝까지 cm"""
    k = size / 1.366
    hw, aa = 0.30, 0.06
    out = np.zeros_like(X)
    for j in range(3):
        th = np.radians(rot_deg + 120 * j)
        ux, uy = np.cos(th), np.sin(th)
        out = np.maximum(out, vesica_line(X, Y, ox + ux * 0.5 * k, oy + uy * 0.5 * k, ux, uy, k, hw, aa))
    rr = np.hypot(X - ox, Y - oy)
    out = np.maximum(out, smooth_line(np.abs(rr - 0.78 * size), hw * 0.8, aa) * 0.85)
    return out


def decor_triq(sd, cy):
    """빈 네 칸(가로 팔과 세로 팔 사이)에 트리퀘트라. 위 둘은 (±17.5, 16.5), 아래 둘은 방패가 좁아져서 (±16, -17) 조금 작게"""
    t = np.zeros_like(X)
    for ox, oy, sz in ((-17.5, 16.0, 6.4), (17.5, 16.0, 6.4), (-15.5, -17.0, 5.6), (15.5, -17.0, 5.6)):
        t = np.maximum(t, triquetra(X, Y, ox, oy, sz))
    return t


def decor_rays(poly, sd, emb_body):
    """문양 뒤 빛살 24줄(문양 가운데에서 바깥으로 옅어짐) + 안쪽 테두리 징(3.2cm 안, 5.5cm 간격)"""
    th = np.arctan2(Y, X); r = np.hypot(X, Y)
    ray = (0.5 + 0.5 * np.cos(24 * th)) ** 8 * np.clip(1 - (r - 14) / 26, 0, 1) * np.clip((r - 10) / 4, 0, 1) * 0.75
    ray *= np.clip((sd - 4.5) / 1.5, 0, 1)
    d0 = 3.2
    band = (sd > d0 - 1.2) & (sd < d0 + 1.2)
    sv, P = arc_param(poly, X, Y, band)
    n = int(round(P / 5.5)); Lp = P / n
    ds = (np.mod(sv + Lp / 2, Lp) - Lp / 2)
    stud = smooth_line(np.hypot(ds, sd - d0), 0.5, 0.08) * band
    return np.maximum(ray, stud)


def bezier(p0, p1, p2, p3, n):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2, p3 = map(np.array, (p0, p1, p2, p3))
    return ((1 - t) ** 3) * p0 + 3 * ((1 - t) ** 2) * t * p1 + 3 * (1 - t) * (t ** 2) * p2 + (t ** 3) * p3


def knot6_path(Lc=3.0, k=2.0, step=0.04):
    """③ 매듭: 45도 돌린 3×3 격자(줄 u=-2,0,2 · v=-2,0,2, 길이 ±Lc) + 고리 6개.
    모서리 (+,+)·(-,-)는 3/4원 고리(화면 위·아래), 네 변은 이웃 끝을 잇는 U 고리(화면 양옆 둘씩). 한 줄로 닫힌 경로 (u,v 단위)"""
    r = Lc - 2.0
    def line(a, b):
        n = max(2, int(np.hypot(b[0] - a[0], b[1] - a[1]) / step))
        return np.linspace(a, b, n)
    def circ(c, a0, a1):
        n = max(8, int(abs(np.radians(a1 - a0)) * r / step))
        t = np.radians(np.linspace(a0, a1, n))
        return np.stack([c[0] + r * np.cos(t), c[1] + r * np.sin(t)], -1)
    nb = int((2 + 1.5 * k) / step)
    parts = [line((2, -Lc), (2, Lc)), circ((Lc, Lc), 180, -90),                      # A3 위로 → (+,+) 고리
             line((Lc, 2), (-Lc, 2)), bezier((-Lc, 2), (-Lc - k, 2), (-Lc - k, 0), (-Lc, 0), nb),   # C3 왼쪽 → 왼 변 U
             line((-Lc, 0), (Lc, 0)), bezier((Lc, 0), (Lc + k, 0), (Lc + k, -2), (Lc, -2), nb),     # C2 오른쪽 → 오른 변 U
             line((Lc, -2), (-Lc, -2)), circ((-Lc, -Lc), 90, 360),                   # C1 왼쪽 → (-,-) 고리
             line((-2, -Lc), (-2, Lc)), bezier((-2, Lc), (-2, Lc + k), (0, Lc + k), (0, Lc), nb),   # A1 위로 → 위 변 U
             line((0, Lc), (0, -Lc)), bezier((0, -Lc), (0, -Lc - k), (2, -Lc - k), (2, -Lc), nb)]   # A2 아래로 → 아래 변 U
    pts = [parts[0]]
    for p in parts[1:]:
        pts.append(p[1:])
    P = np.concatenate(pts)
    return P[:-1]   # 마지막 점 = 첫 점


def knot6(X, Y, cx, cy, width_cm, sx=1.7, hw=0.31, gap=0.22, aa=0.06):
    """knot6_path를 화면으로(45도, 가로 sx배) 돌려 너비 width_cm로 맞춰 (cx,cy)에 그린다. 교차마다 위/아래 번갈아, 아래 가닥은 위 가닥 둘레 gap만큼 끊김"""
    U = knot6_path()
    P = np.stack([sx * (U[:, 0] - U[:, 1]) / np.sqrt(2), (U[:, 0] + U[:, 1]) / np.sqrt(2)], -1)
    sc = (width_cm / 2 - hw) / np.abs(P[:, 0]).max()
    P = P * sc + np.array([cx, cy])
    A = P; B = np.roll(P, -1, 0)
    seg = B - A
    L = np.hypot(seg[:, 0], seg[:, 1])
    cum = np.concatenate([[0], np.cumsum(L)])
    S = cum[:-1]; Ptot = cum[-1]
    # 자기 교차 (이웃 조각 제외)
    m = len(A)
    occ = []   # (s, crossing id)
    cid = 0
    for i in range(m):
        j = np.arange(i + 2, m)
        if i == 0: j = j[j < m - 1]
        if len(j) == 0: continue
        d = seg[i]; e = seg[j]
        den = d[0] * e[:, 1] - d[1] * e[:, 0]
        ok = np.abs(den) > 1e-12
        w_ = A[j] - A[i]
        t = np.where(ok, (w_[:, 0] * e[:, 1] - w_[:, 1] * e[:, 0]) / np.where(ok, den, 1), -1)
        u = np.where(ok, (w_[:, 0] * d[1] - w_[:, 1] * d[0]) / np.where(ok, den, 1), -1)
        hit = ok & (t >= 0) & (t < 1) & (u >= 0) & (u < 1)
        for jj, tt, uu in zip(j[hit], t[hit], u[hit]):
            occ.append((S[i] + tt * L[i], cid)); occ.append((S[jj] + uu * L[jj], cid)); cid += 1
    occ.sort()
    flags = {}
    for n_, (s, c) in enumerate(occ):
        flags.setdefault(c, []).append((s, n_ % 2 == 0))
    consistent = all(len(v) == 2 and v[0][1] != v[1][1] for v in flags.values())
    cross = [(v[0][0], v[1][0], v[0][1]) for v in flags.values()]   # (sa, sb, sa가 위?)
    # 그리기 (상자 안만)
    pad = hw + gap + 0.3
    x0, x1 = P[:, 0].min() - pad, P[:, 0].max() + pad
    y0, y1 = P[:, 1].min() - pad, P[:, 1].max() + pad
    box = (X >= x0) & (X <= x1) & (Y >= y0) & (Y <= y1)
    idx = np.nonzero(box)
    px, py = X[idx], Y[idx]
    out = np.zeros(px.shape)
    win = 1.6
    cdist = lambda a, b: np.minimum(np.abs(a - b), Ptot - np.abs(a - b))
    for c0 in range(0, len(px), 1500):
        qx, qy = px[c0:c0 + 1500, None], py[c0:c0 + 1500, None]
        t = np.clip(((qx - A[:, 0]) * seg[:, 0] + (qy - A[:, 1]) * seg[:, 1]) / np.maximum(L ** 2, 1e-12), 0, 1)
        dd = np.hypot(qx - (A[:, 0] + t * seg[:, 0]), qy - (A[:, 1] + t * seg[:, 1]))
        ss = S + t * L
        k1 = dd.argmin(1)
        r_ = np.arange(len(k1))
        d1 = dd[r_, k1]; s1 = ss[r_, k1]
        far = cdist(ss, s1[:, None]) > win
        dd2 = np.where(far, dd, 1e9)
        k2 = dd2.argmin(1)
        d2 = dd2[r_, k2]; s2 = ss[r_, k2]
        val = smooth_line(d1, hw, aa)
        nc = d2 < hw + gap + aa
        if nc.any():
            best = np.full(nc.sum(), 1e9); over1 = np.zeros(nc.sum(), bool)
            a1, a2 = s1[nc], s2[nc]
            for sa, sb, fa in cross:
                c1 = cdist(a1, sa) + cdist(a2, sb)
                c2 = cdist(a1, sb) + cdist(a2, sa)
                bb = np.minimum(c1, c2)
                upd = bb < best
                best[upd] = bb[upd]
                over1[upd] = np.where(c1 <= c2, fa, not fa)[upd]
            do = np.where(over1, d1[nc], d2[nc]); du = np.where(over1, d2[nc], d1[nc])
            val[nc] = np.maximum(smooth_line(do, hw, aa), smooth_line(du, hw, aa) * (1 - smooth_line(do, hw + gap, aa)))
        out[c0:c0 + 1500] = val
    res = np.zeros_like(X); res[idx] = out
    stat = dict(crossings=len(cross), consistent=bool(consistent), w=round(float(P[:, 0].max() - P[:, 0].min() + 2 * hw), 2),
                h=round(float(P[:, 1].max() - P[:, 1].min() + 2 * hw), 2), unit_cm=round(float(sc), 3))
    return res, stat


def offset_points(poly, corners, delta, spacing):
    """볼록 윤곽 안쪽 delta cm 선(모서리는 이등분선 쪽으로 delta/cos)을 따라 징 자리. 모서리(꼭대기·어깨·끝)마다 하나 박고 그 사이는 같은 간격"""
    P = np.array(poly, np.float64)
    n = len(P)
    prev, nxt = np.roll(P, 1, 0), np.roll(P, -1, 0)
    def nrm(a, b):   # 진행 방향의 왼쪽 법선 (반시계 윤곽이면 안쪽)
        d = b - a; d /= np.maximum(np.hypot(d[:, 0], d[:, 1]), 1e-12)[:, None]
        return np.stack([-d[:, 1], d[:, 0]], -1)
    n1, n2 = nrm(prev, P), nrm(P, nxt)
    # 연 방패 윤곽은 꼭대기 → 오른쪽 아래 → 끝 → 왼쪽 = 시계 방향(넓이 < 0) → 오른쪽이 안쪽이라 뒤집는다
    area = 0.5 * np.sum(P[:, 0] * nxt[:, 1] - nxt[:, 0] * P[:, 1])
    if area < 0: n1, n2 = -n1, -n2
    bis = n1 + n2
    bis /= np.maximum(np.hypot(bis[:, 0], bis[:, 1]), 1e-12)[:, None]
    cosh = np.clip(np.sum(bis * n1, 1), 0.2, 1)
    Q = P + bis * (delta / cosh)[:, None]
    Qn = np.roll(Q, -1, 0)
    sl = np.hypot(*(Qn - Q).T)
    cum = np.concatenate([[0], np.cumsum(sl)])
    order = sorted(corners)
    pts = []
    for a, b in zip(order, order[1:] + [order[0] + n]):
        s0, s1 = cum[a], (cum[b] if b < n else cum[-1] + cum[b - n])
        k = max(1, int(round((s1 - s0) / spacing)))
        for i in range(k):
            s = s0 + (s1 - s0) * i / k
            s = s % cum[-1]
            j = min(np.searchsorted(cum, s, 'right') - 1, n - 1)
            f = (s - cum[j]) / max(sl[j], 1e-12)
            pts.append(Q[j] + f * (Qn[j] - Q[j]))
    return np.array(pts)


def decor_kite3(cand, sd):
    """③ 장식: 테두리 안 징(2.8cm, 반지름 0.5, 약 8cm 간격, 꼭대기·어깨·끝 포함) + 안쪽 가는 줄(4.3cm) + 문양 위아래 매듭"""
    kd = KITE[cand]
    poly, cor = kite3_geom(kd['H'])
    studs = offset_points(poly, [cor['peak'], cor['sh_r'], cor['tip'], cor['sh_l']], 2.8, 8.0)
    st = np.zeros_like(X)
    for sx_, sy_ in studs:
        st = np.maximum(st, smooth_line(np.hypot(X - sx_, Y - sy_), 0.5, 0.08))
    line = smooth_line(np.abs(sd - 4.3), 0.08, 0.05) * 0.8
    kn = np.zeros_like(X); kst = []
    for kx, ky in kd['knots']:
        r_, s_ = knot6(X, Y, kx, ky, 10.0)   # 10 × 7.6cm (③ 매듭처럼 가로:세로 1.3), 가닥 0.62cm · 가닥 사이 1.0cm
        kn = np.maximum(kn, r_); kst.append(s_)
    return np.maximum(np.maximum(st, line), kn), dict(studs=len(studs), stud_xy=[[round(float(a), 1), round(float(b), 1)] for a, b in studs], knots=kst)


# (윤곽, 문양 가운데 높이 cm(윤곽 좌표), 펜던트 배율, 장식)
VARIANTS = {'A_heater': ('A_heater', None), 'B_round': ('B_round', None), 'C_escut': ('C_escut', None),
            'A_heater_knot': ('A_heater', 'knot'), 'A_heater_triq': ('A_heater', 'triq'), 'A_heater_rays': ('A_heater', 'rays'), 'A_heater_knottriq': ('A_heater', 'knottriq'),
            'D_kite65': ('D_kite65', 'kite3'), 'D_kite73': ('D_kite73', 'kite3')}
ONLY = os.environ.get('BARRIER_ONLY')   # 미리보기 빨리 볼 때 (쉼표로 이름). 에셋용으로는 비워서 전부
info = {}
for name, (cand, dec) in VARIANTS.items():
    if ONLY and name not in ONLY.split(','): continue
    dstat = None
    fn, cy, s = CANDS[cand]
    poly = fn(cy)
    sd = poly_sdf(poly, X, Y, px_cm)
    ra, ins = emblem(X, Y, s)
    keep = sd > 0.8
    ra *= keep
    gch = np.clip(ins / 0.6, 0, 1) * keep
    bch = np.clip(0.5 + sd / SD_RANGE, 0, 1)
    ach = np.zeros_like(X)
    if dec:
        if 'knot' in dec: ach = np.maximum(ach, decor_knot(poly, sd))
        if 'triq' in dec: ach = np.maximum(ach, decor_triq(sd, cy))
        if 'rays' in dec: ach = np.maximum(ach, decor_rays(poly, sd, gch))
        if dec == 'kite3':
            kd_, dstat = decor_kite3(cand, sd)
            ach = np.maximum(ach, kd_)
        before = ach.copy()
        clear = ndi.binary_dilation(ins > -0.3, iterations=max(1, int(round(0.9 / px_cm))))   # 문양에서 0.9cm 띄움
        ach *= (~clear) * (sd > 1.9)
        if dstat is not None:   # 매듭·징이 문양 비움·테두리 자름에 먹힌 칸 수 (0이어야 함)
            dstat['decor_eaten_px'] = int(((before > 0.3) & (ach < 0.3)).sum())
    rgba = np.stack([ra, gch, bch, ach], -1)
    Image.fromarray(np.flipud(np.round(rgba * 255).astype(np.uint8)), 'RGBA').save(os.path.join(OUT, f'T_HealerBarrier_{name}.png'))
    inn = sd > 0
    xs, ys = X[inn], Y[inn]
    info[name] = dict(outline=cand, decor=dec or '', emblem_y_on_outline=cy, scale=s, pendant_cm=round((TOP + BOT) * s, 1),
                      x_min=round(float(xs.min()), 1), x_max=round(float(xs.max()), 1), y_min=round(float(ys.min()), 1), y_max=round(float(ys.max()), 1),
                      emblem_cut_px=int(((ra > 0.1) & (sd < 1.0)).sum()), decor_share=round(float((ach > 0.3)[inn].mean()), 3))
    if dstat is not None:
        info[name]['decor_stat'] = dstat
    if PREV:
        rim = np.exp(-np.abs(sd) / 0.9) + np.exp(-np.maximum(-sd, 0) / 3.0) * (sd < 0) * 0.35 + (sd > 0) * (0.06 + 0.25 * np.exp(-sd / 4.0))
        lum = np.clip(rim + ra * 0.85 + gch * 0.12 + ach * 0.5, 0, 1.6)
        im = np.clip(np.array([0.10, 0.12, 0.16]) + np.stack([lum, lum * 0.86, lum * 0.42], -1), 0, 1)
        Image.fromarray(np.flipud(np.round(im * 255).astype(np.uint8))).resize((800, 800), Image.LANCZOS).save(os.path.join(PREV, f'prev_{name}.png'))
hdr = dict(SPAN=SPAN, N=N, SD_RANGE=SD_RANGE, W=W, source='Pendant/Src/pendant_field.bytes (' + str(H.get('source', '')) + ')', cands=info)
json.dump(hdr, open(os.path.join(OUT, 'Src', 'barrier_tex.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(json.dumps(info, ensure_ascii=False))
