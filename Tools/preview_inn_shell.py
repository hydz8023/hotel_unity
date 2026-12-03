#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
把 InnShellLayout 的零件表（JSON）画成等距预览图，纯标准库输出 SVG。

用途：不开 Unity 也能判断「墙会不会挡住地面、门开在哪儿、招牌挂高了没有」。
相机参数照抄场景里的 Main Camera（俯角约 31°、从 (-X,-Z) 象限看），
所以图上被挡住的地方，进游戏也一样被挡住。

用法：
  # 1) 先用小工具导出零件表（Unity 那边由 InnShell 直接消费同一个 Build()）
  cd /tmp/shell_dump && dotnet run -- 5 5 inn_shell.json
  # 2) 画图
  python Tools/preview_inn_shell.py inn_shell.json
"""

import json
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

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
    "tile": (0.335, 0.352, 0.375),
}

# 场景相机：position (-11.71, 11.22, -14.17) 看向原点
EYE = (-11.71, 11.22, -14.17)
SCALE = 140.0


def norm(v):
    l = math.sqrt(sum(c * c for c in v))
    return tuple(c / l for c in v)


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


FWD = norm(tuple(-c for c in EYE))
RIGHT = norm(cross((0.0, 1.0, 0.0), FWD))
UP = norm(cross(FWD, RIGHT))


def project(p, origin, scale=None):
    s = SCALE if scale is None else scale
    return (origin[0] + dot(p, RIGHT) * s, origin[1] - dot(p, UP) * s)


def part_corners(part):
    """零件的 8 个角（含旋转），用来算画面范围 / 自动取景。"""
    hx, hy, hz = part["sx"] / 2.0, part["sy"] / 2.0, part["sz"] / 2.0
    out = []
    for dx in (-hx, hx):
        for dy in (-hy, hy):
            for dz in (-hz, hz):
                out.append(rotate((part["x"] + dx, part["y"] + dy, part["z"] + dz), part))
    return out


def fit_view(parts, width, height, margin=70):
    """按所有零件的投影范围自动定缩放和原点，扩建到 9×9 也不会画到框外。"""
    xs, ys = [], []
    for part in parts:
        if part.get("color") == "text":
            continue
        for c in part_corners(part):
            xs.append(dot(c, RIGHT))
            ys.append(-dot(c, UP))
    span_x = max(xs) - min(xs) or 1.0
    span_y = max(ys) - min(ys) or 1.0
    scale = min((width - margin * 2) / span_x, (height - margin * 2) / span_y)
    origin = (margin - min(xs) * scale, margin - min(ys) * scale)
    return scale, origin


def shade(color, factor):
    return "#%02x%02x%02x" % tuple(
        int(min(1.0, max(0.0, c * factor)) * 255) for c in color)


def rotate(p, part):
    """绕零件中心按 X→Y→Z 顺序转（和 Unity 的欧拉角一致）。"""
    x, y, z = p
    rx, ry, rz = (math.radians(part.get(k, 0.0)) for k in ("rx", "ry", "rz"))

    if rx:
        c, s = math.cos(rx), math.sin(rx)
        y, z = y * c - z * s, y * s + z * c
    if ry:
        c, s = math.cos(ry), math.sin(ry)
        x, z = x * c + z * s, -x * s + z * c
    if rz:
        c, s = math.cos(rz), math.sin(rz)
        x, y = x * c - y * s, x * s + y * c
    return (x, y, z)


def box_faces(part, origin, scale):
    cx, cy, cz = part["x"], part["y"], part["z"]
    hx, hy, hz = part["sx"] / 2.0, part["sy"] / 2.0, part["sz"] / 2.0
    color = PALETTE.get(part.get("color"), (0.7, 0.7, 0.7))

    def pt(dx, dy, dz):
        return rotate((cx + dx, cy + dy, cz + dz), part)

    # 只画朝向相机的三个面：-X / -Z / +Y
    quads = [
        ([(pt(-hx, hy, -hz)), (pt(hx, hy, -hz)), (pt(hx, hy, hz)), (pt(-hx, hy, hz))], shade(color, 1.0)),
        ([(pt(-hx, -hy, -hz)), (pt(-hx, hy, -hz)), (pt(-hx, hy, hz)), (pt(-hx, -hy, hz))], shade(color, 0.72)),
        ([(pt(-hx, -hy, -hz)), (pt(hx, -hy, -hz)), (pt(hx, hy, -hz)), (pt(-hx, hy, -hz))], shade(color, 0.58)),
    ]

    faces = []
    for pts, fill in quads:
        depth = sum(dot(p, FWD) for p in pts) / 4.0
        poly = " ".join("%.1f,%.1f" % project(p, origin, scale) for p in pts)
        faces.append((depth, poly, fill))
    return faces


def draw_ground(parts, grid_w, grid_h, origin, scale):
    out = []
    # 地面（比栅格大一圈，和场景里那块 Plane 一样是 20×20）
    half = 10.0
    corners = [(-half, -0.01, -half), (half, -0.01, -half), (half, -0.01, half), (-half, -0.01, half)]
    poly = " ".join("%.1f,%.1f" % project(c, origin, scale) for c in corners)
    out.append(f'<polygon points="{poly}" fill="#6b6152" stroke="none"/>')

    # 栅格虚线：用来判断有没有东西侵入可摆家具的范围
    hx, hz = grid_w / 2.0, grid_h / 2.0
    gc = [(-hx, 0.03, -hz), (hx, 0.03, -hz), (hx, 0.03, hz), (-hx, 0.03, hz)]
    poly = " ".join("%.1f,%.1f" % project(c, origin, scale) for c in gc)
    out.append(f'<polygon points="{poly}" fill="none" stroke="#f0d98a" stroke-width="1.4" '
               f'stroke-dasharray="7 5"/>')
    return out


def render(parts, grid_w, grid_h, origin, scale, show_labels=False):
    out = draw_ground(parts, grid_w, grid_h, origin, scale)
    faces = []
    labels = []
    for part in parts:
        if part.get("color") == "text":
            labels.append(part)
            continue
        faces.extend(box_faces(part, origin, scale))
    faces.sort(key=lambda f: -f[0])      # 远的先画（深度大的先画）
    for _, poly, fill in faces:
        out.append(f'<polygon points="{poly}" fill="{fill}" stroke="rgba(0,0,0,0.22)" stroke-width="0.5"/>')

    for part in labels:
        x, y = project((part["x"], part["y"], part["z"]), origin, scale)
        size = max(9, part["sy"] * scale * 0.55)
        out.append(f'<text x="{x:.1f}" y="{y + size * 0.35:.1f}" text-anchor="middle" '
                   f'font-family="Microsoft YaHei, Segoe UI, sans-serif" font-size="{size:.0f}" '
                   f'fill="#f2cf7a" letter-spacing="{size * 0.12:.1f}">{part.get("text", "")}</text>')

    if show_labels:
        for part in parts:
            if part.get("color") == "text" or not part["name"].startswith(("wall_", "plinth_", "beam_", "roof_", "banner_")):
                continue
            x, y = project((part["x"], part["y"] + part["sy"] / 2, part["z"]), origin, scale)
            out.append(f'<text x="{x:.1f}" y="{y:.1f}" text-anchor="middle" '
                       f'font-family="Consolas, monospace" font-size="9" fill="#2b2419">{part["name"]}</text>')
    return out


def main():
    json_path = sys.argv[1] if len(sys.argv) > 1 else "inn_shell.json"
    out_path = sys.argv[2] if len(sys.argv) > 2 else os.path.join(ROOT, "Tools/inn_shell_preview.svg")
    show_labels = "--labels" in sys.argv

    data = json.load(open(json_path, encoding="utf-8"))
    parts = data["parts"]
    gw, gh = data["gridW"], data["gridH"]

    width, height = 1500, 1150
    scale, origin = fit_view(parts, width, height)

    body = [f'<rect x="0" y="0" width="{width}" height="{height}" fill="#20242b"/>']
    body.extend(render(parts, gw, gh, origin, scale, show_labels))
    body.append(
        f'<text x="24" y="34" font-family="Microsoft YaHei, Segoe UI, sans-serif" '
        f'font-size="16" fill="#d9cfae">客栈建筑预览 · 栅格 {gw}×{gh} · {len(parts)} 件 · '
        f'黄虚线 = 可摆家具范围</text>')

    svg = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
           f'viewBox="0 0 {width} {height}">\n' + "\n".join(body) + "\n</svg>\n")
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(svg)
    print(f"已输出 {out_path}（{len(parts)} 件）")


if __name__ == "__main__":
    main()
