"""
asset_manifest.json 생성기. 게임 코드가 찾는 모든 에셋 키 + 도구 + 프롬프트를 한 곳에서 관리한다.
  python Tools/prompts/build_manifest.py          → Tools/prompts/asset_manifest.json
  python Tools/prompts/build_manifest.py --check  → 코드에서 쓰는 키가 빠짐없이 있는지 검사
"""
import json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))

STYLE_MUSIC = "orchestral fantasy, winter, celesta, glockenspiel, strings, choir pads, sleigh bells, cinematic, game soundtrack, high quality"
STYLE_SFX = "clean, isolated, no music, no reverb tail, game sound effect"

M = []
def add(key, tool, prompt, **kw):
    M.append(dict(key=key, tool=tool, prompt=prompt, **kw))

# ── 음악: ACE-Step (lyrics 칸에 [instrumental]) ──
add("bgm_menu", "ACE-Step", f"{STYLE_MUSIC}, calm, mysterious, music box intro, slow 80 bpm, D minor, loopable", seconds=120, loop=True)
add("bgm_prep", "ACE-Step", f"{STYLE_MUSIC}, light, curious, pizzicato strings, flute melody, building a village in snow, 100 bpm, loopable", seconds=90, loop=True)
add("bgm_battle", "ACE-Step", f"{STYLE_MUSIC}, epic, driving taiko and timpani, staccato strings, brass hits, battle, 140 bpm, loopable", seconds=120, loop=True)
add("bgm_final", "ACE-Step", f"{STYLE_MUSIC}, intense final battle, full choir, fast strings ostinato, heavy percussion, 160 bpm, loopable", seconds=120, loop=True)
add("bgm_victory", "ACE-Step", f"{STYLE_MUSIC}, triumphant fanfare, warm brass, bells, sunrise over snow, short ending", seconds=20, loop=False)
add("bgm_defeat", "ACE-Step", f"{STYLE_MUSIC}, sad, solo piano and cello, snowfall, fading embers, short ending", seconds=20, loop=False)

# ── 효과음: Stable Audio Open (최대 47초, 대부분 0.3~3초) ──
sfx = {
    "sfx_icicle_fire": ("sharp icicle shard whooshing through cold air, short crystalline swish", 0.6),
    "sfx_mortar_fire": ("wooden catapult thump launching a heavy snowball, deep thud", 0.8),
    "sfx_frost_fire": ("magical frost orb cast, shimmering icy chime with soft whoosh", 0.8),
    "sfx_ice_hit": ("small ice shard impact, glassy crack", 0.4),
    "sfx_snow_impact": ("heavy snowball splat impact, powdery burst", 0.7),
    "sfx_unit_death": ("small creature poof into snow dust, soft puff", 0.6),
    "sfx_golem_shatter": ("large ice block shattering into pieces, glass breaking, rumble", 1.5),
    "sfx_yeti_roar": ("huge yeti monster roar, deep growl, echoing in mountains", 2.5),
    "sfx_yeti_death": ("giant beast collapse into snow, groan and heavy thud", 2.0),
    "sfx_build": ("building placement, wood and stone thunk, snow crunch", 0.8),
    "sfx_upgrade": ("magical upgrade sparkle, rising icy chime arpeggio", 1.2),
    "sfx_sell": ("coins dropping into leather pouch", 0.8),
    "sfx_coin": ("single small gold coin clink", 0.3),
    "sfx_income": ("bag of coins jingle, satisfying reward", 1.0),
    "sfx_core_hit": ("fire brazier hit and hissing, ember crackle burst, warning", 1.0),
    "sfx_horn_battle": ("war horn blast in snowy mountains, viking horn", 2.5),
    "sfx_round_chime": ("soft bell chime, new round start", 1.5),
    "sfx_ui_tap": ("soft ui button tap, wooden click", 0.2),
    "sfx_ui_select": ("ui select, crisp snow crunch click", 0.25),
    "sfx_whoosh": ("quick cold wind whoosh transition", 0.6),
    "sfx_error": ("ui error buzz, short muted wooden knock twice", 0.4),
}
for k, (p, sec) in sfx.items():
    add(k, "Stable Audio Open", f"{p}, {STYLE_SFX}", seconds=sec, variants=3 if k in ("sfx_icicle_fire", "sfx_ice_hit", "sfx_unit_death", "sfx_snow_impact") else 1)

