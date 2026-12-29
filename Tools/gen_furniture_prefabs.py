#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
按 Assets/Data/FurnitureShapes.json 生成家具 prefab（以及家具配色材质）。

2026-12-29 起：21 件家具已有 Blender FBX 模型（Assets/Models/Furniture/<id>.fbx），
prefab 视觉「整件替换」由 Unity 菜单「客栈/刷新家具外观」（FurnitureGenerator.RefreshPrefabs）
生成（根 + Collider + Model，Model 引用 FBX 网格与调色板材质）。
本脚本**跳过已有 FBX 模型的件**（不再写拼件版 prefab），只生成配色材质，
并为没有 FBX 的新家具保留拼件版生成/校验（check_furniture_prefabs.py 也按有无 FBX 分两套规则）。

为什么要这个脚本：
  prefab 的外观是「拼件」（桌板 + 四条腿 + 牙板……），手写 YAML 一百多个方块不现实；
  而 Unity 这边不能 batchmode（编辑器占用工程），所以用脚本直接产出 prefab 文本。
  编辑器菜单「客栈/生成基础家具」读同一份 JSON 重建 prefab，两边不会漂。

用法：
  python Tools/gen_furniture_prefabs.py            # 生成材质 + 刷新全部 prefab
  python Tools/gen_furniture_prefabs.py --check    # 只校验不落盘

约定：
  - 单位米；原点在占地格中心，y=0 是地面；+Z 是正面（椅背、床头在 -Z）
  - prefab 根节点只有 Transform；子物体分两类：
      Collider  只挂 BoxCollider（射线选择用），尺寸按所有拼件的实际包围盒算
      <part>    MeshFilter + MeshRenderer，不挂 Collider（否则一次点击会命中好几个碰撞体）
  - 已存在的 .meta 一律复用 GUID，避免场景/数据库里的引用断掉
  - **已存在 prefab 的根节点 fileID 也复用** —— FurnitureData.prefab 记的是
    「GUID + 根 GameObject 的 fileID」，只保 GUID 不保 fileID，引用会解析成 null，
    表现就是自检报「没有缺预制体的家具：期望 0，实际 17」，商店点了没反应
