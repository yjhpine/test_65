# 순간이동·좌클릭 규칙을 전투 기획서에 맞추기 — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 지형 순간이동을 기획서대로(빈손에서도, 발밑과 같은 색 면만, 땅을 밟고 있을 때만, 벽·천장에서 이동) 바꾸고, 좌클릭을 '짧게 떼면 베기, 0.3초 누르면 강타, 최대 차지 자동 강타'로 바꾸며, 내려놓기를 그 자리로 바꾼다.

**Architecture:** 지형 색은 지형 오브젝트의 새 컴포넌트 `TerrainLink`(그룹 번호·색)가 정하고, 모터가 밟고 있는 콜라이더를 기록한다. 면 찾기(`SurfaceUtility`)는 그룹으로 거르고, 적 선택과 지형 선택은 `PlayerUnit`이 '적 도착 구역 우선' 규칙으로 고른다. 벽·천장 이동은 기존 `PlayerCling`에 더한다. 좌클릭 판정은 `PlayerCharge`가 누름·뗌·최대 시간을 보고 '베기/강타'를 돌려준다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, Input System 1.20, NUnit(Test Framework 1.6)

**Spec:** https://glitch-combat-spec.genial-loach-0094.chatgpt.site/ (2026.11.30) 1·2장 + 연습장 도움말("발밑과 같은 색의 바닥·벽·천장을 겨누면 그 지점으로 순간이동합니다. 붙잡은 적이 있으면 함께 이동합니다.", "0.3초 뒤 금색이 되면 손을 떼서") + 아래 '결정'

**Depends on:** 커밋 전인 '잡은 채 순간이동'·'방어막 우클릭 해제' 작업 폴더 변경(먼저 커밋해 두는 것을 권함).

## 결정

사용자 결정(2026-11-30):
- 지형 색: **색 그룹을 만들고 예시만** 둔다. 표시 없는 지형은 모두 같은 색(그룹 0). TuningLab에만 2색 예시.
- 벽·천장에 붙은 뒤 **기획서대로 움직인다**(벽 위아래, 천장 좌우).
- 좌클릭: **기획서대로 떼는 순간 베기**. 0.3초 넘게 누르면 베기 없이 강타 준비, 최대 차지에 자동 강타.

계획에서 정한 기본값(바꾸려면 말씀만):
- 지형 순간이동은 **빈손에서도** 된다. 적을 들고 있으면 함께 이동(지금과 같은 운반·3초 재시작). 들고 있는 동안에는 적 대상 순간이동은 없다(지금과 같음).
- **땅 조건**: 이번 물리 단계에 밟고 있는 바닥, 또는 지금 붙어 있는 벽·천장이 '발밑'이다. 공중(점프·낙하·적 순간이동 뒤 낙하)에서는 지형 순간이동 불가 — 마커는 빨강(이유 `Busy`, 문구 없음).
- **색 판정**: 도착 면의 `TerrainLink` 그룹 == 발밑 그룹. 그룹이 다른 면은 후보에서 뺀다(근처에 같은 색 면이 없으면 표시 없음).
- **적 우선**: 커서가 어떤 적의 '도착 구역'(몸 bounds를 플레이어 몸 크기만큼 사방으로 넓힌 사각형) 안이면 그 적을 고른다. 아니면 커서 1.5 안의 같은 색 면, 그것도 없으면 기존 적 조준 보정(3.5)으로 적을 고른다.
- 벽·천장 이동 속도 **7.5**(달리기 15의 절반), 면 끝(여유 0.15)에서 멈춤, 모서리를 돌아 다른 면으로 넘어가지 않음. 벽은 W/S·↑↓(Move.y), 천장은 A/D·←→(Move.x). 천장에서 좌우로 움직이면 그쪽을 바라봄. 이동 중 공간이 막히면 멈춤.
- 최대 차지 **1.0초**(`StrongStrikeTuning.maxChargeTime`). 0.3초 전 떼기 = 위치별 베기, 0.3~1.0초 떼기 = 강타, 1.0초 도달 = 자동 강타.
- 베기가 떼는 순간 시작하므로 공격 중 '예약 입력'도 뗄 때 예약된다. 잠복 중 출현과 적을 든 채 던지기는 **누르는 순간** 그대로(기획서 "누르는 순간 발동").
- 내려놓기: **들고 있던 자리에서 놓는다**(지형에 끼지 않는 운반 위치 그대로, 놓으면 떨어짐).

## Global Constraints

