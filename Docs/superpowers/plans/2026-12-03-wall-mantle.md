# 벽 끝 올라서기·내려서기 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 벽을 타다 위 끝에서 위를 누르면 0.2초 동안 모서리를 넘어 윗면에 서고, 아래 끝에서 아래를 누르면 벽을 놓는다.

**Architecture:** `PlayerCling`에 "넘어가는 중" 단계(시작 → 모서리 위 → 윗면 위 도착, 두 구간)를 두고 물리 단계마다 `CharacterMotor2D.Glide`로 길을 따라간다. 도착한 다음 단계에 `PlayerUnit`이 놓는다. 아래 끝은 더 못 내려간 단계에 놓기만 한다.

**Tech Stack:** Unity 6000.3.23f1, Physics2D, NUnit PlayMode.

**Spec:** `Docs/superpowers/specs/2026-12-03-wall-mantle-design.md`

## Global Constraints

- 올라서기 시간 `GrabTuning.wallMantleTime` 0.2(에셋 `Data/GrabTuning.asset`·코드 기본값 모두).
- 벽만(천장 끝 없음). 끝 여유는 `GlitchTuning.Clearance` 0.15 그대로. 이동 속도·벽 점프·천장 떨어지기 그대로.
- 넘어가는 중 이동·점프·공격·글리치·잡기 입력은 버린다(예약 없음). 매달림을 푸는 기존 경로(피격·사망·조작 잠금·비활성화·구역 이동)는 넘어가기도 끊는다.
- 커밋은 사용자가 요청할 때만.

## Review Focus

1. 윗면 위가 막힌 벽(공간 1.6 미만): 올라서지 않고 지금처럼 멈춘다 → Task 2 `NoClimbWhenThereIsNoRoomOnTop`.
2. 튀어나온 지형 밑에서 멈춘 경우(면의 끝이 아님): 올라서지 않는다 → Task 2 `NoClimbBelowALedge`.
3. 넘어가는 중 매달림 판정(`Check`·`Refresh`)이 몸 옆 면이 없다고 놓아 버리면 안 된다 → Task 2 `HoldingUpAtTheTopClimbsOntoIt`(도착까지 매 단계 붙어 있음).
4. 넘어가는 중 Space·공격 입력이 벽 점프·놓기로 새면 안 된다 → Task 2 `InputsDuringTheClimbAreDropped`.
5. 공중에 떠 있는 벽의 아래 끝: 놓고 떨어진다 → Task 1 `HoldingDownAtTheEndOfAFloatingWallDropsOff`.

---

### Task 1: 아래 끝에서 놓기

**Files:**
- Modify: `Assets/_Game/Runtime/Player/PlayerUnit.cs` (`CrawlAlongSurface`)
- Test: `Assets/_Game/Tests/PlayMode/SurfaceTeleportTests.cs`, `Assets/_Game/Tests/PlayMode/TileSurfaceTests.cs`

**Interfaces:**
- Produces: `CrawlAlongSurface`이 벽(천장 아님)에서 `verticalInput < -.5f`이고 `Crawl` 뒤 `Cling.LastMove == 0f`면 `LetGoOfSurface()`.

- [ ] **Step 1: 실패하는 테스트**
  - `SurfaceTeleportTests.HoldingDownAtTheBottomStepsOffOntoTheFloor`: `HangOnLowerWall()`, 아래를 누른 채 최대 60단계 → `Cling.IsClinging == false`, `player.IsGrounded == true`, 몸 아래 끝 `== FloorTop`(±.05).
  - `SurfaceTeleportTests.HoldingDownAtTheEndOfAFloatingWallDropsOff`: `Arena(false)`, 떠 있는 벽 `Block((6,228),(1,3))`(226.5~229.5)에 `Shift((WallX-.3f, 228f))`로 붙기, 아래를 누른 채 최대 60단계 → `IsClinging == false`이고 그 뒤 10단계 안에 몸 아래 끝 < 226.5(떨어짐).
  - 기존 테스트 정리(Ruling): `AShortBoxFaceStillHolds`·`AShortTileFaceStillHolds`는 이제 끝에서 누르는 방향이 올라서기·놓기라 입력 없이 15단계 매달려 있는지만 본다.
