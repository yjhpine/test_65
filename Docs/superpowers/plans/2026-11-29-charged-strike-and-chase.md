# 강타 · 추격 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 좌클릭을 계속 누르면 차지해, 뗄 때 주변 적을 커서 방향으로 날리고(벽·천장·적 충돌 즉사), 1초 안에 Shift로 거리 제한 없이 쫓아 붙는다.

**Architecture:** 폭발에서 만든 발사·충돌 처치를 `PlayerLaunchStrike`로 뽑아 폭발과 강타가 함께 쓴다. 차지는 일반 C# `PlayerCharge`, 강타의 공격 단계와 판정은 `PlayerCombat`(`PlayerAttack.Strong`), 추격은 `PlayerGlitch`의 기간 한정 거리 면제 목록이다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, Input System 1.20, NUnit(Test Framework 1.6)

**Spec:** https://glitch-play.genial-loach-0094.chatgpt.site/new-features 2장 강타와 추격(1장 충돌 처치) + 아래 '결정'

**Depends on:** `2026-11-29-knockback-impact-and-shield-burst.md` 구현(`ILaunchable`, `ShieldBurst`). 시작 전에 그 변경을 커밋해 두는 것을 권장한다.

## 결정

사용자 결정(2026-11-29):
- **평타 후 계속 누름:** 누르면 지금처럼 평타가 바로 나가고, 계속 누르고 있으면 차지한다.
- 강타는 **공격 거리 2.4 안의 적 모두**를 커서 방향으로 날린다.
- 추격 Shift는 **일반 글리치처럼 커서로 조준**하되, 강타에 맞은 적은 **1초 동안 거리 제한 없음**.
- 차지 중 이동 속도는 **평소와 같음**(처음 '절반' 답을 구현 시작 때 바꿈).

계획에서 정한 기본값:
- 차지 완료 0.3초(누른 순간부터), 화살표는 0.12초부터 표시. 0.3초 전에 떼면 아무 일 없음. 자동 발사 없음, 무한 유지 가능.
- 강타 피해 **20**, 끊는 타격, 준비 0.1 / 판정 0.06 / 후딜 0.2초. 콤보는 1타로 초기화.
- 날리는 속도 **22**(커서 방향). 아래쪽이 아니면(`dir.y > -0.3`) 위로 최소 8. 최대 1.2초. 충돌 즉사·방패병 앞면·보스 규칙은 방어막 폭발과 같다. 벽 시야 필요.
- 평타 중에 떼면 평타 동작이 끝나는 즉시(Ready) 강타가 나간다.
- 추격 거리 면제는 강타가 판정된 순간부터 게임 시간 1초. 화면 밖·닫힌 문·공간 없음·쿨타임 규칙은 그대로. 도착 후 공중 정지 없음(일반 글리치와 같음).
- 차지는 피격·사망·조작 잠금·잠복·비활성화·일시정지 해제 시 버튼이 떼어져 있으면 취소. 글리치는 차지를 유지한다.
- 설정은 새 `Data/StrongStrikeTuning.asset`(Player 프리팹에 비우면 기능 없음). J 키도 길게 누르면 같다. 게임패드 제외.

## Global Constraints

- 기존 수치(PlayerTuning·GlitchTuning·PlayerCombatTuning·ShieldTuning, 적 FSM, 카메라)는 바꾸지 않는다.
- 전투 판정은 `PlayerCombat`, 외형은 `PlayerVisual`(IPlayerActionState만 읽음). Animation Event 금지. 공유 에셋에 실행 상태를 쓰지 않는다.
- 새 그림은 만들지 않는다: 강타 자세는 기존 3타 옆 공격(위로 조준하면 띄우기), 효과음은 HitHeavy.
- 커밋은 사용자가 요청할 때만. 테스트는 창 없는 배치(`-batchmode -runTests`); 사용자가 게임 중이면 낮은 우선순위.
- UI 글자는 `MenuKit.Label`. 새 글자가 Galmuri에 없으면 폰트 에셋 상태를 확인한다.

## Review Focus

- 빠르게 연타하는 동안에는 차지·강타가 끼어들지 않는다 → Task 2.
- 차지 중 맞거나 컷신·일시정지·잠복이 시작되면, 나중에 손을 떼도 강타가 나가지 않는다 → Task 2.
- 강타로 날린 마지막 적이 벽에서 죽어도 구역 클리어가 된다 → Task 3.
- 거리 밖으로 날아간 적에게 1초 안에는 글리치가 되고, 1초가 지나면 '거리 밖'으로 돌아온다 → Task 4.
- 기존 평타·띄우기·내려찍기·출현은 그대로(누름이 짧으면 동작 차이 없음) → Task 2, Task 6 전체 실행.

---

### Task 1: 발사 타격 공용화

