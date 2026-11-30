# 포즈 편집 노드 + 무기 → 고해상도 키프레임 구현 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ComfyUI 노드 안에서 사용자가 게임 비율 막대 인형 포즈(칼, 양손 포함)를 직접 잡는다. 그 포즈를 4면도(와 선택 무기 그림)와 함께 실행하면 R×R(기본 640) RGBA 키프레임이 1장 나온다.

**Architecture:**
- 계산은 전부 `Tools/SpriteForge/spriteforge/`의 numpy 모듈에 둔다. 이 모듈들이 테스트 대상이다.
- `nodes.py`는 얇은 ComfyUI 래퍼다.
- 편집기 화면은 `web/`의 JS 확장(DOM 위젯)이다. 끌기 계산은 `web/pose_geom.js`로 떼어 Node 내장 테스트로 시험한다.
- 새 워크플로는 기존 Qwen-Image-Edit 체인을 그대로 쓰고, 64px 경로 대신 고해상도 마무리 노드로 끝난다.

**Tech Stack:**
- Python 3.13(ComfyUI .venv): numpy, Pillow, scipy, pytest
- ComfyUI 0.34.6, 프런트엔드 1.49.6
  - JS 확장(`WEB_DIRECTORY`, `app.registerExtension`, `node.addDOMWidget`)
  - `PromptServer.instance.routes`(aiohttp)
- Node.js 26(`node --test`, 의존성 없음)

**Spec:** `Docs/superpowers/specs/2026-11-20-game-pose-hires-keyframes-design.md`

모든 경로는 따로 적지 않으면 `Tools/SpriteForge/` 기준이다.

## Global Constraints

- **Python 테스트**(저장소 루트에서): `"$LOCALAPPDATA/Comfy-Desktop/ComfyUI-Installs/ComfyUI/ComfyUI/.venv/Scripts/python.exe" -m pytest Tools/SpriteForge -q`
  - 아래에서는 이 파이썬을 `$PY`라고 쓴다.
  - 시작 기준은 **149 passed**다.
  - 작업 트리의 `Library/SpriteForge/venv`에는 scipy가 없어서 쓰지 않는다.
- **JS 테스트**(저장소 루트에서): `node --test Tools/SpriteForge/tests_js/`
- `spriteforge/`는 torch, folder_paths, server를 import하지 않는다. `nodes.py`만 이것들에 의존한다.
- 다음의 결과를 바꾸지 않는다. 기존 테스트는 고치지 않고 통과해야 한다.
  - 기존 6.5등신 세트(`data/poses.json`)
  - 포즈 가이드 노드와 64px 키프레임 경로
  - 영상 노드
  - `build_keyframe_api`
- 게임 세트 `settings`:
  - `canvas` 64, `scale` 16, `height_px` 32, `ground_y` 60, `center_x` 32
  - `near` `"r"`, `sword_hand` `"right"`
  - `sword_desc` `"a slim single-edged silver katana with a yellow guard and a dark grip"`
  - `body_rules`: 설계 3절의 문장을 그대로 쓴다.
- 왼발·오른발은 캐릭터 자신의 왼쪽·오른쪽이다. 오른쪽을 보는 게임 세트에서:
  - 관객 쪽은 `r_*`이고 밝게, 위에 그린다.
  - 먼 쪽은 `l_*`이고 어둡게, 아래에 그린다.
- 게임 세트와 사용자 프리셋 이름은 `g_`로 시작하고 `validate_name` 규칙을 따른다(ASCII 영숫자, `_`, `-`, 1~80자).
- 해상도 R은 512, 576, 640, 704 중 하나이고 기본은 640이다. 출력 알파는 0 또는 255다.
- Qwen 참고 그림은 최대 3장(image1~3)이다.
- 노드 표시 이름, 툴팁, 편집기 라벨은 한국어로 쓴다.
- 커밋 메시지는 기존 형식을 따른다: `SpriteForge: <한국어 요약>` + 빈 줄 + `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **게임 모드:**
  - 무거운 명령(ComfyUI 서버, 실제 생성)은 창 없이 낮은 우선순위로 돌린다(`gaming-mode` 스킬의 `run-quiet.ps1`).
  - 창이나 외부 브라우저를 새로 띄우지 않는다. Claude 앱의 내장 브라우저는 설계 8절에 따라 쓴다.
- **로컬 전용:** 푸시와 PR은 없다. 프로젝트 `Assets/`에 쓰지 않는다.
- GPT로 만든 그림은 파이프라인에 넣기 전에 사용자 검사를 받는다(사용자 규칙).
- ComfyUI의 `custom_nodes/ComfyUI-SpriteForge` 정션은 이미 이 작업 트리의 `Tools/SpriteForge`를 가리킨다(확인함).

## 계획에서 정한 것 (설계가 만드는 사람에게 맡긴 부분)

1. **최종 프롬프트를 만드는 곳.**
   - 최종 프롬프트는 `참고 그림 합치기` 노드가 만든다(설계 5-2가 연결 방식을 맡김).
   - 그래서 포즈 편집 노드의 출력은 `guide`, `pose`, `report` 셋이다. 설계 2절의 `prompt` 출력은 합치기 노드로 옮긴다.
   - 무기가 있을 때와 없을 때 프롬프트가 한 곳에서 만들어진다.
2. **앞발 판정.** 두 발목의 x 차이가 1칸 미만이면 `front_foot`는 `"even"`이고, 문장은 "Her feet are side by side."다. 설계에는 `left`/`right`만 있다.
3. **날 시작점이 없는 무기.** 창이나 봉처럼 손잡이와 날 색이 같으면 날 시작점이 없다(`guard=None`). 이때 무기 붙이기는 칼날을 찾았어도 쥐는 점을 포즈 손목에 둔다. 찾은 칼날은 지우는 데만 쓴다.
4. **기본 프리셋 이름.** 사용자 프리셋은 기본 프리셋 이름(`g_stand` 등)으로 저장할 수 없다. 기본 세트가 덮어써지지 않게 하기 위해서다.
5. **고해상도 마무리의 칼 빼기.** 높이를 잴 때 빼는 칼 화소는 "포즈 칼 띠 안" 이면서 "무기 색(없으면 은색)"인 화소다. 띠로 한정해서 흰 양말 같은 몸 색이 빠지지 않게 한다.
6. **편집 노드 입력.**
   - `name`(키프레임·파일 이름), `text`(동작 설명, 여러 줄), `pose_json`(숨김)이다.
   - 프리셋을 불러오면 JS가 세 값을 모두 바꾼다.
   - 포즈 이름과 설명은 ComfyUI 기본 위젯으로 보이게 둔다.
7. **칼날 찾는 범위.**
   - 무기 붙이기는 칼날을 포즈 칼 방향 ±45°, 쥐는 점에서 칼 길이의 1.2배 안의 부채꼴에서 찾는다.
   - 설계 5-3은 "칼 선분 근처 띠"라고 했다. 띠로는 20° 넘게 벗어난 칼날을 못 찾아서, 각도 경고를 낼 수 없다.
8. **무기 그림 돌리기.** 무기 붙이기에서 무기 옆모습을 돌리고 크기를 바꿀 때는 NEAREST를 쓴다. 색이 섞여 초록 배경과 번지지 않게 하기 위해서다. 고해상도 마무리의 축소가 가장자리를 다듬는다.

## Review Focus

1. **옛 워크플로나 빈칸이 있는 `pose_json`.** 새 필드(`sword_layer`, `edge_flip`, `sword_grip`, `grip2`)가 없는 JSON도 기본값으로 열려야 한다. → Task 3의 `test_minimal_pose_gets_defaults`
2. **사용자가 손으로 고쳐 깨진 `poses_user.json`.** 목록은 경고와 함께 계속 뜨고, 저장하면 깨진 파일을 옆으로 옮긴 뒤 새로 쓴다. → Task 6의 `test_broken_user_file_is_moved_aside_on_save`
3. **Qwen이 칼을 안 그렸거나 다른 색으로 그림.** 무기 붙이기는 손목 기준으로 붙이고 경고한다. 고해상도 마무리는 키 재기에 영향을 받지 않는다. → Task 11의 `test_missing_blade_falls_back_to_the_wrist`
4. **투명 배경 무기 PNG.** LoadImage가 RGB로 바꾸면 배경이 검정이 된다. 손잡이가 어두워도 면과 손잡이를 찾아야 한다. → Task 9의 `test_transparent_png_on_black_with_a_dark_grip`
5. **공중 포즈의 고해상도 마무리.** 땅에 붙이지 않고 맞춤 단계 위치를 지킨 채 크기만 맞춘다. → Task 12의 `test_airborne_pose_keeps_its_centre`

---

### Task 1: 포즈 데이터 확장과 칼 가이드

**Files:**
- Modify: `spriteforge/poses.py`
- Test: `tests/test_poses.py` (추가)

**Interfaces:**
- Produces:
  - `Settings(canvas, scale, height_px, ground_y, center_x, near="l", sword_hand="right", sword_desc="", body_rules="")`. frozen이고, 새 필드는 모두 기본값이 있다.
  - `load_settings(d: dict) -> Settings`: `load_poses`도 이 함수를 쓴다.
  - `Pose(name, points, head, grounded, text, sword=None, sword_layer="front", edge_flip=False, sword_grip="one", grip2=None, front_foot=None, settings=None, warnings=())`
    - `sword`는 `((gx, gy), (tx, ty))`이고 단위는 칸이다.
    - `warnings`는 문자열 튜플이다.
  - 상수: `SWORD_COLOR = (235, 235, 235)`, `SWORD_WIDTH = 0.5`(칸), `POMMEL = 0.15`(선분 길이 비율)
  - `sword_samples(pose, settings, step_px=4) -> np.ndarray`
    - 캔버스 px의 (y, x) 점들이다.
    - 칼 축을 따라 `t = min(-POMMEL, grip2)`(한 손이면 `-POMMEL`)부터 1까지 찍는다.
    - 칼이 없으면 `shape (0, 2)`다. 값은 캔버스 안으로 자른다.
  - `draw_guide(pose, settings)`:
    - 먼 쪽(`settings.near`가 아닌 쪽) 팔다리를 먼저 그리고, 관객 쪽을 나중에 그린다.
    - 칼은 `SWORD_COLOR`, 굵기 `SWORD_WIDTH`로 `t = min(0, grip2)`부터 1까지 그린다. 양손이고 `grip2`가 음수일 때만 0보다 앞에서 시작한다.
    - `sword_layer`가 `"back"`이면 칼을 팔다리보다 먼저 그리고, `"front"`이면 팔다리 다음에 그린다(관절 점보다는 먼저).

- [ ] **Step 1: 실패하는 테스트 쓰기** (`tests/test_poses.py`에 추가)

```python
import hashlib
from dataclasses import replace
from spriteforge.poses import POMMEL, SWORD_COLOR, sword_samples

OLD_GUIDES_SHA = "949dab0914fa8d6ca88f95e6a407d73a19020eceac76c19b5bb2b8c7eac5cd85"  # 바꾸기 전 코드로 잰 값

def test_old_pose_guides_are_unchanged():
    settings, poses = load_poses(DATA)
    h = hashlib.sha256()
    for n in sorted(poses):
        h.update(draw_guide(poses[n], settings).tobytes())
    assert h.hexdigest() == OLD_GUIDES_SHA

def crossed_thighs(near):
    settings, poses = load_poses(DATA)
    p = poses["stand"]
    pts = dict(p.points, r_hip=p.points["l_hip"], r_knee=p.points["l_knee"])
    return replace(p, points=pts), replace(settings, near=near)

@pytest.mark.parametrize("near, colour", [("r", (0, 255, 85)), ("l", (0, 170, 255))])
def test_the_near_side_is_drawn_on_top(near, colour):
    pose, settings = crossed_thighs(near)
    img = draw_guide(pose, settings)
    (y0, x0), (y1, x1) = [np.array(pose.points[k][::-1]) * 16 for k in ("l_hip", "l_knee")]
    assert tuple(img[int((y0 + y1) / 2), int((x0 + x1) / 2)]) == colour

def swordy(layer="front", grip="one", grip2=None):
    settings, poses = load_poses(DATA)
    p = poses["punch"]
    wrist = p.points["l_wrist"]
    return replace(p, sword=(wrist, (wrist[0] + 12, wrist[1])), sword_layer=layer,
                   sword_grip=grip, grip2=grip2), settings

def test_sword_is_drawn_from_grip_to_tip():
    pose, settings = swordy()
    img = draw_guide(pose, settings)
    (gx, gy), (tx, ty) = pose.sword
    assert tuple(img[int(gy * 16), int((gx + 0.75 * (tx - gx)) * 16)]) == SWORD_COLOR
    assert tuple(img[int(gy * 16), int((tx + 1) * 16)]) == (0, 0, 0)