"""

import json
import math
import os
import re
import sys
import hashlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SHAPE_JSON = os.path.join(ROOT, "Assets/Data/FurnitureShapes.json")
PREFAB_DIR = os.path.join(ROOT, "Assets/Prefabs/Furniture")
MAT_DIR = os.path.join(ROOT, "Assets/Materials/Furniture")

CUBE_MESH = "{fileID: 10202, guid: 0000000000000000e000000000000000, type: 0}"
STD_SHADER = "{fileID: 46, guid: 0000000000000000f000000000000000, type: 0}"

# 配色。gloss=光滑度, metal=金属度, emit=自发光色（None 表示不发光）
PALETTE = {
    "wood_light":   dict(color=(0.72, 0.54, 0.35), gloss=0.18, metal=0.0, emit=None),
    "wood_mid":     dict(color=(0.55, 0.37, 0.24), gloss=0.15, metal=0.0, emit=None),
    "wood_dark":    dict(color=(0.32, 0.21, 0.13), gloss=0.12, metal=0.0, emit=None),
    "lacquer_red":  dict(color=(0.55, 0.16, 0.14), gloss=0.55, metal=0.0, emit=None),
    "cloth_red":    dict(color=(0.60, 0.24, 0.22), gloss=0.06, metal=0.0, emit=None),
    "cloth_blue":   dict(color=(0.26, 0.32, 0.42), gloss=0.06, metal=0.0, emit=None),
    "ceramic":      dict(color=(0.88, 0.85, 0.78), gloss=0.62, metal=0.0, emit=None),
    "metal":        dict(color=(0.42, 0.44, 0.47), gloss=0.66, metal=0.75, emit=None),
    "stone":        dict(color=(0.40, 0.38, 0.35), gloss=0.10, metal=0.0, emit=None),
    "ember":        dict(color=(0.95, 0.45, 0.12), gloss=0.20, metal=0.0, emit=(0.45, 0.13, 0.02)),
    "paper_warm":   dict(color=(0.94, 0.86, 0.66), gloss=0.22, metal=0.0, emit=None),
    "lantern_glow": dict(color=(0.98, 0.80, 0.45), gloss=0.30, metal=0.0, emit=(0.40, 0.24, 0.06)),
}

# 碰撞盒最小尺寸：太小的话薄片（地毯）和细杆（花瓶）几乎点不中
MIN_COLLIDER_XZ = 0.4
MIN_COLLIDER_Y = 0.35


def num(v):
    """YAML 数值：去掉多余小数位，避免 0.49000000001 这种噪声。"""
    s = f"{v:.4f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def stable_guid(key):
    return hashlib.md5(("hotel_unity/furniture/" + key).encode("utf-8")).hexdigest()


def mat_guid(key):
    meta = os.path.join(MAT_DIR, key + ".mat.meta")
    if os.path.exists(meta):
        for line in open(meta, encoding="utf-8"):
            if line.startswith("guid:"):
                return line.split(":", 1)[1].strip()
    return stable_guid(key)


def prefab_guid(prefab_id):
    meta = os.path.join(PREFAB_DIR, prefab_id + ".prefab.meta")
    if os.path.exists(meta):
        for line in open(meta, encoding="utf-8"):
            if line.startswith("guid:"):
                return line.split(":", 1)[1].strip()
    return stable_guid(prefab_id)


def write_meta(path, guid, main_object_id):
    """main_object_id: 2100000=材质, 无（prefab 用 PrefabImporter）"""
    base = os.path.basename(path)
    if main_object_id is None:
        body = (
            "fileFormatVersion: 2\n"
            f"guid: {guid}\n"
            "PrefabImporter:\n"
            "  externalObjects: {}\n"
            "  userData: \n"
            "  assetBundleName: \n"
            "  assetBundleVariant: \n"
        )
    else:
        body = (
            "fileFormatVersion: 2\n"
            f"guid: {guid}\n"
            "NativeFormatImporter:\n"
            "  externalObjects: {}\n"
            f"  mainObjectFileID: {main_object_id}\n"
            "  userData: \n"
            "  assetBundleName: \n"
            "  assetBundleVariant: \n"
        )
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(body)


def material_yaml(name, color, gloss, metal, emit):
    r, g, b = color
    if emit:
        er, eg, eb = emit
        keywords = "  m_ValidKeywords:\n  - _EMISSION\n"
        lightmap = 1
    else:
        keywords = "  m_ValidKeywords: []\n"
        lightmap = 4

    return f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!21 &2100000
Material:
  serializedVersion: 8
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_Name: {name}
  m_Shader: {STD_SHADER}
  m_Parent: {{fileID: 0}}
  m_ModifiedSerializedProperties: 0
{keywords}  m_InvalidKeywords: []
  m_LightmapFlags: {lightmap}
  m_EnableInstancingVariants: 0
  m_DoubleSidedGI: 0
  m_CustomRenderQueue: -1
  stringTagMap: {{}}
  disabledShaderPasses: []
  m_LockedProperties: 
  m_SavedProperties:
    serializedVersion: 3
    m_TexEnvs:
    - _BumpMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailAlbedoMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailMask:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _DetailNormalMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _EmissionMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _MainTex:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _MetallicGlossMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _OcclusionMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    - _ParallaxMap:
        m_Texture: {{fileID: 0}}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    m_Ints: []
    m_Floats:
    - _BumpScale: 1
    - _Cutoff: 0.5
    - _DetailNormalMapScale: 1
    - _DstBlend: 0
    - _GlossMapScale: 1
    - _Glossiness: {num(gloss)}
    - _GlossyReflections: 1
    - _Metallic: {num(metal)}
    - _Mode: 0
    - _OcclusionStrength: 1
    - _Parallax: 0.02
    - _SmoothnessTextureChannel: 0
    - _SpecularHighlights: 1
    - _SrcBlend: 1
    - _UVSec: 0
    - _ZWrite: 1
    m_Colors:
    - _Color: {{r: {num(r)}, g: {num(g)}, b: {num(b)}, a: 1}}
    - _EmissionColor: {{r: {num(er if emit else 0)}, g: {num(eg if emit else 0)}, b: {num(eb if emit else 0)}, a: 1}}
  m_BuildTextureStacks: []
"""


