# SpriteForge 애니메이션 시트 워크플로 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 도트풍 키프레임 2~5장을 넣으면 Wan 2.2 첫·끝 프레임 영상으로 사이를 채운다. 그 결과를 격자·팔레트로 정리한 가로 시트, 개별 프레임, `.aseprite`로 만드는 ComfyUI 워크플로를 만든다.

**Architecture:** `Tools/SpriteForge/spriteforge/`는 numpy와 Pillow만 쓰는 순수 Python 코어다. 캔버스, 팔레트, 프레임 선택, 정리, 내보내기, Aseprite를 담당한다. `nodes.py`는 이 코어를 감싸는 얇은 ComfyUI 노드다. ComfyUI `custom_nodes`에서는 디렉터리 정션으로 이 폴더를 불러온다. 워크플로 JSON은 `build_workflow.py`가 API 형식으로 만들고, UI 형식은 ComfyUI 프런트엔드로 변환해 저장한다.

**Tech Stack:** Python 3.12(개발·테스트 venv) / 3.13(ComfyUI .venv), numpy, Pillow, pytest, ComfyUI v0.34.6, ComfyUI-GGUF, Wan 2.2 I2V A14B GGUF, Aseprite 1.3.18 CLI + Lua, PowerShell 5.1.

**Spec:** `Docs/superpowers/specs/2026-11-18-animation-sheet-workflow-design.md`

## Global Constraints

- `spriteforge/` 코어는 numpy와 Pillow만 import한다. torch, ComfyUI, scipy는 쓰지 않는다. `nodes.py`만 torch·`folder_paths`를 쓴다.
- 도구는 Unity `Assets/`에 아무것도 쓰지 않는다. 출력은 ComfyUI output 아래 `SpriteForge/<name>_<YYYYMMDD_HHMMSS>/`이다.
- `name`은 `^[A-Za-z0-9_-]{1,80}$`이다.
- 키프레임은 닫는 키프레임을 포함해 2~5장이고, 구간 S는 1~4다. `loop`이면 키프레임 1을 끝에 자동으로 붙인다.
- 기본값: `frames` 8, `fps` 12, `segment_frames` 33(4n+1), `max_colors` 64, `despeckle` 0.035, `use_source_keyframes` 켬, `open_in_aseprite` 켬, `input_cell` 1, `grid` 0(자동).
- 알파 0.5 기준은 uint8 알파 128 이상을 불투명으로 본다.
- 캔버스는 프레임 × G를 16의 배수로 올린 크기다. 패딩은 오른쪽·아래에 붙인다.
  - 자동 G는 `frame_w·G`, `frame_h·G` 중 짧은 변이 480 이상이 되는 가장 작은 정수다.
  - 짧은 변이 480 미만이거나 긴 변이 1280을 넘으면 경고한다.
- 배경 후보는 (255,0,255), (0,255,0), (0,0,255)다. 팔레트와의 최소 OKLab 거리가 `BG_WARN_DISTANCE = 0.15` 미만이면 경고한다.
- 샘플링 기본값(공식 템플릿 `video_wan2_2_14B_flf2v` 4단계 LoRA 경로):
  - 공통: ModelSamplingSD3 shift 5, LoRA 강도 1.0.
  - 고노이즈 KSamplerAdvanced: add_noise enable, steps 4, cfg 1, euler, simple, start 0, end 2, return_with_leftover_noise enable.
  - 저노이즈 KSamplerAdvanced: add_noise disable, steps 4, cfg 1, euler, simple, start 2, end 10000, return_with_leftover_noise disable.
  - 구간 i(0부터)의 시드는 seed + i다.
- 모델 파일 다운로드(약 25~29GB)는 파일 목록·출처·크기를 사용자에게 보여 주고 "예"를 받은 뒤에만 한다.
- 테스트 키프레임(`Assets/Art`, `Assets/_Game/Art`)과 생성물은 커밋하지 않고 외부에 올리지 않는다(재배포 제한 라이선스 포함).
- 커밋 메시지는 저장소 관례대로 한국어로 쓰고, 끝에 `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`를 붙인다.
- 경로
  - ComfyUI 루트: `%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Installs\ComfyUI\ComfyUI`
  - ComfyUI Python: `<루트>\.venv\Scripts\python.exe`
  - 모델: `%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Shared\models`
  - 입력: `%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Shared\input`
  - 서버: `http://127.0.0.1:8188`
  - Aseprite: `D:\SteamLibrary\steamapps\common\Aseprite\Aseprite.exe`
- 개발 venv: `Library/SpriteForge/venv`(gitignore된 `Library/` 아래). 테스트 명령은 저장소 루트에서 실행한다: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge -q`

## Review Focus

1. **반투명 안티에일리어싱 가장자리의 키프레임**: 알파 128 미만은 배경으로 보고 팔레트에 넣지 않는다(Task 1, 2 테스트).
2. **알파가 없는 RGB PNG 키프레임**: 투명 픽셀이 하나도 없으면 "투명 배경 PNG가 필요하다"는 오류로 멈춘다. 배경색이 팔레트에 섞이면 안 된다(Task 6 테스트).
3. **세 배경 후보와 모두 가까운 색을 쓰는 캐릭터**(보라·청록 몬스터 등): 멈추지 않고 진행하되 report에 배경 경고를 남긴다(Task 1, 6 테스트).
4. **영상이 캐릭터 가장자리를 배경색 쪽으로 물들이는 경우**: 배경 표가 칸의 과반일 때만 투명으로 하고, 나머지는 팔레트 색으로 남긴다(Task 4 테스트).
5. **출력 경로에 공백·한글이 있는 경우**(`OneDrive\바탕 화면` 등): Aseprite 호출은 셸 없이 인자 리스트로 해서 그대로 동작해야 한다(Task 5 테스트).

---

### Task 1: 개발 환경, 색 공간, 팔레트

**Files:**
- Create: `Tools/SpriteForge/pytest.ini`, `Tools/SpriteForge/requirements-dev.txt`, `Tools/SpriteForge/spriteforge/__init__.py`(빈 파일), `Tools/SpriteForge/spriteforge/color.py`, `Tools/SpriteForge/spriteforge/palette.py`, `Tools/SpriteForge/tests/helpers.py`
- Modify: `.gitignore`(끝에 `__pycache__/`, `.pytest_cache/` 추가)
- Test: `Tools/SpriteForge/tests/test_palette.py`

**Interfaces:**
- Produces:
  - `color.oklab(rgb: np.ndarray) -> np.ndarray`: float 0..1, 형태 (...,3)
  - `color.nearest_index(rgb_u8: np.ndarray, palette_u8: np.ndarray) -> np.ndarray[int32]`: 입력 형태 (...,3), 8192개 단위로 나눠 계산
  - `palette.extract_palette(images_rgba: list[np.ndarray], max_colors: int = 64, alpha_threshold: int = 128) -> np.ndarray`: (P,3) uint8, 행 단위 정렬
  - `palette.pick_background(palette: np.ndarray) -> tuple[tuple[int,int,int], float]`: (배경색, 최소 OKLab 거리)
  - `palette.BACKGROUND_CANDIDATES`, `palette.BG_WARN_DISTANCE = 0.15`
  - `tests/helpers.make_sprite() -> np.ndarray`: (16,16,4) uint8. 서로 OKLab 0.1 이상 떨어진 5색 (20,20,30), (230,180,140), (200,40,40), (40,80,200), (250,250,250)을 쓰고, 고립된 1픽셀이 최소 2개 있으며, 나머지는 (0,0,0,0)이다. 좌우 가장자리 2열과 아래 1행은 투명이다(`np.roll` 이동 테스트용). `helpers.make_sprite_b()`는 같은 5색으로 팔 위치만 다른 두 번째 포즈다.

- [ ] **Step 1: 개발 venv를 만든다**

`requirements-dev.txt`: `numpy>=2.0`, `Pillow>=11`, `pytest>=8`. `pytest.ini`: `[pytest]`, `pythonpath = .`, `testpaths = tests`.
Run: `py -3.12 -m venv Library/SpriteForge/venv && Library/SpriteForge/venv/Scripts/python.exe -m pip install -r Tools/SpriteForge/requirements-dev.txt`
Expected: `Successfully installed` … numpy, Pillow, pytest

- [ ] **Step 2: 실패하는 테스트를 쓴다**

```python
from spriteforge.palette import extract_palette, pick_background, BG_WARN_DISTANCE

