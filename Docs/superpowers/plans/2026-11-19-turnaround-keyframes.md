# 4면도 → 애님 키프레임 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 4면도 한 장에서 애님별 64×64 키프레임을 Qwen-Image-Edit-2511로 만들고, 기존 SpriteForge 영상 공정까지 한 번에 돌린다.

**Architecture:** 순수 numpy 코어(`spriteforge/turnaround.py`, `poses.py`, `keyart.py`, `character.py`, `overview.py`) + ComfyUI 노드 래퍼(`nodes.py`) + 키프레임 워크플로 생성기(`build_keyframe_workflow.py`) + 일괄 실행기(`make_character.py`, HTTP 클라이언트). 키프레임 워크플로 하나가 포즈 하나를 만든다(팔레트 사슬 포함). 일괄 실행기가 포즈마다 후보 시드를 돌리고, 고르고, `/free` 후 기존 `build_api`로 애님을 돌린다.

**Tech Stack:** Python 3.13 (ComfyUI .venv), numpy, Pillow, scipy.ndimage, pytest; ComfyUI 0.34.6 내장 Qwen 노드, ComfyUI-GGUF, comfyui_essentials `PixelOEPixelize+`.

**Spec:** `Docs/superpowers/specs/2026-11-19-turnaround-keyframes-design.md`

## Global Constraints

- 스프라이트 칸 64×64, 생성 캔버스 1024×1024(배율 16), 선 자세 키 45px, 발 바닥 줄 y=58, 몸 중심 x≈31 — `data/poses.json`의 `settings`에 둔다.
- 배경 단색 `(0, 255, 0)`. 캐릭터 팔레트 최대 32색.
- 체형: 4면도 비율(약 6.5등신), 옆모습 오른쪽 방향. 오른쪽을 보면 캐릭터 왼쪽(`l_*`)이 화면 쪽(가까운 쪽)이다.
- `Assets` 아래에 쓰지 않는다. 쓰기 위치는 ComfyUI output 아래와 input 최상위 `sf_*` 파일뿐.
- 출력 이름은 `validate_name` 규칙(ASCII 영숫자, `_`, `-`).
- 키프레임 출력은 알파 0/255, 팔레트 밖 색 없음(`validate_frame`).
- 무거운 실행은 창 없이 낮은 우선순위. Aseprite를 열지 않는다(`open_in_aseprite=False`).

## Review Focus

1. 4면도 배경과 거의 같은 흰 니삭스: 면 찾기가 다리를 잘라 먹지 않아야 한다(위·아래 덩어리를 한 면으로 합침).
2. 생성 그림 배경이 완전한 단색이 아님(그라데이션·그림자): 배경 제거 뒤 초록 계열 픽셀이 키프레임에 남으면 안 된다.
3. Qwen이 가이드보다 크거나 작게 그림: 점수 경고는 나오되 실행은 계속되고, 후보 중 더 맞는 쪽이 골라져야 한다.
4. 일괄 실행이 중간에 끊김: 다시 돌리면 끝난 포즈·애님을 건너뛴다.
5. 같은 포즈를 여러 애님이 씀: 포즈는 한 번만 만든다.

---

### Task 1: 포즈·애님 데이터와 검사 (`poses.py`, `character.py` 일부)

**Files:** Create `spriteforge/poses.py`, `spriteforge/character.py`, `data/poses.json`, `data/anims.json`; Test `tests/test_poses.py`, `tests/test_character.py`

**Interfaces — Produces:**
- `KEYPOINTS: tuple[str, ...]` (OpenPose 18점 이름), `LIMBS: tuple[tuple[str, str, tuple[int,int,int]], ...]`
- `@dataclass(frozen=True) Settings(canvas:int, scale:int, height_px:int, ground_y:int, center_x:float)`
- `@dataclass(frozen=True) Pose(name:str, points:dict[str, tuple[float,float]], head:tuple[float,float,float,float], grounded:bool, text:str)`
- `load_poses(path) -> tuple[Settings, dict[str, Pose]]` (오류는 `ValueError`, 메시지에 포즈 이름)
- `draw_guide(pose, settings) -> np.ndarray (H,W,3) uint8` (H=W=canvas*scale)
- `guide_top(pose) -> float`, `guide_bottom(pose) -> float`, `torso_x(pose) -> float`, `torso_rows(pose) -> tuple[float,float]` (스프라이트 좌표)
- `limb_samples(pose, settings, step_px=4) -> np.ndarray (N,2)` (생성 캔버스 좌표 y,x)
- `@dataclass(frozen=True) Anim(name, project_dir, frames, loop, keys:tuple[str,...], segment_frames, motion)`
- `load_anims(path, poses: dict) -> list[Anim]`, `needed_poses(anims) -> list[str]` (등장 순서, 중복 없음)