GO_TMPL = """--- !u!1 &{go}
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  serializedVersion: 6
  m_Component:
{components}
  m_Layer: 0
  m_Name: {name}
  m_TagString: Untagged
  m_Icon: {{fileID: 0}}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
"""

TR_TMPL = """--- !u!4 &{tr}
Transform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  serializedVersion: 2
  m_LocalRotation: {{x: {rx}, y: {ry}, z: {rz}, w: {rw}}}
  m_LocalPosition: {{x: {px}, y: {py}, z: {pz}}}
  m_LocalScale: {{x: {sx}, y: {sy}, z: {sz}}}
  m_ConstrainProportionsScale: 0
  m_Children: {children}
  m_Father: {{fileID: {father}}}
  m_LocalEulerAnglesHint: {{x: 0, y: {euler}, z: 0}}
"""

MF_TMPL = """--- !u!33 &{mf}
MeshFilter:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Mesh: {mesh}
"""

MR_TMPL = """--- !u!23 &{mr}
MeshRenderer:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Enabled: 1
  m_CastShadows: 1
  m_ReceiveShadows: 1
  m_DynamicOccludee: 1
  m_StaticShadowCaster: 0
  m_MotionVectors: 1
  m_LightProbeUsage: 1
  m_ReflectionProbeUsage: 1
  m_RayTracingMode: 2
  m_RayTraceProcedural: 0
  m_RenderingLayerMask: 1
  m_RendererPriority: 0
  m_Materials:
  - {{fileID: 2100000, guid: {guid}, type: 2}}
  m_StaticBatchInfo:
    firstSubMesh: 0
    subMeshCount: 0
  m_StaticBatchRoot: {{fileID: 0}}
  m_ProbeAnchor: {{fileID: 0}}
  m_LightProbeVolumeOverride: {{fileID: 0}}
  m_ScaleInLightmap: 1
  m_ReceiveGI: 1
  m_PreserveUVs: 1
  m_IgnoreNormalsForChartDetection: 0
  m_ImportantGI: 0
  m_StitchLightmapSeams: 1
  m_SelectedEditorRenderState: 3
  m_MinimumChartSize: 4
  m_AutoUVMaxDistance: 0.5
  m_AutoUVMaxAngle: 89
  m_LightmapParameters: {{fileID: 0}}
  m_SortingLayerID: 0
  m_SortingLayer: 0
  m_SortingOrder: 0
  m_AdditionalVertexStreams: {{fileID: 0}}
"""

BC_TMPL = """--- !u!65 &{bc}
BoxCollider:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Material: {{fileID: 0}}
  m_IncludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_ExcludeLayers:
    serializedVersion: 2
    m_Bits: 0
  m_LayerOverridePriority: 0
  m_IsTrigger: 0
  m_ProvidesContacts: 0
  m_Enabled: 1
  serializedVersion: 3
  m_Size: {{x: {sx}, y: {sy}, z: {sz}}}
  m_Center: {{x: {cx}, y: {cy}, z: {cz}}}
"""


def part_bounds(parts):
    """所有拼件的轴对齐包围盒（忽略 rotY，旋的只有地毯中间那朵菱形，不影响包围盒）。"""
    xs, ys, zs = [], [], []
    for p in parts:
        px, py, pz = p["pos"]
        sx, sy, sz = p["size"]
        xs += [px - sx / 2, px + sx / 2]
        ys += [py - sy / 2, py + sy / 2]
        zs += [pz - sz / 2, pz + sz / 2]
    return min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)


