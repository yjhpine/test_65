# SpriteForge — 키프레임 → 도트 애니메이션 시트

도트풍 키프레임 2~5장을 넣으면 Wan 2.2 첫·끝 프레임 영상 모델이 사이를 채운다. 그 결과를 격자·팔레트로 정리해 가로 시트, 개별 프레임, `.aseprite`로 만든다.
설계: `Docs/superpowers/specs/2026-11-18-animation-sheet-workflow-design.md`

```
키프레임(투명 PNG) ─▶ 준비(캔버스·팔레트·배경색) ─▶ 구간별 첫·끝 프레임 영상(Wan 2.2)
   ─▶ 이어 붙이기·N장 고르기 ─▶ 격자·팔레트 정리 ─▶ 다운스케일(🔧 Pixelize) ─▶ 축소 정리
   ─▶ 시트 / 프레임 / .aseprite
```

Unity `Assets/`에는 아무것도 쓰지 않는다. 결과는 ComfyUI output 폴더에만 생긴다.

## 설치

1. ComfyUI Desktop(v0.34 이상), ComfyUI-GGUF·comfyui_essentials 커스텀 노드(다운스케일에 essentials의 `🔧 Pixelize`와 pixeloe를 씀), Aseprite 1.3이 필요하다.
2. 저장소 루트에서 아래 명령을 실행한다. `custom_nodes\ComfyUI-SpriteForge` 정션을 이 폴더로 연결하고, 모델 파일 상태를 표로 보여 준다.
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1
   ```
3. 모델 6개(약 28.8GB)를 동시에 내려받는다. 이미 있는 파일은 건너뛰고, 끊긴 파일은 이어받으며, 받은 뒤 크기를 검사한다. 기본 위치는 Comfy Desktop 모델 폴더(`%LOCALAPPDATA%\Comfy-Desktop\ComfyUI-Shared\models`)이다.
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 -Download
   ```
   다른 드라이브에 받으려면 `-ModelsRoot`를 준다. 이후 `-Check`나 `-Download`를 쓸 때도 같은 값을 넘긴다. 이 PC는 `D:\test_65\ComfyUI-Models`에 받아 두었다(`D:\` 바로 아래는 관리자 권한이 필요함).
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools/SpriteForge/install.ps1 -Download -ModelsRoot D:\test_65\ComfyUI-Models
   ```
   ComfyUI가 그 폴더를 보게 하려면 같은 폴더의 `extra_model_paths.yaml`을 등록한다. 둘 중 하나를 쓴다.
   - 실행 인자에 `--extra-model-paths-config D:\test_65\ComfyUI-Models\extra_model_paths.yaml`을 추가한다.
   - 그 파일 내용을 `<ComfyUI 설치>\ComfyUI\extra_model_paths.yaml`에 붙여 넣는다. Comfy Desktop도 이 파일을 읽는다.
4. ComfyUI를 다시 시작한다. 노드 검색에 `SpriteForge`를 치면 노드 13개가 보인다(영상 공정 7개, 4면도 키프레임 6개).
5. 이 작업 트리를 병합한 뒤에는 기본 체크아웃에서 `install.ps1 -Force`를 한 번 더 실행해 정션이 기본 체크아웃을 가리키게 한다.

| 모델 | 폴더 | 크기 | 라이선스 |
|---|---|---|---|
| Wan2.2-I2V-A14B-HighNoise/LowNoise-Q4_K_M.gguf (QuantStack) | diffusion_models | 9.65GB ×2 | Apache-2.0 |
| umt5_xxl_fp8_e4m3fn_scaled.safetensors | text_encoders | 6.74GB | Apache-2.0 |
| wan_2.1_vae.safetensors | vae | 0.25GB | Apache-2.0 |
| wan2.2_i2v_lightx2v_4steps_lora_v1_high/low_noise.safetensors | loras | 1.23GB ×2 | Apache-2.0 |

정확한 URL과 바이트 수는 `models.json`에 있다.

## 키프레임 준비 규칙

- 투명 배경 PNG를 쓴다. 투명 픽셀이 없으면 오류가 난다. 알파 128 미만은 배경으로 본다.
- 모든 키프레임은 **같은 크기**이고, 최종 프레임과 같은 캔버스(여백 포함, 발 위치 동일)로 그린다. 공격처럼 몸 밖으로 뻗는 동작은 여백을 미리 넉넉히 둔다.
- 진짜 해상도 도트(예: 64×64)는 `input_cell = 1`로 둔다. AI로 만든 큰 도트풍 그림은 도트 한 칸의 px를 `input_cell`에 넣는다(예: 512×512에 칸 8px이면 8).
- 반복 동작(대기, 달리기)은 `loop`을 켠다. 키프레임 1이 자동으로 마지막에 붙고, 시트에서는 중복 프레임을 뺀다. 이때 사용자 키프레임은 최대 4장이다.

## 워크플로 사용법

ComfyUI에서 `workflows/sprite_forge_wan22_flf.json`을 연다. 설치 후에는 ComfyUI 워크플로 목록에도 같은 이름으로 들어 있다.

1. **키프레임 1·2** 노드에서 이미지를 올린다. 3~5장이 필요하면 키프레임 3~5 노드를 선택하고 Ctrl+B로 우회를 푼다.
2. **동작 설정**의 `motion`에 동작을 영어로 쓴다(예: `the character swings a sword downward`). `style`은 motion 뒤에 붙는 공통 문구다. 기본값은 측면 도트 스프라이트, 고정 카메라, 단색 배경이다. 캐릭터 시점이 다르면 여기서 고친다(예: `side view` → `three-quarter view facing left`).
3. **준비**에서 `loop`, `input_cell`, `grid`를 확인한다. report 출력에서 캔버스 크기와 경고를 볼 수 있다.
4. **프레임 고르기**에서 `frames`(시트 프레임 수), **내보내기**에서 `name`, `fps`를 정하고 실행한다.
   최종 크기는 **다운스케일 (Pixelize)**의 `target_size`(기본 64, 긴 변 px)다. 원래 크기 그대로 받으려면 이 노드를 선택하고 Ctrl+B로 우회한다. **축소 정리**는 그대로 두면 된다.
5. 결과가 마음에 안 들면 `seed`나 `motion`만 바꿔 다시 실행한다.

| 값 | 노드 | 기본 | 뜻 |
|---|---|---|---|
| `input_cell` | 준비 | 1 | 입력 이미지에서 도트 한 칸의 px |
| `grid` | 준비 | 0(자동) | 영상에서 도트 한 칸의 px. 자동이면 짧은 변이 480px 이상이 되는 가장 작은 값 |
| `loop` | 준비 | 끔 | 반복 동작 |
| `max_colors` | 준비 | 64 | 키프레임 팔레트 최대 색 수 |
| `motion` | 동작 설정 | — | 동작 설명(영어 권장) |
| `style` | 동작 설정 | 측면·고정 카메라·단색 배경 문구 | motion 뒤에 붙는 공통 문구 |
| `seed` | 동작 설정 | 7(고정) | 구간 i는 seed + i를 쓴다 |
| `segment_frames` | 동작 설정 | 33 | 구간당 영상 프레임(4n+1, 16fps) |
| `frames` | 프레임 고르기 | 8 | 시트 총 프레임 수. 키프레임 자리는 항상 들어간다 |
| `use_source_keyframes` | 프레임 고르기 | 켬 | 키프레임 자리에 영상 대신 원본 키프레임 사용 |
| `despeckle` | 도트 정리 | 0.035 | 1칸짜리 잡티 합치기 강도(OKLab 거리) |
| `target_size` | 다운스케일 (Pixelize) | 64 | 줄인 뒤 긴 변 px(8의 배수) |
| `downscale_mode`, `thickness` | 다운스케일 (Pixelize) | contrast, 1 | 대비 기준으로 칸 색을 고르고, 외곽선을 1칸 두께로 살린다 |
| `upscale` | 다운스케일 (Pixelize) | 끔 | 켜면 원래 크기로 다시 키워 버린다. 끈 채로 둔다 |
| `tidy` | 축소 정리 | 켬 | 팔레트에 다시 맞춘 뒤 외톨이 점·구멍·어중간한 색 한 점을 정리. 눈처럼 주변과 뚜렷이 다른 한 점은 남긴다 |
| `name`, `fps` | 내보내기 | sprite, 12 | 출력 이름(ASCII 영숫자 `_` `-`), 재생 FPS |
| `open_in_aseprite` | 내보내기 | 켬 | 끝나면 Aseprite로 연다 |

## 4면도에서 키프레임 만들기 (Qwen-Image-Edit-2511)

설계: `Docs/superpowers/specs/2026-11-19-turnaround-keyframes-design.md`

캐릭터 4면도(LEFT·RIGHT·FRONT·BACK 가로 배치) 한 장에서 애님별 키프레임을 만들고, 위의 영상 공정까지 이어서 돌린다. 키프레임은 4면도를 직접 참조해서 그리므로 캐릭터가 틀어지지 않게 하려는 것이다.

```
4면도 ─▶ 면 찾기(옆·앞) ─┬─▶ Qwen-Image-Edit 2511 (옆·앞·포즈 가이드 참조, 1024² 초록 배경) ─▶ 배경 빼기·가이드 맞춤·정렬
                          │      ─▶ 🔧 Pixelize 64px ─▶ 캐릭터 팔레트에 맞춤 ─▶ 키프레임 PNG (input/sf_<캐릭터>_<포즈>.png)
                          └─▶ 옆모습을 선 자세 크기로 ─▶ 🔧 Pixelize ─▶ 캐릭터 팔레트(최대 32색)
키프레임 ─▶ (모델 내리기) ─▶ 애님마다 위의 Wan 2.2 영상 공정 ─▶ 시트·프레임·.aseprite
```

- 포즈는 `data/poses.json`(OpenPose 18점, 64px 스프라이트 좌표, 옆모습 오른쪽 방향, 4면도 비율 키 45px, 발바닥 y=58), 애님은 `data/anims.json`(키프레임 포즈, 반복, 프레임 수, 구간 프레임, 동작 문구)에 있다. 지금은 프로젝트 `Assets/Art`의 애님 9개와 같은 이름·프레임 수다.
- 추가 모델 4개(약 23GB, 모두 Apache-2.0)는 `models.json`의 `qwen_*` 항목이다. `install.ps1 -Download -ModelsRoot D:\test_65\ComfyUI-Models`로 받는다.

| 모델 | 폴더 | 크기 |
|---|---|---|
| qwen-image-edit-2511-Q4_K_M.gguf (unsloth) | diffusion_models | 12.84GB |
| qwen_2.5_vl_7b_fp8_scaled.safetensors (Comfy-Org) | text_encoders | 9.38GB |
| qwen_image_vae.safetensors (Comfy-Org) | vae | 0.25GB |
| Qwen-Image-Edit-2511-Lightning-4steps-V1.0-bf16.safetensors (lightx2v) | loras | 0.85GB |

**한 번에 (권장)** — ComfyUI가 떠 있을 때:

```powershell
python Tools/SpriteForge/make_character.py --turnaround <4면도 이미지> --character hoodie
python Tools/SpriteForge/make_character.py --turnaround <4면도> --character hoodie --anims Idle,Walk --keyframes-only
python Tools/SpriteForge/make_character.py --turnaround <4면도> --character hoodie --result <결과 폴더> --use punch=1
```

- 포즈마다 후보 `--candidates`장(기본 2, 시드 seed, seed+1 …)을 만들고 가이드 맞춤 점수가 높은 쪽을 쓴다. 다른 후보를 쓰려면 `--use 포즈=번호`(0부터)로 다시 실행한다. 그 포즈를 쓰는 애님만 다시 만든다.
- 중간에 끊기면 `--result <결과 폴더>`로 다시 실행한다. 끝난 키프레임·애님은 건너뛴다.
- Aseprite는 열지 않는다. Unity 프로젝트에는 쓰지 않는다.

**화면에서 포즈 하나씩** — `workflows/sprite_forge_qwen_keyframe.json`을 연다(API 형식은 `.api.json`). 4면도를 올리고 **포즈 가이드**에서 포즈를 고른 뒤 실행한다. **키프레임 저장**이 `publish`면 결과가 input 폴더에 `sf_<캐릭터>_<포즈>.png`로 저장되어, 영상 워크플로의 키프레임 칸에서 바로 고를 수 있다.

| 노드 | 하는 일 |
|---|---|
| SpriteForge · 4면도 | 배경과 다른 큰 덩어리를 왼쪽부터 면 이름에 붙이고 옆(`side`)·앞(`front`) 면을 잘라 낸다. 글자·안내선은 무시한다 |
| SpriteForge · 팔레트 기준 | 옆모습을 선 자세 크기·발 위치로 초록 캔버스에 놓는다. Pixelize로 줄여 캐릭터 팔레트를 뽑는 데 쓴다 |
| SpriteForge · 포즈 가이드 | 포즈의 막대 인형(1024²)과 프롬프트(포즈 설명 + `style`)를 만든다 |
| SpriteForge · 키프레임 맞춤 | 초록 배경을 빼고, 가이드와 겹치는 정도(`coverage`)·키 비율을 재고, 땅을 딛는 포즈는 발바닥을 땅 줄에, 공중 포즈는 가이드와 가장 많이 겹치는 자리에 옮긴다. 많이 옮겼거나 포즈·크기가 다르면 경고를 report에 남긴다 |
| SpriteForge · 키프레임 마무리 | 64px 그림을 캐릭터 팔레트에 맞추고 배경을 투명으로 바꾼다. 땅을 딛는 포즈는 발바닥 줄을 다시 맞춘다 |
| SpriteForge · 키프레임 저장 | output 아래에 키프레임·생성 원본·가이드·점수를 저장하고, `publish`면 input에도 저장한다 |

결과 폴더 `<ComfyUI output>/SpriteForge/<캐릭터>_<시각>/`:

- `keyframes/<포즈>.png`(고른 키프레임), `keyframes/<포즈>/seed<N>.png · seed<N>_raw.png · seed<N>.json · guide.png`(후보 전부)
- `overview/keyframes.png`(모든 포즈 ×4), `overview/<애님>.gif`, `overview/<애님>_compare.png`(위: 프로젝트 원본, 아래: 새 결과)
- `index.json`(포즈별 고른 시드·점수·경고, 애님별 영상 결과 폴더, 걸린 시간·최대 VRAM), `manifest.json`(4면도 해시, 설정, 데이터 파일 해시, 모델)
- 애님 영상 결과는 평소처럼 `SpriteForge/<캐릭터>_<애님>_<시각>/`에 생긴다.

## 포즈 편집으로 고해상도 키프레임 만들기

설계: `Docs/superpowers/specs/2026-11-20-game-pose-hires-keyframes-design.md`

4면도 한 장(과 선택으로 무기 그림)에서, 화면에서 직접 짠 포즈대로 고해상도 키프레임(R×R, 기본 640)을 만든다. 포즈는 게임 비율(머리가 키의 약 42%)이고 `data/poses_game.json`(승인된 GPT 4면도 기준)에 기본 세트 `g_*`가 있다. 칼 든 포즈를 지원한다. 위의 Qwen-Image-Edit 체인(모델 4개)을 그대로 쓴다.

```
4면도 ─▶ 면 찾기 ─┐
무기 그림 ─▶ 무기 ─┼─▶ 참고 그림 합치기 ─▶ Qwen-Image-Edit 2511 ─▶ 키프레임 맞춤 ─▶ (선택) 무기 붙이기 ─▶ 고해상도 마무리 ─▶ 키프레임 저장
포즈 편집 ─ guide·pose·report ┘
```

| 노드 (`SpriteForge/키프레임 생성`) | 하는 일 |
|---|---|
| SpriteForge · 포즈 편집 | 노드 안 편집 화면에서 막대 인형을 끌어 포즈를 짠다. 포즈 JSON은 숨은 `pose_json` 칸에 들어 있어 워크플로와 같이 저장된다. 출력: `guide`(1024² 가이드), `pose`, `report`(앞발·경고) |
| SpriteForge · 무기 | 무기 4면도(또는 옆모습 한 장)를 읽는다. 옆모습을 손잡이가 왼쪽이 되게 눕히고 쥐는 점·날 시작점·칼날 색을 찾는다. 출력: `weapon_ref`(Qwen 참고용), `weapon`, `preview` |
| SpriteForge · 참고 그림 합치기 | 참고 그림 3장과 프롬프트를 만든다. 무기가 있으면 image1 = 옆·앞모습을 붙인 한 장, image2 = 무기, image3 = 가이드. 없으면 옆·앞·가이드 3장. 프롬프트는 포즈 설명(앞발·양손·칼 위치 문장 포함) + `style` |
| SpriteForge · 무기 붙이기 | (선택) 그림 속 칼날을 찾아 지우고 무기 옆모습을 포즈에 맞게 돌려 붙인다. `sword_layer`와 쥔 손 주변 순서를 지킨다. 찾은 칼날이 포즈와 20° 넘게 다르거나 못 찾으면 경고를 남긴다 |
| SpriteForge · 고해상도 마무리 | 초록을 빼고, 칼을 뺀 키(머리 끝~발바닥)를 가이드에 맞춰(±20%) 발바닥은 땅 줄에 둔 뒤, R×R로 줄인다(`resolution` 512~704, 64 단위). 알파는 0/255 이진이다. 결과는 `키프레임 저장`에 이어 output과 input에 낸다 |

### 편집기 사용법

- 화면은 64×64 칸 격자다. 8칸마다 굵은 선이 있고, 초록 실선이 땅 줄, 노란 점선이 선 자세의 머리 끝이다.
- **손잡이(끌 수 있는 점):**
  - 손목·팔꿈치·발목·무릎: 끌면 부모 관절(어깨·엉덩이·팔꿈치·무릎)을 중심으로 뼈 길이를 유지한 채 돈다. 팔꿈치·무릎을 끌면 손목·발목이 같이 돈다. 칼 든 손의 손목·팔꿈치를 끌면 칼도 함께 돈다. 뼈 길이가 기본 체형보다 25% 넘게 어긋나면 그 뼈가 주황색으로 바뀐다. 자유 모드에서는 끈 점만 움직이고 길이는 유지되지 않는다.
  - 목(마름모): 엉덩이 중심을 축으로 상체(목·팔·얼굴·머리·칼)가 기울어진다. 엉덩이 중심(네모): 몸 전체(칼 포함) 이동.
  - 머리: 코·눈·귀는 머리에 고정돼 따로 끌 수 없다(입은 OpenPose 점에 없다). 머리 둘레의 점선 고리 손잡이(분홍 점)를 끌면 목을 축으로 머리와 얼굴 점이 함께 돈다(고개 숙이기·들기). 몸통 축 기준 ±60°까지다. 머리 중심 이동(원)은 자유 모드에서만 된다. 머리 크기는 머리 타원 오른쪽 아래 작은 네모.
  - 칼끝: 끌면 칼의 방향과 길이가 바뀐다(최소 2칸). 칼 손잡이는 칼 든 손 손목에 붙어 있고, 팔은 움직이지 않는다. 손목을 끌면 칼이 함께 돈다. 양손이면 두 번째 손과 팔만 따라온다.
  - 두 번째 손: 양손일 때만 나온다. 칼 축 위에서만 미끄러진다(쥐는 점 기준 -0.5~0.8 선분 길이). 칼이나 칼 든 손이 움직이면 두 번째 팔이 따라가고, 팔이 닿지 못하면 두 번째 손이 빨갛게 바뀌며 "두 번째 손이 닿지 않음"이 뜬다.
  - 점(칼끝 포함)이 칸 밖으로 나가는 결과는 적용되지 않는다. 끄는 중에는 그 움직임을 조용히 무시하고, 버튼 편집은 경고를 띄운다.
- **버튼과 칸:**
  - 프리셋 목록(`기본 세트`, `사용자 저장`)과 `불러오기`: 고른 프리셋으로 바꾼다. `name`·`text`도 같이 바뀐다.
  - `저장`: `name` 칸의 이름으로 사용자 프리셋에 저장한다. 이름이 `g_`로 시작하지 않으면 `g_`가 붙고 칸도 그 이름으로 바뀐다.
  - `다리 바꾸기`: 왼쪽·오른쪽 다리 점을 서로 바꿔 앞뒤 발을 한 번에 뒤집는다.
  - `칼 없음`, `칼 뒤로`(칼을 몸 뒤에 그림), `날 뒤집기`(외날 무기의 날 방향 반전), `양손`, `땅 딛음`(발바닥을 땅 줄에 맞춤).
  - `자유 모드`: 관절을 하나씩 따로 움직인다. 어깨·엉덩이·목 손잡이와 머리 중심 이동 손잡이도 생긴다(얼굴 점은 계속 머리에 고정).
  - `외곽선`: 막대 인형 둘레에 캐릭터 몸의 외곽선을 보여 준다(기본 켬). 포즈 잡는 참고용이라 저장되는 포즈, 가이드, 결과에는 영향이 없다. 체크로 끄고 켠다.
  - `text` 칸: 동작 설명(영어). 예: `end of a horizontal slash`.
- **앞발 표시:** 화면 왼쪽 위에 "앞발: 왼발 / 오른발 / 나란히"가 계산되어 나온다(두 발목의 x 비교). 이 값은 프롬프트의 앞발 문장에도 들어간다.
- **왼발·오른발의 뜻:** 캐릭터 자신의 왼쪽·오른쪽 발이다. 포즈는 오른쪽을 보는 옆모습이라, 관객에게 가까운 다리가 그녀의 **오른쪽**(`r_*`, 밝은 색, 위에 그림)이고 먼 다리가 **왼쪽**(`l_*`, 어두운 색, 아래에 그림)이다. 그래서 "왼발 앞"은 먼 쪽 다리가 앞이라는 뜻이다. 화면에는 "오른발(가까운 쪽)", "왼발(먼 쪽)"로 적힌다.

### 사용자 프리셋 파일과 백업

- 저장한 프리셋은 `data/poses_user.json`에 쌓인다(같은 이름이면 덮어쓴다). 기본 세트 `data/poses_game.json`은 건드리지 않는다.
- 덮어쓰기 전에 기존 파일을 `poses_user.json.bak`로 복사해 둔다.
- 사용자 파일이 깨져 읽을 수 없으면 `poses_user.broken-<시각>.json`으로 옆에 치워 두고 새로 시작한다. 화면에 경고가 뜬다.

### 키 크기 바꾸기 (`rescale_poses.py`)

게임 캐릭터의 선 자세 키를 바꾸면 포즈 전부를 새 키에 맞춰 줄이거나 키우고, 발바닥은 땅 줄에 그대로 둔다.

```powershell
python Tools/SpriteForge/rescale_poses.py --height 36
python Tools/SpriteForge/rescale_poses.py --height 36 --ground 60 --center 32 Tools/SpriteForge/data/poses_game.json
```

- 파일을 안 적으면 `data/poses_game.json`과(있으면) `data/poses_user.json`을 쓴다. 각 파일은 `<파일>.bak`로 복사한 뒤 다시 쓴다.
- 점이나 칼끝이 칸 밖으로 나가면 아무것도 쓰지 않고 멈춘다.

### 화면에서 실행

`workflows/sprite_forge_pose_keyframe.json`(칼 없는 기본)이나 `workflows/sprite_forge_pose_weapon_keyframe.json`(무기 그림 + 무기 붙이기 포함)을 연다. API 형식은 `.api.json`이다. 4면도(와 무기 그림)를 올리고, 편집기에서 포즈를 짠 뒤 실행한다. 새로 만들려면 아래처럼 ComfyUI를 띄운 채로 빌더를 돌린다.

```powershell
python Tools/SpriteForge/build_keyframe_workflow.py --which pose
```

### GPT 무기 4면도 프롬프트

무기 노드는 면들을 세워서 왼쪽에서 오른쪽으로 나란히 놓고, 손잡이가 아래이며 배경이 단색인 그림을 기대한다. GPT에는 다음 프롬프트를 쓴다(영어, 그대로).

> A weapon turnaround sheet of one katana for a 2D game character: four views of the same weapon standing upright side by side from left to right (flat side, edge, front, back), handle at the bottom and tip at the top, all the same size, plain solid light grey background, no shadows, no text, no labels, flat cel shading with a clean dark outline.

무기 노드는 `view_names`를 `SIDE,EDGE,FRONT,BACK`처럼 왼쪽부터 적고 `side`에 옆모습 면 이름을 적는다. 한 장짜리 옆모습이면 `view_names`를 `SIDE` 하나로 둔다. 손잡이가 아래면 `grip_side`는 `bottom`이다.

### 영상 단계로 잇기

고해상도 키프레임 2~5장을 위의 Wan 2.2 영상 워크플로의 키프레임 칸에 넣고 `input_cell = grid = R/64`(R=640이면 10), `downscale = 0`으로 돌린다. 결과는 64×64로 정리된 프레임과 R×R 원본 프레임이다.

## 출력

`<ComfyUI output>/SpriteForge/<name>_<YYYYMMDD_HHMMSS>/`

- `<name>_sheet.png`: 가로 한 줄 시트(프레임 크기 × N). 다운스케일을 쓰면 프레임 크기는 `target_size`다
- `frames/<name>-00.png …`: 개별 프레임
- `<name>.aseprite`: 프레임 시간 1000/fps ms, 태그 `<name>`(반복이면 무한, 아니면 1회), 고정 팔레트
- `raw/`: 고해상도 선택 프레임과 이어 붙인 영상(`<name>_stitched.webp`)
- `manifest.json`: 키프레임 해시, 설정(실제 출력 프레임 크기 `output_frame` 포함), 동작·시드, 팔레트, 프레임 선택, 흔들림 진단(경계 상자·무게중심·발 위치 변화), 모델 파일, 전체 프롬프트

모든 불투명 픽셀은 팔레트 색이고, 알파는 0 또는 255다. 이 조건은 매번 검사한다.

## 정리만 따로 하기 (ComfyUI 없이)

이미 있는 고해상도 프레임 폴더나 가로 시트를 격자·팔레트로 정리한다.

```powershell
python Tools/SpriteForge/cli.py clean --frames <폴더> --grid 8 --name run --out <출력 기준 폴더>
python Tools/SpriteForge/cli.py clean --sheet sheet.png --count 8 --grid 8 --name run --out <출력 기준 폴더> --palette keyframe.png --loop
```

numpy와 Pillow만 필요하다. RGB 입력은 `--background RRGGBB`(기본은 왼쪽 위 픽셀)를 배경으로 본다.

## 개발

```powershell
py -3.12 -m venv Library/SpriteForge/venv
Library/SpriteForge/venv/Scripts/python.exe -m pip install -r Tools/SpriteForge/requirements-dev.txt
Library/SpriteForge/venv/Scripts/python.exe -m pytest Tools/SpriteForge -q
py -3.12 Tools/SpriteForge/build_workflow.py                    # API JSON 다시 만들기
py -3.12 Tools/SpriteForge/run_integration.py --case smoke      # ComfyUI 실행 중일 때, 모델 없이
py -3.12 Tools/SpriteForge/run_integration.py --case attack --gpu-log
node --test Tools/SpriteForge/tests_js/                         # 편집기 계산(pose_geom.js) 테스트
```

- `spriteforge/`는 numpy·Pillow만 쓰는 코어다. `nodes.py`만 torch·ComfyUI에 의존한다.
- comfyui_essentials의 `🔧 Pixelize`는 `pixeloe.pixelize`를 불러오는데, pixeloe 0.1.x는 이 함수를 `pixeloe.legacy.pixelize`로 옮겼다. 그대로면 노드가 `ModuleNotFoundError`로 멈춘다. SpriteForge가 로드될 때 옛 이름을 새 위치로 이어 준다(`spriteforge/compat.py`). 두 패키지의 파일은 고치지 않는다.
- UI 워크플로(`sprite_forge_wan22_flf.json`)는 API JSON을 ComfyUI 프런트엔드(`app.loadApiJson`)로 불러와 저장한 것이다. 노드를 바꾸면 같은 방법으로 다시 만든다.

## 성능 (RTX 3060 12GB, RAM 24GB, 2026-11-18 측정)

64×64 프레임, grid 8(512×512 영상), 구간당 33프레임, 4단계 LoRA 기준이다.

| 경우 | 구간 | 걸린 시간 | 최대 VRAM(전체 GPU) |
|---|---|---|---|
| 공격, 키프레임 2장(첫 실행, 모델 로딩 포함) | 1 | 226초 | 11.8GB |
| 공격, 같은 설정 다시 실행 | 1 | 223~268초 | 11.7GB |
| 대기 반복(loop), 키프레임 2장 + 닫는 키프레임 | 2 | 507초(구간당 약 254초) | 11.7GB |

- 고·저노이즈 모델이 구간마다 번갈아 올라온다(각 약 8.8GB는 GPU, 0.5GB는 RAM). 다른 GPU 프로그램을 켜 두면 더 느려질 수 있다.
- 도트 정리는 프레임당 0.5~0.6초라 전체 시간에 비하면 작다.

## 품질 메모 (첫 시험 결과)

- 캐릭터 모양은 잘 유지되고, 정리 후 모든 픽셀이 키프레임 팔레트 안에 있다. 흔들림(몸 중심 이동)은 1px 미만이고, 발 위치는 그대로다.
- 키프레임 두 장의 차이가 작으면 동작 폭도 작다. 거의 같은 두 장으로 만든 대기 반복은 거의 정지 화면이 된다. 4단계 LoRA가 움직임을 줄이는 경향도 있다(공식 템플릿 안내). 동작이 크게 필요하면 키프레임을 더 벌리거나 중간 키프레임을 넣는다.
- 영상 모델이 캐릭터 밖에 1~3px짜리 점을 만들 때가 있다. 캐릭터 팔레트에 있는 색이면 정리 단계에서 남는다. Aseprite에서 지우면 된다.
- 설정값 비교(같은 시드): shift 8과 시점 문구 변경 모두 기본값보다 뚜렷이 낫지 않아 기본값(shift 5)을 유지했다. 시점 문구는 캐릭터에 맞게 `style`에서 고치는 것을 권한다.

## 4면도 일괄 실행 결과 (2026-11-19, hoodie 4면도, 포즈 14개·애님 9개)

RTX 3060 12GB, RAM 24GB. 게임을 켠 채(RAM 거의 가득) 낮은 우선순위로 돌린 값이라, 같은 일도 실행마다 2배까지 차이가 난다.

| 단계 | 개수 | 하나당 | 합계 | 최대 VRAM(전체 GPU) |
|---|---|---|---|---|
| Qwen 키프레임(후보 1개) | 14 | 148~229초(첫 장은 모델 로딩 포함) | 약 40분 | 10.9~11.3GB |
| Wan 애님(구간 9프레임/17프레임) | 9 | 507~1189초 | 약 114분 | 11.6~12.1GB |

전체 약 2시간 33분. 점수는 0.64~0.93이라 다시 뽑은 포즈는 없었다.

품질 메모:

- Qwen 원본은 4면도와 거의 같다(단발 금발, 빨간 눈, 후드, 흰 양말, 노란 신발). 포즈도 가이드를 잘 따른다.
- 64px로 줄이면 얼굴이 사라진다. 팔레트에서 머리카락(255,249,208)과 피부(255,248,245)가 거의 같은 색이고, 눈의 빨강이 팔레트에 없다. 머리가 밝은 공처럼 보인다.
- 6개 포즈(walk_a, walk_b, guard_bob, uppercut, stomp_raise, stomp)의 두 발 사이에 검은 바닥 그림자가 남아, Walk·AttackUP·AttackDown 영상에도 이어진다.
- 영상 가운데 프레임 몇 장(대개 4번째)에서 머리·다리가 회색이나 갈색으로 바뀐다. 실행 팔레트(64색)에 회색 계열이 있어서 팔레트 맞춤으로 돌아오지 않는다.
- 키가 약 49px(외곽선 포함)라 프로젝트 스프라이트(27px)의 약 1.8배다. `data/poses.json`의 `height_px`로 정한다.
- land_crouch(0.64)는 팔을 앞으로 뻗고 후드가 큰 검은 덩어리가 되어 JumpDown이 가장 어색하다. stomp 키프레임은 서 있는 자세와 거의 같다.