- [ ] **Step 2: 실행해 실패 확인** — PlayMode `SurfaceTeleportTests`: 새 두 테스트가 "여전히 붙어 있음"으로 실패.
- [ ] **Step 3: 구현** (Interfaces대로).
- [ ] **Step 4: 실행해 통과 확인** — `SurfaceTeleportTests|TileSurfaceTests` 전부 통과.

### Task 2: 위 끝에서 넘어가 올라서기

**Files:**
- Modify: `Assets/_Game/Runtime/Player/PlayerCling.cs`, `Assets/_Game/Runtime/Player/PlayerUnit.cs`, `Assets/_Game/Runtime/Player/GrabTuning.cs`, `Assets/_Game/Data/GrabTuning.asset`, `Assets/_Game/Runtime/Player/CharacterMotor2D.cs`(`FootY` 공개 읽기 `LowestY`)
- Test: `Assets/_Game/Tests/PlayMode/SurfaceTeleportTests.cs`, `Assets/_Game/Tests/PlayMode/TileSurfaceTests.cs`

**Interfaces:**
- Consumes: Task 1의 `CrawlAlongSurface` 분기.
- Produces:
  - `GrabTuning.WallMantleTime`(float, 기본 0.2, `Min(0.01)`).
  - `CharacterMotor2D.LowestY`(float, 몸 전체 가장 낮은 점 = 지금 `FootY()`).
  - `PlayerCling.IsMantling`(bool), `PlayerCling.TryMantle(CapsuleCollider2D body, float gap, float duration, int obstacleMask) : bool`, `PlayerCling.StepMantle(float deltaTime) : bool`(이미 도착해 있으면 true, 아니면 시간을 보태 길 위 다음 점으로 `Glide`하고 false; `LastStep`=이번 이동, `LastMove`=이동 길이(양수, 오르기 그림용)). `End()`가 넘어가기를 지운다. `Check`·`Refresh`는 넘어가는 중이면 아무것도 안 한다.
  - `TryMantle` 조건: 벽, `FaceCover`로 지금 몸 범위를 덮는 이어진 구간의 위 끝 `top`에 대해 몸 위 끝 ≥ `top − gap − .02`; 도착 자리 = 몸 가운데 x가 면 줄에서 벽 쪽으로 (몸 반폭 + .05), 몸 가장 낮은 점이 `top + .02`; 모서리 자리 = 지금 x, 도착과 같은 높이; 두 자리 모두 `GlitchUtility.SpaceFree`; 도착 자리 몸 가운데 x에서 `top + .1`부터 아래로 .2 레이(장애물 마스크)가 법선 y > .9, `|hit.y − top| < .03`인 지형에 닿을 것. 맞으면 상태 시작(시간 0) 후 true.
  - `PlayerUnit`: `CrawlAlongSurface`이 `Cling.IsMantling`이면 `StepMantle(fixedDeltaTime)`만 하고, true면 `LetGoOfSurface()` + `Motor.RefreshContacts()`. 아니면 Crawl 뒤 벽에서 `verticalInput > .5f`이고 `LastMove == 0f`이면 `TryMantle(..., grabTuning.WallMantleTime, ...)`, 시작되면 `facing = -Sign(Cling.Normal.x)`. `StepPhysics`의 `Cling?.Check` 바로 뒤에서 넘어가는 중이면 `pendingDrop, pendingWallJump, pendingAttack, pendingGlitch, bufferedGlitch, pendingSurface, pendingThrow, pendingGrab, strongBuffered`를 false로.

