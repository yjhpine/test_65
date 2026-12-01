# 4면도 → 애님 키프레임 생성 설계 (2026-11-19)

캐릭터 4면도 한 장을 넣으면 ComfyUI가 애님마다 첫·끝 키프레임(64×64 도트)을 만든다. 그 키프레임을 그대로 기존 SpriteForge 영상 단계(Wan 2.2 첫·끝 프레임 → 시트 → .aseprite)로 넘긴다. ChatGPT로 키프레임을 만들면 캐릭터가 조금씩 틀어져서, 4면도를 기준으로 같은 캐릭터를 유지하려는 것이다.

기존 설계 `2026-11-18-animation-sheet-workflow-design.md`가 범위 밖으로 둔 "키프레임 생성"을 이 문서가 다룬다. 기존 영상 공정은 바꾸지 않고 앞에 단계를 붙인다.

## 사용자 결정 (2026-11-19)

| 항목 | 결정 |
|---|---|
| 이유 | ChatGPT 생성 키프레임은 캐릭터가 조금씩 틀어진다. 4면도와 같은 캐릭터를 유지해야 한다 |
| 입력 | 캐릭터 4면도 한 장(LEFT·RIGHT·FRONT·BACK 가로 배치, 예: 1536×1024 일러스트). 이번 캐릭터는 사용자가 채팅에 첨부한 `5.webp`(세션 임시 폴더 `...\images\5.webp`): 연하늘 배경, 아래에 면 이름 글자, 가로 안내선과 왼쪽 위 "150 cm" 글자가 있다. RIGHT 면은 화면 오른쪽을 본다(확인함) |
| 결과 | 애님마다 첫·끝 키프레임을 만들고 다음 단계(SpriteForge 영상 공정)로 넘긴다 |
| 구현 위치 | ComfyUI 안. 기존 `Tools/SpriteForge`에 노드·워크플로를 더한다 |
| 모델 | 방식 A: Qwen-Image-Edit-2511 (Apache-2.0) 로컬 실행. 다운로드 4개 약 23GB 승인됨 |
| 첫 사용 | 공정이 완성되면 프로젝트에 있는 애님 9개를 이 캐릭터로 전부 만들어 보여 준다 |
| 교체 금지 | 프로젝트 에셋(`Assets/Art` 등)은 바꾸지 않는다. 결과는 ComfyUI 폴더에만 둔다 |
| 체형 | **4면도 비율(약 6.5등신) 그대로.** 큰 머리 SD 비율로 바꾸지 않는다 |
| 나머지 | 아래 "Claude가 정한 것"은 사용자가 체형만 바꿔 받아들였다 |

## 목표

- 4면도 + 캐릭터 이름 → 애님 9개의 키프레임 PNG(64×64 RGBA, 고정 팔레트) → 애님별 시트·개별 프레임·`.aseprite`. 명령 한 번으로 끝까지 간다.
- 같은 캐릭터의 모든 키프레임이 같은 크기·같은 발 위치·같은 팔레트를 쓴다. 애님끼리 이어 붙여도 튀지 않는다.
- ComfyUI 화면에서도 포즈 하나씩 만들어 보고, 결과 키프레임을 기존 영상 워크플로의 키프레임 칸에서 바로 고를 수 있다.
- 입력·설정·시드가 같으면 결과도 같다. manifest에 재현 정보를 남긴다.

## 하지 않을 것

- `Assets`에 쓰기, Unity 가져오기, 기존 프로젝트 애님 교체.
- 기존 영상 공정(Prepare~Export)의 동작 변경. 필요한 연결만 더한다.
- EnemyHit의 글리치(색 번짐) 효과 재현. 포즈만 만든다.
- 플레이어 외 캐릭터(몬스터 등)용 포즈 세트. 포즈 데이터 형식은 열어 두되 이번에는 이 캐릭터 체형 하나만 만든다.
- 영상 중간 프레임의 품질 자동 보정(다리 끊김 등). 지금처럼 결과를 그대로 보고한다.
- 이번 4개 외 추가 다운로드(배경 제거 모델, ControlNet 등). 필요해지면 먼저 사용자에게 묻는다.

