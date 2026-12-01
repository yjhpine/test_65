# 유닛 구조 리팩토링 계획 (검토용)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **상태: 2026-11-19 사용자 승인 후 실행 완료.** Task 0~5와 8을 실행했고 Task 6·7은 D5에 따라 건너뛰었다. 결정·결과는 로컬 `AGENTS.md`의 '유닛 구조 리팩토링 (2026-11-19, 사용자 요청)' 절과 `Docs/PrototypeValidation.md` 2026-11-19 기록을 따른다. 아래 본문은 승인 전 계획 그대로다.

**Goal:** 적 계열(순찰·패턴·원거리·보스)마다 따로 복사된 타깃 탐색·시야·피해 전달·외형 코드를 공용 부품으로 모으고, 세 적을 한 클래스에 섞은 `EnemyFsmDefinition`의 내부를 패턴별로 나눈다. 게임 동작, 수치, 씬 배치, 에셋은 그대로 둔다.

**Architecture:** 공용 규칙은 일반 C#(정적 함수와 소유 객체)으로 뽑는다. 기존 MonoBehaviour·ScriptableObject는 클래스 이름·파일·GUID·직렬화 필드·공개 API를 그대로 두고, 내부 구현만 공용 부품에 맡긴다. 계열마다 다른 동작(시야 규칙, 무적 중 접촉 처리)은 옵션 값으로 보존한다. 동작을 하나로 맞출지는 사용자가 따로 정한다(D1·D4).

**Tech Stack:** Unity 6000.3.23f1, C#, URP 2D, Unity Test Framework 1.6(EditMode/PlayMode), Unity CLI(열린 Editor).

**Spec:** 별도 설계 문서는 없다. 이 문서의 1~3절(현재 구조·문제점·목표 구조)이 설계 역할을 한다. 함께 읽을 것: `AGENTS.md`(로컬), `Docs/superpowers/specs/2026-11-05-ranged-enemy-family-design.md`, `Docs/superpowers/specs/2026-11-04-boss-ai-design.md`.

---

## 1. 현재 구조 요약

