"""
Winter TD — 저폴리 기본 에셋 생성기 (Blender 4.2+ / 5.x)

  blender -b -P Tools/blender/build_winter_assets.py -- --out Assets/Art/Models [--preview preview.png]
  (또는 pip 의 bpy 모듈:  python build_winter_assets.py --out ...)

모든 타워(3레벨)·병사·소품·타일을 절차적으로 만들어 FBX 로 내보낸다.
이것은 "출발점"이다: 생성된 .blend 를 열어 아티스트가 다듬거나, 같은 이름으로 교체하면
Unity 메뉴 Winter TD ▸ Rebuild Catalogs 가 파일 이름(wtd_{id}.fbx)으로 자동 연결한다.

규칙
 - 1 Blender unit = 1 m = 보드 1칸. 피벗은 바닥 중앙(z=0).
 - 정면은 Blender -Y (Front 뷰에서 카메라를 바라봄) → Unity +Z
 - 타워의 회전부는 최상위 오브젝트 "Head" (Unity 에서 표적 방향으로 회전)
 - 머티리얼은 단색 Principled BSDF (모바일: 텍스처 없이 색만) + 일부 Emission
"""
import argparse
import math
import os
import random
import sys

import bpy

# ─────────────────────────── 팔레트 (Game/Palette.cs 와 동일) ───────────────────────────
PALETTE = {
    "snow": (0xEA, 0xF2, 0xF8), "snow_shadow": (0xBF, 0xD3, 0xE6), "path": (0x8F, 0xA7, 0xBF),
    "ice": (0x7F, 0xD3, 0xF7), "deep_ice": (0x2B, 0x6C, 0xB0), "ember": (0xFF, 0x8A, 0x3D),
    "wraith": (0x6B, 0x5B, 0xD6), "crystal": (0xB9, 0x8C, 0xFF), "gold": (0xFF, 0xC8, 0x45),
    "stone": (0x6E, 0x7F, 0x96), "stone_dark": (0x46, 0x52, 0x66), "wood": (0x8A, 0x5A, 0x3C),
    "wood_dark": (0x5C, 0x3B, 0x28), "iron": (0x3A, 0x40, 0x4A), "fur": (0xF4, 0xF1, 0xEA),
    "cloth_red": (0xC2, 0x3B, 0x3B), "pine": (0x2F, 0x5D, 0x50), "skin": (0xE8, 0xB8, 0x96),
}
GLOW = {"ice": 2.0, "ember": 4.0, "wraith": 3.0, "crystal": 2.5, "gold": 1.5}


def srgb_to_linear(c):
    c /= 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


_mats = {}


def mat(name, glow=False):
    key = name + ("_glow" if glow else "")
    if key in _mats and _mats[key].name in bpy.data.materials:
        return _mats[key]
    m = bpy.data.materials.new("wtd_" + key)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    rgb = tuple(srgb_to_linear(v) for v in PALETTE[name]) + (1.0,)
    bsdf.inputs["Base Color"].default_value = rgb
    bsdf.inputs["Roughness"].default_value = 0.35 if name in ("ice", "deep_ice", "crystal") else 0.8
    if glow:
        bsdf.inputs["Emission Color"].default_value = rgb
        bsdf.inputs["Emission Strength"].default_value = GLOW.get(name, 2.0)
    m.diffuse_color = rgb
    _mats[key] = m
    return m


# ─────────────────────────── 기본 도형 ───────────────────────────
def _finish(obj, material, name):
    obj.name = name
    if material is not None:
        obj.data.materials.clear()
        obj.data.materials.append(material)
    for p in obj.data.polygons:
        p.use_smooth = False
    return obj


def cyl(name, r, h, z=0.0, verts=6, material=None, r2=None, x=0.0, y=0.0, rot=(0, 0, 0)):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=h, location=(x, y, z + h / 2), rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r2, depth=h, location=(x, y, z + h / 2), rotation=rot)
    return _finish(bpy.context.active_object, material, name)


