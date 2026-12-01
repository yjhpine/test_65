# 잡기 · 던지기 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** F로 가까운 적을 붙잡아 들고 다니다가 좌클릭으로 커서 방향에 던지고(벽·천장·적 충돌 즉사), F를 다시 누르면 내려놓는다.

**Architecture:** 잡힌 상태는 이동 컴포넌트의 `IHoldable`(Kinematic 고정)과 적 FSM의 Stop/Start로 만들고, 잡기 규칙은 일반 C# `PlayerGrab`이 소유한다. 던지기는 기존 `ILaunchable.Launch`와 `PlayerLaunchStrike`의 충돌 처치를 다시 쓴다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, Input System 1.20, NUnit(Test Framework 1.6)

**Spec:** https://glitch-play.genial-loach-0094.chatgpt.site/new-features 3장 잡기와 던지기(1장 충돌 처치) + 아래 '결정'

**Depends on:** 커밋 `6094733e`(방어막·`ILaunchable`), `e700b6fe`(강타·`PlayerLaunchStrike`)

## 결정

사용자 결정(2026-11-29):
- 밀 수 있는 적은 모두 잡는다. **방패병은 뒤에서만.** 보스·포탑은 제외.
- 잡은 동안 **이동·점프만** 된다. 좌클릭(J)은 던지기, F는 내려놓기.
- **3초 뒤 자동으로 놓는다.**
- 들고 있다가 **맞으면 놓친다**(피해는 그대로 받음).

계획에서 정한 기본값:
- 잡기 거리 1.6(플레이어 몸 중심 → 적 몸 가장 가까운 점), 벽 시야 필요, 여럿이면 가장 가까운 하나.
- 든 위치: 플레이어 몸 중심 + (바라보는 쪽 0.7, 위 0.9). 든 적은 지형과 부딪히지 않는다.
- 던지기: 피해 **10**(기획서 '1'을 기본 1타로 환산) 후 커서 방향 22, 아래 조준이 아니면 위로 최소 8, 최대 1.2초. 그 피해로 죽으면 날지 않는다. 든 위치가 지형에 막혀 있으면 플레이어 위치에서 던진다.
- 내려놓기: 바라보는 쪽 1.0 앞(공간이 없으면 플레이어 위치), 적은 대기 상태부터 다시 행동.
- 조작 잠금(컷신·구역 이동)·사망·잠복·비활성화, 든 적의 사망·비활성화는 바로 놓는다. 일시정지는 유지.
- 잡기 실패(대상 없음)는 아무 일 없음. 재사용 대기 없음.
- 입력 F, 키 설정·조작 안내에 추가. 게임패드 제외. 새 그림 없음(들고 있는 동안 던질 방향 화살표만, 강타 화살표 재사용).

## Global Constraints

- 기존 수치(Player/Glitch/Combat/Shield/StrongStrike Tuning, 적 FSM, 카메라)는 바꾸지 않는다. 새 수치는 `Data/GrabTuning.asset`.
- `Unit`·`FsmRuntime`은 바꾸지 않는다(`Fsm.Stop/Start`만 호출). 공유 에셋에 실행 상태를 쓰지 않는다. Animation Event 금지.
- 밀 수 없는 유닛은 `AllowForcedMovement == false`로만 판단한다.
- UI 글자는 `MenuKit.Label`, 게임 글꼴(Galmuri)에 이미 있는 글자만 쓴다(없으면 폰트에 미리 넣고 에셋 상태 확인).
- 커밋은 사용자가 요청할 때만. 테스트는 창 없는 배치, 사용자가 게임 중이면 낮은 우선순위.

## Review Focus

- 잡은 채 컷신·사망·잠복·휴식 구역 이동이 일어나면 적이 멈춘 채 남지 않고 원래대로 돌아온다 → Task 3.
- 벽을 등지거나 벽 앞에서 던지고 내려놓아도 적이 지형에 끼지 않는다 → Task 3.
- 던져서 처치한 마지막 적도 구역 클리어가 된다 → Task 3.
- 들고 있는 적이 다른 원인(영역·충돌)으로 죽으면 손이 비고 조작이 돌아온다 → Task 3.
- 방패병은 앞에서는 잡히지 않고, 그 시도로 방패 차단 반응(콤보 초기화 등)이 생기지 않는다 → Task 1.

