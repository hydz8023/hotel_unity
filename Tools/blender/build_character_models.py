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
from mathutils import Euler, Vector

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
bpy.context.scene.render.fps = 30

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


# 当前部件的绑定骨骼：躯干/散件默认 Spine，公共组件（腿/臂/头/裙…）显式传 bone。
CUR_BONE = ["Spine"]


def _track(o, bone=None):
    """登记部件并把它整件绑到一根骨骼（领口 1.0）：硬块拼装模型走刚体蒙皮，不弯不裂。"""
    name = bone or CUR_BONE[0]
    vg = o.vertex_groups.new(name=name)
    vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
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


def box(mat, center, size, bevel=0.012, yaw=0.0, pitch=0.0, roll=0.0, bone=None):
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
    return _track(o, bone)


def cyl(mat, center, r, h, segs=16, r_top=None, bevel=0.0, yaw=0.0, roll=0.0, pitch=0.0, bone=None):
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
    return _track(o, bone)


def ball(mat, center, size, segs=16, rings=10, yaw=0.0, bone=None):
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
    return _track(o, bone)


def lathe(mat, cx, cz, profile, segs=20, depth=1.0, bone=None):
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
    return _track(o, bone)


# ════════════════════════════════════════════════════════════════════
#  骨架 / 蒙皮 / 动画（2026-12-30）
#  模型是硬块拼装 → 刚体蒙皮：每个部件整件 1.0 权重到一根骨骼（木偶风，不弯不裂）。
#  坐标同建模约定：Blender X 左右、Y 前后（-Y 是正面面朝方向）、Z 高。
# ════════════════════════════════════════════════════════════════════

BONES = [
    # name, parent, head, tail, connected
    ("Hips", None, (0.0, 0.0, 0.92), (0.0, 0.0, 1.06), False),
    ("Spine", "Hips", (0.0, 0.0, 1.06), (0.0, 0.0, 1.40), True),
    ("Head", "Spine", (0.0, 0.0, 1.40), (0.0, 0.0, 1.72), True),
    ("Arm.L", "Spine", (-0.225, 0.0, 1.34), (-0.24, 0.0, 1.12), False),
    ("Arm.R", "Spine", (0.225, 0.0, 1.34), (0.24, 0.0, 1.12), False),
    ("Forearm.L", "Arm.L", (-0.24, 0.0, 1.12), (-0.245, 0.0, 0.89), True),
    ("Forearm.R", "Arm.R", (0.24, 0.0, 1.12), (0.245, 0.0, 0.89), True),
    ("Leg.L", "Hips", (-0.10, 0.0, 0.86), (-0.10, 0.0, 0.46), False),
    ("Leg.R", "Hips", (0.10, 0.0, 0.86), (0.10, 0.0, 0.46), False),
    ("Shin.L", "Leg.L", (-0.10, 0.0, 0.46), (-0.10, 0.0, 0.09), True),
    ("Shin.R", "Leg.R", (0.10, 0.0, 0.46), (0.10, 0.0, 0.09), True),
    ("Foot.L", "Shin.L", (-0.10, 0.0, 0.09), (-0.10, -0.20, 0.04), True),
    ("Foot.R", "Shin.R", (0.10, 0.0, 0.09), (0.10, -0.20, 0.04), True),
]

BONE_NAMES = [b[0] for b in BONES]

CLIP_FPS = 30
WALK_FRAMES = 24       # 0.8s 一个步态周期（两步）
IDLE_FRAMES = 48       # 1.6s 一次呼吸循环
CLIMB_FRAMES = 32      # 1.07s 上楼一个周期（高抬腿、身体前倾）
CARRY_FRAMES = 24      # 0.8s 小二端托盘走路
SERVE_FRAMES = 36      # 1.2s 小二上菜（前倾递盘 → 收回）
COOK_FRAMES = 30       # 1.0s 厨子颠勺翻炒（两下/循环）
SIT_FRAMES = 48        # 1.6s 坐姿待客
SIT_EAT_FRAMES = 48    # 1.6s 坐着吃饭（一口/循环 + 咀嚼）
POUR_TEA_FRAMES = 48   # 1.6s 倒茶（提壶 → 前倾倾倒轻抖 → 回正）
POUR_WATER_FRAMES = 54 # 1.8s 倒水（双手提桶 → 俯身翻倒 → 回正）
BOW_FRAMES = 48        # 1.6s 作揖（拱手 → 鞠躬 → 起身）
WIPE_FRAMES = 36       # 1.2s 擦桌（俯身来回抹两下）

# 坐姿胯部下沉量：大腿绕 X -82° 前平、小腿 +82° 垂下，脚踝刚好落地（0.86 - 0.40*cos82 + ... ≈ 0.09）
SIT_DROP = -0.37


def _build_rig(mesh_obj):
    """建骨架（Rig）并把网格挂上去：Armature 修改器 + 父级。返回 armature 对象。"""
    arm_data = bpy.data.armatures.new("Rig")
    arm = bpy.data.objects.new("Rig", arm_data)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    made = {}
    for name, parent, head, tail, connect in BONES:
        b = arm_data.edit_bones.new(name)
        b.head = head
        b.tail = tail
        if parent is not None:
            b.parent = made[parent]
            b.use_connect = connect
        made[name] = b
    bpy.ops.object.mode_set(mode="OBJECT")

    mesh_obj.parent = arm
    mesh_obj.matrix_parent_inverse.identity()
    mod = mesh_obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    return arm


def _world_rot(pb, rx, ry, rz):
    """世界轴欧拉角（度：X 前后摆、Y 侧摆、Z 扭转）→ 该骨骼的 pose 局部四元数。
    手性：负角把向下的骨摆向 -Y（正面）；子骨的角度叠在父骨之上，等价于世界轴累加。"""
    r = Euler((math.radians(rx), math.radians(ry), math.radians(rz)), "XYZ").to_matrix()
    rest = pb.bone.matrix_local.to_3x3()
    return (rest.inverted() @ r @ rest).to_quaternion()


def _world_loc(pb, dx, dy, dz):
    rest = pb.bone.matrix_local.to_3x3()
    return rest.inverted() @ Vector((dx, dy, dz))


def _pose(rot=None, loc=None):
    """拼一帧完整姿势：rot={骨骼:(rx,ry,rz)}、loc={骨骼:(dx,dy,dz)}，没写的骨骼回静止位。"""
    p = {n: (0.0, 0.0, 0.0, None) for n in BONE_NAMES}
    if rot:
        for n, (rx, ry, rz) in rot.items():
            p[n] = (rx, ry, rz, None)
    if loc:
        for n, d in loc.items():
            rx, ry, rz, _ = p[n]
            p[n] = (rx, ry, rz, d)
    return p


def _leg_cycle(a, amp, knee_amp, bias=0.0):
    """一条腿的摆动相位 → (大腿, 小腿, 脚) 的 X 角。
    大腿负角向前；小腿只在腿往前摆时向后弯（膝弯=正角）；脚把脚掌补回接近水平。"""
    thigh = bias - amp * math.sin(a)
    bend = max(0.0, math.cos(a))
    shin = knee_amp * (bend ** 1.2)
    foot = -0.85 * (thigh + shin)
    return thigh, shin, foot