def test_sword_samples_start_behind_the_grip():
    pose, settings = swordy()
    s = sword_samples(pose, settings)
    (gx, _), (tx, _) = pose.sword
    assert s[:, 1].min() == pytest.approx((gx - POMMEL * (tx - gx)) * 16, abs=4)
    pose2, _ = swordy(grip="two", grip2=-0.4)
    assert sword_samples(pose2, settings)[:, 1].min() == pytest.approx((gx - 0.4 * (tx - gx)) * 16, abs=4)
    none = replace(pose, sword=None)
    assert sword_samples(none, settings).shape == (0, 2)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_poses.py -q`
  - Expected: FAIL. 새 이름을 import할 수 없다(`POMMEL`). `test_old_pose_guides_are_unchanged`는 import 문제만 고치면 지금 코드로도 통과해야 한다.
- [ ] **Step 3: 구현** (`spriteforge/poses.py`)
  - `Settings`, `Pose`에 위 기본값 필드를 더한다.
  - `load_settings`를 둔다. `near`는 `"l"`/`"r"`만 받는다.
  - `_draw_order(near)`와 관절 점 그리는 순서를 `near` 기준으로 바꾼다. 기존 기본값(`"l"`)의 결과는 지금과 같아야 한다.
  - 칼 그리기와 `sword_samples`를 더한다.
  - 모듈 설명에 적는다: 6.5등신 세트는 `l_*`를 관객 쪽으로 적었다(해부학적으로는 반대). 게임 세트는 `near="r"`이다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS(149 + 새 테스트)
- [ ] **Step 5: 커밋**
  - `git add Tools/SpriteForge/spriteforge/poses.py Tools/SpriteForge/tests/test_poses.py`
  - 메시지: `SpriteForge: 포즈에 칼·양손 필드, 가이드에 칼 선과 관객 쪽 설정`

### Task 2: 맞춤 띠에 칼, 노드가 포즈별 settings 사용

**Files:**
- Modify: `spriteforge/keyart.py`(`_guide_bands`)
- Modify: `nodes.py`(PoseGuide, KeyFit, KeyFinish)
- Test: `tests/test_keyart.py` (추가)

**Interfaces:**
- Consumes: `sword_samples`, `Pose.settings`, `Pose.warnings` (Task 1)
- Produces:
  - `_guide_bands(pose, settings, widen)`: 좁은 띠와 넓은 띠 모두에 `sword_samples(..., step_px=2)`의 점을 몸 팔다리와 같은 거리 기준으로 더한다.
  - `nodes.py`의 `_settings(pose) -> Settings`: `pose.settings or POSE_SETTINGS`를 돌려준다.
  - KeyFit report의 `warnings`는 `list(pose.warnings) + 지금 경고`다.

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
import hashlib
from dataclasses import replace
from spriteforge.keyart import _guide_bands

OLD_BANDS_SHA = "28f6359be6ed533a4d6344d6a7a2e969f665b6fcc1f7b03876a22d6a2fac0a8e"  # 바꾸기 전 코드로 잰 값

def test_old_pose_bands_are_unchanged():
    h = hashlib.sha256()
    for n in sorted(POSES):
        narrow, wide = _guide_bands(POSES[n], SETTINGS, 3)
        h.update(np.packbits(narrow).tobytes()); h.update(np.packbits(wide).tobytes())
    assert h.hexdigest() == OLD_BANDS_SHA

def test_a_drawn_sword_does_not_lower_precision():
    p = POSES["punch"]
    w = p.points["l_wrist"]
    armed = replace(p, sword=(w, (min(63.0, w[0] + 14), w[1])))
    mask = ndimage.binary_dilation(draw_guide(armed, SETTINGS).any(-1), iterations=6)
    with_band = fit(mask, armed, SETTINGS)["precision"]
    without = fit(mask, p, SETTINGS)["precision"]
    assert with_band >= 0.95 and with_band > without + 0.02
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_keyart.py -q`
  - Expected: `test_a_drawn_sword_does_not_lower_precision`만 FAIL. `test_old_pose_bands_are_unchanged`는 PASS다.
- [ ] **Step 3: 구현**
  - `_guide_bands`에서 거리 변환의 씨앗에 칼 점을 더한다.
  - `nodes.py`에서 `POSE_SETTINGS`를 직접 쓰던 PoseGuide, KeyFit, KeyFinish 자리를 `_settings(pose)`로 바꾼다. KeyFit은 1024 크기 확인에도 그 settings를 쓴다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 맞춤 띠에 칼 선분, 노드가 포즈의 settings 사용`

### Task 3: 게임 포즈 검증, 앞발, 양손 계산

**Files:**
- Create: `spriteforge/gamepose.py`
- Create: `tests/game_fixtures.py`: 아래 테스트 코드 앞부분의 `GAME`, `stand_dict`, `base`, `armed`를 여기에 둔다. 뒤 작업의 테스트가 `from game_fixtures import ...`로 쓴다. 기존 테스트가 `from helpers import`를 쓰는 방식과 같다.
- Test: `tests/test_gamepose.py`

**Interfaces:**
- Consumes: `Settings`, `Pose`, `KEYPOINTS`, `BODY_LIMBS`, `FOOT`, `poses._pose`(기존 점·머리·설명 검증) (Task 1)
- Produces:
  - 상수: `FRONT_EVEN = 1.0`, `LENGTH_WARN = 0.25`, `WRIST_WARN = 1.0`, `GRIP_SNAP = 0.5`, `GRIP2_RANGE = (-0.5, 0.8)`, `TWO_HAND_DEFAULT = -0.15`, `MIN_SWORD = 2.0`(칸)
  - `hands(settings) -> tuple[str, str]`: (첫 손 접두어, 두 번째 손 접두어). 예: `sword_hand="right"` → `("r", "l")`
  - `front_foot(points) -> str`
    - `l_ankle.x - r_ankle.x > FRONT_EVEN`이면 `"left"`, `< -FRONT_EVEN`이면 `"right"`, 그 밖은 `"even"`이다.
    - 오른쪽(+x)을 보므로 x가 큰 발이 앞발이다.
  - `solve_two_bone(root, target, upper, lower, bend) -> tuple[tuple, tuple, bool]`
    - 결과는 (팔꿈치, 손목, 닿음)이다.
    - `bend`는 +1 또는 -1이다. 정의: `cross(target - root, elbow - root)`의 부호. 화면 좌표(y 아래)에서 `root=(0,0)`, `target=(3,0)`이면 bend +1의 팔꿈치 y는 양수다.
    - 닿지 않으면 손목을 root→target 방향으로 `upper + lower`만큼 떨어진 곳에 둔다.
  - `limb_lengths(points) -> dict[str, float]`: 키는 `"a-b"`이고, `BODY_LIMBS`를 쓴다.
  - `parse_game_pose(name, d, settings, base=None) -> Pose`
  - `pose_to_dict(pose) -> dict`: 프리셋·위젯용 JSON 형태다. `parse_game_pose`의 역이다.
    - 키: `grounded`, `text`, `head`, `points`, `sword`, `sword_layer`, `edge_flip`, `sword_grip`, `grip2`
  - `load_game_poses(path) -> tuple[Settings, dict[str, Pose]]`: `g_stand`가 꼭 있어야 하고, 나머지 포즈는 `g_stand`를 base로 검증한다.
  - `rescale_doc(doc, height_px, ground_y=None, center_x=None) -> dict`: 사본을 돌려준다.

`parse_game_pose` 규칙(설계 1절, "검토 후 정한 것" 2·4·6):
1. **이름:** `g_`로 시작하고 `validate_name`를 통과해야 한다. 아니면 이름이 들어간 ValueError를 낸다.
2. **점·머리·설명·grounded:** `poses._pose(name, d, settings.canvas)`로 검증한다.
3. **칼:** `sword`는 `None` 또는 `[[gx, gy], [tx, ty]]`다.
   - 칼끝은 `0..canvas` 안이어야 한다.
   - 길이는 `MIN_SWORD` 이상이어야 한다.
   - 어기면 `"sword"`가 들어간 ValueError를 낸다.
4. **쥐는 점:** 항상 첫 손 손목(`<첫>_wrist`)으로 맞춘다. `GRIP_SNAP`보다 멀었으면 경고: `"sword grip moved to r_wrist"`.
5. **`sword_layer`:** 기본값은 첫 손 접두어가 `settings.near`면 `"front"`, 아니면 `"back"`이다. `{"front", "back"}` 밖의 값은 ValueError.
6. **`edge_flip`:** bool이고 기본 `False`다. **`sword_grip`:** `{"one", "two"}`이고 기본 `"one"`이다.
7. **양손(`"two"`):**
   - 칼이 있어야 한다(없으면 ValueError).
   - `grip2`가 없으면 `TWO_HAND_DEFAULT`를 쓴다. `GRIP2_RANGE` 밖이면 `"grip2"`가 들어간 ValueError를 낸다.
   - 목표점 = `grip + grip2 * (tip - grip)`
   - 두 번째 팔을 `solve_two_bone`으로 다시 계산한다. 팔 길이는 base(없으면 이 포즈)의 어깨-팔꿈치, 팔꿈치-손목 길이다. bend는 지금 팔꿈치가 있는 쪽이고, 선 위면 +1이다.
   - 닿지 않으면 경고: `"the l hand cannot reach the weapon"`
   - 원래 손목과 `WRIST_WARN`보다 멀면 경고: `"l_wrist moved onto the weapon"`
   - 한 손이면 `grip2 = None`이다.
8. **`front_foot`:** 계산해서 넣는다. 입력에 있어도 무시한다.
9. **팔다리 길이:** base가 있으면 `BODY_LIMBS`마다 비율 = 길이 / base 길이를 잰다. `|비율 - 1| > LENGTH_WARN`이면 경고: `f"{a}-{b} is {ratio:.2f}x its standing length"`
10. **결과:** `settings`를 붙이고 `warnings`를 튜플로 넣는다.

`rescale_doc` 규칙:
- 기준점 = (`center_x`, `ground_y - FOOT`)
- `k = (height_px - FOOT) / (old_height_px - FOOT)`
- 모든 점, 머리 중심, 칼 두 점에 `p' = new_pivot + (p - pivot) * k`를 적용한다.
- 머리 반지름에는 k를 곱한다. `grip2`는 그대로 둔다.
- `settings`의 `height_px`, `ground_y`, `center_x`를 새 값으로 바꾼다.

- [ ] **Step 1: 실패하는 테스트 쓰기**
  - `tests/game_fixtures.py`: `# --- game_fixtures.py ---` 아래부터 `armed`까지
  - `tests/test_gamepose.py`: 나머지. 맨 위에 `from game_fixtures import GAME, armed, base, stand_dict`를 둔다.

