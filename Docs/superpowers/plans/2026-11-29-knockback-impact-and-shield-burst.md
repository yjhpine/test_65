# 넉백 충돌 처치 · 방어막 폭발 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 우클릭 방어막이 공격을 막거나 다시 눌리면 폭발해 주변 적을 날리고, 날아간 적이 벽·천장·다른 적에 부딪히면 즉사한다.

**Architecture:** 이동 컴포넌트(`GroundMovement2D`·`FlyingMovement2D`)에 `ILaunchable`(날아감 상태)을 더하고 충돌 판정은 공용 `LaunchSweep` 하나가 맡는다. "부딪히면 죽는다"는 규칙은 날린 쪽(폭발)이 콜백으로 넘기므로, 다음에 만들 강타·던지기도 같은 상태를 다시 쓴다. 방어막은 `PlayerGlitch`처럼 일반 C# 객체(`PlayerShield`)이고, 피해는 `UnitHealth`의 새 선택 훅 `IUnitHitAbsorber`가 가로챈다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, Input System 1.20, NUnit(Test Framework 1.6)

**Spec:** https://glitch-play.genial-loach-0094.chatgpt.site/new-features (1장 넉백 충돌 처치, 5장 방어막 폭발) + 아래 '결정'

## 결정

사용자 결정(2026-11-29):
- 충돌 즉사는 **방어막 폭발로 날아간 적만**. 기존 3타 마무리·띄우기·내려찍기는 그대로다. 강타·던지기는 이번 범위 밖이다.
- 일방통행 발판의 **밑면은 천장**으로 친다. 옆면은 치지 않는다. 플레이어의 통과는 그대로다.
- **보스는 밀리지도 즉사하지도 않는다.** 방패병 **앞면은 폭발을 막는다**(지금 방패 규칙). 포탑은 원래 밀리지 않는다.
- 방어막은 **2초 뒤 폭발 없이 꺼진다.** 재사용 대기 2초.

계획에서 정한 기본값(바꾸고 싶으면 구현 전에 말한다):
- 폭발 피해 **10**(기획서의 '1'을 지금 체력 단위의 기본 공격 1타로 환산), 반경 **2.5**(120px ÷ 47.5).
- 날리는 속도 **18**유닛/초(폭발 중심 바깥쪽), 위로 최소 **4**, 최대 비행 **1.2초**.
- 방어막이 막으면 맞았을 때와 같은 무적 **1.5초**를 준다(피해·넉백 없음). 0.8초 훑기 레이저와 착지 폭발이 바로 다시 때리지 않게 하기 위해서다.
- 영역 전개(`정수 ApplyDamage` 즉사)는 방어막이 막지 못한다.
- 방어막 중 이동·점프·글리치·공격 모두 가능. 잠복·조작 잠금 중에는 켤 수 없고, 사망·조작 잠금·비활성화는 폭발 없이 끈다.
- 재사용 대기는 방어막이 꺼진 순간(폭발이든 시간 만료든)부터 센다.
- 입력은 키보드·마우스(우클릭)만. 게임패드는 연결하지 않는다.

## Global Constraints

- 기존 수치(PlayerTuning·GlitchTuning·PlayerCombatTuning, 적 FSM, 카메라)는 바꾸지 않는다. 새 수치는 `Data/ShieldTuning.asset`에 둔다.
- `Unit`·`FsmRuntime`에는 넣지 않는다. 공유 에셋에 실행 상태를 쓰지 않는다. Animation Event를 쓰지 않는다.
- 밀 수 없는 유닛은 `UnitDefinition.AllowForcedMovement == false`로만 판단한다(보스·포탑).
- UI 글자는 `MenuKit.Label`/`PixelText`를 쓴다(Galmuri). 새 글자가 생기면 폰트 에셋 상태를 확인한다.
- 씬 배치는 바꾸지 않는다. 커밋은 사용자가 요청할 때만 한다(아래 "Commit" 단계는 요청이 있으면 실행).
- 테스트는 Editor가 닫혀 있으면 배치 모드(창 없이 낮은 우선순위), 열려 있으면 `unity command test run --async_tests true`.

## Review Focus

