# 잡은 채 순간이동 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 적을 잡은 채 Shift를 누르면 커서 근처의 바닥·벽·천장으로 적과 함께 이동하고, 벽·천장에서는 매달려 다시 방향을 정해 던진다.

**Architecture:** 면 찾기는 정적 `SurfaceUtility`, 이동·쿨타임·연출은 기존 `PlayerGlitch`에 면 경로를 더하고, 매달린 상태는 일반 C# `PlayerCling`이 `CharacterMotor2D.Hold/Release`로 만든다. 든 적은 기존 `PlayerGrab.Carry`가 따라온다.

**Tech Stack:** Unity 6000.3.23f1, URP 2D, Input System 1.20, NUnit(Test Framework 1.6)

**Spec:** https://glitch-play.genial-loach-0094.chatgpt.site/new-features 4장 "적을 잡고 순간이동": "적을 잡은 채 연결된 바닥·벽·천장의 원하는 지점을 겨누고 Shift를 누르세요. 둘이 함께 도착하고, 그 자리에서 다시 방향을 정해 던질 수 있습니다." + 아래 '결정'

**Depends on:** 커밋 `b4ef8e65`(잡기·던지기)

## 결정

사용자 결정(2026-11-29):
- **모든 바닥·벽·천장**으로 이동할 수 있다(아래에서 통과되는 발판 밑면은 제외). 연습장처럼 표시한 면만 쓰지 않는다.
- 벽·천장에 도착하면 **붙어 있기만** 한다(면을 따라 움직이지 않음). Space로 떨어진다.
- 순간이동하면 **잡기 시간이 다시 3초**다.
- 붙은 채 던지거나 내려놓아도 **계속 붙어 있다**. Space를 누르거나 맞을 때까지.

계획에서 정한 기본값:
- 대상 면: 회전하지 않은 `BoxCollider2D` 지형. 일방통행 발판은 **윗면만**, 닫힌 구역 문(`IGlitchBarrier`)의 면은 제외.
- 조준: 커서에서 **1.5** 안의 가장 가까운 면(도착할 수 있는 면 우선). 도착 지점은 커서를 그 면의 길이 안(몸 절반 여유)으로 맞춘 곳. 근처에 면이 없으면 아무 표시도 없고 Shift도 아무 일 없음.
- 거리(글리치 최대 거리 12, 플레이어 → 도착 지점)·화면 밖·닫힌 문 너머·도착 공간·쿨타임·영역 즉사 규칙은 기존 글리치와 같다. 경로의 지형은 통과한다. 표시는 기존 글리치 마커(가능/불가)와 HUD 문구를 쓴다.
- 바닥 도착은 그냥 선다. 벽 도착은 벽 바깥쪽을 바라본다. 천장에 붙은 동안 든 적은 **아래쪽**(0.7, -0.9)에 든다.
- 붙은 동안: 좌우 이동 입력 무시, Space는 **떨어지기**(점프·코요테 점프 없음). 빈손일 때 공격·적 글리치는 붙기를 풀고 평소처럼 실행, 방어막과 F(다시 잡기)는 붙은 채 가능.
- **모든 피격(약한 탄 포함)**·사망·컷신·구역 이동·비활성화·잠복은 붙기를 푼다.
- 순간이동은 콤보 유지 시간 갱신, 포탑 감시 초기화(`RepositionVersion`), 글리치 줄기 효과·효과음 재사용. 새 그림 없음(붙은 자세는 낙하 자세). 게임패드 제외.
- 적 없이 면으로 이동하는 기능은 없다(기획서 "적을 잡은 채").

## Global Constraints

- 기존 수치(Player/Glitch/Combat/Shield/StrongStrike/Grab Tuning의 기존 값, 적 FSM, 카메라)와 씬 배치는 바꾸지 않는다. 새 수치는 `Data/GrabTuning.asset`(`surfaceAimRadius` 1.5)에만 더한다.
- `Unit`·`FsmRuntime`은 바꾸지 않는다. 공유 에셋에 실행 상태를 쓰지 않는다. Animation Event 금지.
- 붙은 상태는 `CharacterMotor2D.Hold/Release`를 쓴다(잠복·구역 이동과 겹치지 않게 반드시 먼저 푼다).
- 조작 안내 글자는 게임 글꼴(Galmuri)에 이미 있는 글자만: 행 이름 "잡은 채 면 이동".
- 커밋은 사용자가 요청할 때만. 테스트는 창 없는 배치(사용자가 게임 중이면 낮은 우선순위).