def px(rows):  # rows: list[list[tuple(r,g,b,a)]]
    return np.array(rows, np.uint8)

def test_extract_palette_returns_exact_colors_when_under_limit():
    img = px([[(10,20,30,255), (200,0,0,255)], [(10,20,30,255), (0,0,0,0)]])
    assert [tuple(c) for c in extract_palette([img])] == [(10,20,30), (200,0,0)]

def test_extract_palette_ignores_semi_transparent():
    img = px([[(0,255,0,127), (9,9,9,128)]])
    assert [tuple(c) for c in extract_palette([img])] == [(9,9,9)]

def test_extract_palette_unions_all_keyframes():
    a = px([[(1,2,3,255)]]); b = px([[(200,100,50,255)]])
    assert len(extract_palette([a, b])) == 2

def test_extract_palette_reduces_to_limit_deterministically():
    g = np.zeros((10,10,4), np.uint8); g[..., 0] = np.arange(100).reshape(10,10)*2; g[..., 3] = 255
    p1, p2 = extract_palette([g], max_colors=8), extract_palette([g], max_colors=8)
    assert len(p1) <= 8 and p1.dtype == np.uint8 and np.array_equal(p1, p2)

def test_pick_background_avoids_palette():
    bg, _ = pick_background(np.array([(255,0,255), (250,10,250)], np.uint8))
    assert bg != (255,0,255)
    bg, _ = pick_background(np.array([(10,250,10)], np.uint8))
    assert bg != (0,255,0)

def test_pick_background_reports_close_candidates():
    _, d = pick_background(np.array([(255,0,255), (0,255,0), (0,0,255)], np.uint8))
    assert d < BG_WARN_DISTANCE
```

- [ ] **Step 3: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_palette.py -v`
Expected: FAIL (`ModuleNotFoundError: spriteforge.palette`)

- [ ] **Step 4: `color.py`, `palette.py`, `tests/helpers.py`를 구현한다**

`oklab`과 군집화는 이 PC의 `custom_nodes/comfyui_pixel_structure/core.py`의 `oklab`, `palette_from`(OKLab, 커버리지 우선 시드, 가중 k-means 16회)을 옮겨 쓴다. 고유 색이 `max_colors` 이하이면 군집 없이 그대로 반환한다. 반환 전에 `np.unique(axis=0)`로 정렬한다.

- [ ] **Step 5: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_palette.py -v`
Expected: 6 passed

- [ ] **Step 6: 커밋한다**

```bash
git add .gitignore Tools/SpriteForge/pytest.ini Tools/SpriteForge/requirements-dev.txt Tools/SpriteForge/spriteforge Tools/SpriteForge/tests
git commit -m "SpriteForge: 개발 환경, OKLab 색 공간, 키프레임 팔레트·배경색 선택"
```

### Task 2: 캔버스 계산과 키프레임 배치

**Files:**
- Create: `Tools/SpriteForge/spriteforge/canvas.py`
- Test: `Tools/SpriteForge/tests/test_canvas.py`

**Interfaces:**
- Consumes: 없음
- Produces:
  - `@dataclass(frozen=True) CanvasPlan(frame_w: int, frame_h: int, grid: int, canvas_w: int, canvas_h: int, warnings: tuple[str, ...])`
  - `frame_size(width: int, height: int, input_cell: int) -> tuple[int, int]`: 나누어떨어지지 않으면 ValueError
  - `auto_grid(frame_w: int, frame_h: int, min_short: int = 480) -> int`
  - `plan_canvas(frame_w: int, frame_h: int, grid: int = 0) -> CanvasPlan`: grid 0이면 자동
  - `place_keyframe(rgba: np.ndarray, input_cell: int, plan: CanvasPlan, background: tuple[int,int,int]) -> np.ndarray`: 결과 (canvas_h, canvas_w, 3) uint8, 내용은 원점(왼쪽 위)부터

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
def test_frame_size():
    assert frame_size(64, 64, 1) == (64, 64)
    assert frame_size(512, 512, 8) == (64, 64)
    with pytest.raises(ValueError): frame_size(50, 37, 2)

def test_auto_grid():
    assert auto_grid(64, 64) == 8 and auto_grid(50, 37) == 13 and auto_grid(480, 480) == 1

def test_plan_canvas_pads_to_16():
    p = plan_canvas(50, 37)
    assert (p.grid, p.canvas_w, p.canvas_h, p.warnings) == (13, 656, 496, ())

def test_plan_canvas_warnings():
    assert plan_canvas(64, 64, grid=4).warnings      # short side 256
    assert plan_canvas(64, 64, grid=24).warnings     # long side 1536
    assert plan_canvas(64, 64, grid=8).warnings == ()

def test_place_keyframe_nearest_upscale_and_padding():
    rgba = np.array([[(255,0,0,255), (0,0,0,0)]], np.uint8)          # 2x1
    c = place_keyframe(rgba, 1, plan_canvas(2, 1, grid=3), (0,255,0))
    assert c.shape == (16, 16, 3)
    assert (c[0:3, 0:3] == (255,0,0)).all() and (c[0:3, 3:] == (0,255,0)).all() and (c[3:] == (0,255,0)).all()

def test_place_keyframe_binarizes_alpha():
    rgba = np.array([[(9,9,9,127), (9,9,9,128)]], np.uint8)
    c = place_keyframe(rgba, 1, plan_canvas(2, 1, grid=1), (255,0,255))
    assert tuple(c[0,0]) == (255,0,255) and tuple(c[0,1]) == (9,9,9)

def test_place_keyframe_input_cell_down_and_up():
    logical = np.array([[(255,0,0,255), (0,0,255,255)]], np.uint8)
    big = np.repeat(np.repeat(logical, 4, 0), 4, 1)                  # input_cell 4
    c = place_keyframe(big, 4, plan_canvas(2, 1, grid=2), (0,255,0))
    assert (c[0:2, 0:2] == (255,0,0)).all() and (c[0:2, 2:4] == (0,0,255)).all()
    mid = np.repeat(np.repeat(logical, 2, 0), 2, 1)                  # input_cell 2 -> grid 4
    c = place_keyframe(mid, 2, plan_canvas(2, 1, grid=4), (0,255,0))
    assert (c[0:4, 0:4] == (255,0,0)).all() and (c[0:4, 4:8] == (0,0,255)).all()
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_canvas.py -v`
Expected: FAIL (`ModuleNotFoundError: spriteforge.canvas`)