- 돌진하는 방패병이 방어막에 부딪혀 폭발해도 방패병 앞면은 맞지도 날아가지도 않고, 플레이어도 무피해여야 한다 → Task 4.
- 박격포 착지 폭발(0.12초)·훑기 레이저(0.8초)를 막은 직후 같은 공격이 다시 피해를 주면 안 된다 → Task 3.
- 날아간 적이 벽에 닿기 전에 바닥에 내려앉으면 죽지 않고 원래 행동으로 돌아간다 → Task 1.
- 벽에 붙어 서 있는 적이 폭발에 맞으면 첫 물리 단계에서 즉사한다 → Task 1.
- 충돌 즉사도 구역 처치로 인정돼 문이 열리고 휴식 구역으로 갈 수 있어야 한다 → Task 4.

## File Structure

| 파일 | 내용 |
|---|---|
| `Runtime/Units/Features/LaunchContracts.cs` (새) | `ILaunchable`, `LaunchImpact`, `LaunchImpactKind` |
| `Runtime/Units/Features/LaunchSweep.cs` (새) | 한 물리 단계의 충돌 판정(정적) |
| `Runtime/Units/Features/GroundMovement2D.cs`, `FlyingMovement2D.cs` | `ILaunchable` 구현 |
| `Runtime/Units/Features/IUnitDamageGuard.cs` | `IUnitHitAbsorber` 추가 |
| `Runtime/Units/Features/UnitHealth.cs` | 흡수 훅 |
| `Runtime/Player/ShieldTuning.cs`, `PlayerShield.cs`, `ShieldBurst.cs` (새) | 설정·상태·폭발 |
| `Runtime/Player/PlayerUnit.cs`, `PlayerCommand.cs`, `PlayerInputReader.cs`, `IPlayerActionState.cs`, `PlayerVisual.cs` | 연결·입력·표시 |
| `Runtime/Flow/OutGame/KeyBindings.cs`, `Runtime/Flow/GameManager.OutGame.cs` | 키 설정·조작 안내 |
| `Data/PrototypeControls.inputactions`, `Data/ShieldTuning.asset`, `Prefabs/Player.prefab` | 입력·설정 연결 |
| `Tests/PlayMode/LaunchImpactTests.cs`, `PlayerShieldTests.cs` (새) | 테스트 |

---

### Task 1: 날아감 상태와 충돌 판정

**Files:**
- Create: `Assets/_Game/Runtime/Units/Features/LaunchContracts.cs`, `LaunchSweep.cs`
- Modify: `GroundMovement2D.cs`, `FlyingMovement2D.cs`
- Test: `Assets/_Game/Tests/PlayMode/LaunchImpactTests.cs`

**Interfaces — Produces:**

```csharp
public enum LaunchImpactKind { Wall, Ceiling, Unit }
public readonly struct LaunchImpact { public readonly LaunchImpactKind Kind; public readonly Vector2 Point; public readonly UnitHealth Other; }
public interface ILaunchable
{
    // False when the unit cannot be pushed (AllowForcedMovement off, dead or disabled).
    bool Launch(Vector2 velocity, float maxDuration, System.Action<LaunchImpact> onImpact);
    bool IsLaunched { get; }
}
public static class LaunchSweep
{
    public static bool Check(Collider2D body, Vector2 velocity, float deltaTime, int environmentMask, int unitMask,
        List<RaycastHit2D> hits, List<Collider2D> overlaps, out LaunchImpact impact, out bool landed);
}
```

판정 규칙: 이번 단계 이동 거리 + 0.05만큼 몸체를 cast한다. **벽** = 단단한 지형, `|normal.x| >= 0.7`이고 속도와 마주봄. **천장** = `normal.y <= -0.7`이고 `velocity.y > 0`(단단한 지형 또는 일방통행 발판). **착지** = `normal.y >= 0.65`이고 `velocity.y <= 0`(충돌 아님, 날아감 종료). 일방통행 발판의 윗면 착지는 착지, 옆면은 무시. **유닛** = 이동한 몸체 bounds와 겹치는 다른 살아 있는 `Monster`(자기 자신·플레이어 제외).

날아감 중: 수평 속도 유지, 수직은 중력(지상은 Rigidbody2D, 비행은 `reactionGravity`), `IsForcedMoving == true`. 충돌·착지·최대 시간에 끝나고, 충돌이면 속도를 0으로 한 뒤 `onImpact`를 한 번 부른다. `ApplyForcedMovement`·`ApplyKnockback`·`CancelForcedMovement`·비활성화는 날아감을 조용히 끝낸다.

