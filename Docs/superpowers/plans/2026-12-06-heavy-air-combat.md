# 강타 공중전(순간이동·강타·공중 차징·히트스톱) — 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 강타로 적을 포물선으로 띄우고, Shift로 날아가는 적 옆·위에 붙어 같은 중력으로 함께 날며, 짧은 클릭으로 더 베거나 공중에서 길게 눌러(둘이 함께 멈춤) 다시 날려 보내는 교전을 만든다. 명중 정지는 공격별로 길어지고, 정지 중에도 입력은 실제 시간으로 받는다.

**Architecture:** 강타 방향·발사 속도 계산은 일반 C# `StrongAim`, 추격 기억은 일반 C# `PlayerPursuit`에 둔다. 적의 포물선은 `ILaunchable`에 중력 값을 받는 날리기와 멈춤·재개를 더해 두 이동 컴포넌트가 직접 적분한다(충돌 즉사 규칙은 그대로). 함께 날기는 `CharacterMotor2D`의 '실려 가기' 상태(적의 속도·중력을 이어받음)이고, 공중 차징 멈춤·강타 후 0.25초 유지는 `PlayerUnit`의 기존 공중 멈춤 자리에서 처리한다.

**Tech Stack:** Unity 6000.3.23f1, Rigidbody2D, NUnit(Test Framework 1.6), 열린 Editor에서 테스트(TuningLab 확인)

**Spec:** https://glitch-heavy-air-lab.genial-loach-0094.chatgpt.site/system (시스템), https://glitch-heavy-air-lab.genial-loach-0094.chatgpt.site/animation (애니메이션), 2026-12-06 읽음. 기획서에 없는 수치는 같은 사이트 훈련장 코드(`lab.js`·`core/engine.js`)에서 읽었다. 환산 1유닛 = 47.5px(지금까지 기획서 환산과 같음), 위쪽 +Y.

## 기획서 값과 환산

| 값 | 기획서(px) | 우리(유닛) | 지금 |
|---|---|---|---|
| 강타 조준 범위 | 바라보는 쪽 수평 ±60°, 등 뒤면 마지막 유효 각도 | 같음 | 360° 아무 방향 |
| 수평·위로 친 강타 | 최소 35°, 448px/s, 중력 564.48px/s² | 최소 35°, **9.432/s, 중력 11.884/s²** | 직선 22/s, 위 최소 8, 1.2초 |
| 60°로 친 궤적 | 정점 133px, 비행 1.37초 | 정점 2.807, 1.375초 | — |
| 아래로 친 강타 | 기존 밀어내기 | 지금 직선 날리기 그대로 | — |
| 추격 기억 | 1초(PURSUIT_TIME) | `chaseWindow` 1초 그대로 | 1초(거리 제한만 없앰) |
| 바닥에서 뜬 뒤 접근 | 띄운 높이 min(17px, 정점/2) | min(0.358, 정점/2) | 없음 |
| 옆 추격 뒤 커서 유지 강타 | 좌우 290px/s, 상승 ≤72px(화면 위 48px 여유) | 좌우 **6.105**, 상승 ≤1.516(화면 위 1.01 여유) | 없음 |
| 커서 유지 판정 | 화면 12px | 기준 높이 660px에서 12px(화면 높이 비례) | 없음 |
| 히트스톱 | 평타·띄우기 5F, 내려찍기 9F, 강타 12F | **0.0833 / 0.0833 / 0.15 / 0.2초** | 0.035 / 0.055 / 0.08 / 0.055 |
| 강타 후속 동작 | 0.25초 뒤 낙하 | `recovery` 0.2 → **0.25** | 0.2 |
| 공중 차징 표시 | 0.09초부터 | 공중만 **0.09**(땅은 0.12 그대로) | 0.12 |
| 차징 준비·최대 | 0.30 / 1.00초 | 같음 | 같음 |

## 결정