## Review Focus

- 붙은 상태가 어떤 중단(피격·약한 피격·사망·컷신·구역 이동·비활성화·일시정지)에서도 플레이어를 Kinematic·정지 상태로 남기지 않는다 → Task 3.
- 붙은 채 Space를 연타하거나 벽 아래가 바닥에 닿아 있어도 점프가 나가 몸이 날아가지 않는다 → Task 3.
- 천장·벽 도착에서 든 적이 지형에 끼거나 너머로 가지 않는다(내려놓기 포함) → Task 3.
- 닫힌 문의 면이나 문 너머로는 이동할 수 없다 → Task 1·2.
- 붙은 상태에서 아래 글리치(잠복)를 해도 몸이 원래 상태로 돌아온다 → Task 3.

---

### Task 1: 커서 근처의 면 찾기

**Files:** Create `Player/SurfaceUtility.cs`; Test `PlayMode/SurfaceTeleportTests.cs`

**Interfaces — Produces:**

```csharp
public struct SurfaceAim
{
    public BoxCollider2D Surface;   // the face's collider
    public Vector2 Normal;          // up = floor, down = ceiling, ±x = wall
    public Vector2 Destination;     // player root position on that face
}

public static class SurfaceUtility
{
    // The nearest usable face within radius of the cursor; usable(aim) decides, and when none is usable the nearest
    // face is still returned (so the preview can explain why). False when no face is within radius.
    public static bool TryFind(Vector2 cursor, CapsuleCollider2D player, Vector2 root, float radius, float gap, int mask,
        System.Predicate<SurfaceAim> usable, List<Collider2D> overlaps, out SurfaceAim aim);
}
```

면은 상자의 네 변. 도착 위치: 윗면 `y = max.y + 반높이 + gap`, 밑면 `min.y - 반높이 - gap`, 옆면 `x = 면 ± (반폭 + gap)`, 면 방향 좌표는 커서를 `[min + 반몸, max - 반몸]`으로 맞춤(면이 몸보다 짧으면 가운데). 크기는 플레이어 캡슐 bounds.

- [ ] **Step 1: 실패 테스트**

```csharp
FloorTopUnderTheCursor                 // Normal up, Destination.y = top + halfHeight + gap
CeilingBottomAndBothWallSides          // 같은 상자의 밑면·왼면·오른면
CursorInsideTheTerrainTakesTheNearestFace
OneWayPlatformOnlyItsTop               // 밑면 쪽 커서 → 윗면 또는 다른 면, Normal != down
ClosedGateFacesAreNotSurfaces
DestinationStaysWithinTheFaceEnds      // 끝 근처 커서 → 면 끝에서 반폭 안쪽
NothingWithinRadius                    // false
UsableFacePreferredOverTheNearest
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**

### Task 2: 잡은 채 Shift로 이동

**Files:** Modify `PlayerGlitch.cs`, `PlayerUnit.cs`, `PlayerGrab.cs`, `GrabTuning.cs`, `Data/GrabTuning.asset`, `Flow/GameManager.OutGame.cs`; Test `SurfaceTeleportTests.cs`, `OutGameFlowTests.cs`

**Interfaces — Consumes:** `SurfaceUtility.TryFind`. **Produces:**

```csharp
// PlayerGlitch: the same range, view, gate, space and cooldown rules as enemy glitches.
public GlitchPreview PreviewSurface(Vector2 cursor, float aimRadius, double now, out SurfaceAim aim);
public bool TryExecuteSurface(Vector2 cursor, float aimRadius, double now, out SurfaceAim aim);
// PlayerGrab
public void Refresh(double now);   // the hold time starts over
// GrabTuning
public float SurfaceAimRadius { get; }   // 1.5
```

`PlayerUnit`: 들고 있으면 적 대신 면 미리보기(`GlitchPreview`), Shift 누른 순간의 커서 지점을 물리 단계에서 실행. 성공하면 `RepositionVersion`·`ExtendCombo`·반동/점프 상태 정리·`Grab.Refresh`. 영역 즉사: 출발점(이동 전)과 도착점 검사(기존 규칙). 조작 안내에 "잡은 채 면 이동" 행(글리치 키).

- [ ] **Step 1: 실패 테스트**

```csharp
ShiftWhileHoldingMovesBothToTheAimedFloor   // 플레이어 도착, 든 적이 따라옴, 여전히 잡음
SurfaceMarkerAndReasonsWhileHolding          // Visible/CanExecute, 거리 밖·화면 밖·문 너머·공간 없음의 Reason
SurfaceGlitchUsesTheGlitchCooldown
HoldTimeStartsOverAfterTheTeleport           // 2.5초 뒤 이동 → 2.7초 더 지나도 잡고 있음
EmptyHandsShiftStillTargetsEnemies           // 빈손: 기존 적 글리치 그대로
ArrivingInADomainKills
// OutGameFlowTests: 조작 안내에 "잡은 채 면 이동" 1행
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현·에셋 → Step 4: 통과**, `PlayerGlitchCombatTests`·`GrabTests` 변화 없음.

