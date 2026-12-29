# -*- coding: utf-8 -*-
"""用 Blender 程序化生成客栈人物模型（客人 8 类 + 员工/工人 6 类，共 14 件），导出 FBX 给 Unity 用。

用法（项目根目录）：
    blender -b -P Tools/blender/build_character_models.py

坐标约定：单位米，原点 = 脚底中心（pivot 贴地居中），+Z 为正面（面朝 +Z），+Y 向上。
和家具模型同一套约定。材质名就是 Assets/Materials/Characters/<名称>.mat 的键，
Unity 侧由 CharacterModelPostprocessor 按名字映射回项目材质。

产物：
    Assets/Models/Characters/<id>.fbx        每件人物一个（单网格多材质，pivot 贴地居中）
    Tools/blender/CharacterModels.blend      源文件（按 7×2 排开展示，不进 Assets）
    doc/character-models-preview.png         总览渲染图（渲染失败不影响 FBX 导出）

清单：
    客人：char_guest_traveler / scholar / swordsman / merchant / official / escort / beggar / spy
    员工：char_staff_waiter / cook / steward / storyteller / guard
    工人：char_worker
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(ROOT, "Assets", "Models", "Characters")
PREVIEW_PATH = os.path.join(ROOT, "doc", "character-models-preview.png")
BLEND_PATH = os.path.join(ROOT, "Tools", "blender", "CharacterModels.blend")

# 与 Tools/gen_character_materials.py 的 PALETTE 一致（sRGB）
PALETTE = {
    "cloth_blue": (0.26, 0.32, 0.42),
    "cloth_red": (0.60, 0.24, 0.22),
    "paper_warm": (0.94, 0.86, 0.66),
    "metal": (0.42, 0.44, 0.47),
    "wood_dark": (0.32, 0.21, 0.13),
    "wood_light": (0.72, 0.54, 0.35),
    "wood_mid": (0.55, 0.37, 0.24),
    "lacquer_red": (0.55, 0.16, 0.14),
    "ceramic": (0.88, 0.85, 0.78),
    "skin": (0.87, 0.69, 0.53),
    "skin_tan": (0.72, 0.53, 0.38),
    "hair": (0.12, 0.10, 0.09),
    "cloth_white": (0.92, 0.89, 0.82),
    "cloth_green": (0.24, 0.42, 0.32),
    "cloth_purple": (0.42, 0.24, 0.46),
    "cloth_yellow": (0.80, 0.64, 0.28),
    "cloth_gray": (0.45, 0.44, 0.42),
    "cloth_dark": (0.18, 0.17, 0.20),
    "cloth_brown": (0.42, 0.28, 0.16),
    "leather": (0.30, 0.19, 0.12),
}
# (粗糙度, 金属度) —— 只影响 Blender 预览观感
SURFACE = {
    "cloth_blue": (0.9, 0.0), "cloth_red": (0.9, 0.0), "paper_warm": (0.85, 0.0),
    "metal": (0.4, 0.85), "wood_dark": (0.72, 0.0), "wood_light": (0.68, 0.0),
    "wood_mid": (0.7, 0.0), "lacquer_red": (0.35, 0.0), "ceramic": (0.25, 0.0),
    "skin": (0.65, 0.0), "skin_tan": (0.65, 0.0), "hair": (0.8, 0.0),
    "cloth_white": (0.9, 0.0), "cloth_green": (0.9, 0.0), "cloth_purple": (0.9, 0.0),
    "cloth_yellow": (0.9, 0.0), "cloth_gray": (0.9, 0.0), "cloth_dark": (0.88, 0.0),
    "cloth_brown": (0.9, 0.0), "leather": (0.55, 0.0),
}


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


bpy.ops.wm.read_factory_settings(use_empty=True)

MATS = {}
for key, rgb in PALETTE.items():
    mat = bpy.data.materials.new(key)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    lin = tuple(srgb_to_linear(v) for v in rgb) + (1.0,)
    bsdf.inputs["Base Color"].default_value = lin
    rough, metal = SURFACE[key]
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    MATS[key] = mat

OBJS = []
MODELS = []


def _track(o):
    OBJS.append(o)
    return o


def _apply_mod(o, mod):
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=mod.name)


def _bevel(o, width, segments=2):
    if width <= 0.0005:
        return
    m = o.modifiers.new("bev", "BEVEL")
    m.width = width
    m.segments = segments
    m.limit_method = "ANGLE"
    m.angle_limit = math.radians(35)
    _apply_mod(o, m)


def box(mat, center, size, bevel=0.012, yaw=0.0, pitch=0.0, roll=0.0):
    """轴对齐方块（Unity 坐标）。yaw 绕竖轴、roll 绕前后轴(Z)、pitch 绕左右轴(X)，单位度。"""
    cx, cy, cz = center
    sx, sy, sz = size
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(cx, -cz, cy))
    o = bpy.context.active_object
    if yaw or pitch or roll:
        o.rotation_euler = (math.radians(pitch), math.radians(roll), -math.radians(yaw))
    o.scale = (sx, sz, sy)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    o.data.materials.append(MATS[mat])
    _bevel(o, min(bevel, min(sx, sy, sz) * 0.3))
    return _track(o)


def cyl(mat, center, r, h, segs=16, r_top=None, bevel=0.0, yaw=0.0, roll=0.0, pitch=0.0):
    """竖直圆柱 / 圆台（center.y 是柱心高度）。"""
    cx, cy, cz = center
    bpy.ops.mesh.primitive_cone_add(
        vertices=segs, radius1=r, radius2=(r if r_top is None else r_top),
        depth=h, location=(cx, -cz, cy))
    o = bpy.context.active_object
    if yaw or roll or pitch:
        o.rotation_euler = (math.radians(pitch), math.radians(roll), -math.radians(yaw))
    o.data.materials.append(MATS[mat])
    _bevel(o, min(bevel, h * 0.3, r * 0.5))
    return _track(o)


def ball(mat, center, size, segs=16, rings=10, yaw=0.0):
    """椭球（size 为 Unity 全尺寸：宽、高、深）。"""
    cx, cy, cz = center
    sx, sy, sz = size
    bpy.ops.mesh.primitive_uv_sphere_add(
        segments=segs, ring_count=rings, radius=0.5, location=(cx, -cz, cy))
    o = bpy.context.active_object
    if yaw:
        o.rotation_euler = (0.0, 0.0, -math.radians(yaw))
    o.scale = (sx, sz, sy)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    o.data.materials.append(MATS[mat])
    return _track(o)


def lathe(mat, cx, cz, profile, segs=20, depth=1.0):
    """绕竖轴旋转：profile = [(半径, 高度)]，从下到上；depth<1 时前后压扁成椭圆袍身。"""
    verts, faces = [], []
    n = len(profile)
    for r, y in profile:
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            verts.append((cx + r * math.cos(a), -cz - r * math.sin(a), y))
    for k in range(n - 1):
        for i in range(segs):
            a = k * segs + i
            b = k * segs + (i + 1) % segs
            c = (k + 1) * segs + (i + 1) % segs
            d = (k + 1) * segs + i
            faces.append((a, b, c, d))
    if profile[0][0] > 1e-4:
        faces.append(tuple(reversed(range(segs))))
    if profile[-1][0] > 1e-4:
        faces.append(tuple(range((n - 1) * segs, n * segs)))
    me = bpy.data.meshes.new("tmp")
    me.from_pydata(verts, [], faces)
    me.validate()
    me.update()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("tmp", me)
    bpy.context.collection.objects.link(o)
    o.data.materials.append(MATS[mat])
    if abs(depth - 1.0) > 1e-4:
        o.scale = (1.0, depth, 1.0)
    return _track(o)


def finish(name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in OBJS:
        o.select_set(True)
    bpy.context.view_layer.objects.active = OBJS[0]
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.select_all(action="DESELECT")
    MODELS.append(o)
    del OBJS[:]
    return o


# ════════════════════════════════════════════════════════════════════
#  人体公共件（默认身高 ~1.70：脚 0、躯干 0.96–1.40、头心 1.55、顶 1.70）
# ════════════════════════════════════════════════════════════════════

def feet(shoe="cloth_dark", bare=False, skin="skin"):
    for s in (-1, 1):
        if bare:
            box("paper_warm", (s * 0.105, 0.018, 0.045), (0.13, 0.035, 0.25), bevel=0.015)   # 草鞋底
            box(skin, (s * 0.105, 0.07, 0.06), (0.105, 0.075, 0.21), bevel=0.03)            # 光脚
        else:
            box(shoe, (s * 0.105, 0.045, 0.045), (0.125, 0.09, 0.25), bevel=0.032)


def legs(pants="cloth_brown", r=0.068, x=0.10, top=0.86, wrap=None):
    bottom = 0.08
    for s in (-1, 1):
        cyl(pants, (s * x, (bottom + top) * 0.5, 0.0), r, top - bottom, segs=10, r_top=r * 1.08)
        if wrap:
            for k in range(4):
                cyl(wrap, (s * x, 0.14 + k * 0.085, 0.0), r + 0.012, 0.045, segs=10)


def skirt(color, y_top=1.02, y_bot=0.07, top_r=0.205, bot_r=0.265, depth=0.78, trim=None):
    """长袍 / 短摆（下摆外扩的旋转体，前后压扁）。"""
    lathe(color, 0, 0, [(bot_r * 0.97, y_bot), (bot_r, y_bot + 0.08), (top_r, y_top)],
          segs=22, depth=depth)
    if trim:
        lathe(trim, 0, 0, [(bot_r * 0.97 + 0.012, y_bot), (bot_r * 0.97 + 0.012, y_bot + 0.055)],
              segs=22, depth=depth)


def torso(color="cloth_blue", y0=0.96, y1=1.40, w=0.38, d=0.22, bevel=0.05):
    box(color, (0, (y0 + y1) * 0.5, 0.0), (w, y1 - y0, d), bevel=bevel)


def belt(color="leather", y=1.02, w=0.40, d=0.25, buckle=None):
    box(color, (0, y, 0.0), (w, 0.07, d), bevel=0.025)
    if buckle:
        box(buckle, (0, y, d * 0.5 + 0.004), (0.085, 0.085, 0.03), bevel=0.015)


def arms(sleeve="cloth_blue", skin="skin", shoulder=1.34, length=0.44, x=0.215, out=0.02,
         thick=0.105, cuff=None, hand=True, hand_z=0.03):
    for s in (-1, 1):
        px = s * (x + out)
        box(sleeve, (px, shoulder - length * 0.5, 0.0), (thick, length, thick + 0.02),
            bevel=0.04, roll=s * 5)
        if cuff:
            box(cuff, (s * (x + out + 0.012), shoulder - length + 0.045, 0.0),
                (thick + 0.03, 0.075, thick + 0.05), bevel=0.02, roll=s * 5)
        if hand:
            ball(skin, (s * (x + out + 0.018), shoulder - length - 0.025, hand_z),
                 (0.085, 0.095, 0.085))


def head(y=1.55, skin="skin", eyes=True):
    cyl(skin, (0, y - 0.115, 0.0), 0.055, 0.13, segs=12)                   # 颈
    ball(skin, (0, y, 0.01), (0.215, 0.245, 0.225), segs=18, rings=12)     # 头
    for s in (-1, 1):
        ball(skin, (s * 0.108, y + 0.01, 0.0), (0.035, 0.07, 0.05), segs=10, rings=8)
        if eyes:
            ball("hair", (s * 0.048, y + 0.022, 0.123), (0.028, 0.032, 0.03), segs=10, rings=8)
    box(skin, (0, y - 0.012, 0.135), (0.03, 0.055, 0.04), bevel=0.012)     # 鼻


def hair_cap(y=1.55, color="hair", bun=True):
    ball(color, (0, y + 0.06, -0.02), (0.228, 0.19, 0.235), segs=18, rings=10)
    if bun:
        ball(color, (0, y + 0.19, -0.045), (0.095, 0.085, 0.095), segs=14, rings=8)
        cyl("wood_light", (0, y + 0.19, -0.045), 0.012, 0.14, segs=8, roll=90)   # 发簪


def cloth_turban(color="paper_warm", y=1.55, knot=True, tail=True):
    """布头巾：一圈头带 + 后结 + 垂带。"""
    cyl(color, (0, y + 0.095, -0.005), 0.122, 0.10, segs=18, r_top=0.104)
    if knot:
        ball(color, (0, y + 0.085, -0.125), (0.085, 0.08, 0.065), segs=12, rings=8)
    if tail:
        box(color, (0.03, y - 0.03, -0.125), (0.06, 0.22, 0.022), bevel=0.01, roll=10)


def gua_pi_cap(y=1.55, color="cloth_dark", bead="cloth_red"):
    """瓜皮帽：半球 + 帽檐 + 顶珠。"""
    ball(color, (0, y + 0.105, -0.005), (0.228, 0.15, 0.24), segs=18, rings=10)
    cyl(color, (0, y + 0.068, -0.005), 0.12, 0.05, segs=18)
    ball(bead, (0, y + 0.185, -0.005), (0.055, 0.055, 0.055), segs=12, rings=8)


def square_scarf_cap(y=1.55, color="cloth_dark"):
    """方巾帽（文人 / 说书人）：方块帽 + 后垂带。"""
    box(color, (0, y + 0.145, -0.012), (0.235, 0.13, 0.25), bevel=0.04)
    box(color, (0, y + 0.02, -0.135), (0.055, 0.26, 0.022), bevel=0.01)


def shoulder_pads(color="leather", y=1.36, w=0.16, d=0.27, x=0.235):
    for s in (-1, 1):
        box(color, (s * x, y, 0.0), (w, 0.08, d), bevel=0.03, roll=s * 8)


def back_sword(center, length, width, roll, blade="metal", sheath="wood_dark",
               hilt_len=0.16):
    """背后斜背的剑 / 刀：鞘在外、刃或柄在上，roll 控制倾斜方向。"""
    cx, cy, cz = center
    rad = math.radians(roll)
    dx, dy = math.sin(rad), math.cos(rad)
    box(sheath, (cx, cy, cz), (width, length, 0.034), bevel=0.012, roll=roll)
    # 上端：护手 + 柄 + 柄首
    ux, uy = cx + dx * (length * 0.5 + 0.03), cy + dy * (length * 0.5 + 0.03)
    box("metal", (ux, uy, cz), (width + 0.12, 0.045, 0.05), bevel=0.012, roll=roll)
    hx, hy = ux + dx * (hilt_len * 0.5 + 0.03), uy + dy * (hilt_len * 0.5 + 0.03)
    box("wood_dark", (hx, hy, cz), (0.05, hilt_len, 0.045), bevel=0.012, roll=roll)
    bx, by = ux + dx * (hilt_len + 0.04), uy + dy * (hilt_len + 0.04)
    ball("metal", (bx, by, cz), (0.06, 0.06, 0.06), segs=12, rings=8)


# ════════════════════════════════════════════════════════════════════
#  客人 8 类
# ════════════════════════════════════════════════════════════════════

def build_guest_traveler():
    """普通旅人：蓝布长衫、米色头巾、背后小包袱。"""
    feet()
    legs("cloth_gray")
    skirt("cloth_blue", trim="paper_warm")
    torso("cloth_blue")
    box("paper_warm", (0, 1.355, 0.108), (0.17, 0.06, 0.045), bevel=0.018)   # 交领
    belt("leather", buckle="metal")
    arms("cloth_blue", cuff="paper_warm")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("paper_warm")
    # 包袱卷背在背上
    box("paper_warm", (0, 1.26, -0.175), (0.36, 0.17, 0.14), bevel=0.06)
    ball("cloth_blue", (0, 1.365, -0.175), (0.10, 0.09, 0.09), segs=12, rings=8)
    for s in (-1, 1):
        box("cloth_blue", (s * 0.11, 1.32, -0.112), (0.045, 0.34, 0.035), bevel=0.01, roll=s * 12)
    finish("char_guest_traveler")


def build_guest_scholar():
    """文人：青绿长衫、方巾帽、右手书卷。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_green", trim="paper_warm")
    torso("cloth_green")
    box("paper_warm", (0, 1.355, 0.108), (0.18, 0.06, 0.045), bevel=0.018)
    belt("cloth_dark", buckle="paper_warm")
    arms("cloth_green", thick=0.125, cuff="paper_warm")
    head(1.55)
    hair_cap(1.55, bun=False)
    square_scarf_cap(1.55)
    # 书卷（右手前伸）
    box("paper_warm", (0.295, 0.97, 0.125), (0.045, 0.22, 0.16), bevel=0.01, roll=-8)
    box("wood_dark", (0.293, 0.97, 0.108), (0.052, 0.225, 0.02), bevel=0.006, roll=-8)
    box("paper_warm", (0.297, 0.97, 0.142), (0.038, 0.225, 0.02), bevel=0.006, roll=-8)
    finish("char_guest_scholar")


