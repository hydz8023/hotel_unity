# -*- coding: utf-8 -*-
"""用 Blender 程序化生成客栈家具模型（21 件），导出 FBX 给 Unity 用。

用法（项目根目录）：
    blender -b -P Tools/blender/build_furniture_models.py

坐标约定与 Assets/Data/FurnitureShapes.json 一致：单位米，原点 = 占地格中心、地面 y=0，
+Z 为家具正面（椅背/床头在 -Z）。这里所有坐标都按 Unity 坐标系写，落 Blender 时换成
(x, y_up, z) -> Blender (x, -z, y)，FBX 导出用 -Z forward / Y up，进 Unity 后不需要转。
材质名就是 Assets/Materials/Furniture/<名称>.mat 的键，Unity 侧由
FurnitureModelPostprocessor 按名字映射回项目里的材质。

产物：
    Assets/Models/Furniture/<id>.fbx      每件家具一个（单网格多材质，pivot 贴地居中）
        Tools/blender/FurnitureModels.blend     源文件（模型按 7×3 排开展示，不进 Assets 免得被 Unity 当模型导入）
    doc/furniture-models-preview.png      总览渲染图（若渲染失败不影响 FBX 导出）
"""
import json
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(ROOT, "Assets", "Models", "Furniture")
PREVIEW_PATH = os.path.join(ROOT, "doc", "furniture-models-preview.png")
BLEND_PATH = os.path.join(ROOT, "Tools", "blender", "FurnitureModels.blend")
SHAPES_JSON = os.path.join(ROOT, "Assets", "Data", "FurnitureShapes.json")

