# 벽·천장 이동 이어짐과 닿은 색 갱신 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 벽·천장에 붙어 움직일 때 타일 색 경계와 상자 이음매를 넘어 이어지고, 순간이동 대상 색이 "새로 닿기 시작한 색"으로 갱신되게 한다.

**Architecture:** 붙을 때 정한 구간(`span`) 대신, 단계마다 면 줄 바로 너머를 조회해 덮인 구간들(`FaceCover`)을 이어 붙여 이동 범위를 정한다. 같은 구간들에서 몸과 겹치는 색을 모아 일반 C# 규칙(`TouchedGroup`)이 저장 색을 갱신하고, `PlayerCling.Group`이 그 값을 돌려준다(`PlayerUnit.StandingGroup`은 그대로).

**Tech Stack:** Unity 6000.3.23f1, Physics2D, Tilemap, NUnit(EditMode/PlayMode, Unity Test Framework 1.6).

**Spec:** `Docs/superpowers/specs/2026-12-03-wall-crawl-continuity-design.md`

## Global Constraints

- 끝 여유는 지금과 같은 `GlitchTuning.Clearance`(0.15): 진짜 면 끝에서 몸 끝이 0.15 앞에서 멈춘다.
- 겨누기·도착 규칙(`SurfaceUtility`)과 이동 속도(7.5/내려가기 15), 벽 점프·떨어지기, `Glide` 이동은 바꾸지 않는다.
- 모서리를 돌아 다른 면으로 넘어가지 않는다.
- 덮는 지형에서 제외: 트리거, 일방통행(`!UnitPhysics2D.IsSolid`), 닫힌 문(`IGlitchBarrier.BlocksGlitch(collider)`), 회전 0.1° 초과.
- 타일 칸은 플레이어 쪽 이웃 칸이 비어 있을 때만 덮는다(드러난 옆면, `SurfaceUtility.Run`과 같은 규칙). 상자는 범위 전체.
- 공유 에셋·Tuning에 실행 상태를 쓰지 않는다. 커밋은 사용자가 요청할 때만(이 계획의 단계에 커밋 없음).

## Review Focus

1. 벽 옆으로 튀어나온 타일 밑: 겉보기 벽은 이어져도 그 앞에서 0.15 남기고 멈춰야 한다 → Task 2 `TileCrawlStopsUnderATileStickingOut`.
2. 0.05만 떨어진 두 벽: 이어 붙지 않고 첫 벽 끝에서 멈춰야 한다 → Task 2 `CrawlStopsAtAGapBetweenWalls`.
3. 벽 위에 맞붙은 일방통행 발판: 벽으로 치지 않는다 → Task 2 `CrawlDoesNotRideAOneWayPlatform`.
4. 벽 위에 맞붙은 닫힌 문: 벽으로 치지 않는다 → Task 2 `CrawlDoesNotRideAClosedGate`.
5. 매달린 벽이 사라짐: 놓아야 한다(처음 붙은 충돌체가 아니라 지금 몸 옆 기준) → Task 2 `RemovingTheWallBesideHerLetsGo`.

---

### Task 1: 닿은 색 규칙 `TouchedGroup`

**Files:**
- Create: `Assets/_Game/Runtime/Player/TouchedGroup.cs`
- Test: `Assets/_Game/Tests/EditMode/TouchedGroupTests.cs` (namespace `ActionPlatformer.Tests`)

