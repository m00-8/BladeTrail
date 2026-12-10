// 힐러 손 빛 공용 (HandAura 붙은 띠·바깥 겹 + HandAuraMask 손 표면 빛, 12/5 7차).
// 세 겹이 같은 손 기준 좌표·같은 시간으로 빛 무늬를 계산해서, 손 표면 빛·붙은 띠·바깥 겹이 이어져 보인다.
#ifndef HEALER_AURA_COMMON_INCLUDED
#define HEALER_AURA_COMMON_INCLUDED

float4 _Col0, _Col1;   // 0 여명 주황(바깥 끝·군데군데), 1 노란 금빛(손 쪽, 대부분)
float _AuroraScale, _AuroraSpeed, _AuroraFloor, _AuroraPeak, _HueScale, _DawnEdge, _DawnPatch, _RidgeAmt;
float _MaskInner, _MaskOuter;
float _Amount, _Flare, _UseSmoothNormal;
float4 _MaskCenter;
float4x4 _WorldToHand;   // 스크립트가 넣는다: 무늬를 손에 붙여 두려고 (손을 돌리면 같이 돈다)

float3 hash33(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx) * 2.0 - 1.0;
}

// 3D 기울기 노이즈, 대략 0..1
float noise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float n000 = dot(hash33(i), f);
    float n100 = dot(hash33(i + float3(1, 0, 0)), f - float3(1, 0, 0));
    float n010 = dot(hash33(i + float3(0, 1, 0)), f - float3(0, 1, 0));
    float n110 = dot(hash33(i + float3(1, 1, 0)), f - float3(1, 1, 0));
    float n001 = dot(hash33(i + float3(0, 0, 1)), f - float3(0, 0, 1));
    float n101 = dot(hash33(i + float3(1, 0, 1)), f - float3(1, 0, 1));
    float n011 = dot(hash33(i + float3(0, 1, 1)), f - float3(0, 1, 1));
    float n111 = dot(hash33(i + float3(1, 1, 1)), f - float3(1, 1, 1));
    float n = lerp(lerp(lerp(n000, n100, u.x), lerp(n010, n110, u.x), u.y),
                   lerp(lerp(n001, n101, u.x), lerp(n011, n111, u.x), u.y), u.z);
    return saturate(n * 0.75 + 0.5);
}

// 두 옥타브를 서로 반대 방향으로 흘린다: 합치면 한쪽으로 흐르지 않고 제자리에서 모양만 바뀐다
float churn(float3 q, float t)
{
    float a = noise3(q + float3(0.61, -0.43, 0.52) * t);
    float b = noise3(q * 2.17 + float3(-0.57, 0.49, -0.38) * t * 1.3 + 3.7);
    return a * 0.62 + b * 0.38;
}

// 오로라용: 두 옥타브를 서로 다른 주기로 앞뒤로 흔든다(직선으로 흘리지 않음). 커튼처럼 이리저리 쏠리며 모양이 바뀌되
// 어느 한쪽(위 등)으로 계속 흘러가지 않는다
float3 sway(float t, float3 ph)
{
    return float3(sin(t * 1.66 + ph.x), sin(t * 1.22 + ph.y), sin(t * 1.42 + ph.z));
}

float slosh(float3 q, float t)
{
    float a = noise3(q + sway(t, float3(0.0, 1.3, 2.1)) * 0.6);
    float b = noise3(q * 2.17 + sway(t * 1.37, float3(2.4, 0.2, 1.1)) * 0.5 + 3.7);
    return a * 0.62 + b * 0.38;
}

float AuraMask(float3 wPos)
{
    return 1.0 - smoothstep(_MaskInner, _MaskOuter, distance(wPos, _MaskCenter.xyz));
}

// 색 (12/5 "오로라 싹 빼고 여명처럼 주황빛 조금"): 노란 금빛이 대부분이고, 바깥 끝(밖으로 흘러나가는 끝)과
// 색 노이즈 g가 높은 자리만 여명 주황으로 부드럽게 넘어간다. f: 띠 바깥쪽으로 갈수록 1
// _DawnEdge: 바깥 끝이 주황으로 가는 정도, _DawnPatch: 군데군데 주황 자리의 세기
float3 AuraColor(float g, float f)
{
    float w = saturate(f * _DawnEdge + (g - 0.5) * _DawnPatch);
    return lerp(_Col1.rgb, _Col0.rgb, smoothstep(0.15, 0.95, w));
}

// 손 기준 위치 hp(m)의 빛 무늬 밝기(_AuroraFloor~_AuroraPeak + 빛줄기)와 색 노이즈 g(대략 0.5 중심, AuraColor에 넘긴다).
// (이름은 "오로라"로 남았지만 이제 색은 금빛·주황뿐이고, 이건 밝기 무늬와 움직임이다)
// 몇 cm 크기의 빛 덩어리가 휘어지며(도메인 왜곡) 몇 초에 걸쳐 이리저리 쏠리고 모양을 바꾼다. 가운데 등고선은 가는 빛줄기로 더 밝다
float AuroraAt(float3 hp, float t, out float g)
{
    float3 q = hp * _AuroraScale;
    float w = slosh(q * 0.55 + 7.3, t * 0.7 + 4.0);
    float n = slosh(q + (w - 0.5) * 2.4, t);
    float broad = smoothstep(0.34, 0.66, n);
    float ridge = 1.0 - smoothstep(0.0, 0.06, abs(n - 0.5));
    g = slosh(hp * _HueScale + 19.1, t * 0.6 + 9.0);
    return lerp(_AuroraFloor, _AuroraPeak, broad) + ridge * _RidgeAmt;   // _RidgeAmt: 가는 빛줄기 밝기 (0이면 덩어리만)
}

#endif