- [ ] **Step 1: 실패하는 테스트 작성** — 테스트마다 바닥·벽 블록을 직접 만들고 FSM 없는 순찰병(정의 복제, `fsm` null)을 `Launch(new Vector2(18, 4), 1.2f, i => impacts.Add(i))`로 날린다.

```csharp
WallHitReportsOnceAndStops          // 3유닛 앞 벽 → impacts 1개, Kind Wall, 이후 Velocity.x 0
CeilingHitReportsCeiling            // velocity (0,14), 2유닛 위 단단한 블록 → Kind Ceiling
OneWayPlatformUndersideCountsAsCeiling // PlatformEffector2D 발판 아래에서 위로 → Kind Ceiling
OneWayPlatformSideIsIgnored         // 일방통행 발판 옆면으로 수평 발사 → impacts 0
FloorLandingEndsWithoutImpact       // 벽 없는 바닥 → IsLaunched false, impacts 0
TouchingAWallImpactsOnTheFirstStep  // 몸이 벽에 닿은 채 발사 → 첫 FixedUpdate 뒤 impacts 1
HittingAnotherMonsterReportsIt      // 2유닛 앞 다른 순찰병 → Kind Unit, Other == 그 순찰병, 다른 쪽은 움직이지 않음
UnpushableUnitRefusesLaunch         // AllowForcedMovement false → Launch false, 위치 불변
FlyingDroneLaunchHitsWall           // FlyingMovement2D로 같은 벽 검사
MaxDurationEndsLaunch               // 벽·바닥 없음 → 1.2초 뒤 IsLaunched false
```

- [ ] **Step 2: 실행해 실패 확인** — `-testPlatform PlayMode -testFilter ActionPlatformer.Tests.LaunchImpactTests`. Expected: 컴파일 오류(타입 없음) 또는 전부 실패.
- [ ] **Step 3: `LaunchContracts`·`LaunchSweep` 작성, 두 이동 컴포넌트에 `ILaunchable` 구현.** 지상 이동의 FixedUpdate는 날아감을 강제 이동보다 먼저 처리한다. 유닛 마스크는 Ignore Raycast(4).
- [ ] **Step 4: 통과 확인** — Expected: LaunchImpactTests 10/10, 기존 `EnemyPatternTests`·`UnitCombatFsmTests` 변화 없음.
- [ ] **Step 5: Commit** — `feat: 날아간 적의 벽·천장·적 충돌 판정`

### Task 2: 피해 흡수 훅

**Files:**
- Modify: `IUnitDamageGuard.cs`, `UnitHealth.cs`
- Test: `Assets/_Game/Tests/PlayMode/PlayerShieldTests.cs`

**Interfaces — Produces:**

```csharp
// Takes a positioned or directed hit instead of the health. Context-free ApplyDamage(int) is never offered.
public interface IUnitHitAbsorber { bool TryAbsorb(Vector2 direction); }   // direction: from the source toward this unit
```

`UnitHealth.Awake`에서 `GetComponent<IUnitHitAbsorber>()`. 위치 피해와 방향 피해는 `CanReceiveDamage`·`Invulnerable` 확인 뒤 흡수를 묻고, 흡수되면 0을 돌려주며 `DamageVersion`·`LastDamage`를 바꾸지 않는다.

- [ ] **Step 1: 실패 테스트** — 흡수를 항상 true로 하는 가짜 컴포넌트를 붙인 유닛:

```csharp
PositionedAndDirectedHitsAreAbsorbed  // ApplyDamage(10, src) == 0, ApplyDirectedDamage(10, dir) == 0, CurrentHealth == MaxHealth, DamageVersion == 0
ContextFreeDamageIsNotAbsorbed        // ApplyDamage(10) == 10
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과 확인** (`UnitCombatFsmTests`·`EnemySharedRuleTests` 변화 없음)
- [ ] **Step 5: Commit** — `feat: 피해 흡수 훅`

### Task 3: 플레이어 방어막

**Files:**
- Create: `Player/ShieldTuning.cs`, `Player/PlayerShield.cs`, `Data/ShieldTuning.asset`
- Modify: `PlayerCommand.cs`(`bool ShieldPressed`), `PlayerInputReader.cs`, `PrototypeControls.inputactions`(Player 맵 `Shield` Button, `<Mouse>/rightButton`, Keyboard&Mouse), `PlayerUnit.cs`(`shieldTuning` 선택 필드, `IUnitHitAbsorber` 구현), `Player.prefab`
- Test: `PlayerShieldTests.cs`

**Interfaces — Consumes:** `IUnitHitAbsorber`. **Produces:**

```csharp
public enum ShieldPhase { Off, Active, Cooldown }
public sealed class ShieldTuning : ScriptableObject // duration 2, cooldown 2, burstRadius 2.5, burstDamage 10,
                                                    // launchSpeed 18, launchLift 4, launchMaxDuration 1.2, targetMask 4, obstacleMask 1