- 기존 수치(Player/Glitch/Combat/Shield/StrongStrike/Grab Tuning 값, 적 FSM, 카메라)는 바꾸지 않는다. 새 값은 `StrongStrikeTuning.maxChargeTime`(1.0)·`GrabTuning.surfaceCrawlSpeed`(7.5)에만.
- 씬 배치는 TuningLab의 색 예시만 바꾼다(사용자 승인). 다른 씬은 손대지 않는다.
- `Unit`·`FsmRuntime`은 바꾸지 않는다. Animation Event 금지. 공유 에셋에 실행 상태를 쓰지 않는다.
- 커밋은 사용자 요청 때만. 테스트는 창 없는 배치.

## Review Focus

- 빈손 지형 순간이동이 기존 적 글리치(좌우·위·아래·잠복)를 가로채지 않는다(적 도착 구역 안이면 늘 적) → Task 2.
- 벽·천장을 따라 움직이다 면 끝·다른 지형·닫힌 문에서 몸이 끼거나 빠져나가지 않는다 → Task 3.
- 0.3초 경계·일시정지·히트스톱·피격·컷신 중 누르고 떼기가 베기와 강타를 둘 다 내거나 둘 다 잃지 않는다 → Task 4.
- 들고 있는 동안 좌클릭은 여전히 누르는 순간 던진다(떼기 규칙에 끌려가지 않음) → Task 4.
- 밟은 콜라이더가 그룹 표시 없는 일방통행 발판·문일 때 그룹 판정이 일관된다(표시 없음 = 0) → Task 1.

---

### Task 1: 지형 색 그룹

**Files:** Create `Runtime/Environment/TerrainLink.cs`; Modify `Player/CharacterMotor2D.cs`, `Player/SurfaceUtility.cs`, `Player/PlayerGlitch.cs`, `Scenes/TuningLab.unity`; Test `PlayMode/SurfaceTeleportTests.cs`

**Interfaces — Produces:**

```csharp
// Environment
public sealed class TerrainLink : MonoBehaviour
{
    public int Group { get; }                       // 0 = unmarked terrain
    public static int GroupOf(Collider2D collider);  // TerrainLink on the collider or a parent; else 0
}
// CharacterMotor2D: the collider stood on after RefreshContacts (null in the air)
public Collider2D Ground { get; }
// SurfaceUtility.TryFind gains a group filter (faces of other groups are skipped)
public static bool TryFind(Vector2 cursor, CapsuleCollider2D player, Vector2 root, float radius, float gap, int mask,
    int group, System.Predicate<SurfaceAim> usable, List<Collider2D> overlaps, out SurfaceAim aim);
// PlayerGlitch.PreviewSurface / TryExecuteSurface gain `int group`
```

기존 `SurfaceTeleportTests`의 `TryFind` 호출은 그룹 0을 넘기도록 함께 고친다.

`TerrainLink`은 색(`tint`)을 자식 렌더러에 칠한다(Awake와 OnValidate, 그룹 0은 칠하지 않음). TuningLab: `Floor`·`Left Wall`·`Floor (1)` = 그룹 1(청록), `Step`·`Right Wall` = 그룹 2(분홍).

- [ ] **Step 1: 실패 테스트** — `OnlyFacesOfTheStandingColourAreFound`(그룹 1 바닥에 서서 그룹 2 벽 근처 커서 → 없음, 그룹 1 벽 → 찾음), `UnmarkedTerrainIsOneColour`, `MotorRecordsTheGroundCollider`, `TuningLabTerrainHasTwoColours`(EditMode 또는 씬 검사).
- [ ] **Step 2~4**: 실패 확인 → 구현·씬 → 통과.

### Task 2: 빈손 지형 순간이동, 땅 조건, 적 우선

**Files:** Modify `Player/PlayerUnit.cs`, `Player/PlayerGlitch.cs`(적 도착 구역 판정); Test `SurfaceTeleportTests.cs`, `PlayerGlitchCombatTests.cs`(필요 시)

**Interfaces — Produces:**

```csharp
// PlayerGlitch: whether the cursor is in this enemy's arrival zone (body grown by the player's size).
public bool InArrivalZone(UnitHealth target, Vector2 cursor);
```

`PlayerUnit` 조준: 들고 있지 않으면 ① 적 도착 구역 안 → 기존 적 글리치, ② 같은 색 면 → 지형 순간이동(땅 조건), ③ 그 외 → 기존 적 선택. 들고 있으면 ②만. 땅 조건 실패는 `Busy`. 지형 순간이동 성공의 처리(재배치 버전·콤보 갱신·영역 즉사 검사·붙기)는 Task 2 전의 경로를 그대로 쓴다.

- [ ] **Step 1: 실패 테스트**

```csharp
EmptyHandsShiftMovesOntoTheAimedFloor
AirborneCannotTerrainTeleport              // 점프 중 Shift → 이동 없음, 마커 Busy
FromAWallTheWallIsTheGround                // 벽에 붙은 채 같은 색 면으로 이동 가능
EnemyArrivalZoneWinsOverTerrain            // 바닥 위 적의 왼쪽 겨눔 → 적 글리치(ArrivalTarget == 적)
AimingAwayFromTheEnemyPicksTheFloor
HoldingStillTerrainOnly                    // 기존 잡은 채 테스트 유지
```

