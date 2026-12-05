# 변경 사항 (_dg 브랜치)

main 대비 이 브랜치에서 바뀐 내용입니다. 조작법은 `조작설명서.md`에 따로 정리했습니다.

## 1. VR 화면이 하늘만 보이던 문제: 그래픽 API를 DX12 → DX11로 변경

- **증상**: Quest Link로 Play 하면 헤드셋과 Game 뷰에 하늘만 보이고 지형·손·HUD가 전혀 그려지지 않았습니다. Scene 뷰와 PC 모드는 정상이었습니다.
- **원인**: Unity 6000.3.21f1 + 빌트인 렌더 파이프라인 + OpenXR(Single Pass Instanced) 조합을 **Direct3D 12**로 돌릴 때 발생했습니다. Windows 그래픽 API가 "자동"이라 DX12가 선택되고 있었습니다.
- **조치**: `ProjectSettings/ProjectSettings.asset`에서 Windows 그래픽 API 자동 선택을 끄고 순서를 **Direct3D11, Direct3D12**로 지정했습니다.
- **확인 방법**: 에디터 제목 표시줄 끝에 `<DX11>`이 보이면 적용된 상태입니다. `<DX12>`로 보이면 에디터를 재시작하세요.
- **주의**: 이 설정을 다시 자동(DX12)으로 돌리면 같은 문제가 재발합니다.
- Unity 버전, 패키지 버전, 렌더 모드(Single Pass Instanced)는 바꾸지 않았습니다.

PC(Windows)에서 VR이 켜지도록 XR 설정도 main과 달라졌습니다. `Assets/XR/XRGeneralSettingsPerBuildTarget.asset`에 Standalone용 OpenXR 로더가 추가됐고, `OpenXR Package Settings.asset`에서 Standalone 쪽 기능 3개가 켜졌습니다.

VR 인식도 함께 고쳤습니다. Link에서는 시작 시점에 `XRSettings.isDeviceActive`가 아직 false라서 PC 모드로 떨어지던 것을, XR 디스플레이 서브시스템이 있으면 VR로 시작하도록 바꿨습니다. (`TrailWalker.HeadsetPresent`)

## 2. 궁수 직업 추가

- 활, 활시위 당기기, 화살, 도약 대시를 추가했습니다.
- 궁수 관련 파일은 `Assets/Archer/`로 분리했습니다. 기존 클래스(`TrailWalker`, `TrailXR`, `TrailDesktop`, `WarriorRun`)는 `partial`로 나눠 궁수 쪽 코드를 별도 파일에 뒀습니다.
- 검사의 텔레포트는 건드리지 않았습니다.

## 3. 시작 시 직업 선택

- 처음에는 맨손으로 시작하고, 검사와 궁수 중 하나를 고릅니다. 고른 뒤에는 다른 무기를 잡을 수 없습니다.
- 직업을 고르기 전에는 이동·대시·텔레포트가 막히고 회전만 됩니다. (`RigDriver.Rooted`)
- VR에서는 검(왼쪽)과 활(오른쪽)이 눈앞 가슴 높이에 고정으로 떠 있고, 손을 대고 그립을 쥐면 선택됩니다. PC는 1 / 2 키입니다.

## 4. 그립 고정

- 검이나 활은 그립을 한 번 쥐면 놓아도 손에 붙어 있습니다. (`Assets/Warrior/XR/StickyHand.cs`)
- 검은 반대 손으로 그립을 쥐면 옮겨 잡습니다.
- 활은 잡은 손의 그립 + 트리거를 1초 같이 누르면 내려놓습니다.
- 활시위와 포션은 기존대로 그립을 쥐고 있는 동안만 잡힙니다.

## 5. 캠프 상점 (하이캠프 교체)

- 기존 하이캠프의 파란 천막, 빨간 천막, 오두막을 씬에서 제거했습니다. 마당 소품(가로등 등)은 `Camp > Yard`로 남겼습니다.
- **대장간** (`Camp > Smithy`, 캠프 오른쪽): 붉은 기와지붕 건물, 화로·굴뚝·모루·작업대·숫돌, 대장장이 NPC.
  - 강철 장검 80 G (+25%), 별빛 검 220 G (+60%), 사냥꾼의 활 80 G (+25%), 별빛 장궁 220 G (+60%)
  - 사면 손에 든 무기의 외형과 공격력이 바뀝니다. 자기 직업 무기만, 더 높은 등급만 살 수 있습니다.