def build_guest_swordsman():
    """侠客：蓝劲装短摆、红腰带/发带、背后长剑。"""
    feet()
    legs("cloth_dark", wrap="cloth_white")
    skirt("cloth_blue", y_top=1.00, y_bot=0.42, top_r=0.20, bot_r=0.25)
    torso("cloth_blue")
    belt("cloth_red", buckle="metal")
    arms("cloth_blue", cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=True)
    box("cloth_red", (0, 1.648, -0.005), (0.225, 0.042, 0.232), bevel=0.015)   # 额带
    box("cloth_red", (0.05, 1.555, -0.13), (0.05, 0.20, 0.02), bevel=0.008, roll=14)  # 飘带
    back_sword((0.06, 1.32, -0.165), 0.64, 0.07, 24)
    finish("char_guest_swordsman")


def build_guest_merchant():
    """商贾：紫袍金带、圆肚、瓜皮帽、腰挂算盘 + 钱袋。"""
    feet()
    legs("cloth_gray", r=0.08, x=0.11)
    skirt("cloth_purple", y_bot=0.06, y_top=1.02, top_r=0.235, bot_r=0.315, depth=0.85,
          trim="cloth_yellow")
    torso("cloth_purple", w=0.45, d=0.29)
    box("cloth_yellow", (0, 1.372, 0.132), (0.19, 0.06, 0.045), bevel=0.018)
    belt("cloth_yellow", y=1.02, w=0.50, d=0.36, buckle="cloth_red")
    arms("cloth_purple", thick=0.125, x=0.25, out=0.025, cuff="cloth_yellow")
    head(1.55)
    hair_cap(1.55, bun=False)
    gua_pi_cap(1.55, bead="cloth_yellow")
    # 算盘挂腰前
    box("wood_dark", (0, 0.92, 0.195), (0.27, 0.145, 0.035), bevel=0.012)
    box("paper_warm", (0, 0.92, 0.21), (0.23, 0.105, 0.012), bevel=0.004)
    box("wood_dark", (0, 0.955, 0.218), (0.24, 0.014, 0.012))
    for i in range(5):
        for row in (0.905, 0.935):
            ball("wood_light", (-0.08 + i * 0.04, row, 0.222), (0.022, 0.028, 0.022), segs=8, rings=6)
    # 钱袋（左手）
    ball("cloth_yellow", (-0.30, 0.88, 0.10), (0.13, 0.16, 0.12), segs=12, rings=8)
    cyl("cloth_red", (-0.30, 0.965, 0.10), 0.035, 0.045, segs=10)
    finish("char_guest_merchant")