public sealed class PlayerShield
{
    public PlayerShield(ShieldTuning tuning);
    public ShieldPhase Phase { get; }
    public bool TryPress(double now, bool canUse);  // Off+canUse → Active; Active → burst requested
    public bool Absorb(double now);                  // only while Active: burst requested, returns true
    public void Tick(double now);                    // expiry → Cooldown without burst; cooldown → Off
    public bool ConsumeBurst();                      // true once per requested burst
    public void Cancel(double now);                  // Active → Cooldown, pending burst dropped
}
```

`PlayerUnit`: Update에서 `ShieldPressed`를 모으고 FixedUpdate에서 처리한다. `canUse` = 살아 있음 && 조작 잠금 아님 && 지하 아님. 흡수하면 `invulnerableRemaining = combatTuning.DamageInvulnerability`, `health.SetInvulnerable(true)`. 폭발 실행은 흡수 순간이 아니라 다음 FixedUpdate(`ConsumeBurst`)에서 한다(적 공격 루프 중 재진입 방지). 사망·조작 잠금·비활성화 → `Cancel`. `shieldTuning`이 없으면 기능 전체가 없다.

- [ ] **Step 1: 실패 테스트** — 플레이어 프리팹 + 가짜 입력:

```csharp
PressOpensForTwoSecondsThenCoolsDownTwo  // Active → 2초 뒤 Cooldown(폭발 0회) → 2초 뒤 Off
SecondPressBursts                        // Active 중 다시 누름 → ConsumeBurst 1회, Cooldown
CannotOpenWhileLockedOrBurrowed          // 조작 잠금·지하에서 누름 → Off 유지
DirectedHitIsBlockedAndGrantsProtection  // ApplyDirectedDamage → 0, 체력 불변, Invulnerable true, 폭발 1회
MortarBlastAndSweepDoNotHitAfterTheBlock // EnemyProjectiles 착지 폭발 + 0.8초 훑기 직후 체력 불변
DomainDamageIsNotBlocked                 // ApplyDamage(int) → 감소
DeathAndControlLockCancelWithoutBurst
RightClickReachesTheCommand              // 가상 마우스 rightButton → PlayerCommand.ShieldPressed
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현·에셋·프리팹 연결 → Step 4: 통과 확인** (`PlayerDamageResponseTests` 변화 없음)
- [ ] **Step 5: Commit** — `feat: 우클릭 방어막`

### Task 4: 방어막 폭발과 충돌 즉사

**Files:**
- Create: `Player/ShieldBurst.cs`
- Modify: `PlayerUnit.cs`
- Test: `PlayerShieldTests.cs`, `RestCycleTests.cs`

**Interfaces — Consumes:** `ILaunchable`, `PlayerShield.ConsumeBurst`, `ShieldTuning`. **Produces:**

```csharp
public static class ShieldBurst
{
    // Damages and launches monsters within the radius that have a solid sight line; returns how many were hit.
    public static int Execute(Unit owner, Vector2 center, float facing, ShieldTuning tuning,
        List<Collider2D> overlaps, List<RaycastHit2D> rays);
}
```

대상: 반경 안 살아 있는 `Monster`, `UnitPhysics2D.HasSolidSight`. `ApplyDamage(burstDamage, center, false, true)`(방패 판정 유지, 끊는 타격). 막혔거나 0이면 날리지 않는다. 살아 있고 `ILaunchable`이면 `dir = (몸 중심 - center).normalized`(0이면 `facing`), `velocity = (dir.x * launchSpeed, max(dir.y * launchSpeed, launchLift))`, 충돌 콜백은 `target.ApplyDamage(target.CurrentHealth)`. 명중·처치 연출은 기존 접촉 효과·히트스톱·`HitHeavy`를 다시 쓴다.