```python
# --- game_fixtures.py ---
from spriteforge.gamepose import parse_game_pose
from spriteforge.poses import Settings

GAME = Settings(64, 16, 32, 60, 32.0, near="r", sword_hand="right", sword_desc="a katana", body_rules="rules")

def stand_dict():
    """Upright game-proportion figure: head top 28, ankles 58.5 (soles on 60)."""
    return {"grounded": True, "text": "standing", "head": [33.0, 34.6, 6.0, 6.6],
            "points": {"nose": [38.0, 35.5], "neck": [32.0, 41.5],
                       "r_shoulder": [32.5, 42.5], "r_elbow": [33.0, 46.5], "r_wrist": [33.5, 50.0],
                       "l_shoulder": [31.5, 42.5], "l_elbow": [31.0, 46.5], "l_wrist": [31.0, 50.0],
                       "r_hip": [32.5, 50.0], "r_knee": [33.0, 54.5], "r_ankle": [33.0, 58.5],
                       "l_hip": [31.5, 50.0], "l_knee": [31.0, 54.5], "l_ankle": [31.0, 58.5]}}

def base():
    return parse_game_pose("g_stand", stand_dict(), GAME)

def armed(**kw):
    d = stand_dict()
    d["sword"] = [d["points"]["r_wrist"], [45.0, 44.0]]
    d.update(kw)
    return d

# --- test_gamepose.py ---
from dataclasses import replace
import math
import numpy as np
import pytest
from game_fixtures import GAME, armed, base, stand_dict
from spriteforge.gamepose import (GRIP2_RANGE, front_foot, limb_lengths, parse_game_pose, pose_to_dict,
                                  rescale_doc, solve_two_bone)
from spriteforge.poses import FOOT

UP = [[33.5, 50.0], [33.5, 38.0]]  # sword held straight up: a second hand at grip2 0.3 is within reach

def test_minimal_pose_gets_defaults():
    p = base()
    assert (p.sword, p.sword_layer, p.edge_flip, p.sword_grip, p.grip2) == (None, "front", False, "one", None)
    assert p.front_foot == "right" and p.settings is GAME and p.warnings == ()

def test_name_needs_the_game_prefix():
    with pytest.raises(ValueError, match="stand"):
        parse_game_pose("stand", stand_dict(), GAME)

@pytest.mark.parametrize("dx, foot", [(3, "left"), (-3, "right"), (0.5, "even")])
def test_front_foot_is_the_characters_own_foot(dx, foot):
    pts = {k: tuple(v) for k, v in stand_dict()["points"].items()}
    pts["l_ankle"] = (pts["r_ankle"][0] + dx, pts["r_ankle"][1])
    assert front_foot(pts) == foot

@pytest.mark.parametrize("sword", [[[33.5, 50.0], [70.0, 44.0]], [[33.5, 50.0], [34.0, 50.5]]])
def test_bad_swords_are_rejected(sword):
    with pytest.raises(ValueError, match="sword"):
        parse_game_pose("g_x", armed(sword=sword), GAME, base())

def test_grip_snaps_to_the_sword_hand_wrist():
    p = parse_game_pose("g_x", armed(sword=[[36.0, 50.0], [45.0, 44.0]]), GAME, base())
    assert p.sword[0] == p.points["r_wrist"] and any("grip" in w for w in p.warnings)

def test_default_layer_is_front_for_the_near_hand_and_back_for_the_far_hand():
    assert parse_game_pose("g_x", armed(), GAME, base()).sword_layer == "front"
    d = armed(sword=[stand_dict()["points"]["l_wrist"], [45.0, 44.0]])
    assert parse_game_pose("g_x", d, replace(GAME, sword_hand="left"), base()).sword_layer == "back"

def test_two_hands_put_the_second_wrist_on_the_weapon_axis():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.3, sword=UP), GAME, base())
    (gx, gy), (tx, ty) = p.sword
    want = (gx + 0.3 * (tx - gx), gy + 0.3 * (ty - gy))
    assert not any("reach" in w for w in p.warnings)
    assert p.points["l_wrist"] == pytest.approx(want, abs=1e-6)
    b = limb_lengths(base().points)
    got = limb_lengths(p.points)
    assert got["l_shoulder-l_elbow"] == pytest.approx(b["l_shoulder-l_elbow"], abs=1e-6)
    assert got["l_elbow-l_wrist"] == pytest.approx(b["l_elbow-l_wrist"], abs=1e-6)

def test_out_of_reach_second_hand_is_pulled_in_and_warned():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.8, sword=[[33.5, 50.0], [63.0, 50.0]]), GAME, base())
    assert any("reach" in w for w in p.warnings)
    b = limb_lengths(base().points)
    sh, wr = np.array(p.points["l_shoulder"]), np.array(p.points["l_wrist"])
    assert np.hypot(*(wr - sh)) == pytest.approx(b["l_shoulder-l_elbow"] + b["l_elbow-l_wrist"], abs=1e-6)

@pytest.mark.parametrize("kw, needle", [({"sword_grip": "two", "grip2": GRIP2_RANGE[1] + 0.1}, "grip2"),
                                        ({"sword_layer": "middle"}, "sword_layer")])
def test_bad_sword_settings_are_rejected(kw, needle):
    with pytest.raises(ValueError, match=needle):
        parse_game_pose("g_x", armed(**kw), GAME, base())

def test_two_hands_need_a_sword():
    with pytest.raises(ValueError, match="sword"):
        parse_game_pose("g_x", dict(stand_dict(), sword_grip="two"), GAME, base())

def test_a_stretched_limb_is_warned_but_accepted():
    d = stand_dict()
    d["points"]["r_ankle"] = [33.0, 61.5]  # shin 7 instead of 4
    p = parse_game_pose("g_x", d, GAME, base())
    assert any(w.startswith("r_knee-r_ankle is 1.75x") for w in p.warnings)

def test_solve_two_bone_keeps_lengths_and_bends_to_the_asked_side():
    up, upr = solve_two_bone((0, 0), (3, 0), 2, 2, +1), solve_two_bone((0, 0), (3, 0), 2, 2, -1)
    assert up[0] == pytest.approx((1.5, math.sqrt(1.75))) and upr[0] == pytest.approx((1.5, -math.sqrt(1.75)))
    assert up[1] == pytest.approx((3, 0)) and up[2] is True
    assert solve_two_bone((0, 0), (9, 0), 2, 2, 1)[1:] == ((4.0, 0.0), False)

def test_two_hands_default_to_just_behind_the_grip():
    p = parse_game_pose("g_x", armed(sword_grip="two"), GAME, base())
    assert p.grip2 == -0.15

def test_pose_to_dict_round_trips():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.3, sword=UP, edge_flip=True), GAME, base())
    q = parse_game_pose("g_x", pose_to_dict(p), GAME, base())
    assert (q.points, q.sword, q.grip2, q.edge_flip, q.sword_grip) == (p.points, p.sword, p.grip2, p.edge_flip, p.sword_grip)

def test_rescale_keeps_the_soles_and_reaches_the_new_height():
    doc = {"settings": {"canvas": 64, "scale": 16, "height_px": 32, "ground_y": 60, "center_x": 32},
           "poses": {"g_stand": stand_dict()}}
    out = rescale_doc(doc, 34)
    s = out["poses"]["g_stand"]
    assert out["settings"]["height_px"] == 34 and doc["settings"]["height_px"] == 32
    assert s["points"]["r_ankle"][1] + FOOT == pytest.approx(60)
    assert s["head"][1] - s["head"][3] == pytest.approx(60 - 34, abs=1e-6)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_gamepose.py -q`
  - Expected: FAIL. `spriteforge.gamepose` 모듈이 없다.
- [ ] **Step 3: 구현** (`spriteforge/gamepose.py`): 위 규칙을 그대로 구현한다. `load_game_poses`는 `json` + `load_settings`로 만든다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 게임 포즈 검증·앞발·양손 계산·크기 변경`

### Task 4: 게임 세트 데이터, 근거 그림, 크기 변경 도구

**Files:**
- Create: `data/poses_game.json`
- Create: `data/pose_refs/game_combo/turnaround.png`, `key1.png` … `key5.png`
- Create: `rescale_poses.py`
- Test: `tests/test_poses_game.py`

**Interfaces:**
- Consumes: `load_game_poses`, `rescale_doc`, `front_foot` (Task 3)
- Produces:
  - 파일 `data/poses_game.json`: `settings`는 Global Constraints의 값이다. 포즈는 `g_stand`, `g_combo1` … `g_combo5`다.
  - CLI `python Tools/SpriteForge/rescale_poses.py --height N [--ground G] [--center C] [FILES...]`
    - 기본 FILES는 `data/poses_game.json`과, 있으면 `data/poses_user.json`이다.
    - 바꾸기 전에 `<file>.bak`을 남긴다.
    - `main(argv) -> int`

근거 그림 복사(원본은 승인된 스크래치 그림이다. 재부팅 전에 옮긴다):
- `C:\Users\yjhpi\AppData\Local\Temp\claude\ab8663dbc0146b6c\a405572a-1bfb-4ae6-a5db-50240a9e70a2\scratchpad\gpt_ref\hoodie_chibi_turnaround.png` → `turnaround.png`
- 같은 스크래치의 `combo6\key1_norm.png` … `key5_norm.png` → `key1.png` … `key5.png`

포즈 따기:
- `g_stand`는 `turnaround.png`의 오른쪽을 보는 옆모습에서 딴다. 머리 꼭대기는 28, 발바닥은 60이다(발목 58.5). 머리는 키의 약 42%다.
- `g_combo1` … `g_combo5`는 각 `keyN.png`에서 딴다.
  - 칸 크기는 `key1`의 캐릭터 키를 32칸에 맞춘 비율을 다섯 장에 똑같이 쓴다.
  - 디딤발이 있는 포즈는 발바닥을 땅 줄에 둔다.
  - 칼은 그림의 카타나에서 딴다. 쥐는 점은 오른손목이다.
  - `text`는 그림이 보여 주는 동작을 영어 한 줄로 쓴다.
- 그림에서 관객 쪽(밝은) 다리가 `r_*`다.
  - 사용자가 승인한 K2·K3는 **왼발(먼 쪽) 앞**이다. 따낸 결과가 다르면 다시 본다.
  - 그래도 다르면 멈추지 말고 Ruling으로 남긴다.

- [ ] **Step 1: 실패하는 테스트 쓰기** (`tests/test_poses_game.py`)

```python
import json, shutil
from pathlib import Path
import pytest
from spriteforge.gamepose import load_game_poses
from spriteforge.poses import FOOT, Settings, guide_bottom, head_top
import rescale_poses

DATA = Path(__file__).resolve().parent.parent / "data"

def test_game_set_settings_and_names():
    settings, poses = load_game_poses(DATA / "poses_game.json")
    assert (settings.canvas, settings.scale, settings.height_px, settings.ground_y, settings.center_x) == (64, 16, 32, 60, 32)
    assert settings.near == "r" and settings.sword_hand == "right"
    assert settings.sword_desc == "a slim single-edged silver katana with a yellow guard and a dark grip"
    assert settings.body_rules.startswith("Her body and clothes must stay intact and solid")
    assert {"g_stand", "g_combo1", "g_combo2", "g_combo3", "g_combo4", "g_combo5"} <= set(poses)

def test_stand_is_32_cells_on_the_ground():
    _, poses = load_game_poses(DATA / "poses_game.json")
    s = poses["g_stand"]
    assert head_top(s) == pytest.approx(28, abs=0.25) and guide_bottom(s) == pytest.approx(60, abs=0.25)

def test_presets_are_clean_and_grounded_ones_touch_the_ground():
    _, poses = load_game_poses(DATA / "poses_game.json")
    for name, p in poses.items():
        assert p.warnings == (), name
        if p.grounded:
            assert guide_bottom(p) == pytest.approx(60, abs=0.25), name
    for n in ("g_combo1", "g_combo2", "g_combo3", "g_combo4", "g_combo5"):
        assert poses[n].sword is not None, n

def test_approved_keys_two_and_three_have_the_left_foot_in_front():
    _, poses = load_game_poses(DATA / "poses_game.json")
    assert poses["g_combo2"].front_foot == "left" and poses["g_combo3"].front_foot == "left"

def test_reference_pictures_are_kept():
    refs = DATA / "pose_refs" / "game_combo"
    assert all((refs / f).is_file() for f in ["turnaround.png"] + [f"key{i}.png" for i in range(1, 6)])

def test_rescale_cli_rewrites_with_a_backup(tmp_path):
    f = tmp_path / "poses_game.json"
    shutil.copy(DATA / "poses_game.json", f)
    assert rescale_poses.main(["--height", "34", str(f)]) == 0
    assert (tmp_path / "poses_game.json.bak").is_file()
    settings, poses = load_game_poses(f)
    assert settings.height_px == 34 and guide_bottom(poses["g_stand"]) == pytest.approx(60, abs=0.25)
    assert guide_bottom(poses["g_stand"]) - head_top(poses["g_stand"]) == pytest.approx(34, abs=0.3)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_poses_game.py -q`
  - Expected: FAIL. 파일과 모듈이 없다.
- [ ] **Step 3: 그림을 복사하고, 그림을 보면서 포즈를 따서 `poses_game.json`을 쓰고, `rescale_poses.py`를 만든다.**
  - 각 프리셋을 `draw_guide`로 그려 근거 그림 옆에 놓는다. 스크래치에 비교 PNG를 만들어 눈으로 확인한다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 게임 비율 포즈 세트·근거 그림·크기 변경 도구`

### Task 5: 게임 프롬프트

**Files:**
- Modify: `spriteforge/keyprompt.py`
- Test: `tests/test_keyprompt.py` (추가)

**Interfaces:**
- Consumes: `Pose`(sword, sword_layer, sword_grip, grip2, front_foot), `Settings`(near, sword_hand, sword_desc, body_rules)
- Produces: `compose_game_prompt(pose, settings, style=DEFAULT_KEY_STYLE, weapon=False) -> str`

문장은 이 순서로 공백 하나씩 띄워 잇는다(설계 2절, 5-2, "검토 후 정한 것" 2·6). `<H>`는 `sword_hand`의 대문자(`RIGHT`)이고, `<O>`는 반대 손이다. 관객 쪽 다리는 `settings.near` 쪽이다.

1. 소개
   - 무기 없음: `Picture 1 shows a character from the side and picture 2 shows the same character from the front.`
   - 무기 있음: `Picture 1 shows the character from the side (left) and the front (right). Picture 2 shows her weapon.`
2. `Draw this same character alone in the exact pose of the stick figure in picture 3, matching its position and size: <text>.`
3. 앞발
   - `left`: `Her LEFT foot (the leg farther from the viewer) is in front, her RIGHT foot (the leg nearer to the viewer) is behind.`
   - `right`: 왼쪽·오른쪽과 farther·nearer를 바꾼다.
   - `even`: `Her feet are side by side.`
   - "farther/nearer"는 `near` 설정으로 정한다.