- [ ] **Step 3: `canvas.py`를 구현한다**

`place_keyframe`의 배율은 `grid / input_cell`이다.
- 정수배 확대: `np.repeat`
- 그 밖(축소, 정수가 아닌 배율): Pillow `Image.BOX`로 (frame_w·G, frame_h·G)에 맞춘다.

RGB와 알파를 같은 방식으로 리샘플한 뒤 알파 128 이상만 불투명으로 하고, 나머지는 배경색으로 채운다. 경고 문구는 한국어로 쓰고 추천 G를 넣는다.

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_canvas.py -v`
Expected: 7 passed

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/spriteforge/canvas.py Tools/SpriteForge/tests/test_canvas.py
git commit -m "SpriteForge: 영상 캔버스 계산과 키프레임 배치"
```

### Task 3: 구간 이어 붙이기와 프레임 선택

**Files:**
- Create: `Tools/SpriteForge/spriteforge/sampling.py`
- Test: `Tools/SpriteForge/tests/test_sampling.py`

**Interfaces:**
- Produces:
  - `@dataclass(frozen=True) Pick(index: int, segment: int, keyframe: int | None)`
  - `stitch(segments: list[np.ndarray]) -> np.ndarray`: 각 구간 (F_i,H,W,3). 구간 i>0의 첫 프레임은 버린다.
  - `plan_picks(segment_lengths: list[int], frames: int, loop: bool) -> list[Pick]`: index 오름차순

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
def seg(values):
    return np.stack([np.full((1,1,3), v, np.uint8) for v in values])

def test_stitch_drops_boundary_duplicates():
    out = stitch([seg(range(0, 5)), seg(range(4, 9))])
    assert [int(f[0,0,0]) for f in out] == list(range(9))

def idx(picks): return [p.index for p in picks]
def kfs(picks): return [p.keyframe for p in picks]

def test_single_segment():
    p = plan_picks([33], 4, loop=False)
    assert idx(p) == [0, 11, 21, 32] and kfs(p) == [0, None, None, 1]

def test_loop_drops_closing_keyframe():
    p = plan_picks([33, 33], 8, loop=True)
    assert idx(p) == [0, 8, 16, 24, 32, 40, 48, 56]
    assert kfs(p) == [0, None, None, None, 1, None, None, None]

def test_remainder_goes_to_earlier_segments():
    assert idx(plan_picks([33, 33, 33], 8, loop=False)) == [0, 11, 21, 32, 48, 64, 80, 96]

def test_keyframes_only():
    assert idx(plan_picks([33, 33], 2, loop=True)) == [0, 32]

def test_too_few_frames():
    with pytest.raises(ValueError): plan_picks([33, 33], 2, loop=False)

def test_too_many_inbetweens_for_segment():
    with pytest.raises(ValueError): plan_picks([5], 6, loop=False)
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_sampling.py -v`
Expected: FAIL (`ModuleNotFoundError`)

- [ ] **Step 3: `sampling.py`를 구현한다**

```
o_0 = 0, o_{i+1} = o_i + len_i - 1        # 키프레임 k의 위치 = o_k (k = 0..S)
Ks = S+1 (loop가 아니면) | S (loop)       # 시트에 넣는 키프레임 o_0..o_{Ks-1}
M = frames - Ks;  frames < Ks -> ValueError
구간 i의 중간 프레임 수 m_i = M//S + (1 if i < M%S else 0);  m_i > len_i-2 -> ValueError
구간 i의 j번째(1..m_i) 위치 = o_i + floor((len_i-1)*j/(m_i+1) + 0.5)    # round() 금지(은행원 반올림)
Pick.segment: 구간 i의 중간 프레임과 키프레임 o_i는 i, 마지막 키프레임 o_S는 S-1
```

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_sampling.py -v`
Expected: 7 passed

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/spriteforge/sampling.py Tools/SpriteForge/tests/test_sampling.py
git commit -m "SpriteForge: 구간 이어 붙이기와 키프레임 포함 프레임 선택 규칙"
```

### Task 4: 격자·팔레트 정리와 진단

**Files:**
- Create: `Tools/SpriteForge/spriteforge/clean.py`
- Test: `Tools/SpriteForge/tests/test_clean.py`

**Interfaces:**
- Consumes: `canvas.CanvasPlan`, `canvas.place_keyframe`, `canvas.plan_canvas`, `color.nearest_index`, `color.oklab`, `palette.extract_palette`, `helpers.make_sprite`
- Produces:
  - `clean_frame(canvas: np.ndarray, plan: CanvasPlan, palette: np.ndarray, background: tuple[int,int,int], despeckle: float = 0.035) -> np.ndarray`: (frame_h, frame_w, 4) uint8, 투명 픽셀은 (0,0,0,0)
  - `validate_frame(rgba: np.ndarray, palette: np.ndarray) -> None`: 위반하면 ValueError
  - `diagnose(frames: list[np.ndarray], keyframe_slots: list[int]) -> list[dict]`: 키는 `index`, `bbox` ([x0,y0,x1,y1] 또는 None), `centroid` ([x,y]), `bottom`(가장 아래 불투명 행), `d_centroid`, `d_bottom`. 변화량 기준은 `keyframe_slots[0]` 프레임이다.

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
BG = (255, 0, 255)

def degrade(c):
    img = Image.fromarray(c).filter(ImageFilter.GaussianBlur(1.5))
    a = np.asarray(img).astype(np.float32) + np.random.default_rng(0).normal(0, 8, c.shape)
    a[..., 0] += 6
    return np.clip(a, 0, 255).astype(np.uint8)

@pytest.mark.parametrize("despeckle", [0.0, 0.035])
def test_clean_recovers_degraded_sprite(despeckle):
    s = make_sprite(); plan = plan_canvas(16, 16, grid=8); pal = extract_palette([s])
    out = clean_frame(degrade(place_keyframe(s, 1, plan, BG)), plan, pal, BG, despeckle)
    assert np.array_equal(out, s)          # 허용 오차 0: 합성 열화는 칸 중심을 보존한다
    validate_frame(out, pal)

@pytest.mark.parametrize("bg_pixels,opaque", [(25, True), (32, True), (39, False)])
def test_fringe_majority_rule(bg_pixels, opaque):
    plan = plan_canvas(1, 1, grid=8); c = np.zeros((16, 16, 3), np.uint8); c[:] = BG
    cell = np.full((64, 3), (200, 40, 40), np.uint8); cell[:bg_pixels] = BG
    c[:8, :8] = cell.reshape(8, 8, 3)
    out = clean_frame(c, plan, np.array([(200, 40, 40)], np.uint8), BG, 0.0)
    assert (out[0, 0, 3] == 255) == opaque

def test_clean_crops_padding():
    plan = plan_canvas(50, 37, grid=13)
    out = clean_frame(np.full((496, 656, 3), BG, np.uint8), plan, np.array([(1,2,3)], np.uint8), BG)
    assert out.shape == (37, 50, 4) and (out == 0).all()

def test_validate_frame_rejects():
    pal = np.array([(1,2,3)], np.uint8)
    with pytest.raises(ValueError): validate_frame(np.array([[(1,2,3,128)]], np.uint8), pal)
    with pytest.raises(ValueError): validate_frame(np.array([[(9,9,9,255)]], np.uint8), pal)

def test_diagnose_reports_shift_and_empty():
    s = make_sprite(); shifted = np.roll(s, 2, axis=1); empty = np.zeros_like(s)
    d = diagnose([s, shifted, empty], keyframe_slots=[0])
    assert d[1]["d_centroid"][0] == pytest.approx(2.0) and d[1]["d_bottom"] == 0
    assert d[2]["bbox"] is None
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_clean.py -v`
Expected: FAIL (`ModuleNotFoundError`)