- [ ] **Step 2~4**, `PlayerGlitchCombatTests`·`GrabTests` 변화 없음(바뀌면 판정 이유를 원장에 기록).

### Task 3: 벽·천장에서 이동

**Files:** Modify `Player/PlayerCling.cs`, `Player/PlayerUnit.cs`, `Player/GrabTuning.cs`, `Data/GrabTuning.asset`; Test `SurfaceTeleportTests.cs`

**Interfaces — Produces:**

```csharp
// PlayerCling: moves along the face by input in [-1, 1]; stops at the face ends (gap inset) or where the body would overlap terrain.
public void Crawl(float input, float speed, float deltaTime, CapsuleCollider2D body, int obstacleMask);
public BoxCollider2D Surface { get; }
// GrabTuning
public float SurfaceCrawlSpeed { get; }   // 7.5
```

- [ ] **Step 1: 실패 테스트**

```csharp
WallClimbsWithUpAndDown          // 0.2초 W → y 증가, S → 감소, 좌우 입력은 무시
CeilingSlidesWithLeftAndRight    // 방향을 바라봄
CrawlStopsAtTheFaceEnd           // 면 끝 여유 안에서 멈춤, 낙하 없음
CrawlStopsAgainstOtherTerrain    // 벽 중간에 튀어나온 블록에서 멈춤
CarriedEnemyFollowsTheCrawl
```

- [ ] **Step 2~4** (기존 `MovingInputDoesNotMoveWhileClinging`는 '좌우 입력은 벽에서 무시'로 바꾼다).

### Task 4: 좌클릭 떼기 베기·최대 차지 자동 강타

**Files:** Modify `Player/PlayerCharge.cs`, `Player/StrongStrikeTuning.cs`, `Data/StrongStrikeTuning.asset`, `Player/PlayerUnit.cs`; Test `PlayerStrongStrikeTests.cs`, 영향받는 테스트

**Interfaces — Produces:**

```csharp
public enum ChargeRelease { None = 0, Slash = 1, Strong = 2 }
// PlayerCharge: what the last press turned into (replaces ConsumeRelease).
public ChargeRelease ConsumeRelease();
// StrongStrikeTuning
public float MaxChargeTime { get; }   // 1.0, >= ChargeTime
```

`Hold(false)` 0.3초 전 → `Slash`, 이후 → `Strong`, 누른 채 `MaxChargeTime` 도달 → `Strong`(자동). `PlayerUnit`: `Slash`면 지금의 공격 요청(`pendingAttack` + 공격 중이면 예약), `Strong`이면 `strongBuffered`. 강타 설정이 없으면(차지 없음) 지금처럼 누르는 순간 베기. 잠복 중 출현·들고 던지기는 누르는 순간.

- [ ] **Step 1: 실패 테스트**

```csharp
TapSlashesOnRelease               // 누름 → 아직 공격 없음, 뗌 → Side 시작
HoldingPastChargeNeverSlashes     // 0.4초 누름 → 공격 없음, 뗌 → Strong
FullChargeStrikesByItself         // 1.1초 계속 누름 → Strong 한 번, 뗌 → 추가 없음
TapDuringASwingIsTheFollowUp      // 예약은 뗄 때
ThrowStillFiresOnPress / EmergenceStillOnPress
```

- [ ] **Step 2~4**: `PlayerStrongStrikeTests`의 '평타 후 계속 누름' 전제 테스트는 새 규칙으로 고친다. 가상 입력 테스트 Driver의 `AttackPressed`만(누름과 뗌이 같은 프레임)은 베기로 유지된다.

### Task 5: 내려놓기는 그 자리에

**Files:** Modify `Player/PlayerGrab.cs`; Test `GrabTests.cs`

`PutDown` = 지금 운반 위치에서 `Release`(운반 위치는 이미 지형 밖). 테스트 `PressingFAgainPutsItDownAndItResumesActing`(위치 = 운반 위치), `PutDownAgainstAWallDoesNotEmbed` 갱신.

- [ ] **Step 1~4**

### Task 6: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode(기존 배치 실패 6개 외 새 실패 없음) → 별도 검토 → 재현·수정 → `Docs/PrototypeGuide.md`·`PrototypeValidation.md`·`AGENTS.md`.
- [ ] 손 확인은 사용자(TuningLab 2색, 벽 오르기, 짧게/길게 누르기).

## 범위 밖

장애물 3종(별도 계획 `2026-11-30-blink-hazards.md`), 게임패드, 붙기·기어가기 전용 그림, CoreLoopStage·Stage2 지형 색칠.