# 项目调色板（与 Assets/Materials/Furniture/<key>.mat 的 _Color 一致，sRGB）
PALETTE = {
    "ceramic": (0.88, 0.85, 0.78),
    "cloth_blue": (0.26, 0.32, 0.42),
    "cloth_red": (0.60, 0.24, 0.22),
    "ember": (0.95, 0.45, 0.12),
    "lacquer_red": (0.55, 0.16, 0.14),
    "lantern_glow": (0.98, 0.80, 0.45),
    "metal": (0.42, 0.44, 0.47),
    "paper_warm": (0.94, 0.86, 0.66),
    "stone": (0.40, 0.38, 0.35),
    "tile": (0.335, 0.352, 0.375),
    "wood_dark": (0.32, 0.21, 0.13),
    "wood_light": (0.72, 0.54, 0.35),
    "wood_mid": (0.55, 0.37, 0.24),
}
# 每类的粗糙度 / 金属度 / 自发光强度（只影响 Blender 预览观感，Unity 仍用原材质）
SURFACE = {
    "ceramic": (0.25, 0.0, 0.0),
    "cloth_blue": (0.9, 0.0, 0.0),
    "cloth_red": (0.9, 0.0, 0.0),
    "ember": (0.8, 0.0, 4.0),
    "lacquer_red": (0.35, 0.0, 0.0),
    "lantern_glow": (0.5, 0.0, 3.0),
    "metal": (0.4, 0.85, 0.0),
    "paper_warm": (0.85, 0.0, 0.0),
    "stone": (0.88, 0.0, 0.0),
    "tile": (0.8, 0.0, 0.0),
    "wood_dark": (0.72, 0.0, 0.0),
    "wood_light": (0.68, 0.0, 0.0),
    "wood_mid": (0.7, 0.0, 0.0),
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
    rough, metal, emit = SURFACE[key]
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if emit > 0:
        bsdf.inputs["Emission Color"].default_value = lin
        bsdf.inputs["Emission Strength"].default_value = emit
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
    """轴对齐方块（绕竖轴 yaw / 绕 X、Z 轴 pitch、roll，单位度）。center/size 为 Unity 坐标。"""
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


def cyl(mat, center, r, h, segs=16, r_top=None, bevel=0.0, yaw=0.0):
    """竖直圆柱 / 圆台（center.y 是柱心高度）。"""
    cx, cy, cz = center
    bpy.ops.mesh.primitive_cone_add(
        vertices=segs, radius1=r, radius2=(r if r_top is None else r_top),
        depth=h, location=(cx, -cz, cy))
    o = bpy.context.active_object
    if yaw:
        o.rotation_euler = (0.0, 0.0, -math.radians(yaw))
    o.data.materials.append(MATS[mat])
    _bevel(o, min(bevel, h * 0.3, r * 0.5))
    return _track(o)


def lathe(mat, cx, cz, profile, segs=20):
    """绕竖轴旋转：profile = [(半径, 高度)]，从下到上。"""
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
    return _track(o)


def custom(mat, verts_unity, faces):
    verts = [(x, -z, y) for (x, y, z) in verts_unity]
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
    return _track(o)


def gable_roof(mat, cx, cz, y_eave, y_ridge, width, depth):
    """人字屋顶（屋脊沿 Z）：两坡 + 两端山墙。"""
    hw = width * 0.5
    hd = depth * 0.5
    v = [
        (cx - hw, y_eave, cz - hd), (cx + hw, y_eave, cz - hd),
        (cx - hw, y_eave, cz + hd), (cx + hw, y_eave, cz + hd),
        (cx, y_ridge, cz - hd), (cx, y_ridge, cz + hd),
    ]
    f = [
        (0, 1, 4), (2, 5, 3),
        (0, 4, 5, 2), (1, 3, 5, 4),
        (0, 2, 3, 1),
    ]
    return custom(mat, v, f)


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
#  21 件家具（尺寸按 FurnitureShapes.json 的包围盒与顶高，不越界）
# ════════════════════════════════════════════════════════════════════

def build_table_01():
    lathe("wood_light", 0, 0, [(0.49, 0.462), (0.49, 0.50), (0.45, 0.52), (0.0, 0.52)], segs=28)
    cyl("wood_mid", (0, 0.425, 0), 0.40, 0.075, segs=24)
    for sx in (-1, 1):
        for sz in (-1, 1):
            cyl("wood_dark", (sx * 0.36, 0.22, sz * 0.36), 0.048, 0.44, segs=10, r_top=0.038)
    box("wood_dark", (0, 0.16, 0.36), (0.62, 0.035, 0.045))
    box("wood_dark", (0, 0.16, -0.36), (0.62, 0.035, 0.045))
    box("wood_dark", (0.36, 0.16, 0), (0.045, 0.035, 0.62))
    box("wood_dark", (-0.36, 0.16, 0), (0.045, 0.035, 0.62))
    finish("table_01")


def build_table_02():
    box("wood_light", (0, 0.49, 0), (1.96, 0.06, 0.94), bevel=0.025)
    box("wood_mid", (0, 0.425, 0.40), (1.78, 0.08, 0.05))
    box("wood_mid", (0, 0.425, -0.40), (1.78, 0.08, 0.05))
    box("wood_mid", (-0.90, 0.425, 0), (0.05, 0.08, 0.78))
    box("wood_mid", (0.90, 0.425, 0), (0.05, 0.08, 0.78))
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.86, 0.23, sz * 0.37), (0.09, 0.46, 0.09), bevel=0.02)
    box("wood_dark", (0, 0.14, 0.37), (1.6, 0.04, 0.05))
    box("wood_dark", (0, 0.14, -0.37), (1.6, 0.04, 0.05))
    finish("table_02")


def build_chair_01():
    box("wood_light", (0, 0.43, 0), (0.50, 0.07, 0.48), bevel=0.03)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.21, 0.20, sz * 0.20), (0.05, 0.40, 0.05), bevel=0.015)
    box("wood_dark", (0, 0.14, 0.20), (0.44, 0.035, 0.04))
    box("wood_dark", (0, 0.14, -0.20), (0.44, 0.035, 0.04))
    box("wood_dark", (-0.21, 0.14, 0), (0.04, 0.035, 0.42))
    box("wood_dark", (0.21, 0.14, 0), (0.04, 0.035, 0.42))
    # 靠背在 -Z：两根立柱 + 弧形顶搭脑 + 靠背板
    box("wood_dark", (-0.20, 0.64, -0.22), (0.05, 0.44, 0.05), bevel=0.015)
    box("wood_dark", (0.20, 0.64, -0.22), (0.05, 0.44, 0.05), bevel=0.015)
    box("wood_mid", (0, 0.80, -0.22), (0.50, 0.10, 0.055), bevel=0.035)
    box("wood_mid", (0, 0.67, -0.22), (0.34, 0.14, 0.03), bevel=0.01)
    box("wood_mid", (0, 0.51, -0.22), (0.40, 0.035, 0.035))
    finish("chair_01")