4. 칼
   - 칼 없음: `She has empty hands, no weapon.`
   - 칼 있음: `She holds <W> <G>.`
     - `<W>`는 무기 있으면 `exactly the weapon from picture 2`, 없으면 `sword_desc`다.
     - `<G>`는 한 손이면 `in her <H> hand`, 양손이면 `with both hands, her <H> hand nearer the guard`다.
     - 양손이고 `grip2 > 0`이면 뒤에 `, her <O> hand further up the shaft`를 붙인다.
   - `sword_layer == "back"`이면 `The blade passes behind her body.`를 붙인다.
5. 유지
   - 무기 없음: `Keep the face, hair, eye colour, clothes, socks, shoes and body proportions exactly as in picture 1 and picture 2.`
   - 무기 있음: `Keep the face, hair, eye colour, clothes, socks, shoes and body proportions exactly as in picture 1. Keep the weapon's shape and colours exactly as in picture 2.`
6. `<style>.`: style이 비면 뺀다.
7. `body_rules`: 비면 뺀다.

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
from dataclasses import replace
from game_fixtures import GAME, armed, base, stand_dict
from spriteforge.gamepose import parse_game_pose
from spriteforge.keyprompt import compose_game_prompt

def test_game_prompt_orders_intro_pose_foot_sword_keep_style_rules():
    p = parse_game_pose("g_x", armed(), GAME, base())
    t = compose_game_prompt(p, GAME, style="flat style")
    parts = ["Picture 1 shows a character from the side", "matching its position and size: standing.",
             "Her RIGHT foot (the leg nearer to the viewer) is in front, her LEFT foot (the leg farther from the viewer) is behind.",
             "She holds a katana in her RIGHT hand.", "exactly as in picture 1 and picture 2.", "flat style.", "rules"]
    idx = [t.index(s) for s in parts]
    assert idx == sorted(idx)

def test_weapon_picture_changes_the_intro_the_sword_and_the_keep_sentence():
    p = parse_game_pose("g_x", armed(), GAME, base())
    t = compose_game_prompt(p, GAME, weapon=True)
    assert t.startswith("Picture 1 shows the character from the side (left) and the front (right). Picture 2 shows her weapon.")
    assert "She holds exactly the weapon from picture 2 in her RIGHT hand." in t and "a katana" not in t
    assert "Keep the weapon's shape and colours exactly as in picture 2." in t

def test_empty_hands_two_hands_and_back_layer():
    assert "She has empty hands, no weapon." in compose_game_prompt(base(), GAME)
    two = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.4, sword_layer="back"), GAME, base())
    t = compose_game_prompt(two, GAME)
    assert "She holds a katana with both hands, her RIGHT hand nearer the guard, her LEFT hand further up the shaft." in t
    assert "The blade passes behind her body." in t

def test_even_feet():
    d = stand_dict(); d["points"]["l_ankle"] = d["points"]["r_ankle"]
    assert "Her feet are side by side." in compose_game_prompt(parse_game_pose("g_x", d, GAME, base()), GAME)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_keyprompt.py -q`
  - Expected: FAIL. `compose_game_prompt`를 import할 수 없다.
- [ ] **Step 3: 구현.** 기존 `compose_key_prompt`는 건드리지 않는다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 게임 포즈 프롬프트(앞발·칼·양손·무기 그림)`

### Task 6: 프리셋 저장소와 서버 라우트

**Files:**
- Create: `spriteforge/posestore.py`
- Modify: `nodes.py`(라우트 등록)
- Test: `tests/test_posestore.py`

**Interfaces:**
- Consumes: `load_game_poses`, `parse_game_pose`, `pose_to_dict`, `limb_lengths` (Task 3)
- Produces:
  - `list_presets(game_path, user_path) -> dict`
    - 형태: `{"settings": <asdict(settings)>, "base_lengths": limb_lengths(g_stand), "presets": [{"name", "source": "game"|"user", "pose": pose_to_dict(...)}...], "warnings": [...]}`
    - 기본 세트가 먼저 오고, 각 묶음 안에서는 이름순이다.
    - 사용자 파일이 없으면 기본 세트만 낸다.
    - 사용자 파일이 깨졌으면 경고를 넣고 사용자 묶음을 비운다.
    - 사용자 포즈 하나가 검증에 실패하면 그 포즈만 빼고 경고한다.
  - `save_preset(game_path, user_path, name, pose: dict) -> dict`
    - 돌려주는 값: `{"name": 최종 이름, "warnings": [...]}`
    - 실패하면 ValueError를 낸다.
  - nodes.py 라우트:
    - `GET /spriteforge/poses` → `list_presets` JSON
    - `POST /spriteforge/poses` → 본문 `{"name": str, "pose": dict}` → `save_preset`. ValueError면 400 `{"error": str}`다.

`save_preset` 규칙:
1. 이름이 `g_`로 시작하지 않으면 붙인다. 붙인 뒤 `validate_name`를 통과해야 한다.
2. 기본 세트 이름이면 ValueError: `"is a built-in preset"`.
3. `parse_game_pose(최종 이름, pose, settings, base=g_stand)`로 검증하고, 정규화한 `pose_to_dict`를 저장한다.
4. 사용자 파일 형식은 `{"poses": {name: dict}}`다.
   - 기존 파일이 정상이면 `poses_user.json.bak`으로 복사한 뒤 쓴다.
   - 깨졌으면 `poses_user.broken-<YYYYMMDD_HHMMSS>.json`으로 옮기고 새로 시작한다. 경고에 그 파일 이름을 넣는다.
5. 쓰기는 같은 폴더의 임시 파일에 쓴 다음 `os.replace`로 바꾼다.

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
import json
from pathlib import Path
import pytest
from spriteforge.gamepose import pose_to_dict
from spriteforge.posestore import list_presets, save_preset

GAME = Path(__file__).resolve().parent.parent / "data" / "poses_game.json"

def test_list_without_a_user_file_has_the_game_set_first(tmp_path):
    out = list_presets(GAME, tmp_path / "u.json")
    assert out["presets"][0]["name"] == "g_combo1"
    assert all(p["source"] == "game" for p in out["presets"]) and out["warnings"] == []
    assert out["settings"]["ground_y"] == 60 and "r_knee-r_ankle" in out["base_lengths"]

def test_save_adds_the_prefix_and_lists_it(tmp_path):
    u = tmp_path / "u.json"
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    assert save_preset(GAME, u, "my_ready", pose)["name"] == "g_my_ready"
    names = [(p["name"], p["source"]) for p in list_presets(GAME, u)["presets"]]
    assert ("g_my_ready", "user") in names

def test_overwrite_keeps_a_backup(tmp_path):
    u = tmp_path / "u.json"
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    save_preset(GAME, u, "g_a", pose)
    save_preset(GAME, u, "g_a", dict(pose, text="changed"))
    assert json.loads((tmp_path / "u.json.bak").read_text(encoding="utf-8"))["poses"]["g_a"]["text"] == pose["text"]
    assert json.loads(u.read_text(encoding="utf-8"))["poses"]["g_a"]["text"] == "changed"

def test_broken_user_file_is_moved_aside_on_save(tmp_path):
    u = tmp_path / "u.json"
    u.write_text("{not json", encoding="utf-8")
    assert list_presets(GAME, u)["warnings"]
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    out = save_preset(GAME, u, "g_a", pose)
    assert any("broken" in w for w in out["warnings"]) and list(tmp_path.glob("u.broken-*.json"))
    assert "g_a" in json.loads(u.read_text(encoding="utf-8"))["poses"]

@pytest.mark.parametrize("name, needle", [("g_stand", "built-in"), ("bad name!", "name")])
def test_bad_names_are_rejected(tmp_path, name, needle):
    pose = next(p["pose"] for p in list_presets(GAME, tmp_path / "u.json")["presets"] if p["name"] == "g_stand")
    with pytest.raises(ValueError, match=needle):
        save_preset(GAME, tmp_path / "u.json", name, pose)

def test_invalid_pose_is_rejected(tmp_path):
    with pytest.raises(ValueError):
        save_preset(GAME, tmp_path / "u.json", "g_a", {"text": "x"})
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_posestore.py -q`
  - Expected: FAIL. 모듈이 없다.
- [ ] **Step 3: 구현**
  - `posestore.py`를 위 규칙대로 만든다.
  - nodes.py에 `DATA_DIR = Path(__file__).resolve().parent / "data"`를 둔다.
  - `from server import PromptServer`, `from aiohttp import web`를 import하고, 모듈을 불러올 때 GET·POST 핸들러를 등록한다. 경로는 `DATA_DIR / "poses_game.json"`, `DATA_DIR / "poses_user.json"`이다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 포즈 프리셋 목록·저장(백업, 깨진 파일 복구)과 서버 라우트`

### Task 7: 편집기 계산 모듈 (JS)

**Files:**
- Create: `web/package.json`(`{"type": "module"}`)
- Create: `web/pose_geom.js`
- Test: `tests_js/pose_geom.test.mjs`

**Interfaces:**
- Consumes: Task 3의 상수·규칙(같은 값을 JS에 둔다)
- Produces: `web/pose_geom.js`의 export들. 포즈 객체는 `pose_to_dict` 형태이고, 점은 `[x, y]` 배열이다. 모든 함수는 입력을 바꾸지 않고 새 객체를 돌려준다.
  - 상수: `FRONT_EVEN = 1.0`, `GRIP2_RANGE = [-0.5, 0.8]`, `TWO_HAND_DEFAULT = -0.15`, `LENGTH_WARN = 0.25`
  - `limbLengths(points) -> {"a-b": number}`: Python `limb_lengths`와 같은 키다.
  - `hands(settings) -> [first, second]`: 예: `["r", "l"]`
  - `solveTwoBone(root, target, upper, lower, bend) -> {elbow, wrist, reached}`: Python과 같은 부호 규칙이다.
  - `dragJoint(pose, joint, target, lengths, settings, {free = false} = {}) -> pose`
    - 팔꿈치, 손목, 무릎, 발목만 끌 수 있다. 부모 관절을 중심으로 돌고, 길이는 `lengths`로 고정한다. 자식 관절과 칼(칼 든 손의 하위)이 같이 돈다.
    - `free`이면 그 점만 옮긴다. 어깨와 엉덩이는 `free`일 때만 움직인다.
    - 끝나면 `followHands`를 부른다.
  - `moveBody(pose, dx, dy) -> pose`: 엉덩이 중심 손잡이다. 점, 머리, 칼을 모두 옮긴다.
  - `tiltTorso(pose, target) -> pose`
    - 목 손잡이다. 엉덩이 중심을 축으로, 목과 어깨·팔·머리·얼굴 점·칼을 같은 각도로 돌린다.
    - 각도는 (엉덩이 중심→목)과 (엉덩이 중심→target) 사이 각이다. 엉덩이와 다리는 그대로다.
  - `moveHead(pose, target)`: 머리 중심과 얼굴 점을 옮긴다. `resizeHead(pose, corner)`: rx, ry를 바꾸고 최소값은 1이다.
  - `swapLegs(pose) -> pose`: `l_hip/knee/ankle` ↔ `r_hip/knee/ankle` 좌표를 서로 바꾼다.
  - `frontFoot(points) -> "left"|"right"|"even"`
  - `setSword(pose, on, settings) -> pose`: 켜면 첫 손 손목에서 앞쪽(+x)으로 기준 칼 길이(10칸)만큼이다. 끄면 `sword: null`, `sword_grip: "one"`, `grip2: null`이다.
  - `dragSwordTip(pose, target, settings, lengths) -> pose`: 칼끝을 옮기고 쥐는 점을 첫 손 손목에 둔다. 길이 최소값은 2칸이다.
  - `setTwoHand(pose, on, settings, lengths) -> pose`: 켜면 `grip2 = TWO_HAND_DEFAULT`다.
  - `slideSecondHand(pose, target, settings, lengths) -> pose`: 칼 축에 투영한 t를 `GRIP2_RANGE`로 자른 값이 `grip2`다.
  - `followHands(pose, settings, lengths) -> {pose, reached}`: 양손이면 두 번째 팔을 다시 계산한다. bend는 지금 팔꿈치 쪽이다.

- [ ] **Step 1: 실패하는 테스트 쓰기** (`tests_js/pose_geom.test.mjs`)