**Interfaces:**
- Produces:
  - `public struct GroupTouch { public int Group; public float FromLead; public float FromCenter; }` — 몸과 겹치는 덮인 구간 하나의 색과, 움직이는 쪽 끝·몸 가운데에서 그 구간까지의 거리(안에 있으면 0).
  - `public sealed class TouchedGroup { public int Current { get; } public void Begin(int group, IReadOnlyList<GroupTouch> touches); public void Update(IReadOnlyList<GroupTouch> touches); }` (namespace `ActionPlatformer.Player`, 일반 C#)
- 규칙: `Begin`은 `Current = group`, 닿은 색 집합 기록. `Update`: 직전 집합에 없던 색이 있으면 그중 `FromLead`가 가장 작은 색(같으면 앞의 것) → `Current`. 새 색이 없고 `Current`가 이번에 닿지 않으면, 닿은 것 중 `FromCenter`가 가장 작은 색. 닿은 것이 없으면 그대로. 끝에 직전 집합 = 이번 색들. 같은 색이 여러 번 와도 된다.

- [ ] **Step 1: 실패하는 테스트 작성** — `TouchedGroupTests`(`[Test]`, 헬퍼 `static GroupTouch T(int g, float lead, float center)`):
  - `ANewlyTouchedGroupTakesOver`: `Begin(1, [T(1,0,0)])`, `Update([T(1,1.6f,0), T(2,0,.5f)])` → `Current == 2`.
  - `StraddlingWithoutANewTouchKeepsTheGroup`: `Begin(2, [T(1,0,.5f), T(2,0,.5f)])`, `Update` 같은 목록 5번 → 매번 `Current == 2`.
  - `TwoNewGroupsTheLeadingOneWins`: `Begin(1, [T(1,0,0)])`, `Update([T(1,1,0), T(2,.4f,.4f), T(3,.1f,.9f)])` → `3`.
  - `LosingTheStoredGroupTakesTheNearestToTheCenter`: `Begin(1, [T(1,0,0), T(2,0,0), T(3,0,0)])`, `Update([T(3,0,.5f), T(2,.2f,.1f)])` → `2`.
  - `NothingTouchedKeepsTheGroup`: `Begin(3, [T(3,0,0)])`, `Update([])` → `3`.
  - `AReturningGroupCountsAsNew`: `Begin(1,[T(1,0,0)])`; `Update([T(1,1,0),T(2,0,.5f)])` → 2; `Update([T(2,0,0)])` → 2; `Update([T(2,1,0),T(1,0,.5f)])` → 1.
- [ ] **Step 2: 실행해 실패 확인** — 열린 Editor(Unity MCP RunCommand, `TestRunnerApi` EditMode, `groupNames = ^ActionPlatformer\.Tests\.TouchedGroupTests\.`). 기대: 컴파일 오류 `TouchedGroup`/`GroupTouch` 없음.
- [ ] **Step 3: `TouchedGroup` 구현** (위 규칙, 집합은 재사용하는 `HashSet<int>`).
- [ ] **Step 4: 실행해 통과 확인** — 같은 필터, 6/6.

### Task 2: 면 덮임 `FaceCover`와 `PlayerCling` 연결

**Files:**
- Create: `Assets/_Game/Runtime/Player/FaceCover.cs`
- Modify: `Assets/_Game/Runtime/Player/PlayerCling.cs` (Begin/Crawl/Check/Group/Surface, `span` 제거)
- Modify: `Assets/_Game/Runtime/Player/PlayerUnit.cs` (`Cling.Begin`·`Cling.Check` 호출 인자)
- Test: `Assets/_Game/Tests/PlayMode/TileSurfaceTests.cs`, `Assets/_Game/Tests/PlayMode/SurfaceTeleportTests.cs`

**Interfaces:**
- Consumes: Task 1의 `GroupTouch`, `TouchedGroup`.
- Produces:
  - `public struct FaceSegment { public float Min, Max; public int Group; public Collider2D Collider; }` — 면 줄을 따라 덮인 구간(벽: y, 천장: x).
  - `public static class FaceCover` (namespace `ActionPlatformer.Player`):
    - `public static void Gather(Vector2 normal, float line, float from, float to, int mask, List<Collider2D> overlaps, List<FaceSegment> segments)` — `normal`은 `Cling.Normal`(±x 벽, `Vector2.down` 천장), `line`은 면 좌표(벽 x, 천장 y). 줄 너머 0.02~0.06 두께로 `[from, to]`를 `OverlapBox`해 Global Constraints의 제외 규칙으로 거른 뒤 구간을 채운다(`segments`는 비우고 채움). 타일맵(`GetComponent<Tilemap>()`이 있는 충돌체): 줄 너머 칸 열을 `[from, to]` 안에서 훑어, 칸이 있고 플레이어 쪽 이웃(`cell + normal 방향`)이 비었으면 칸 범위·`SurfaceUtility.TileGroup` 색. 그 밖(상자 등): 충돌체 범위, `TerrainLink.GroupOf`.
    - `public static bool Joined(List<FaceSegment> segments, float lo, float hi, out float min, out float max)` — 구간들을 1e-3 이하 틈은 이어서 합쳤을 때 `[lo, hi]`를 하나로 덮으면 true, `min/max`는 그 이어진 구간의 양끝.
  - `PlayerCling.Begin(SurfaceAim face, CapsuleCollider2D body, int obstacleMask)` — 면 줄 저장(벽 `Normal.x<0` → `face.Span.min.x`, `>0` → `max.x`, 천장 → `face.Span.min.y`), 지금 몸 범위로 `Gather` 후 `touched.Begin(face.Group, …)`.
  - `PlayerCling.Check(CapsuleCollider2D body, int obstacleMask)` — 몸 범위(여유 없이)가 `Joined`가 아니면 `End()`.
  - `PlayerCling.Group` → `touched.Current`. `Surface` → 몸 가운데에 가장 가까운 덮인 구간의 충돌체.
  - `Crawl`: 몸 범위 ± (반 + `gap` + |step| + 0.5)를 `Gather`, 지금 몸 범위가 `Joined`여야 움직이고 목표를 `[min + 반 + gap, max − 반 − gap]`로 제한(나머지·`SpaceFree`·`Glide`·`LastMove/LastStep`은 그대로). 움직였든 아니든 마지막에 그 단계의 몸 범위(움직였으면 목표 위치)와 겹치는(끝점만 맞닿음 제외) 구간들로 `GroupTouch` 목록을 만들어 `touched.Update`. `FromLead`는 움직인 쪽 몸 끝에서, 안 움직였으면 몸 가운데에서.
  - 호출: `PlayerUnit` 357행 근처 `Cling.Begin(aim, GetComponent<CapsuleCollider2D>(), mask)`, 831행 `Cling?.Check(GetComponent<CapsuleCollider2D>(), mask)`, `mask = glitchTuning != null ? glitchTuning.ObstacleMask : 1`.

- [ ] **Step 1: 실패하는 테스트 작성**
  - `TileSurfaceTests`: `CrawlingStopsWhereTheTileTypeChanges`를 지우고 다음을 추가(바닥 `Paint(one,-5,14,-1,-1)`, 벽 `Paint(one,6,6,0,3)`+`Paint(two,6,6,4,8)`, `Spawn(0)`, `Shift(W(5.9f,2f))`로 붙기, `half` = 캡슐 반높이, 판정 경계 `top = body.bounds.max.y`, `bottom = min.y`, ε = 1e-3):
    - `CrawlingCrossesWhereTheTileTypeChanges`: 위 1초 → `PlayerCenter.y == 309 - half - Gap`(±.05), `Cling.Group == 2`.
    - `TheTypeChangesWhenANewTileFirstTouches`: 위로 한 단계씩(`Step`) 최대 100번, 매 단계 `Group == (top > 304+ε ? 2 : 1)`, 2가 되면 멈춤; 정지 10단계 → `Group == 2`; 위 1초로 끝까지; 아래로 한 단계씩 최대 100번, 매 단계 `Group == (bottom < 304−ε ? 1 : 2)`.
    - `TheTeleportFollowsTheTouchedType`: 추가로 `Paint(two,1,3,6,6)`. 붙은 직후 `Aim(W(2.5f,7.3f))` → `GlitchPreview.Visible == false`. 위로 올라 `Group == 2`가 되면 멈추고 같은 조준 → `Visible && CanExecute`.
    - `CeilingCrawlCrossesTileTypes`: 천장 `Paint(one,-2,1,5,5)`+`Paint(two,2,6,5,5)`, `Shift(W(-.5f,4.6f))`, `Cling.Normal == Vector2.down`, 오른쪽 1초 → `PlayerCenter.x == 7 - halfX - Gap`(±.05), `Group == 2`.
    - `TileCrawlStopsUnderATileStickingOut`: 벽 `Paint(one,6,6,0,8)`+`Paint(one,5,5,5,5)`, 위 1초 → `top == 305 - Gap`(±.05), `Group == 1`.
  - `SurfaceTeleportTests`(`Arena(false)`, 아래 벽 `Block((6,223),(1,5))`, `Shift((WallX-.3f, 223f))` 후 `Step`, 붙음 확인):
    - `CrawlCrossesStackedBoxes`: 위 상자 `Link(Block((6,227),(1,3)), 2)` → 위 1초 → `PlayerCenter.y == 228.5 - HalfHeight - Clearance`(±.05), `Group == 2`.
    - `CrawlStopsAtAGapBetweenWalls`: 위 상자 `Block((6,227.05f),(1,3))` → `PlayerCenter.y == 225.5 - HalfHeight - Clearance`(±.05).
    - `CrawlDoesNotRideAOneWayPlatform`: 위 상자 `Block((6,227),(1,3), oneWay: true)` → 같은 225.5 기준 정지.
    - `CrawlDoesNotRideAClosedGate`: 위 상자 `Block((6,227),(1,3))`에 `AddComponent<Barrier>()` → 같은 정지.
    - `RemovingTheWallBesideHerLetsGo`: 아래 상자를 `SetActive(false)` → `Step` 2번 → `AssertReleased()`.
    - `ABoxChangingColourChangesTheGroup`: 붙은 뒤 아래 상자에 `Link(…, 3)` → `Step` 2번 → `Group == 3`(상자 색 실시간 반영 유지).
- [ ] **Step 2: 실행해 실패 확인** — PlayMode `groupNames = ^ActionPlatformer\.Tests\.(TileSurfaceTests|SurfaceTeleportTests)\.`. 기대 실패: 색 경계·상자 이음매에서 멈춤(`CrawlingCrosses…`, `TheTypeChanges…`, `TheTeleportFollows…`, `CeilingCrawlCrosses…`, `CrawlCrossesStackedBoxes`). 나머지 새 테스트(멈춤·놓기)는 지금도 통과할 수 있다(Review Focus 보호용).
- [ ] **Step 3: `FaceCover` 구현, `PlayerCling`·`PlayerUnit` 변경** (Interfaces대로).
- [ ] **Step 4: 실행해 통과 확인** — 같은 필터 전부 통과, 이어서 `GrabTests|PlayerVisualTests|TuningLabTests|BlinkHazardTests|GlitchBlockZoneTests|PlayerGlitchCombatTests` 통과(실제 시간 제한 테스트가 느린 Editor에서 떨어지면 그 클래스만 다시 실행).

### Task 3: 게임 확인과 기록

**Files:**
- Modify: `AGENTS.md`(로컬, Git 제외)

- [ ] **Step 1: TuningLab 확인** — Play Mode에서 노랑(아래)·하늘색(위) 기둥 x 63의 왼면에 붙어(`Shift` 조준 (62.85, 1.5), 시작 (58, 0.9)) 위로 끝까지: 몸 위 끝이 10 − 0.15에서 멈추고, 머리가 y 4를 넘는 단계에 색 3 → 1. 그 상태에서 하늘색 발판(x 66~74, y 8) 겨누기 가능 확인. 기록 `Library/PrototypeValidation/WallSlide/cross_log.txt`, 캡처 1장. 끝나면 `Application.runInBackground=false`, `PlayerSettings.runInBackground=false`(`SaveAssets` 호출 금지), `git status`로 ProjectSettings 내용 변화 없음 확인.
- [ ] **Step 2: AGENTS.md** — '벽·천장 이동 부드럽게' 절 뒤에 새 절: 규칙(11-30 '색 경계에서 멈춤' 대체), 파일·API, 테스트 결과, 커밋 전.