def build_stool_01():
    lathe("wood_mid", 0, 0, [(0.23, 0.40), (0.23, 0.44), (0.20, 0.45), (0.0, 0.45)], segs=22)
    for sx in (-1, 1):
        for sz in (-1, 1):
            cyl("wood_dark", (sx * 0.155, 0.20, sz * 0.155), 0.028, 0.40, segs=10, r_top=0.034)
    box("wood_dark", (0, 0.15, 0.155), (0.28, 0.03, 0.03))
    box("wood_dark", (0, 0.15, -0.155), (0.28, 0.03, 0.03))
    box("wood_dark", (0.155, 0.15, 0), (0.03, 0.03, 0.28))
    box("wood_dark", (-0.155, 0.15, 0), (0.03, 0.03, 0.28))
    finish("stool_01")


def build_bench_01():
    box("wood_light", (0, 0.39, 0), (1.88, 0.06, 0.42), bevel=0.025)
    box("wood_mid", (0, 0.32, 0.16), (1.72, 0.07, 0.04))
    box("wood_mid", (0, 0.32, -0.16), (1.72, 0.07, 0.04))
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.82, 0.18, sz * 0.16), (0.07, 0.36, 0.07), bevel=0.015)
    box("wood_dark", (0, 0.11, 0.16), (1.6, 0.035, 0.04))
    box("wood_dark", (0, 0.11, -0.16), (1.6, 0.035, 0.04))
    finish("bench_01")


def build_bed_01():
    # 床架 + 四腿
    box("wood_mid", (0, 0.32, 0), (0.94, 0.16, 1.88), bevel=0.02)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.43, 0.12, sz * 0.88), (0.08, 0.24, 0.08), bevel=0.015)
    box("cloth_blue", (0, 0.49, 0), (0.90, 0.18, 1.72), bevel=0.05)
    box("cloth_red", (0, 0.585, 0.42), (0.92, 0.05, 0.86), bevel=0.03)     # 盖被
    box("paper_warm", (0, 0.615, -0.62), (0.62, 0.10, 0.34), bevel=0.045)  # 枕
    # 床头（-Z）高、床尾（+Z）矮
    box("wood_mid", (0, 0.66, -0.92), (0.92, 0.78, 0.07), bevel=0.02)
    box("wood_dark", (0, 1.05, -0.92), (1.0, 0.09, 0.11), bevel=0.03)
    box("wood_dark", (-0.43, 0.53, -0.92), (0.09, 1.06, 0.09), bevel=0.02)
    box("wood_dark", (0.43, 0.53, -0.92), (0.09, 1.06, 0.09), bevel=0.02)
    box("wood_mid", (0, 0.31, 0.92), (0.94, 0.42, 0.07), bevel=0.02)
    box("wood_dark", (0, 0.5, 0.92), (1.0, 0.08, 0.1), bevel=0.02)
    finish("bed_01")


def build_bed_02():
    # 雕花架子床：四柱 + 顶架 + 围板 + 被褥
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.42, 0.93, sz * 0.90), (0.08, 1.86, 0.08), bevel=0.02)
            cyl("lacquer_red", (sx * 0.42, 1.87, sz * 0.90), 0.045, 0.06, segs=12, r_top=0.02)
    box("wood_dark", (0, 1.85, 0.90), (0.96, 0.08, 0.14), bevel=0.02)
    box("wood_dark", (0, 1.85, -0.90), (0.96, 0.08, 0.14), bevel=0.02)
    box("wood_dark", (-0.42, 1.85, 0), (0.08, 0.08, 1.86), bevel=0.02)
    box("wood_dark", (0.42, 1.85, 0), (0.08, 0.08, 1.86), bevel=0.02)
    box("wood_mid", (0, 1.72, 0.90), (0.86, 0.12, 0.05))
    box("wood_mid", (0, 1.72, -0.90), (0.86, 0.12, 0.05))
    # 床头围板：底板 + 雕花芯 + 立柱压条
    box("wood_mid", (0, 0.78, -0.88), (0.84, 0.95, 0.06), bevel=0.015)
    box("lacquer_red", (0, 0.92, -0.845), (0.50, 0.46, 0.035), bevel=0.015)
    box("wood_light", (0, 1.20, -0.845), (0.70, 0.06, 0.04))
    box("wood_light", (0, 0.62, -0.845), (0.70, 0.06, 0.04))
    box("wood_dark", (-0.40, 0.78, -0.86), (0.08, 1.1, 0.09))
    box("wood_dark", (0.40, 0.78, -0.86), (0.08, 1.1, 0.09))
    # 床面与被褥
    box("wood_mid", (0, 0.32, 0), (0.92, 0.16, 1.86), bevel=0.02)
    box("cloth_blue", (0.0, 0.48, 0.02), (0.86, 0.16, 1.70), bevel=0.05)
    box("cloth_red", (0, 0.565, 0.36), (0.88, 0.06, 1.0), bevel=0.035)
    box("paper_warm", (-0.20, 0.61, -0.60), (0.34, 0.12, 0.30), bevel=0.05)
    box("paper_warm", (0.20, 0.61, -0.60), (0.34, 0.12, 0.30), bevel=0.05)
    box("wood_mid", (0, 0.30, 0.92), (0.92, 0.38, 0.06), bevel=0.02)
    finish("bed_02")