def build_guest_official():
    """官差：深色官服 + 胸前补子、乌纱帽、腰挎短刀。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_dark", trim="cloth_blue")
    torso("cloth_dark")
    box("cloth_yellow", (0, 1.23, 0.122), (0.175, 0.175, 0.025), bevel=0.006)   # 补子
    box("cloth_red", (0, 1.23, 0.138), (0.09, 0.09, 0.02), bevel=0.004)
    belt("cloth_red", y=1.02, buckle="cloth_yellow")
    arms("cloth_dark", cuff="cloth_blue")
    head(1.55)
    hair_cap(1.55, bun=False)
    # 乌纱帽：帽身 + 帽檐 + 左右帽翅
    cyl("cloth_dark", (0, 1.705, -0.01), 0.122, 0.18, segs=18, r_top=0.112)
    cyl("cloth_dark", (0, 1.635, -0.005), 0.15, 0.045, segs=18)
    ball("cloth_dark", (0, 1.795, -0.01), (0.055, 0.045, 0.055), segs=12, rings=8)
    for s in (-1, 1):
        box("cloth_dark", (s * 0.24, 1.725, 0.0), (0.21, 0.045, 0.03), bevel=0.012, roll=s * 6)
    # 腰刀（左侧挎）
    rad = math.radians(-16)
    dx, dy = math.sin(rad), math.cos(rad)
    box("wood_dark", (-0.245, 0.74, 0.03), (0.055, 0.60, 0.085), bevel=0.015, roll=-16)
    box("metal", (-0.245 + dx * 0.32, 0.74 + dy * 0.32, 0.03), (0.13, 0.04, 0.10), bevel=0.012, roll=-16)
    box("wood_dark", (-0.245 + dx * 0.40, 0.74 + dy * 0.40, 0.03), (0.045, 0.15, 0.055), bevel=0.012, roll=-16)
    finish("char_guest_official")


def build_guest_escort():
    """镖师：褐短打 + 皮甲肩甲、红头巾、背后大刀。"""
    feet()
    legs("cloth_brown", r=0.08, x=0.115, wrap="cloth_white")
    skirt("cloth_brown", y_top=1.00, y_bot=0.50, top_r=0.215, bot_r=0.26)
    torso("cloth_brown", w=0.46, d=0.26)
    box("leather", (0, 1.17, 0.0), (0.44, 0.36, 0.275), bevel=0.06)   # 皮甲
    shoulder_pads("leather", y=1.36, w=0.17, d=0.285, x=0.245)
    belt("leather", y=1.02, w=0.48, d=0.30, buckle="metal")
    arms("cloth_brown", thick=0.12, x=0.25, cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_red")
    box("hair", (0, 1.452, 0.118), (0.10, 0.055, 0.04), bevel=0.02)   # 短须
    back_sword((-0.02, 1.30, -0.17), 0.72, 0.13, -20)
    finish("char_guest_escort")


def build_guest_beggar():
    """乞丐：灰褐破衣打补丁、乱发、赤脚草鞋、竹杖 + 破碗。"""
    feet(bare=True, skin="skin_tan")
    legs("cloth_gray", r=0.055, x=0.09, top=0.90)
    skirt("cloth_gray", y_top=0.98, y_bot=0.30, top_r=0.18, bot_r=0.245, depth=0.76)
    torso("cloth_gray", y0=0.90, y1=1.33, w=0.33, d=0.20)
    belt("cloth_brown", y=0.99, w=0.36, d=0.235)
    arms("cloth_gray", shoulder=1.28, length=0.40, x=0.185, thick=0.09, cuff="cloth_brown",
         skin="skin_tan")
    # 补丁 + 破布条
    box("cloth_brown", (-0.09, 0.70, 0.158), (0.11, 0.10, 0.02), bevel=0.008, roll=12)
    box("paper_warm", (0.07, 0.50, 0.168), (0.09, 0.09, 0.02), bevel=0.008, roll=-10)
    box("cloth_brown", (0.07, 1.14, 0.108), (0.09, 0.09, 0.02), bevel=0.008, roll=15)
    box("cloth_gray", (-0.10, 0.24, 0.14), (0.09, 0.18, 0.025), bevel=0.01, roll=8)
    box("cloth_gray", (0.12, 0.26, 0.12), (0.08, 0.15, 0.025), bevel=0.01, roll=-10)
    head(1.48, skin="skin_tan")
    # 乱发
    ball("hair", (0, 1.535, -0.02), (0.238, 0.185, 0.24), segs=16, rings=10)
    ball("hair", (-0.075, 1.645, -0.045), (0.10, 0.085, 0.10), segs=10, rings=8)
    ball("hair", (0.085, 1.63, -0.03), (0.09, 0.08, 0.09), segs=10, rings=8)
    ball("hair", (0.02, 1.675, -0.06), (0.08, 0.075, 0.08), segs=10, rings=8)
    box("hair", (0, 1.425, 0.108), (0.10, 0.06, 0.04), bevel=0.02)   # 胡子
    # 竹杖（右手）
    cyl("wood_light", (0.30, 0.67, 0.06), 0.022, 1.32, segs=8)
    for k in range(3):
        cyl("wood_mid", (0.30, 0.28 + k * 0.40, 0.06), 0.026, 0.025, segs=8)
    # 破碗（左手）
    cyl("ceramic", (-0.255, 0.925, 0.11), 0.055, 0.075, segs=14, r_top=0.085)
    cyl("wood_dark", (-0.255, 0.966, 0.11), 0.075, 0.012, segs=14)
    finish("char_guest_beggar")


def build_guest_spy():
    """密探：深色夜行衣、蒙面、斗笠、腰间飞镖袋。"""
    feet()
    legs("cloth_dark", r=0.065, wrap="leather")
    skirt("cloth_dark", y_top=1.00, y_bot=0.48, top_r=0.20, bot_r=0.245)
    torso("cloth_dark")
    belt("cloth_red", y=1.02, w=0.41, d=0.26)
    box("leather", (0.215, 0.91, 0.07), (0.09, 0.13, 0.07), bevel=0.02)   # 飞镖袋
    arms("cloth_dark", cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    # 蒙面（包住下半脸）
    box("cloth_dark", (0, 1.50, 0.092), (0.208, 0.115, 0.10), bevel=0.035)
    # 头巾 + 斗笠
    cyl("cloth_dark", (0, 1.66, -0.005), 0.124, 0.13, segs=18, r_top=0.102)
    cyl("wood_light", (0, 1.785, 0.0), 0.33, 0.18, segs=24, r_top=0.022)
    cyl("wood_dark", (0, 1.885, 0.0), 0.035, 0.035, segs=10)
    for s in (-1, 1):
        box("cloth_dark", (s * 0.105, 1.56, 0.028), (0.012, 0.28, 0.012), bevel=0.003, roll=s * 6)  # 系带
    finish("char_guest_spy")


# ════════════════════════════════════════════════════════════════════
#  员工 5 岗 + 工人 1 类
# ════════════════════════════════════════════════════════════════════

def build_staff_waiter():
    """店小二（跑堂）：白衣蓝围腰、肩上白毛巾、小帽、右手托盘。"""
    feet()
    legs("cloth_brown", wrap="cloth_white")
    skirt("cloth_blue", y_top=0.99, y_bot=0.56, top_r=0.20, bot_r=0.245)
    torso("cloth_white", d=0.215)
    belt("cloth_blue", y=1.00, w=0.41, d=0.255)
    arms("cloth_white", cuff="cloth_blue")
    head(1.55)
    hair_cap(1.55, bun=False)
    ball("cloth_dark", (0, 1.675, -0.01), (0.222, 0.125, 0.232), segs=16, rings=8)
    cyl("cloth_dark", (0, 1.635, -0.005), 0.12, 0.045, segs=18)
    ball("cloth_red", (0, 1.74, -0.01), (0.05, 0.05, 0.05), segs=10, rings=8)
    # 白毛巾搭左肩
    box("cloth_white", (-0.17, 1.388, 0.02), (0.075, 0.05, 0.24), bevel=0.015)
    box("cloth_white", (-0.17, 1.275, 0.115), (0.075, 0.22, 0.035), bevel=0.012)
    box("cloth_white", (-0.17, 1.275, -0.11), (0.075, 0.22, 0.035), bevel=0.012)
    # 托盘 + 碗 + 茶壶
    cyl("wood_light", (0.285, 1.005, 0.10), 0.15, 0.028, segs=22)
    cyl("wood_dark", (0.285, 1.02, 0.10), 0.152, 0.014, segs=22)
    cyl("ceramic", (0.245, 1.052, 0.09), 0.05, 0.048, segs=12, r_top=0.07)
    ball("ceramic", (0.33, 1.075, 0.12), (0.08, 0.08, 0.08), segs=12, rings=8)
    cyl("ceramic", (0.33, 1.125, 0.12), 0.018, 0.035, segs=10)
    finish("char_staff_waiter")


def build_staff_cook():
    """厨子：蓝布衣、白围裙、白厨帽、胖、右手大勺。"""
    feet()
    legs("cloth_dark", r=0.085, x=0.12)
    skirt("cloth_blue", y_bot=0.07, y_top=1.02, top_r=0.24, bot_r=0.32, depth=0.85)
    torso("cloth_blue", w=0.46, d=0.30)
    belt("cloth_white", y=1.03, w=0.50, d=0.37)
    arms("cloth_blue", thick=0.125, x=0.255, out=0.025, cuff="paper_warm")
    # 围裙 + 肩带
    box("paper_warm", (0, 0.96, 0.178), (0.42, 0.64, 0.035), bevel=0.02)
    for s in (-1, 1):
        box("paper_warm", (s * 0.135, 1.36, 0.155), (0.05, 0.19, 0.03), bevel=0.012, roll=s * 8)
    head(1.55)
    hair_cap(1.55, bun=False)
    cyl("cloth_white", (0, 1.705, -0.005), 0.118, 0.17, segs=18, r_top=0.142)
    cyl("cloth_white", (0, 1.632, -0.005), 0.124, 0.05, segs=18)
    # 大勺（右手）
    cyl("wood_dark", (0.31, 0.98, 0.13), 0.02, 0.35, segs=10, roll=5)
    ball("metal", (0.325, 1.175, 0.13), (0.11, 0.07, 0.10), segs=14, rings=8)
    finish("char_staff_cook")


def build_staff_steward():
    """掌柜：暗色长衫 + 蓝马甲、瓜皮帽、右手账本、腰间钥匙。"""
    feet()
    legs("cloth_dark")
    skirt("wood_dark", trim="cloth_blue")
    torso("wood_dark", w=0.40, d=0.23)
    box("cloth_blue", (0, 1.135, 0.0), (0.42, 0.37, 0.255), bevel=0.05)   # 马甲
    box("paper_warm", (0, 1.345, 0.108), (0.15, 0.05, 0.04), bevel=0.016)
    belt("leather", y=1.02, w=0.42, d=0.26, buckle="metal")
    arms("wood_dark", thick=0.11, cuff="cloth_blue")
    head(1.55)
    hair_cap(1.55, bun=False)
    gua_pi_cap(1.55, bead="cloth_red")
    box("hair", (0, 1.468, 0.118), (0.105, 0.028, 0.03), bevel=0.012)   # 八字胡
    # 账本（右手）
    box("paper_warm", (0.29, 0.965, 0.12), (0.045, 0.21, 0.16), bevel=0.01, roll=-8)
    box("wood_dark", (0.285, 0.965, 0.104), (0.052, 0.215, 0.02), bevel=0.006, roll=-8)
    # 钥匙串
    ball("metal", (0.165, 0.955, 0.152), (0.04, 0.085, 0.032), segs=10, rings=6)
    finish("char_staff_steward")


def build_staff_storyteller():
    """说书人：蓝布长衫、方巾帽、右手展开折扇。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_blue", trim="cloth_white")
    torso("cloth_blue")
    box("cloth_white", (0, 1.355, 0.108), (0.17, 0.06, 0.045), bevel=0.018)
    belt("leather", buckle="metal")
    arms("cloth_blue", thick=0.12, cuff="cloth_white")
    head(1.55)
    hair_cap(1.55, bun=False)
    square_scarf_cap(1.55)
    # 折扇（展开，右手）
    box("paper_warm", (0.29, 1.05, 0.10), (0.30, 0.17, 0.016), bevel=0.004, roll=-38)
    box("wood_dark", (0.29, 0.985, 0.09), (0.022, 0.22, 0.02), bevel=0.006, roll=-38)
    for s in (-1, 1):
        box("wood_dark", (0.29 + s * 0.09, 1.09, 0.095), (0.015, 0.15, 0.018), bevel=0.004, roll=-38)
    finish("char_staff_storyteller")