def _walk_pose(t):
    """走路（24f）：腿 ±26° 带膝弯、手臂反向摆 + 肘微屈、胯起伏扭转。"""
    a = 2.0 * math.pi * t
    tr, sr, fr = _leg_cycle(a, 26.0, 42.0)
    tl, sl, fl = _leg_cycle(a + math.pi, 26.0, 42.0)
    arm_r = 22.0 * math.sin(a)
    arm_l = -arm_r
    fore_r = -10.0 - 14.0 * max(0.0, -math.sin(a))
    fore_l = -10.0 - 14.0 * max(0.0, math.sin(a))
    return _pose(
        {
            "Hips": (0.0, 2.5 * math.sin(a + math.pi * 0.5), -5.0 * math.sin(a)),
            "Spine": (4.0, -1.5 * math.sin(a + math.pi * 0.5), 5.0 * math.sin(a)),
            "Head": (-2.0 + 1.5 * math.sin(2.0 * a), 0.0, -1.5 * math.sin(a)),
            "Arm.L": (arm_l, 3.0, 0.0),
            "Arm.R": (arm_r, -3.0, 0.0),
            "Forearm.L": (fore_l, 0.0, 0.0),
            "Forearm.R": (fore_r, 0.0, 0.0),
            "Leg.L": (tl, 0.0, 0.0),
            "Leg.R": (tr, 0.0, 0.0),
            "Shin.L": (sl, 0.0, 0.0),
            "Shin.R": (sr, 0.0, 0.0),
            "Foot.L": (fl, 0.0, 0.0),
            "Foot.R": (fr, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.055 * math.sin(a) ** 2)},
    )


def _idle_pose(t):
    """站姿呼吸循环（48f）：肩微张、肘微屈、胸口轻起伏、头轻点。"""
    a = 2.0 * math.pi * t
    b = math.sin(a)
    return _pose(
        {
            "Spine": (1.2 * b, 0.0, 0.0),
            "Head": (-1.0 * b, 0.0, 0.8 * math.sin(a + 1.0)),
            "Arm.L": (1.2 * b, 2.0, 0.0),
            "Arm.R": (-1.2 * b, -2.0, 0.0),
            "Forearm.L": (-8.0 + 1.0 * b, 0.0, 0.0),
            "Forearm.R": (-8.0 - 1.0 * b, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.006 + 0.006 * b)},
    )


def _climb_pose(t):
    """上楼（32f）：高抬腿（大腿 -14±34°、膝弯 56°）、上身前倾 12°、双臂抬在身前扶栏、头微抬看路。"""
    a = 2.0 * math.pi * t
    tr, sr, fr = _leg_cycle(a, 34.0, 56.0, bias=-14.0)
    tl, sl, fl = _leg_cycle(a + math.pi, 34.0, 56.0, bias=-14.0)
    return _pose(
        {
            "Hips": (4.0, 3.0 * math.sin(a + math.pi * 0.5), -4.0 * math.sin(a)),
            "Spine": (12.0, 0.0, 4.0 * math.sin(a)),
            "Head": (-6.0, 0.0, 0.0),
            "Arm.L": (-40.0 - 9.0 * math.sin(a), 4.0, 0.0),
            "Arm.R": (-40.0 + 9.0 * math.sin(a), -4.0, 0.0),
            "Forearm.L": (-36.0, 0.0, 0.0),
            "Forearm.R": (-36.0, 0.0, 0.0),
            "Leg.L": (tl, 0.0, 0.0),
            "Leg.R": (tr, 0.0, 0.0),
            "Shin.L": (sl, 0.0, 0.0),
            "Shin.R": (sr, 0.0, 0.0),
            "Foot.L": (fl, 0.0, 0.0),
            "Foot.R": (fr, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.02 - 0.04 * math.sin(a) ** 2)},
    )


def _carry_pose(t):
    """小二端托盘走路（24f）：右手稳托盘（上臂微前、前臂回正让盘面基本水平），左臂自然摆，步子略小。"""
    a = 2.0 * math.pi * t
    tr, sr, fr = _leg_cycle(a, 22.0, 36.0)
    tl, sl, fl = _leg_cycle(a + math.pi, 22.0, 36.0)
    arm_l = -18.0 * math.sin(a)
    return _pose(
        {
            "Hips": (0.0, 2.0 * math.sin(a + math.pi * 0.5), -3.0 * math.sin(a)),
            "Spine": (3.0, -1.0 * math.sin(a + math.pi * 0.5), 3.0 * math.sin(a)),
            "Head": (-2.0, 0.0, 0.0),
            "Arm.R": (-14.0 + 2.0 * math.sin(2.0 * a), -4.0, 0.0),
            "Forearm.R": (10.0 - 2.0 * math.sin(2.0 * a), 0.0, 0.0),
            "Arm.L": (arm_l, 3.0, 0.0),
            "Forearm.L": (-16.0 - 8.0 * max(0.0, math.sin(a)), 0.0, 0.0),
            "Leg.L": (tl, 0.0, 0.0),
            "Leg.R": (tr, 0.0, 0.0),
            "Shin.L": (sl, 0.0, 0.0),
            "Shin.R": (sr, 0.0, 0.0),
            "Foot.L": (fl, 0.0, 0.0),
            "Foot.R": (fr, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.042 * math.sin(a) ** 2)},
    )


def _serve_pose(t):
    """小二上菜（36f）：站立 → 上身前倾、右臂端盘前递（托盘全程保持水平）→ 收回。s: 0→1→0。"""
    a = 2.0 * math.pi * t
    s = 0.5 - 0.5 * math.cos(a)
    return _pose(
        {
            "Hips": (4.0 * s, 0.0, 0.0),
            "Spine": (2.0 + 12.0 * s, 0.0, 0.0),
            "Head": (-2.0 + 9.0 * s, 0.0, 0.0),
            "Arm.R": (-14.0 - 24.0 * s, -4.0, 0.0),
            "Forearm.R": (10.0 + 24.0 * s, 0.0, 0.0),
            "Arm.L": (-8.0 - 6.0 * s, 3.0, 0.0),
            "Forearm.L": (-40.0 - 12.0 * s, 0.0, 0.0),
            "Leg.L": (-5.0 * s, 0.0, 0.0),
            "Leg.R": (-5.0 * s, 0.0, 0.0),
            "Shin.L": (10.0 * s, 0.0, 0.0),
            "Shin.R": (10.0 * s, 0.0, 0.0),
            "Foot.L": (-5.0 * s, 0.0, 0.0),
            "Foot.R": (-5.0 * s, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.025 * s)},
    )


def _cook_pose(t):
    """厨子做菜（30f）：上身前倾盯灶，右手持勺画圈翻炒 + 颠勺（快拍 2 次/循环），左手扶锅沿。"""
    a = 2.0 * math.pi * t
    stir = math.sin(2.0 * a)
    circle = math.sin(a)
    return _pose(
        {
            "Hips": (3.0, 0.0, 0.0),
            "Spine": (9.0 + 1.5 * stir, 2.0 * circle, 3.0 * circle),
            "Head": (11.0 + 1.5 * stir, 0.0, 2.0 * circle),
            "Arm.R": (-24.0 + 4.0 * stir, 5.0 * circle, 6.0 * circle),
            "Forearm.R": (-8.0 + 9.0 * stir, 0.0, 8.0 * circle),
            "Arm.L": (-30.0 + 2.0 * circle, -5.0, 0.0),
            "Forearm.L": (-28.0 + 3.0 * stir, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.015 + 0.01 * stir)},
    )