```js
import test from "node:test";
import assert from "node:assert/strict";
import * as G from "../web/pose_geom.js";

const S = { near: "r", sword_hand: "right", canvas: 64 };
const stand = () => ({ grounded: true, text: "standing", head: [33, 34.6, 6, 6.6], sword: null,
  sword_layer: "front", edge_flip: false, sword_grip: "one", grip2: null,
  points: { nose: [38, 35.5], neck: [32, 41.5], r_shoulder: [32.5, 42.5], r_elbow: [33, 46.5], r_wrist: [33.5, 50],
    l_shoulder: [31.5, 42.5], l_elbow: [31, 46.5], l_wrist: [31, 50], r_hip: [32.5, 50], r_knee: [33, 54.5],
    r_ankle: [33, 58.5], l_hip: [31.5, 50], l_knee: [31, 54.5], l_ankle: [31, 58.5] } });
const close = (a, b, eps = 1e-6) => assert.ok(Math.abs(a - b) < eps, `${a} vs ${b}`);
const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

test("dragging a knee keeps thigh and shin lengths and carries the ankle", () => {
  const p = stand(), L = G.limbLengths(p.points);
  const q = G.dragJoint(p, "r_knee", [37, 53], L, S);
  close(dist(q.points.r_hip, q.points.r_knee), L["r_hip-r_knee"]);
  close(dist(q.points.r_knee, q.points.r_ankle), L["r_knee-r_ankle"]);
  assert.notDeepEqual(q.points.r_ankle, p.points.r_ankle);
  assert.deepEqual(p.points.r_knee, [33, 54.5]);
});

test("free mode moves only the dragged joint", () => {
  const p = stand(), q = G.dragJoint(p, "r_knee", [37, 53], G.limbLengths(p.points), S, { free: true });
  assert.deepEqual(q.points.r_knee, [37, 53]); assert.deepEqual(q.points.r_ankle, p.points.r_ankle);
});

test("swapping legs twice is identity and flips the front foot", () => {
  const p = stand(); p.points.l_ankle = [36, 58.5];
  assert.equal(G.frontFoot(p.points), "left");
  assert.equal(G.frontFoot(G.swapLegs(p).points), "right");
  assert.deepEqual(G.swapLegs(G.swapLegs(p)), p);
});

test("two-bone IK matches the Python convention", () => {
  const r = G.solveTwoBone([0, 0], [3, 0], 2, 2, 1);
  close(r.elbow[0], 1.5); close(r.elbow[1], Math.sqrt(1.75)); assert.equal(r.reached, true);
  const far = G.solveTwoBone([0, 0], [9, 0], 2, 2, 1);
  assert.deepEqual(far.wrist, [4, 0]); assert.equal(far.reached, false);
});

test("two hands: second wrist sits on the axis and slides within range", () => {
  const L = G.limbLengths(stand().points);
  let p = G.setTwoHand(G.setSword(stand(), true, S), true, S, L);
  const [g, t] = p.sword;
  close(p.points.l_wrist[0], g[0] + G.TWO_HAND_DEFAULT * (t[0] - g[0]));
  p = G.slideSecondHand(p, [200, g[1]], S, L);
  assert.equal(p.grip2, G.GRIP2_RANGE[1]);
});

test("tilting the torso keeps hips and legs and the neck distance", () => {
  const p = stand(), q = G.tiltTorso(p, [36, 42]);
  assert.deepEqual(q.points.r_hip, p.points.r_hip); assert.deepEqual(q.points.l_ankle, p.points.l_ankle);
  const hc = [(p.points.r_hip[0] + p.points.l_hip[0]) / 2, (p.points.r_hip[1] + p.points.l_hip[1]) / 2];
  close(dist(q.points.neck, hc), dist(p.points.neck, hc));
});

test("dragging the sword-hand wrist carries the sword", () => {
  const L = G.limbLengths(stand().points);
  const p = G.setSword(stand(), true, S), q = G.dragJoint(p, "r_wrist", [36, 48], L, S);
  assert.deepEqual(q.sword[0], q.points.r_wrist);
  close(dist(q.sword[0], q.sword[1]), dist(p.sword[0], p.sword[1]));
});
```

- [ ] **Step 2: 실패 확인**
  - Run: `node --test Tools/SpriteForge/tests_js/`
  - Expected: FAIL. `web/pose_geom.js`를 찾을 수 없다.
- [ ] **Step 3: 구현** (`web/pose_geom.js`, 순수 함수, DOM 없음)
- [ ] **Step 4: 통과 확인**
  - Run: `node --test Tools/SpriteForge/tests_js/`
  - Expected: 전부 pass
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 포즈 편집기 계산 모듈(끌기·IK·양손)과 JS 테스트`

### Task 8: 포즈 편집 노드와 화면

**Files:**
- Modify: `__init__.py`: `WEB_DIRECTORY = "./web"`를 항상 정의하고 `__all__`에 넣는다.
- Modify: `nodes.py`: `GAME_SETTINGS`, `GAME_POSES`, `SpriteForgePoseEditor`, 매핑을 더한다.
- Create: `web/pose_editor.js`
- Test: `tests/test_gamepose.py` (추가: 노드가 쓰는 순수 함수)

**Interfaces:**
- Consumes:
  - `load_game_poses`, `parse_game_pose`, `pose_to_dict`, `draw_guide` (Task 1·3)
  - `web/pose_geom.js` (Task 7)
  - 라우트 (Task 6)
- Produces:
  - `gamepose.editor_pose(name, text, pose_json, settings, base) -> Pose`: JSON을 읽고 `text`를 덮어쓴 뒤 `parse_game_pose`를 부른다. JSON이 깨졌으면 `"pose_json"`이 들어간 ValueError다.
  - 노드 `SpriteForgePoseEditor`
    - 표시 이름은 `SpriteForge · 포즈 편집`, 카테고리는 `KEY_CATEGORY`다.
    - 입력:
      - `name`: STRING, 기본 `"g_pose"`, 툴팁 "키프레임 이름 (파일 이름에 쓰임, g_로 시작)"
      - `text`: STRING multiline, 기본은 `g_stand`의 text
      - `pose_json`: STRING, 기본은 `json.dumps(pose_to_dict(GAME_POSES["g_stand"]))`
    - 출력:
      - `guide`: IMAGE 1024²
      - `pose`: SF_POSE
      - `report`: STRING JSON `{"name", "front_foot", "warnings"}`
  - `web/pose_editor.js`
    - `app.registerExtension({name: "SpriteForge.PoseEditor", ...})`
    - 대상 노드는 `nodeData.name === "SpriteForgePoseEditor"`다.
    - import 경로는 `../../scripts/app.js`, `../../scripts/api.js`, `./pose_geom.js`다(파일이 `/extensions/ComfyUI-SpriteForge/` 바로 아래에서 서빙된다).

화면 요구(설계 2절 + "검토 후 정한 것" 4·6, 세부 모양은 만드는 사람이 정한다):
- **캔버스:** DOM 위젯 약 360×360
  - 64칸 격자가 있고 8칸마다 굵은 선이 있다.
  - 땅 줄(`ground_y`)과 선 자세 머리 꼭대기 보조선(`ground_y - height_px`)을 그린다.
- **그리기:**
  - 먼 쪽 `l_*`는 어둡게 먼저, 관객 쪽 `r_*`는 밝게 나중에 그린다.
  - 머리는 타원, 칼은 회백색 굵은 선이다.
  - 발목 옆 라벨: "오른발(가까운 쪽)", "왼발(먼 쪽)"
  - 위쪽 표시: "앞발: 왼발 / 오른발 / 나란히"
  - 두 번째 손이 닿지 않으면 빨갛게 그린다. 팔다리 길이가 ±25%를 넘으면 그 선을 주황으로 그린다.
- **손잡이:**
  - 팔꿈치, 손목, 무릎, 발목
  - 자유 모드일 때 어깨·엉덩이·목·코·눈·귀
  - 엉덩이 중심(몸 전체 이동), 목(상체 기울기)
  - 머리 중심, 머리 크기(타원 오른쪽 아래)
  - 칼끝, 두 번째 손(양손일 때)
- **도구줄:**
  - 프리셋 선택(GET 목록: 기본 세트, 사용자 저장), `불러오기`
    - 불러오면 `name`, `text`, `pose_json` 위젯을 바꾼다.
  - `저장`: `name` 위젯 값으로 POST한다. 결과 이름과 경고를 도구줄에 보이고 목록을 다시 읽는다.
  - `다리 바꾸기`
  - 체크: `칼 없음`, `칼 뒤로`, `날 뒤집기`, `양손`, `땅 딛음`, `자유 모드`
- **저장 방식:**
  - 바뀔 때마다 `pose_json` 위젯 값을 `JSON.stringify(pose)`로 쓰고 캔버스를 dirty로 표시한다.
  - `pose_json` 위젯은 숨긴다(화면 크기 0).
  - `onConfigure`(워크플로 열기) 때 위젯 값에서 다시 읽어 그린다.
- **좌표:** 마우스 px를 `px * 64 / 캔버스 크기`로 칸 좌표로 바꾼다. 칸 밖(0..64)으로는 자른다.

- [ ] **Step 1: 실패하는 테스트 쓰기** (`tests/test_gamepose.py`에 추가)

```python
import json
from spriteforge.gamepose import editor_pose   # 이 파일 맨 위에 이미 game_fixtures import가 있다

def test_editor_pose_takes_the_text_widget_and_validates():
    p = editor_pose("g_my", "a new text", json.dumps(armed()), GAME, base())
    assert p.name == "g_my" and p.text == "a new text" and p.sword is not None

def test_editor_pose_reports_broken_json():
    with pytest.raises(ValueError, match="pose_json"):
        editor_pose("g_my", "t", "{oops", GAME, base())
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_gamepose.py -q`
  - Expected: FAIL. `editor_pose`를 import할 수 없다.
- [ ] **Step 3: 구현**
  - `editor_pose`, 노드 클래스, `__init__.py`, `web/pose_editor.js`를 만든다.
  - 끌기 계산은 모두 `pose_geom.js`를 부른다. 편집기 파일에는 화면과 이벤트만 둔다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`, `node --test Tools/SpriteForge/tests_js/`, `node --check Tools/SpriteForge/web/pose_editor.js`
  - Expected: 전부 PASS, 문법 오류 없음
  - 화면 확인은 Task 14에서 한다.
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 포즈 편집 노드와 노드 안 편집 화면`

### Task 9: 무기 노드

**Files:**
- Create: `spriteforge/weapon.py`
- Modify: `nodes.py`(`SpriteForgeWeapon`)
- Test: `tests/test_weapon.py`

**Interfaces:**
- Consumes:
  - `find_views`, `crop`, `background_color` (turnaround)
  - `keyart._view_mask`(면 마스크)
  - `palette.extract_palette`, `color.oklab`
- Produces:
  - `@dataclass(frozen=True, eq=False) class Weapon`
    - `side: np.ndarray`: RGBA. 손잡이가 왼쪽이고, 축이 수평이며, 무기 크기로 잘라 둔다.
    - `grip: tuple[float, float]`: side 안의 px (x, y)
    - `guard: tuple[float, float] | None`: 날 시작점. 날과 손잡이 색이 구분되지 않으면 `None`이다.
    - `blade_colors: np.ndarray`: (k, 3) uint8, k ≤ 4
    - `length` 속성: `side.shape[1]`
  - 상수: `TIP_BAND = (0.6, 0.95)`(날 색을 뽑을 구간, 길이 비율), `BLADE_MATCH = 0.08`(OKLab 거리), `BLADE_COLUMN = 0.6`(열의 날 색 비율), `NO_GUARD = 0.05`
  - `orient(view_rgb, mask, grip_side) -> np.ndarray`
    - RGBA를 돌려준다.
    - 마스크 화소 좌표의 주축(PCA)을 수평으로 돌린다. RGBA는 BICUBIC으로 돌리고 알파 128 기준으로 이진화한다.
    - 원래 그림에서 `grip_side` 방향에 더 가까운 축 끝을 왼쪽에 둔다.
      - `bottom`: y가 큰 끝, `top`: y가 작은 끝
      - `left`: x가 작은 끝, `right`: x가 큰 끝
    - 무기 상자로 자른다.
  - `blade_palette(side_rgba) -> np.ndarray`: `TIP_BAND` 구간의 불투명 화소를 `extract_palette(max_colors=4)`로 줄인다.
  - `find_guard(side_rgba, colors) -> float | None`
    - 칼끝에서 손잡이 쪽으로 열을 따라간다.
    - 불투명 화소 중 날 색(거리 < `BLADE_MATCH`)이 `BLADE_COLUMN` 이상인 열이 이어지는 동안은 날이다.
    - 날이 처음 시작되는 x를 돌려준다. 그 x < `NO_GUARD * length`면 `None`이다.
  - `read_weapon(rgb, names, side, grip_side="bottom", grip_at=0.12) -> tuple[Weapon, np.ndarray]`
    - 둘째 값은 `weapon_ref`다. 각 면을 원래 방향대로, 배경을 흰색으로 바꿔 왼쪽부터 나란히 놓은 RGB다.
    - 면 이름이 하나면 그림 전체가 그 면이다.
    - `grip`의 x는 `grip_at * length`, y는 그 열의 불투명 화소 중앙이다. `guard`의 y도 같은 방식이다.
  - 노드 `SpriteForgeWeapon`
    - 표시 이름 `SpriteForge · 무기`, 카테고리 `KEY_CATEGORY`
    - 입력:
      - `image`
      - `view_names`: 기본 `"SIDE"`
      - `side`: 기본 `"SIDE"`
      - `grip_side`: `["bottom", "top", "left", "right"]`
      - `grip_at`: FLOAT 0.12, 0~0.9, step 0.01
    - 출력:
      - `weapon_ref`: IMAGE
      - `weapon`: SF_WEAPON
      - `preview`: IMAGE. 흰 바탕 위 옆모습 ×2에 쥐는 점(빨강)과 날 시작점(파랑) 표시.

- [ ] **Step 1: 실패하는 테스트 쓰기** (`tests/test_weapon.py`)

```python
import numpy as np
import pytest
from PIL import Image
from spriteforge.color import oklab
from spriteforge.weapon import find_guard, read_weapon