사용자 결정(2026-12-06):
- **D1 날린 적 충돌: 강타 포물선도 즉사 유지.** 벽·천장·다른 적에 부딪히면 지금처럼 바로 죽는다(11-29 규칙). 기획서의 '부딪히면 낙하'는 쓰지 않는다. 바닥에 닿으면 날기가 끝난다.
- **D2 히트스톱: 기획서 값.** `PlayerCombatTuning` 평타 0.0833·막타/띄우기/출현(Heavy) 0.0833·내려찍기 0.15·새 강타 0.2초. 처치 보너스 0.04초는 그대로.

계획에서 정한 것(바꾸려면 말씀만):
- 순간이동 거리는 지금 12 그대로(기획서 380px = 8, 11-29 사용자 튜닝 우선). 피해량(강타 20 등)도 그대로.
- 강타 준비 0.1초·판정 모양(검기 타원 부채꼴)은 그대로. 조준 각도는 날리는 방향만 정한다.
- 강타의 '바라보는 쪽'은 차징이 보이는 순간(표시 시작) 커서 좌우로 정하고(다른 공격 시작 규칙과 같음, ±0.1 여유) 놓을 때까지 바꾸지 않는다.
- 강타로 여러 적을 맞히면 추격 대상은 몸 중심이 그녀에게 가장 가까운 하나. 나머지는 그냥 날아간다.
- 추격 기억 중 Shift는 커서가 다른 적의 도착 구역 안일 때만 그 적, 그 밖(지형 포함)은 추격 대상이 이긴다.
- 함께 날기 중 방향 입력이 없으면 공중 제동을 하지 않고(속도 유지), 입력이 있으면 평소 공중 가속. 공중 평타 0.05초 멈춤과 공중 반동은 함께 날기 중에는 없다(기획서: 명중 순간 말고는 비행이 이어짐).
- 공중 강타는 차징 준비부터 강타가 끝날 때(준비·판정·후속 0.25)까지 높이를 유지하고, `airHoverAttacks` 3회 제한에 세지 않는다.

## Global Constraints

- PlayerTuning·GlitchTuning 수치, 카메라 크기 8, 적 FSM 수치는 바꾸지 않는다. 바꾸는 튜닝 값은 위 표의 히트스톱 4개·강타 `recovery`·새 필드뿐이다.
- 새 enum 값은 끝에 덧붙인다(`PlayerImpactStrength.Strong`).
- 일반 C# 객체(`StrongAim`, `PlayerPursuit`, `PlayerCharge`, 모터)는 MonoBehaviour가 아니다. 공유 Tuning 에셋에 실행 상태를 쓰지 않는다.
- 방어막 폭발·던지기·아래로 친 강타의 직선 날리기(중력 0 날리기)는 지금과 똑같이 움직인다.
- 렌더러 생성은 VfxManager만 한다. 애니메이션 이벤트 없음.
- 테스트는 열린 Editor에서 관련 클래스부터, 끝에 전체 EditMode·PlayMode. 이 기록은 AGENTS.md에 남기고(커밋 안 함), 커밋·푸시는 사용자가 요청할 때만.

## Review Focus

1. **강타로 여러 적을 맞힘** — 추격은 하나만, 나머지는 각자 포물선. → Task 5 `OnlyTheNearestStruckEnemyIsPursued`.
2. **추격 대상이 Shift 실행 전에 벽에 부딪혀 죽음** — 예약된 추격은 버리고 엉뚱한 자리로 가지 않는다. → Task 5 `APursuitWhoseTargetDiesIsDropped`.
3. **차징·함께 날기 중 일시정지** — 일시정지 시간은 차징에 안 세고, 풀면 적·그녀가 같은 궤적을 잇는다. → Task 2 `PauseDoesNotCountTowardTheCharge`, Task 6 `PausingMidCarryResumesTheSameArcs`.
4. **포물선 적이 일방통행 발판 위에 떨어짐** — 윗면에 착지해 날기가 끝난다(밑면은 천장 = 즉사). → Task 4 `AnArcLandsOnAOneWayPlatform`.
5. **커서가 지형 위에 있을 때 추격 Shift** — 지형 순간이동이 아니라 추격. → Task 5 `PursuitWinsOverTerrainUnderTheCursor`.

