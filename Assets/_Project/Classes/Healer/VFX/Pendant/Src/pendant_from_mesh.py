# 12/7 5회 펜던트: 받은 무료 모델(Cults3D "Celtic Cross Pendant with Trinity Knotwork", vaseb777, CULTS PU)에서 무늬를 굽는다
# (기획 "이럴거면 에셋도 같이 찾아와" → "5번 개쩌는데? 5번 쓰자", 개인 프로젝트·발표 후 폐기라 개인용 라이선스로 씀)
# 원본 OBJ·blend·stl은 저장소 밖(C:/dev/_external_assets/pendant5_cults)에 둔다. 여기엔 그 높이로 구운 결과만 들어온다
# 순서: Blender로 무늬 면 높이를 광선으로 잰다(pendant_mesh_ray_blender.py → npz) → 이 스크립트가 같은 텍스처 격자에 옮겨
#  pendant_bake.py와 같은 출력(노멀·마스크·pendant_field.bytes)을 쓴다. HealerPendantDev 메뉴 7이 판 메시(앞뒷면 같은 돋을새김)를 만든다
# 모델 축: 무늬 면이 +y(반대쪽은 y -2.02 평평), 고리(구멍)가 -z 끝. 무늬 면을 보고 고리를 위로 → X = +x, Y = -(z - zc), 바깥 = +y
# 크기: 원본 고리를 떼는 목(z -14.75)을 펜던트 윗끝(Top 2.67cm, 그 위는 우리 고리·가죽끈)에 맞춘다
# 가운데 돔(반지름 1.85mm)은 판판하게 눌러 보석 받침(HealerPendantVisual 보석·테, 게이지 표시)이 덮게 한다
# 사용: python pendant_from_mesh.py <높이 npz> <Pendant 폴더> <미리보기 폴더>
import gzip, json, os, sys
import numpy as np
import cv2
from scipy import ndimage as ndi

NPZ, OUT, PREV = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(PREV, exist_ok=True)

# ── 텍스처 격자·헤더 치수 (HealerPendantVisual과 같아야 한다. Bottom·Side·RingIn·RingOut은 헤더 확인에만 쓰이고 모양은 이 모델이 정한다) ──
D = dict(Top=2.67, Bottom=5.33, Side=2.80, HalfTopEnd=0.82, HalfSideEnd=0.81, HalfBottomEnd=0.94,
         HalfCenter=0.60, Fillet=0.33, RingIn=1.60, RingOut=2.21, CollarOut=0.41,
         TexX0=-4.3, TexY0=-5.6, TexSpan=8.6, N=1024)
N = D['N']; M = N * 2
PX = D['TexSpan'] / N * 10.0          # 1024 텍셀 mm
PXM = D['TexSpan'] / M * 10.0         # 2048 텍셀 mm
RE = 0.45                             # 바깥 모서리 둥글기 (mm, 판 메시 벽 위 끝과 같다)
Z_FIELD = -1.25                       # 바닥 (테두리 윗면 0)

# ── 원본 모델 치수 (mm, 원본 단위) ──
ZC = -2.195                           # 고리 구멍 넷의 가운데 (가운데 돔 꼭대기)
Z_CUT = -14.75                        # 원본 고리를 떼는 가장 좁은 목
RIM_Y = 0.595                         # 테두리 윗면 높이 (히스토그램 0.575~0.6)
DOME_R = 1.90                         # 돔 + 둘레 홈 + 받침 테 (1.85에서 매듭 시작 2.0 사이)
S = D['Top'] * 10.0 / (ZC - Z_CUT)    # 원본 mm → 우리 mm (2.127)

d = np.load(NPZ)
R = d['back'].astype(np.float64)      # +y 쪽에서 -y로 쏜 광선 = 무늬 면 높이 y
st, x0, z0 = float(d['step']), float(d['x0']), float(d['z0'])
hit = np.isfinite(R)
zs = z0 + (np.arange(R.shape[0]) + 0.5) * st
xs = x0 + (np.arange(R.shape[1]) + 0.5) * st
keep = hit & (zs[:, None] > Z_CUT)                      # 원본 고리 떼기
# 바깥 가장자리가 평평한 뒤쪽으로 둥글게 떨어지는 띠(y < 바닥)는 외곽에서 뺀다: 바깥·구멍에서 이어진 낮은 곳만
low = keep & (R < -0.08)
seed = low & ndi.binary_dilation(~keep, iterations=2)
fall = ndi.binary_propagation(seed, mask=low)
cover = keep & ~fall
cover = ndi.binary_opening(cover, iterations=1)
lab, nl = ndi.label(cover)
if nl > 1:                                              # 떼고 남은 부스러기 지우기
    sizes = ndi.sum(cover, lab, range(1, nl + 1)); cover = lab == (1 + int(np.argmax(sizes)))
