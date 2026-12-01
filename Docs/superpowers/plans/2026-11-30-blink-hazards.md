# 순간이동 장애물 3종 — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 기획서 3장의 방해탄병·차단 구역·스팸 메일을 만들어 EnemyTest·TuningLab에 예시로 둔다.

**Architecture:** 차단 구역은 씬에 놓는 컴포넌트와 정적 목록(`GlitchBlockZones`, `GlitchHazards`와 같은 틀)이고 모든 순간이동 판정(`PlayerGlitch`)이 출발·도착·경로를 검사한다. 방해탄병과 스팸 발신자는 원거리 적 계열(`RangedFsmDefinition`·`RangedCombat2D`·`EnemyProjectiles`)에 공격 종류 두 개를 더한다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, NUnit(Test Framework 1.6)

**Spec:** https://glitch-combat-spec.genial-loach-0094.chatgpt.site/ 3장(판정 시점: "방해탄은 맞은 순간부터, 차단 구역은 순간이동을 시도할 때, 스팸 메일은 폭발하는 순간") + 아래 '결정'. 수치가 없는 값은 계획에서 정했다(사용자 결정: "제가 정한 값으로 계획"). 2026-11-30 새 기능 페이지(https://glitch-play.genial-loach-0094.chatgpt.site/new-features)의 값으로 고쳤다(사용자 요청 "고치고 구현 시작"): 방해탄 잠금 1.2초, 스팸 메일 점선 0.2초 → 테두리 0.4초 → 찍힌 지 0.6초에 폭발. 피해는 그 페이지의 '피해 1'(적 체력 5 척도) 대신 우리 원거리 척도 10을 쓴다.

**Depends on:** `2026-11-30-blink-and-input-spec.md`(지형 순간이동 일반화) — 차단 구역은 지형 순간이동에도 적용되므로 그 뒤에 한다.

## 결정 (모두 계획에서 정한 기본값, 바꾸려면 말씀만)

**방해탄병** (`RangedAttack.Interference`, 프리팹 `Prefabs/Enemies/Ranged/RangedInterference`, 보라색 임시 도형)
- 체력 30, 인식 12(기존 원거리와 같은 시야·화면 규칙), 제자리.
- 조준: 보라 **점선**을 플레이어 쪽으로 0.6초(따라가며 조준, 마지막 0.2초 고정) → 방해탄 발사, 발사 시작 간격 3초.
- 방해탄: 속도 10, 반지름 0.25, 지형에 막힘. 맞으면 **피해 없이** 순간이동 1.2초 잠금(`PlayerGlitch.BlockFor`, 무적 중에도 잠김), 이동·점프·공격은 그대로. 잠긴 동안 순간이동 마커는 빨강(`Cooldown`), HUD 문구 `GLITCH JAMMED`.
- 발사자가 죽어도 날아가던 탄은 남고 구역 클리어 때 지워진다(기존 탄과 같음).

**차단 구역** (`GlitchBlockZone`, 씬 배치, 기본 4×4)
- 보라 빗금 사각형(타일 반복, 정렬 1 — 플레이어 50보다 아래), 오브젝트가 켜져 있는 동안 항상 활성.
- 막는 것: **모든 순간이동**(적 글리치·잠복 진입·출현·지형 순간이동·강타 추격). 휴식 구역 'SHIFT' 이동은 대본 이동이라 막지 않는다.
- 판정(시도할 때): 출발 중심이 구역 안(경계 포함), 도착 중심이 구역 안, 또는 **출발 중심→도착 중심 직선이 구역에 닿으면** 실패 → 제자리. 미리보기 이유 새 값 `GlitchBlockReason.Blocked`(enum 끝에 추가), 빨간 마커 + HUD `BLOCKED`.
- 구역 안에서도 걷기·점프·공격 가능. 기존 영역 전개형(즉사)은 그대로 둔다(다른 장애물).

**스팸 발신자** (`RangedAttack.SpamMail`, 프리팹 `Prefabs/Enemies/Ranged/RangedSpam`, 임시 도형)
- 체력 30, 인식 12, 제자리. 4초마다 **그 순간 플레이어 몸 중심**에 봉투를 찍는다(봉투는 움직이지 않음).
- 봉투: 반지름 1.8의 점선 원 0.2초 → 테두리가 0.4초에 걸쳐 차오름 → 찍힌 지 0.6초 **폭발 순간** 플레이어 중심이 원 안(경계 포함)이면 피해 10(방향 = 봉투→플레이어, 끊지 않음, 무적이면 무시) → 잔광 0.3초(피해 없음).
- 발신자가 죽어도 찍힌 봉투는 터지고, 구역 클리어 때 지워진다(`EnemyProjectiles`의 새 종류 `Mail`).

**배치**: EnemyTest에 방해탄병·스팸 발신자·차단 구역 1개씩(기존 18유닛 간격 뒤쪽, 기존 배치는 그대로), TuningLab에 차단 구역 1개(위쪽 바닥과 오른쪽 벽 사이 경로를 막는 자리). CoreLoopStage·Stage2는 바꾸지 않는다.

## Global Constraints

- 기존 적·수치·배치는 바꾸지 않는다. 열거형은 끝에만 추가(`RangedAttack`, `ProjectileKind`, `GlitchBlockReason`).
- 그리기 순서는 플레이어(50)보다 낮게(`RenderOrderTests`). 새 HUD 글자는 영문(Galmuri에 있음).
- 커밋은 사용자 요청 때만. 테스트는 창 없는 배치.

## Review Focus