def legacy_root_ids(prefab_id):
    """取回「FurnitureData 资产里记着的根 GameObject fileID」以及现有 prefab 的根 Transform fileID。

    Unity 的资产引用（`FurnitureData.prefab`）存的是 `{fileID: <根 GameObject>, guid: <prefab>}`。
    重建 prefab 时若把根节点换成别的 ID，Unity 会把它解析成 null（不报错，只是空），
    自检就会报「没有缺预制体的家具：期望 0，实际 17」。

    注意：**不能从 prefab 里读根 GameObject 的 ID 当依据** —— prefab 一旦被脚本覆盖，
    原来 Unity 分配的 ID 就没了，只能从引用它的资产里读回来。
    """
    asset = os.path.join(ROOT, "Assets/Data", prefab_id + ".asset")
    if not os.path.exists(asset):
        return None
    m = re.search(r"prefab: \{fileID: (\d+), guid: (\w+)",
                  open(asset, encoding="utf-8").read())
    if not m or m.group(1) == "0":
        return None
    if m.group(2) != prefab_guid(prefab_id):
        # GUID 都对不上，说明这条引用本来就是空的，别硬写
        return None

    root_go = int(m.group(1))
    # 根 Transform 没有外部引用，但沿用旧值能让重复生成的结果逐字节稳定
    root_tr = None
    path = os.path.join(PREFAB_DIR, prefab_id + ".prefab")
    if os.path.exists(path):
        for tr, body in re.findall(r"--- !u!4 &(\d+)\nTransform:(.*?)(?=\n--- !u!|\Z)",
                                   open(path, encoding="utf-8").read(), re.S):
            if re.search(r"m_Father: \{fileID: 0\}", body) and int(tr) != root_go:
                root_tr = int(tr)
    return root_go, root_tr


def build_prefab(shape, root_ids=None):
    # 复用来的根节点 ID 先进保留集，序号分配时跳过，否则会撞车
    fixed_go = root_ids[0] if root_ids else None
    fixed_tr = root_ids[1] if root_ids and root_ids[1] else None
    reserved = {i for i in (fixed_go, fixed_tr) if i}

    fid = [100000000000000001]

    def nid():
        while True:
            fid[0] += 1
            if fid[0] not in reserved:
                return fid[0]

    parts = shape["parts"]
    for p in parts:
        if p.get("color") not in PALETTE:
            raise SystemExit(f"[错误] {shape['id']}/{p['name']} 用了未定义的配色 {p.get('color')}")

    # ── 碰撞体：按实际包围盒，太小就撑到最小值，避免薄片点不中
    minx, maxx, miny, maxy, minz, maxz = part_bounds(parts)
    cx, cz = (minx + maxx) / 2, (minz + maxz) / 2
    sx = max(MIN_COLLIDER_XZ, maxx - minx)
    sz = max(MIN_COLLIDER_XZ, maxz - minz)
    sy = max(MIN_COLLIDER_Y, maxy)

    root_go = fixed_go if fixed_go else nid()
    root_tr = fixed_tr if fixed_tr else nid()
    col_go, col_tr, col_bc = nid(), nid(), nid()

    children = [col_tr]
    body = []

    # Collider 子物体：只有 BoxCollider，不带网格
    body.append(GO_TMPL.format(
        go=col_go, name="Collider",
        components=f"  - component: {{fileID: {col_tr}}}\n  - component: {{fileID: {col_bc}}}"))
    body.append(TR_TMPL.format(
        tr=col_tr, go=col_go, rx=0, ry=0, rz=0, rw=1,
        px=0, py=0, pz=0, sx=1, sy=1, sz=1, euler=0, children=" []", father=root_tr))
    body.append(BC_TMPL.format(
        bc=col_bc, go=col_go,
        sx=num(sx), sy=num(sy), sz=num(sz),
        cx=num(cx), cy=num(sy / 2), cz=num(cz)))

    for p in parts:
        go, tr, mf, mr = nid(), nid(), nid(), nid()
        children.append(tr)
        px, py, pz = p["pos"]
        psx, psy, psz = p["size"]
        rot_y = float(p.get("rotY", 0))
        half = math.radians(rot_y) / 2
        qy, qw = math.sin(half), math.cos(half)

        body.append(GO_TMPL.format(
            go=go, name=p["name"],
            components=(f"  - component: {{fileID: {tr}}}\n"
                        f"  - component: {{fileID: {mf}}}\n"
                        f"  - component: {{fileID: {mr}}}")))
        body.append(TR_TMPL.format(
            tr=tr, go=go, rx=0, ry=num(qy), rz=0, rw=num(qw),
            px=num(px), py=num(py), pz=num(pz),
            sx=num(psx), sy=num(psy), sz=num(psz),
            euler=num(rot_y), children=" []", father=root_tr))
        body.append(MF_TMPL.format(mf=mf, go=go, mesh=CUBE_MESH))
        body.append(MR_TMPL.format(mr=mr, go=go, guid=mat_guid(p["color"])))

    # 根节点放在最前（Unity 里根 Transform 在文件里排第一，便于人读）
    root = [GO_TMPL.format(
        go=root_go, name=shape["id"],
        components=f"  - component: {{fileID: {root_tr}}}")]
    root.append(TR_TMPL.format(
        tr=root_tr, go=root_go, rx=0, ry=0, rz=0, rw=1,
        px=0, py=0, pz=0, sx=1, sy=1, sz=1, euler=0,
        children="\n" + "\n".join(f"  - {{fileID: {c}}}" for c in children),
        father=0))

    header = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n"
    text = header + "".join(root + body)

    # 复用的根节点 ID 不能和序号 ID 撞车，撞了 Unity 只会读到一个半残对象
    ids = re.findall(r"^--- !u!\d+ &(\d+)$", text, re.M)
    if len(ids) != len(set(ids)):
        raise SystemExit(f"[错误] {shape['id']}: prefab 内 fileID 重复，根节点 ID 与生成 ID 冲突")
    return text