def build_counter_01():
    box("wood_mid", (0, 0.45, 0), (1.90, 0.84, 0.86), bevel=0.02)
    box("wood_light", (0, 0.93, 0), (2.0, 0.08, 0.94), bevel=0.02)
    # 正面（+Z）木框
    box("wood_dark", (0, 0.84, 0.44), (1.92, 0.07, 0.05))
    box("wood_dark", (0, 0.07, 0.44), (1.92, 0.10, 0.05))
    for x in (-0.94, -0.47, 0.0, 0.47, 0.94):
        box("wood_dark", (x, 0.45, 0.44), (0.06, 0.76, 0.05))
    for x in (-0.70, 0.70):
        box("metal", (x, 0.62, 0.465), (0.06, 0.12, 0.03), bevel=0.008)
        box("metal", (x, 0.56, 0.47), (0.10, 0.025, 0.025), bevel=0.006)
    box("wood_dark", (0, 0.16, -0.45), (1.86, 0.06, 0.04))
    finish("counter_01")


def build_screen_01():
    # 三扇屏风：外框 + 纸心 + 细格
    for i, cx in enumerate((-0.68, 0.0, 0.68)):
        w = 0.66 if i != 1 else 0.68
        box("paper_warm", (cx, 0.80, 0.0), (w - 0.06, 1.32, 0.025), bevel=0.005)
        for sx in (-1, 1):
            box("wood_dark", (cx + sx * (w * 0.5 - 0.03), 0.80, 0.0), (0.06, 1.52, 0.055), bevel=0.015)
        box("wood_dark", (cx, 1.55, 0.0), (w, 0.07, 0.06), bevel=0.015)
        box("wood_dark", (cx, 0.10, 0.0), (w, 0.07, 0.06), bevel=0.015)
        box("wood_dark", (cx, 1.02, 0.022), (w - 0.12, 0.035, 0.02))
        box("wood_dark", (cx, 0.60, 0.022), (w - 0.12, 0.035, 0.02))
        box("wood_dark", (cx, 0.80, 0.024), (0.03, 1.30, 0.02))
        box("wood_dark", (cx - 0.14, 0.04, 0.0), (0.16, 0.08, 0.22), bevel=0.02)
        box("wood_dark", (cx + 0.14, 0.04, 0.0), (0.16, 0.08, 0.22), bevel=0.02)
    finish("screen_01")


def build_lantern_01():
    # 落地灯架：底座 + 立柱 + 挑臂 + 红灯笼
    base_x = 0.36
    lathe("wood_dark", base_x, 0, [(0.11, 0.0), (0.11, 0.05), (0.06, 0.08), (0.0, 0.08)], segs=16)
    cyl("wood_dark", (base_x, 0.55, 0), 0.035, 0.96, segs=10, r_top=0.028)
    box("wood_mid", (base_x - 0.16, 1.01, 0), (0.36, 0.045, 0.05), bevel=0.01)
    box("wood_mid", (0.03, 1.01, 0), (0.05, 0.12, 0.05), bevel=0.01)
    # 灯笼（球身 + 发光芯 + 上下盖 + 流苏）
    lathe("lacquer_red", 0, 0, [(0.06, 0.60), (0.15, 0.65), (0.17, 0.75), (0.15, 0.86), (0.07, 0.92)], segs=20)
    lathe("lantern_glow", 0, 0, [(0.05, 0.65), (0.125, 0.70), (0.135, 0.76), (0.12, 0.84), (0.05, 0.89)], segs=16)
    cyl("metal", (0, 0.935, 0), 0.11, 0.04, segs=16)
    cyl("metal", (0, 0.605, 0), 0.09, 0.035, segs=16)
    cyl("metal", (0, 0.99, 0), 0.012, 0.07, segs=6)
    cyl("lacquer_red", (0, 0.50, 0), 0.025, 0.16, segs=8, r_top=0.012)
    finish("lantern_01")