print('model grid', R.shape, 'step', st, 'scale', round(S, 4), 'cover px', int(cover.sum()), 'fall px', int(fall.sum()))

# 높이: 테두리 0, 우리 mm. 외곽 밖은 -RE로 채워 흐림·옮기기에서 NaN·튀는 값이 안 섞이게
h_m = np.where(cover, (np.nan_to_num(R, nan=0.0) - RIM_Y) * S, -RE)
rr_m = np.hypot(xs[None, :], zs[:, None] - ZC)
seat = cover & (rr_m < DOME_R)
h_m = np.where(seat, 0.0, h_m)                         # 돔 자리는 테두리 높이로 판판하게 (보석 받침이 덮는다)
# 외곽 거리 (원본 칸에서 재고 우리 mm로)
du_m = (ndi.distance_transform_edt(cover) - ndi.distance_transform_edt(~cover)) * st * S

# ── 우리 텍스처 격자(2048, 행 0 = 아래 Y)로 옮기기 ──
g2 = (np.arange(M) + 0.5) / M * D['TexSpan']
X = D['TexX0'] + g2                                    # cm, 열
Y = D['TexY0'] + g2                                    # cm, 행
mx = (X[None, :] * 10.0 / S - x0) / st - 0.5           # 원본 칸 (열)
my = (ZC - Y[:, None] * 10.0 / S - z0) / st - 0.5      # 원본 칸 (행), Y 위 = z 작은 쪽
mx = np.broadcast_to(mx, (M, M)).astype(np.float32); my = np.broadcast_to(my, (M, M)).astype(np.float32)
h = cv2.remap(h_m.astype(np.float32), mx, my, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=-RE)
d_u = cv2.remap(du_m.astype(np.float32), mx, my, cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=-5.0)
inside = d_u > 0
print('ours size cm: x', round(float(np.ptp(np.broadcast_to(X[None, :], (M, M))[inside]) + PXM * 0.1), 2),
      'y', round(float(np.ptp(np.broadcast_to(Y[:, None], (M, M))[inside]) + PXM * 0.1), 2),
      'top', round(float(np.broadcast_to(Y[:, None], (M, M))[inside].max()), 3), 'bottom', round(float(np.broadcast_to(Y[:, None], (M, M))[inside].min()), 3))
hin = h[inside & (d_u > 1.0)]
print('h pct 1/5/25/50/75/95/99', np.percentile(hin, [1, 5, 25, 50, 75, 95, 99]).round(3))


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def down(a, k):
    n = a.shape[0] // k
    return a.reshape(n, k, n, k).mean(axis=(1, 3))


# ── 결·바닥 얼룩 (pendant_bake.py 4회와 같은 방식, 윗면 기준만 이 모델 높이로) ──
up_k = smoothstep(-0.95, -0.65, h) * inside             # 매듭·테두리 윗면 (바닥 -1.25~-1.15, 매듭 -0.7~-0.15)
rng = np.random.default_rng(39)
def noise(cells, m):
    return cv2.resize(rng.random((cells, cells)).astype(np.float32), (m, m), interpolation=cv2.INTER_CUBIC)
grain = 0.5 * noise(48, M) + 0.3 * noise(180, M) + 0.2 * ndi.gaussian_filter(rng.random((M, M)).astype(np.float32), 1.0) * 2.5
grain = (grain - grain.min()) / (grain.max() - grain.min())
z = h + (1 - up_k) * (grain - 0.5) * 0.07 + up_k * (grain - 0.5) * 0.012
dwall = ndi.distance_transform_edt(up_k < 0.5) * PXM
open_t = smoothstep(0.3, 1.8, dwall)
blt = 0.5 * noise(29, M) + 0.3 * noise(72, M) + 0.2 * noise(170, M)
blt = (blt - blt.mean()) / blt.std()
patch = smoothstep(-0.9, 1.8, blt + 1.2 * (open_t - 0.5))
tone = np.clip(0.1 + 0.3 * open_t + 0.45 * patch + 0.2 * (grain - 0.5), 0, 1).astype(np.float32)


def round_edge(zz, dd_full):
    dd = np.clip(dd_full, 0, RE)
    cap = -RE + np.sqrt(np.maximum(RE * RE - (RE - dd) ** 2, 0))
    return np.where(dd_full > 0, np.minimum(zz, cap), -RE)