def build_staff_guard():
    """护院：褐短打 + 皮甲、深色头巾、络腮胡、右手长棍。"""
    feet()
    legs("cloth_dark", r=0.082, x=0.115, wrap="cloth_white")
    skirt("cloth_brown", y_top=1.00, y_bot=0.50, top_r=0.215, bot_r=0.26)
    torso("cloth_brown", w=0.46, d=0.27)
    box("leather", (0, 1.16, 0.0), (0.44, 0.38, 0.285), bevel=0.06)
    shoulder_pads("leather", y=1.36, w=0.17, d=0.29, x=0.245)
    belt("leather", y=1.02, w=0.48, d=0.31, buckle="metal")
    arms("cloth_brown", thick=0.125, x=0.25, cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_dark", tail=True)
    box("cloth_red", (0, 1.63, -0.012), (0.235, 0.035, 0.245), bevel=0.012)   # 红抹额
    box("hair", (0, 1.448, 0.112), (0.14, 0.085, 0.05), bevel=0.025)         # 络腮胡
    # 长棍（右手竖立）
    cyl("wood_dark", (0.31, 0.87, 0.03), 0.028, 1.74, segs=10)
    cyl("metal", (0.31, 1.715, 0.03), 0.033, 0.055, segs=10)
    cyl("metal", (0.31, 0.035, 0.03), 0.033, 0.06, segs=10)
    finish("char_staff_guard")


def build_worker():
    """工人（杂役/工匠）：土黄短打、灰裤绑腿、肩搭汗巾、右手锤子。"""
    feet()
    legs("cloth_gray", r=0.07, x=0.105, wrap="cloth_brown")
    skirt("cloth_yellow", y_top=0.99, y_bot=0.50, top_r=0.20, bot_r=0.25)
    torso("cloth_yellow", w=0.40, d=0.225)
    box("cloth_brown", (0, 1.35, 0.0), (0.30, 0.075, 0.245), bevel=0.025)   # 汗巾围肩
    box("cloth_brown", (0.125, 1.255, 0.118), (0.07, 0.17, 0.035), bevel=0.015)
    belt("leather", y=1.00, w=0.42, d=0.26, buckle="metal")
    arms("cloth_yellow", thick=0.105, cuff="cloth_brown")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_brown", y=1.545)
    # 锤子（右手）
    cyl("wood_dark", (0.30, 0.99, 0.09), 0.022, 0.40, segs=10)
    box("metal", (0.30, 1.17, 0.09), (0.19, 0.085, 0.085), bevel=0.018)
    finish("char_worker")


BUILDERS = [
    build_guest_traveler, build_guest_scholar, build_guest_swordsman, build_guest_merchant,
    build_guest_official, build_guest_escort, build_guest_beggar, build_guest_spy,
    build_staff_waiter, build_staff_cook, build_staff_steward, build_staff_storyteller,
    build_staff_guard, build_worker,
]


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    for builder in BUILDERS:
        builder()
    print("模型数:", len(MODELS))

    # 1) 导出 FBX
    for o in MODELS:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        path = os.path.join(OUT_DIR, o.name + ".fbx")
        bpy.ops.export_scene.fbx(
            filepath=path,
            use_selection=True,
            axis_forward="-Z",
            axis_up="Y",
            global_scale=1.0,
            apply_scale_options="FBX_SCALE_UNITS",
            bake_space_transform=True,
            object_types={"MESH"},
            mesh_smooth_type="FACE",
            use_mesh_modifiers=True,
            path_mode="AUTO",
            embed_textures=False,
        )
        dims = o.dimensions
        print(f"[fbx] {o.name}: {len(o.data.vertices)}v {len(o.data.polygons)}f dims={dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f}")

    # 2) 摆成 7×2 展示阵列
    cols = 7
    spacing_x, spacing_y = 1.15, 2.30
    for i, o in enumerate(MODELS):
        col, row = i % cols, i // cols
        o.location = ((col - (cols - 1) * 0.5) * spacing_x, (row - 0.5) * spacing_y, 0.0)
    bpy.context.scene.cursor.location = (0, 0, 0)

    # 地面
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0.0, -0.002))
    ground = bpy.context.active_object
    ground.name = "PreviewGround"
    gmat = bpy.data.materials.new("preview_ground")
    gmat.use_nodes = True
    gb = gmat.node_tree.nodes.get("Principled BSDF")
    gb.inputs["Base Color"].default_value = (0.18, 0.16, 0.14, 1)
    gb.inputs["Roughness"].default_value = 0.95
    ground.data.materials.append(gmat)

    world = bpy.data.worlds.new("World")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.52, 0.50, 0.47, 1)
    bg.inputs["Strength"].default_value = 0.65

    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 3.2
    sun_data.angle = math.radians(8)
    sun = bpy.data.objects.new("Sun", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(52), math.radians(12), math.radians(-38))

    fill_data = bpy.data.lights.new("Fill", "AREA")
    fill_data.energy = 900
    fill_data.size = 16
    fill = bpy.data.objects.new("Fill", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.location = (-8, -14, 9)
    fill.rotation_euler = (math.radians(58), 0, math.radians(-42))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 9.4
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (-1.2, -13.5, 9.5)
    target = Vector((0.0, 0.0, 0.85))
    direction = target - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 880
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = PREVIEW_PATH
    scene.view_settings.view_transform = "Standard"

    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    print("[blend]", BLEND_PATH)

    try:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = 24
        scene.cycles.use_denoising = True
        bpy.ops.render.render(write_still=True)
        print("[render]", PREVIEW_PATH)
    except Exception as exc:  # noqa: BLE001
        print("[render] 跳过：", exc)

    # 3) 导完让 Unity 刷新导入新 FBX（材质映射由 CharacterModelPostprocessor 处理）
    try:
        sys.path.insert(0, os.path.join(ROOT, "Tools"))
        import unity_refresh
        unity_refresh.run_unity_method(
            "AssetRefreshRunner.Refresh", "batch_refresh_characters.log",
            title="导入人物模型")
    except Exception as exc:  # noqa: BLE001
        print("[刷新] 跳过：", exc)


if __name__ == "__main__":
    main()