- **포션 상점** (`Camp > PotionShop`, 캠프 왼쪽): 청록 줄무늬 천막, 포션 선반, 가마솥, 연금술사 NPC.
  - 체력 포션 30 G (포션 +1, 최대 5), 마력 포션 40 G (마력 +3, 최대 9)
- **NPC** (`CampKeeper`): 길잡이 캐릭터 모델에 색·모자·도구를 입혔습니다. 가까이 가면 고개를 돌려 보고, 계산대 앞에 서면 안내 문구가 뜹니다.
- **구매**: VR은 물건에 손을 약 1초 대고 있기, PC는 바라보고 B.
- **골드와 마력**: 시작 100 G, 슬라임 처치 시 15 / 분열 30 / 분열체 10 G. 마력 1로 충전 없이 강공격(검) 또는 즉시 집중 사격(활).
- 건물과 소품은 `Assets/Camp/Editor/CampBuilder.cs`가 코드로 생성합니다. `Tools > Blade Trail > Rebuild Camp`로 다시 만들 수 있습니다.
- 이동 충돌(`ValleyWalk`)을 새 건물 위치에 맞게 고쳤습니다.

## 6. 추가된 주요 파일

| 위치 | 내용 |
| --- | --- |
| `Assets/Archer/` | 궁수 스크립트, 활 에셋, 효과음, 활 빌더 |
| `Assets/Camp/Scripts/` | `CampForge`, `CampApothecary`, `CampKeeper`, 거래 로직(`TrailWalker.Forge.cs`) |
| `Assets/Camp/Game/` | 골드·무기 등급(`WarriorRun.Forge.cs`), 포션·마력(`WarriorRun.Apothecary.cs`) |
| `Assets/Camp/Editor/CampBuilder.cs` | 대장간·포션 상점·NPC 소품 생성, 씬 배치 |
| `Assets/Camp/Forge/`, `Assets/Camp/Apothecary/`, `Assets/Camp/Meshes/` | 생성된 메시, 프리팹, 머티리얼 |
| `Assets/Warrior/XR/StickyHand.cs` | 그립 고정 |
| `조작설명서.md` | VR / PC 조작법 |

## 7. 아직 헤드셋으로 확인하지 못한 것

- 그립 고정 동작
- 새 대장간·포션 상점에서 손으로 구매하기
- NPC 안내 문구
- 궁수 무기 구매, 슬라임 골드, 전투 중 마력 소모

## 8. 2차 작업 (스킬, 데미지 표시, 포션, VR 대시 키)

- **VR 대시 키 변경**: 왼손 Y → **오른손 A**. 이동(왼쪽 스틱)과 대시를 다른 손으로 눌러 움직이면서 대시할 수 있습니다. 원래 오른손 A였던 "다음 지점 이동"은 왼손 Y로 옮겼습니다. (`TrailXR.cs`)
- **스킬 3개** (`Assets/Skills/`): 별빛 검기(직선 관통), 회오리 베기(주변 범위), 유성 낙하(지정 범위).
  - PC는 숫자 키 1 / 2 / 3, VR은 오른쪽 스틱 위 / 아래 / 누르기.
  - 마력 1 / 2 / 3 소모, 재사용 3 / 7 / 12초. 직업 선택 시 마력 3 지급, 5초마다 1 회복.
  - 이펙트는 `TrailSkills.cs`가 코드로 만든 메시와 가산 셰이더(`SkillGlow.shader`)로 그립니다. 규칙은 `WarriorRun.Skills.cs`.
- **적 머리 위 데미지 표시** (`TrailDamage.cs`): 맞은 적 위에 숫자가 떠오르고 체력 막대가 4초간 보입니다. 검, 화살, 스킬 모두 적용. VR에서 오른쪽 위 HUD를 보지 않아도 됩니다.
- **포션**: 허리 포션 모델(`Vial`)의 유리·액체 색만 붉게 바꾼 `VialRed.asset`을 만들었습니다. 포션 상점의 판매품(빨강 = 체력, 파랑 = 마력)과 선반·상자 재고를 전부 이 모델로 교체했습니다. 기존의 단순한 병 메시는 쓰지 않습니다.
- 확인: PC 모드 플레이에서 세 스킬 발동, 슬라임 피해·골드 지급, 데미지 숫자, 스킬 줄 HUD를 확인했습니다. **VR 헤드셋으로는 아직 확인하지 못했습니다** (오른손 A 대시, 스틱 스킬 입력, 숫자 가독성).
