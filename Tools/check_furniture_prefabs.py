#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""家具 prefab 结构自检：父子对称、引用可解析、材质存在、不出格。

2026-12-29 起家具视觉整件替换为 Blender FBX 模型（Assets/Models/Furniture/<id>.fbx）：
有 FBX 的件按「根 + Collider + Model」校验（Model 的 m_Mesh 引用 FBX、材质是调色板材质），
没有 FBX 的件仍按旧「拼件方块」规则校验（留给未来新增、尚未建模的家具）。
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PREFAB_DIR = os.path.join(ROOT, "Assets/Prefabs/Furniture")
MAT_DIR = os.path.join(ROOT, "Assets/Materials/Furniture")
MODEL_DIR = os.path.join(ROOT, "Assets/Models/Furniture")
BUILTIN_CUBE_GUID = "0000000000000000e000000000000000"
SHAPES = json.load(open(os.path.join(ROOT, "Assets/Data/FurnitureShapes.json"), encoding="utf-8"))

problems = []


def check(cond, msg):
    if not cond:
        problems.append(msg)


# 材质 guid 表
mat_guids = {}
for fn in os.listdir(MAT_DIR):
    if not fn.endswith(".mat.meta"):
        continue
    key = fn[:-len(".mat.meta")]
    for line in open(os.path.join(MAT_DIR, fn), encoding="utf-8"):
        if line.startswith("guid:"):
            mat_guids[line.split(":", 1)[1].strip()] = key

# prefab guid 表（资产里引用的是 GUID + fileID，两者都要对上）
prefab_guid = {}
for fn in os.listdir(PREFAB_DIR):
    if not fn.endswith(".prefab.meta"):
        continue
    for line in open(os.path.join(PREFAB_DIR, fn), encoding="utf-8"):
        if line.startswith("guid:"):
            prefab_guid[fn[:-len(".prefab.meta")]] = line.split(":", 1)[1].strip()

def model_guid(pid):
    meta = os.path.join(MODEL_DIR, pid + ".fbx.meta")
    if not os.path.exists(meta):
        return None
    for line in open(meta, encoding="utf-8"):
        if line.startswith("guid:"):
            return line.split(":", 1)[1].strip()
    return None


footprints = {}
for fn in os.listdir(os.path.join(ROOT, "Assets/Data")):
    if not fn.endswith(".asset") or fn == "FurnitureDatabase.asset":
        continue
    text = open(os.path.join(ROOT, "Assets/Data", fn), encoding="utf-8").read()
    m_id = re.search(r"furnitureId: (\S+)", text)
    m_grid = re.search(r"gridSize: \{x: ([\d.]+), y: ([\d.]+)\}", text)
    if m_id and m_grid:
        footprints[m_id.group(1)] = (float(m_grid.group(1)), float(m_grid.group(2)))