**Files:** Create `Runtime/Player/PlayerLaunchStrike.cs`; Modify `ShieldBurst.cs`; Test 기존 `PlayerShieldTests.cs`

**Interfaces — Produces:**

```csharp
// Damages monsters in the radius with solid sight, launches the survivors, kills a launched one that strikes.
public static class PlayerLaunchStrike
{
    public static int Execute(Unit owner, Vector2 center, float radius, int damage, int targetMask, int obstacleMask,
        System.Func<Vector2, Vector2> velocityFor,   // outward direction (normalized, facing when zero) -> launch velocity
        float maxDuration, uint presentationVersion, float facing,
        List<Collider2D> overlaps, List<RaycastHit2D> rays,
        System.Action<PlayerHitPresentation> present, List<UnitHealth> struckAlive = null);
}
```

`ShieldBurst.Execute`의 서명은 그대로 두고 내부에서 `PlayerLaunchStrike`를 부른다(바깥쪽 방향 × 18, 위 최소 8). 방패병 돌진 보정(`GuardSource`)과 충돌 처치(`Crush`)는 옮긴다.

- [ ] **Step 1:** 동작 유지 리팩토링이므로 먼저 `PlayerShieldTests` 통과를 확인한다(기준선).
- [ ] **Step 2:** `PlayerLaunchStrike` 추출, `ShieldBurst`가 위임.
- [ ] **Step 3:** `PlayerShieldTests`·`LaunchImpactTests`·`RestCycleTests.BurstWall…` 통과(변화 없음).

### Task 2: 누름 유지 입력과 차지

**Files:** Create `Player/StrongStrikeTuning.cs`, `Player/PlayerCharge.cs`, `Data/StrongStrikeTuning.asset`; Modify `PlayerCommand.cs`(`bool AttackHeld`), `PlayerInputReader.cs`, `PlayerUnit.cs`(`strongTuning` 선택 필드), `Player.prefab`; Test `PlayMode/PlayerStrongStrikeTests.cs`

**Interfaces — Produces:**

```csharp
public sealed class StrongStrikeTuning : ScriptableObject // chargeTime .3, indicatorDelay .12,
    // radius 2.4, damage 20, launchSpeed 22, launchLift 8, launchMaxDuration 1.2, chaseWindow 1,
    // windup .1, activeDuration .06, recovery .2, targetMask 4, obstacleMask 1
public sealed class PlayerCharge
{
    public PlayerCharge(StrongStrikeTuning tuning);
    public void Press(double now);           // an attack press starts counting
    public void Hold(bool held, double now); // releasing before ready cancels; releasing after ready requests the strike
    public bool IsCharging(double now);      // held past indicatorDelay
    public bool IsReady(double now);         // held past chargeTime
    public float Progress(double now);       // 0..1 toward chargeTime
    public bool ConsumeRelease();            // true once per charged release
    public void Cancel();
}
```

`PlayerUnit`: Update에서 `AttackPressed`면 `Press`, 매 프레임 `Hold(command.AttackHeld)`. 피격(`UpdateReactions`의 새 피해)·사망·`ClearActions`·잠복 진입에서 `Cancel`. 차지는 이동에 영향을 주지 않는다. 지하·조작 잠금 중 `Press` 무시.

- [ ] **Step 1: 실패 테스트**