- 차단 구역 경로 판정이 모든 순간이동 경로(잠복 출현의 마커→도착, 지형 순간이동, 예약 글리치)에 빠짐없이 걸린다 → Task 1.
- 막힌 시도가 쿨타임·예약·락온·콤보 상태를 바꾸지 않는다(제자리 그대로) → Task 1.
- 방해탄 잠금이 피격 무적·약한 피격 0.2초 제한과 겹쳐도 더 긴 쪽으로만 남는다 → Task 2.
- 스팸 메일은 찍힌 뒤 플레이어를 따라가지 않고, 폭발 한 번만 피해를 준다(잔광·다음 프레임 없음) → Task 3.
- 구역 클리어·씬 재시작에서 남은 봉투·방해탄이 지워진다 → Task 2·3.

---

### Task 1: 차단 구역

**Files:** Create `Units/Features/GlitchBlockZones.cs`(정적 목록), `Flow/GlitchBlockZone.cs`(씬 컴포넌트·빗금 표시), 빗금 타일 PNG; Modify `Player/PlayerGlitch.cs`, `Player/IPlayerActionState.cs`(enum), `Flow/StageFlowView.cs`(문구), `Scenes/TuningLab.unity`, `Scenes/EnemyTest.unity`; Test `PlayMode/GlitchBlockZoneTests.cs`

**Interfaces — Produces:**

```csharp
public interface IGlitchBlockZone { Rect Area { get; } }   // world rect, read each check
public static class GlitchBlockZones
{
    public static void Add(IGlitchBlockZone zone); public static void Remove(IGlitchBlockZone zone);  // OnEnable / OnDisable
    // True when either point is inside (edges count) or the segment between them touches a zone.
    public static bool Blocks(Vector2 from, Vector2 to);
}
public enum GlitchBlockReason { None, OutOfRange, OffScreen, GateClosed, NoSpace, Cooldown, Busy, Blocked }
```

`PlayerGlitch.Evaluate`·`PreviewSurface`·`TryEmerge`(마커→출현 지점)에서 이유 결정 순서: 거리 → 화면 → 문 → **차단** → 공간 → 쿨타임.

- [ ] **Step 1: 실패 테스트** — `StartingInsideIsBlocked`, `ArrivingInsideIsBlocked`, `CrossingIsBlocked`(양끝 밖), `SameSideTargetIsNotBlocked`, `EdgeCounts`, `WalkingAndAttackingInsideStillWork`, `EmergenceAcrossAZoneIsBlocked`, `BlockedTryLeavesEverythingAsItWas`(위치·쿨타임·콤보·락온).
- [ ] **Step 2~4**

### Task 2: 방해탄병

**Files:** Modify `Units/Features/RangedActionContracts.cs`, `Units/Fsm/RangedFsmDefinition.cs`, `Units/Features/RangedCombat2D.cs`, `Units/Features/EnemyProjectiles.cs`(+View), `Units/Features/RangedVisual2D.cs`(점선 조준), `Player/PlayerUnit.cs`(`IGlitchJammable`), `Flow/StageFlowView.cs`(`GLITCH JAMMED`); Create 프리팹·정의·FSM 에셋, 점선 타일 PNG; Test `RangedEnemyTests.cs`

**Interfaces — Produces:**

```csharp
// Units/Features: a hit that only locks teleporting.
public interface IGlitchJammable { void Jam(float seconds); bool IsJammed { get; } }
// ProjectileSpec gains: public float JamSeconds;   ProjectileKind gains Jam (end)
// RangedAttack gains Interference (end)
```

- [ ] **Step 1: 실패 테스트** — `InterferenceAimsWithADottedLineThenFires`, `JamLocksGlitchWithoutDamage`, `JammedPlayerStillMovesJumpsAttacks`, `JamWhileInvulnerableStillLocks`, `ShotsVanishOnRoomClear`(기존 테스트에 종류 추가), 에셋 검사(EditMode: 프리팹·정의·FSM 연결, 그리기 순서).
- [ ] **Step 2~4**, 배치(EnemyTest).

### Task 3: 스팸 발신자와 스팸 메일

**Files:** Modify `RangedActionContracts.cs`, `RangedFsmDefinition.cs`, `RangedCombat2D.cs`, `EnemyProjectiles.cs`(+View: 점선 원·차오르는 테두리·잔광); Create 프리팹·정의·FSM 에셋; Test `RangedEnemyTests.cs`

**Interfaces — Produces:**

```csharp
// ProjectileKind gains Mail (end): zero velocity, Lifetime = fuse, BlastRadius, explodes once at the end.
// RangedAttack gains SpamMail (end)
// ProjectileSpec gains: public float FuseDelay;   // the dotted-circle-only part before the border fills
```

- [ ] **Step 1: 실패 테스트** — `MailLandsWhereThePlayerWas`(찍힌 뒤 플레이어 이동 → 봉투 고정), `ExplodesOnceAfterTheFuse`(0.6초에 피해 10 한 번), `OutsideTheCircleIsSafe`, `EdgeCounts`, `AfterglowDoesNoHarm`, `SenderDeathLeavesMailTicking`, `RoomClearRemovesMail`, 에셋 검사.
- [ ] **Step 2~4**, 배치(EnemyTest).

### Task 4: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode → 별도 검토 → 재현·수정 → 문서 3개.
- [ ] 손 확인은 사용자(EnemyTest·TuningLab).

## 범위 밖

장애물 전용 그림·효과음(임시 도형·기존 효과음), CoreLoopStage 배치, 게임패드.