def _seat(rot, loc=None):
    """坐姿底盘：胯下沉 SIT_DROP，大腿前平 82°、小腿垂下 82°、脚掌回平。"""
    base = {
        "Leg.L": (-82.0, 0.0, 0.0),
        "Leg.R": (-82.0, 0.0, 0.0),
        "Shin.L": (82.0, 0.0, 0.0),
        "Shin.R": (82.0, 0.0, 0.0),
    }
    if rot:
        base.update(rot)
    l = {"Hips": (0.0, 0.0, SIT_DROP)}
    if loc:
        l.update(loc)
    return _pose(base, l)


def _sit_pose(t):
    """坐姿待客（48f）：坐在椅子上等上菜，双手搭在桌沿/膝上，轻呼吸。"""
    a = 2.0 * math.pi * t
    b = math.sin(a)
    return _seat(
        {
            "Spine": (7.0 + 0.8 * b, 0.0, 0.0),
            "Head": (3.0 + 1.2 * b, 0.0, 1.5 * math.sin(a + 0.8)),
            "Arm.L": (-20.0 + 1.0 * b, 4.0, 0.0),
            "Forearm.L": (-46.0 + 2.0 * b, 0.0, 0.0),
            "Arm.R": (-20.0 - 1.0 * b, -4.0, 0.0),
            "Forearm.R": (-46.0 - 2.0 * b, 0.0, 0.0),
        }
    )


def _sit_eat_pose(t):
    """坐着吃饭（48f）：坐姿，左手端碗在胸前，右手拿筷/勺抬到嘴边（一口/循环），头随咀嚼轻点。"""
    a = 2.0 * math.pi * t
    bite = 0.5 - 0.5 * math.cos(a)          # 0→1→0：抬手夹菜 → 送到嘴边 → 收回
    chew = math.sin(4.0 * a)                # 每循环咀嚼 2 次
    return _seat(
        {
            "Spine": (9.0 + 1.2 * math.sin(2.0 * a), 0.0, 0.0),
            "Head": (8.0 + 2.5 * chew * (1.0 - 0.6 * bite), 0.0, 0.0),
            "Arm.L": (-24.0, 6.0, 0.0),
            "Forearm.L": (-72.0 + 3.0 * math.sin(2.0 * a), 0.0, 0.0),
            "Arm.R": (-24.0 - 16.0 * bite, -4.0, 0.0),
            "Forearm.R": (-66.0 - 40.0 * bite, 0.0, 0.0),
        }
    )


def _clamp01(x):
    return 0.0 if x < 0.0 else (1.0 if x > 1.0 else x)


def _pour_tea_pose(t):
    """倒茶（48f）：右手提壶抬到胸前 → 上身前倾、前臂下压把壶嘴倒向下（轻抖两下）→ 收壶回正。
    lift 是 0→1→0 的整体抬壶包络，tip 只在抬到位后（lift>0.55）才出现（0→1→0）；
    右手前臂 angles：抬手时 -58（壶提到胸前），倾倒时 +46 压下去（壶嘴朝下）。"""
    a = 2.0 * math.pi * t
    lift = 0.5 - 0.5 * math.cos(a)
    tip = _clamp01((lift - 0.55) / 0.45)
    tremor = math.sin(5.0 * a) * tip
    return _pose(
        {
            "Hips": (3.0 * lift, 0.0, 0.0),
            "Spine": (2.0 + 8.0 * lift + 5.0 * tip, 0.0, -3.0 * tip),
            "Head": (3.0 + 8.0 * lift + 6.0 * tip, 0.0, 3.0 * tip),
            "Arm.R": (-48.0 * lift - 12.0 * tip, -4.0, 0.0),
            "Forearm.R": (-58.0 * lift + 46.0 * tip + 1.8 * tremor, 0.0, -5.0 * tip),
            "Arm.L": (-22.0 * lift - 4.0 * tip, 4.0, 0.0),
            "Forearm.L": (-40.0 * lift - 8.0 * tip, 0.0, 0.0),
            "Leg.L": (-4.0 * lift, 0.0, 0.0),
            "Leg.R": (-4.0 * lift, 0.0, 0.0),
            "Shin.L": (8.0 * lift, 0.0, 0.0),
            "Shin.R": (8.0 * lift, 0.0, 0.0),
            "Foot.L": (-4.0 * lift, 0.0, 0.0),
            "Foot.R": (-4.0 * lift, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.02 * lift)},
    )


def _pour_water_pose(t):
    """倒水（54f）：双手提盆/桶抬到腹前 → 俯身把桶往前下方翻倒（液面晃动）→ 回正。
    左臂略高（扶桶沿）、右臂略低（托桶底）；翻倒时双前臂各 +46~48° 压下去，上身前倾最大 27°。"""
    a = 2.0 * math.pi * t
    lift = 0.5 - 0.5 * math.cos(a)
    tip = _clamp01((lift - 0.45) / 0.55)
    slosh = math.sin(4.0 * a) * tip
    return _pose(
        {
            "Hips": (5.0 * lift, 0.0, 0.0),
            "Spine": (3.0 + 15.0 * lift + 9.0 * tip, 0.0, 2.0 * slosh),
            "Head": (-2.0 + 6.0 * lift + 6.0 * tip, 0.0, 0.0),
            "Arm.L": (-42.0 * lift - 6.0 * tip, 6.0 * lift + 2.0, 0.0),
            "Forearm.L": (-52.0 * lift + 46.0 * tip + 2.0 * slosh, 0.0, 0.0),
            "Arm.R": (-38.0 * lift - 8.0 * tip, -6.0 * lift - 2.0, 0.0),
            "Forearm.R": (-56.0 * lift + 48.0 * tip - 2.0 * slosh, 0.0, 0.0),
            "Leg.L": (-8.0 * lift - 6.0 * tip, 0.0, 0.0),
            "Leg.R": (-8.0 * lift - 6.0 * tip, 0.0, 0.0),
            "Shin.L": (16.0 * lift + 12.0 * tip, 0.0, 0.0),
            "Shin.R": (16.0 * lift + 12.0 * tip, 0.0, 0.0),
            "Foot.L": (-8.0 * lift - 6.0 * tip, 0.0, 0.0),
            "Foot.R": (-8.0 * lift - 6.0 * tip, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.03 * lift - 0.03 * tip)},
    )