BROWN, YELLOW, SILVER = (90, 55, 30), (230, 190, 40), (200, 205, 215)

def upright(h=600, w=30, grip=BROWN, guard=YELLOW):
    """A vertical sword, handle at the bottom: grip 25%, guard 3%, blade the rest."""
    a = np.zeros((h, w, 3), np.uint8)
    a[:int(0.72 * h)] = SILVER
    a[int(0.72 * h):int(0.75 * h)] = guard
    a[int(0.75 * h):] = grip
    return a

def sheet(n=4, bg=(240, 240, 240), grip=BROWN, guard=YELLOW):
    img = np.zeros((800, 200 * n, 3), np.uint8) + np.array(bg, np.uint8)
    for i in range(n):
        img[100:700, 85 + 200 * i:115 + 200 * i] = upright(grip=grip, guard=guard)
    return img

def near(colors, rgb, d=0.05):
    return (np.linalg.norm(oklab(colors / 255) - oklab(np.array(rgb, np.float32) / 255), axis=-1) < d).any()

def test_four_upright_views_give_a_horizontal_side_with_the_handle_left():
    w, ref = read_weapon(sheet(), ["SIDE", "EDGE", "FRONT", "BACK"], "SIDE")
    L = w.length
    assert w.side.shape[0] < L / 4 and L == pytest.approx(600, abs=6)
    left = w.side[:, :int(0.2 * L)][w.side[:, :int(0.2 * L), 3] > 0][:, :3].mean(0)
    assert np.abs(left - BROWN).max() < 20
    assert w.guard[0] == pytest.approx(0.28 * L, abs=0.03 * L) and w.grip[0] == pytest.approx(0.12 * L, abs=2)
    assert near(w.blade_colors, SILVER) and not near(w.blade_colors, BROWN)
    assert ref.shape[2] == 3 and (ref[0, 0] == 255).all()

def test_a_tilted_single_view_with_the_handle_on_the_left():
    s = Image.fromarray(upright()).rotate(-70, expand=True, fillcolor=(240, 240, 240))  # handle ends up left
    img = np.asarray(s)
    w, _ = read_weapon(img, ["SIDE"], "SIDE", grip_side="left")
    assert w.side.shape[0] < w.length / 4
    assert np.abs(w.side[:, 5][w.side[:, 5, 3] > 0][:, :3].mean(0) - BROWN).max() < 30

def test_handle_on_top_is_flipped_to_the_left():
    w, _ = read_weapon(sheet()[::-1].copy(), ["A", "B", "C", "D"], "A", grip_side="top")
    assert np.abs(w.side[:, 5][w.side[:, 5, 3] > 0][:, :3].mean(0) - BROWN).max() < 20

def test_a_thin_blade_survives():
    img = np.zeros((800, 1000, 3), np.uint8) + 240
    img[100:700, 490:510] = upright(w=20)  # 2% of the width
    w, _ = read_weapon(img, ["SIDE"], "SIDE")
    assert w.length == pytest.approx(600, abs=6)

def test_transparent_png_on_black_with_a_dark_grip():
    w, _ = read_weapon(sheet(bg=(0, 0, 0), grip=(60, 40, 30)), ["A", "B", "C", "D"], "A")
    assert w.guard is not None and w.length == pytest.approx(600, abs=6)

def test_a_spear_without_a_distinct_grip_has_no_guard():
    w, _ = read_weapon(sheet(grip=SILVER, guard=SILVER), ["A", "B", "C", "D"], "A")
    assert w.guard is None

def test_wrong_view_count_is_an_error():
    with pytest.raises(ValueError, match="views"):
        read_weapon(sheet(3), ["A", "B", "C", "D"], "A")
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_weapon.py -q`
  - Expected: FAIL. 모듈이 없다.
- [ ] **Step 3: 구현.** `weapon.py`와 노드를 만든다. SF_WEAPON은 `Weapon` 객체 그대로 넘긴다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 무기 노드(면 찾기·눕히기·쥐는 점·날 시작점·날 색)`

### Task 10: 참고 그림 합치기

**Files:**
- Create: `spriteforge/references.py`
- Modify: `nodes.py`(`SpriteForgeReferences`)
- Test: `tests/test_references.py`

**Interfaces:**
- Consumes: `compose_game_prompt` (Task 5), `_settings(pose)` (Task 2)
- Produces:
  - `side_by_side(left, right, gap=32, bg=(255, 255, 255)) -> np.ndarray`
    - 키가 작은 쪽을 큰 쪽 키에 맞춰 LANCZOS로 늘린다(비율 유지).
    - 왼쪽, 간격, 오른쪽 순으로 놓고 둘레에 `gap`만큼 여백을 둔다. RGB다.
  - `references(side, front, guide, weapon_ref=None) -> tuple[np.ndarray, np.ndarray, np.ndarray]`
    - 무기가 없으면 `(side, front, guide)` 그대로다.
    - 무기가 있으면 `(side_by_side(side, front), weapon_ref, guide)`다.
  - 노드 `SpriteForgeReferences`
    - 표시 이름 `SpriteForge · 참고 그림 합치기`
    - 입력:
      - 필수: `side`, `front`, `guide`, `pose`, `style`(multiline, 기본 `DEFAULT_KEY_STYLE`)
      - 선택: `weapon_ref`
    - 출력: `image1`, `image2`, `image3`, `prompt`
    - `prompt = compose_game_prompt(pose, _settings(pose), style, weapon=weapon_ref is not None)`

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
import numpy as np
from spriteforge.references import references, side_by_side

def block(h, w, v):
    return np.full((h, w, 3), v, np.uint8)

def test_side_by_side_matches_heights_and_keeps_order():
    out = side_by_side(block(100, 40, 10), block(50, 30, 200), gap=8)
    assert out.shape == (116, 8 + 40 + 8 + 60 + 8, 3)
    assert (out[50, 8 + 20] == 10).all() and (out[50, 8 + 40 + 8 + 30] == 200).all() and (out[0, 0] == 255).all()

def test_without_a_weapon_the_three_pictures_are_unchanged():
    s, f, g = block(10, 5, 1), block(10, 5, 2), block(16, 16, 3)
    assert all(a is b for a, b in zip(references(s, f, g), (s, f, g)))

def test_with_a_weapon_picture_one_has_both_views_and_two_is_the_weapon():
    s, f, g, w = block(10, 5, 1), block(10, 5, 2), block(16, 16, 3), block(4, 20, 4)
    a, b, c = references(s, f, g, w)
    assert a.shape[1] > s.shape[1] + f.shape[1] and b is w and c is g
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_references.py -q`
  - Expected: FAIL. 모듈이 없다.
- [ ] **Step 3: 구현.** 모듈과 노드를 만든다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 참고 그림 합치기 노드(무기 있으면 옆·앞 한 장 + 무기)`

### Task 11: 무기 붙이기

**Files:**
- Create: `spriteforge/overlay.py`
- Modify: `nodes.py`(`SpriteForgeWeaponOverlay`)
- Test: `tests/test_overlay.py`

**Interfaces:**
- Consumes:
  - `Weapon` (Task 9)
  - `sword_samples`, `Pose` (Task 1)
  - `hands` (Task 3)
  - `key_out`, `BG`, `despill` (keyart)
- Produces:
  - 상수: `SECTOR_DEG = 45`, `REACH = 1.2`, `HAND_CELLS = 2`, `ANGLE_WARN = 20`, `MIN_BLADE_CELLS = 2`
  - `find_blade(rgb, mask, pose, settings, colors) -> dict | None`
    - 부채꼴(계획에서 정한 것 7) 안에서 날 색 화소를 고른다. 부채꼴은 쥐는 점에서 포즈 칼 방향 ±`SECTOR_DEG`, 거리 `REACH × 칼 길이` 이내다.
    - 날 색 화소란 `colors` 중 하나와 OKLab 거리가 `weapon.BLADE_MATCH` 미만인 화소다.
    - 그 화소들을 PCA로 직선에 맞춘다.
    - 돌려주는 값: `{"near": (x, y), "far": (x, y), "angle": deg, "pixels": bool mask}`
      - 좌표는 1024 px다.
      - `near`는 포즈 쥐는 점에 가까운 끝이다.
    - 화소가 `MIN_BLADE_CELLS * scale` 길이에 못 미치면 `None`이다.
  - `erase_blade(rgb, mask, pixels, settings) -> tuple[np.ndarray, np.ndarray]`
    - 몸 영역 = `binary_fill_holes(binary_closing(mask & ~pixels, 1칸 원판))`
    - 몸 영역 밖의 날 화소만 배경(`BG`, 마스크 False)으로 바꾼다.
  - `place_weapon(weapon, pose, settings, anchor, use_guard) -> np.ndarray`
    - 1024² RGBA를 돌려준다. 알파는 0/255다. 돌리기와 크기 바꾸기는 NEAREST다(계획에서 정한 것 8).
    - `edge_flip`이면 `side`를 위아래로 뒤집는다.
    - 크기는 (쥐는 점→칼끝 px 길이) / (`length - grip.x`)로 맞춘다.
    - 포즈 방향(쥐는 점→칼끝)으로 돌린다.
    - `use_guard`면 무기의 `guard`를 `anchor`에 두고, 아니면 무기의 `grip`을 `anchor`에 둔다.
  - `overlay_weapon(rgb, pose, settings, weapon) -> tuple[np.ndarray, dict]`
    - 입력과 출력 RGB는 초록 배경 1024²다.
    - info: `{"blade_found": bool, "anchor": [x, y], "angle_diff": float | None, "warnings": [...]}`
    - 규칙:
      - 칼이 없는 포즈면 그대로 돌려주고 경고: `"pose has no sword"`
      - 찾았고 `weapon.guard`가 있으면 anchor = 찾은 `near`, `use_guard`다.
      - 그 밖에는 anchor = 포즈 쥐는 점(손목 px)이다(계획에서 정한 것 3).
      - 못 찾으면 경고: `"blade not found; weapon placed at the wrist"`
      - 각도 차가 `ANGLE_WARN`를 넘으면 경고: `"drawn blade is {d:.0f}° off the pose"`
      - 겹치는 순서:
        - `front`: 무기 화소를 쓴다. 단, 손 원(첫 손 쥐는 점과, 양손이면 두 번째 손목 중심, 반지름 `HAND_CELLS`칸) 안의 캐릭터 화소는 남긴다.
        - `back`: 캐릭터 마스크가 False인 곳에만 쓴다.
  - 노드 `SpriteForgeWeaponOverlay`
    - 표시 이름 `SpriteForge · 무기 붙이기`
    - 입력: `image`, `pose`, `weapon`, 선택 `report`(STRING forceInput)
    - 출력: `image`, `preview`, `report`
    - `report`는 받은 JSON의 `warnings`에 info 경고를 더하고 `weapon_overlay: info`를 넣는다.

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
import numpy as np
import pytest
from game_fixtures import GAME, armed, base
from spriteforge.gamepose import parse_game_pose
from spriteforge.keyart import BG
from spriteforge.overlay import overlay_weapon
from spriteforge.weapon import Weapon

S = GAME.scale
DARK, SIL, BROWN, EDGE = (30, 30, 35), (200, 205, 215), (90, 55, 30), (250, 120, 120)

def weapon(guard=True):
    side = np.zeros((12, 200, 4), np.uint8)
    side[:, :50] = (*BROWN, 255); side[:, 50:] = (*SIL, 255); side[:3, 50:] = (*EDGE, 255)
    return Weapon(side, (24.0, 6.0), (50.0, 6.0) if guard else None, np.array([SIL], np.uint8))

def scene(pose, blade_angle=0.0, blade=True):
    """Body block (the sword-hand wrist is inside it) and, optionally, a silver blade drawn from the grip."""
    rgb = np.zeros((1024, 1024, 3), np.uint8) + np.array(BG, np.uint8)
    rgb[int(pose.points["neck"][1] * S):int(58.5 * S), int(29 * S):int(36 * S)] = DARK
    if blade:
        (gx, gy), (tx, ty) = pose.sword
        a = np.arctan2(ty - gy, tx - gx) + np.radians(blade_angle)
        L = np.hypot(tx - gx, ty - gy) * S
        for t in np.linspace(0.1, 1, 400):
            x, y = gx * S + np.cos(a) * L * t, gy * S + np.sin(a) * L * t
            rgb[int(y) - 5:int(y) + 5, int(x) - 5:int(x) + 5] = SIL
    return rgb