# ── 보이스: Qwen3-TTS (VoiceDesign 으로 목소리 생성 → Base 클론으로 전 대사 동일 음색) ──
ANNOUNCER = "중년 남성 해설자, 낮고 따뜻한 바리톤, 북방 기사단의 노장 같은 위엄, 또렷한 발음, 약간의 숨결, 서사적인 톤"
vo = {
    "vo_match_start": "꺼지지 않는 화로를 지켜라. 겨울이 온다!",
    "vo_battle_start": "적이 몰려온다! 방어 태세!",
    "vo_boss_incoming": "땅이 울린다… 설인이 깨어났다!",
    "vo_core_critical": "화로의 불꽃이 꺼져간다!",
    "vo_player_eliminated": "또 하나의 불씨가 꺼졌다.",
    "vo_victory": "마지막 불꽃은 그대의 것이다. 승리!",
    "vo_defeat": "화로가… 식어버렸다.",
}
for k, line in vo.items():
    add(k, "Qwen3-TTS", line, voice=ANNOUNCER, language="Korean")

# ── 영상: Wan2.2 (TI2V-5B 720p, 5초 클립 → 편집) ──
add("intro", "Wan2.2", "Cinematic aerial shot gliding over a frozen kingdom at dusk, snow-covered pine forests, a lone warm brazier fire glowing on a hill, icy towers with glowing blue crystals, purple portal opening in the far mountains with shadowy wraith soldiers marching out, stylized low-poly 3D game art, soft volumetric light, slow camera push-in, portrait 9:16",
    shots=4, output="StreamingAssets/Video/intro.mp4", resolution="720x1280")
add("victory", "Wan2.2", "A small brazier fire flares into a huge warm flame, snow melts around it, golden sunrise breaks through clouds over icy towers, banners waving, stylized low-poly 3D game art, joyful, slow orbit camera, portrait 9:16",
    shots=1, output="StreamingAssets/Video/victory.mp4", resolution="720x1280")
add("defeat", "Wan2.2", "A brazier fire flickering and dying out in a blizzard, embers fading, ice crawling over the stone, frost wraiths silhouettes in the snowstorm, stylized low-poly 3D game art, melancholic, slow push-in, portrait 9:16",
    shots=1, output="StreamingAssets/Video/defeat.mp4", resolution="720x1280")
# 이펙트용 루프 (플립북 텍스처로 굽기)
for k, p in {
    "fx_frost_nova": "expanding ring of frost magic, icy blue particles, top-down view, pure black background, seamless loop",
    "fx_core_hit": "burst of fire embers and sparks, orange, top-down view, pure black background",
    "fx_snow_burst": "powdery snow explosion puff, white, top-down view, pure black background",
}.items():
    add(k, "Wan2.2 → flipbook", p, shots=1, output=f"Assets/Art/FX/{k}_flipbook.png", resolution="512x512")

# ── 3D: Blender 스크립트가 생성 (Tools/blender/build_winter_assets.py) ──
for k in ["icicle_tower", "snow_mortar", "frost_spire", "barracks", "sled_lodge", "golem_forge", "crystal_mine"]:
    for lv in (1, 2, 3):
        add(f"{k}_lv{lv}", "Blender", "build_winter_assets.py", output=f"Assets/Art/Models/wtd_{k}_lv{lv}.fbx")
for k in ["snow_guard", "sled_scout", "ice_golem", "frost_wraith", "yeti", "prop_gate", "prop_core", "map_frame",
          "tile_snow", "tile_path", "proj_icicle", "proj_snowball", "proj_frost_orb"]:
    add(k, "Blender", "build_winter_assets.py", output=f"Assets/Art/Models/wtd_{k}.fbx")
for k in ["fx_ice_shard", "fx_unit_poof", "fx_golem_shatter", "fx_build_snow", "fx_sell_coins"]:
    add(k, "Unity Particle System", "Assets/Art/FX 에 프리팹으로 제작 (플립북은 Wan2.2 결과 사용 가능)", output=f"Assets/Art/FX/{k}.prefab")


def code_keys():
    keys = set()
    for dirpath, _, files in os.walk(os.path.join(ROOT, "Assets", "Scripts", "Game")):
        for f in files:
            if f.endswith(".cs"):
                src = open(os.path.join(dirpath, f), encoding="utf-8").read()
                keys |= set(re.findall(r'"((?:bgm|sfx|vo|fx|proj|prop|tile|map)_[a-z_]+)"', src))
    return keys


if __name__ == "__main__":
    out = os.path.join(HERE, "asset_manifest.json")
    with open(out, "w", encoding="utf-8") as fp:
        json.dump({"game": "Winter TD", "assets": M}, fp, ensure_ascii=False, indent=2)
    print(f"{len(M)} assets → {out}")
    if "--check" in sys.argv:
        have = {a["key"] for a in M}
        missing = sorted(code_keys() - have)
        print("missing in manifest:", missing or "none")
        sys.exit(1 if missing else 0)
