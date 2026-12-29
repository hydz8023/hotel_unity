#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""把 InnShellLayout 的零件表烘焙成环境预制体里的静态对象（不需要按 Play）。

为什么要有这个脚本：
- 建筑原来靠 `InnShell` 在运行时生成，打开预制体是空的，不按 Play 什么都看不见；
- 烘焙后 150+ 个方块直接写进 `Assets/Prefabs/Environments/InnEnvironment_Default.prefab`，
  打开预制体就能看到整体比例；运行时由 `InnEnvironmentManager` 进入游戏后实例化；
- 运行时仍保留 `InnShell`，但只在**扩建**（gridSize 变化）时重建 —— 静态摆好的墙
  不会跟着 5×5 → 9×9 自己外扩，这一步必须留。

用法：
    python Tools/bake_inn_shell_environment.py                 # 烘焙 Default + Tongfu（基准 9×9 大堂 / 9×9 二楼 / 5×5 后院）
    python Tools/bake_inn_shell_environment.py --prefab Tongfu # 只烘焙同福客栈环境预制体
    python Tools/bake_inn_shell_environment.py --check         # 只核对预制体，不写
    python Tools/bake_inn_shell_environment.py --preview       # 顺带重画 Tools/inn_shell_preview.svg

零件表来自 `Tools/InnShellDump`（把 `Assets/script/InnShellLayout.cs` 编译进控制台程序跑一遍），
所以预制体、预览、运行时三处永远是同一份几何。
"""

import argparse
import hashlib
import json
import math
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ENV_DIR = os.path.join(ROOT, "Assets", "Prefabs", "Environments")
DEFAULT_PREFAB = os.path.join(ENV_DIR, "InnEnvironment_Default.prefab")
TONGFU_PREFAB = os.path.join(ENV_DIR, "InnEnvironment_Tongfu.prefab")
TIME_SHELL_SCRIPT = os.path.join(ROOT, "Assets", "script", "InnShell.cs.meta")
DUMP_PROJECT = os.path.join(ROOT, "Tools", "InnShellDump")

# 环境预制体 → 风格号（与 InnEnvironmentCatalog.Entry.style / InnShell.layoutStyle 一致）
PREFAB_SPECS = [
    ("Default", DEFAULT_PREFAB, 0),
    ("Tongfu", TONGFU_PREFAB, 1),
]

# 三区基准尺寸（与 InnZoneManager.Default*Size 一致）
HALL_SIZE = (9, 9)
SECOND_SIZE = (9, 9)
COURT_SIZE = (5, 5)
MATERIAL_DIR = os.path.join(ROOT, "Assets", "Materials")
FONT_META = os.path.join(ROOT, "Assets", "Resources", "Fonts", "NotoSansCJKsc-Regular.otf.meta")

INN_SHELL_NAME = "InnEnvironment"
SHELL_ROOT_NAME = "Shell"

BUILTIN_GUID = "0000000000000000e000000000000000"
CUBE_MESH = "{fileID: 10202, guid: %s, type: 0}" % BUILTIN_GUID
TEXT_SCRIPT = "{fileID: 11500000, guid: 5f7201a12d95ffc409449d95f23cf332, type: 3}"  # UnityEngine.UI.Text
IGNORE_RAYCAST_LAYER = 2
ID_BASE = 1860000000            # 烘焙对象的 fileID 起点，避开场景里已有的 1.8e9 段


# ── 小工具 ────────────────────────────────────────────────
def num(v):
    """Unity 喜欢短一点的浮点：去掉尾随 0，不写 -0。"""
    s = ("%.6f" % v).rstrip("0").rstrip(".")
    return "0" if s in ("", "-0") else s


def vec3(x, y, z):
    return "{x: %s, y: %s, z: %s}" % (num(x), num(y), num(z))


def quat(rx, ry, rz):
    """Unity 的 Euler(x,y,z) 等价于先绕 Z、再绕 X、最后绕 Y：q = qy * qx * qz。"""
    def axis(ax, ay, az, deg):
        h = math.radians(deg) * 0.5
        s = math.sin(h)
        return (ax * s, ay * s, az * s, math.cos(h))

    def mul(a, b):
        ax, ay, az, aw = a
        bx, by, bz, bw = b
        return (
            aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz,
        )

    return mul(mul(axis(0, 1, 0, ry), axis(1, 0, 0, rx)), axis(0, 0, 1, rz))


def quat_str(rx, ry, rz):
    x, y, z, w = quat(rx, ry, rz)
    return "{x: %s, y: %s, z: %s, w: %s}" % (num(x), num(y), num(z), num(w))


def yaml_str(text):
    """Unity 把非 ASCII 写成 \\uXXXX 转义。"""
    return json.dumps(text, ensure_ascii=True)


def guid_of(meta_path):
    with open(meta_path, encoding="utf-8") as handle:
        m = re.search(r"^guid: (\w+)$", handle.read(), re.M)
    if not m:
        raise SystemExit("[错误] %s 里没有 guid" % meta_path)
    return m.group(1)


# ── 场景读写 ──────────────────────────────────────────────
BLOCK_RE = re.compile(r"(?m)^--- !u!(\d+) &(\d+)$")


class Scene:
    """按 `--- !u!<class> &<id>` 切块，保留原始文本，只做增删。"""

    def __init__(self, text):
        self.header = text[: BLOCK_RE.search(text).start()]
        self.order = []
        self.blocks = {}
        for m in BLOCK_RE.finditer(text):
            start = m.start()
            end = text.find("\n--- !u!", m.end())
            end = len(text) if end < 0 else end + 1
            cls, fid = int(m.group(1)), int(m.group(2))
            self.order.append(fid)
            self.blocks[fid] = (cls, text[start:end])

    def body(self, fid):
        return self.blocks[fid][1]

    def find_first(self, cls):
        for fid in self.order:
            if self.blocks[fid][0] == cls:
                return fid
        return None

    def go_named(self, name):
        for fid in self.order:
            if self.blocks[fid][0] == 1 and re.search(r"^  m_Name: %s$" % re.escape(name),
                                                      self.body(fid), re.M):
                return fid
        return None

    def components(self, go_id):
        return [int(x) for x in re.findall(r"component: \{fileID: (\d+)\}",
                                           self.body(go_id))]

    def transform_of(self, go_id):
        for cid in self.components(go_id):
            if cid in self.blocks and self.blocks[cid][0] == 4:
                return cid
        return None

    def children(self, tr_id):
        m = re.search(r"  m_Children:\n((?:  - \{fileID: \d+\}\n)+)", self.body(tr_id))
        return [int(x) for x in re.findall(r"fileID: (\d+)", m.group(1))] if m else []

    def go_of(self, tr_id):
        m = re.search(r"m_GameObject: \{fileID: (\d+)\}", self.body(tr_id))
        return int(m.group(1)) if m else None

    def set_children(self, tr_id, children):
        text = self.body(tr_id)
        if children:
            line = "  m_Children:\n" + "".join("  - {fileID: %d}\n" % c for c in children)
        else:
            line = "  m_Children: []\n"
        new = re.sub(r"  m_Children:( \[\])?\n(?:  - \{fileID: \d+\}\n)*", line, text, count=1)
        self.blocks[tr_id] = (self.blocks[tr_id][0], new)

    def drop(self, fids):
        keep = [f for f in self.order if f not in fids]
        for fid in fids:
            self.blocks.pop(fid, None)
        self.order = keep

    def subtree(self, tr_id):
        """一个 Transform 及其所有后代（Transform + GameObject + 组件）的 fileID。"""
        out = set()
        stack = [tr_id]
        while stack:
            tr = stack.pop()
            if tr in out or tr not in self.blocks:
                continue
            out.add(tr)
            go = self.go_of(tr)
            if go:
                out.add(go)
                out.update(self.components(go))
            stack.extend(self.children(tr))
        return out

    def text(self):
        parts = [self.header]
        for fid in self.order:
            parts.append(self.blocks[fid][1])
        return "".join(parts)


# ── 零件 → YAML ──────────────────────────────────────────
class Ids:
    def __init__(self, start, used):
        self.value = start
        self.used = set(used)

    def next(self):
        while self.value in self.used:
            self.value += 1
        self.used.add(self.value)
        out = self.value
        self.value += 1
        return out


def go_block(go, name, layer, component_ids):
    comps = "".join("  - component: {fileID: %d}\n" % c for c in component_ids)
    return (
        "--- !u!1 &%d\n"
        "GameObject:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  serializedVersion: 6\n"
        "  m_Component:\n"
        "%s"
        "  m_Layer: %d\n"
        "  m_Name: %s\n"
        "  m_TagString: Untagged\n"
        "  m_Icon: {fileID: 0}\n"
        "  m_NavMeshLayer: 0\n"
        "  m_StaticEditorFlags: 0\n"
        "  m_IsActive: 1\n"
    ) % (go, comps, layer, name)


def transform_block(tr, go, pos, rot, scale, children, father, euler):
    kids = ("".join("  - {fileID: %d}\n" % c for c in children)) if children else " []\n"
    head = "  m_Children:\n" if children else "  m_Children:"
    return (
        "--- !u!4 &%d\n"
        "Transform:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  serializedVersion: 2\n"
        "  m_LocalRotation: %s\n"
        "  m_LocalPosition: %s\n"
        "  m_LocalScale: %s\n"
        "  m_ConstrainProportionsScale: 0\n"
        "%s%s"
        "  m_Father: {fileID: %d}\n"
        "  m_LocalEulerAnglesHint: %s\n"
    ) % (tr, go, rot, pos, scale, head, kids, father, euler)


def rect_transform_block(tr, go, pos, rot, scale, children, father, euler,
                         anchor_min, anchor_max, size_delta):
    kids = ("".join("  - {fileID: %d}\n" % c for c in children)) if children else " []\n"
    head = "  m_Children:\n" if children else "  m_Children:"
    return (
        "--- !u!224 &%d\n"
        "RectTransform:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_LocalRotation: %s\n"
        "  m_LocalPosition: %s\n"
        "  m_LocalScale: %s\n"
        "  m_ConstrainProportionsScale: 0\n"
        "%s%s"
        "  m_Father: {fileID: %d}\n"
        "  m_LocalEulerAnglesHint: %s\n"
        "  m_AnchorMin: {x: %s, y: %s}\n"
        "  m_AnchorMax: {x: %s, y: %s}\n"
        "  m_AnchoredPosition: {x: 0, y: 0}\n"
        "  m_SizeDelta: {x: %s, y: %s}\n"
        "  m_Pivot: {x: 0.5, y: 0.5}\n"
    ) % (tr, go, rot, pos, scale, head, kids, father, euler,
         anchor_min[0], anchor_min[1], anchor_max[0], anchor_max[1],
         num(size_delta[0]), num(size_delta[1]))


def mesh_filter_block(mf, go):
    return (
        "--- !u!33 &%d\n"
        "MeshFilter:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_Mesh: %s\n"
    ) % (mf, go, CUBE_MESH)


def mesh_renderer_block(mr, go, material_guid, cast_shadow):
    return (
        "--- !u!23 &%d\n"
        "MeshRenderer:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_Enabled: 1\n"
        "  m_CastShadows: %d\n"
        "  m_ReceiveShadows: 1\n"
        "  m_DynamicOccludee: 1\n"
        "  m_StaticShadowCaster: 0\n"
        "  m_MotionVectors: 1\n"
        "  m_LightProbeUsage: 1\n"
        "  m_ReflectionProbeUsage: 1\n"
        "  m_RayTracingMode: 2\n"
        "  m_RayTraceProcedural: 0\n"
        "  m_RenderingLayerMask: 1\n"
        "  m_RendererPriority: 0\n"
        "  m_Materials:\n"
        "  - {fileID: 2100000, guid: %s, type: 2}\n"
        "  m_StaticBatchInfo:\n"
        "    firstSubMesh: 0\n"
        "    subMeshCount: 0\n"
        "  m_StaticBatchRoot: {fileID: 0}\n"
        "  m_ProbeAnchor: {fileID: 0}\n"
        "  m_LightProbeVolumeOverride: {fileID: 0}\n"
        "  m_ScaleInLightmap: 1\n"
        "  m_ReceiveGI: 1\n"
        "  m_PreserveUVs: 0\n"
        "  m_IgnoreNormalsForChartDetection: 0\n"
        "  m_ImportantGI: 0\n"
        "  m_StitchLightmapSeams: 1\n"
        "  m_SelectedEditorRenderState: 3\n"
        "  m_MinimumChartSize: 4\n"
        "  m_AutoUVMaxDistance: 0.5\n"
        "  m_AutoUVMaxAngle: 89\n"
        "  m_LightmapParameters: {fileID: 0}\n"
        "  m_SortingLayerID: 0\n"
        "  m_SortingLayer: 0\n"
        "  m_SortingOrder: 0\n"
        "  m_AdditionalVertexStreams: {fileID: 0}\n"
    ) % (mr, go, cast_shadow, material_guid)


def canvas_block(cid, go):
    return (
        "--- !u!223 &%d\n"
        "Canvas:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_Enabled: 1\n"
        "  serializedVersion: 3\n"
        "  m_RenderMode: 2\n"
        "  m_Camera: {fileID: 0}\n"
        "  m_PlaneDistance: 100\n"
        "  m_PixelPerfect: 0\n"
        "  m_ReceivesEvents: 0\n"
        "  m_OverrideSorting: 1\n"
        "  m_OverridePixelPerfect: 0\n"
        "  m_SortingBucketNormalizedSize: 0\n"
        "  m_VertexColorAlwaysGammaSpace: 0\n"
        "  m_AdditionalShaderChannelsFlag: 25\n"
        "  m_UpdateRectTransformForStandalone: 0\n"
        "  m_SortingLayerID: 0\n"
        "  m_SortingOrder: 30\n"
        "  m_TargetDisplay: 0\n"
    ) % (cid, go)


def canvas_renderer_block(cid, go):
    return (
        "--- !u!222 &%d\n"
        "CanvasRenderer:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_CullTransparentMesh: 1\n"
    ) % (cid, go)


def text_block(cid, go, font_guid, text, font_size):
    return (
        "--- !u!114 &%d\n"
        "MonoBehaviour:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_Enabled: 1\n"
        "  m_EditorHideFlags: 0\n"
        "  m_Script: %s\n"
        "  m_Name: \n"
        "  m_EditorClassIdentifier: \n"
        "  m_Material: {fileID: 0}\n"
        "  m_Color: {r: 0.93, g: 0.79, b: 0.44, a: 1}\n"
        "  m_RaycastTarget: 0\n"
        "  m_RaycastPadding: {x: 0, y: 0, z: 0, w: 0}\n"
        "  m_Maskable: 1\n"
        "  m_OnCullStateChanged:\n"
        "    m_PersistentCalls:\n"
        "      m_Calls: []\n"
        "  m_FontData:\n"
        "    m_Font: {fileID: 12800000, guid: %s, type: 3}\n"
        "    m_FontSize: %d\n"
        "    m_FontStyle: 0\n"
        "    m_BestFit: 0\n"
        "    m_MinSize: 10\n"
        "    m_MaxSize: %d\n"
        "    m_Alignment: 4\n"
        "    m_AlignByGeometry: 0\n"
        "    m_RichText: 0\n"
        "    m_HorizontalOverflow: 1\n"
        "    m_VerticalOverflow: 1\n"
        "    m_LineSpacing: 1\n"
        "  m_Text: %s\n"
    ) % (cid, go, TEXT_SCRIPT, font_guid, font_size, font_size, yaml_str(text))


def light_block(cid, go, color, intensity, light_range):
    return (
        "--- !u!108 &%d\n"
        "Light:\n"
        "  m_ObjectHideFlags: 0\n"
        "  m_CorrespondingSourceObject: {fileID: 0}\n"
        "  m_PrefabInstance: {fileID: 0}\n"
        "  m_PrefabAsset: {fileID: 0}\n"
        "  m_GameObject: {fileID: %d}\n"
        "  m_Enabled: 1\n"
        "  serializedVersion: 10\n"
        "  m_Type: 2\n"
        "  m_Shape: 0\n"
        "  m_Color: {r: %s, g: %s, b: %s, a: 1}\n"
        "  m_Intensity: %s\n"
        "  m_Range: %s\n"
        "  m_SpotAngle: 30\n"
        "  m_InnerSpotAngle: 21.80208\n"
        "  m_CookieSize: 10\n"
        "  m_Shadows:\n"
        "    m_Type: 0\n"
        "    m_Resolution: -1\n"
        "    m_CustomResolution: -1\n"
        "    m_Strength: 1\n"
        "    m_Bias: 0.05\n"
        "    m_NormalBias: 0.4\n"
        "    m_NearPlane: 0.2\n"
        "    m_CullingMatrixOverride:\n"
        "      e00: 1\n"
        "      e01: 0\n"
        "      e02: 0\n"
        "      e03: 0\n"
        "      e10: 0\n"
        "      e11: 1\n"
        "      e12: 0\n"
        "      e13: 0\n"
        "      e20: 0\n"
        "      e21: 0\n"
        "      e22: 1\n"
        "      e23: 0\n"
        "      e30: 0\n"
        "      e31: 0\n"
        "      e32: 0\n"
        "      e33: 1\n"
        "    m_UseCullingMatrixOverride: 0\n"
        "  m_Cookie: {fileID: 0}\n"
        "  m_DrawHalo: 0\n"
        "  m_Flare: {fileID: 0}\n"
        "  m_RenderMode: 0\n"
        "  m_CullingMask:\n"
        "    serializedVersion: 2\n"
        "    m_Bits: 4294967295\n"
        "  m_RenderingLayerMask: 1\n"
        "  m_Lightmapping: 4\n"
        "  m_LightShadowCasterMode: 0\n"
        "  m_AreaSize: {x: 1, y: 1}\n"
        "  m_BounceIntensity: 1\n"
        "  m_ColorTemperature: 6570\n"
        "  m_UseColorTemperature: 0\n"
        "  m_BoundingSphereOverride: {x: 0, y: 0, z: 0, w: 0}\n"
        "  m_UseBoundingSphereOverride: 0\n"
        "  m_UseViewFrustumForShadowCasterCull: 1\n"
        "  m_ShadowRadius: 0\n"
        "  m_ShadowAngle: 0\n"
    ) % (cid, go, num(color[0]), num(color[1]), num(color[2]), num(intensity), num(light_range))


# ── 主流程 ────────────────────────────────────────────────
def run_dump(grid, style):
    """调 Tools/InnShellDump 拿零件表；Unity 打不开时也能烘焙。"""
    out = os.path.join(os.environ.get("TEMP", "/tmp"), "inn_shell_bake.json")
    cmd = ["dotnet", "run", "--project", DUMP_PROJECT, "--",
           str(grid[0]), str(grid[1]), out,
           str(SECOND_SIZE[0]), str(SECOND_SIZE[1]),
           str(COURT_SIZE[0]), str(COURT_SIZE[1]), str(style)]
    proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True)
    if proc.returncode != 0:
        raise SystemExit("[错误] 导出零件表失败：\n%s\n%s" % (proc.stdout, proc.stderr))
    with open(out, encoding="utf-8") as handle:
        return json.load(handle)


def load_materials():
    table = {}
    for dirpath, _, files in os.walk(MATERIAL_DIR):
        for fn in files:
            if fn.endswith(".mat.meta"):
                key = fn[:-len(".mat.meta")]
                table[key] = guid_of(os.path.join(dirpath, fn))
    return table


ZONE_ROOT_SPECS = [
    ("SecondFloor", 1, (0.0, 3.2, 0.0)),     # 与 InnZoneManager.DefaultSecondFloorOrigin 一致
    ("Courtyard", 2, (-2.0, 0.0, 7.87)),     # 与 InnZoneManager.DefaultCourtyardOrigin 一致（贴大堂背墙、院门对齐）
]


def is_lantern_body(name):
    """灯笼本体（红框）：大厅叫 lantern_gate_*_body，分区叫 lantern2_*_body，按包含判定。"""
    return bool(name) and name.endswith("_body") and "lantern" in name


def child_named(scene, parent_tr, name):
    for child in scene.children(parent_tr):
        go = scene.go_of(child)
        if go is not None and re.search(r"^  m_Name: %s$" % re.escape(name),
                                        scene.body(go), re.M):
            return child
    return None


def rewrite_shell_body(body, fid, go, zone_index, grid, cell, style):
    """改写一份 InnShell 组件块：换 fileID / 所属 GO，写入分区号、风格号与烘焙尺寸。"""
    body = re.sub(r"^--- !u!114 &\d+", "--- !u!114 &%d" % fid, body, count=1, flags=re.M)
    body = re.sub(r"  m_GameObject: \{fileID: \d+\}",
                  "  m_GameObject: {fileID: %d}" % go, body, count=1)
    body = re.sub(r"  zoneIndex: -?\d+\n", "", body)
    body = re.sub(r"  layoutStyle: -?\d+\n", "", body)
    body = re.sub(r"  bakedSize: \{x: \d+, y: \d+\}\n", "", body)
    body = re.sub(r"  bakedCell: [\d.]+\n", "", body)
    body = body.replace(
        "  castShadows:",
        "  zoneIndex: %d\n  layoutStyle: %d\n  bakedSize: {x: %d, y: %d}\n  bakedCell: %s\n  castShadows:"
        % (zone_index, style, grid[0], grid[1], num(cell)),
        1,
    )
    return body


def append_chunks(scene, chunks):
    for chunk in chunks:
        match = BLOCK_RE.match(chunk)
        fid, cls = int(match.group(2)), int(match.group(1))
        scene.order.append(fid)
        scene.blocks[fid] = (cls, chunk)


def drop_children_named(scene, parent_tr, names):
    """删掉 parent 下指定名字的子对象整棵子树，返回删掉的对象数。"""
    doomed = set()
    for name in names:
        tr = child_named(scene, parent_tr, name)
        if tr is not None:
            doomed |= scene.subtree(tr)
    scene.drop(doomed)
    return len(doomed)


def build_blocks(parts, shell_tr, ids, materials, font_guid):
    child_transforms = []
    out = []

    for part in parts:
        if part["color"] == "text":
            blocks, tr = build_text(part, shell_tr, ids, font_guid)
        else:
            blocks, tr = build_cube(part, shell_tr, ids, materials)
        out.extend(blocks)
        child_transforms.append(tr)

    # 灯笼里的暖光：只有 *lantern*_body 加一盏点光
    for part in parts:
        name = part["name"]
        if not is_lantern_body(name):
            continue
        go, tr, light = ids.next(), ids.next(), ids.next()
        out.extend([
            go_block(go, name + "_light", IGNORE_RAYCAST_LAYER, [tr, light]),
            transform_block(tr, go,
                            vec3(part["x"], part["y"], part["z"]), quat_str(0, 0, 0),
                            vec3(1, 1, 1), [], shell_tr, vec3(0, 0, 0)),
            light_block(light, go, (1.0, 0.72, 0.42), 1.4, 4.5),
        ])
        child_transforms.append(tr)

    return out, child_transforms


def build_shell_subtree(parent_tr, parts, ids, materials, font_guid):
    """在 parent_tr 下建一个 Shell 节点 + 全部零件（+ 灯笼点光），返回 (shell_tr, 块列表)。"""
    shell_go, shell_tr = ids.next(), ids.next()
    blocks, children = build_blocks(parts, shell_tr, ids, materials, font_guid)
    chunks = [
        go_block(shell_go, SHELL_ROOT_NAME, IGNORE_RAYCAST_LAYER, [shell_tr]),
        transform_block(shell_tr, shell_go, vec3(0, 0, 0), quat_str(0, 0, 0),
                        vec3(1, 1, 1), children, parent_tr, vec3(0, 0, 0)),
    ]
    chunks.extend(blocks)
    return shell_tr, chunks


def build_cube(part, shell_tr, ids, materials):
    go, tr, mf, mr = ids.next(), ids.next(), ids.next(), ids.next()
    mat = materials.get(part["color"])
    if mat is None:
        raise SystemExit("[错误] 配色 %s 找不到材质（Assets/Materials/**/%s.mat）"
                         % (part["color"], part["color"]))
    cast_shadow = 0 if part["name"].startswith("floor_") else 1
    return [
        go_block(go, part["name"], IGNORE_RAYCAST_LAYER, [tr, mf, mr]),
        transform_block(tr, go,
                        vec3(part["x"], part["y"], part["z"]),
                        quat_str(part["rx"], part["ry"], part["rz"]),
                        vec3(part["sx"], part["sy"], part["sz"]),
                        [], shell_tr, vec3(part["rx"], part["ry"], part["rz"])),
        mesh_filter_block(mf, go),
        mesh_renderer_block(mr, go, mat, cast_shadow),
    ], tr


def build_text(part, shell_tr, ids, font_guid):
    """世界空间 Canvas + Text：和代码里 GuestBubble 的做法一致。"""
    canvas_go, canvas_tr, canvas, text_go, text_tr, text_cr, text = [ids.next() for _ in range(7)]

    const_w, const_h = 420.0, 120.0
    return [
        go_block(canvas_go, part["name"], IGNORE_RAYCAST_LAYER, [canvas_tr, canvas]),
        rect_transform_block(canvas_tr, canvas_go,
                             vec3(part["x"], part["y"], part["z"]),
                             quat_str(part["rx"], part["ry"], part["rz"]),
                             # 和 InnShell.BuildText 一致：等比缩放（按 sx/420），
                             # 不按轴各算一个 —— 匾额 1.92×0.46 不是 3.5:1，分轴会把字压扁
                             vec3(*([part["sx"] / const_w] * 3)),
                             [text_tr], shell_tr,
                             vec3(part["rx"], part["ry"], part["rz"]),
                             (0.5, 0.5), (0.5, 0.5), (const_w, const_h)),
        canvas_block(canvas, canvas_go),
        go_block(text_go, "Text", IGNORE_RAYCAST_LAYER, [text_tr, text_cr, text]),
        rect_transform_block(text_tr, text_go,
                             vec3(0, 0, 0), quat_str(0, 0, 0), vec3(1, 1, 1),
                             [], canvas_tr, vec3(0, 0, 0),
                             (0, 0), (1, 1), (0, 0)),
        canvas_renderer_block(text_cr, text_go),
        text_block(text, text_go, font_guid, part["text"], 62),
    ], canvas_tr


def bake(scene, grid, style):
    data = run_dump(grid, style)
    materials = load_materials()
    font_guid = guid_of(FONT_META)
    shell_script = guid_of(os.path.join(ROOT, "Assets", "script", "InnShell.cs.meta"))

    host_go = scene.go_named(INN_SHELL_NAME)
    if host_go is None:
        raise SystemExit("[错误] 场景里找不到 %s，先确认它是装配点" % INN_SHELL_NAME)
    host_tr = scene.transform_of(host_go)

    host_mb = None
    for cid in scene.components(host_go):
        cls, body = scene.blocks.get(cid, (0, ""))
        if cls == 114 and shell_script in body:
            host_mb = cid
            break
    if host_mb is None:
        raise SystemExit("[错误] InnEnvironment 根节点上没有 InnShell 组件")
    host_body = scene.body(host_mb)
    host_body = re.sub(r"  zoneIndex: -?\d+\n", "", host_body)
    host_body = re.sub(r"  layoutStyle: -?\d+\n", "", host_body)
    scene.blocks[host_mb] = (114, host_body)

    # 1) 删掉上一次烘焙的 Shell 与两个分区根（整棵子树）
    removed = drop_children_named(scene, host_tr,
                                  [SHELL_ROOT_NAME] + [n for n, _, _ in ZONE_ROOT_SPECS])

    used = set(scene.blocks.keys())
    ids = Ids(ID_BASE, used)
    chunks = []

    # 2) 大堂：Shell 直接挂在 InnEnvironment 根节点下，复用根上已有的 InnShell
    shell_tr, hall_chunks = build_shell_subtree(host_tr, data["parts"], ids, materials, font_guid)
    chunks.extend(hall_chunks)
    root_children = [shell_tr]

    # 3) 二楼 / 后院：各一个子根（挂 InnShell，材质表照抄根节点），下面再挂 Shell
    zone_map = {z["name"]: z for z in data.get("zones", [])}
    for name, zone_index, pos in ZONE_ROOT_SPECS:
        zdata = zone_map.get(name)
        if zdata is None:
            raise SystemExit("[错误] 零件表缺分区 %s" % name)

        zgo, ztr, zmb = ids.next(), ids.next(), ids.next()
        zshell_tr, zchunks = build_shell_subtree(ztr, zdata["parts"], ids, materials, font_guid)
        zbody = rewrite_shell_body(scene.body(host_mb), zmb, zgo, zone_index,
                                   (zdata["w"], zdata["h"]), 1.0, style)
        chunks.extend([
            go_block(zgo, name, IGNORE_RAYCAST_LAYER, [ztr, zmb]),
            transform_block(ztr, zgo, vec3(*pos), quat_str(0, 0, 0),
                            vec3(1, 1, 1), [zshell_tr], host_tr, vec3(0, 0, 0)),
            zbody,
        ])
        chunks.extend(zchunks)
        root_children.append(ztr)

    append_chunks(scene, chunks)
    scene.set_children(host_tr, root_children)

    # 4) 根节点 InnShell 写回烘焙尺寸、风格号，并补上 zoneIndex: 0
    set_baked(scene, host_go, grid, 1.0, style)

    total = len(data["parts"]) + sum(len(z["parts"]) for z in data.get("zones", []))
    return data, removed, total


def set_baked(scene, host_go, grid, cell, style):
    for cid in scene.components(host_go):
        cls, body = scene.blocks.get(cid, (0, ""))
        if cls != 114 or "guid: %s" % guid_of(TIME_SHELL_SCRIPT) not in body:
            continue
        scene.blocks[cid] = (114, rewrite_shell_body(body, cid, host_go, 0, grid, cell, style))
        return
    raise SystemExit("[错误] InnEnvironment 上找不到 InnShell 组件")


def verify_shell(scene, label, shell_tr, parts, known_materials, problems):
    kids = scene.children(shell_tr)
    expect_lights = len([p for p in parts if is_lantern_body(p["name"])])
    expected = len(parts) + expect_lights
    if len(kids) != expected:
        problems.append("%s Shell 子节点 %d 个，零件表 %d + %d 盏灯"
                        % (label, len(kids), len(parts), expect_lights))

    # 每个子节点都要有 MeshRenderer（或 Canvas/Light），材质 guid 必须存在；父子要对称
    cubes = texts = lights = 0
    for tr in kids:
        go = scene.go_of(tr)
        if go is None:
            problems.append("%s：Transform %d 没有 GameObject" % (label, tr))
            continue
        comps = scene.components(go)
        classes = {scene.blocks[c][0] for c in comps if c in scene.blocks}
        name = re.search(r"m_Name: (.*)", scene.body(go)).group(1)
        if 23 in classes:
            cubes += 1
            m = re.search(r"m_Materials:\n  - \{fileID: 2100000, guid: (\w+), type: 2\}",
                          scene.body(next(c for c in comps if scene.blocks[c][0] == 23)))
            if not m or m.group(1) not in known_materials:
                problems.append("%s：%s 的材质引用解析不了" % (label, name))
        elif 223 in classes:
            texts += 1
        elif 108 in classes:
            lights += 1
        else:
            problems.append("%s：%s 没有渲染组件" % (label, name))

        if f"m_Father: {{fileID: {shell_tr}}}" not in scene.body(tr):
            problems.append("%s：Transform %d 的 m_Father 不是 Shell" % (label, tr))

    if lights != expect_lights:
        problems.append("%s：灯笼灯 %d 盏，应为 %d" % (label, lights, expect_lights))

    print("  %s：方块 %d · 匾额 %d · 灯 %d" % (label, cubes, texts, lights))


def verify(scene, data, grid, style):
    """烘焙后自检：三区对象数、父子、材质引用、fileID 唯一、风格号一致。"""
    problems = []

    fids = scene.order
    if len(fids) != len(set(fids)):
        problems.append("fileID 重复")

    host_go = scene.go_named(INN_SHELL_NAME)
    if host_go is None:
        return ["找不到 InnEnvironment 根节点"]
    host_tr = scene.transform_of(host_go)
    known_materials = set(load_materials().values())
    shell_script = guid_of(os.path.join(ROOT, "Assets", "script", "InnShell.cs.meta"))

    def mb_body(go, guid):
        for cid in scene.components(go):
            cls, body = scene.blocks.get(cid, (0, ""))
            if cls == 114 and guid in body:
                return body
        return None

    # 大堂
    hall_body = mb_body(host_go, shell_script)
    if hall_body is None:
        problems.append("InnEnvironment 根节点上没有 InnShell")
    else:
        if "zoneIndex: 0" not in hall_body:
            problems.append("InnEnvironment 的 InnShell 缺 zoneIndex: 0")
        if ("layoutStyle: %d" % style) not in hall_body:
            problems.append("InnEnvironment 的 layoutStyle 应为 %d" % style)
        if "bakedSize: {x: %d, y: %d}" % (grid[0], grid[1]) not in hall_body:
            problems.append("InnEnvironment 烘焙尺寸不是 %d×%d" % (grid[0], grid[1]))

    hall_shell = child_named(scene, host_tr, SHELL_ROOT_NAME)
    if hall_shell is None:
        problems.append("InnEnvironment 下找不到 Shell 子节点")
    else:
        verify_shell(scene, "大堂", hall_shell, data["parts"], known_materials, problems)

    # 二楼 / 后院
    zone_map = {z["name"]: z for z in data.get("zones", [])}
    for name, zone_index, pos in ZONE_ROOT_SPECS:
        zdata = zone_map.get(name)
        if zdata is None:
            problems.append("零件表缺分区 %s" % name)
            continue

        ztr = child_named(scene, host_tr, name)
        if ztr is None:
            problems.append("InnEnvironment 下找不到 %s 子根" % name)
            continue

        body = mb_body(scene.go_of(ztr), shell_script)
        if body is None:
            problems.append("%s 子根上没有 InnShell" % name)
        else:
            if ("zoneIndex: %d" % zone_index) not in body:
                problems.append("%s 的 zoneIndex 应为 %d" % (name, zone_index))
            if ("layoutStyle: %d" % style) not in body:
                problems.append("%s 的 layoutStyle 应为 %d" % (name, style))
            if "bakedSize: {x: %d, y: %d}" % (zdata["w"], zdata["h"]) not in body:
                problems.append("%s 烘焙尺寸不是 %d×%d" % (name, zdata["w"], zdata["h"]))

        if ("m_LocalPosition: %s" % vec3(*pos)) not in scene.body(ztr):
            problems.append("%s 的 localPosition 不是 %s" % (name, vec3(*pos)))

        zshell = child_named(scene, ztr, SHELL_ROOT_NAME)
        if zshell is None:
            problems.append("%s 下找不到 Shell 子节点" % name)
        else:
            verify_shell(scene, name, zshell, zdata["parts"], known_materials, problems)

    return problems


def ensure_prefab(path, style):
    """同福预制体不存在时从默认预制体裁一份，给新 guid（预制体根结构一样，烘焙会重写 Shell）。"""
    if os.path.exists(path):
        return False
    if not os.path.exists(DEFAULT_PREFAB):
        raise SystemExit("[错误] 缺少默认环境预制体 %s" % DEFAULT_PREFAB)
    with open(DEFAULT_PREFAB, encoding="utf-8") as handle:
        text = handle.read()
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)
    name = os.path.splitext(os.path.basename(path))[0]
    guid = hashlib.md5(name.encode("utf-8")).hexdigest()
    with open(path + ".meta", "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "fileFormatVersion: 2\n"
            "guid: %s\n"
            "PrefabImporter:\n"
            "  externalObjects: {}\n"
            "  userData: \n"
            "  assetBundleName: \n"
            "  assetBundleVariant: \n" % guid
        )
    print("新建预制体 %s（guid %s，风格 %d）" % (os.path.relpath(path, ROOT), guid, style))
    return True


def main():
    parser = argparse.ArgumentParser(description="把客栈建筑烘焙进环境预制体")
    parser.add_argument("--grid", nargs=2, type=int, default=list(HALL_SIZE), metavar=("W", "H"))
    parser.add_argument("--prefab", default="all", choices=["all", "Default", "Tongfu"])
    parser.add_argument("--style", type=int, default=None, help="覆盖写入的风格号（默认按预制体：Default=0 / Tongfu=1）")
    parser.add_argument("--check", action="store_true", help="只校验已有烘焙，不重新生成")
    parser.add_argument("--preview", action="store_true", help="顺带重画等距预览图")
    parser.add_argument("--no-refresh", action="store_true",
                        help="写盘后不自动调 Unity 刷新（默认会自动运行 AssetRefreshRunner.Refresh）")
    args = parser.parse_args()

    targets = [s for s in PREFAB_SPECS if args.prefab == "all" or s[0] == args.prefab]
    exit_code = 0
    for name, path, default_style in targets:
        style = default_style if args.style is None else args.style
        if not os.path.exists(path):
            if args.check:
                print("[%s] 预制体不存在：%s" % (name, os.path.relpath(path, ROOT)))
                exit_code = 1
                continue
            ensure_prefab(path, style)

        with open(path, encoding="utf-8") as handle:
            scene = Scene(handle.read())

        data = run_dump(tuple(args.grid), style)
        print("[%s] 风格 %d，零件表：%d 件（大堂 %d×%d，二楼 %s，后院 %s）" % (
            name, style, len(data["parts"]), args.grid[0], args.grid[1],
            "×".join(str(z["w"]) for z in data["zones"] if z["name"] == "SecondFloor") + "×" +
            "".join(str(z["h"]) for z in data["zones"] if z["name"] == "SecondFloor"),
            "%d×%d" % (next(z["w"] for z in data["zones"] if z["name"] == "Courtyard"),
                       next(z["h"] for z in data["zones"] if z["name"] == "Courtyard"))))

        if not args.check:
            data, removed, added = bake(scene, tuple(args.grid), style)
            print("  清理旧烘焙 %d 个对象，新建 %d 个零件" % (removed, added))

        problems = verify(scene, data, tuple(args.grid), style)
        print("  校验：" + ("通过" if not problems else "失败"))
        for p in problems:
            print("  ✗ " + p)
        if problems:
            exit_code = 1
            continue

        if not args.check:
            with open(path, "w", encoding="utf-8", newline="\n") as handle:
                handle.write(scene.text())
            print("  已写回 %s（%d 个对象）" % (os.path.relpath(path, ROOT), len(scene.order)))

    if exit_code == 0 and args.preview and not args.check:
        subprocess.run([sys.executable, os.path.join(ROOT, "Tools", "preview_inn_shell.py"),
                        os.path.join(os.environ.get("TEMP", "/tmp"), "inn_shell_bake.json")],
                       cwd=ROOT, check=False)

    # 写盘后自动让 Unity 重新导入（不用手动切回编辑器 / 点刷新）
    if exit_code == 0 and not args.check and not args.no_refresh:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import unity_refresh
        unity_refresh.run_unity_method("AssetRefreshRunner.Refresh", "batch_assetrefresh.log",
                                       title="Unity 重新导入烘焙后的环境预制体")
    return exit_code


if __name__ == "__main__":
    sys.exit(main())