- [ ] **Step 3: `clean.py`를 구현한다**

```
crop -> (frame_h·G, frame_w·G)
labels = nearest_index(pixels, palette + [background])          # 인덱스 P = 배경
칸마다 counts[0..P]; counts[P]*2 > G*G -> 투명
나머지: argmax(counts[:P]), 동점이면 칸 중심 픽셀 라벨, 그다음 낮은 인덱스
despeckle > 0: 불투명 칸 중 4방향 불투명 이웃 3개 이상이 같은 다른 색이고
               OKLab 거리 <= despeckle이면 그 색으로 (2회, 동시 갱신, 알파 불변)
               — comfyui_pixel_structure core.clean_labels를 옮겨 쓴다
```

`diagnose`의 무게중심은 불투명 픽셀 좌표의 평균이다. `bbox`의 x1, y1은 포함 좌표다.

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_clean.py -v`
Expected: 8 passed

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/spriteforge/clean.py Tools/SpriteForge/tests/test_clean.py
git commit -m "SpriteForge: 격자 칸 다수결 정리, 팔레트 검증, 흔들림 진단"
```

### Task 5: 결과 파일 쓰기와 Aseprite

**Files:**
- Create: `Tools/SpriteForge/spriteforge/export.py`, `Tools/SpriteForge/spriteforge/aseprite.py`, `Tools/SpriteForge/aseprite/make_sprite.lua`, `Tools/SpriteForge/aseprite/inspect_sprite.lua`
- Test: `Tools/SpriteForge/tests/test_export.py`, `Tools/SpriteForge/tests/test_aseprite.py`

**Interfaces:**
- Produces:
  - `export.validate_name(name: str) -> str`
  - `export.make_output_dir(base: Path, name: str, now: datetime | None = None) -> Path`: `base/SpriteForge/<name>_<YYYYMMDD_HHMMSS>`. 이미 있으면 `_2`, `_3`…을 붙이고 폴더를 만든다.
  - `export.write_outputs(out_dir: Path, name: str, frames: list[np.ndarray], raw: list[np.ndarray], stitched: np.ndarray | None, manifest: dict) -> dict[str, Path]`
    - 쓰는 파일: `<name>_sheet.png`(가로 한 줄 RGBA), `frames/<name>-NN.png`(2자리, 100장 이상이면 3자리), `raw/<name>-raw-NN.png`, `raw/<name>_stitched.webp`(무손실 애니메이션, 프레임당 62ms), `manifest.json`(UTF-8, ensure_ascii=False)
    - 반환 키: `sheet`, `frames_dir`, `raw_dir`, `manifest`, `frame_files`(list[Path])
  - `aseprite.find_aseprite(explicit: str | None = None) -> Path | None`
    - 찾는 순서: explicit(없는 경로면 FileNotFoundError) → 환경변수 `SPRITEFORGE_ASEPRITE` → `D:\SteamLibrary\steamapps\common\Aseprite\Aseprite.exe` → `C:\Program Files (x86)\Steam\steamapps\common\Aseprite\Aseprite.exe` → `C:\Program Files\Aseprite\Aseprite.exe`
  - `aseprite.build_aseprite(exe: Path, frame_files: list[Path], out_path: Path, fps: int, tag: str, palette: np.ndarray, loop: bool, timeout: float = 120) -> Path`
  - `aseprite.inspect(exe: Path, path: Path) -> dict`: 키 `frames`, `durations_ms`, `tags`([{name, from, to, aniDir, repeats}]), `palette`(hex 목록)
  - `aseprite.open_in_aseprite(exe: Path, path: Path) -> None`: 분리된 프로세스로 띄우고 기다리지 않는다

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
# test_export.py
@pytest.mark.parametrize("bad", ["", "달리기", "a b", "../x", "x"*81])
def test_validate_name_rejects(bad):
    with pytest.raises(ValueError): validate_name(bad)

def test_validate_name_accepts():
    assert validate_name("run_right-01") == "run_right-01"

def test_make_output_dir_never_overwrites(tmp_path):
    now = datetime(2026, 11, 18, 9, 5, 7)
    a = make_output_dir(tmp_path, "run", now); b = make_output_dir(tmp_path, "run", now)
    assert a == tmp_path/"SpriteForge"/"run_20261118_090507" and b.name == "run_20261118_090507_2"

def test_write_outputs(tmp_path):
    frames = [np.full((2, 4, 4), (i*40, 0, 0, 255), np.uint8) for i in range(3)]
    raw = [np.zeros((16, 32, 3), np.uint8)]*3; stitched = np.zeros((5, 16, 32, 3), np.uint8)
    r = write_outputs(tmp_path, "run", frames, raw, stitched, {"한글": "값"})
    assert Image.open(r["sheet"]).size == (12, 2)
    assert [p.name for p in r["frame_files"]] == ["run-00.png", "run-01.png", "run-02.png"]
    assert Image.open(r["raw_dir"]/"run_stitched.webp").n_frames == 5
    assert json.loads(r["manifest"].read_text(encoding="utf-8")) == {"한글": "값"}

# test_aseprite.py
EXE = find_aseprite()
pytestmark = pytest.mark.skipif(EXE is None, reason="Aseprite not installed")

def test_build_and_inspect_roundtrip_with_spaces_and_korean(tmp_path):
    d = tmp_path/"테스트 폴더"; d.mkdir()
    pal = np.array([(255,0,0), (0,0,255)], np.uint8)
    files = []
    for i in range(3):
        p = d/f"f-{i:02d}.png"; Image.fromarray(np.full((2,2,4), (255,0,0,255), np.uint8)).save(p); files.append(p)
    out = build_aseprite(EXE, files, d/"run.aseprite", fps=12, tag="run", palette=pal, loop=True)
    info = inspect(EXE, out)
    assert info["frames"] == 3 and info["durations_ms"] == [83, 83, 83]
    assert info["tags"] == [{"name": "run", "from": 0, "to": 2, "aniDir": "forward", "repeats": 0}]
    assert info["palette"][:2] == ["ff0000", "0000ff"]