- [ ] **Step 1: 실패하는 테스트**
  - `SurfaceTeleportTests.HoldingUpAtTheTopClimbsOntoIt`: 뚜껑 없는 `HangOnLowerWall(lid: false)`, 위를 누른 채 최대 100단계 동안 기록 — 넘어가기 시작(`IsMantling`) 뒤 도착까지 매 단계 `IsClinging == true`이고 몸 가운데가 이전 단계보다 움직임; 넘어가기 시간(시작~놓기) 0.15~0.3초; 끝나면 `IsClinging == false`, `IsGrounded == true`, 몸 가장 낮은 점 == 225.5(±.05), `PlayerCenter.x > 5.5`(윗면 위), `player.Facing == 1`.
  - `SurfaceTeleportTests.NoClimbWhenThereIsNoRoomOnTop`: 뚜껑 `Block((6,226.5),(1,1))`(윗면 위 공간 .5), 위 1초 → 여전히 붙음, `IsMantling == false`, 몸 가운데 == `225.5 − HalfHeight − Clearance`(±.05).
  - `SurfaceTeleportTests.NoClimbBelowALedge`: 튀어나온 `Block((5,224.5),(1,.5))`, 위 1초 → 붙음, 넘어가기 없음.
  - `SurfaceTeleportTests.TheHeldEnemyClimbsUpWithHer`: 들고 붙은 `ClingToWall()`에서 뚜껑 없이(ClingArena의 뚜껑은 아래 Ruling) 위로 → 놓은 뒤 `CarriedAt.y > 225.5`.
  - `SurfaceTeleportTests.AHitDuringTheClimbLetsGo`: 넘어가기 시작한 단계에 위치 있는 피해 → 다음 단계 `IsClinging == false`, `IsMantling == false`.
  - `SurfaceTeleportTests.InputsDuringTheClimbAreDropped`: 넘어가기 시작 직후 `JumpPressed` → 끝까지 넘어가 윗면에 섬, 벽 점프(`IsWallKicking`) 없음.
  - `GrabTuning` 값: `SlidingDownAWallIsTwiceTheClimb`와 같은 방식으로 에셋·코드 기본값 `WallMantleTime == .2f`.
  - 타일: `TileSurfaceTests.ClimbingOntoATileWallTop` — 벽 `Paint(one,6,6,0,3)`, 위 1초 → 윗면(304)에 섬.
  - 기존 테스트 정리(Ruling): 위 끝까지 오르는 기존 테스트(`CrawlStopsAtTheFaceEnd`·`CrawlCrossesStackedBoxes`·`CrawlingCrossesWhereTheTileTypeChanges`·`TheTypeChangesWhenANewTileFirstTouches`·`CrawlCrossesFromTilesOntoABox` 등)는 벽 위에 뚜껑(공간 < 1.6)을 둬 지금 의도(멈춤·건너감)를 그대로 본다: `ClingArena`·`HangOnLowerWall`(기본 뚜껑 있음)·타일 `HangOnTwoTypeWall`(뚜껑 줄 y 10)·`CrawlCrossesFromTilesOntoABox`(뚜껑).
- [ ] **Step 2: 실행해 실패 확인** — 새 올라서기 테스트가 컴파일 오류(`IsMantling`·`WallMantleTime` 없음).
- [ ] **Step 3: 구현** (Interfaces대로).
- [ ] **Step 4: 실행해 통과 확인** — `SurfaceTeleportTests|TileSurfaceTests|GrabTests|PlayerVisualTests` 통과, 이어서 전체 PlayMode.

### Task 3: TuningLab 확인·기록

- [ ] **Step 1:** Play Mode TuningLab x 63 기둥(위 끝 y 10, 위 비어 있음) 왼면에 붙어 위 누름 → 윗면(10)에 서는지, 넘어가는 시간, 그리고 아래 끝(바닥 y 0)에서 아래 누름 → 바닥에 서는지 기록 `Library/PrototypeValidation/WallMantle/`(로그·캡처). 끝나면 `runInBackground` 되돌리고 `SaveAssets` 금지.
- [ ] **Step 2:** AGENTS.md에 새 절. 커밋 전.