- [ ] **Step 1: 실패 테스트**

```csharp
BurstDamagesAndPushesOutward            // 오른쪽 1.5유닛 순찰병: 50 → 40, Velocity.x > 0, 왼쪽 적은 < 0
BurstSkipsOutOfRadiusAndBehindWalls     // 3.5유닛·벽 뒤 적은 피해 0
LaunchedIntoWallDiesOutright            // 체력 50 순찰병이 벽 → IsAlive false
LaunchedIntoAnotherOnlyTheFlyerDies     // 뒤 순찰병 체력 50 유지
ShieldSoldierFrontBlocksTheBurst        // 앞면: 체력 75, 날아가지 않음 / 뒤에서: 65, 날아감
RushingShieldSoldierBurstLeavesBothUnhurt // 돌진이 방어막에 닿음 → 플레이어 무피해, 방패병 무피해
BossAndTurretAreNotLaunched             // TestBoss: 290, 위치 불변 / 포탑: 80, 위치 불변
```

주의: 폭발은 흡수 다음 물리 단계라, 돌진 중인 방패병(18.9/초)은 그사이 약 0.38유닛 더 들어와 '바로 위/아래 통과' 폭(0.5) 안에 들 수 있다. `RushingShieldSoldier…` 테스트가 실패하면 흡수한 순간의 공격자 위치를 보관해 방패 판정에 쓴다.

`RestCycleTests`: `BurstWallKillCountsTowardTheRoomClear` — CoreLoopStage 첫 방의 마지막 적을 충돌 즉사시키면 `RemainingEnemies == 0`이고 출구가 열린다.

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과 확인**
- [ ] **Step 5: Commit** — `feat: 방어막 폭발과 넉백 충돌 처치`

### Task 5: 표시·키 설정·조작 안내

**Files:**
- Modify: `IPlayerActionState.cs`, `PlayerVisual.cs`, `Flow/OutGame/KeyBindings.cs`, `Flow/GameManager.OutGame.cs`
- Test: `OutGameRulesTests.cs`, `PlayerVisualTests.cs`

**Interfaces — Produces:** `IPlayerActionState`에 `ShieldPresentation Shield { get; }`(`bool Active; float Remaining01; int BurstVersion; Vector2 BurstCenter; float BurstRadius`).

방어막은 플레이어를 감싸는 청록 원(남은 시간이 줄면 옅어짐, 마지막 0.4초 깜빡임), 폭발은 0.2초 동안 반경 2.5까지 퍼지는 원. 렌더러는 `PlayerVisual` 소유, 정렬은 플레이어 +2(50대). 키 설정 `Define("방어막", "Shield", null, "<Mouse>/rightButton")`를 글리치 다음에, 조작 안내 행 `("방어막", …)`도 같은 위치에 넣는다.

- [ ] **Step 1: 실패 테스트**

```csharp
// OutGameRulesTests: 라벨 순서 { "왼쪽 이동","오른쪽 이동","점프","공격","글리치","방어막" }
ShieldRingShowsOnlyWhileActive     // PlayerVisualTests: Active일 때만 'Shield ring' 렌더러 켜짐
BurstRingAppearsOnceAndDisappears  // BurstVersion 증가 → 0.2초 뒤 꺼짐
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과 확인** + 설정 화면 6줄이 창에 들어가는지 Play Mode 캡처.
- [ ] **Step 5: Commit** — `feat: 방어막 표시와 키 설정`

### Task 6: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode 실행. Expected: 새 실패 없음(기존 배치 실패 6개: BossPattern 2, Cutscene 2, OutGameFlow 2).
- [ ] TuningLab에서 직접: 우클릭 → 돼지에게 맞기 → 폭발 → 벽 충돌 즉사 → 1초 뒤 재생성.
- [ ] `Docs/PrototypeGuide.md`(조작·규칙·수치), `Docs/PrototypeValidation.md`(실행 결과), `AGENTS.md`(구조 표에 새 파일, '아직 없는 기능' 갱신, 로컬 전용) 갱신.
- [ ] Commit — `docs: 방어막 폭발·충돌 처치`

## 범위 밖

강타·추격, 잡기·던지기, 잡고 순간이동(기획서 2~4장). CoreLoopStage에 벽·천장 추가, 게임패드 입력, 전용 픽셀 이펙트·효과음.