zm = round_edge(ndi.gaussian_filter(h, 2.0), d_u)
z = round_edge(z, d_u)

# ── 1024로 줄여 노멀·마스크 (pendant_bake.py와 같은 채널) ──
z1 = down(z, 2).astype(np.float32); zm1 = down(zm, 2).astype(np.float32); du1 = down(d_u, 2).astype(np.float32)
g1 = down(grain, 2); tone1 = down(tone, 2)
gy, gx = np.gradient(z1, PX)
gx = np.clip(gx, -8, 8); gy = np.clip(gy, -8, 8)
nrm = np.dstack([-gx, -gy, np.ones_like(z1)]); nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
raised = smoothstep(-0.95, -0.65, z1)
cav = np.maximum(0, ndi.gaussian_filter(z1, 0.25 / PX) - z1) * 1.3 + np.maximum(0, ndi.gaussian_filter(z1, 0.9 / PX) - z1) * 0.45
ao = np.clip(1 - cav, 0.2, 1)
wear = np.clip((z1 - ndi.gaussian_filter(z1, 0.15 / PX)) * 7, 0, 1)
a_ch = raised * g1 + (1 - raised) * tone1
mask = np.dstack([raised, ao, wear, a_ch])
outside = du1 <= -0.3
mask[outside] = [1, 1, 0, 0.5]; nrm[outside] = [0, 0, 1]
mask[:64, :64] = [1, 1, 0, 0.5]; nrm[:64, :64] = [0, 0, 1]
assert not (outside[:64, :64] == False).any(), '벽 UV 자리(0~64 텍셀)에 펜던트가 걸친다'


def save_rgb(path, a):
    from PIL import Image
    a8 = np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
    Image.fromarray(np.flipud(a8)).save(path)


save_rgb(os.path.join(OUT, 'T_HealerPendantNormal.png'), nrm * 0.5 + 0.5)
save_rgb(os.path.join(OUT, 'T_HealerPendantMask.png'), mask)
hdr = dict(D); hdr.update(PX=PX, Z_FIELD=Z_FIELD, RE=RE, ZQ=10000, DQ=500, source='cults vaseb777 celtic-cross-pendant-with-trinity-knotwork', scale=S,
                          note='rows from bottom (v up); int16 height mm*ZQ (rim top 0) then int16 outline distance mm*DQ (inside +)')
with gzip.open(os.path.join(OUT, 'Src', 'pendant_field.bytes'), 'wb') as f:
    hb = json.dumps(hdr).encode('utf-8')
    f.write(len(hb).to_bytes(4, 'little')); f.write(hb)
    f.write(np.clip(np.round(zm1 * 10000), -32767, 32767).astype('<i2').tobytes())
    f.write(np.clip(np.round(du1 * 500), -32767, 32767).astype('<i2').tobytes())
print('z range', float(z1[du1 > 0].min()), float(z1[du1 > 0].max()), 'raised share', round(float(raised[du1 > 0].mean()), 3))

# ── 미리보기: 간이 셰이딩 (위 왼쪽 빛, 은), 위가 위 ──
Lv = np.array([-0.4, 0.5, 0.77]); Lv /= np.linalg.norm(Lv)
Hv = Lv + np.array([0, 0, 1]); Hv /= np.linalg.norm(Hv)
ndl = np.clip((nrm * Lv).sum(2), 0, 1); ndh = np.clip((nrm * Hv).sum(2), 0, 1)
alb = 0.2 * (0.45 + 1.1 * tone1) * (1 - raised) + 0.85 * (0.9 + 0.1 * g1) * raised
sh = (alb * (0.25 + 0.75 * ndl) + raised * 0.9 * ndh ** 60 + 0.15 * ndh ** 8) * ao
sh = np.where(du1 > 0, sh, 0.12).astype(np.float32)
cv2.imwrite(os.path.join(PREV, 'mesh_shade.png'), np.flipud(np.clip(sh * 255, 0, 255).astype(np.uint8)))
hv = np.where(du1 > 0, (z1 - Z_FIELD - 0.2) / (0.2 - Z_FIELD - 0.2), 0)
cv2.imwrite(os.path.join(PREV, 'mesh_height.png'), np.flipud(np.clip(hv * 255, 0, 255).astype(np.uint8)))
cv2.imwrite(os.path.join(PREV, 'mesh_raised.png'), np.flipud(np.clip(raised * 255 * (du1 > 0), 0, 255).astype(np.uint8)))
print('previews ->', PREV)
