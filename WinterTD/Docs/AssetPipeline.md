# Winter TD — 에셋 제작 파이프라인 (PC 무료 도구)

모든 에셋은 **키(id)** 하나로 연결된다. 코드가 찾는 키의 전체 목록과 프롬프트는
`Tools/prompts/asset_manifest.json`에 있다(`python Tools/prompts/build_manifest.py --check`로 누락 검사).
파일을 규칙대로 넣고 Unity 메뉴 **Winter TD ▸ Rebuild Catalogs**를 누르면 게임에 바로 반영된다.
없는 에셋은 기본 도형이나 무음으로 대체되므로 **어떤 순서로 만들어도 게임은 항상 실행된다.**

| 종류 | 도구 | 넣는 위치 | 파일 이름 |
|---|---|---|---|
| 3D 모델 | Blender | `Assets/Art/Models/` | `wtd_{id}.fbx` (예 `wtd_icicle_tower_lv2.fbx`) |
| 이펙트 | Unity 파티클 (+Wan2.2 플립북) | `Assets/Art/FX/` | `fx_*.prefab` |
| 영상 | Wan2.2 | `Assets/StreamingAssets/Video/` | `intro.mp4`, `victory.mp4`, `defeat.mp4` |
| 음성 | Qwen3-TTS | `Assets/Audio/Voice/` | `vo_*.wav` |
| 음악 | ACE-Step | `Assets/Audio/Music/` | `bgm_*.ogg` |
| 효과음 | Stable Audio Open | `Assets/Audio/Sfx/` | `sfx_*.wav`, 변형은 `sfx_ice_hit_01.wav`, `_02` … (랜덤 재생) |

---

## 1. Blender — 3D 모델
**이미 34개 기본 모델이 생성되어 있다** (`Assets/Art/Models`, 미리보기 `Docs/images/asset_preview.png`).

```bash
# Blender 4.2+ 에서 (Windows 예: "C:\Program Files\Blender Foundation\Blender 4.2\blender.exe")
blender -b -P Tools/blender/build_winter_assets.py -- --out Assets/Art/Models --preview preview.png
# 특정 에셋만 다시:
blender -b -P Tools/blender/build_winter_assets.py -- --out Assets/Art/Models --only yeti,prop_core
```
**직접 다듬을 때 규칙**
- 1 unit = 1 m = 보드 1칸. 탑 받침 지름 0.84 이하(칸을 넘지 않게). 피벗은 **바닥 중앙**.
- 정면은 **-Y**(Front 뷰에서 카메라를 바라보게) → Unity에서 +Z(진행 방향).
- 탑의 회전부(포신·수정)는 최상위 오브젝트 이름을 **`Head`** 로 → 게임이 표적 방향으로 돌린다.
- 머티리얼은 단색 Principled BSDF. 빛나는 부분만 Emission. 텍스처 없이 색만(모바일 최적화).
- 폴리곤 예산: 탑 300~800 tris, 병사 150~400, 설인 1,000 이하.
- 내보내기: FBX, Forward `-Z`, Up `Y`, Apply Scalings `FBX Units Scale`, Smoothing `Face`. (스크립트가 이 설정 그대로 내보냄)
- 애니메이션(선택): 병사에 `Walk`, `Die` 액션 → FBX에 Bake Animation 켜고 내보내기.

## 2. Wan2.2 — 컷신·이펙트 영상
- 권장 모델: **Wan2.2-TI2V-5B** (720p, 텍스트/이미지→영상). VRAM 24GB 기준, ComfyUI 오프로딩을 쓰면 더 작은 GPU에서도 해상도를 낮춰 돌릴 수 있다.
- 한 번에 약 5초(24fps 121프레임) → 여러 컷을 만들어 무료 편집기(DaVinci Resolve / Shotcut)로 이어 붙인다.
- **이미지→영상 팁**: Blender 미리보기 렌더(또는 게임 스크린샷)를 첫 프레임으로 넣으면 게임과 같은 화풍이 유지된다.
- 출력: 세로 **720×1280, H.264 MP4, 10MB 이하**.

| 파일 | 프롬프트 (manifest의 `intro`/`victory`/`defeat`) |
|---|---|
| intro.mp4 (4컷) | Cinematic aerial shot gliding over a frozen kingdom at dusk, snow-covered pine forests, a lone warm brazier fire glowing on a hill, icy towers with glowing blue crystals, purple portal opening… stylized low-poly 3D game art, portrait 9:16 |
| victory.mp4 | A small brazier fire flares into a huge warm flame, snow melts around it, golden sunrise… |
| defeat.mp4 | A brazier fire flickering and dying out in a blizzard, embers fading… |

