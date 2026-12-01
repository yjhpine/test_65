# CodixelFx

2026-11-30에 Codixel 스킬(`~/.claude/skills/codixel`, core/pixel.js, MIT)로 코드에서 그린 글리치 이펙트예요. 외부 그림을 쓰지 않았어요.
원본 코드와 미리보기: `D:/test_65/anims/fx_20261130` (glitch.js, pack.js, sheets/fx_sheets.json, glitch/scene_teleport_sheet.png).
처음에는 `claude/codixel-sprite-skill-check-c3231d` 브랜치(커밋 013261b9)에 들어갔고, 2026-12-01에 글리치 네 가지만 YJH로 가져왔어요.

| 폴더 | 크기 | 장 | 연결된 칸 (PlayerVfx.asset) |
|---|---|---|---|
| GlitchBurst | 48x48 | 7 (30fps 맞춤 9칸) | glitchEffectFrames (순간이동 출발·도착 터짐) |
| GlitchStreak | 32x16 | 8 | glitchStreakFrames (순간이동 줄기) |
| GlitchHit | 48x48 | 5 | finisherImpactFrames (적을 쓰러뜨린 타격) |
| GlitchKill | 64x64 | 8 (30fps 맞춤 12칸) | killShatterFrames (처치 분해) |

가져오기: 스프라이트 한 장, Point 필터, 압축 없음, **24 PPU**(36·39px 주인공과 같은 픽셀 크기, 미리보기와 같은 비율).
줄기와 처치 분해는 원래 픽셀 크기로, 터짐과 타격은 게임이 정한 크기(GlitchEffectSize 등)로 늘려 그려요.