- [ ] 실패 테스트: 필수 점 누락·칸 밖 좌표·빈 text·head 없음 → `ValueError`; 실제 `data/poses.json` 로드 성공, 포즈 14개; `draw_guide` 크기 1024², 같은 입력 같은 결과, `neck`·`l_hip` 중점 픽셀이 해당 LIMBS 색; 배경 검정
- [ ] 실패 테스트: 애님 검사 — 없는 포즈, 키 1개/6개, `frames` < 시트 키 수, `segment_frames` 4n+1 아님, 이름 규칙 → `ValueError`; 실제 `data/anims.json` 9개, 프로젝트 폴더 이름 일치; `needed_poses` 순서·중복 제거
- [ ] 구현, `data/*.json` 작성(포즈 좌표는 4면도 비율·옆모습 기준, 프로젝트 애님과 달리기 키프레임 참고)
- [ ] 테스트 통과 확인, 커밋

### Task 2: 4면도 면 찾기 (`turnaround.py`)

**Files:** Create `spriteforge/turnaround.py`; Test `tests/test_turnaround.py`

**Interfaces — Produces:** `find_views(rgb: np.ndarray, names: Sequence[str]) -> dict[str, tuple[int,int,int,int]]` (x0,y0,x1,y1, 끝 제외); `background_color(rgb) -> np.ndarray(3,)`; `crop(rgb, box, pad: int) -> np.ndarray`

- [ ] 실패 테스트: 합성 시트(밝은 배경, 사람 모양 4개 — 각각 배경과 거의 같은 색 띠로 위아래가 끊김, 아래 작은 글자 덩어리, 가로 점선, 왼쪽 위 작은 글자) → 상자 4개가 왼쪽부터, 끊긴 위아래를 모두 포함, 글자 미포함; 사람 3개 → `ValueError`
- [ ] 구현: 배경 = 테두리 중앙값; 전경 = OKLab 거리 > 0.06; 열 개수 ≥ 0.01·H 인 열 구간(간격 < 0.01·W 합침, 폭 ≥ 0.04·W); 구간마다 `scipy.ndimage.label` 덩어리 중 높이 ≥ 0.03·H 인 것의 합집합 상자
- [ ] 실제 `5.webp`로 상자 확인(스크래치 스크립트, 커밋 안 함), 커밋

### Task 3: 배경 빼기·맞춤·정렬·팔레트 (`keyart.py`)

**Files:** Create `spriteforge/keyart.py`; Test `tests/test_keyart.py`

**Interfaces — Consumes:** Task 1 `Pose`, `Settings`, 헬퍼들; 기존 `extract_palette`, `finish_downscaled`, `validate_frame`, `oklab`
**Produces:**
- `BG = (0, 255, 0)`
- `key_out(rgb, bg=BG) -> np.ndarray bool` (전경 마스크; 테두리에서 이어진 배경 근처색 + 어디서든 매우 가까운 배경색 + 초록 번짐 제거)
- `fit(mask, pose, settings) -> dict(coverage:float, height_ratio:float, top:int, bottom:int, torso_x:float)`
- `align(rgb, mask, pose, settings) -> tuple[np.ndarray, np.ndarray, dict]` (반환 rgb는 배경색 위; dict에 `dy, dx, warnings`)
- `score(fit_dict) -> float` (coverage − |1−height_ratio|)
- `reference_canvas(view_rgb, settings, view_bg) -> np.ndarray` (4면도 면을 배경 빼서 선 자세 크기·위치로 1024 캔버스에)
- `character_palette(rgb64, max_colors=32, bg=BG) -> np.ndarray(K,3)`
- `finish_keyframe(rgb64, palette, bg=BG) -> np.ndarray (64,64,4)` (검증 포함)

- [ ] 실패 테스트: 초록 배경 + 약한 그라데이션 위 도형 → 마스크 정확, 결과에 초록 번짐 0; 가이드대로 그린 합성 실루엣 coverage ≥ 0.9, 옆으로 200px 옮기면 < 0.5; grounded 정렬 뒤 바닥 줄 = 58·16+15; 공중 포즈는 머리 꼭대기 기준; 32px 넘게 옮기면 warning; `reference_canvas` 결과 실루엣 키 45·16±16, 바닥 줄 맞음; 팔레트 결정적·≤32색·초록 없음; `finish_keyframe` 알파 0/255, 팔레트 밖 색 0
- [ ] 구현, 테스트 통과, 커밋

### Task 4: 노드 + 키프레임 워크플로 생성기