```csharp
QuickClicksNeverCharge                 // 0.1초 간격 5번 누름·뗌 → ConsumeRelease 0, IsCharging 항상 false
HoldingPastTheDelayChargesThenReady    // 0.15초 IsCharging, 0.35초 IsReady, Progress 1
ReleasingBeforeReadyDoesNothing
ReleasingAfterReadyRequestsOneStrike
ChargingKeepsWalkingSpeed              // 차지 중 Move=1 → |vx| ≈ RunSpeed
DamageControlLockAndBurrowCancelTheCharge // 각 경우 뒤 떼도 ConsumeRelease false
PauseThenReleaseDoesNotLeaveAStaleCharge  // TryPause 중 떼고 Resume → 다음 프레임 취소
HeldAttackReachesTheCommand            // 가상 마우스 왼쪽 유지 → AttackHeld true
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현·에셋·프리팹 연결 → Step 4: 통과**, `PlayerCourseTests`·`PlayerGlitchCombatTests` 변화 없음.

### Task 3: 강타 실행

**Files:** Modify `IPlayerActionState.cs`(`PlayerAttack`에 `Strong` 추가, 끝에), `PlayerCombat.cs`, `PlayerUnit.cs`; Test `PlayerStrongStrikeTests.cs`, `RestCycleTests.cs`

**Interfaces — Consumes:** `PlayerLaunchStrike`, `PlayerCharge.ConsumeRelease`. **Produces:**

```csharp
// Starts the charged strike when the combat is Ready; the hit happens as it enters Active. False when it cannot start.
public bool PlayerCombat.TryStrongAttack(Vector2 direction, StrongStrikeTuning tuning, double now);
public bool PlayerCombat.ConsumeStrong(out Vector2 direction);   // once, on the step the strike lands
```

`PlayerUnit`: 떼면 방향 = 커서 월드 위치 − 몸 중심(정규화, 조준이 없으면 바라보는 방향). Ready가 아니면 하나만 예약해 Ready에 실행(피격·조작 잠금이면 버림). `ConsumeStrong` 단계에서 `PlayerLaunchStrike.Execute(radius 2.4, damage 20, velocity = dir*22, dir.y > -.3이면 vy = max(vy, 8))`. `Facing` = sign(dir.x)(0이면 유지). 콤보 초기화. 명중 시 Heavy 히트스톱.

- [ ] **Step 1: 실패 테스트**

```csharp
ChargedReleaseLaunchesEveryEnemyInReachTowardTheCursor // 좌우 1.5의 순찰병 둘, 커서 오른쪽 위 → 둘 다 30, vx>0, vy>0
EnemiesOutsideReachAreUntouched                         // 3.5 거리 → 50
AimingDownLaunchesWithoutLift                           // 커서 아래 → vy<0
LaunchedByStrikeIntoWallDies
ShieldSoldierFrontAndBossFollowTheBurstRules           // 앞면 무피해, 보스 -20 위치 불변
ReleaseDuringASwingFiresWhenReady                       // 평타 중 떼면 Recovery 끝난 뒤 1회
StrongStrikeResetsTheCombo                              // 이후 평타 Strike == 1
```
`RestCycleTests.StrongStrikeWallKillCountsTowardTheRoomClear` — 방어막 폭발 버전과 같은 구성.

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**

### Task 4: 추격 글리치

**Files:** Modify `PlayerGlitch.cs`, `GlitchUtility.cs`, `PlayerUnit.cs`; Test `PlayerStrongStrikeTests.cs`

**Interfaces — Produces:**

```csharp
// These targets ignore the glitch distance limit until the given game time.
public void PlayerGlitch.ExemptRange(IReadOnlyList<UnitHealth> targets, double until);
```

`GlitchUtility.TargetBlock`·`Select`에 면제 판정(`Predicate<UnitHealth>` 인자, null 허용)을 더해 미리보기와 실행이 같은 결과를 낸다. `PlayerUnit`은 강타가 살린 대상 목록(`struckAlive`)과 `now + chaseWindow`를 넘긴다. `Reset`(조작 잠금·사망)에서 비운다.

- [ ] **Step 1: 실패 테스트**

```csharp
ChasedTargetIgnoresRangeForOneSecond   // 최대 거리(테스트에서 4로 고정)보다 먼 적: 강타 직후 미리보기 CanExecute, 1.1초 뒤 OutOfRange
ShiftAfterStrikeArrivesNextToTheFlyingEnemy // 날아가는 적 옆에 도착, 적은 계속 날아감
OtherEnemiesKeepTheNormalRange
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**, `PlayerGlitchCombatTests` 변화 없음.

### Task 5: 표시와 조작 안내

**Files:** Modify `IPlayerActionState.cs`, `PlayerVisual.cs`, `GameManager.OutGame.cs`(조작 안내 행 `"공격 · 차지 강타"`, 게임 글꼴에 이미 있는 글자만 씀); Test `PlayerVisualTests.cs`

**Interfaces — Produces:** `ChargePresentation IPlayerActionState.ChargePresentation => default;` (`bool Active; bool Ready; float Progress; Vector2 Direction`).

화살표는 플레이어 중심에서 커서 방향 1.6유닛, 차지 중 청록(진행에 따라 길어짐), 완료 금색 `#F2C14E`. 정렬은 플레이어 +2. 강타 자세 = 3타 옆 공격(`dir.y > .7`이면 띄우기), 효과 = 접촉 효과 + HitHeavy.

- [ ] **Step 1: 실패 테스트** — `ChargeArrowTurnsGoldWhenReady`(Active/Ready에 따른 색·활성), `StrongAttackUsesTheFinisherPose`.
- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**

### Task 6: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode. Expected: 새 실패 없음(기존 배치 실패 6개: BossPattern 2, Cutscene 2, OutGameFlow 2).
- [ ] TuningLab 직접 확인: 길게 눌러 돼지를 벽으로 날리기, Shift 추격, 연타 중 차지 안 걸림.
- [ ] `Docs/PrototypeGuide.md`·`PrototypeValidation.md`·`AGENTS.md` 갱신.

## 범위 밖

잡기·던지기, 잡고 순간이동(기획서 3·4장), 전용 애니메이션·화살표 아트, 게임패드.