**이펙트 플립북**: `fx_frost_nova` 등은 검은 배경으로 생성 → 16프레임 뽑아 4×4 시트로 합치기(무료 도구: ffmpeg `tile=4x4` 필터) → Unity 파티클 Texture Sheet Animation + Additive 머티리얼.
```bash
ffmpeg -i fx_frost_nova.mp4 -vf "fps=8,scale=128:128,tile=4x4" -frames:v 1 fx_frost_nova_flipbook.png
```

## 3. Qwen3-TTS — 해설 음성
1. **VoiceDesign** 모델(`Qwen3-TTS-12Hz-1.7B-VoiceDesign`)에 목소리 설명을 넣어 해설자 목소리를 만든다:
   > 중년 남성 해설자, 낮고 따뜻한 바리톤, 북방 기사단의 노장 같은 위엄, 또렷한 발음, 약간의 숨결, 서사적인 톤
2. 가장 마음에 드는 결과 1개(3~10초)를 레퍼런스로 저장.
3. **Base** 모델(음성 클론)에 그 레퍼런스를 넣고 모든 대사를 생성 → 모든 대사가 같은 음색이 된다.
4. Audacity(무료)로 앞뒤 무음 자르기, -1dB 노멀라이즈, 44.1kHz mono WAV.

| 키 | 대사 |
|---|---|
| vo_match_start | 꺼지지 않는 화로를 지켜라. 겨울이 온다! |
| vo_battle_start | 적이 몰려온다! 방어 태세! |
| vo_boss_incoming | 땅이 울린다… 설인이 깨어났다! |
| vo_core_critical | 화로의 불꽃이 꺼져간다! |
| vo_player_eliminated | 또 하나의 불씨가 꺼졌다. |
| vo_victory | 마지막 불꽃은 그대의 것이다. 승리! |
| vo_defeat | 화로가… 식어버렸다. |

## 4. ACE-Step — 배경 음악
- 입력: **Tags(스타일)** + **Lyrics**. 연주곡은 Lyrics에 `[instrumental]`만 넣는다.
- 공통 태그: `orchestral fantasy, winter, celesta, glockenspiel, strings, choir pads, sleigh bells, cinematic, game soundtrack`
- 루프 곡은 90~120초로 만들고, Audacity에서 마디가 맞는 지점을 찾아 잘라 루프를 만든다(끝 0.5초 페이드 대신 크로스페이드).
- 출력: OGG Vorbis 44.1kHz 스테레오. Unity에서 Streaming으로 불러온다(자동 설정됨).

| 키 | 추가 태그 | 길이 |
|---|---|---|
| bgm_menu | calm, mysterious, music box intro, 80 bpm, D minor | 120초 루프 |
| bgm_prep | light, curious, pizzicato strings, flute melody, 100 bpm | 90초 루프 |
| bgm_battle | epic, taiko and timpani, staccato strings, brass hits, 140 bpm | 120초 루프 |
| bgm_final | intense, full choir, fast strings ostinato, 160 bpm (생존자 3명 이하) | 120초 루프 |
| bgm_victory / bgm_defeat | triumphant fanfare / sad solo piano and cello | 20초 |

## 5. Stable Audio Open — 효과음
- 최대 47초 생성, 효과음은 0.3~3초로 짧게. 프롬프트 끝에 `clean, isolated, no music, no reverb tail, game sound effect`를 붙인다.
- 자주 나는 소리(타격·사망)는 **변형 3개**(`_01`~`_03`)를 만들어 반복감을 줄인다. 게임은 재생할 때 음높이도 ±6% 랜덤으로 바꾼다.
- Audacity: 앞 무음 0ms로 자르기(반응성!), -1dB 노멀라이즈, mono.
- 21개 효과음 목록과 프롬프트: `asset_manifest.json`의 `sfx_*`.

## 6. 라이선스 체크 (출시 전 반드시 각 모델 페이지에서 재확인)
| 도구 | 확인된 내용 | 주의 |
|---|---|---|
| Blender | GPL이지만 **만든 결과물은 내 것** | — |
| Wan2.2 | Apache 2.0으로 공개 | 생성물 사용 조건 재확인 |
| Qwen3-TTS | Apache 2.0으로 공개 | 실존 인물 목소리 클론 금지 |
| ACE-Step | Apache 2.0으로 소개됨 | 공식 저장소 LICENSE 확인 |
| Stable Audio Open | Stability AI Community License: 연매출 100만 달러 미만이면 상업적 사용 가능하다고 안내됨 | **자료마다 해석이 달라서** 1.0 모델의 LICENSE 원문을 꼭 확인 |
| 폰트 | Noto Sans KR (OFL) 권장 → `Assets/Fonts/`에 넣으면 셋업 메뉴가 자동 지정 | — |