def _bow_pose(t):
    """作揖（48f）：双手抱拳抬到胸前（上臂 -35°、前臂 -100°、双臂内收把拳合到胸前中线）→
    上身前倾鞠躬、双手前送 → 起身收手。s 是整体包络，bow 只在手抬到位（s>0.35）后弯腰，屈膝配合下沉。"""
    a = 2.0 * math.pi * t
    s = 0.5 - 0.5 * math.cos(a)
    bow = _clamp01((s - 0.35) / 0.65)
    return _pose(
        {
            "Hips": (2.0 * s + 4.0 * bow, 0.0, 0.0),
            "Spine": (2.0 + 6.0 * s + 21.0 * bow, 0.0, 0.0),
            "Head": (3.0 * s + 12.0 * bow, 0.0, 0.0),
            "Arm.L": (-35.0 * s - 10.0 * bow, -20.0 * s, 0.0),
            "Forearm.L": (-100.0 * s - 10.0 * bow, -12.0 * s, 0.0),
            "Arm.R": (-35.0 * s - 10.0 * bow, 20.0 * s, 0.0),
            "Forearm.R": (-100.0 * s - 10.0 * bow, 12.0 * s, 0.0),
            "Leg.L": (-5.0 * bow, 0.0, 0.0),
            "Leg.R": (-5.0 * bow, 0.0, 0.0),
            "Shin.L": (10.0 * bow, 0.0, 0.0),
            "Shin.R": (10.0 * bow, 0.0, 0.0),
            "Foot.L": (-5.0 * bow, 0.0, 0.0),
            "Foot.R": (-5.0 * bow, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.02 * bow - 0.005 * s)},
    )


def _wipe_pose(t):
    """擦桌（36f）：俯身低头，左手撑桌沿不动，右手压布在桌面上左右来回快抹（2 个来回/循环）。
    sw 左右抹（带动肩扭转），push 前后压抹；右臂角度偏低（-34/-10）让手落在桌面高度。"""
    a = 2.0 * math.pi * t
    sw = math.sin(2.0 * a)
    push = math.cos(2.0 * a)
    return _pose(
        {
            "Hips": (6.0, 0.0, 0.0),
            "Spine": (18.0 + 1.5 * push, 0.0, 4.0 * sw),
            "Head": (13.0, 0.0, -3.0 * sw),
            "Arm.R": (-34.0 - 4.0 * push, -8.0 - 10.0 * sw, 0.0),
            "Forearm.R": (-10.0 + 6.0 * push, 0.0, 0.0),
            "Arm.L": (-28.0, 6.0, 0.0),
            "Forearm.L": (-16.0 + 1.5 * push, 0.0, 0.0),
            "Leg.L": (-6.0, 0.0, 0.0),
            "Leg.R": (-6.0, 0.0, 0.0),
            "Shin.L": (12.0, 0.0, 0.0),
            "Shin.R": (12.0, 0.0, 0.0),
            "Foot.L": (-6.0, 0.0, 0.0),
            "Foot.R": (-6.0, 0.0, 0.0),
        },
        {"Hips": (0.0, 0.0, -0.02)},
    )


CLIP_SPECS = [
    ("Walk", WALK_FRAMES, _walk_pose),
    ("Idle", IDLE_FRAMES, _idle_pose),
    ("Climb", CLIMB_FRAMES, _climb_pose),
    ("Carry", CARRY_FRAMES, _carry_pose),
    ("Serve", SERVE_FRAMES, _serve_pose),
    ("Cook", COOK_FRAMES, _cook_pose),
    ("Sit", SIT_FRAMES, _sit_pose),
    ("SitEat", SIT_EAT_FRAMES, _sit_eat_pose),
    ("PourTea", POUR_TEA_FRAMES, _pour_tea_pose),
    ("PourWater", POUR_WATER_FRAMES, _pour_water_pose),
    ("Bow", BOW_FRAMES, _bow_pose),
    ("Wipe", WIPE_FRAMES, _wipe_pose),
]


def _make_action(arm, name, frames, sampler):
    act = bpy.data.actions.new(name)
    arm.animation_data.action = act
    for f in range(1, frames + 2):                 # 首尾同姿势，循环闭合
        pose = sampler((f - 1) / float(frames))
        for bname, (rx, ry, rz, loc) in pose.items():
            pb = arm.pose.bones[bname]
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = _world_rot(pb, rx, ry, rz)
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if loc is not None:
                pb.location = _world_loc(pb, *loc)
                pb.keyframe_insert("location", frame=f)
    act.use_fake_user = True
    return act


def _attach_animations(arm, name):
    """建 CLIP_SPECS 里的全部动作并压进 NLA（FBX 导出器按 NLA strip 逐条出 take）。"""
    arm.animation_data_create()
    made = []
    for take, frames, sampler in CLIP_SPECS:
        made.append((take, _make_action(arm, name + "_" + take, frames, sampler)))
    arm.animation_data.action = None
    for take, act in made:
        track = arm.animation_data.nla_tracks.new()
        track.name = take
        track.strips.new(take, 1, act)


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
    arm = _build_rig(o)
    _attach_animations(arm, name)
    bpy.ops.object.select_all(action="DESELECT")
    MODELS.append(arm)
    del OBJS[:]
    return arm


# ════════════════════════════════════════════════════════════════════
#  人体公共件（默认身高 ~1.70：脚 0、躯干 0.96–1.40、头心 1.55、顶 1.70）
# ════════════════════════════════════════════════════════════════════

def _side_bone(prefix, s):
    return f"{prefix}.L" if s < 0 else f"{prefix}.R"


def feet(shoe="cloth_dark", bare=False, skin="skin"):
    for s in (-1, 1):
        foot = _side_bone("Foot", s)
        if bare:
            box("paper_warm", (s * 0.105, 0.018, 0.045), (0.13, 0.035, 0.25), bevel=0.015, bone=foot)   # 草鞋底
            box(skin, (s * 0.105, 0.07, 0.06), (0.105, 0.075, 0.21), bevel=0.03, bone=foot)            # 光脚
        else:
            box(shoe, (s * 0.105, 0.045, 0.045), (0.125, 0.09, 0.25), bevel=0.032, bone=foot)


def legs(pants="cloth_brown", r=0.068, x=0.10, top=0.86, wrap=None):
    """腿分两段：大腿（Leg.L/R）到膝 z=0.46，小腿 + 绑腿（Shin.L/R）到脚踝 z=0.08。"""
    bottom = 0.08
    knee = 0.46
    for s in (-1, 1):
        leg = _side_bone("Leg", s)
        shin = _side_bone("Shin", s)
        cyl(pants, (s * x, (knee - 0.006 + top) * 0.5, 0.0), r, top - knee + 0.006,
            segs=10, r_top=r * 1.08, bone=leg)
        cyl(pants, (s * x, (bottom + knee) * 0.5, 0.0), r * 0.95, knee - bottom,
            segs=10, r_top=r * 0.98, bone=shin)
        if wrap:
            for k in range(4):
                cyl(wrap, (s * x, 0.14 + k * 0.085, 0.0), r + 0.012, 0.045, segs=10, bone=shin)


def _skirt_follow_legs(o, y_bot, y_body_top, r_ref, weight=0.82):
    """长袍下摆随腿摆动（软蒙皮，避免走路时腿从袍面穿出来）：
    按顶点左右分给 Leg.L / Leg.R（x<0→L，x>0→R），越靠下摆权重越大、腰口为 0；
    侧面 x≈0 处权重渐到 0（留在 Hips），侧缝不会被撕开；单个顶点权重和恒为 1。"""
    hips = o.vertex_groups.get("Hips")
    leg_l = o.vertex_groups.new(name="Leg.L")
    leg_r = o.vertex_groups.new(name="Leg.R")
    span = max(1e-4, y_body_top - y_bot)
    for v in o.data.vertices:
        h = (v.co.z - y_bot) / span
        if h >= 0.98:
            continue
        fall = max(0.0, 1.0 - h / 0.95)
        side = min(1.0, abs(v.co.x) / (0.30 * r_ref))
        w = weight * fall * side
        if w <= 0.01:
            continue
        hips.add([v.index], 1.0 - w, "REPLACE")
        (leg_l if v.co.x < 0 else leg_r).add([v.index], w, "REPLACE")