def build_vase_01():
    cyl("wood_dark", (0, 0.03, 0), 0.13, 0.06, segs=18, bevel=0.012)
    lathe("ceramic", 0, 0, [(0.09, 0.06), (0.15, 0.20), (0.16, 0.36), (0.12, 0.55),
                            (0.07, 0.70), (0.075, 0.80)], segs=22)
    lathe("lacquer_red", 0, 0, [(0.076, 0.80), (0.105, 0.86), (0.11, 0.90), (0.09, 0.92)], segs=20)
    lathe("paper_warm", 0, 0, [(0.092, 0.905), (0.088, 0.925), (0.05, 0.95), (0.0, 0.96)], segs=18)
    box("lacquer_red", (0, 0.38, 0.145), (0.10, 0.08, 0.035), bevel=0.01)
    finish("vase_01")


def build_weapon_rack_01():
    # 单格兵器架：底座两根 + 两根立柱 + 横梁 + 2 件兵器
    for sz in (-1, 1):
        box("wood_dark", (0, 0.04, sz * 0.12), (0.86, 0.08, 0.08), bevel=0.015)
    for sx in (-1, 1):
        box("wood_dark", (sx * 0.38, 0.80, 0), (0.07, 1.56, 0.07), bevel=0.015)
    box("wood_mid", (0, 1.62, 0), (0.86, 0.08, 0.08), bevel=0.02)
    box("wood_mid", (0, 0.95, 0), (0.78, 0.06, 0.06), bevel=0.015)
    for sx in (-1, 1):
        box("wood_mid", (sx * 0.20, 0.78, 0), (0.028, 1.52, 0.028), bevel=0.006)
        # 枪头
        box("metal", (sx * 0.20, 1.60, 0), (0.06, 0.16, 0.03), bevel=0.01)
        cyl("metal", (sx * 0.20, 1.71, 0), 0.03, 0.05, segs=6, r_top=0.005)
        box("metal", (sx * 0.20, 1.50, 0), (0.09, 0.035, 0.05), bevel=0.008)
    finish("weapon_rack_01")


def build_weapon_rack_02():
    for sz in (-1, 1):
        box("wood_dark", (0, 0.04, sz * 0.14), (1.86, 0.08, 0.08), bevel=0.015)
    for sx in (-1, 1):
        box("wood_dark", (sx * 0.88, 0.86, 0), (0.07, 1.68, 0.07), bevel=0.015)
    box("wood_mid", (0, 1.76, 0), (1.86, 0.08, 0.08), bevel=0.02)
    box("wood_mid", (0, 1.02, 0), (1.78, 0.06, 0.06), bevel=0.015)
    for i, x in enumerate((-0.55, -0.18, 0.18, 0.55)):
        box("wood_mid", (x, 0.88, 0), (0.028, 1.72, 0.028), bevel=0.006)
        if i % 2 == 0:
            box("metal", (x, 1.70, 0), (0.07, 0.18, 0.035), bevel=0.01)
            cyl("metal", (x, 1.81, 0), 0.032, 0.05, segs=6, r_top=0.005)
        else:
            box("metal", (x, 1.62, 0), (0.10, 0.28, 0.025), bevel=0.01)
            box("metal", (x, 1.46, 0), (0.12, 0.04, 0.06), bevel=0.008)
        box("metal", (x, 1.28, 0), (0.085, 0.035, 0.05), bevel=0.008)
    finish("weapon_rack_02")