## 실패로 보는 것

- 키프레임 캐릭터가 4면도와 다르다: 머리 모양·색, 눈 색, 후드·반바지·니삭스·노란 신발 중 하나라도 바뀐다.
- 요청한 포즈가 아니다(예: 펀치인데 팔을 내리고 있음).
- 한 캐릭터의 키프레임끼리 키·발 위치·팔레트가 달라 영상과 시트에서 튄다.
- 키프레임에 팔레트 밖 색, 반투명 픽셀, 배경 잔여물(초록 테두리, 그림자)이 남는다.
- RTX 3060 12GB, RAM 24GB에서 돌아가지 않는다.
- `Assets` 아래 파일이 하나라도 바뀐다.

## 제약과 현재 환경

- 모델 위치: `D:\test_65\ComfyUI-Models` (서버 시작 인자 `--extra-model-paths-config`의 두 번째 yaml). 받는 파일:

| 파일 | 폴더 | 크기(바이트) | 출처 |
|---|---|---|---|
| `qwen-image-edit-2511-Q4_K_M.gguf` | diffusion_models | 12,842,830,432 | unsloth/Qwen-Image-Edit-2511-GGUF |
| `qwen_2.5_vl_7b_fp8_scaled.safetensors` | text_encoders | 9,384,670,680 | Comfy-Org/Qwen-Image `split_files/text_encoders` |
| `qwen_image_vae.safetensors` | vae | 253,806,246 | Comfy-Org/Qwen-Image `split_files/vae` |
| `Qwen-Image-Edit-2511-Lightning-4steps-V1.0-bf16.safetensors` | loras | 849,608,296 | lightx2v/Qwen-Image-Edit-2511-Lightning |

- 위 4개는 지금 세션 임시 폴더의 `install.ps1` 복사본으로 받는 중이다. 저장소 `models.json`에는 이 4개를 추가만 하고, 받는 중에는 `install.ps1 -Download`를 다시 돌리지 않는다(같은 `.part` 파일을 두 곳에서 이어 받으면 깨진다). `install.ps1`의 기본 모델 폴더는 C:라서 확인할 때는 `-ModelsRoot D:\test_65\ComfyUI-Models`를 준다.
- 4면도는 세션 임시 폴더에 있어 지워질 수 있다. 일괄 실행이 처음에 ComfyUI input 최상위에 `sf_<캐릭터>_turnaround.png`로 복사하고 이후에는 그 파일을 쓴다.
- ComfyUI 0.34.6에 필요한 내장 노드가 있음을 확인했다: `TextEncodeQwenImageEditPlus`(참조 이미지 3장), `CLIPLoader`(type `qwen_image`), `ModelSamplingAuraFlow`, `CFGNorm`, `FluxKontextMultiReferenceLatentMethod`(`index_timestep_zero` 포함), `EmptySD3LatentImage`, `LoraLoaderModelOnly`. GGUF는 ComfyUI-GGUF의 `UnetLoaderGGUF`.
- RAM 24GB에 Qwen(12.8GB)+텍스트 인코더(9.4GB)와 Wan(9.6GB×2+6.7GB)을 한꺼번에 둘 수 없다. 키프레임 단계와 영상 단계는 **다른 워크플로**로 나누고, 그 사이에 ComfyUI `/free`(모델 내리기)를 부른다.
- 사용자는 작업 중 게임을 한다. 무거운 실행은 창 없이 낮은 우선순위로(`run-quiet.ps1` 방식), 브라우저·Aseprite 창을 띄우지 않는다.
- 기존 영상 공정에서 얻은 값: 반복 동작은 구간 9프레임이 17보다 낫고(달리기), 한 번 하는 동작은 17이 33보다 낫다(칼 휘두르기). 64px 축소는 `🔧 Pixelize` → `SpriteForge · 축소 정리` 사슬을 쓴다.
- 기존 키프레임 로더(`SpriteForgeKeyframe`)는 ComfyUI input 폴더 **최상위** 파일만 보여 준다.
- 참고: 사용자가 준 달리기 키프레임은 64×64 안에 키 약 45px(y 13~58), 옆모습 오른쪽 방향, 32~36색이다(체형은 SD). 프로젝트 애님도 SD 체형이다. 이번에는 4면도 비율(약 6.5등신)을 따르므로 프로젝트 애님과 체형이 다르다.