def cone(name, r, h, z=0.0, verts=6, material=None, x=0.0, y=0.0, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=0, depth=h, location=(x, y, z + h / 2), rotation=rot)
    return _finish(bpy.context.active_object, material, name)


def box(name, sx, sy, sz, z=0.0, material=None, x=0.0, y=0.0, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z + sz / 2), rotation=rot)
    o = bpy.context.active_object
    o.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return _finish(o, material, name)


def ico(name, r, z=0.0, material=None, x=0.0, y=0.0, sub=1, squash=1.0, seed=None):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=r, location=(x, y, z))
    o = bpy.context.active_object
    o.scale = (1, 1, squash)
    if seed is not None:  # 바위처럼 울퉁불퉁하게
        rnd = random.Random(seed)
        for v in o.data.vertices:
            v.co *= 0.85 + rnd.random() * 0.3
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return _finish(o, material, name)


def join(objs, name):
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")  # 커서=원점 → 바닥 중앙 피벗
    return o


def plinth(lv):
    """모든 타워 공통 받침: 육각 석재 + 눈 덮개"""
    r = 0.42
    parts = [cyl("p", r, 0.16, material=mat("stone_dark")),
             cyl("p2", r * 0.92, 0.05, z=0.16, material=mat("snow"))]
    for i in range(lv):  # 레벨 표시: 받침 앞쪽의 금색 징
        a = -math.pi / 2 + (i - (lv - 1) / 2) * 0.35
        parts.append(ico("stud", 0.035, z=0.09, x=math.cos(a) * r * 0.98, y=math.sin(a) * r * 0.98, material=mat("gold", True)))
    return parts


# ─────────────────────────── 타워 ───────────────────────────
def icicle_tower(lv):
    h = 0.55 + 0.18 * lv
    base = plinth(lv) + [cyl("body", 0.27, h, z=0.21, verts=6, r2=0.2, material=mat("stone")),
                         cyl("ring", 0.25, 0.06, z=0.21 + h, verts=6, material=mat("snow"))]
    top = 0.27 + h
    head = [cyl("cup", 0.2, 0.08, z=top, verts=6, material=mat("iron"))]
    n = 3 + lv * 2
    for i in range(n):
        a = i / n * math.tau
        tilt = 0.35 if i else 0
        head.append(cone("ice", 0.06 + 0.01 * lv, 0.32 + 0.06 * lv, z=top + 0.05, x=math.cos(a) * 0.09 * (i > 0), y=math.sin(a) * 0.09 * (i > 0),
                         verts=5, material=mat("ice", lv == 3), rot=(math.sin(a) * -tilt, math.cos(a) * tilt, 0)))
    head.append(cone("tip", 0.08, 0.5 + 0.1 * lv, z=top + 0.05, verts=5, material=mat("ice", True)))
    return [join(base, "Base"), join(head, "Head")]


def snow_mortar(lv):
    base = plinth(lv) + [cyl("drum", 0.36, 0.18, z=0.21, verts=8, material=mat("wood")),
                         cyl("band", 0.37, 0.04, z=0.3, verts=8, material=mat("iron"))]
    r = 0.12 + 0.025 * lv
    head = [box("yoke", 0.5, 0.12, 0.14, z=0.39, material=mat("wood_dark")),
            cyl("barrel", r, 0.42 + 0.06 * lv, z=0.0, verts=8, material=mat("iron"), y=-0.05, rot=(math.radians(-50), 0, 0)),
            ico("ball", r * 0.85, z=0.78 + 0.05 * lv, y=-0.33 - 0.03 * lv, material=mat("snow"))]
    head[1].location.z += 0.42
    if lv >= 2:
        head.append(cyl("band2", r * 1.15, 0.05, verts=8, material=mat("gold"), y=-0.17, z=0.55, rot=(math.radians(-50), 0, 0)))
    return [join(base, "Base"), join(head, "Head")]