for shape in SHAPES["shapes"]:
    pid = shape["id"]
    path = os.path.join(PREFAB_DIR, pid + ".prefab")
    check(os.path.exists(path), f"{pid}: prefab 不存在")
    text = open(path, encoding="utf-8").read()

    go_count = len(re.findall(r"--- !u!1 &\d+\nGameObject:", text))
    trs = re.findall(r"--- !u!4 &(\d+)\nTransform:", text)
    meshes = re.findall(r"--- !u!33 &(\d+)\nMeshFilter:", text)
    renderers = re.findall(r"--- !u!23 &(\d+)\nMeshRenderer:", text)
    colliders = re.findall(r"--- !u!65 &(\d+)\nBoxCollider:", text)

    n_parts = len(shape["parts"])
    fbx_guid = model_guid(pid)
    if fbx_guid:
        # 模型版（整件替换）：根 + Collider(BoxCollider) + Model(MeshFilter + MeshRenderer)
        check(go_count == 3, f"{pid}: GameObject {go_count} != 根+Collider+Model")
        check(len(trs) == 3, f"{pid}: Transform 数不对 {len(trs)}")
        check(len(meshes) == 1, f"{pid}: MeshFilter {len(meshes)} != 1")
        check(len(renderers) == 1, f"{pid}: MeshRenderer {len(renderers)} != 1")
        check(len(colliders) == 1, f"{pid}: BoxCollider 应正好 1 个，实际 {len(colliders)}")
        check(re.search(r"m_Name: Model\b", text) is not None, f"{pid}: 缺 Model 子节点")
        m_mesh = re.search(r"m_Mesh: \{fileID: -?\d+, guid: (\w+), type: 3\}", text)
        check(m_mesh is not None and m_mesh.group(1) == fbx_guid,
              f"{pid}: m_Mesh 没有引用 {pid}.fbx（{fbx_guid}）")
        check(BUILTIN_CUBE_GUID not in text, f"{pid}: 模型版 prefab 里还残留内置 Cube 拼件")
        expect_kids = 2
    else:
        # 旧拼件版（还没有 FBX 模型的家具）
        check(go_count == n_parts + 2, f"{pid}: GameObject {go_count} != 拼件 {n_parts}+2")
        check(len(trs) == n_parts + 2, f"{pid}: Transform 数不对 {len(trs)}")
        check(len(meshes) == n_parts, f"{pid}: MeshFilter {len(meshes)} != {n_parts}")
        check(len(renderers) == n_parts, f"{pid}: MeshRenderer {len(renderers)} != {n_parts}")
        check(len(colliders) == 1, f"{pid}: BoxCollider 应正好 1 个，实际 {len(colliders)}")
        expect_kids = n_parts + 1

    # 父子对称：根 Transform 的 m_Children 与每个子 Transform 的 m_Father 互为引用
    root_tr = re.search(r"--- !u!4 &(\d+)\nTransform:(?:(?!--- !u).)*?m_Father: \{fileID: 0\}", text, re.S)
    check(root_tr is not None, f"{pid}: 找不到 m_Father 为 0 的根 Transform")
    if root_tr:
        rtid = root_tr.group(1)
        block = root_tr.group(0)
        # Unity 重存后的 prefab 可能写成 `m_Children:`（无尾空格），两种都兼容
        listed = re.findall(r"m_Children:[ \t]*\n((?:  - \{fileID: \d+\}\n)+)", block)
        kids = re.findall(r"fileID: (\d+)", listed[0]) if listed else []
        check(len(kids) == expect_kids, f"{pid}: 根 m_Children {len(kids)} != {expect_kids}")
        for kid in kids:
            km = re.search(r"--- !u!4 &" + kid + r"\nTransform:(?:(?!--- !u).)*?m_Father: \{fileID: (\d+)\}", text, re.S)
            check(km is not None and km.group(1) == rtid, f"{pid}: 子 Transform {kid} 的 m_Father 不是根")

    # 材质引用都存在（模型版一个 MeshRenderer 挂多行材质，逐行找）
    mat_refs = re.findall(r"- \{fileID: 2100000, guid: (\w+), type: 2\}", text)
    check(len(mat_refs) >= 1, f"{pid}: prefab 里没有任何材质引用")
    for guid in mat_refs:
        check(guid in mat_guids, f"{pid}: 材质 guid {guid} 在 Assets/Materials/Furniture 里找不到")

    # 不出格、不埋地、不飘
    gw, gd = footprints.get(pid, (0, 0))
    max_top = 0.0
    for p in shape["parts"]:
        px, py, pz = p["pos"]
        sx, sy, sz = p["size"]
        bottom = py - sy / 2
        max_top = max(max_top, py + sy / 2)
        check(bottom > -0.005, f"{pid}/{p['name']}: 底部 {bottom:.3f} 埋进地面")
        if gw and gd:
            check(abs(px) + sx / 2 <= gw / 2 + 0.03, f"{pid}/{p['name']}: X 超出占地格 {gw}")
            check(abs(pz) + sz / 2 <= gd / 2 + 0.03, f"{pid}/{p['name']}: Z 超出占地格 {gd}")
        check(max(sx, sy, sz) > 0.005, f"{pid}/{p['name']}: 尺寸为零")

    # 碰撞盒高度不该超过实际家具太高
    bc = re.search(r"m_Size: \{x: ([\d.]+), y: ([\d.]+), z: ([\d.]+)\}", text)
    if bc:
        check(float(bc.group(2)) <= max(max_top, 0.36) + 0.02,
              f"{pid}: 碰撞盒高 {bc.group(2)} 远超实际高度 {max_top:.2f}")

    # 资产引用：FurnitureData.prefab 存的是「GUID + 根 GameObject 的 fileID」，两者都要对得上。
    # 只比 GUID 是不够的 —— 重建 prefab 换掉根节点 ID 后，Unity 会静默解析成 null，
    # 自检报「没有缺预制体的家具：期望 0，实际 17」，商店里点家具没反应。
    asset_path = os.path.join(ROOT, "Assets/Data", pid + ".asset")
    if os.path.exists(asset_path):
        at = open(asset_path, encoding="utf-8").read()
        m = re.search(r"prefab: \{fileID: (\d+), guid: (\w+)", at)
        check(m is not None, f"{pid}: 家具资产里没有 prefab 引用")
        if m:
            fid, guid = int(m.group(1)), m.group(2)
            check(guid == prefab_guid[pid],
                  f"{pid}: 资产里的 prefab guid 与 prefab.meta 不一致")
            check(re.search(r"^--- !u!1 &%d$" % fid, text, re.M) is not None,
                  f"{pid}: 资产引用的根 GameObject {fid} 在 prefab 里不存在（引用会变 null）")
    else:
        check(False, f"{pid}: 缺 Assets/Data/{pid}.asset")

modeled = sum(1 for s in SHAPES["shapes"] if model_guid(s["id"]))
print(f"检查 {len(SHAPES['shapes'])} 个 prefab（FBX 模型版 {modeled} 个 / 拼件版 {len(SHAPES['shapes']) - modeled} 个）")
if problems:
    print(f"\n发现 {len(problems)} 个问题：")
    for p in problems:
        print("  -", p)
    sys.exit(1)
print("全部通过：父子对称、材质可解析、模型引用可解析、不出格不埋地")
