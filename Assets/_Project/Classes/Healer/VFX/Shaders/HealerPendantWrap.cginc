// 12/7 6회 6차 궁 반 감싸기 표시 (기획 "궁 트리거. 빛손으로 절반만 감싸는 상태", "절반은 펜던트에 광채보다 약간 작은 원을 기준으로 2초 이내에 맨 윗 지점에서 맨 아랫지점을 다 손으로 덮는게 기준",
//  "광채랑 빛손의 랜더색이 비슷해서 했는지 안했는지 육안으로 보기 어렵다", 목업 A(덮은 자리 꺼짐)는 "신성력끼리 만나는데 왜 사라지냐", "b를 업그레이드", "만나서 하얗게 바뀌게")
// HealerPendantHalo·HealerPendantRays가 같이 쓴다:
//  - 판정 원을 18칸(20도씩, 펜던트 위에서 +x 쪽으로 돌아감: 0~8 = 펜던트 +x 쪽 반(걸었을 때 몸 오른쪽), 9~17 = 반대쪽 반)으로 나눠 칸마다 덮임 0~1 (_WrapBins, 스크립트가 판정 값 그대로 넣음)
//  - 각도·반지름은 펜던트 판(물체 z = 0 평면) 위에서 잰다: 눈에서 이 조각으로 가는 선이 판과 만나는 점. 그래서 펜던트가 기울면 원도 같이 기운다(판정과 같은 원)
// _WrapOn이 0이면 덮임 계산을 건너뛴다 (그때 그림은 이 파일이 없던 때와 같다)
#ifndef HEALER_PENDANT_WRAP_INCLUDED
#define HEALER_PENDANT_WRAP_INCLUDED

float _WrapBins[18];
float _WrapOn, _WrapCY;

// 물체 원점·x·y 축을 눈 공간으로 (정점에서 한 번)
void PendantPlane(out float3 o, out float3 ux, out float3 uy)
{
    o = UnityObjectToViewPos(float3(0.0, _WrapCY, 0.0));
    ux = normalize(mul((float3x3)UNITY_MATRIX_MV, float3(1.0, 0.0, 0.0)));
    uy = normalize(mul((float3x3)UNITY_MATRIX_MV, float3(0.0, 1.0, 0.0)));
}

// 눈 공간 점 vp(빛 판 위 조각)를 지나는 시선이 펜던트 판과 만나는 자리 (판 위 x·y, m. 원 가운데 기준). facing: 판을 얼마나 마주 보나(0 옆면 ~ 1 정면)
float2 PendantPlaneXY(float3 vp, float3 o, float3 ux, float3 uy, out float facing)
{
    float3 n = normalize(cross(ux, uy));
    float3 dir = normalize(vp);
    float dn = dot(dir, n);
    facing = abs(dn);
    dn = dn >= 0.0 ? max(dn, 1e-3) : min(dn, -1e-3);
    float t = dot(o, n) / dn;
    float3 hit = dir * t - o;
    float2 p = float2(dot(hit, ux), dot(hit, uy));
    // 판 지평선 너머(시선이 눈 뒤에서 판과 만남, t < 0)는 만나는 점이 반대편으로 튀어 좌우·위아래가 뒤집힌다.
    // 1회(diag94 가슴 30도, 판을 거의 옆에서 봄)에 화면 위쪽 빛살이 반대쪽 반이 하얘짐 → 뒤집어서 지평선 양쪽 각도를 잇는다
    return t < 0.0 ? -p : p;
}

// 판 위 점 p(원 가운데 기준)의 각도에서 덮임 0~1. 칸 가운데끼리 선형으로 이어서 경계가 20도에 걸쳐 부드럽다
float WrapAt(float2 p)
{
    float t = frac(atan2(p.x, p.y) * 0.15915494 + 1.0);   // 0 = 위, 0.25 = +x, 0.5 = 아래, 0.75 = -x
    float u = t * 18.0 - 0.5;
    float v = 0.0;
    [unroll] for (int k = 0; k < 18; k++)
    {
        float d = u - k;
        d -= 18.0 * round(d / 18.0);   // 한 바퀴 감기 (17번과 0번이 이웃)
        v += _WrapBins[k] * saturate(1.0 - abs(d));
    }
    return saturate(v);
}

#endif