**Files:** Modify `nodes.py`; Create `build_keyframe_workflow.py`, `spriteforge/keyprompt.py`; Test `tests/test_build_keyframe_workflow.py`, `tests/test_keyprompt.py`

**Interfaces — Consumes:** Task 1~3
**Produces:**
- 노드: `SpriteForgeTurnaround`(image, view_names → side, front, views), `SpriteForgeReferenceCanvas`(side → canvas), `SpriteForgePoseGuide`(pose 목록, style → guide, pose(SF_POSE), prompt), `SpriteForgeKeyFit`(image, pose → image, report, preview), `SpriteForgeKeyFinish`(image, palette_source, max_colors, tidy → keyframe(SF_KEY), preview, palette), `SpriteForgeKeySave`(출력 노드: keyframe, raw, guide, report, pose, character, seed, folder, publish)
- `compose_key_prompt(pose_text: str, style: str) -> str`, `DEFAULT_KEY_STYLE`
- `build_keyframe_api(turnaround: str, pose: str, *, character: str, seed: int = 7, folder: str = "", publish: bool = True, steps: int = 4, cfg: float = 1.0, shift: float = 3.1, lora_strength: float = 1.0, style: str = DEFAULT_KEY_STYLE) -> dict`
- `KEY_SAVE_ID = "60"`; `QWEN_MODELS` (models.json에서 역할 `qwen_*`)
- `models.json`에 Qwen 4개 추가

- [ ] 실패 테스트: 프롬프트에 포즈 문장·옆모습·초록 배경 포함; API — 참조 image1=면 RIGHT, image2=FRONT, image3=가이드; LoRA·shift·CFGNorm·`index_timestep_zero`·1024 latent·steps·cfg; 잘못된 character 이름/폴더(`..`, 절대경로) → `ValueError`; models.json Qwen 4개 바이트 수
- [ ] 구현(노드는 얇은 래퍼), 테스트 통과
- [ ] 서버 재시작 후 `/object_info`에 새 노드 6개, `/prompt` 검증(모델 받기 전엔 모델 이름 오류만 허용), 커밋

### Task 5: 일괄 실행기와 한눈에 보기

**Files:** Modify `spriteforge/character.py`; Create `spriteforge/overview.py`, `make_character.py`; Test `tests/test_character.py`(추가), `tests/test_overview.py`

**Interfaces — Consumes:** Task 1·4, 기존 `build_api`
**Produces:**
- `class Client(Protocol)`: `input_dir: Path`, `output_dir: Path`, `run(api: dict) -> dict`(history entry, 실패 시 `RuntimeError`), `free() -> None`
- `run_character(client, *, turnaround: Path, character: str, anims: list[Anim], poses: dict, seed: int, candidates: int, result_dir: Path, keyframes_only: bool = False, use: dict[str,int] | None = None, log=print) -> dict` (index)
- `pick_candidate(reports: list[dict]) -> int`
- `overview.keyframe_sheet(paths: dict[str, Path]) -> Image`, `overview.compare(project_frames: list[Path], new_frames: list[Path]) -> Image`, `overview.gif(frames, path, fps)`
- `make_character.py` CLI (설계 문서의 인자)

- [ ] 실패 테스트(가짜 Client가 받은 API를 기록하고 output 파일을 흉내): 순서 = 포즈 후보들 → free → 애님; 포즈 중복 없음; 후보 점수 높은 쪽이 input `sf_<char>_<pose>.png`로; 결과 폴더가 있으면 끝난 포즈·애님 건너뜀; `use`가 주어지면 그 포즈와 그 포즈를 쓰는 애님만 다시; 애님 API의 키 파일·loop·frames·segment_frames·downscale 64·`open_in_aseprite=False`; 쓴 경로가 결과 폴더·input `sf_*`뿐
- [ ] 실패 테스트: 한눈에 보기 이미지 크기·GIF 프레임 수
- [ ] 구현, 테스트 통과, 커밋

### Task 6: 실제 실행 (모델 다운로드 완료 후)

- [ ] `install.ps1 -Check -ModelsRoot D:\test_65\ComfyUI-Models`로 Qwen 4개 present 확인
- [ ] 포즈 1개(`stand`) 후보 1장: 시간·최대 VRAM·RAM 측정. 장당 3분 초과 또는 메모리 부족이면 멈추고 보고
- [ ] stand + 2~3개 포즈로 프롬프트·값 한 번 튜닝, 기본값 저장, 커밋
- [ ] 9개 일괄 실행, 결과 확인(`git status`로 Assets 그대로), README 갱신, 커밋
- [ ] 한눈에 보기 그림을 사용자에게 보냄