def frost_spire(lv):
    h = 0.8 + 0.25 * lv
    base = plinth(lv) + [cyl("obelisk", 0.2, h, z=0.21, verts=4, r2=0.06, material=mat("deep_ice"))]
    top = 0.21 + h + 0.25
    head = [ico("orb", 0.13 + 0.02 * lv, z=top, material=mat("ice", True), sub=2)]
    for i in range(lv * 2):
        a = i / (lv * 2) * math.tau
        head.append(cone("shard", 0.04, 0.16, z=top - 0.08, x=math.cos(a) * 0.28, y=math.sin(a) * 0.28, verts=4, material=mat("ice")))
    return [join(base, "Base"), join(head, "Head")]


def hut(w, d, h, roof_color="snow", wall="wood", x=0.0, y=0.0, z=0.21):
    parts = [box("wall", w, d, h, z=z, x=x, y=y, material=mat(wall)),
             box("door", w * 0.3, 0.02, h * 0.6, z=z, x=x, y=y - d / 2 - 0.005, material=mat("wood_dark"))]
    roof = cone("roof", max(w, d) * 0.78, h * 0.9, z=z + h, verts=4, x=x, y=y, material=mat(roof_color), rot=(0, 0, math.pi / 4))
    parts.append(roof)
    return parts


def barracks(lv):
    parts = plinth(lv) + hut(0.5 + 0.06 * lv, 0.45, 0.32 + 0.05 * lv)
    pole_h = 0.7 + 0.15 * lv
    parts += [cyl("pole", 0.02, pole_h, z=0.21, x=0.3, y=0.15, verts=6, material=mat("wood_dark")),
              box("flag", 0.02, 0.2, 0.13, z=0.21 + pole_h - 0.15, x=0.3, y=0.05, material=mat("ember"))]
    if lv >= 3:
        parts += [box("shield", 0.14, 0.03, 0.16, z=0.32, x=-0.12, y=-0.25, material=mat("ember"))]
    return [join(parts, "Base")]


def sled_lodge(lv):
    parts = plinth(lv) + hut(0.62, 0.36 + 0.04 * lv, 0.26, wall="wood_dark", y=0.05)
    sled = [box("sled", 0.18, 0.34, 0.05, z=0.26, x=0.0, y=-0.3, material=mat("wood")),
            box("runner1", 0.02, 0.4, 0.03, z=0.22, x=-0.08, y=-0.3, material=mat("iron")),
            box("runner2", 0.02, 0.4, 0.03, z=0.22, x=0.08, y=-0.3, material=mat("iron"))]
    parts += sled
    if lv >= 2:
        parts.append(cyl("chimney", 0.05, 0.25, z=0.55, x=0.18, y=0.1, verts=6, material=mat("stone")))
    return [join(parts, "Base")]


def golem_forge(lv):
    s = 0.5 + 0.05 * lv
    parts = plinth(lv) + [box("forge", s, s, 0.38, z=0.21, material=mat("stone")),
                          box("mouth", s * 0.45, 0.02, 0.16, z=0.25, y=-s / 2 - 0.005, material=mat("ember", True)),
                          cyl("chimney", 0.08, 0.35 + 0.1 * lv, z=0.59, x=0.14, y=0.12, verts=6, material=mat("stone_dark"))]
    for i in range(lv):
        parts.append(cone("crystal", 0.06, 0.25, z=0.59, x=-0.15 + i * 0.09, y=-0.1, verts=4, material=mat("ice", True), rot=(0.2, -0.2 + i * 0.2, 0)))
    return [join(parts, "Base")]


def crystal_mine(lv):
    parts = plinth(lv) + [ico("rock", 0.33, z=0.25, material=mat("stone"), squash=0.7, seed=7 + lv)]
    for i in range(2 + lv * 2):
        a = i * 2.4
        rr = 0.12 + (i % 3) * 0.05
        parts.append(cone("gem", 0.05 + 0.01 * lv, 0.25 + (i % 2) * 0.12, z=0.3, x=math.cos(a) * rr, y=math.sin(a) * rr, verts=4,
                          material=mat("crystal", lv == 3 or i == 0), rot=(math.cos(a) * 0.4, math.sin(a) * 0.4, a)))
    parts += [box("cart", 0.18, 0.14, 0.09, z=0.22, x=0.24, y=-0.24, material=mat("iron")),
              ico("ore", 0.05, z=0.33, x=0.24, y=-0.24, material=mat("crystal", True))]
    return [join(parts, "Base")]