- **공통 뼈대(작고 깨끗함):** `Unit`(정의 검증·FSM 생성/시작/Tick/정지·파생 훅 3개, 73줄), `UnitDefinition`(데이터·검증), `FsmRuntime`/`IFsmState`/`FsmDefinition`(전환·일시정지, 순수 C#), `UnitHealth`(피해의 유일한 입구, 버전 카운터 4종).
- **적 계열 4개.** 계열마다 FSM, 전투, 외형이 한 벌씩 있다.

| 계열 | FSM | 전투 | 외형 | 외형이 상태를 읽는 길 |
|---|---|---|---|---|
| 순찰 돼지 | `GroundUnitFsmDefinition` | `UnitCombat2D` | `UnitVisual2D` | `Unit.Fsm.CurrentState as IUnitAnimationState` |
| 방패병·포탑·드론 | `EnemyFsmDefinition`(3종 공용) | `EnemyCombat2D` | `EnemyVisual2D` + `ShieldSoldierVisual`·`SurveillanceTurretVisual`·`EnemyLaserVisual` | `EnemyCombat2D.State`(`IEnemyActionState`, FSM이 `Bind`) |
| 원거리·영역 7종 | `RangedFsmDefinition` | `RangedCombat2D` + `EnemyProjectiles` + `GlitchHazards` | `RangedVisual2D` + `EnemyProjectileView` | `RangedCombat2D.State`(`IRangedActionState`) |
| 보스 | `BossFsmDefinition` → `BossBrain`·패턴·선택 트리 | `BossCombat2D` | `BossVisual2D` | `BossCombat2D.State`(`IBossActionState`) |

- **공용 기능:** `GroundMovement2D`/`FlyingMovement2D`(`IForcedMovementReceiver`), `UnitPhysics2D`(필터·가용성·몸체·시야 4함수), `UnitDamageFlash`, 공격 예고 `AttackZoneOwner`(11-05 통일).
- **플레이어 경계(유지):** `PlayerUnit : Unit`은 훅만 재정의하고 FSM을 쓰지 않는다. 적은 플레이어를 `UnitHealth`·`UnitKind.Player`·`IUnitViewSource`·`IUnitRepositionState`(보스는 `IPlayerActionState`·`ICharacterMotionState`까지)로만 본다. 플레이어는 적을 `UnitHealth`·`UnitKind.Monster`·`IForcedMovementReceiver`·`GlitchHazards`로만 본다. 플레이어 코드는 적 클래스를 하나도 참조하지 않는다. 이 경계는 바꾸지 않는다.
- **직렬화 발자국(조사 결과):** 유닛 MonoBehaviour·SO 33개에 GUID가 있다. 씬에서 직접 참조하는 것은 `UnitHealth`뿐이다(CoreLoopStage·Stage2 각 13개, 모두 프리팹 인스턴스). `[FormerlySerializedAs]`·`[MovedFrom]`은 하나도 없다. `[SerializeReference]`는 `TestBossSelector.asset` 하나에 있고, 7개 노드 클래스의 `class/ns/asm` 문자열을 기록한다. `EnemyPattern`·`ShieldAttack`·`RangedAttack`은 명시 값 없이 정수로 저장된다.

## 2. 문제점과 근거

줄 번호는 2026-11-19 `cfb60bfd` 기준이다(경로는 `Assets/_Game/Runtime/` 아래).

**P1. 플레이어 탐색이 4벌이고 규칙이 조금씩 다르다.**
- `Units/Features/UnitCombat2D.cs:28-51`: `transform.position` 기준이고 대상 종류를 설정할 수 있다.
- `Units/Features/EnemyCombat2D.cs:93-117`: 몸체 중심 기준. `CanReceiveDamage`, 높이, 바라보는 방향 필터, InstanceID 동률 처리를 본다.
- `Units/Features/RangedCombat2D.cs:67-87`: `CanReceiveDamage`를 보지 않아 잠복 중인 플레이어도 대상이 된다. 동률 처리가 없다.
- `Units/Bosses/BossCombat2D.cs:33-50`: 의도적으로 `CanReceiveDamage`를 무시한다. 높이와 동률 처리를 본다.
- 화면 안 판정이 3벌이다: `EnemyCombat2D.cs:70-75`, `RangedCombat2D.cs:89-94`, `Bosses/BossSenses.cs:42-48`.
- `TargetCenter`가 2벌이다: `EnemyCombat2D.cs:118-121`, `RangedCombat2D.cs:96-99`.

**P2. 일방통행 발판 규칙이 3벌이고, 시야 규칙이 계열마다 다르다.**
- 같은 코드가 세 군데 있다: `EnemyCombat2D.cs:123-124`, `EnemyProjectiles.cs:180-181`, `BossCombat2D.cs:136-137`.
- 패턴 적·원거리·탄은 발판 너머를 본다. 순찰 돼지(`UnitCombat2D.cs:72-73`)와 보스(`BossCombat2D.cs:139`)는 `UnitPhysics2D.HasSight`(`UnitPhysics2D.cs:21-22`)를 쓰므로 발판에 시야가 막힌다.
- 보스 주석(`BossCombat2D.cs:93` "like they are not sight blockers")이 실제 동작과 반대다. 버그인지 의도인지 확인해야 한다 → D1.

**P3. 플레이어에게 피해를 주는 코드가 4벌이고, '이미 맞힘' 기록 규칙이 다르다.**
- `EnemyCombat2D.cs:179-185`와 `BossCombat2D.cs:74-91`은 피해 전에 기록한다. 그래서 무적 중에 닿아도 그 공격의 타격 기회가 사라진다.
- `RangedCombat2D.cs:186-199`와 `EnemyProjectiles.cs:100-107`(폭발)은 실제 피해가 들어갔을 때만 기록한다.
- 피해 방향 기준도 다르다. 패턴 적·보스는 대상 몸체 중심, 훑기 레이저는 겹친 콜라이더 중심을 쓴다 → D4.

**P4. `EnemyFsmDefinition`이 적 3종을 한 클래스에 섞었다.**
- 상태 클래스가 하나뿐이고 `switch(phase)` 안에서 `S.pattern`으로 갈린다: `Fsm/EnemyFsmDefinition.cs:123, 143-153, 175-177, 183-187, 194-208, 225-227`.
- 에셋 4개가 32개 필드를 모두 가진다. 방패병 에셋에도 드론 필드가 있다(`:9-51`). 검증도 패턴과 상관없이 전부 검사한다(`:67-76`).
- `EnemyPhase`의 `Strike`·`Reacting`은 방패 전용인데 공용 열거형 끝에 붙어 있다(`EnemyCombat2D.cs:11`).

**P5. 전투·외형 컴포넌트가 구체 FSM 설정과 패턴 값을 안다(Features ↔ Fsm 순환).**
- `EnemyCombat2D.cs:43, 50, 63`(시작 전에는 `Definition.Fsm as EnemyFsmDefinition`으로 대체), `:80, 144, 166`.
- `RangedCombat2D.cs:42, 60, 108, 130, 235`.
- `UnitVisual2D.cs:137`(`is GroundUnitFsmDefinition`).
- 상태 계약과 열거형이 전투 파일 안에 있다: `EnemyCombat2D.cs:7-26`, `RangedCombat2D.cs:8-23`.
- `EnemyBeam`은 Presentation도 쓴다(`Presentation/VfxManager.cs:21,101`, `EnemyBeamEffects.cs`). 그래서 Presentation ↔ Units.Features 순환이 생긴다.

**P6. 외형이 패턴마다 분기하고, 부품 연결이 양방향이다.**
- `Units/Features/EnemyVisual2D.cs`의 분기: 68-81(예고 진하기 계산), 91-103(드론 기울기), 117-127(하위 외형 선택), 130-160(방패·포탑 그리기).
- 부품 연결이 양쪽에서 이뤄진다. `EnemyVisual2D.cs:47-52`는 `GetComponent` 후 `Initialize`를 부르고, `EnemyLaserVisual.cs:8-9`는 거꾸로 `EnemyVisual2D`를 찾는다.
- Animator 이름 규칙이 세 가지다. `UnitVisual2D.cs:25-31`은 해시, `EnemyVisual2D.cs:113,126`은 매 프레임 문자열(`"ActionTime"`), `BossFsmDefinition.cs:33-38`은 설정 문자열을 쓴다.
- 효과 소유자의 등록·숨김·해제 흐름이 외형 4개에 반복된다.

**P7. 선분을 회전 상자로 바꾸는 계산이 5곳에 있다.**
- 판정: `EnemyCombat2D.cs:157-161`, `RangedCombat2D.cs:188-191`.
- 표시: `EnemyVisual2D.cs:157, 162-166`, `RangedVisual2D.cs:143-148`.

**P8. FSM 공통 골격이 계열마다 복사돼 있다.**
- 끊는 타격 관찰: `GroundUnitFsmDefinition.cs:138-153`, `EnemyFsmDefinition.cs:168-178`, `RangedFsmDefinition.cs:165-173`, `BossBrain.PreTick`.
- 사망 후 비활성화: `GroundUnitFsmDefinition.cs:274-295`, `EnemyFsmDefinition.cs:163, 228-230`, `RangedFsmDefinition.cs:158-160, 199-201`.
- 비활성화 시 Exit에서 초기화: `EnemyFsmDefinition.cs:249-257`, `RangedFsmDefinition.cs:222-231`.
- '인식 지연 + 공격 간격'도 두 벌이다: `EnemyFsmDefinition.cs:98-99, 237-248`, `RangedFsmDefinition.cs:112, 205-221`. 의미도 다르다. 방패는 인식을 잃으면 지연을 다시 세고, 원거리는 처음 한 번만 센다.

**P9. 강제 이동 코드가 두 벌이고 조건이 다르다.**
- `GroundMovement2D.cs:30-69, 124-141`과 `FlyingMovement2D.cs:42-71`.
- 비행 쪽만 `UnitHealth`를 요구하고(`:4`) `CanReceiveDamage`를 확인한다.
- `FlyingMovement2D.Configure`의 인자를 원거리 FSM이 다른 뜻으로 쓴다(`RangedFsmDefinition.cs:121`, 추적·복귀 속도를 수평·수직 속도로 넘김).

**P10. 정적 전역 상태가 테스트 순서에 의존한다.**
- `EnemyProjectiles.cs:39-56`은 지연 생성 싱글턴이다.
- `EnemyProjectileView.cs:12-24`의 정적 외형은 처음 깨어난 `RangedVisual2D`가 정한다(`RangedVisual2D.cs:43`).
- `GlitchHazards.cs:17`은 정적 목록이다(작고 초기화가 있어 문제는 적다).

**P11. 테스트하기 어렵다.**
- 모든 FSM 상태가 private 중첩 클래스다. 살아 있는 `Unit`과 구체 컴포넌트가 있어야 만들 수 있다.
- 전투가 `Physics2D`를 직접 부르므로 거의 모든 검사가 PlayMode다. 예고 진하기 계산 같은 순수 규칙(`EnemyVisual2D.cs:68-81`)도 MonoBehaviour 안에 묻혀 있다.
- `InternalsVisibleTo`가 없어서 테스트할 새 부품은 `public`이어야 한다.

**P12. 피해 출처가 두 갈래다(작음).** `UnitDefinition.AttackPower`는 돼지(`UnitCombat2D.cs:59`)만 쓰고, 다른 계열은 FSM 에셋의 `Damage`를 쓴다. AGENTS.md도 이를 알고 있다 → D6.

**유지할 것:** `Unit`·`FsmRuntime`·`UnitDefinition`·`UnitHealth`의 API, 플레이어 경계, 보스의 두뇌·칠판·패턴·선택 트리 구조(가장 최근 설계라 정리돼 있음), `AttackZoneOwner`.

## 3. 목표 구조

새 파일은 모두 일반 C#이다. 기존 MonoBehaviour·SO 파일은 이동하거나 이름을 바꾸지 않는다. 네임스페이스도 기존 그대로다(`ActionPlatformer.Units.Features` / `.Fsm`).

```text
Units/
  Unit, UnitDefinition, UnitKind, IUnitAnimationState          (변경 없음)
  Fsm/
    FsmRuntime, IFsmState, FsmDefinition                       (변경 없음)
    GroundUnitFsmDefinition                                    (중첩 상태 이름 유지: 테스트가 GetType().Name 검사)
    EnemyFsmDefinition.cs            partial: 필드·검증·생성만
    EnemyFsmDefinition.Context.cs    공통 상태 그래프(신규)
    EnemyFsmDefinition.Shield.cs / .Surveillance.cs / .Drone.cs   패턴 규칙(신규)
    FsmParts.cs                      VersionWatch, EngagementGate(신규, 선택 단계)
    RangedFsmDefinition              (FsmParts만 적용)
  Features/
    EnemyActionContracts.cs   EnemyPattern·ShieldAttack·EnemyPhase·IEnemyActionState (EnemyCombat2D.cs에서 이동)
    RangedActionContracts.cs  RangedAttack·RangedPhase·IRangedActionState (RangedCombat2D.cs에서 이동)
    EnemyBeam.cs              EnemyBeam + 회전 상자 계산
    UnitPhysics2D.cs          + IsSolid, HasSolidSight, IsInViewport, TargetSeesPoint, BodyCenter, IsHittable
    PlayerTargeting.cs        TargetRules/SightRule + Find/IsValid (계열별 규칙을 옵션으로)
    PlayerHitter.cs           StruckRule + Damage (overlap 결과 → 피해)
    EnemyCombat2D / RangedCombat2D / BossCombat2D   공개 API 유지, 내부는 위 부품에 맡김
    EnemyVisual2D             패턴 비교 대신 정의의 능력 값, 진하기 계산은 TelegraphUrgency
Presentation/
  AttackZoneOwner           + ShowSegment(from, to, width, urgency)
  TelegraphUrgency.cs       순수 함수(신규)
```

하지 않는 것(YAGNI):
- 패턴 FSM과 원거리 FSM을 하나로 합치지 않는다.
- 범용 적 프레임워크나 상속 계층을 만들지 않는다.
- 보스 클래스 이름·네임스페이스·파일 위치를 바꾸지 않는다(`SerializeReference`, `BossNodeDrawerTests:61`의 경로 고정).
- `PlayerUnit`(705줄) 정리는 별도 주제로 남긴다.
- 정적 전역 상태(P10)는 이번 범위에서 고치지 않는다. 9절 후보로만 남긴다.

## Global Constraints

- 스크립트 GUID 보존: MonoBehaviour·ScriptableObject 클래스는 이름과 파일을 그대로 두고, 클래스 이름 = 파일 이름을 유지한다. 다른 타입만 새 파일로 옮긴다. 새 `.cs`의 `.meta`는 Unity가 만든 것을 함께 남긴다.
- 직렬화 필드 이름·타입은 바꾸지 않는다. 필드를 옮기거나 지우지 않는다. 그래야 `[FormerlySerializedAs]`가 필요 없다.
- 열거형 정수 값은 고정한다: `EnemyPattern{Shield=0,Surveillance=1,Drone=2}`, `ShieldAttack{Rush=0,Strike=1}`, `RangedAttack{Straight=0,Shotgun=1,Heavy=2,Mortar=3,SweepLaser=4,SelfDomain=5,FixedDomain=6}`. `EnemyPhase`·`RangedPhase`는 끝에만 덧붙인다.
- 테스트가 직접 쓰는 이름은 유지한다: `EnemyCombat2D.Bind(EnemyFsmDefinition, IEnemyActionState)`, `IEnemyActionState`의 6개 멤버, `SurveillanceTurretVisual.Render(...)`, 돼지 FSM 상태 클래스 이름 `WaitState/ChaseState/AttackState/HitState/DeathState`, 테스트의 완전 한정 이름(`ActionPlatformer.Units.Features.UnitHealth`·`EnemyVisual2D`, `ActionPlatformer.Units.Fsm.GroundUnitFsmDefinition`, `ActionPlatformer.Units.Unit`), SerializedObject·리플렉션 문자열(`deactivateOnDeath`, `stateSource`, `attackZone` 등).
- `RequireComponent`를 추가하거나 빼지 않는다. 프리팹·씬·에셋(`.prefab/.unity/.asset`)은 바꾸지 않는다. 각 단계 끝에 `git status`로 확인한다.
- 사용자 조정 수치(PlayerTuning·GlitchTuning·PlayerCombatTuning, 적 FSM 에셋 값, 카메라 크기 8)와 씬 배치는 바꾸지 않는다.
- 새 부품은 `public`으로 둔다. `InternalsVisibleTo`를 쓰지 않는다.
- 물리 조회 버퍼는 호출자가 가진다. 공용 정적 버퍼를 쓰지 않는다(재진입 방지).
- 커밋·푸시는 사용자가 요청할 때만 한다(메모리 규칙: GitHub 푸시·PR 없음).

## Review Focus

테스트가 아직 직접 다루지 않는 동작 중 리팩토링에서 깨지기 쉬운 것들이다. 각 항목은 맡은 작업의 테스트로 고정한다.

1. **일방통행 발판 너머 시야.** 계열마다 다르다(P2). 현재대로 패턴·원거리는 보이고 돼지·보스는 막혀야 한다 → Task 0.
2. **무적 중 접촉의 타격 소모.** 방패 돌진·보스는 소모하고, 레이저·폭발은 남긴다(P3) → Task 0.
3. **피해 방향.** 몸체 중심을 쓰는지, 겹친 콜라이더 중심을 쓰는지(11-06에 플레이어 발바닥 콜라이더가 추가됨). `LastDamage.Direction`의 부호와 크기가 같아야 한다 → Task 3.
4. **같은 Tick 안 처리 순서.** `SinceTelegraph` 증가 → 끊는 타격 확인 → `Elapsed` 증가 순서다. 예고 중 끊긴 방패병의 공격 간격은 그 예고부터 세야 한다 → Task 4.
5. **FSM 시작 전 방패 판정.** 생성 직후 첫 프레임 전에 정면에서 맞으면 막혀야 한다(`EnemyCombat2D.cs:63`의 대체 경로) → Task 5.

---

## 4. 단계별 작업

검증 명령:
- 클래스 단위: Unity CLI `test run`(`--filter "ActionPlatformer.Tests.<클래스>" --filter_type testName`, PlayMode는 클래스 하나씩 실행, AGENTS.md 검증 절).
- 전체: 메뉴 `Game > Prototype > Validate EditMode / Validate PlayMode`(결과 `Library/PrototypeValidation/*.xml`).
- 컴파일: `script recompile` → `console status` 오류 0.
- 알려진 예외:
  - `CutsceneTests.VirtualKeyboard…`는 간헐 실패한다.
  - `FinalWaveCutsceneTests.AirborneLastKill…`은 단독으로 실행하면 실패한다(fixedDeltaTime 1 tick).
  - 의도된 오류 로그가 6건 있다.
  - 실행 전에 열린 씬이 dirty=false인지 확인한다.

### Task 0: 기준선과 특성 테스트

**Files:**
- Create: `Assets/_Game/Tests/PlayMode/EnemySharedRuleTests.cs`(테스트 + 파일 안 `EnemyRuleRig`: 바닥, `PlatformEffector2D` 발판, 레이어 2 플레이어 대역 `Unit`+`UnitHealth`+`BoxCollider2D`, 적 프리팹 인스턴스의 `Unit.Fsm.Stop()`)
- Create: `Assets/_Game/Tests/EditMode/UnitSerializationTests.cs`

**Interfaces:** Consumes 기존 공개 API만. Produces 이후 모든 작업의 회귀 기준.

- [ ] **Step 1:** 전체 EditMode·PlayMode를 실행해 기준 숫자를 기록한다(마지막 기록은 11-11 EditMode 143/143·PlayMode 464/467). 무거운 실행이므로 미리 알린다.
- [ ] **Step 2:** `EnemySharedRuleTests`를 작성한다. 모두 **현재 동작**을 고정한다.
  - `PatternEnemySeesThroughOneWayPlatform`: 포탑 `EnemyCombat2D.RefreshTarget(12)`이 발판 너머 플레이어에서 true.
  - `RangedEnemySeesThroughOneWayPlatform`: `RangedCombat2D.RefreshTarget` true.
  - `PatrolSightIsBlockedByOneWayPlatform`: `UnitCombat2D.RefreshTarget` 후 `Target == null`.
  - `BossSightIsBlockedByOneWayPlatform`: `BossCombat2D.HasSight(boss, player)` false.
  - `ShieldDashConsumesHitOnInvulnerableContact`: `BeginDash` → 무적 중 `HitDashPath` → 무적 해제 → `HitDashPath` → `DamageVersion` 변화 없음.
  - `SweepKeepsHitAfterInvulnerableContact`: `BeginSweep` 무적 중 → 해제 → `SweepTo(같은 각)` → `DamageVersion` +1.
  - `BossStrikeRecordsInvulnerableContact`: `HitBox` 반환 1, `struck.Count == 1`, `DamageVersion` 변화 없음.
  - `RangedTargetsUndamageablePlayer` / `PatternSkipsUndamageablePlayer` / `BossFindsUndamageablePlayer`: `SetDamageEnabled(false)`일 때 각각 true / false / non-null.
  - `PatternAndBossTieBreakByInstanceId`: 같은 거리의 두 대역 중 InstanceID가 작은 쪽을 고른다.
  - `OffScreenEnemyIsNotRecognized`: `ViewProbe` 카메라 밖이면 `EnemyCombat2D.TargetSeesUs()`·`RangedCombat2D.TargetSeesUs()` false, 보스 칠판 `PlayerSeesBoss == false`.
- [ ] **Step 3:** `UnitSerializationTests`를 작성한다.
  - `UnitScriptGuidsAreStable`: 1절 조사의 33개 경로와 GUID 쌍마다 `AssetDatabase.AssetPathToGUID(path) == guid`.
  - `FsmAssetEnumsKeepMeaning`: `ShieldSoldierFsm` Shield/Rush, `ShieldFrontFsm` Shield/Strike, `SurveillanceTurretFsm` Surveillance, `FlyingDroneFsm` Drone, 원거리 7개 에셋의 `Attack`.
- [ ] **Step 4:** 새 두 클래스를 실행한다. 현재 코드에서 전부 PASS여야 한다. FAIL이면 테스트가 현재 동작을 잘못 적은 것이니 테스트를 고친다.

### Task 1: 파일 정리와 열거형 값 고정(동작 변화 없음)

**Files:**
- Create: `Units/Features/EnemyActionContracts.cs`(← `EnemyCombat2D.cs:7-20`)
- Create: `Units/Features/EnemyBeam.cs`(← `EnemyCombat2D.cs:21-26`)
- Create: `Units/Features/RangedActionContracts.cs`(← `RangedCombat2D.cs:8-23`)
- Modify: `EnemyCombat2D.cs`, `RangedCombat2D.cs`(옮긴 선언만 삭제)

**Interfaces:** Produces 같은 네임스페이스의 같은 타입. `EnemyBeam`에 `public Vector2 Center`, `public float Length`, `public float AngleDegrees`(회전 상자 계산)를 추가한다.

- [ ] **Step 1:** 타입을 옮기고, 열거형에 Global Constraints의 명시 값을 적는다. `EnemyPhase`/`RangedPhase` 위에 '끝에만 추가' 주석을 단다.
- [ ] **Step 2:** EditMode `EnemyBeamTests.CenterLengthAngleMatchSegment`를 작성한다. (0,0)→(2,2)이면 Center (1,1), Length √8, Angle 45.
- [ ] **Step 3:** 컴파일 → `UnitSerializationTests`, `EnemyBeamTests`, `RangedEnemyAssetTests`, `EnemyPatternDefinitionTests`가 PASS인지 확인한다. `git status`에 `.prefab/.unity/.asset` 변경이 없어야 한다.

### Task 2: 공용 지각 함수(UnitPhysics2D 확장)

**Files:**
- Modify: `Units/Features/UnitPhysics2D.cs`
- Modify(복사본 대체): `EnemyCombat2D.cs:70-75,118-130,131-137`, `RangedCombat2D.cs:89-105,118-125,161-169`, `EnemyProjectiles.cs:180-181`(공개 `IsObstacle`은 남기고 위임), `BossCombat2D.cs:136-137`, `Bosses/BossSenses.cs:42-48`
- Test: `Tests/PlayMode/UnitPhysics2DTests.cs`

**Interfaces (Produces):**
```csharp
public static bool IsSolid(Collider2D collider);  // 켜진 PlatformEffector2D를 쓰는 콜라이더는 고체가 아님
public static bool HasSolidSight(Vector2 from, Vector2 to, int mask, List<RaycastHit2D> hits);
public static float FirstSolidDistance(List<RaycastHit2D> hits, float max);
public static bool IsInViewport(Camera view, Vector2 point); // view != null 전제
public static bool TargetSeesPoint(UnitHealth target, Vector2 point); // IUnitViewSource·카메라 없으면 true
public static Vector2 BodyCenter(UnitHealth target, Vector2 fallback);
public static bool IsHittable(UnitHealth target, UnitKind kind); // IsAvailable && CanReceiveDamage && Kind
```
기존 `HasSight`(발판도 막힘)는 그대로 둔다. 보스 `HasSight`와 `UnitCombat2D`는 D1 결정 전까지 바꾸지 않는다.

- [ ] **Step 1:** `UnitPhysics2DTests`를 작성한다.
  - `IsSolidFalseForEnabledEffector`
  - `HasSolidSightIgnoresOneWayButNotWall`
  - `TargetSeesPointTrueWithoutViewSource`
  - `IsInViewportFalseBehindCamera`
- [ ] **Step 2:** 실행해 FAIL(함수 없음)을 확인한다.
- [ ] **Step 3:** 함수를 구현하고 복사본을 대체한다. 버퍼는 각 컴포넌트의 기존 `rays`를 넘긴다.
- [ ] **Step 4:** 실행: `UnitPhysics2DTests`, `EnemySharedRuleTests`, `EnemyPatternTests`, `RangedEnemyTests`, `BossBrainTests`, `TestBossTests`, `RestCycleTests`.

### Task 3: 플레이어 탐색·타격 부품

**Files:**
- Create: `Units/Features/PlayerTargeting.cs`, `Units/Features/PlayerHitter.cs`
- Modify: `EnemyCombat2D.cs`(`ValidTarget`·`RefreshTarget`·`Strike`·`Fire`·`HitDashPath`·`Damage` 내부), `RangedCombat2D.cs`(`ValidTarget`·`RefreshTarget`·`HitBeam`), `BossCombat2D.cs`(`FindPlayer`·`Strike`), `EnemyProjectiles.cs:172-177`(`IsHittable` 사용)
- Test: `Tests/PlayMode/PlayerTargetingTests.cs`

**Interfaces (Produces):**
```csharp
public enum SightRule { IgnoreOneWay, BlockedByOneWay }
public struct TargetRules { public bool RequireDamageable; public float MaxHeight; public float FacingFilter; public bool TieBreakById; public SightRule Sight; }
public sealed class PlayerTargeting
{
    public PlayerTargeting(int targetMask, int obstacleMask);
    public bool IsValid(UnitHealth candidate, Vector2 origin, float range, in TargetRules rules);
    public UnitHealth Find(Vector2 origin, float range, in TargetRules rules);
    public bool HasSight(Vector2 from, Vector2 to, SightRule rule);
}
public enum StruckRule { OnContact, OnRealHit }
public enum HitDirection { FromOriginToBody, FromOriginToOverlap }
public sealed class PlayerHitter
{
    public PlayerHitter(int obstacleMask);
    // overlaps는 호출자가 채운다. 반환: 처리한 대상 수(보스 AttackVersion 규칙 유지용)
    public int Damage(List<Collider2D> overlaps, int amount, Vector2 origin, ISet<UnitHealth> struck,
        StruckRule rule, HitDirection direction, bool requireSight, SightRule sight, bool light = false);
}
```
계열별 값(현재 동작 그대로):

| 계열 | RequireDamageable | 동률 처리 | 시야 | StruckRule | 방향 | 시야 확인 |
|---|---|---|---|---|---|---|
| 패턴 | true | true | IgnoreOneWay | OnContact | Body | true |
| 원거리 | false | false | IgnoreOneWay | OnRealHit | Overlap | false |
| 보스 | false | true | BlockedByOneWay | OnContact | Body | true |

`UnitCombat2D`는 D3 결정 전까지 그대로 둔다.

- [ ] **Step 1:** `PlayerTargetingTests`를 작성한다.
  - `FacingFilterSkipsTargetBehind`
  - `MaxHeightRejectsTargetAbove`
  - `OnRealHitKeepsStruckEmptyWhileInvulnerable`
  - `DamageDirectionMatchesLegacyPerFamily`(패턴 `Fire`와 원거리 `BeginSweep` 후 `LastDamage.Direction`이 바꾸기 전 값과 1e-4 안에서 같음. 값은 Task 0 시점 코드로 먼저 측정해 테스트에 적는다)
- [ ] **Step 2:** 실행해 FAIL을 확인한다.
- [ ] **Step 3:** 부품을 구현하고 세 전투 컴포넌트가 자기 규칙 값으로 쓰게 한다. 공개 멤버의 시그니처는 그대로 둔다.
- [ ] **Step 4:** 실행: 새 클래스, `EnemySharedRuleTests`, `EnemyPatternTests`, `RangedEnemyTests`, `AttackZoneTests`, `EnemyLaserVisualTests`, `BossBrainTests`, `BossPatternTests`, `TestBossTests`, `PlayerDamageResponseTests`. 그다음 **전체 PlayMode**를 실행한다.

### Task 4: EnemyFsmDefinition 내부를 패턴별로 분리

**Files:**
- Modify: `Units/Fsm/EnemyFsmDefinition.cs`(→ `public sealed partial class`, 필드·속성·`TryValidate`·`CreateInitialState`만 남김. `GameManager.OutGame.cs`의 partial 선례를 따름)
- Create: `Units/Fsm/EnemyFsmDefinition.Context.cs`(`Context`, `State`), `EnemyFsmDefinition.Shield.cs`, `EnemyFsmDefinition.Surveillance.cs`, `EnemyFsmDefinition.Drone.cs`
- Test: `Tests/PlayMode/EnemyPatternTests.cs`에 테스트 1개 추가

**Interfaces:**
```csharp
// EnemyFsmDefinition 안의 private 중첩 계약. Context가 생성자에서 pattern으로 하나를 고른다.
private interface IPatternRules
{
    IFsmState TickIdle(float deltaTime);          // 인식·예고 시작
    void EnterPreparing();                        // 방향·지속 시간·수직 여부 고정
    IFsmState TickPreparing();                    // 시간 확인 전 검사: null = 계속
    IFsmState AfterPreparing();                   // 예고가 끝난 뒤 상태
    IFsmState OnInterrupt(EnemyPhase phase);      // 끊는 타격: null = 무시
    void TickRecovery();
    bool TurnsWhileTracking { get; }              // Track()의 Facing 갱신 여부
}
```
공통 `State.Tick`의 순서(사망 → `SinceTelegraph` 증가 → 끊는 타격 → `Elapsed` 증가 → 단계 처리)와 Exit 초기화는 `Context.cs`에 그대로 둔다. 직렬화 필드, 검증 문구, `EnemyPhase`, 공개 속성은 바꾸지 않는다.

- [ ] **Step 1:** `InterruptedShieldTelegraphStillCountsInterval`을 추가한다. 예고 중 끊는 타격을 받은 뒤 5초(`attackInterval`) 안에는 다시 `Preparing`이 되지 않고, 5초 뒤에는 된다. 현재 코드에서 PASS인지 확인한다.
- [ ] **Step 2:** 파일을 나누고 패턴 분기를 세 규칙 클래스로 옮긴다. 줄 단위로 옮기고 새 로직은 넣지 않는다.
- [ ] **Step 3:** 실행: `EnemyPatternTests`, `AttackZoneTests`, `EnemyLaserVisualTests`, `EnemyHitVisualTests`, `EnemySharedRuleTests`, `PlayerCourseTests`, `RestCycleTests`, `StageFlowTests`. `UnitSerializationTests`로 GUID와 열거형도 확인한다.

### Task 5: 전투·외형의 패턴 비교 정리

**Files:**
- Modify: `Fsm/EnemyFsmDefinition.cs`(능력 속성 추가), `Features/EnemyCombat2D.cs:50,63-64,144,166`, `Features/EnemyVisual2D.cs:68-81,91-103,117-127,130-160`, `Features/RangedVisual2D.cs:143-148`
- Modify: `Presentation/AttackZoneOwner.cs`
- Create: `Presentation/TelegraphUrgency.cs`
- Test: `Tests/EditMode/TelegraphUrgencyTests.cs`, `Tests/PlayMode/EnemyPatternTests.cs`(테스트 1개 추가)

**Interfaces (Produces):**
```csharp
// EnemyFsmDefinition
public bool HasShield => pattern == EnemyPattern.Shield;
public bool FiresFromMuzzle => pattern == EnemyPattern.Surveillance;
public bool LeansOnHit => pattern == EnemyPattern.Drone;
public float AimLockDuration => HasShield ? 0f : lockDuration;
// AttackZoneOwner
public void ShowSegment(Vector2 from, Vector2 to, float width, float urgency); // 길이 < 0.01이면 표시 안 함(RangedVisual2D.Strip과 같음)
// TelegraphUrgency
public static float Ramp(bool preparing, float elapsed, float progress, float lockTime, ref float preparationSeen);
```
드론 기울기는 `EnemyVisual2D` 안의 private 구조체로 묶고, 하위 외형 선택은 그대로 둔다(프리팹 구성을 바꾸지 않기 위해). `"ActionTime"` 문자열은 해시 상수로 바꾼다.

- [ ] **Step 1:** `TelegraphUrgencyTests`를 작성한다.
  - `PreparingRampsOverPreparationPlusLock`(prep 1, lock 0.4, elapsed 0.7 → 0.5)
  - `LockedContinuesFromSeenPreparation`(seen 1, lock 0.4, elapsed 0.2 → 1.2/1.4)
  - `NoLockFinishesAtPreparationEnd`
- [ ] **Step 2:** `ShieldBlocksBeforeFsmStarts`(Review Focus 5)를 추가한다. 프리팹을 생성하고 첫 프레임 전에 정면에서 `ApplyDamage(10, front)`하면 0을 반환하고 `GuardBlockVersion`이 +1이다. 현재 코드에서 PASS인지 확인한다.
- [ ] **Step 3:** 구현하고 비교식을 능력 속성으로 바꾼다. 수치가 바뀌면 안 된다.
- [ ] **Step 4:** 실행: 새 두 클래스, `EnemyPatternTests`, `AttackZoneTests`, `AttackZoneAssetTests`, `EnemyLaserVisualTests`, `EnemyHitVisualTests`, `RangedEnemyTests`, `RenderOrderTests`, `CombatSfxTests`. EnemyTest 씬 Play Mode에서 예고 모습을 캡처해 비교한다(`Library/PrototypeValidation/UnitRefactor/`).

### Task 6(선택): FSM 공통 부품

**Files:**
- Create: `Units/Fsm/FsmParts.cs`
- Modify: `GroundUnitFsmDefinition.cs:138-153`, `EnemyFsmDefinition.Context.cs`, `RangedFsmDefinition.cs:165-173,205-221`
- Test: `Tests/EditMode/FsmPartsTests.cs`

**Interfaces:**
```csharp
public struct VersionWatch { public void Reset(uint current); public bool Consume(uint current); } // 바뀌었으면 true 후 기억
public sealed class EngagementGate
{
    public EngagementGate(bool restartDelayOnLoss);  // 방패 true, 원거리 false
    public void Reset();
    public void TickRecognized(float dt, float delay);
    public void TickLost();
    public void TickTime(float dt);                  // SinceTelegraph
    public void MarkTelegraph();
    public bool Ready(float delay, float interval);
}
```
- [ ] **Step 1:** `FsmPartsTests`를 작성한다.
  - `VersionWatchConsumesOnce`
  - `GateRestartsDelayOnLossWhenConfigured`
  - `GateCountsDelayOnceOtherwise`
  - `GateWaitsIntervalFromTelegraph`
- [ ] **Step 2:** FAIL → 구현 → PASS.
- [ ] **Step 3:** 세 FSM에 적용한다. 실행: `UnitCombatFsmTests`, `EnemyPatternTests`, `RangedEnemyTests`, `PlayerGlitchCombatTests`, 그다음 **전체 PlayMode**.

### Task 7(선택): 강제 이동 공용 부품

**Files:**
- Create: `Units/Features/ForcedMotion.cs`(일반 C#: 남은 시간·감속·넉백 여부·`Finite` 검사)
- Modify: `GroundMovement2D.cs`, `FlyingMovement2D.cs`. 각자의 허용 조건(`CanApplyForcedMovement` / `CanReact`)과 수직 처리는 컴포넌트에 남긴다.
- Test: `Tests/EditMode/ForcedMotionTests.cs`(`KnockbackDeceleratesToZero`, `ForcedVelocityHoldsForDuration`)

- [ ] **Step 1:** 테스트 → FAIL → 구현 → PASS.
- [ ] **Step 2:** 실행: `GroundMovement2DTests`, `EnemyPatternTests`, `RangedEnemyTests`, `PlayerGlitchCombatTests`.

### Task 8: 문서 갱신과 최종 확인

- [ ] **Step 1:** `AGENTS.md`(로컬)의 코드 구조 표와 원거리·패턴 적 절에 새 부품을 적는다. `Docs/PrototypeValidation.md`에 실행 결과를 남긴다.
- [ ] **Step 2:** 전체 EditMode·PlayMode를 실행하고 Task 0의 기준 숫자와 비교한다. 새 테스트 수만큼만 늘어야 한다.
- [ ] **Step 3:** `git status`로 `.prefab/.unity/.asset` 변경이 없는지 확인한다. 바뀐 것은 `.cs`, 새 `.meta`, 문서뿐이어야 한다.

## 5. 위험

| 위험 | 영향 | 대책 |
|---|---|---|
| 계열별 미세 규칙(시야, 맞힘 기록, 동률, 방향)이 몰래 바뀜 | 적이 더 세지거나 약해짐. 테스트가 못 잡을 수 있음 | Task 0 특성 테스트를 먼저 작성하고, 규칙을 옵션 값으로 보존한다 |
| Tick 안 순서 변화(Task 4·6) | 예고·간격 타이밍이 어긋남 | 줄 단위로 옮기고 Review Focus 4 테스트를 둔다. 새 로직을 섞지 않는다 |
| GUID·직렬화 깨짐 | 프리팹에 Missing Script, 값 초기화 | MonoBehaviour·SO 파일은 이동하지 않는다. `UnitScriptGuidsAreStable`, 단계마다 `git status` |
| 테스트가 기대는 이름(상태 클래스 이름, FQN, 필드 문자열) | 컴파일·테스트 실패 | Global Constraints 목록을 유지한다 |
| 무거운 전체 실행(PlayMode 460여 개) | 시간 소요, Editor 필요, 게임 중이면 렉 | 전체 실행은 Task 0·3·6·8에서만 하고, 실행 전에 알린다. 나머지는 클래스 단위 |
| 다른 세션과 같은 파일을 동시에 편집 | 덮어쓰기 | 시작 전에 연결된 세션 상태를 확인한다. 이 작업 중에는 `Units/` 아래를 다른 세션에 맡기지 않는다 |
| 졸업 일정 대비 범위 과다 | 미완성 리팩토링이 남음 | 각 Task가 따로 끝나는 단위다. Task 0~3만 해도 중복의 대부분이 사라진다 |

## 6. 사용자가 정할 것

- **D1. 일방통행 발판과 시야.** 지금은 돼지·보스만 발판에 시야가 막힌다(보스 주석은 반대로 적혀 있음). **추천: 이번에는 현재 동작을 유지**하고, 통일은 별도 요청으로 한다. 통일한다면 "모두 발판 너머를 본다"가 다른 계열과 맞는다.
- **D2. 세 적을 담은 FSM 에셋.** A안(추천): 클래스 하나를 유지하고 내부만 나눈다(Task 4). 에셋 이전이 없다. B안: `ShieldFsmDefinition`·`TurretFsmDefinition`·`DroneFsmDefinition`으로 나누고 에셋 4개의 `m_Script`를 바꾼다. 인스펙터는 깔끔해지지만 에셋·테스트(`EnemyPatternTests`가 `EnemyFsmDefinition`으로 로드)·`EnemyCombat2D.Settings` 타입이 모두 바뀐다.
- **D3. 순찰 돼지 포함 여부.** 돼지는 `transform.position` 기준이고 대상 종류를 설정할 수 있어서 규칙이 다르다. **추천: 제외**(시야 함수만 공유).
- **D4. 무적 중 접촉 규칙과 피해 방향.** **추천: 현재 동작 유지.** 통일하려면 기획 판단이 필요하다(방패 돌진이 무적 중 스치면 그 돌진은 끝인가).
- **D5. 범위.** **추천: Task 0~5와 8.** Task 6·7은 이득이 작아 선택으로 둔다.
- **D6. 피해 출처(AttackPower와 FSM Damage).** **추천: 그대로 둔다.**
- **D7. 진행 방식.** 단계마다 커밋할지(요청 시에만 커밋), 전체 실행을 열린 Editor에서 할지 배치 모드(Editor 닫힘)로 할지. 실행 방식은 Subagent-driven을 추천한다. Task 사이 인터페이스 의존이 크고, 실수 하나가 전투 감각을 바꾸므로 Task마다 리뷰를 거치는 편이 안전하다.

## 7. 끝난 상태의 기준

- 2절 P1~P3, P5~P7의 복사본이 공용 부품 하나로 줄었다. P4는 패턴별 파일로 나뉘었다.
- 프리팹·씬·에셋 diff가 0이다. 33개 GUID가 그대로다.
- 전체 테스트가 기준선 + 새 테스트 수만큼 통과한다(알려진 간헐 실패 제외, 결과를 그대로 보고).
- 문서(AGENTS.md, PrototypeValidation)가 새 구조를 반영한다.

## 8. 이번 범위 밖 후보

- `EnemyProjectileView`의 정적 외형을 `EnemyProjectiles` 인스턴스로 옮기기(P10).
- `EnemyBeam`을 Presentation 쪽 중립 타입으로 옮겨 순환 끊기(P5 끝).
- `PlayerUnit`(705줄) 분할.
- 적 계열별 폴더 재배치(`.meta`와 함께 이동, `BossNodeDrawerTests:61` 경로 고정 주의).

## 부록 A. 스크립트 GUID(2026-11-19 조사, `UnitScriptGuidsAreStable`의 기대값)

경로는 `Assets/_Game/Runtime/Units/` 아래다.

| 파일 | GUID | 참조 |
|---|---|---|
| Unit.cs | 81b0c66ee2653864db7e78b101c14c34 | 프리팹 13 + Guide |
| UnitDefinition.cs | ef05a0ffa6ca31840991c73a01676c28 | 에셋 16 |
| Features/UnitHealth.cs | 019b6dc34cd2c8f42b28945ec31d005f | 프리팹 14, 씬 2(26) |
| Features/UnitDamageFlash.cs | 31a8ada3cc52d1d419dc9e5613fa0079 | 프리팹 12 |
| Features/GroundMovement2D.cs | ddf16bcb54148eb4e9c1acb6040cc41c | 프리팹 10 |
| Features/FlyingMovement2D.cs | 62056523b197df3469ab4acf5c651638 | 프리팹 2 |
| Features/UnitCombat2D.cs | 0cb47eb27b42cd0498b29436de66ff4d | PatrolEnemy |
| Features/UnitVisual2D.cs | a9194990e51bac64593db1cf1ba6cf87 | PatrolEnemy |
| Features/EnemyCombat2D.cs | 31733d7a7d73a0747b0c7e8670f4d68e | 드론·방패병·포탑 |
| Features/EnemyVisual2D.cs | 3fe5f51a13af27b428ddf2d868a13183 | 드론·방패병·포탑 |
| Features/EnemyLaserVisual.cs | 2ed168041bce16d4aa4c73953fcb5408 | 드론·포탑 |
| Features/EnemyProjectiles.cs | 9941352873cc2754d9752d5510bd78e2 | 실행 중 생성 |
| Features/EnemyProjectileView.cs | fb119a01ecaa10f4ea8b6cf12f74e7ee | 실행 중 생성 |
| Features/RangedCombat2D.cs | 10f2d355f026bac46ac24b1ee21baf2c | 원거리 7 |
| Features/RangedVisual2D.cs | 33f31ebdc8b84e74c9c5fda9e30d39a1 | 원거리 7 |
| Features/ShieldSoldierVisual.cs | d50482c02e7a98946b53e27880f4d503 | ShieldSoldier |
| Features/SurveillanceTurretVisual.cs | c95b8b2dfd8f5f1479c69ccd172c68c5 | SurveillanceTurret |
| Features/TrainingDummyVisual.cs | 56a890ef18ab49f3aca754da5d67548b | TrainingDummy |
| Fsm/FsmDefinition.cs | 161b88ed9a86b364c99a0b561a5864b5 | (추상) |
| Fsm/GroundUnitFsmDefinition.cs | 83ae2da28481fe547896970bfe0705c6 | 에셋 1 |
| Fsm/EnemyFsmDefinition.cs | ff52aceb3cc1ddb409cb2c91d72b1438 | 에셋 4 |
| Fsm/RangedFsmDefinition.cs | 00b748729d47f034abf6ef0abf43b2fc | 에셋 7 |
| Bosses/BossCombat2D.cs | cbdd65698940129448b9ec5fdb2c7c5b | TestBoss |
| Bosses/BossVisual2D.cs | 0a7f5488abc3bc845ba2d3cd0adf7d9f | TestBoss |
| Bosses/BossDebugLabel.cs | 4e2e2ce50be4c884bb0ac264d8103092 | TestBoss |
| Bosses/BossFsmDefinition.cs | 6e81ed436318f9e47940951a15ebdfe9 | TestBossFsm |
| Bosses/Patterns/BossPatternDefinition.cs | beb079b98fc85c644b9594a2ec8352f8 | (추상) |
| Bosses/Patterns/BossChargePattern.cs | 4cbc38287d7d0f54da0381a5d12e0590 | TestBossCharge |
| Bosses/Patterns/BossLeapSlamPattern.cs | 3b777337d6a1e0546b32d697980b36f7 | TestBossLeapSlam |
| Bosses/Patterns/BossMeleeAreaPattern.cs | 4ae5418c588eeb84a853e48972b6e111 | TestBossMelee |
| Bosses/Patterns/BossRepositionPattern.cs | cfb8cd1da22865c4fbf6334219eec358 | TestBossBackstep |
| Bosses/Patterns/BossSummonPattern.cs | e631fbf4e88a7c84095e0f6e18c5f132 | TestBossSummon |
| Bosses/Selection/BossPatternSelector.cs | 427131ad6cc2e2d4199972c2b5b6f4e9 | TestBossSelector |

`TestBossSelector.asset`의 `[SerializeReference]` 문자열은 `ns: ActionPlatformer.Units.Bosses, asm: ActionPlatformer.Runtime`이다. 클래스는 BossSequenceBranch, BossSelectorBranch, BossWeightedBranch, BossDistanceCondition, BossPlayerStateCondition, BossPhaseCondition, BossPatternLeaf다. 이름·네임스페이스·어셈블리를 바꾸지 않는다.