def build_stove_01():
    # 土灶：砖石灶身 + 灶膛火口 + 锅 + 后烟囱
    box("stone", (0, 0.36, -0.22), (0.96, 0.72, 1.18), bevel=0.025)
    box("stone", (-0.30, 0.66, 0.78), (0.36, 1.32, 0.42), bevel=0.02)
    lathe("metal", 0, -0.25, [(0.42, 0.70), (0.46, 0.735), (0.44, 0.78), (0.40, 0.74), (0.0, 0.70)], segs=22)
    box("ember", (0, 0.20, 0.38), (0.34, 0.22, 0.04), bevel=0.0)
    box("metal", (0, 0.32, 0.39), (0.40, 0.035, 0.035))
    box("wood_dark", (0, 0.50, 0.39), (0.42, 0.05, 0.04))
    for x in (-0.48, 0.48):
        box("wood_dark", (x, 0.86, 0.38), (0.03, 0.03, 0.03))
    # 灶台木沿
    box("wood_dark", (0, 0.72, -0.81), (0.98, 0.08, 0.06))
    box("wood_dark", (0.49, 0.72, -0.22), (0.06, 0.08, 1.2))
    box("wood_dark", (-0.49, 0.72, -0.22), (0.06, 0.08, 1.2))
    cyl("metal", (-0.30, 1.34, 0.78), 0.24, 0.05, segs=16, r_top=0.05)
    finish("stove_01")


def build_stove_02():
    # 大灶：双灶眼 + 高烟囱
    box("stone", (0, 0.42, -0.05), (1.94, 0.84, 1.9), bevel=0.03)
    box("stone", (-0.58, 0.86, 0.78), (0.46, 1.66, 0.46), bevel=0.025)
    box("metal", (-0.58, 1.74, 0.78), (0.56, 0.07, 0.56), bevel=0.02)
    for x in (-0.45, 0.45):
        lathe("metal", x, 0.02, [(0.42, 0.82), (0.46, 0.86), (0.44, 0.90), (0.38, 0.86), (0.0, 0.83)], segs=22)
        box("ember", (x, 0.20, 0.88), (0.36, 0.22, 0.04))
        box("metal", (x, 0.33, 0.905), (0.42, 0.035, 0.035))
    box("wood_dark", (0, 0.82, -0.96), (1.96, 0.08, 0.08), bevel=0.02)
    box("wood_dark", (0.98, 0.82, 0), (0.08, 0.08, 1.9), bevel=0.02)
    box("wood_dark", (-0.98, 0.82, 0), (0.08, 0.08, 1.9), bevel=0.02)
    box("wood_dark", (0, 0.60, 0.92), (1.2, 0.10, 0.08), bevel=0.02)
    box("wood_dark", (0, 0.06, 0.94), (1.7, 0.12, 0.1), bevel=0.02)
    finish("stove_02")


def build_steamer_01():
    cyl("stone", (0, 0.24, 0), 0.44, 0.48, segs=20, bevel=0.02)
    box("ember", (0, 0.20, 0.43), (0.26, 0.18, 0.03))
    cyl("metal", (0, 0.505, 0), 0.42, 0.05, segs=20)
    for i in range(3):
        y = 0.60 + i * 0.165
        cyl("wood_light", (0, y, 0), 0.40, 0.15, segs=22, bevel=0.015)
        cyl("wood_mid", (0, y, 0), 0.41, 0.03, segs=22)
    lathe("paper_warm", 0, 0, [(0.40, 1.01), (0.36, 1.10), (0.20, 1.18), (0.06, 1.21), (0.0, 1.21)], segs=22)
    cyl("wood_dark", (0, 1.235, 0), 0.05, 0.04, segs=12)
    for a in range(4):
        ang = a * math.pi / 2 + math.pi / 4
        box("wood_dark", (0.405 * math.cos(ang), 0.85, 0.405 * math.sin(ang)),
            (0.04, 0.5, 0.04), bevel=0.008)
    finish("steamer_01")


def build_grill_01():
    box("stone", (0, 0.24, 0), (0.94, 0.48, 1.9), bevel=0.025)
    box("ember", (0, 0.51, 0), (0.72, 0.07, 1.54), bevel=0.0)
    for i in range(7):
        z = -0.66 + i * 0.22
        box("metal", (0, 0.57, z), (0.82, 0.025, 0.03), bevel=0.0)
    box("metal", (0, 0.57, 0.72), (0.86, 0.04, 0.05))
    box("metal", (0, 0.57, -0.72), (0.86, 0.04, 0.05))
    for sz in (-1, 1):
        box("wood_light", (0, 0.86, sz * 0.88), (0.08, 0.78, 0.08), bevel=0.015)
    box("wood_light", (0, 1.20, -0.88), (0.9, 0.07, 0.1), bevel=0.02)
    box("metal", (0, 0.98, 0.55), (0.8, 0.38, 0.34), bevel=0.02)
    box("metal", (0, 0.72, 0.55), (0.64, 0.3, 0.28), bevel=0.02)
    cyl("metal", (0, 1.19, 0.55), 0.06, 0.16, segs=10)
    box("wood_dark", (0.46, 0.5, 0), (0.04, 0.05, 0.4), bevel=0.01)
    finish("grill_01")