# ─────────────────────────── 병사 (정면 = -Y) ───────────────────────────
def snow_guard():
    p = [cyl("legs", 0.09, 0.18, verts=6, material=mat("wood_dark")),
         cyl("coat", 0.13, 0.24, z=0.16, verts=6, r2=0.1, material=mat("cloth_red")),
         ico("head", 0.09, z=0.48, material=mat("skin")),
         cyl("hood", 0.11, 0.08, z=0.5, verts=6, material=mat("fur")),
         cyl("shield", 0.11, 0.03, z=0.28, y=-0.14, x=-0.05, verts=8, material=mat("ember"), rot=(math.pi / 2, 0, 0)),
         cyl("spear", 0.012, 0.65, z=0.05, x=0.14, verts=4, material=mat("wood")),
         cone("tip", 0.03, 0.1, z=0.7, x=0.14, verts=4, material=mat("ice"))]
    return [join(p, "Body")]


def sled_scout():
    p = [box("sled", 0.22, 0.4, 0.06, z=0.04, material=mat("wood")),
         box("r1", 0.02, 0.46, 0.03, z=0.0, x=-0.09, material=mat("iron")),
         box("r2", 0.02, 0.46, 0.03, z=0.0, x=0.09, material=mat("iron")),
         cyl("rider", 0.08, 0.18, z=0.1, y=0.05, verts=6, material=mat("cloth_red")),
         ico("head", 0.07, z=0.35, y=0.05, material=mat("skin")),
         cone("hat", 0.07, 0.12, z=0.38, y=0.05, verts=6, material=mat("fur"))]
    return [join(p, "Body")]


def ice_golem():
    p = [box("legL", 0.14, 0.14, 0.22, x=-0.1, material=mat("deep_ice")),
         box("legR", 0.14, 0.14, 0.22, x=0.1, material=mat("deep_ice")),
         box("torso", 0.42, 0.3, 0.36, z=0.2, material=mat("ice"), rot=(0, 0, 0.1)),
         box("head", 0.18, 0.16, 0.14, z=0.56, y=-0.03, material=mat("ice")),
         box("eye", 0.12, 0.02, 0.03, z=0.62, y=-0.115, material=mat("ice", True)),
         box("armL", 0.12, 0.12, 0.34, z=0.12, x=-0.28, material=mat("deep_ice"), rot=(0, 0.25, 0)),
         box("armR", 0.12, 0.12, 0.34, z=0.12, x=0.28, material=mat("deep_ice"), rot=(0, -0.25, 0))]
    for i in range(3):
        p.append(cone("spike", 0.05, 0.18, z=0.52, x=-0.12 + i * 0.12, y=0.1, verts=4, material=mat("ice", True)))
    return [join(p, "Body")]


def frost_wraith():
    p = [cone("robe", 0.16, 0.5, z=0.08, verts=6, material=mat("wraith"), rot=(math.pi, 0, 0)),
         cone("hood", 0.13, 0.26, z=0.38, verts=6, material=mat("wraith")),
         box("eyes", 0.1, 0.02, 0.025, z=0.46, y=-0.1, material=mat("ice", True))]
    return [join(p, "Body")]


def yeti():
    p = [ico("body", 0.4, z=0.5, material=mat("fur"), squash=1.15, seed=3),
         ico("belly", 0.22, z=0.45, y=-0.25, material=mat("snow_shadow"), squash=1.2),
         box("face", 0.26, 0.05, 0.16, z=0.75, y=-0.36, material=mat("deep_ice")),
         box("eyes", 0.16, 0.02, 0.03, z=0.8, y=-0.39, material=mat("ice", True)),
         ico("armL", 0.15, z=0.42, x=-0.42, material=mat("fur"), squash=2.0),
         ico("armR", 0.15, z=0.42, x=0.42, material=mat("fur"), squash=2.0),
         cone("hornL", 0.05, 0.2, z=0.9, x=-0.15, verts=5, material=mat("snow"), rot=(0, -0.5, 0)),
         cone("hornR", 0.05, 0.2, z=0.9, x=0.15, verts=5, material=mat("snow"), rot=(0, 0.5, 0)),
         ico("footL", 0.13, z=0.06, x=-0.18, y=-0.05, material=mat("fur"), squash=0.6),
         ico("footR", 0.13, z=0.06, x=0.18, y=-0.05, material=mat("fur"), squash=0.6)]
    return [join(p, "Body")]