### Task 3: 벽·천장에 붙기

**Files:** Create `Player/PlayerCling.cs`; Modify `PlayerUnit.cs`, `PlayerGrab.cs`; Test `SurfaceTeleportTests.cs`

**Interfaces — Produces:**

```csharp
public sealed class PlayerCling
{
    public PlayerCling(CharacterMotor2D motor);
    public bool IsClinging { get; }
    public Vector2 Normal { get; }
    public void Begin(BoxCollider2D surface, Vector2 normal);  // Motor.Hold
    public void End();                                         // Motor.Release
    public void Check();                                       // surface gone or disabled → End
}
// PlayerGrab.Carry gains "below": carry under the player (ceiling), same safety as the side carry.
public void Carry(Vector2 center, float facing, double now, Vector2 motion = default, bool below = false);
```

도착 법선이 위가 아니면 붙기. 붙은 동안 물리 단계는 이동·점프를 건너뛴다. 피해 처리(`UpdateReactions`)·`ClearActions`에서 먼저 `End`(그 뒤 넉백). 빈손 공격·적 글리치는 실행이 확정될 때 `End` 후 실행.

- [ ] **Step 1: 실패 테스트**

```csharp
ArrivingOnAWallHangsFacingAway
ArrivingOnACeilingHangsAndCarriesBelow       // 든 적이 아래, 지형에 안 겹침
SpaceDropsWithoutJumping                     // 벽이 바닥에 닿아 있어도 상승 속도 없음, 착지
ClingStaysAfterThrowAndPutDown
MovingInputDoesNotMoveWhileClinging
AnyHitDropsIncludingLight                    // 몸이 Dynamic, 넉백 적용
LockDeathTransferAndDisableReleaseTheBody
AttackWhileEmptyHandedLetsGoThenSwings
DownGlitchFromAClingStillBurrowsAndReturns   // 취소 후 Dynamic
FloorArrivalJustStands
```

- [ ] **Step 2: 실패 확인 → Step 3: 구현 → Step 4: 통과**, `PlayerGlitchCombatTests`·`GrabTests`·`PlayerDamageResponseTests` 변화 없음.

### Task 4: 전체 확인과 문서

- [ ] 전체 EditMode·PlayMode. Expected: 새 실패 없음(기존 배치 실패 6개: BossPattern 2, Cutscene 2, OutGameFlow 2).
- [ ] 별도 검토 → 지적 사항 재현·수정.
- [ ] `Docs/PrototypeGuide.md`·`PrototypeValidation.md`·`AGENTS.md` 갱신.
- [ ] 손 확인은 사용자(TuningLab: 양쪽 벽, 위쪽 바닥 `Floor (1)`의 밑면이 천장).

## 범위 밖

연습장의 '연결된 색상 면' 표시와 면을 따라 기어 다니기, 고리·바 붙잡기, 게임패드, 전용 붙기 그림.