def main():
    check_only = "--check" in sys.argv

    data = json.load(open(SHAPE_JSON, encoding="utf-8"))
    shapes = data["shapes"]

    if not check_only:
        os.makedirs(MAT_DIR, exist_ok=True)
        for key in PALETTE:
            spec = PALETTE[key]
            mat_path = os.path.join(MAT_DIR, key + ".mat")
            guid = mat_guid(key)
            with open(mat_path, "w", encoding="utf-8", newline="\n") as f:
                f.write(material_yaml(key, spec["color"], spec["gloss"], spec["metal"], spec["emit"]))
            write_meta(mat_path + ".meta", guid, 2100000)

    total_parts = 0
    report = []
    kept = 0
    model_skipped = 0
    for shape in shapes:
        # 2026-12-29 整件替换：有 Blender FBX 模型的件，prefab 由 Unity 菜单「客栈/刷新家具外观」
        # 生成（根 + Collider + Model，Model 引用 FBX 网格），这里不再写拼件版，免得把它冲掉。
        fbx_meta = os.path.join(ROOT, "Assets/Models/Furniture", shape["id"] + ".fbx.meta")
        if os.path.exists(fbx_meta):
            model_skipped += 1
            report.append((shape["id"], "FBX", "跳过"))
            continue
        ids = legacy_root_ids(shape["id"])
        if ids:
            kept += 1
        text = build_prefab(shape, ids)
        total_parts += len(shape["parts"])
        path = os.path.join(PREFAB_DIR, shape["id"] + ".prefab")
        if not check_only:
            with open(path, "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
            write_meta(path + ".meta", prefab_guid(shape["id"]), None)
        report.append((shape["id"], len(shape["parts"]), len(text.splitlines())))

    print(f"{'id':16s} 拼件  YAML行")
    for pid, n, lines in report:
        print(f"{pid:16s} {str(n):>4} {str(lines):>6}")
    skipped_note = (f"、跳过 {model_skipped} 个已有 FBX 模型的 prefab"
                    f"（视觉由 Unity 菜单「客栈/刷新家具外观」按 FBX 生成）" if model_skipped else "")
    print(f"\n共 {len(shapes) - model_skipped} 个拼件版 prefab、{total_parts} 个拼件、{len(PALETTE)} 种配色"
          f"、复用 {kept} 个已有根节点 fileID{skipped_note}"
          + ("（--check 未落盘）" if check_only else ""))

    # 写盘后自动让 Unity 刷新（重导入材质 + 重建 prefab），不用手动点菜单
    if not check_only and "--no-refresh" not in sys.argv:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import unity_refresh
        unity_refresh.run_unity_method(
            "FurnitureGenerator.RefreshPrefabs", "batch_refreshfurniture.log",
            title="重建家具 prefab")


if __name__ == "__main__":
    main()