# ─────────────────────────── 소품 / 타일 / 투사체 ───────────────────────────
def prop_gate():
    p = [box("pillarL", 0.22, 0.25, 1.1, x=-0.5, material=mat("deep_ice")),
         box("pillarR", 0.22, 0.25, 1.1, x=0.5, material=mat("deep_ice")),
         box("lintel", 1.3, 0.3, 0.2, z=1.05, material=mat("ice")),
         box("portal", 0.78, 0.04, 1.0, z=0.02, material=mat("wraith", True))]
    for i in range(5):
        p.append(cone("icicle", 0.04, 0.22, z=0.83, x=-0.5 + i * 0.25, verts=4, material=mat("ice"), rot=(math.pi, 0, 0)))
    return [join(p, "Base")]


def prop_core():
    """겨울 화로(Winter Hearth): 끝없는 겨울 속 마지막 불씨. 플레이어의 '체력'."""
    p = [cyl("pedestal", 0.45, 0.2, verts=8, material=mat("stone_dark")),
         cyl("bowl", 0.38, 0.14, z=0.2, verts=8, r2=0.46, material=mat("iron")),
         ico("fire", 0.22, z=0.5, material=mat("ember", True), squash=1.5),
         cone("flame", 0.14, 0.45, z=0.5, verts=6, material=mat("gold", True))]
    for i in range(4):
        a = i / 4 * math.tau + 0.4
        p.append(box("log", 0.08, 0.36, 0.08, z=0.3, x=math.cos(a) * 0.15, y=math.sin(a) * 0.15, material=mat("wood"), rot=(0.5, 0, a)))
    return [join(p, "Base")]


def tile(kind):
    if kind == "snow":
        p = [box("slab", 0.96, 0.96, 0.12, z=-0.12, material=mat("snow"))]
    else:
        p = [box("slab", 0.98, 0.98, 0.08, z=-0.16, material=mat("path")),
             box("frost", 0.5, 0.5, 0.005, z=-0.08, material=mat("snow_shadow"), rot=(0, 0, 0.6))]
    return [join(p, "Tile")]


def map_frame():
    """7x11 보드 둘레의 절벽·전나무·눈 더미. 경로와 무관하므로 축 방향이 뒤집혀도 안전."""
    rnd = random.Random(42)
    p = [box("cliff", 8.6, 12.6, 0.6, z=-0.8, material=mat("stone_dark"))]
    hw, hh = 3.5 + 0.55, 5.5 + 0.55
    for i in range(46):
        side = i % 4
        t = rnd.uniform(-1, 1)
        x, y = [(t * hw, hh), (t * hw, -hh), (hw, t * hh), (-hw, t * hh)][side]
        x += rnd.uniform(-0.25, 0.25) * (side >= 2)
        y += rnd.uniform(-0.25, 0.25) * (side < 2)
        if rnd.random() < 0.55:
            s = rnd.uniform(0.6, 1.2)
            p.append(cyl("trunk", 0.05 * s, 0.2 * s, z=-0.2, x=x, y=y, verts=5, material=mat("wood_dark")))
            for k in range(3):
                p.append(cone("pine", (0.38 - k * 0.1) * s, 0.4 * s, z=-0.05 + k * 0.25 * s, x=x, y=y, verts=6, material=mat("pine" if k < 2 else "snow")))
        else:
            p.append(ico("drift", rnd.uniform(0.2, 0.4), z=-0.15, x=x, y=y, material=mat("snow"), squash=0.5, seed=i))
    return [join(p, "Frame")]