## 검토한 방식

| 방식 | 내용 | 장점 | 단점 |
|---|---|---|---|
| **A. Qwen-Image-Edit-2511 (선택)** | 4면도 옆·앞모습 + 포즈 가이드를 참조 이미지로 넣어 "이 캐릭터를 이 포즈로" 편집 생성 | 포즈를 그림으로 정확히 지시. 여러 장 참조로 캐릭터 일관성. Apache-2.0 | 약 23GB 다운로드. 12GB VRAM에서 빠듯 |
| C. Wan 2.2로 동작 영상 후 장면 고르기 | 옆모습 한 장을 시작 프레임으로 동작 영상을 만들고 첫·끝 장면 선택 | 다운로드 없음, 캐릭터 유지 좋음 | 포즈를 글로만 지시. 원하는 자세 보장 없음 |
| Flux Kontext dev | 이미지 편집 모델 | 품질 좋음 | 비상업 라이선스라 게임에 위험 |
| SDXL + IPAdapter + OpenPose | 기존 SDXL로 생성 | 이미 일부 설치 | 지금 겪는 캐릭터 틀어짐이 그대로. 추가 다운로드도 필요 |

사용자가 A를 골랐다.

## 설계

### 파일 위치 (추가분)

```
Tools/SpriteForge/
  spriteforge/turnaround.py   4면도에서 각 면 잘라내기
  spriteforge/poses.py        포즈 데이터 읽기·검사, 포즈 가이드 그리기
  spriteforge/keyart.py       생성 그림 → 배경 빼기, 가이드 맞춤 검사, 위치 보정, 팔레트 만들기·맞추기
  spriteforge/character.py    애님 데이터 읽기·검사, 일괄 실행 순서(ComfyUI 클라이언트는 주입)
  data/poses.json             포즈 정의 (64px 스프라이트 좌표)
  data/anims.json             애님 정의 (키프레임 포즈, 반복, 프레임 수, 구간 길이, 동작 문구)
  nodes.py                    새 노드 추가
  build_keyframe_workflow.py  키프레임 워크플로 API/UI JSON 생성
  make_character.py           일괄 실행 진입점 (4면도 → 키프레임 → 영상 → 한눈에 보기)
  models.json                 Qwen 파일 4개 추가 (install.ps1 -Check/-Download가 함께 다룸)
  workflows/sprite_forge_qwen_keyframe.json / .api.json
  tests/                      새 모듈 pytest
```

### 캐릭터 체형과 화면

- **4면도 비율 그대로(사용자 결정).** 머리는 키의 약 1/6.5다. 4면도의 머리·옷·색·비율을 모두 따른다.
- **옆모습, 오른쪽 방향.** 4면도의 RIGHT 면이 기준이다.
- 64×64 칸, 선 자세 키 45px(머리 약 7px), 발 바닥 줄 y=58, 몸 중심 x≈31. 설정값(`height_px`, `ground_y`)으로 바꿀 수 있다.

### 포즈 데이터 (`data/poses.json`)