def pose(**kw):
    return parse_game_pose("g_x", armed(**kw), GAME, base())

def colour_at(rgb, x, y):
    return tuple(int(v) for v in rgb[int(y), int(x)])

def test_found_blade_is_replaced_by_the_weapon_reaching_the_pose_tip():
    p = pose()
    out, info = overlay_weapon(scene(p), p, GAME, weapon())
    assert info["blade_found"] and not info["warnings"]
    (gx, gy), (tx, ty) = p.sword
    tip = (gx + 0.85 * (tx - gx), gy + 0.85 * (ty - gy))
    assert np.abs(np.array(colour_at(out, tip[0] * S, tip[1] * S)) - SIL).max() < 25

def test_missing_blade_falls_back_to_the_wrist():
    p = pose()
    out, info = overlay_weapon(scene(p, blade=False), p, GAME, weapon())
    assert not info["blade_found"] and any("not found" in w for w in info["warnings"])
    assert info["anchor"] == pytest.approx([p.sword[0][0] * S, p.sword[0][1] * S], abs=1)

def test_old_blade_outside_the_body_is_erased_but_body_pixels_stay():
    p = pose()
    out, info = overlay_weapon(scene(p, blade_angle=30), p, GAME, weapon())
    assert info["blade_found"] and any("off the pose" in w for w in info["warnings"])
    (gx, gy), (tx, ty) = p.sword
    a = np.arctan2(ty - gy, tx - gx) + np.radians(30)
    L = np.hypot(tx - gx, ty - gy) * S
    assert colour_at(out, gx * S + np.cos(a) * L * 0.95, gy * S + np.sin(a) * L * 0.95) == BG
    assert colour_at(out, 33 * S, 52 * S) == DARK

def test_edge_flip_moves_the_edge_stripe_to_the_other_side():
    a, _ = overlay_weapon(scene(pose(), blade=False), pose(), GAME, weapon())
    b, _ = overlay_weapon(scene(pose(), blade=False), pose(edge_flip=True), GAME, weapon())
    ea, eb = np.argwhere((a == EDGE).all(-1)), np.argwhere((b == EDGE).all(-1))
    (gx, gy), (tx, ty) = pose().sword
    n = np.array([-(ty - gy), tx - gx]); n /= np.linalg.norm(n)
    side = lambda pts: np.sign(((pts[:, ::-1] - np.array([gx * S, gy * S])) @ n).mean())
    assert side(ea) == -side(eb)

def test_front_keeps_the_hand_on_top_and_back_stays_under_the_body():
    p = pose()
    out, _ = overlay_weapon(scene(p, blade=False), p, GAME, weapon())
    gx, gy = p.sword[0]
    assert colour_at(out, gx * S, gy * S) == DARK        # the wrist is inside the body block
    back = pose(sword_layer="back")
    out2, _ = overlay_weapon(scene(back, blade=False), back, GAME, weapon())
    body = (scene(back, blade=False) == DARK).all(-1)
    assert ((out2 == DARK).all(-1) | ~body).all()

def test_no_guard_weapon_is_placed_at_the_wrist_even_when_a_blade_is_found():
    p = pose()
    _, info = overlay_weapon(scene(p), p, GAME, weapon(guard=False))
    assert info["blade_found"] and info["anchor"] == pytest.approx([p.sword[0][0] * S, p.sword[0][1] * S], abs=1)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_overlay.py -q`
  - Expected: FAIL. 모듈이 없다.
- [ ] **Step 3: 구현.** 모듈과 노드를 만든다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 무기 붙이기 노드(칼날 찾기·지우기·붙이기·겹침 순서)`

### Task 12: 고해상도 마무리

**Files:**
- Create: `spriteforge/hires.py`
- Modify: `nodes.py`
  - `SpriteForgeHiResFinish`를 더한다.
  - `SpriteForgeKeySave`의 미리보기 배율을 `max(1, 512 // keyframe.shape[1])`로 바꾼다. 64px은 지금과 같은 8이다.
- Test: `tests/test_hires.py`

**Interfaces:**
- Consumes:
  - `key_out`, `despill`, `GREEN_T`, `BG`, `_ground_row` (keyart)
  - `sword_samples`, `guide_bottom`, `head_top`, `torso_x` (poses)
  - `Weapon.blade_colors`, `weapon.BLADE_MATCH` (Task 9)
- Produces:
  - 상수: `RESOLUTIONS = (512, 576, 640, 704)`, `SCALE_LIMIT = 0.2`, `SWORD_BAND = 1.5`(칸)
  - `sword_pixels(rgb, mask, pose, settings, colors=None) -> np.ndarray`
    - 칼 띠(`sword_samples`에서 `SWORD_BAND`칸 이내) ∩ 마스크 ∩ 색 맞음
    - 색 맞음: `colors`가 있으면 그 색들과의 거리 < `BLADE_MATCH`다. 없으면 은색 = OKLab 채도 < 0.04 이고 L > 0.6.
    - 칼이 없으면 전부 False다.
  - `finish_hires(rgb, pose, settings, resolution, weapon=None) -> tuple[np.ndarray, dict]`
    1. `resolution`이 `RESOLUTIONS`에 없으면 ValueError다.
    2. `mask = key_out(rgb)`, `rgb = despill(rgb)`
    3. 키를 잰다: `body = mask & ~sword_pixels`의 맨 위 행~맨 아래 행. 목표는 `(guide_bottom - head_top) * scale`이다.
    4. `k = 목표 / 잰 키`를 `[1 - SCALE_LIMIT, 1 + SCALE_LIMIT]`로 자른다. 잘렸으면 경고: `"size clamped to ±20% (wanted x{k:.2f})"`
    5. 기준점을 정한다.
       - 땅 딛음: (`torso_x * scale`, `_ground_row`)
       - 공중: 마스크 상자 중심
       - 그 점을 중심으로 RGBA를 k배 한다(1024 캔버스 안에서).
       - 땅 딛음이면 맨 아래 불투명 행을 `_ground_row`에 다시 맞춘다.
    6. R로 줄인다: premultiplied RGBA를 LANCZOS로 줄이고, 알파 128 기준으로 0/255, RGB를 알파로 나눈다. 투명 화소의 RGB는 0이다.
       - 땅 딛음이면 R에서도 맨 아래 불투명 행을 땅 줄 `(ground_y + 1) * R // 64 - 1`에 다시 맞춘다.
    7. info: `{"resolution": R, "scale": k, "warnings": [...]}`
  - 노드 `SpriteForgeHiResFinish`
    - 표시 이름 `SpriteForge · 고해상도 마무리`
    - 입력:
      - `image`, `pose`
      - `resolution`: INT 640, 512~704, step 64
      - 선택: `weapon`, `report`(forceInput)
    - 출력:
      - `keyframe`: SF_KEYFRAME
      - `preview`: IMAGE, 흰 바탕
      - `report`: STRING. 받은 JSON에 경고를 더하고 `hires: info`를 넣는다.

- [ ] **Step 1: 실패하는 테스트 쓰기**

```python
from dataclasses import replace
import numpy as np
import pytest
from game_fixtures import GAME, armed, base
from spriteforge.gamepose import parse_game_pose
from spriteforge.hires import finish_hires
from spriteforge.keyart import BG, _greenness
from spriteforge.poses import guide_bottom, head_top

S = GAME.scale

def figure(pose, k=1.0, sword=False, dy=0):
    """A solid figure as tall as the guide times k, soles on the ground row, plus an optional raised sword."""
    rgb = np.zeros((1024, 1024, 3), np.uint8) + np.array(BG, np.uint8)
    top, bottom = head_top(pose) * S, guide_bottom(pose) * S
    h = (bottom - top) * k
    y1 = int(GAME.ground_y * S + S - 1) + dy
    rgb[int(y1 - h) + 1:y1 + 1, int(29 * S):int(36 * S)] = (30, 30, 35)
    if sword:
        rgb[int(y1 - h) - 120:int(y1 - h), int(34 * S):int(34 * S) + 8] = (200, 205, 215)
    return rgb

def ground_row(R):
    return (GAME.ground_y + 1) * R // 64 - 1

def opaque_rows(rgba):
    return np.nonzero(rgba[..., 3].any(1))[0]

@pytest.mark.parametrize("R", [512, 640, 704])
def test_output_is_binary_alpha_without_green_on_the_ground(R):
    p = base()
    out, info = finish_hires(figure(p, 0.9), p, GAME, R)
    assert out.shape == (R, R, 4) and out.dtype == np.uint8
    assert set(np.unique(out[..., 3])) <= {0, 255}
    assert (_greenness(out[..., :3][out[..., 3] > 0]) <= 0).all()
    assert opaque_rows(out)[-1] == ground_row(R)

def test_a_small_figure_is_scaled_to_the_guide_height():
    p = base()
    out, info = finish_hires(figure(p, 0.9), p, GAME, 640)
    rows = opaque_rows(out)
    want = (guide_bottom(p) - head_top(p)) * 640 / 64
    assert rows[-1] - rows[0] + 1 == pytest.approx(want, abs=2) and info["warnings"] == []

def test_a_much_too_big_figure_is_clamped_and_warned():
    p = base()
    _, info = finish_hires(figure(p, 1.3), p, GAME, 640)
    assert info["scale"] == pytest.approx(0.8) and any("±20%" in w for w in info["warnings"])

def test_a_raised_sword_does_not_change_the_size():
    p = parse_game_pose("g_x", armed(sword=[[33.5, 50.0], [34.0, 20.0]]), GAME, base())
    _, a = finish_hires(figure(p, 0.9), p, GAME, 640)
    _, b = finish_hires(figure(p, 0.9, sword=True), p, GAME, 640)
    assert b["scale"] == pytest.approx(a["scale"], rel=0.01)

def test_airborne_pose_keeps_its_centre():
    p = replace(base(), grounded=False)
    rgb = figure(p, 0.9, dy=-160)
    ys, xs = np.nonzero((rgb != np.array(BG, np.uint8)).any(-1))
    out, _ = finish_hires(rgb, p, GAME, 640)
    oy, ox = np.nonzero(out[..., 3])
    assert (oy.min() + oy.max()) / 2 == pytest.approx((ys.min() + ys.max()) / 2 * 640 / 1024, abs=2)
    assert (ox.min() + ox.max()) / 2 == pytest.approx((xs.min() + xs.max()) / 2 * 640 / 1024, abs=2)

def test_bad_resolution_is_rejected():
    with pytest.raises(ValueError):
        finish_hires(figure(base()), base(), GAME, 600)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_hires.py -q`
  - Expected: FAIL. 모듈이 없다.