def build_cabinet_01():
    box("wood_dark", (0, 0.05, 0), (0.96, 0.10, 1.94), bevel=0.02)
    box("wood_mid", (0, 0.42, 0), (0.92, 0.66, 1.90), bevel=0.02)
    box("wood_mid", (0, 1.24, 0), (0.86, 1.02, 1.84), bevel=0.02)
    box("wood_dark", (0, 1.79, 0), (0.98, 0.08, 1.98), bevel=0.025)
    # 下柜双门 + 金属环
    for sx in (-1, 1):
        box("wood_light", (sx * 0.225, 0.42, 0.955), (0.40, 0.50, 0.03), bevel=0.012)
        box("metal", (sx * 0.09, 0.44, 0.98), (0.04, 0.10, 0.025), bevel=0.008)
    # 上柜开放格 + 陶瓷罐
    box("wood_dark", (0, 1.50, -0.02), (0.80, 0.05, 1.74))
    box("wood_dark", (0, 1.15, -0.02), (0.80, 0.05, 1.74))
    box("wood_light", (0, 1.42, 0.9), (0.74, 0.04, 0.04))
    for z in (-0.20, 0.55):
        lathe("ceramic", 0.0, z, [(0.09, 1.20), (0.13, 1.28), (0.11, 1.38), (0.08, 1.44), (0.095, 1.46)], segs=16)
    for sx in (-1, 1):
        box("wood_light", (sx * 0.44, 1.28, 0), (0.04, 1.0, 1.86))
    finish("cabinet_01")


def build_shelf_01():
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("wood_dark", (sx * 0.43, 0.86, sz * 0.43), (0.06, 1.72, 0.06), bevel=0.015)
    for y in (0.12, 0.58, 1.04, 1.50, 1.72):
        box("wood_light", (0, y, 0), (0.9, 0.05, 0.9), bevel=0.015)
    # 货品：陶罐 / 布包 / 纸包
    lathe("ceramic", -0.22, -0.20, [(0.09, 0.605), (0.14, 0.70), (0.12, 0.82), (0.09, 0.86)], segs=16)
    lathe("ceramic", 0.24, -0.18, [(0.07, 0.605), (0.11, 0.68), (0.09, 0.78), (0.07, 0.82)], segs=16)
    lathe("ceramic", 0.10, 0.25, [(0.08, 1.065), (0.13, 1.15), (0.10, 1.26), (0.08, 1.30)], segs=16)
    box("cloth_blue", (-0.20, 1.10, 0.22), (0.36, 0.14, 0.36), bevel=0.04)
    box("cloth_blue", (-0.20, 1.21, 0.22), (0.28, 0.09, 0.28), bevel=0.04)
    box("paper_warm", (0.22, 0.66, 0.18), (0.34, 0.16, 0.24), bevel=0.02)
    box("paper_warm", (0.22, 0.80, 0.18), (0.28, 0.10, 0.20), bevel=0.02)
    finish("shelf_01")


def build_rug_01():
    box("cloth_blue", (0, 0.012, 0), (1.90, 0.024, 1.90), bevel=0.0)
    for s in (-1, 1):
        box("lacquer_red", (0, 0.026, s * 0.86), (1.86, 0.012, 0.14), bevel=0.004)
        box("lacquer_red", (s * 0.86, 0.026, 0), (0.14, 0.012, 1.58), bevel=0.004)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box("ceramic", (sx * 0.62, 0.03, sz * 0.62), (0.22, 0.012, 0.22), bevel=0.004)
            box("ceramic", (sx * 0.62, 0.031, sz * 0.62), (0.10, 0.012, 0.10), yaw=45, bevel=0.0)
    box("ceramic", (0, 0.03, 0), (0.56, 0.012, 0.56), yaw=45, bevel=0.004)
    box("lacquer_red", (0, 0.032, 0), (0.38, 0.012, 0.38), yaw=45, bevel=0.004)
    box("ceramic", (0, 0.034, 0), (0.16, 0.012, 0.16), yaw=45, bevel=0.0)
    finish("rug_01")