- 포즈마다 OpenPose 몸 18점(코, 목, 어깨·팔꿈치·손목 좌우, 엉덩이·무릎·발목 좌우, 눈·귀)의 좌표를 **64×64 스프라이트 좌표**로 적는다. 옆모습이라 화면 쪽(가까운) 팔다리와 먼 팔다리를 OpenPose 좌우 색으로 구분한다.
- 필드: `points`, `head`(머리 타원 중심·반지름, 4면도 비율 전달용), `grounded`(발이 땅에 닿는 포즈인지), `text`(포즈를 말로 설명한 영어 한 줄, 생성 프롬프트에 들어감).
- 포즈 가이드는 1024×1024(=64×16)에 그린다. 검은 배경, OpenPose 색 팔다리, 머리 타원. 좌표 ×16이라 생성 그림이 곧 스프라이트 칸의 16배 확대가 되고, 축소할 때 위치 계산이 필요 없다.
- 이번에 만들 포즈 14개. 이어지는 애님끼리 포즈를 공유해서 이음매가 맞게 한다(선 자세, 전투 자세, 점프 최고점).

| 포즈 | 설명 |
|---|---|
| `stand` | 선 자세, 팔 내림 |
| `stand_inhale` | 숨 들이쉼: 어깨·머리 1px 위 |
| `walk_a` / `walk_b` | 걷기 접지: 오른발 앞 / 왼발 앞, 팔은 반대 |
| `jump_crouch` | 도약 직전 웅크림 |
| `jump_apex` | 공중 최고점, 무릎 접음 |
| `land_crouch` | 착지 웅크림 |
| `guard` / `guard_bob` | 전투 대기 자세 / 무릎 굽혀 1px 낮춤 |
| `punch` | 앞 주먹 어깨 높이로 쭉 뻗음 |
| `uppercut` | 주먹을 머리 위로 올려 치기, 몸 펴짐 |
| `stomp_raise` / `stomp` | 앞 무릎 높이 듦 / 앞발로 내려찍음 |
| `hurt` | 맞고 뒤로 젖힘 |

### 애님 데이터 (`data/anims.json`)

이름은 프로젝트 폴더 이름을 따른다(결과를 나란히 비교하기 쉽게). 프레임 수도 프로젝트와 같다. 반복이면 첫 포즈가 자동으로 끝에 붙는다(기존 `loop` 동작).

| 애님 | 프로젝트 폴더 | 프레임 | 반복 | 키프레임 포즈 | 구간 프레임 | 동작 문구(요지) |
|---|---|---|---|---|---|---|
| Idle | Idle | 8 | 예 | stand → stand_inhale | 9 | 제자리에서 숨쉬기 |
| Walk | Walk | 10 | 예 | walk_a → walk_b | 9 | 제자리 걷기 |
| JumpUP | Jump/JumpUP | 8 | 아니오 | jump_crouch → jump_apex | 17 | 웅크렸다 뛰어오름 |
| JumpDown | Jump/JumpDown | 8 | 아니오 | jump_apex → land_crouch | 17 | 떨어져 착지 |
| AttackWaiting | Attack/AttackWaiting | 8 | 예 | guard → guard_bob | 9 | 전투 자세로 들썩임 |
| AttackNomerl | Attack/AttackNomerl | 8 | 예 | guard → punch | 9 | 앞으로 곧게 펀치 후 복귀 |
| AttackUP | Attack/AttackUP | 8 | 예 | guard → uppercut | 9 | 어퍼컷 후 복귀 |
| AttackDown | Attack/AttackDown | 8 | 예 | guard → stomp_raise → stomp | 9 | 무릎 들어 내려찍기 후 복귀 |
| EnemyHit | EnemyHit | 8 | 아니오 | hurt → stand | 17 | 맞고 젖혔다 회복 |

- 검사: 포즈 이름이 `poses.json`에 있음, 키프레임 2~5장(반복이면 닫는 키 포함), 시트 프레임 수 ≥ 시트에 들어가는 키프레임 수, 구간 프레임 4n+1, 이름은 ASCII 영숫자·`_`·`-`.

### 공정

**1단계: 캐릭터 팔레트 (한 번, 생성 없음)**