---

### Task 1: 공격별 히트스톱

**Files:** Modify `Runtime/Player/PlayerCombat.cs`(enum), `Runtime/Player/PlayerCombatTuning.cs`, `Data/PlayerCombatTuning.asset`, `Runtime/Player/PlayerImpactFeedback.cs`, `Runtime/Player/PlayerUnit.cs`(`PerformStrongStrike`). Test `Tests/PlayMode/PlayerImpactFeedbackTests.cs`, `PlayerStrongStrikeTests.cs`, EditMode `PlayerVisualAssetTests.cs`(튜닝 값 검사가 있는 곳).

**Interfaces:** Produces `PlayerImpactStrength.Strong`(끝), `PlayerCombatTuning.StrongHitStopDuration`(에셋·코드 기본값 0.2).

- [ ] 실패 테스트: `StrongHitStopsForTwelveFrames`(강타 명중 뒤 실제 시간 0.2±0.02 동안 `Time.timeScale` 0), `HitStopsFollowTheSpec`(에셋 0.0833/0.0833/0.15/0.2, 처치 보너스 0.04). 실행해 실패 확인.
- [ ] 에셋 `hitStopDuration` 0.0833333, `heavyHitStopDuration` 0.0833333, `slamHitStopDuration` 0.15, 새 `strongHitStopDuration` 0.2. `Play`가 Strong을 고르고, 강타 명중은 `PlayerImpactStrength.Strong`. 화면 반응(`RequestHitScreen`)은 Strong을 Lift와 같게.
- [ ] 관련 클래스 통과 확인(옛 0.035 등을 기다리던 테스트는 값이 아니라 `IsHitStopped` 끝을 기다리게 고침). 커밋.

### Task 2: 차징을 실제 시간으로 세기

**Files:** Modify `Runtime/Player/PlayerCharge.cs`, `Runtime/Player/PlayerUnit.cs`(`UpdateCharge`, `ChargePresentation`), `Runtime/Player/StrongStrikeTuning.cs`, `Data/StrongStrikeTuning.asset`. Test `PlayerStrongStrikeTests.cs`.

**Interfaces:** Produces `PlayerCharge.IsCharging(double now, bool airborne)`; `StrongStrikeTuning.AirIndicatorDelay`(0.09, 검증: 0 이상 `chargeTime` 이하). `PlayerUnit` 안 `chargeClock`(실제 시간, 일시정지 동안 멈춤).

- [ ] 실패 테스트: `HitStopDoesNotTurnAHoldIntoASlash`(누르고 0.1초 뒤 강타 명중 정지 0.2초, 실제 0.35초에 떼면 Strong), `PauseDoesNotCountTowardTheCharge`(누른 채 일시정지 0.5초 → 재개 → 총 0.2초에 떼면 Slash; 일시정지 중 떼면 지금처럼 취소), `TheChargeShowsSoonerInTheAir`(공중 0.09초에 표시, 땅 0.09초엔 아직 아님).
- [ ] `chargeClock`은 `Time.timeScale > 0 || Feedback.IsHitStopped`일 때만 `Time.unscaledDeltaTime`만큼 오른다. 차징 관련 시각(`Press/Hold/IsReady/Progress/Gather`)은 모두 이 시계를 쓴다. 표시 판정에만 공중 0.09.
- [ ] 통과 확인, 커밋.

### Task 3: 강타 조준 ±60°와 발사 속도 계산