def build_doghouse_01():
    # 木板狗窝 + 人字顶 + 拱门
    box("wood_mid", (0, 0.03, 0), (0.92, 0.06, 0.92), bevel=0.015)
    box("wood_mid", (0, 0.32, -0.20), (0.82, 0.52, 0.46), bevel=0.02)
    for sx in (-1, 1):
        box("wood_mid", (sx * 0.34, 0.32, 0.18), (0.14, 0.52, 0.36), bevel=0.02)
    box("wood_mid", (0, 0.56, 0.16), (0.82, 0.10, 0.40), bevel=0.02)
    gable_roof("wood_dark", 0, -0.02, 0.60, 0.90, 1.0, 0.98)
    box("lacquer_red", (0, 0.90, -0.02), (0.12, 0.05, 1.0), bevel=0.02)
    box("wood_dark", (0, 0.32, -0.44), (0.14, 0.64, 0.06), bevel=0.0)
    box("lacquer_red", (0, 0.06, 0.35), (0.82, 0.07, 0.05), bevel=0.01)
    box("paper_warm", (0, 0.72, 0.38), (0.22, 0.14, 0.03), bevel=0.008)
    finish("doghouse_01")


BUILDERS = [
    build_table_01, build_chair_01, build_counter_01, build_screen_01, build_lantern_01,
    build_vase_01, build_bed_01, build_weapon_rack_01, build_stove_01, build_table_02,
    build_bench_01, build_bed_02, build_weapon_rack_02, build_stove_02, build_cabinet_01,
    build_shelf_01, build_rug_01, build_stool_01, build_steamer_01, build_grill_01,
    build_doghouse_01,
]


def load_bounds():
    data = json.load(open(SHAPES_JSON, encoding="utf-8"))
    out = {}
    for shape in data["shapes"]:
        xs, zs, top = [], [], 0.0
        for p in shape["parts"]:
            x, y, z = p["pos"]
            sx, sy, sz = p["size"]
            xs += [x - sx / 2, x + sx / 2]
            zs += [z - sz / 2, z + sz / 2]
            top = max(top, y + sy / 2)
        out[shape["id"]] = (min(xs), max(xs), min(zs), max(zs), top)
    return out


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    bounds = load_bounds()

    for builder in BUILDERS:
        builder()

    print("模型数:", len(MODELS))

    # 1) 导出 FBX（每件单独选中导出，pivot 在原点）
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

    # 2) 摆成 7×3 展示阵列，保存 .blend 并渲染总览
    cols = 7
    spacing_x, spacing_y = 2.5, 2.55
    for i, o in enumerate(MODELS):
        col, row = i % cols, i // cols
        o.location = ((col - (cols - 1) * 0.5) * spacing_x, (row - 1) * spacing_y, 0.0)
    bpy.context.scene.cursor.location = (0, 0, 0)

    # 地面
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0.0, -0.002))
    ground = bpy.context.active_object
    ground.name = "PreviewGround"
    gmat = bpy.data.materials.new("preview_ground")
    gmat.use_nodes = True
    gb = gmat.node_tree.nodes.get("Principled BSDF")
    gb.inputs["Base Color"].default_value = (0.18, 0.16, 0.14, 1)
    gb.inputs["Roughness"].default_value = 0.95
    ground.data.materials.append(gmat)

    # 世界光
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
    fill.location = (-12, -14, 10)
    fill.rotation_euler = (math.radians(58), 0, math.radians(-42))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 18.2
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (-8.5, -21.0, 13.0)
    target = Vector((0.0, 0.2, 0.5))
    direction = target - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 1200
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = PREVIEW_PATH
    scene.view_settings.view_transform = "Standard"

    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    print("[blend]", BLEND_PATH)

    # 渲染：优先 Cycles CPU（headless 稳）
    try:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = 24
        scene.cycles.use_denoising = True
        bpy.ops.render.render(write_still=True)
        print("[render]", PREVIEW_PATH)
    except Exception as exc:  # noqa: BLE001
        print("[render] 跳过：", exc)

    # 3) FBX 导完直接让 Unity 刷新（重建家具 prefab），不用手动跑菜单
    try:
        sys.path.insert(0, os.path.join(ROOT, "Tools"))
        import unity_refresh
        unity_refresh.run_unity_method(
            "FurnitureGenerator.RefreshPrefabs", "batch_refreshfurniture.log",
            title="重建家具 prefab（FBX 整件替换）")
    except Exception as exc:  # noqa: BLE001
        print("[刷新] 跳过：", exc)


if __name__ == "__main__":
    main()