- 4면도 RIGHT 면을 선 자세 크기(키 45px×16, 발 y=58×16)로 1024 캔버스 배경색 위에 놓고 `stand` 포즈와 같은 축소 사슬로 64px로 줄인다. 그 결과(배경 제외)에서 OKLab 군집으로 최대 32색을 뽑아 **캐릭터 팔레트**로 삼는다.
- 이후 모든 포즈와 영상 단계가 이 팔레트 안의 색만 쓴다. 4면도에서 바로 뽑으므로 생성 결과에 따라 색이 흔들리지 않는다.

**2단계: 포즈 (포즈마다)**

- 참조: image1 = 4면도 RIGHT 면, image2 = 4면도 FRONT 면, image3 = 해당 포즈 가이드. 모든 포즈가 4면도를 직접 참조해서, 생성본을 다시 참조할 때 생기는 틀어짐이 쌓이지 않는다.
- 포즈마다 후보 2장(시드 seed, seed+1)을 만들고, 가이드 맞춤 점수가 높은 쪽을 고른다. 후보는 모두 결과 폴더에 남긴다.

**한 포즈의 노드 사슬** (UI 워크플로 = 이 사슬 하나)

1. `SpriteForge · 4면도` (새 노드): 4면도 → 면 4개를 찾아 자른다. 배경색과 다른 큰 덩어리 4개를 왼쪽부터 LEFT·RIGHT·FRONT·BACK으로 붙이고, 글자·안내선 같은 작은 덩어리는 버린다. 면 이름 순서는 입력값(기본 `LEFT,RIGHT,FRONT,BACK`). 4개를 못 찾으면 오류. 출력 ref1 = RIGHT, ref2 = FRONT, 면 4개 미리보기.
2. `SpriteForge · 포즈 가이드` (새 노드): 포즈 이름(목록) → 가이드 이미지, 포즈 정보(맞춤 검사·보정용), 포즈 설명 문장.
3. Qwen 생성: `UnetLoaderGGUF` → `LoraLoaderModelOnly`(Lightning 4단계) → `ModelSamplingAuraFlow` → `CFGNorm`; `CLIPLoader(qwen_image)`; `VAELoader`; `TextEncodeQwenImageEditPlus`(ref1, ref2, 가이드) → `FluxKontextMultiReferenceLatentMethod`; `EmptySD3LatentImage` 1024×1024; `KSampler`; `VAEDecode`. 시작값은 공식 2511 템플릿과 Lightning 권장값(4 steps, cfg 1.0, euler/simple, shift 3.1, CFGNorm 1.0, `index_timestep_zero`, LoRA 1.0)이고, 튜닝에서 바꾼 값은 README와 워크플로 기본값에 남긴다.
4. 프롬프트: 고정 문장 + 포즈 설명. 요지: "그림 1(옆)·2(앞)의 캐릭터를 그림 3 막대 인형과 똑같은 자세로, 같은 체형 비율, 옆모습 오른쪽 방향, 전신, 평면 셀 채색, 진한 외곽선, 단색 초록(#00ff00) 배경, 그림자·글자 없음. 머리·눈·후드·반바지·니삭스·신발은 그대로." 정확한 문구는 튜닝에서 정한다.
5. `SpriteForge · 키프레임 맞춤` (새 노드): 생성 그림 + 포즈 정보 →
   - 초록 배경을 뺀다(가장자리에서 이어진 배경색 영역 + 색 거리).
   - 맞춤 점수: 가이드 팔다리 선 중 실루엣 안에 들어간 비율, 실루엣 키 ÷ 가이드 키. 점수가 기준 미만이면 경고(결과에 표시, 실패는 아님).
   - 위치 보정: `grounded` 포즈는 가장 아래 불투명 줄을 땅(y=58×16)에 맞춘다. 가로는 몸통 띠(가이드의 목~엉덩이 높이) 중심을 가이드 몸통 x에 맞춘다. 이동량이 2칸(32px)을 넘으면 경고.
   - 출력: 배경색 위의 1024 그림(다음 Pixelize용), 점수·경고 문자열.