**Files:** Create `Runtime/Player/StrongAim.cs`(일반 C# static). Modify `StrongStrikeTuning.cs`/에셋(`aimLimit` 60, `arcSpeed` 9.432, `arcGravity` 11.884, `arcMinAngle` 35, `arcMaxDuration` 4, `returnSpeed` 6.105, `returnRise` 1.516, `returnTopMargin` 1.01, `returnAimPixels` 12, `liftOffClearance` 0.358, `recovery` 0.25), `PlayerUnit.cs`(`chargeAim`·`strongAim`이 `StrongAim.Clamp`를 거침). Test EditMode `Tests/EditMode/StrongAimTests.cs`, PlayMode `PlayerStrongStrikeTests.cs`.

**Interfaces:** Produces
`static Vector2 StrongAim.Clamp(Vector2 aim, float facing, float limitDegrees, Vector2 lastValid)` — 앞쪽 ±limit 안이면 그 방향, 넘으면 경계, 등 뒤면 `lastValid`(없으면 정면).
`static bool StrongAim.TryArc(Vector2 direction, float facing, float speed, float minDegrees, out Vector2 velocity)` — 수평·위(각도 ≥ -0.6°)면 각도 = max(min, 조준 각) 속도, 아래면 false.
`static Vector2 StrongAim.Return(float facing, float speed, float rise, float gravity)` — (facing×speed, √(2·g·rise)).

- [ ] 실패 테스트(EditMode): 정면 (1,0) → `TryArc` (7.726, 5.410); 60° → (4.716, 8.168); 위 80° 조준 → Clamp 60°; 등 뒤 (-1,.2) → lastValid; facing -1 대칭; 아래 30° → TryArc false; `Return(1, 6.105, 1.516, 11.884)` → (6.105, 6.003).
- [ ] 구현. PlayMode 실패 테스트 `TheStrongStrikeAimsOnlyAhead`(오른쪽 보며 커서를 등 뒤로 → 방향 유지·뒤로 돌지 않음).
- [ ] `recovery` 0.25로 바꾸며 깨지는 강타 시간 테스트 수정. 통과 확인, 커밋.

### Task 4: 포물선 날리기

**Files:** Modify `Units/Features/LaunchContracts.cs`, `GroundMovement2D.cs`, `FlyingMovement2D.cs`, `Player/PlayerUnit.cs`(`PerformStrongStrike`의 속도), `Player/PlayerLaunchStrike.cs`(`velocityFor` 그대로), `Player/PlayerCombatRules.cs`(`GroundHitReaction`). Test `Tests/PlayMode/LaunchImpactTests.cs`, `PlayerStrongStrikeTests.cs`.

**Interfaces:** Produces on `ILaunchable`:
`bool Launch(Vector2 velocity, float maxDuration, Action<LaunchImpact> onImpact, float gravity)` (기존 3인자는 gravity 0 = 지금 직선 날리기),
`Vector2 LaunchVelocity { get; }`, `float LaunchGravity { get; }`(0 = 포물선 아님), `bool SuspendLaunch()`, `void ResumeLaunch()`.

- [ ] 실패 테스트: `ASixtyDegreeArcPeaksAtTwoPointEight`(돼지·드론 각각, 정점 2.807±0.03, 평지 착지 1.375±0.03초), `ALevelStrongStrikeLaunchesAtThirtyFiveDegrees`, `ADownwardStrongStrikeStaysStraight`(지금 22 직선), `AnArcStillCrushesOnWallCeilingAndEnemy`(D1), `AnArcLandsOnAOneWayPlatform`, `AnAirSideHitKeepsTheArc`(포물선 적을 공중 평타로 쳐도 히트스톱 뒤 같은 속도), `ASuspendedArcResumesWithTheSameVelocity`.
- [ ] 두 이동 컴포넌트: 포물선 동안 `gravityScale` 0, 가로 속도 고정, 세로 = 이전 세로 − g·dt, 이동은 그 단계의 평균 속도(모터 점프와 같은 방식). 끝나면 원래 `gravityScale`. 멈춤은 속도 0·남은 시간 정지, 재개는 저장한 속도. 기존 `LaunchSweep` 충돌·착지 그대로.
- [ ] `PerformStrongStrike`: `TryArc`면 그 속도·`arcGravity`·`arcMaxDuration`, 아니면 지금 직선 계산. `GroundHitReaction`: Side/Air가 포물선 중인 적(`LaunchGravity > 0`)에는 넉백 안 줌. 띄우기·내려찍기는 지금처럼 포물선을 끊는다.
- [ ] 통과 확인(LaunchImpact·Shield·Grab도 — 직선 날리기 불변), 커밋.

### Task 5: 추격 Shift

**Files:** Create `Runtime/Player/PlayerPursuit.cs`(일반 C#). Modify `PlayerUnit.cs`(조준·예약·실행), `PlayerGlitch.cs`(선택 결과 주입만), `PlayerCombat.cs`(`SkipRecovery`). Test `Tests/PlayMode/HeavyAirChaseTests.cs`(새).

**Interfaces:** Consumes Task 4 `LaunchVelocity`, Task 3 `liftOffClearance`. Produces
`PlayerPursuit.Begin(UnitHealth target, float startY, float apex, double until)`, `UnitHealth Target(double now)`(살아 있고 기간 안일 때만), `bool WaitsForLiftOff(Bounds targetBody, Vector2 targetVelocity, bool playerGrounded)`, `GlitchDirection Side(Vector2 targetVelocity, Vector2 move, Vector2 playerPos, Vector2 targetCenter)`(↑ Up, ↓ Down, 아니면 날아가는 쪽, 속도 ±0.1 미만이면 기존 기본 쪽), `void Arrived(Vector2 screenCursor, GlitchDirection side)`, `bool KeptAim(Vector2 screenCursor, float pixels)`; `PlayerCombat.SkipRecovery()`(Strong의 Recovery → Ready).

- [ ] 실패 테스트: `ShiftAfterAStrongHitChasesWithoutAiming`(커서를 빈 곳에 둬도 날아가는 쪽 옆에 도착·마주 봄), `TheCursorOnTheBodyPicksTheFace`, `UpOrDownWithShiftPicksAboveOrBelow`, `AShiftDuringTheHitStopWaitsForLiftOff`(땅에서 띄움: 히트스톱 뒤 적이 0.358 뜬 뒤 도착), `NoRoomKeepsHerInPlace`, `ChasingEndsTheStrongRecovery`, `OnlyTheNearestStruckEnemyIsPursued`, `APursuitWhoseTargetDiesIsDropped`, `PursuitWinsOverTerrainUnderTheCursor`, `PursuitEndsAfterOneSecond`.
- [ ] `PerformStrongStrike`가 살아 남은 추격 대상 하나를 `Begin`. 조준 단계에서 기억 중이고 커서가 다른 적의 도착 구역 밖이면 선택 = 추격 대상 + `Side`. 예약된 추격은 `WaitsForLiftOff` 동안 유지, 대상이 죽거나 기간이 지나면 버림. 실행 성공 시 `SkipRecovery`·`Arrived`.
- [ ] 통과 확인(PlayerGlitchCombat·TileSurface·SurfaceTeleport 포함), 커밋.

### Task 6: 함께 날기

**Files:** Modify `Runtime/Player/CharacterMotor2D.cs`, `PlayerUnit.cs`(도착 직후, 공중 멈춤·반동 조건). Test `HeavyAirChaseTests.cs`, `PlayerCourseTests.cs`(기존 점프 불변).

**Interfaces:** Consumes Task 4·5. Produces `CharacterMotor2D.BeginCarry(Vector2 velocity, float gravity)`, `bool IsCarried`, `EndCarry()`. 끝남: 착지, 점프, 위치 변경(글리치·출현), `SetVerticalVelocity`, `Hover`, 붙기, 피격 넉백, 강타 날리기.

- [ ] 실패 테스트: `ArrivingBesideAnArcRidesItsFlight`(옆 도착 뒤 0.3초 동안 둘의 간격 변화 < 0.05), `ArrivingOnTopAlsoRides`, `ArrivingBelowDoesNotRide`, `InputOpensTheGap`, `AnAirSwingMidRideDoesNotStopHer`(0.05초 멈춤·반동 없음, 히트스톱 뒤 간격 유지), `LandingEndsTheRide`, `PausingMidCarryResumesTheSameArcs`.
- [ ] 모터: 실려 가는 동안 위아래 모두 그 중력, 점프 단계 없음, 입력 없을 때 공중 제동 안 함. 도착 조건: 공중에 있고, 대상이 포물선 중이고, (추격 도착 옆) 또는 (위 도착)일 때 `BeginCarry(대상 LaunchVelocity, LaunchGravity)`.
- [ ] 통과 확인(PlayerCourse·AirHover·SurfaceTeleport 포함), 커밋.

### Task 7: 공중 차징 멈춤과 커서 유지 강타

**Files:** Modify `PlayerUnit.cs`(`HoldsInAir`, `PerformStrongStrike`, 차징 단계). Test `HeavyAirChaseTests.cs`, `PlayerAirHoverTests.cs`, `PlayerStrongStrikeTests.cs`.

**Interfaces:** Consumes Task 2 차징 시계, Task 3 `Return`/`TryArc`, Task 4 `SuspendLaunch/ResumeLaunch`, Task 5 `KeptAim`, Task 6 `IsCarried`.

- [ ] 실패 테스트: `AReadyChargeInTheAirHoldsHer`(0.3초에 높이 고정, 놓을 때까지), `TheChasedEnemyInReachHoldsToo`(도착 대상이 살아 있고 포물선이며 강타 판정 안이면 멈춤, 범위 밖·다른 적은 계속), `AMissLetsTheHeldEnemyFlyOn`, `KeepingTheCursorReturnsItStraightAhead`(옆 도착 뒤 커서 그대로 → 좌우 6.105·상승 1.516), `TheReturnRisesLessNearTheTopOfTheView`, `ReAimingUsesTheNewAngle`(최소 35°), `SheFallsAQuarterSecondAfterTheAirStrike`(준비·판정·후속 내내 높이 유지 뒤 낙하), `AirStrikesDoNotUseUpTheSwingHovers`.
- [ ] 공중에서 차징 준비 완료 → 매 단계 `Motor.Hover`, 조건 맞는 도착 대상 `SuspendLaunch`. 놓음/최대 → 강타; 명중이면 새 포물선(커서 유지면 `Return`, 아니면 `TryArc`), 빗나감·취소면 `ResumeLaunch`. 공중 강타는 공격 끝까지 멈춤, 멈춤 횟수에 안 셈.
- [ ] 통과 확인, 열린 Editor 전체 EditMode·PlayMode, TuningLab에서 돼지로 강타 → Shift → 평타 2번 → 공중 차징 → 커서 유지 강타를 0.25배로 캡처(`Library/PrototypeValidation/HeavyAir/`). 커밋.

### Task 8: 차징 자세와 날아가는 적 기울기

**Files:** Modify `PlayerVisual.cs`(차징 중 `Strike` 0초 = 준비 그림), Create `Units/Features/LaunchTilt.cs`(적 루트의 직계 자식 Visual만 회전, 물리 루트 불변) + 적 프리팹 연결 메뉴. Test `PlayerVisualTests.cs`, `LaunchImpactTests.cs`, EditMode `RenderOrderTests` 그대로 통과.

- [ ] 실패 테스트: `ChargingShowsTheStrikeWindup`, `AFlyingEnemyLeansAlongItsArc`(진행 방향 기울기 ±35° 제한, 끝나면 0).
- [ ] 구현, 통과 확인, 캡처, 커밋.

## 이번 계획 밖(그림·효과, 애님 세션에 맡길 것)

기획서 '제작 범위' 순서: ① 출현 직후 손에 검이 보이는 공중 도착 자세(약 5F, 한쪽 무릎 접음, 발바닥 수평 금지), ② 강타 후 무게를 앞발로 받는 회수 자세, ③ 착지 압축. 그 밖에 차징 전용 자세(앞발 남기고 골반 뒤로, 검은 몸 뒤), 강타 명중 금색 불꽃, 날아가는 적 뒤 짧은 점 궤적. 그림이 오면 Task 8의 임시 연결(강타 준비 그림)을 바꾼다.