def skirt(color, y_top=1.02, y_bot=0.07, top_r=0.205, bot_r=0.265, depth=0.78, trim=None):
    """长袍 / 短摆（下摆外扩的旋转体，前后压扁）。下摆下段随腿轻摆（见 _skirt_follow_legs）。"""
    body = lathe(color, 0, 0, [(bot_r * 0.97, y_bot), (bot_r, y_bot + 0.08), (top_r, y_top)],
                 segs=22, depth=depth, bone="Hips")
    _skirt_follow_legs(body, y_bot, y_top, bot_r)
    if trim:
        trim_obj = lathe(trim, 0, 0, [(bot_r * 0.97 + 0.012, y_bot), (bot_r * 0.97 + 0.012, y_bot + 0.055)],
                         segs=22, depth=depth, bone="Hips")
        _skirt_follow_legs(trim_obj, y_bot, y_bot + 0.055, bot_r)


def torso(color="cloth_blue", y0=0.96, y1=1.40, w=0.38, d=0.22, bevel=0.05):
    box(color, (0, (y0 + y1) * 0.5, 0.0), (w, y1 - y0, d), bevel=bevel, bone="Spine")


def belt(color="leather", y=1.02, w=0.40, d=0.25, buckle=None):
    box(color, (0, y, 0.0), (w, 0.07, d), bevel=0.025, bone="Hips")
    if buckle:
        box(buckle, (0, y, d * 0.5 + 0.004), (0.085, 0.085, 0.03), bevel=0.015, bone="Hips")


def arms(sleeve="cloth_blue", skin="skin", shoulder=1.34, length=0.44, x=0.215, out=0.02,
         thick=0.105, cuff=None, hand=True, hand_z=0.03):
    """手臂分两段：上臂（Arm.L/R）到肘 z=1.12，前臂 + 袖口 + 手（Forearm.L/R）往下。"""
    for s in (-1, 1):
        arm = _side_bone("Arm", s)
        forearm = _side_bone("Forearm", s)
        px = s * (x + out)
        upper = length * 0.5
        lower = length - upper
        box(sleeve, (px, shoulder - upper * 0.5, 0.0), (thick, upper + 0.012, thick + 0.02),
            bevel=0.04, roll=s * 5, bone=arm)
        box(sleeve, (px, shoulder - upper - (lower - 0.012) * 0.5, 0.0),
            (thick, lower + 0.012, thick + 0.02), bevel=0.04, roll=s * 5, bone=forearm)
        if cuff:
            box(cuff, (s * (x + out + 0.012), shoulder - length + 0.045, 0.0),
                (thick + 0.03, 0.075, thick + 0.05), bevel=0.02, roll=s * 5, bone=forearm)
        if hand:
            ball(skin, (s * (x + out + 0.018), shoulder - length - 0.025, hand_z),
                 (0.085, 0.095, 0.085), bone=forearm)


def head(y=1.55, skin="skin", eyes=True):
    cyl(skin, (0, y - 0.115, 0.0), 0.055, 0.13, segs=12, bone="Head")                   # 颈
    ball(skin, (0, y, 0.01), (0.215, 0.245, 0.225), segs=18, rings=12, bone="Head")     # 头
    for s in (-1, 1):
        ball(skin, (s * 0.108, y + 0.01, 0.0), (0.035, 0.07, 0.05), segs=10, rings=8, bone="Head")
        if eyes:
            ball("hair", (s * 0.048, y + 0.022, 0.123), (0.028, 0.032, 0.03), segs=10, rings=8, bone="Head")
    box(skin, (0, y - 0.012, 0.135), (0.03, 0.055, 0.04), bevel=0.012, bone="Head")     # 鼻


def hair_cap(y=1.55, color="hair", bun=True):
    ball(color, (0, y + 0.06, -0.02), (0.228, 0.19, 0.235), segs=18, rings=10, bone="Head")
    if bun:
        ball(color, (0, y + 0.19, -0.045), (0.095, 0.085, 0.095), segs=14, rings=8, bone="Head")
        cyl("wood_light", (0, y + 0.19, -0.045), 0.012, 0.14, segs=8, roll=90, bone="Head")   # 发簪


def cloth_turban(color="paper_warm", y=1.55, knot=True, tail=True):
    """布头巾：一圈头带 + 后结 + 垂带。"""
    cyl(color, (0, y + 0.095, -0.005), 0.122, 0.10, segs=18, r_top=0.104, bone="Head")
    if knot:
        ball(color, (0, y + 0.085, -0.125), (0.085, 0.08, 0.065), segs=12, rings=8, bone="Head")
    if tail:
        box(color, (0.03, y - 0.03, -0.125), (0.06, 0.22, 0.022), bevel=0.01, roll=10, bone="Head")


def gua_pi_cap(y=1.55, color="cloth_dark", bead="cloth_red"):
    """瓜皮帽：半球 + 帽檐 + 顶珠。"""
    ball(color, (0, y + 0.105, -0.005), (0.228, 0.15, 0.24), segs=18, rings=10, bone="Head")
    cyl(color, (0, y + 0.068, -0.005), 0.12, 0.05, segs=18, bone="Head")
    ball(bead, (0, y + 0.185, -0.005), (0.055, 0.055, 0.055), segs=12, rings=8, bone="Head")


def square_scarf_cap(y=1.55, color="cloth_dark"):
    """方巾帽（文人 / 说书人）：方块帽 + 后垂带。"""
    box(color, (0, y + 0.145, -0.012), (0.235, 0.13, 0.25), bevel=0.04, bone="Head")
    box(color, (0, y + 0.02, -0.135), (0.055, 0.26, 0.022), bevel=0.01, bone="Head")


def shoulder_pads(color="leather", y=1.36, w=0.16, d=0.27, x=0.235):
    for s in (-1, 1):
        box(color, (s * x, y, 0.0), (w, 0.08, d), bevel=0.03, roll=s * 8, bone="Spine")


def back_sword(center, length, width, roll, blade="metal", sheath="wood_dark",
               hilt_len=0.16, bone="Spine"):
    """背后斜背的剑 / 刀：鞘在外、刃或柄在上，roll 控制倾斜方向。"""
    cx, cy, cz = center
    rad = math.radians(roll)
    dx, dy = math.sin(rad), math.cos(rad)
    box(sheath, (cx, cy, cz), (width, length, 0.034), bevel=0.012, roll=roll, bone=bone)
    # 上端：护手 + 柄 + 柄首
    ux, uy = cx + dx * (length * 0.5 + 0.03), cy + dy * (length * 0.5 + 0.03)
    box("metal", (ux, uy, cz), (width + 0.12, 0.045, 0.05), bevel=0.012, roll=roll, bone=bone)
    hx, hy = ux + dx * (hilt_len * 0.5 + 0.03), uy + dy * (hilt_len * 0.5 + 0.03)
    box("wood_dark", (hx, hy, cz), (0.05, hilt_len, 0.045), bevel=0.012, roll=roll, bone=bone)
    bx, by = ux + dx * (hilt_len + 0.04), uy + dy * (hilt_len + 0.04)
    ball("metal", (bx, by, cz), (0.06, 0.06, 0.06), segs=12, rings=8, bone=bone)