6. `🔧 Pixelize` (기존 노드): 1024 → 64.
7. `SpriteForge · 키프레임 마무리` (새 노드): 팔레트 맞추기(캐릭터 팔레트가 연결되면 그것, 아니면 이 그림에서 32색으로 새로 뽑음) + 배경 투명 처리 + 기존 축소 정리(tidy). 64×64 RGBA, 알파 0/255, 팔레트 밖 색 없음을 코드로 검증한다. 팔레트 이미지도 출력한다.
8. `SpriteForge · 키프레임 저장` (출력 노드): 
   - ComfyUI input 최상위에 `sf_<캐릭터>_<포즈>.png` 저장. 기존 영상 워크플로의 키프레임 칸에서 바로 고를 수 있다.
   - 결과 폴더에 후보·가이드·생성 원본·점수 저장(아래 출력 위치).

**3단계: 영상 (애님마다)**

- 키프레임 단계가 끝나면 `/free`로 Qwen을 내린다.
- 애님마다 기존 영상 워크플로(`build_api`)를 그 애님의 키프레임 파일, 반복 여부, 프레임 수, 구간 프레임, 동작 문구, `downscale=64`로 실행한다. 출력 이름 `<캐릭터>_<애님>`.
- 기존 공정이 키프레임에서 팔레트를 뽑으므로, 키프레임이 캐릭터 팔레트를 쓰면 영상 결과도 그 안에 머문다.

### 일괄 실행 (`make_character.py`)

```
python make_character.py --turnaround 5.webp --character hoodie [--anims Idle,Walk,...] [--seed 7] [--candidates 2] [--keyframes-only] [--use POSE=후보번호]
```

- 순서: 4면도 복사 → 팔레트 → 포즈(필요한 것만, 중복 없이) → `/free` → 애님별 영상 → 한눈에 보기.
- 이어 하기: 같은 결과 폴더를 지정하면 이미 있는 키프레임·애님은 건너뛴다(중간에 끊겨도 처음부터 다시 하지 않음).
- `--use POSE=n`: 자동으로 고른 후보 대신 n번 후보를 쓰고 그 포즈를 쓰는 애님만 다시 만든다.
- ComfyUI 서버가 떠 있어야 한다. 서버 시작·종료는 하지 않는다. 창을 띄우지 않고 Aseprite도 열지 않는다(`open_in_aseprite=False`).
- 시간·최대 VRAM·최대 RAM을 단계별로 기록한다.

### 출력 위치

ComfyUI output 아래 `SpriteForge/<캐릭터>_<YYYYMMDD_HHMMSS>/`:

- `keyframes/<포즈>.png`: 고른 64×64 키프레임
- `keyframes/<포즈>/guide.png, cand_<n>_raw.png, cand_<n>.png, scores.json`
- `palette.png`, `turnaround_views.png`(잘라낸 면 4개)
- `overview/keyframes.png`: 모든 포즈 한 장(×4 확대)
- `overview/<애님>.gif`, `overview/compare.png`: 애님마다 프로젝트 원본(위)과 새 결과(아래) 나란히
- `index.json`: 애님별 영상 결과 폴더 경로(`SpriteForge/<캐릭터>_<애님>_<시각>/`), 설정, 모델 파일 이름, 시간·메모리
- `manifest.json`: 4면도 해시, 모든 설정, 시드, 프롬프트, 포즈 데이터 해시

`Assets` 아래에는 아무것도 쓰지 않는다. 프로젝트 애님은 비교 그림을 만들 때 읽기만 한다.

### 검증