---

### Task 1: 붙잡히는 상태와 방패 앞면 판정

**Files:** Create `Runtime/Units/Features/HoldContracts.cs`; Modify `GroundMovement2D.cs`, `FlyingMovement2D.cs`, `EnemyCombat2D.cs`; Test `PlayMode/GrabTests.cs`

**Interfaces — Produces:**

```csharp
public interface IHoldable
{
    // False when the unit cannot be pushed (AllowForcedMovement off, dead or disabled).
    bool BeginHeld();                       // cancels forced movement/launch, makes the body kinematic
    void SetHeldPosition(Vector2 position); // only while held
    void EndHeld();                         // restores the body type
    bool IsHeld { get; }
}
// EnemyCombat2D: same front-side rule as BlocksDamage without its side effects.
public bool WouldBlock(Vector2 sourcePosition);
```

잡힌 동안 `IsForcedMoving == true`(적 FSM·조회가 일관되게 멈춤), `FixedUpdate`는 속도 0. 비활성화되면 `EndHeld`와 같은 복원을 한다.

- [ ] **Step 1: 실패 테스트**

```csharp
HeldUnitStaysWhereItIsPutAndFallsAfterRelease  // 순찰병: BeginHeld → SetHeldPosition 공중 → 0.3초 유지, EndHeld → 낙하
HeldDroneDoesNotCruise
UnpushableUnitCannotBeHeld                      // AllowForcedMovement false → false
LaunchWorksRightAfterRelease
WouldBlockMatchesTheShieldWithoutCountingABlock  // 앞 true, 뒤 false, GuardBlockVersion·BlockVersion 불변
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**, `EnemyPatternTests`·`LaunchImpactTests` 변화 없음.

### Task 2: 잡기 입력과 잡은 동안의 제한

**Files:** Create `Player/GrabTuning.cs`, `Player/PlayerGrab.cs`, `Data/GrabTuning.asset`; Modify `PlayerCommand.cs`(`bool GrabPressed`), `PlayerInputReader.cs`, `PrototypeControls.inputactions`(Player 맵 `Grab`, `<Keyboard>/f`), `PlayerUnit.cs`(`grabTuning` 선택 필드), `Player.prefab`; Test `GrabTests.cs`

**Interfaces — Consumes:** `IHoldable`, `WouldBlock`. **Produces:**

```csharp
public sealed class GrabTuning : ScriptableObject // reach 1.6, holdDuration 3, holdOffset (0.7, 0.9), putDownDistance 1,
    // throwDamage 10, throwSpeed 22, throwLift 8, launchMaxDuration 1.2, targetMask 4, obstacleMask 1
public sealed class PlayerGrab
{
    public PlayerGrab(Unit owner, Collider2D body, GrabTuning tuning);
    public UnitHealth Held { get; }
    public bool TryGrab(Vector2 center, float facing, double now); // nearest grabbable; stops its FSM
    public void Carry(Vector2 center, float facing, double now);  // follow; auto-release when time or target is gone
    public void PutDown(Vector2 center, float facing);
    public bool Throw(Vector2 center, Vector2 direction, System.Action<PlayerHitPresentation> present); // Task 3
    public void Release();                                       // restore in place (lock, death, burrow, disable)
}
```

`PlayerUnit`: F 누름 → 들고 있지 않으면 `TryGrab`(지하·조작 잠금·공격 중이 아닐 때), 들고 있으면 `PutDown`. 들고 있으면 공격 누름은 던지기, 글리치·방어막·차지·조준 미리보기는 무시. 이동·점프는 그대로.

- [ ] **Step 1: 실패 테스트**

```csharp
FPicksUpTheNearestEnemyInReach                // 1.2와 1.5 두 마리 → 가까운 쪽, 머리 위 앞에 위치
NothingInReachOrBehindAWallGrabsNothing
BossAndTurretCannotBeGrabbed
ShieldSoldierOnlyFromBehind                   // 앞: 실패·GuardBlockVersion 불변, 뒤: 성공
WhileHoldingGlitchShieldAndChargeDoNothing     // 각 입력 후 SuccessVersion·Shield.Phase·Charge 불변
WhileHoldingWalkAndJumpStillWork
PressingFAgainPutsItDownAndItResumesActing
FKeyReachesTheCommand                          // 가상 키보드
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현·에셋·프리팹 → Step 4: 통과**, `PlayerGlitchCombatTests`·`PlayerShieldTests`·`PlayerStrongStrikeTests` 변화 없음.