# ════════════════════════════════════════════════════════════════════
#  客人 8 类
# ════════════════════════════════════════════════════════════════════

def build_guest_traveler():
    """普通旅人：蓝布长衫、米色头巾、背后小包袱。"""
    feet()
    legs("cloth_gray")
    skirt("cloth_blue", trim="paper_warm")
    torso("cloth_blue")
    box("paper_warm", (0, 1.355, 0.108), (0.17, 0.06, 0.045), bevel=0.018, bone="Spine")   # 交领
    belt("leather", buckle="metal")
    arms("cloth_blue", cuff="paper_warm")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("paper_warm")
    # 包袱卷背在背上
    box("paper_warm", (0, 1.26, -0.175), (0.36, 0.17, 0.14), bevel=0.06, bone="Spine")
    ball("cloth_blue", (0, 1.365, -0.175), (0.10, 0.09, 0.09), segs=12, rings=8, bone="Spine")
    for s in (-1, 1):
        box("cloth_blue", (s * 0.11, 1.32, -0.112), (0.045, 0.34, 0.035), bevel=0.01, roll=s * 12, bone="Spine")
    finish("char_guest_traveler")


def build_guest_scholar():
    """文人：青绿长衫、方巾帽、右手书卷。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_green", trim="paper_warm")
    torso("cloth_green")
    box("paper_warm", (0, 1.355, 0.108), (0.18, 0.06, 0.045), bevel=0.018, bone="Spine")
    belt("cloth_dark", buckle="paper_warm")
    arms("cloth_green", thick=0.125, cuff="paper_warm")
    head(1.55)
    hair_cap(1.55, bun=False)
    square_scarf_cap(1.55)
    # 书卷（右手前伸）
    box("paper_warm", (0.295, 0.97, 0.125), (0.045, 0.22, 0.16), bevel=0.01, roll=-8, bone="Forearm.R")
    box("wood_dark", (0.293, 0.97, 0.108), (0.052, 0.225, 0.02), bevel=0.006, roll=-8, bone="Forearm.R")
    box("paper_warm", (0.297, 0.97, 0.142), (0.038, 0.225, 0.02), bevel=0.006, roll=-8, bone="Forearm.R")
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
    box("cloth_red", (0, 1.648, -0.005), (0.225, 0.042, 0.232), bevel=0.015, bone="Head")   # 额带
    box("cloth_red", (0.05, 1.555, -0.13), (0.05, 0.20, 0.02), bevel=0.008, roll=14, bone="Head")  # 飘带
    back_sword((0.06, 1.32, -0.165), 0.64, 0.07, 24)
    finish("char_guest_swordsman")


def build_guest_merchant():
    """商贾：紫袍金带、圆肚、瓜皮帽、腰挂算盘 + 钱袋。"""
    feet()
    legs("cloth_gray", r=0.08, x=0.11)
    skirt("cloth_purple", y_bot=0.06, y_top=1.02, top_r=0.235, bot_r=0.315, depth=0.85,
          trim="cloth_yellow")
    torso("cloth_purple", w=0.45, d=0.29)
    box("cloth_yellow", (0, 1.372, 0.132), (0.19, 0.06, 0.045), bevel=0.018, bone="Spine")
    belt("cloth_yellow", y=1.02, w=0.50, d=0.36, buckle="cloth_red")
    arms("cloth_purple", thick=0.125, x=0.25, out=0.025, cuff="cloth_yellow")
    head(1.55)
    hair_cap(1.55, bun=False)
    gua_pi_cap(1.55, bead="cloth_yellow")
    # 算盘挂腰前
    box("wood_dark", (0, 0.92, 0.195), (0.27, 0.145, 0.035), bevel=0.012, bone="Hips")
    box("paper_warm", (0, 0.92, 0.21), (0.23, 0.105, 0.012), bevel=0.004, bone="Hips")
    box("wood_dark", (0, 0.955, 0.218), (0.24, 0.014, 0.012), bone="Hips")
    for i in range(5):
        for row in (0.905, 0.935):
            ball("wood_light", (-0.08 + i * 0.04, row, 0.222), (0.022, 0.028, 0.022), segs=8, rings=6, bone="Hips")
    # 钱袋（左手）
    ball("cloth_yellow", (-0.30, 0.88, 0.10), (0.13, 0.16, 0.12), segs=12, rings=8, bone="Forearm.L")
    cyl("cloth_red", (-0.30, 0.965, 0.10), 0.035, 0.045, segs=10, bone="Forearm.L")
    finish("char_guest_merchant")


def build_guest_official():
    """官差：深色官服 + 胸前补子、乌纱帽、腰挎短刀。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_dark", trim="cloth_blue")
    torso("cloth_dark")
    box("cloth_yellow", (0, 1.23, 0.122), (0.175, 0.175, 0.025), bevel=0.006, bone="Spine")   # 补子
    box("cloth_red", (0, 1.23, 0.138), (0.09, 0.09, 0.02), bevel=0.004, bone="Spine")
    belt("cloth_red", y=1.02, buckle="cloth_yellow")
    arms("cloth_dark", cuff="cloth_blue")
    head(1.55)
    hair_cap(1.55, bun=False)
    # 乌纱帽：帽身 + 帽檐 + 左右帽翅
    cyl("cloth_dark", (0, 1.705, -0.01), 0.122, 0.18, segs=18, r_top=0.112, bone="Head")
    cyl("cloth_dark", (0, 1.635, -0.005), 0.15, 0.045, segs=18, bone="Head")
    ball("cloth_dark", (0, 1.795, -0.01), (0.055, 0.045, 0.055), segs=12, rings=8, bone="Head")
    for s in (-1, 1):
        box("cloth_dark", (s * 0.24, 1.725, 0.0), (0.21, 0.045, 0.03), bevel=0.012, roll=s * 6, bone="Head")
    # 腰刀（左侧挎）
    rad = math.radians(-16)
    dx, dy = math.sin(rad), math.cos(rad)
    box("wood_dark", (-0.245, 0.74, 0.03), (0.055, 0.60, 0.085), bevel=0.015, roll=-16, bone="Hips")
    box("metal", (-0.245 + dx * 0.32, 0.74 + dy * 0.32, 0.03), (0.13, 0.04, 0.10), bevel=0.012, roll=-16, bone="Hips")
    box("wood_dark", (-0.245 + dx * 0.40, 0.74 + dy * 0.40, 0.03), (0.045, 0.15, 0.055), bevel=0.012, roll=-16, bone="Hips")
    finish("char_guest_official")