def test_non_loop_tag_plays_once(tmp_path):
    p = tmp_path/"f-00.png"; Image.fromarray(np.zeros((2,2,4), np.uint8)).save(p)
    out = build_aseprite(EXE, [p], tmp_path/"once.aseprite", 12, "hit", np.array([(1,2,3)], np.uint8), loop=False)
    assert inspect(EXE, out)["tags"][0]["repeats"] == 1
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_export.py Tools/SpriteForge/tests/test_aseprite.py -v`
Expected: FAIL (`ModuleNotFoundError`)

- [ ] **Step 3: `export.py`, `aseprite.py`, Lua 두 개를 구현한다**

**Aseprite 호출**
- `subprocess.run([str(exe), "-b", "--script-param", "key=value", …, "--script", lua], timeout=…)`
- 셸 없이 인자 리스트로 부르고, 종료 코드 0과 출력 파일 존재를 확인한다.
- 프레임 경로는 UTF-8 텍스트 파일(한 줄에 하나)로 넘긴다(`list=<path>`).
- 팔레트는 `palette=rrggbb,rrggbb`로 넘긴다.

**`make_sprite.lua`**
- `Sprite(w, h, ColorMode.RGB)`로 만든다.
- 프레임마다 `newEmptyFrame`, `newCel(layer, frame, Image{fromFile=…})`를 하고 `frame.duration = 1/fps`로 둔다.
- 태그: `newTag(1, n)`, `name`, `aniDir = AniDir.FORWARD`, `repeats = loop and 0 or 1`.
- 팔레트는 `Palette(#colors)`를 `setPalette`로 넣고 `saveAs(out)`로 저장한다.

**`inspect_sprite.lua`**
- `json.encode`로 위 `inspect` 키를 stdout에 출력한다. `from`·`to`는 0부터 세고, `aniDir`은 소문자다.

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_export.py Tools/SpriteForge/tests/test_aseprite.py -v`
Expected: 10 passed (Aseprite 테스트 2개는 skip이 아니어야 한다)

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/spriteforge/export.py Tools/SpriteForge/spriteforge/aseprite.py Tools/SpriteForge/aseprite Tools/SpriteForge/tests/test_export.py Tools/SpriteForge/tests/test_aseprite.py
git commit -m "SpriteForge: 시트·프레임·manifest 쓰기와 Aseprite 파일 생성"
```

### Task 6: 공정 묶음 (준비 → 고르기 → 정리)

**Files:**
- Create: `Tools/SpriteForge/spriteforge/pipeline.py`
- Test: `Tools/SpriteForge/tests/test_pipeline.py`

**Interfaces:**
- Consumes: Task 1~4 모두
- Produces:
  - `@dataclass Prepared`
    - 필드: `plan: CanvasPlan`, `input_cell: int`, `loop: bool`, `palette: np.ndarray`, `background: tuple[int,int,int]`, `keyframes: list[np.ndarray]`(캔버스, 닫는 키프레임 포함), `keyframe_sha256: list[str]`(사용자가 넣은 RGBA 바이트 기준), `warnings: list[str]`
    - 프로퍼티: `segment_count -> int`(= len(keyframes) − 1)
  - `prepare(keyframes_rgba: list[np.ndarray], input_cell: int = 1, grid: int = 0, loop: bool = False, max_colors: int = 64) -> Prepared`
  - `pick_frames(prepared: Prepared, segments: list[np.ndarray], frames: int, use_source_keyframes: bool = True) -> tuple[list[np.ndarray], np.ndarray, list[Pick]]`: (고른 캔버스들, 이어 붙인 전체, picks)
  - `clean_frames(prepared: Prepared, picked: list[np.ndarray], despeckle: float = 0.035) -> list[np.ndarray]`: 프레임마다 `validate_frame`을 호출한다
  - `tests/helpers.fake_segment(a: np.ndarray, b: np.ndarray, length: int, noise: float = 0.0, seed: int = 0) -> np.ndarray`: 선형 보간 + 가우스 노이즈, uint8

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
A, B = make_sprite(), make_sprite_b()

def test_prepare_two_keyframes():
    p = prepare([A, B])
    assert p.segment_count == 1 and (p.plan.grid, p.plan.canvas_w) == (30, 480)
    assert len(p.palette) == len(extract_palette([A, B]))

def test_prepare_loop_appends_first():
    p = prepare([A, B], loop=True)
    assert p.segment_count == 2 and np.array_equal(p.keyframes[2], p.keyframes[0])

@pytest.mark.parametrize("kfs,loop", [([A], False), ([A]*6, False), ([A]*5, True), ([A, A[:8]], False)])
def test_prepare_rejects(kfs, loop):
    with pytest.raises(ValueError): prepare(kfs, loop=loop)

def test_prepare_rejects_keyframe_without_transparency():
    opaque = A.copy(); opaque[..., 3] = 255
    with pytest.raises(ValueError, match="투명"): prepare([opaque, B])

def test_prepare_warns_when_background_close():
    s = A.copy(); s[0, 0] = (255,0,255,255); s[0, 1] = (0,255,0,255); s[0, 2] = (0,0,255,255)
    assert any("배경" in w for w in prepare([s, B]).warnings)

def segs(p, n=33, noise=4.0):
    return [fake_segment(p.keyframes[i], p.keyframes[i+1], n, noise, i) for i in range(p.segment_count)]

def test_pick_frames_source_keyframes():
    p = prepare([A, B]); s = segs(p)
    on, _, _ = pick_frames(p, s, 4, True); off, _, _ = pick_frames(p, s, 4, False)
    assert np.array_equal(on[0], p.keyframes[0]) and not np.array_equal(off[0], p.keyframes[0])

def test_pick_frames_rejects_mismatch():
    p = prepare([A, B], loop=True)
    with pytest.raises(ValueError): pick_frames(p, segs(p)[:1], 8)
    with pytest.raises(ValueError): pick_frames(p, [np.zeros((33, 16, 16, 3), np.uint8)]*2, 8)

def test_end_to_end_fake_video():
    p = prepare([A, B], loop=True)
    picked, stitched, picks = pick_frames(p, segs(p), 8)
    out = clean_frames(p, picked)
    assert len(out) == 8 and stitched.shape[0] == 65 and all(f.shape == (16, 16, 4) for f in out)
    assert np.array_equal(out[0], A) and np.array_equal(out[4], B)
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_pipeline.py -v`
Expected: FAIL (`ModuleNotFoundError`)

- [ ] **Step 3: `pipeline.py`와 `helpers.fake_segment`를 구현한다**

`prepare`의 검사 순서
1. 키프레임 개수(닫는 키프레임 포함 2~5)
2. 같은 크기인지
3. 투명 픽셀이 있는지(`"키프레임 {n}: 투명 배경 PNG가 필요합니다"`)
4. `frame_size`

그다음 처리
- 팔레트: `extract_palette`로 모든 키프레임에서 뽑는다.
- 배경: `pick_background`로 고르고, 최소 거리가 `BG_WARN_DISTANCE` 미만이면 `"배경색 …이 캐릭터 색과 가깝습니다"` 경고를 넣는다.
- `plan_canvas`의 경고도 함께 담는다.

`pick_frames`는 구간 수와 프레임 크기가 캔버스와 다르면 ValueError를 낸다.

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge -q`
Expected: 전체 통과 (이전 Task 포함)

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/spriteforge/pipeline.py Tools/SpriteForge/tests/test_pipeline.py Tools/SpriteForge/tests/helpers.py
git commit -m "SpriteForge: 키프레임 준비·프레임 고르기·정리 공정 묶음"
```

### Task 7: 정리만 따로 돌리는 명령줄 도구

**Files:**
- Create: `Tools/SpriteForge/cli.py`
- Test: `Tools/SpriteForge/tests/test_cli.py`

**Interfaces:**
- Consumes: `canvas.plan_canvas`, `palette.extract_palette`, `clean.clean_frame`, `clean.diagnose`, `export.*`, `aseprite.*`
- Produces: `cli.main(argv: list[str] | None = None) -> int`

  `python Tools/SpriteForge/cli.py clean (--frames DIR | --sheet PNG --count N) --grid G --name NAME --out DIR [--palette PNG] [--max-colors 64] [--background RRGGBB] [--fps 12] [--despeckle 0.035] [--no-aseprite]`

  - 투명 픽셀이 있는 입력: 알파 128 미만을 배경으로 보고, 그 자리를 `pick_background`가 고른 색으로 채운 뒤 정리한다.
  - RGB 입력: `--background`를 배경으로 보고, 없으면 첫 프레임 왼쪽 위 픽셀 색을 쓴다.
  - 팔레트: `--palette` 이미지가 있으면 거기서 뽑고, 없으면 모든 입력 프레임의 배경이 아닌 픽셀에서 뽑는다.
  - 성공하면 0, 입력 오류면 메시지를 stderr에 찍고 1을 반환한다.

- [ ] **Step 1: 실패하는 테스트를 쓴다**

```python
def write_frames(d, n=3):
    d.mkdir(); s = make_sprite()
    for i in range(n):
        big = np.repeat(np.repeat(s, 8, 0), 8, 1); Image.fromarray(big).save(d/f"in-{i:02d}.png")

def test_cli_clean_folder(tmp_path):
    write_frames(tmp_path/"in")
    rc = main(["clean", "--frames", str(tmp_path/"in"), "--grid", "8", "--name", "cli", "--out", str(tmp_path/"out"), "--no-aseprite"])
    sheet = next((tmp_path/"out"/"SpriteForge").glob("cli_*/cli_sheet.png"))
    assert rc == 0 and Image.open(sheet).size == (48, 16)

def test_cli_clean_sheet(tmp_path):
    big = np.repeat(np.repeat(make_sprite(), 8, 0), 8, 1); Image.fromarray(np.concatenate([big]*3, 1)).save(tmp_path/"s.png")
    rc = main(["clean", "--sheet", str(tmp_path/"s.png"), "--count", "3", "--grid", "8", "--name", "cs", "--out", str(tmp_path/"o"), "--no-aseprite"])
    assert rc == 0

def test_cli_rejects_non_divisible_grid(tmp_path):
    write_frames(tmp_path/"in")
    assert main(["clean", "--frames", str(tmp_path/"in"), "--grid", "7", "--name", "x", "--out", str(tmp_path), "--no-aseprite"]) == 1
```

- [ ] **Step 2: 실패를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge/tests/test_cli.py -v`
Expected: FAIL (`ModuleNotFoundError: cli`)

- [ ] **Step 3: `cli.py`를 구현한다**

argparse 서브커맨드 `clean`을 만든다. 입력 이미지를 (frame_h·G, frame_w·G) 캔버스로 보고 `CanvasPlan(frame, grid, 입력 크기 그대로, ())`를 만든다. 결과는 `export.write_outputs`로 쓰고, raw에는 입력 프레임을, stitched에는 None을 넣는다. manifest에는 인자와 진단값을 담는다. `--no-aseprite`가 없으면 `.aseprite`까지 만든다(열지는 않는다).

- [ ] **Step 4: 통과를 확인한다**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge -q`
Expected: 전체 통과

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/cli.py Tools/SpriteForge/tests/test_cli.py
git commit -m "SpriteForge: 기존 프레임·시트 정리용 명령줄 도구"
```

### Task 8: ComfyUI 노드, 정션 설치, 모델 없는 시험 실행

**Files:**
- Create: `Tools/SpriteForge/__init__.py`, `Tools/SpriteForge/nodes.py`, `Tools/SpriteForge/install.ps1`, `Tools/SpriteForge/build_workflow.py`, `Tools/SpriteForge/run_integration.py`
- Test: ComfyUI `object_info` 확인 + `run_integration.py --case smoke`

**Interfaces:**
- Consumes: `pipeline.prepare/pick_frames/clean_frames`, `clean.diagnose`, `export.*`, `aseprite.*`, `sampling.Pick`
- Produces: 노드 (카테고리 `SpriteForge`, 표시 이름 `SpriteForge · …` 한국어)

| 노드 id | 입력 | 출력 |
|---|---|---|
| `SpriteForgeKeyframe` | `image`(입력 폴더 목록, `image_upload`) | `keyframe: SF_KEYFRAME`(RGBA uint8), `preview: IMAGE` |
| `SpriteForgePrepare` | `keyframe_1`, `keyframe_2`, `input_cell` INT 1(1..64), `grid` INT 0(0..64), `loop` BOOLEAN False, `max_colors` INT 64(2..256); 선택 `keyframe_3..5` | `spec: SF_SPEC`(Prepared), `width` INT, `height` INT, `seg1_start`, `seg1_end`, … `seg4_end` IMAGE, `palette` IMAGE, `report` STRING |
| `SpriteForgeMotion` | `motion` STRING(여러 줄), `seed` INT 7, `segment_frames` INT 33(5..129, step 4) | `positive` STRING, `negative` STRING, `length` INT, `seed_1..seed_4` INT, `settings` STRING(json) |
| `SpriteForgeSample` | `spec`, `frames` INT 8(1..256), `use_source_keyframes` BOOLEAN True; 선택·지연(`"lazy": True`) `segment_1..4` IMAGE | `picked` IMAGE, `stitched` IMAGE, `picks` STRING(json) |
| `SpriteForgeClean` | `spec`, `picked`, `picks`, `despeckle` FLOAT 0.035(0..0.2, step 0.005) | `frames: SF_FRAMES`, `preview` IMAGE(×4 최근접, 흰 배경), `diagnostics` STRING |
| `SpriteForgeExport` (OUTPUT_NODE) | `spec`, `frames`, `picked`, `stitched`, `picks`, `diagnostics`, `motion_settings`, `name` STRING "sprite", `fps` INT 12(1..60), `open_in_aseprite` BOOLEAN True, `aseprite_path` STRING ""; hidden `prompt: PROMPT` | `out_dir` STRING; ui에 ×4 시트 미리보기(temp 폴더)와 out_dir 텍스트 |

- **Prepare**: 안 쓰는 구간의 시작·끝 이미지는 마지막 키프레임 캔버스 복사본이다. report에는 프레임·캔버스·G·배경·팔레트 수·경고를 담는다.
- **Motion**: `positive = motion + POSITIVE_SUFFIX`이다.
  - `POSITIVE_SUFFIX = ", 2D pixel art game sprite, side view, the character stays in place, static camera, fixed framing, flat solid background, no camera movement, no zoom"`
  - `NEGATIVE = "camera movement, zoom, pan, blurry, smeared, motion blur, extra limbs, deformed, morphing, background objects, scenery, text, watermark, gradient background, shadow"`
  - `(segment_frames − 1) % 4 != 0`이면 ValueError다.
- **Sample**: `check_lazy_status`는 `spec.segment_count`까지의 `segment_i` 중 아직 None인 이름만 반환한다.
- **Export**
  - 출력 기준은 `folder_paths.get_output_directory()`다.
  - manifest 키: `version`(1), `name`, `created`, `comfyui_version`, `keyframe_sha256`, `settings`(frame, grid, canvas, input_cell, loop, max_colors, frames, fps), `motion`, `palette`(hex), `background`, `picks`, `diagnostics`, `warnings`, `models`, `prompt`(전체 API prompt).
  - `models`는 hidden prompt에서 `unet_name`, `clip_name`, `vae_name`, `lora_name` 입력값을 모은 것이다.
  - `.aseprite`를 만들 때 Aseprite가 없으면 RuntimeError(`aseprite_path`를 지정하라는 문구)를 낸다.
  - `build_workflow.build_api(keyframes: list[str], *, name: str, motion: str, loop: bool = False, frames: int = 8, seed: int = 7, segment_frames: int = 33, input_cell: int = 1, grid: int = 0, fps: int = 12, open_in_aseprite: bool = True, smoke: bool = False) -> dict`: API prompt를 만든다. id는 숫자 문자열이고 `_meta.title`은 한국어다.
    - `smoke=True`면 모델 노드 대신 구간마다 코어 `RepeatImageBatch(image=seg_i_start, amount=segment_frames)`를 `segment_i`에 연결한다.
  - `run_integration.py --case smoke|attack|loop [--server http://127.0.0.1:8188] [--input-dir <입력 폴더>] [--gpu-log]`: 표준 라이브러리만 쓴다.
    - 키프레임을 입력 폴더 최상위에 `spriteforge_test_<원래이름>`으로 복사한다.
    - `POST /prompt`로 보내고 `GET /history/<id>`를 5초마다 확인한다(최대 60분).
    - Export ui 텍스트에서 out_dir을 읽어 `<name>_sheet.png`, `<name>.aseprite`, `manifest.json`, `frames/` 개수가 맞는지 검사한다.
    - 경과 초, 구간당 평균 초를 출력하고, `--gpu-log`면 `nvidia-smi --query-gpu=memory.used --format=csv,noheader,nounits -lms 1000`의 최댓값도 출력한다. 실패하면 1을 반환한다.
  - 케이스 (모두 `open_in_aseprite=False`)

  | case | 키프레임 | 설정 |
  |---|---|---|
  | smoke | `Assets/Art/Idle/idle_v4_01.png`, `idle_v4_05.png` | frames 4, smoke=True |
  | attack | `Assets/Art/Attack/AttackNomerl/attack_v7_punch_01.png`, `attack_v7_punch_05.png` | frames 8, motion `"the character throws a quick straight punch forward"`. 두 그림을 보고 끝 포즈가 펀치를 뻗은 프레임이 아니면 그 프레임으로 바꾼다 |
  | loop | `idle_v4_01.png`, `idle_v4_05.png` | loop=True, frames 8, motion `"the character idles in place, breathing, body gently bobbing up and down"` |

- [ ] **Step 1: `__init__.py`, `nodes.py`를 구현한다**

`__init__.py`는 `from .nodes import NODE_CLASS_MAPPINGS, NODE_DISPLAY_NAME_MAPPINGS`만 한다. 텐서 변환은 `(t.clamp(0,1)*255).round().to(torch.uint8).cpu().numpy()`와 그 역변환이다. `SpriteForgeKeyframe`의 목록·`IS_CHANGED`(파일 sha256)·`VALIDATE_INPUTS`는 ComfyUI `nodes.LoadImage`와 같은 방식이다.

- [ ] **Step 2: `install.ps1`의 정션 부분을 구현하고 실행한다**

인자: `-ComfyRoot`(기본은 Global Constraints의 루트), `-Force`.
- `custom_nodes\ComfyUI-SpriteForge`가 없으면 `$PSScriptRoot`로 가는 정션(`New-Item -ItemType Junction`)을 만든다.
- 이미 정션이 있으면 현재 대상을 출력하고, `-Force`일 때만 바꾼다.
- 정션이 아닌 폴더면 멈춘다.

Run: `powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1`
Expected: `ComfyUI-SpriteForge -> …\Tools\SpriteForge` 출력

- [ ] **Step 3: ComfyUI를 다시 시작한다**

사용자에게 Comfy Desktop을 다시 시작해 달라고 요청한다. 서버가 꺼져 있으면 Global Constraints의 Desktop 실행 명령(`--extra-model-paths-config`, `--input-directory`, `--output-directory`, `--enable-manager`)으로 백그라운드에서 띄운다.
Run: `curl -s http://127.0.0.1:8188/object_info/SpriteForgePrepare`
Expected: JSON에 `"SpriteForgePrepare"`와 출력 이름 `seg4_end`가 있다

- [ ] **Step 4: `build_workflow.py`(smoke)와 `run_integration.py`를 구현하고 smoke를 돌린다**

Run: `py -3.12 Tools/SpriteForge/run_integration.py --case smoke`
Expected: `OK` 다음 줄에 out_dir 출력, 종료 코드 0. 결과 폴더에 `smoke_sheet.png`(256×64), `smoke.aseprite`가 있다.

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/__init__.py Tools/SpriteForge/nodes.py Tools/SpriteForge/install.ps1 Tools/SpriteForge/build_workflow.py Tools/SpriteForge/run_integration.py
git commit -m "SpriteForge: ComfyUI 노드, 정션 설치, 모델 없는 시험 실행"
```

### Task 9: 모델 준비와 실제 워크플로 통합 실행

**Files:**
- Create: `Tools/SpriteForge/models.json`, `Tools/SpriteForge/workflows/sprite_forge_wan22_flf.api.json`
- Modify: `Tools/SpriteForge/install.ps1`(모델 확인·`-Download`), `Tools/SpriteForge/build_workflow.py`(실제 모델 그래프, `main()`이 기본 API JSON 저장)

**Interfaces:**
- Produces:
  - `models.json`: `[{"name", "folder", "url", "role"}]`. role은 `unet_high`, `unet_low`, `clip`, `vae`, `lora_high`, `lora_low`다.

  | role | name | folder | url |
  |---|---|---|---|
  | unet_high | `Wan2.2-I2V-A14B-HighNoise-Q4_K_M.gguf` | diffusion_models | `https://huggingface.co/QuantStack/Wan2.2-I2V-A14B-GGUF/resolve/main/HighNoise/Wan2.2-I2V-A14B-HighNoise-Q4_K_M.gguf` |
  | unet_low | `Wan2.2-I2V-A14B-LowNoise-Q4_K_M.gguf` | diffusion_models | `…/LowNoise/Wan2.2-I2V-A14B-LowNoise-Q4_K_M.gguf` |
  | clip | `umt5_xxl_fp8_e4m3fn_scaled.safetensors` | text_encoders | `https://huggingface.co/Comfy-Org/Wan_2.1_ComfyUI_repackaged/resolve/main/split_files/text_encoders/umt5_xxl_fp8_e4m3fn_scaled.safetensors` |
  | vae | `wan_2.1_vae.safetensors` | vae | `https://huggingface.co/Comfy-Org/Wan_2.2_ComfyUI_Repackaged/resolve/main/split_files/vae/wan_2.1_vae.safetensors` |
  | lora_high | `wan2.2_i2v_lightx2v_4steps_lora_v1_high_noise.safetensors` | loras | `https://huggingface.co/Comfy-Org/Wan_2.2_ComfyUI_Repackaged/resolve/main/split_files/loras/wan2.2_i2v_lightx2v_4steps_lora_v1_high_noise.safetensors` |
  | lora_low | `wan2.2_i2v_lightx2v_4steps_lora_v1_low_noise.safetensors` | loras | `…/loras/wan2.2_i2v_lightx2v_4steps_lora_v1_low_noise.safetensors` |

  - 실제 그래프(build_api, smoke=False)
    - 로더: `UnetLoaderGGUF` ×2 → `LoraLoaderModelOnly` ×2(1.0) → `ModelSamplingSD3` ×2(shift 5), `CLIPLoader`(type `wan`), `VAELoader`
    - `CLIPTextEncode` ×2: text ← Motion positive/negative
    - 구간 i(1..4): `WanFirstLastFrameToVideo`(width/height ← Prepare, length ← Motion, batch 1, start/end ← seg_i) → 고·저 `KSamplerAdvanced`(Global Constraints 값, noise_seed ← seed_i) → `VAEDecode` → Sample.segment_i
    - 기타: `PreviewImage`(palette), Sample → Clean → Export

- [ ] **Step 1: URL과 크기를 확인한다**

`install.ps1`에 `-Check`(기본)를 구현한다. 파일마다 있는지와, 없으면 `curl.exe -sIL <url>`의 `Content-Length`로 크기를 표로 출력한다. QuantStack 경로가 404이면 같은 저장소의 실제 Q4_K_M 경로를 찾아 `models.json`을 고친다.
Run: `powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 -Check`
Expected: 6행 표(이름, 폴더, 크기 GB, 있음/없음)

- [ ] **Step 2: 다운로드 허락을 받는다**

표(파일, 출처, 크기 합계)를 사용자에게 보여 주고, 명시적으로 "예"를 받기 전에는 다음 단계로 가지 않는다.

- [ ] **Step 3: 내려받는다 (허락을 받은 뒤)**

`-Download`는 없는 파일만 받는다. `curl.exe -L -C - -o <name>.part`로 받고 끝나면 이름을 바꾼다. 백그라운드로 실행한다.
Run: `powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 -Download`
Expected: 6개 모두 `있음`

- [ ] **Step 4: 실제 그래프를 `build_workflow.py`에 넣고 기본 API JSON을 만든다**

Run: `py -3.12 Tools/SpriteForge/build_workflow.py`
Expected: `workflows/sprite_forge_wan22_flf.api.json` 생성. 키프레임 로더 2개, 구간 4개가 연결되어 있다.

- [ ] **Step 5: attack·loop 통합 실행 (각각 백그라운드)**

Run: `py -3.12 Tools/SpriteForge/run_integration.py --case attack --gpu-log` 그다음 `--case loop --gpu-log`
Expected: 둘 다 종료 코드 0, out_dir 출력, 구간당 평균 초와 최대 VRAM MB 출력. loop 결과는 manifest의 picks에 index 64가 없다.

- [ ] **Step 6: 시간·메모리 기준을 판정한다**

구간당 평균이 600초를 넘거나 메모리 부족 오류가 나면 여기서 멈춘다. 측정값과 함께 Wan 2.2 5B Fun InP로 바꿀지 사용자에게 묻는다(추가 다운로드는 Step 2처럼 확인한다). 기준 안이면 진행한다.

- [ ] **Step 7: 커밋한다**

```bash
git add Tools/SpriteForge/models.json Tools/SpriteForge/install.ps1 Tools/SpriteForge/build_workflow.py Tools/SpriteForge/workflows/sprite_forge_wan22_flf.api.json
git commit -m "SpriteForge: Wan 2.2 14B GGUF 첫·끝 프레임 워크플로와 모델 확인·다운로드"
```

### Task 10: 기본값 한 번 맞추기, UI 워크플로, 문서, 품질 보고

**Files:**
- Create: `Tools/SpriteForge/workflows/sprite_forge_wan22_flf.json`(UI 형식), `Tools/SpriteForge/README.md`
- Modify: `Tools/SpriteForge/build_workflow.py`(정한 기본값), `Tools/SpriteForge/nodes.py`(접미사를 바꿨다면), `Docs/AI/UnityProjectContext.md`(SpriteForge 단락)

- [ ] **Step 1: 설정값을 한 번 맞춘다**

attack 케이스로 아래 3가지를 같은 시드로 돌려 고해상도 프레임(`raw/`)과 시트를 직접 본다.
- 기본값
- shift 8
- POSITIVE_SUFFIX에서 `side view`를 키프레임에 맞는 표현으로 바꾼 것

모양 유지, 배경 오염, 동작 자연스러움 기준으로 하나를 골라 기본값으로 둔다. 시도는 이 3회로 끝낸다.
Expected: 고른 값과 이유를 한 줄로 기록

- [ ] **Step 2: UI 워크플로를 만든다**

`build_api`로 키프레임 로더 5개짜리 변형을 만든다(3~5는 자리표시 파일명). 내장 브라우저에서 `http://127.0.0.1:8188`을 열고 다음을 차례로 실행한다.
1. `await app.loadApiJson(api, "sprite_forge")`
2. 키프레임 3~5 로더의 `mode = 4`(우회)
3. `app.graph.arrange()`
4. `JSON.stringify(app.graph.serialize())`

결과를 `workflows/sprite_forge_wan22_flf.json`에 저장한다. `loadApiJson`이 없는 버전이면 API JSON 파일을 캔버스에 끌어다 놓아 불러온 뒤 같은 직렬화를 한다.
Expected: 이 파일을 열고 큐에 넣으면(키프레임 2장 지정) 실행이 끝난다

- [ ] **Step 3: 문서를 쓴다**

**README.md** (한국어)
- 설치: `install.ps1`, 모델 확인·다운로드, ComfyUI 재시작
- 사용 순서: 키프레임 준비 규칙(같은 크기, 여백 포함, 투명 PNG), 값 표, loop 사용법
- 출력 구성, `cli.py clean` 사용법
- Task 9 측정값(구간당 시간, 최대 VRAM)
- 병합 뒤 기본 체크아웃에서 `install.ps1 -Force`를 다시 실행하라는 안내
- 모델 라이선스(Apache 2.0)

**UnityProjectContext.md**: 5줄 이내 단락. 위치, Unity를 건드리지 않음, 출력 위치.

- [ ] **Step 4: 전체 검증**

Run: `Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge -q` 그다음 `py -3.12 Tools/SpriteForge/run_integration.py --case smoke`
Expected: 전체 통과, smoke 종료 코드 0

- [ ] **Step 5: 커밋한다**

```bash
git add Tools/SpriteForge/workflows/sprite_forge_wan22_flf.json Tools/SpriteForge/README.md Tools/SpriteForge/build_workflow.py Tools/SpriteForge/nodes.py Docs/AI/UnityProjectContext.md
git commit -m "SpriteForge: 기본값 조정, UI 워크플로, 사용 문서"
```

- [ ] **Step 6: 품질을 보고한다**

attack·loop 최종 결과의 시트(×4 확대본)와 고해상도 프레임 몇 장을 사용자에게 보낸다. 모양 녹아내림, 배경 오염, 동작 이상, 흔들림 진단값을 있는 그대로 적는다. 마지막으로 tuned attack 결과를 Aseprite로 연다. 품질 개선은 사용자가 정할 다음 작업으로 남긴다.