### Task 3: 던지기와 놓기 규칙

**Files:** Modify `PlayerGrab.cs`, `PlayerLaunchStrike.cs`(충돌 처치 콜백 공개), `PlayerUnit.cs`; Test `GrabTests.cs`, `RestCycleTests.cs`

**Interfaces — Produces:**

```csharp
// PlayerLaunchStrike: the shared wall/ceiling/monster kill used by every launch.
public static System.Action<LaunchImpact> CrushOnImpact(UnitHealth victim, Vector2 direction, uint version,
    System.Action<PlayerHitPresentation> present);
```

던지기: 든 위치 공간 확인 → 막히면 플레이어 몸 중심 → `ApplyDamage(10)`(위치 판정 없음) → 살아 있으면 `Launch` + `CrushOnImpact`. 적 FSM은 던지는 순간 다시 시작(날아가는 동안은 강제 이동이라 행동 보류). 맞음(약한 피격 포함)·사망·`ClearActions`·잠복·3초 경과·든 적 사망/비활성 → `Release`.

- [ ] **Step 1: 실패 테스트**

```csharp
ClickThrowsTowardTheCursorWithTenDamage        // 체력 40, 커서 방향 속도
ThrownIntoAWallDiesOutright
ThrownIntoAnotherOnlyTheThrownOneDies
LowHealthDiesFromTheThrowDamageWithoutFlying
ThrowNextToAWallStartsFromThePlayer             // 벽 앞에서 던져도 벽 속에서 시작하지 않음
PutDownAgainstAWallDoesNotEmbed
BeingHitDropsIt / LockDeathBurrowAndTimeoutDropIt / HeldEnemyDyingEmptiesTheHands
// RestCycleTests:
ThrownWallKillCountsTowardTheRoomClear
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**

### Task 4: 표시, 키 설정, 조작 안내

**Files:** Modify `IPlayerActionState.cs`, `PlayerVisual.cs`, `KeyBindings.cs`, `GameManager.OutGame.cs`; Test `OutGameRulesTests.cs`, `PlayerVisualTests.cs`

`IPlayerActionState`에 `HoldPresentation HoldPresentation => default;`(`bool Holding; Vector2 Direction`). 들고 있는 동안 커서 방향 금색 화살표(강타 화살표 재사용). 키 설정 `Define("잡기", "Grab", null, "<Keyboard>/f")`를 방어막 다음에, 조작 안내 행 "잡기 · 던지기 (공격)"(글꼴 글자 확인, 없으면 "잡기"만).

- [ ] **Step 1: 실패 테스트** — 키 라벨 순서에 "잡기" 추가와 기본 키 `<Keyboard>/f`, `ThrowArrowShowsWhileHolding`.
- [ ] **Step 2~4**

### Task 5: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode. Expected: 새 실패 없음(기존 배치 실패 6개: BossPattern 2, Cutscene 2, OutGameFlow 2).
- [ ] TuningLab 직접 확인: 잡기·던지기 벽 처치·내려놓기, 설정 키 화면(7줄).
- [ ] `Docs/PrototypeGuide.md`·`PrototypeValidation.md`·`AGENTS.md` 갱신.

## 범위 밖

잡은 채 순간이동(기획서 4장, 다음), 전용 애니메이션(들기·던지기 자세), 게임패드.