def build_guest_escort():
    """镖师：褐短打 + 皮甲肩甲、红头巾、背后大刀。"""
    feet()
    legs("cloth_brown", r=0.08, x=0.115, wrap="cloth_white")
    skirt("cloth_brown", y_top=1.00, y_bot=0.50, top_r=0.215, bot_r=0.26)
    torso("cloth_brown", w=0.46, d=0.26)
    box("leather", (0, 1.17, 0.0), (0.44, 0.36, 0.275), bevel=0.06, bone="Spine")   # 皮甲
    shoulder_pads("leather", y=1.36, w=0.17, d=0.285, x=0.245)
    belt("leather", y=1.02, w=0.48, d=0.30, buckle="metal")
    arms("cloth_brown", thick=0.12, x=0.25, cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_red")
    box("hair", (0, 1.452, 0.118), (0.10, 0.055, 0.04), bevel=0.02, bone="Head")   # 短须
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
    # 补丁 + 破布条（贴在袍身上，随 Hips）
    box("cloth_brown", (-0.09, 0.70, 0.158), (0.11, 0.10, 0.02), bevel=0.008, roll=12, bone="Hips")
    box("paper_warm", (0.07, 0.50, 0.168), (0.09, 0.09, 0.02), bevel=0.008, roll=-10, bone="Hips")
    box("cloth_brown", (0.07, 1.14, 0.108), (0.09, 0.09, 0.02), bevel=0.008, roll=15, bone="Spine")
    box("cloth_gray", (-0.10, 0.24, 0.14), (0.09, 0.18, 0.025), bevel=0.01, roll=8, bone="Hips")
    box("cloth_gray", (0.12, 0.26, 0.12), (0.08, 0.15, 0.025), bevel=0.01, roll=-10, bone="Hips")
    head(1.48, skin="skin_tan")
    # 乱发
    ball("hair", (0, 1.535, -0.02), (0.238, 0.185, 0.24), segs=16, rings=10, bone="Head")
    ball("hair", (-0.075, 1.645, -0.045), (0.10, 0.085, 0.10), segs=10, rings=8, bone="Head")
    ball("hair", (0.085, 1.63, -0.03), (0.09, 0.08, 0.09), segs=10, rings=8, bone="Head")
    ball("hair", (0.02, 1.675, -0.06), (0.08, 0.075, 0.08), segs=10, rings=8, bone="Head")
    box("hair", (0, 1.425, 0.108), (0.10, 0.06, 0.04), bevel=0.02, bone="Head")   # 胡子
    # 竹杖（右手）
    cyl("wood_light", (0.30, 0.67, 0.06), 0.022, 1.32, segs=8, bone="Forearm.R")
    for k in range(3):
        cyl("wood_mid", (0.30, 0.28 + k * 0.40, 0.06), 0.026, 0.025, segs=8, bone="Forearm.R")
    # 破碗（左手）
    cyl("ceramic", (-0.255, 0.925, 0.11), 0.055, 0.075, segs=14, r_top=0.085, bone="Forearm.L")
    cyl("wood_dark", (-0.255, 0.966, 0.11), 0.075, 0.012, segs=14, bone="Forearm.L")
    finish("char_guest_beggar")


def build_guest_spy():
    """密探：深色夜行衣、蒙面、斗笠、腰间飞镖袋。"""
    feet()
    legs("cloth_dark", r=0.065, wrap="leather")
    skirt("cloth_dark", y_top=1.00, y_bot=0.48, top_r=0.20, bot_r=0.245)
    torso("cloth_dark")
    belt("cloth_red", y=1.02, w=0.41, d=0.26)
    box("leather", (0.215, 0.91, 0.07), (0.09, 0.13, 0.07), bevel=0.02, bone="Hips")   # 飞镖袋
    arms("cloth_dark", cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    # 蒙面（包住下半脸）
    box("cloth_dark", (0, 1.50, 0.092), (0.208, 0.115, 0.10), bevel=0.035, bone="Head")
    # 头巾 + 斗笠
    cyl("cloth_dark", (0, 1.66, -0.005), 0.124, 0.13, segs=18, r_top=0.102, bone="Head")
    cyl("wood_light", (0, 1.785, 0.0), 0.33, 0.18, segs=24, r_top=0.022, bone="Head")
    cyl("wood_dark", (0, 1.885, 0.0), 0.035, 0.035, segs=10, bone="Head")
    for s in (-1, 1):
        box("cloth_dark", (s * 0.105, 1.56, 0.028), (0.012, 0.28, 0.012), bevel=0.003, roll=s * 6, bone="Head")  # 系带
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
    ball("cloth_dark", (0, 1.675, -0.01), (0.222, 0.125, 0.232), segs=16, rings=8, bone="Head")
    cyl("cloth_dark", (0, 1.635, -0.005), 0.12, 0.045, segs=18, bone="Head")
    ball("cloth_red", (0, 1.74, -0.01), (0.05, 0.05, 0.05), segs=10, rings=8, bone="Head")
    # 白毛巾搭左肩（随躯干）
    box("cloth_white", (-0.17, 1.388, 0.02), (0.075, 0.05, 0.24), bevel=0.015, bone="Spine")
    box("cloth_white", (-0.17, 1.275, 0.115), (0.075, 0.22, 0.035), bevel=0.012, bone="Spine")
    box("cloth_white", (-0.17, 1.275, -0.11), (0.075, 0.22, 0.035), bevel=0.012, bone="Spine")
    # 托盘 + 碗 + 茶壶（右手）
    cyl("wood_light", (0.285, 1.005, 0.10), 0.15, 0.028, segs=22, bone="Forearm.R")
    cyl("wood_dark", (0.285, 1.02, 0.10), 0.152, 0.014, segs=22, bone="Forearm.R")
    cyl("ceramic", (0.245, 1.052, 0.09), 0.05, 0.048, segs=12, r_top=0.07, bone="Forearm.R")
    ball("ceramic", (0.33, 1.075, 0.12), (0.08, 0.08, 0.08), segs=12, rings=8, bone="Forearm.R")
    cyl("ceramic", (0.33, 1.125, 0.12), 0.018, 0.035, segs=10, bone="Forearm.R")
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
    box("paper_warm", (0, 0.96, 0.178), (0.42, 0.64, 0.035), bevel=0.02, bone="Spine")
    for s in (-1, 1):
        box("paper_warm", (s * 0.135, 1.36, 0.155), (0.05, 0.19, 0.03), bevel=0.012, roll=s * 8, bone="Spine")
    head(1.55)
    hair_cap(1.55, bun=False)
    cyl("cloth_white", (0, 1.705, -0.005), 0.118, 0.17, segs=18, r_top=0.142, bone="Head")
    cyl("cloth_white", (0, 1.632, -0.005), 0.124, 0.05, segs=18, bone="Head")
    # 大勺（右手握柄末端，勺头前倾 55° 探向灶台；前臂一弯正好探到锅上）
    cyl("wood_dark", (0.30, 0.988, 0.183), 0.02, 0.35, segs=10, pitch=55, bone="Forearm.R")
    ball("metal", (0.30, 1.10, 0.345), (0.11, 0.085, 0.11), segs=14, rings=8, bone="Forearm.R")
    finish("char_staff_cook")


def build_staff_steward():
    """掌柜：暗色长衫 + 蓝马甲、瓜皮帽、右手账本、腰间钥匙。"""
    feet()
    legs("cloth_dark")
    skirt("wood_dark", trim="cloth_blue")
    torso("wood_dark", w=0.40, d=0.23)
    box("cloth_blue", (0, 1.135, 0.0), (0.42, 0.37, 0.255), bevel=0.05, bone="Spine")   # 马甲
    box("paper_warm", (0, 1.345, 0.108), (0.15, 0.05, 0.04), bevel=0.016, bone="Spine")
    belt("leather", y=1.02, w=0.42, d=0.26, buckle="metal")
    arms("wood_dark", thick=0.11, cuff="cloth_blue")
    head(1.55)
    hair_cap(1.55, bun=False)
    gua_pi_cap(1.55, bead="cloth_red")
    box("hair", (0, 1.468, 0.118), (0.105, 0.028, 0.03), bevel=0.012, bone="Head")   # 八字胡
    # 账本（右手）
    box("paper_warm", (0.29, 0.965, 0.12), (0.045, 0.21, 0.16), bevel=0.01, roll=-8, bone="Forearm.R")
    box("wood_dark", (0.285, 0.965, 0.104), (0.052, 0.215, 0.02), bevel=0.006, roll=-8, bone="Forearm.R")
    # 钥匙串
    ball("metal", (0.165, 0.955, 0.152), (0.04, 0.085, 0.032), segs=10, rings=6, bone="Hips")
    finish("char_staff_steward")


def build_staff_storyteller():
    """说书人：蓝布长衫、方巾帽、右手展开折扇。"""
    feet()
    legs("cloth_dark")
    skirt("cloth_blue", trim="cloth_white")
    torso("cloth_blue")
    box("cloth_white", (0, 1.355, 0.108), (0.17, 0.06, 0.045), bevel=0.018, bone="Spine")
    belt("leather", buckle="metal")
    arms("cloth_blue", thick=0.12, cuff="cloth_white")
    head(1.55)
    hair_cap(1.55, bun=False)
    square_scarf_cap(1.55)
    # 折扇（展开，右手）
    box("paper_warm", (0.29, 1.05, 0.10), (0.30, 0.17, 0.016), bevel=0.004, roll=-38, bone="Forearm.R")
    box("wood_dark", (0.29, 0.985, 0.09), (0.022, 0.22, 0.02), bevel=0.006, roll=-38, bone="Forearm.R")
    for s in (-1, 1):
        box("wood_dark", (0.29 + s * 0.09, 1.09, 0.095), (0.015, 0.15, 0.018), bevel=0.004, roll=-38, bone="Forearm.R")
    finish("char_staff_storyteller")


def build_staff_guard():
    """护院：褐短打 + 皮甲、深色头巾、络腮胡、右手长棍。"""
    feet()
    legs("cloth_dark", r=0.082, x=0.115, wrap="cloth_white")
    skirt("cloth_brown", y_top=1.00, y_bot=0.50, top_r=0.215, bot_r=0.26)
    torso("cloth_brown", w=0.46, d=0.27)
    box("leather", (0, 1.16, 0.0), (0.44, 0.38, 0.285), bevel=0.06, bone="Spine")
    shoulder_pads("leather", y=1.36, w=0.17, d=0.29, x=0.245)
    belt("leather", y=1.02, w=0.48, d=0.31, buckle="metal")
    arms("cloth_brown", thick=0.125, x=0.25, cuff="leather")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_dark", tail=True)
    box("cloth_red", (0, 1.63, -0.012), (0.235, 0.035, 0.245), bevel=0.012, bone="Head")   # 红抹额
    box("hair", (0, 1.448, 0.112), (0.14, 0.085, 0.05), bevel=0.025, bone="Head")         # 络腮胡
    # 长棍（右手竖立）
    cyl("wood_dark", (0.31, 0.87, 0.03), 0.028, 1.74, segs=10, bone="Forearm.R")
    cyl("metal", (0.31, 1.715, 0.03), 0.033, 0.055, segs=10, bone="Forearm.R")
    cyl("metal", (0.31, 0.035, 0.03), 0.033, 0.06, segs=10, bone="Forearm.R")
    finish("char_staff_guard")


def build_worker():
    """工人（杂役/工匠）：土黄短打、灰裤绑腿、肩搭汗巾、右手锤子。"""
    feet()
    legs("cloth_gray", r=0.07, x=0.105, wrap="cloth_brown")
    skirt("cloth_yellow", y_top=0.99, y_bot=0.50, top_r=0.20, bot_r=0.25)
    torso("cloth_yellow", w=0.40, d=0.225)
    box("cloth_brown", (0, 1.35, 0.0), (0.30, 0.075, 0.245), bevel=0.025, bone="Spine")   # 汗巾围肩
    box("cloth_brown", (0.125, 1.255, 0.118), (0.07, 0.17, 0.035), bevel=0.015, bone="Spine")
    belt("leather", y=1.00, w=0.42, d=0.26, buckle="metal")
    arms("cloth_yellow", thick=0.105, cuff="cloth_brown")
    head(1.55)
    hair_cap(1.55, bun=False)
    cloth_turban("cloth_brown", y=1.545)
    # 锤子（右手）
    cyl("wood_dark", (0.30, 0.99, 0.09), 0.022, 0.40, segs=10, bone="Forearm.R")
    box("metal", (0.30, 1.17, 0.09), (0.19, 0.085, 0.085), bevel=0.018, bone="Forearm.R")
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

    # 1) 导出 FBX（骨架 + 网格 + Walk/Idle 两个动作）
    # 每件 FBX 里骨架对象都叫 Rig（导出时临时改名，避免 Blender 自动加 .001 造成 Unity 绑定路径不一致）
    for i, arm in enumerate(MODELS):
        arm.name = f"__rig_{i}"
    for arm in MODELS:
        mesh = arm.children[0]
        prev_name = arm.name
        arm.name = "Rig"
        bpy.ops.object.select_all(action="DESELECT")
        arm.select_set(True)
        mesh.select_set(True)
        bpy.context.view_layer.objects.active = arm
        path = os.path.join(OUT_DIR, mesh.name + ".fbx")
        bpy.ops.export_scene.fbx(
            filepath=path,
            use_selection=True,
            axis_forward="-Z",
            axis_up="Y",
            global_scale=1.0,
            apply_scale_options="FBX_SCALE_UNITS",
            bake_space_transform=False,
            object_types={"ARMATURE", "MESH"},
            mesh_smooth_type="FACE",
            use_mesh_modifiers=True,
            path_mode="AUTO",
            embed_textures=False,
            add_leaf_bones=False,
            use_armature_deform_only=True,
            bake_anim=True,
            bake_anim_use_all_actions=False,
            bake_anim_use_nla_strips=True,
            bake_anim_use_all_bones=True,
            bake_anim_force_startend_keying=True,
            bake_anim_simplify_factor=0.0,
        )
        arm.name = prev_name
        dims = mesh.dimensions
        print(f"[fbx] {mesh.name}: {len(mesh.data.vertices)}v {len(mesh.data.polygons)}f dims={dims.x:.2f}x{dims.y:.2f}x{dims.z:.2f} bones={len(arm.data.bones)}")

    # 2) 摆成 7×2 展示阵列（移动骨架，网格跟随）
    cols = 7
    spacing_x, spacing_y = 1.15, 2.30
    for i, arm in enumerate(MODELS):
        col, row = i % cols, i // cols
        arm.location = ((col - (cols - 1) * 0.5) * spacing_x, (row - 0.5) * spacing_y, 0.0)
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
