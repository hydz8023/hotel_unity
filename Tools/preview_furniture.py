#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
按 Assets/Data/FurnitureShapes.json 画等距预览图（纯标准库，输出 SVG）。

用途：调家具比例时不用反复进 Unity —— 改完 JSON 跑一下，浏览器里就能看出「腿是不是太长、
床板有没有浮起来、屏风挡不挡视线」。只是近似投影（3 个可见面 + 按包围盒中心排序），
真实光照、材质高光仍要进 Unity 看。

用法：
  python Tools/preview_furniture.py                    # 输出 Tools/furniture_preview.svg
  python Tools/preview_furniture.py -o out.svg         # 指定输出
  python Tools/preview_furniture.py --only bed_01      # 只看一件（多个用逗号分隔）
"""

import json
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SHAPE_JSON = os.path.join(ROOT, "Assets/Data/FurnitureShapes.json")

# 配色（和 Tools/gen_furniture_prefabs.py 的 PALETTE 保持一致；只用于预览着色的近似值）
PALETTE = {
    "wood_light": (0.72, 0.54, 0.35),
    "wood_mid": (0.55, 0.37, 0.24),
    "wood_dark": (0.32, 0.21, 0.13),
    "lacquer_red": (0.55, 0.16, 0.14),
    "cloth_red": (0.60, 0.24, 0.22),
    "cloth_blue": (0.26, 0.32, 0.42),
    "ceramic": (0.88, 0.85, 0.78),
    "metal": (0.42, 0.44, 0.47),
    "stone": (0.40, 0.38, 0.35),
    "ember": (0.95, 0.45, 0.12),
    "paper_warm": (0.94, 0.86, 0.66),
    "lantern_glow": (0.98, 0.80, 0.45),
}

# 正交投影：相机在 +x/+y/+z 方向，平面着色只画看得见的三个面
RIGHT = (0.7071, 0.0, -0.7071)
UP = (-0.4340, 0.7890, -0.4340)
EYE = (0.61, 0.67, 0.61)

SCALE = 78.0        # 1 米 = 78 像素
CELL_W = 300
CELL_H = 330
COLS = 5


def load_footprints():
    """从 Assets/Data/*.asset 读每件家具的占地格，用来画虚线轮廓。"""
    import re
    result = {}
    data_dir = os.path.join(ROOT, "Assets/Data")
    for fn in os.listdir(data_dir):
        if not fn.endswith(".asset") or fn == "FurnitureDatabase.asset":
            continue
        text = open(os.path.join(data_dir, fn), encoding="utf-8").read()
        m_id = re.search(r"furnitureId: (\S+)", text)
        m_grid = re.search(r"gridSize: \{x: ([\d.]+), y: ([\d.]+)\}", text)
        if m_id and m_grid:
            result[m_id.group(1)] = (float(m_grid.group(1)), float(m_grid.group(2)))
    return result


def footprint_polygon(footprint, origin):
    gw, gd = footprint
    hw, hd = gw / 2.0, gd / 2.0
    corners = [(-hw, 0, -hd), (hw, 0, -hd), (hw, 0, hd), (-hw, 0, hd)]
    return " ".join("%.1f,%.1f" % project(c, origin) for c in corners)


def project(p, origin):
    x, y, z = p
    sx = x * RIGHT[0] + y * RIGHT[1] + z * RIGHT[2]
    sy = x * UP[0] + y * UP[1] + z * UP[2]
    return (origin[0] + sx * SCALE, origin[1] - sy * SCALE)


def shade(color, factor):
    r = min(1.0, max(0.0, color[0] * factor))
    g = min(1.0, max(0.0, color[1] * factor))
    b = min(1.0, max(0.0, color[2] * factor))
    return "#%02x%02x%02x" % (int(r * 255), int(g * 255), int(b * 255))


def box_faces(part, origin):
    """返回 (深度, 多边形点串, 填充色) —— 只取朝向相机的 +x / +y / +z 三个面。"""
    px, py, pz = part["pos"]
    sx, sy, sz = part["size"]
    color = PALETTE.get(part.get("color"), (0.7, 0.7, 0.7))
    x0, x1 = px - sx / 2, px + sx / 2
    y0, y1 = py - sy / 2, py + sy / 2
    z0, z1 = pz - sz / 2, pz + sz / 2

    quads = [
        # 顶面
        ([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], shade(color, 1.0)),
        # +X 面
        ([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], shade(color, 0.78)),
        # +Z 面（正面）
        ([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], shade(color, 0.62)),
    ]

    faces = []
    for pts, fill in quads:
        depth = sum(EYE[0] * p[0] + EYE[1] * p[1] + EYE[2] * p[2] for p in pts) / 4.0
        poly = " ".join("%.1f,%.1f" % project(p, origin) for p in pts)
        faces.append((depth, poly, fill))
    return faces


def render(shape, origin, footprint=None):
    out = []
    if footprint:
        out.append(f'<polygon points="{footprint_polygon(footprint, origin)}" fill="none" '
                   f'stroke="#b9ab8e" stroke-width="1" stroke-dasharray="4 3"/>')
    faces = []
    for part in shape["parts"]:
        faces.extend(box_faces(part, origin))
    faces.sort(key=lambda f: f[0])   # 远的先画，近的压在上面
    for _, poly, fill in faces:
        out.append(f'<polygon points="{poly}" fill="{fill}" stroke="rgba(0,0,0,0.18)" stroke-width="0.6"/>')
    return out


def main():
    out_path = os.path.join(ROOT, "Tools/furniture_preview.svg")
    only = None
    args = sys.argv[1:]
    for i, a in enumerate(args):
        if a == "-o" and i + 1 < len(args):
            out_path = args[i + 1]
        if a == "--only" and i + 1 < len(args):
            only = set(args[i + 1].split(","))

    shapes = json.load(open(SHAPE_JSON, encoding="utf-8"))["shapes"]
    footprints = load_footprints()
    if only:
        shapes = [s for s in shapes if s["id"] in only]

    rows = math.ceil(len(shapes) / COLS)
    width = COLS * CELL_W
    height = rows * CELL_H + 40

    body = [f'<rect x="0" y="0" width="{width}" height="{height}" fill="#f5f1e8"/>']
    for i, shape in enumerate(shapes):
        col, row = i % COLS, i // COLS
        cx = col * CELL_W + CELL_W / 2
        cy = row * CELL_H + CELL_H - 60
        body.extend(render(shape, (cx, cy), footprints.get(shape["id"])))
        body.append(
            f'<text x="{cx}" y="{row * CELL_H + 24}" text-anchor="middle" '
            f'font-family="Segoe UI, Microsoft YaHei, sans-serif" font-size="13" fill="#3a3226">'
            f'{shape["id"]} · {len(shape["parts"])} 件 · 占地 {int(footprints.get(shape["id"], (0, 0))[0])}×{int(footprints.get(shape["id"], (0, 0))[1])}</text>')

    svg = (
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
        f'viewBox="0 0 {width} {height}">\n' + "\n".join(body) + "\n</svg>\n")

    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(svg)
    print(f"已输出 {out_path}（{len(shapes)} 件家具，{width}×{height}）")


if __name__ == "__main__":
    main()