- **코어 pytest (합성 데이터)**
  - 4면도: 사각형 사람 4개 + 글자 + 안내선이 있는 합성 시트 → 상자 4개를 왼쪽부터 찾음. 3개뿐이면 오류. ref1 = RIGHT, ref2 = FRONT.
  - 포즈: `poses.json` 검사(필수 점, 좌표 범위, 64칸 안). 가이드 그리기 결과가 정해진 위치(×16)에 선을 그림, 같은 입력이면 같은 그림.
  - 애님: `anims.json` 검사 규칙 전부, 실제 파일이 검사를 통과.
  - 맞춤: 가이드를 따라 그린 합성 실루엣은 점수가 높고, 옮기거나 다른 포즈면 낮음. `grounded` 보정 뒤 바닥 줄이 땅과 같음. 초록 배경 제거 뒤 초록 픽셀 0.
  - 팔레트: 같은 입력이면 같은 팔레트, 32색 이하. 마무리 결과는 팔레트 밖 색·반투명 0.
  - 워크플로 생성: Qwen 사슬 연결(참조 이미지 3칸, LoRA, 샘플러 값, 1024 latent), 잘못된 값 오류.
  - 일괄 실행: 가짜 ComfyUI 클라이언트로 순서(팔레트 → 포즈 → /free → 애님), 중복 포즈 한 번, 이어 하기 건너뛰기, `--use` 재생성 범위, 쓰기 경로가 결과 폴더·input 최상위 `sf_` 파일뿐인지.
- **실제 실행**
  - 포즈 1개(stand)로 시간·VRAM·RAM을 잰다. 이미지 한 장이 3분을 넘거나 메모리가 부족하면 멈추고 사용자에게 알린다(더 작은 양자화 파일은 추가 다운로드라 확인 필요).
  - 그다음 애님 9개 전체를 일괄 실행한다.

### 완성 기준

- 코어 테스트 통과, UI 워크플로가 ComfyUI API 검증(`/prompt`)을 통과.
- 애님 9개 일괄 실행이 끝까지 돌고 키프레임·시트·`.aseprite`가 나온다. `Assets`는 그대로다(`git status`로 확인).
- 결과를 키프레임 한 장 보기, 애님 GIF, 프로젝트 원본과 비교 그림으로 보여 주고, 품질을 있는 그대로 보고한다(캐릭터 닮음, 포즈 정확도, 영상 중간 프레임 문제).
- 프롬프트·샘플링 값은 stand와 포즈 2~3개로 **한 번** 맞춰 보고 기본값으로 저장한다. 그 이상의 품질 개선은 사용자가 결과를 본 뒤 정한다.

### 빌더에게 맡기는 것

노드 이름·표시 이름, 4면도 덩어리 찾기 세부(배경 추정, 최소 크기), 가이드 선 굵기·머리 표현, 포즈 14개의 실제 좌표(프로젝트 애님과 사용자의 달리기 키프레임을 참고), 맞춤 점수 식과 경고 기준, 프롬프트 문구, 샘플링 값 튜닝, 비교 그림 배치, UI 워크플로 JSON을 만드는 방법.

## Claude가 정한 것 (사용자 확인용)

- 옆모습 오른쪽 방향. 체형은 사용자 결정대로 4면도 비율.
- 64×64 칸에 키 45px, 발 바닥 y=58, 캐릭터 팔레트 최대 32색.
- 팔레트는 4면도 RIGHT 면을 같은 크기로 줄여서 뽑고, 모든 포즈가 4면도 RIGHT·FRONT 면을 직접 참조한다. (처음 안의 "선 자세를 먼저 만들어 기준으로 삼기"는 SD 체형으로 바꾸기 위한 것이라 뺐다.)
- 포즈마다 후보 2장 중 가이드에 더 잘 맞는 쪽을 자동으로 고른다.
- 애님 9개의 키프레임 포즈와 반복 여부는 위 표대로. 공격 애님은 전투 자세에서 시작해 돌아오는 반복으로 만든다.
- 구간 프레임은 2구간 이상 애님 9, 1구간 애님 17.
- EnemyHit 글리치 효과는 만들지 않는다.
- 키프레임 단계와 영상 단계는 워크플로를 나누고 사이에 모델을 내린다(RAM 24GB 때문).
- 결과는 ComfyUI output 폴더와 input 폴더의 `sf_` 파일에만 쓴다.