def proj_icicle():
    return [join([cone("c", 0.04, 0.3, verts=4, material=mat("ice", True), rot=(-math.pi / 2, 0, 0), z=-0.15)], "Proj")]


def proj_snowball():
    return [join([ico("s", 0.13, material=mat("snow"), sub=1)], "Proj")]


def proj_frost_orb():
    return [join([ico("o", 0.1, material=mat("ice", True), sub=2)], "Proj")]


ASSETS = {}
for _lv in (1, 2, 3):
    for _fn in (icicle_tower, snow_mortar, frost_spire, barracks, sled_lodge, golem_forge, crystal_mine):
        ASSETS[f"{_fn.__name__}_lv{_lv}"] = (lambda f=_fn, l=_lv: f(l))
for _fn in (snow_guard, sled_scout, ice_golem, frost_wraith, yeti, prop_gate, prop_core, map_frame, proj_icicle, proj_snowball, proj_frost_orb):
    ASSETS[_fn.__name__] = _fn
ASSETS["tile_snow"] = lambda: tile("snow")
ASSETS["tile_path"] = lambda: tile("path")
ASSETS["frost_wraith"] = frost_wraith


# ─────────────────────────── 실행 ───────────────────────────
def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _mats.clear()
    bpy.context.scene.cursor.location = (0, 0, 0)


def export_all(out_dir):
    os.makedirs(out_dir, exist_ok=True)
    for name, build in ASSETS.items():
        reset_scene()
        build()
        path = os.path.join(out_dir, f"wtd_{name}.fbx")
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=False, object_types={"MESH", "EMPTY"},
            axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
            mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False,
        )
        print("exported", path)


def render_preview(path):
    """에셋 전체를 한 장에: 타워 3레벨 x 7종 + 병사/소품"""
    reset_scene()
    rows = [[f"{t}_lv{l}" for l in (1, 2, 3)] for t in
            ("icicle_tower", "snow_mortar", "frost_spire", "barracks", "sled_lodge", "golem_forge", "crystal_mine")]
    extra = ["snow_guard", "sled_scout", "ice_golem", "frost_wraith", "yeti", "prop_gate", "prop_core"]
    placements = []
    for r, row in enumerate(rows):
        for c, name in enumerate(row):
            placements.append((name, c * 1.3, -r * 1.7))
    for i, name in enumerate(extra):
        placements.append((name, 4.4 + (i % 2) * 1.7, -i * 1.6 - 0.4))
    for name, x, y in placements:
        before = set(bpy.data.objects)
        ASSETS[name]()
        for o in set(bpy.data.objects) - before:
            o.location.x += x
            o.location.y += y
    # 눈밭 바닥
    box("ground", 30, 30, 0.1, z=-0.1, x=3, y=-4, material=mat("snow_shadow"))
    scn = bpy.context.scene
    world = bpy.data.worlds.new("w")
    scn.world = world
    if hasattr(world, "use_nodes") and not world.use_nodes:
        world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.65, 0.8, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), math.radians(10), math.radians(-35)))
    bpy.context.active_object.data.energy = 3.5
    bpy.ops.object.camera_add(location=(2.9, -5.2 - 15.8, 12.3), rotation=(math.radians(52), 0, 0))
    cam = bpy.context.active_object
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 10.5
    scn.camera = cam
    scn.render.engine = "CYCLES"
    scn.cycles.device = "CPU"
    scn.cycles.samples = 24
    scn.cycles.use_denoising = False
    scn.render.resolution_x, scn.render.resolution_y = 1200, 1500
    scn.render.filepath = path
    scn.view_settings.view_transform = "Standard"
    bpy.ops.render.render(write_still=True)
    print("preview", path)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Assets/Art/Models")
    ap.add_argument("--preview", default="")
    ap.add_argument("--only", default="", help="쉼표로 구분한 에셋 이름만 생성")
    a = ap.parse_args(argv)
    if a.only:
        keep = set(a.only.split(","))
        for k in list(ASSETS):
            if k not in keep:
                del ASSETS[k]
    export_all(a.out)
    if a.preview:
        render_preview(a.preview)


if __name__ == "__main__":
    main()