- [ ] **Step 3: 구현.** 모듈과 노드를 만들고, KeySave 미리보기 배율을 바꾼다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 고해상도 마무리 노드(크기·땅 줄·R×R 이진 알파)`

### Task 13: 워크플로 빌더

**Files:**
- Modify: `build_keyframe_workflow.py`
- Test: `tests/test_build_keyframe_workflow.py` (추가)

**Interfaces:**
- Consumes:
  - 노드 클래스 이름: `SpriteForgePoseEditor`, `SpriteForgeReferences`, `SpriteForgeWeapon`, `SpriteForgeWeaponOverlay`, `SpriteForgeHiResFinish` (Task 8~12)
  - `gamepose.load_game_poses`, `pose_to_dict`
  - `hires.RESOLUTIONS`
- Produces:
  - `_qwen_chain(api, image_refs: tuple[list, list, list], prompt_ref: list, seed_ref: list, *, steps, cfg, shift, lora_strength) -> list`
    - 10~22번 노드를 `api`에 넣고, 디코드 출력 링크 `["22", 0]`을 돌려준다.
    - 기존 `build_keyframe_api`도 이 함수를 쓰도록 바꾼다. 결과 JSON은 바이트까지 같아야 한다.
  - `build_pose_keyframe_api(turnaround, *, character, pose_name="g_stand", pose=None, text=None, seed=7, folder="", publish=True, resolution=640, weapon=None, weapon_overlay=False, weapon_views="SIDE", weapon_side="SIDE", grip_side="bottom", grip_at=0.12, steps=4, cfg=1.0, shift=3.1, lora_strength=1.0, style=DEFAULT_KEY_STYLE) -> dict`
    - `pose`·`text`가 없으면 `data/poses_game.json`의 `pose_name` 프리셋을 쓴다.
    - 노드 id:
      - `"1"` LoadImage(4면도), `"2"` SpriteForgeTurnaround
      - `"5"` SpriteForgePoseEditor(name, text, pose_json)
      - `"6"` PrimitiveInt 시드
      - `"7"` SpriteForgeReferences(side `["2",0]`, front `["2",1]`, guide `["5",0]`, pose `["5",1]`, style, 무기가 있으면 weapon_ref `["9",0]`)
      - 무기가 있을 때만: `"8"` LoadImage(무기), `"9"` SpriteForgeWeapon
      - Qwen 체인: image1~3 = `["7",0]`, `["7",1]`, `["7",2]`, prompt = `["7",3]`, seed = `["6",0]`
      - `"30"` SpriteForgeKeyFit(image `["22",0]`, pose `["5",1]`)
      - `weapon_overlay`일 때만: `"33"` SpriteForgeWeaponOverlay(image `["30",0]`, pose, weapon `["9",1]`, report `["30",1]`)
      - `"34"` SpriteForgeHiResFinish
        - image는 `["33",0]`, 없으면 `["30",0]`
        - pose, resolution
        - report는 `["33",2]`, 없으면 `["30",1]`
        - 무기가 있으면 weapon `["9",1]`
      - `KEY_SAVE_ID` `"60"` SpriteForgeKeySave(keyframe `["34",0]`, raw `["22",0]`, guide `["5",0]`, report `["34",2]`, pose `["5",1]`, character, seed `["6",0]`, folder, publish)
      - 미리보기: `"40"` 면 찾기, `"41"` 가이드, `"42"` 맞춤 겹침, `"43"` report(`["34",2]`), `"44"` 키프레임, `"46"` 프롬프트(`["7",3]`). 무기가 있으면 `"47"` 무기 미리보기도 둔다.
    - 검증: `resolution`은 `RESOLUTIONS` 안, `weapon_overlay`면 `weapon`이 있어야 함, `pose_name`은 `g_` 접두어. 기존과 같은 범위 검사도 한다.
  - `main()`: `--which {qwen,pose,all}`(기본 all). pose는 다음 두 쌍을 쓴다.
    - `workflows/sprite_forge_pose_keyframe.api.json` / `.json`: 무기 없음
    - `workflows/sprite_forge_pose_weapon_keyframe.api.json` / `.json`: `weapon="sf_weapon.png"`, `weapon_overlay=True`

- [ ] **Step 1: 실패하는 테스트 쓰기** (기존 `by_type`, `one` 도우미를 쓴다)

```python
import hashlib
from build_keyframe_workflow import build_pose_keyframe_api

OLD_API_SHA = "8a1369b710c6ae4a49fc80c9688fcb0f47affebf99b83cd0a0f6f58557f38dd7"  # 바꾸기 전 코드로 잰 값

def test_old_builder_output_is_unchanged():
    api = build_keyframe_api("sf_hoodie_turnaround.png", "punch", character="hoodie", seed=11)
    assert hashlib.sha256(json.dumps(api, sort_keys=True, ensure_ascii=False).encode()).hexdigest() == OLD_API_SHA

def test_pose_workflow_feeds_qwen_from_the_reference_node():
    api = build_pose_keyframe_api("t.png", character="hoodie")
    refs, _ = one(api, "SpriteForgeReferences")
    pos = next(n for _, n in by_type(api, "TextEncodeQwenImageEditPlus") if n["inputs"]["prompt"] == [refs, 3])
    assert [pos["inputs"][f"image{i}"] for i in (1, 2, 3)] == [[refs, 0], [refs, 1], [refs, 2]]
    assert not by_type(api, "SpriteForgeWeapon") and "weapon_ref" not in api[refs]["inputs"]

def test_fit_then_hires_then_save_with_the_report_chain():
    api = build_pose_keyframe_api("t.png", character="hoodie", resolution=576)
    fit, _ = one(api, "SpriteForgeKeyFit"); fin, f = one(api, "SpriteForgeHiResFinish")
    assert f["inputs"]["image"] == [fit, 0] and f["inputs"]["report"] == [fit, 1] and f["inputs"]["resolution"] == 576
    save = api[KEY_SAVE_ID]["inputs"]
    assert save["keyframe"] == [fin, 0] and save["report"] == [fin, 2]
    assert not by_type(api, "PixelOEPixelize+")

def test_weapon_and_overlay_are_wired_in_order():
    api = build_pose_keyframe_api("t.png", character="hoodie", weapon="w.png", weapon_overlay=True)
    wpn, _ = one(api, "SpriteForgeWeapon"); ov, o = one(api, "SpriteForgeWeaponOverlay")
    fit, _ = one(api, "SpriteForgeKeyFit"); fin, f = one(api, "SpriteForgeHiResFinish"); refs, r = one(api, "SpriteForgeReferences")
    assert r["inputs"]["weapon_ref"] == [wpn, 0] and o["inputs"]["image"] == [fit, 0] and o["inputs"]["weapon"] == [wpn, 1]
    assert f["inputs"]["image"] == [ov, 0] and f["inputs"]["report"] == [ov, 2] and f["inputs"]["weapon"] == [wpn, 1]

def test_pose_editor_gets_the_preset_and_seed_is_shared():
    api = build_pose_keyframe_api("t.png", character="hoodie", pose_name="g_combo2", seed=5)
    ed, e = one(api, "SpriteForgePoseEditor")
    assert e["inputs"]["name"] == "g_combo2" and json.loads(e["inputs"]["pose_json"])["sword"] is not None
    sampler = one(api, "KSampler")[1]["inputs"]["seed"]
    assert sampler == api[KEY_SAVE_ID]["inputs"]["seed"] and api[sampler[0]]["inputs"]["value"] == 5

@pytest.mark.parametrize("kw", [{"resolution": 600}, {"weapon_overlay": True}, {"pose_name": "punch"}])
def test_bad_pose_workflow_values_are_rejected(kw):
    with pytest.raises(ValueError):
        build_pose_keyframe_api("t.png", character="hoodie", **kw)
```

- [ ] **Step 2: 실패 확인**
  - Run: `$PY -m pytest Tools/SpriteForge/tests/test_build_keyframe_workflow.py -q`
  - Expected: FAIL. `build_pose_keyframe_api`를 import할 수 없다. `test_old_builder_output_is_unchanged`는 import만 고치면 통과한다.
- [ ] **Step 3: 구현**
  - `_qwen_chain`을 떼어 내고 두 빌더를 만든다.
  - `main`의 `--which`를 만든다. UI 파일은 Task 14에서 서버를 띄워 만든다.
- [ ] **Step 4: 통과 확인**
  - Run: `$PY -m pytest Tools/SpriteForge -q`
  - Expected: 전부 PASS
- [ ] **Step 5: 커밋**
  - 메시지: `SpriteForge: 포즈 편집 키프레임 워크플로 빌더(무기·붙이기 선택)`

### Task 14: README, 워크플로 파일, 화면 확인

**Files:**
- Modify: `README.md`
- Create:
  - `workflows/sprite_forge_pose_keyframe.api.json`, `.json`
  - `workflows/sprite_forge_pose_weapon_keyframe.api.json`, `.json`

**Interfaces:**
- Consumes: 모든 노드(Task 8~12), 빌더(Task 13)
- Produces: 문서와 워크플로 파일

- [ ] **Step 1: README에 "포즈 편집으로 고해상도 키프레임 만들기" 절을 쓴다.**
  - 설계 문서 경로
  - 새 노드 5개 표
  - 편집기 사용법:
    - 손잡이
    - 버튼: 프리셋, 저장, 다리 바꾸기, 칼, 양손, 자유 모드
    - 앞발 표시
    - 왼발·오른발의 뜻
  - 사용자 프리셋 파일과 백업
  - `rescale_poses.py` 사용법
  - **GPT 무기 4면도 프롬프트**(영어, 그대로 쓴다):
    > A weapon turnaround sheet of one katana for a 2D game character: four views of the same weapon standing upright side by side from left to right (flat side, edge, front, back), handle at the bottom and tip at the top, all the same size, plain solid light grey background, no shadows, no text, no labels, flat cel shading with a clean dark outline.
  - 영상 단계 연결(설계 7절): 고해상도 키프레임 2~5장, `input_cell = grid = R/64`, `downscale = 0`. 결과는 64×64 정리 프레임과 R×R 원본이다.
  - 개발 절에 `$PY` 테스트 명령과 `node --test` 명령을 넣는다.
- [ ] **Step 2: ComfyUI를 창 없이 낮은 우선순위로 띄운다.**
  - `gaming-mode`의 `run-quiet.ps1`로 다음 줄을 백그라운드에서 돌린다: `"%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Installs\ComfyUI\ComfyUI\.venv\Scripts\python.exe" -s ComfyUI\main.py --disable-auto-launch --listen 127.0.0.1 --port 8188`
  - 작업 폴더는 `%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Installs\ComfyUI`다.
  - 모델 경로와 input·output 인자는 이전에 쓰던 `comfy_server.cmd`(스크래치)와 같게 한다.
  - 기동 로그에서 SpriteForge 로드 오류가 없는지 본다.
- [ ] **Step 3: UI 워크플로 파일을 만든다.**
  - Run: `$PY Tools/SpriteForge/build_keyframe_workflow.py --which pose`
  - Expected: `wrote …/workflows`, 4개 파일 생성
- [ ] **Step 4: 내장 브라우저로 `http://127.0.0.1:8188` 화면을 확인한다.**
  - `sprite_forge_pose_keyframe.json`을 불러와서 다음을 본다(설계 8절).
    1. 노드가 뜨는지
    2. 관절, 칼끝, 엉덩이 중심, 목을 끌 수 있는지. 길이가 유지되는지
    3. 프리셋 불러오기와 저장(`g_` 붙음, 목록에 나타남)
    4. 다리 바꾸기와 앞발 표시
    5. 양손 켜기, 두 번째 손 미끄러뜨리기, 칼끝을 돌리면 두 번째 팔이 따라오는지
    6. 워크플로를 저장했다가 다시 열어도 포즈가 그대로인지
    7. 무기 워크플로 파일이 오류 없이 열리는지
  - 각 항목마다 스크린샷을 스크래치에 남긴다.
  - 문제를 찾으면 고친다. `pose_geom.js` 계산 문제면 JS 테스트를 먼저 쓴다(RED→GREEN). 화면 문제는 고친 뒤 다시 확인한다.
- [ ] **Step 5: 확인이 끝나면 서버를 끈다. 테스트를 다시 돌리고 커밋한다.**
  - Run: `$PY -m pytest Tools/SpriteForge -q`, `node --test Tools/SpriteForge/tests_js/`
  - Expected: 전부 PASS
  - 메시지: `SpriteForge: 포즈 편집 워크플로 파일과 README`

### Task 15: 실제 생성과 사용자 검사

**Files:**
- Modify: `README.md`(성능·품질 메모)

**Interfaces:**
- Consumes: `build_pose_keyframe_api` (Task 13), `make_character.ComfyClient`

- [ ] **Step 1: ComfyUI를 Task 14 Step 2처럼 띄운다.**
- [ ] **Step 2: 무기 없이 두 포즈를 뽑는다.**
  - 4면도 `sf_hoodie_turnaround.png`(GPT 게임 비율 4면도. input에 없으면 `data/pose_refs/game_combo/turnaround.png`를 input에 복사한다)로 두 포즈를 뽑는다.
    - 예비 자세: `g_combo1`
    - 1타 끝: `g_combo2`
  - 설정은 R=640, 시드 7이다.
  - 스크래치 스크립트에서 `ComfyClient(...).run(build_pose_keyframe_api(...))`로 돌린다.
  - 걸린 시간과 최대 VRAM을 적는다.
- [ ] **Step 3: 두 키프레임(×1)과 report 경고를 사용자에게 보낸다(SendUserFile, 한국어 설명).**
- [ ] **Step 4: GPT로 무기 4면도를 만든다.**
  - Claude in Chrome의 ChatGPT를 쓰고, README의 프롬프트에 캐릭터 칼 설명을 넣는다.
  - 이전과 같은 방식으로 받는다: 생성 이미지 보기 → `zoom` 캡처.
  - **사용자 검사 지점:** 그림을 사용자에게 보내고 승인을 기다린다(사용자 규칙). 승인 전에는 파이프라인에 넣지 않는다.
- [ ] **Step 5: 승인 뒤 무기를 넣어 뽑는다.**
  - 그림을 ComfyUI input에 `sf_weapon.png`로 넣는다.
  - `g_combo2`를 무기 넣고 두 번 뽑는다: 붙이기 끔, 붙이기 켬.
  - 결과와 경고를 사용자에게 보낸다.
- [ ] **Step 6: 서버를 끈다. README 성능·품질 메모에 측정값과 관찰을 적는다.**
  - 측정값: 640² 생성 시간, VRAM
  - 관찰: 앞발이 맞았는지, 몸·옷 유지, 무기 붙이기 결과
  - 커밋 메시지: `SpriteForge: 포즈 편집 키프레임 실제 생성 측정값`
