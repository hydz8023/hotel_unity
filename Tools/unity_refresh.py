#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""脚本跑完后自动调 Unity 刷新的公共入口（2026-12-29 老板要求：脚本跑完直接刷新，不用手动触发）。

各生成脚本（Blender 建模 / 家具 prefab / 壳烘焙 / UI 预制体）写盘后调 `run_unity_method(...)`：
  - 调 `Unity.exe -batchMode -projectPath <工程> -executeMethod <方法> -logFile Temp/<日志> -quit`；
  - 找 Unity 的顺序：环境变量 UNITY_EXE → Unity Hub 安装目录（版本号最高的）→ PATH；
  - 检测到 **Unity 编辑器正打开着工程** 时不跑批处理（工程被锁会失败），提示切回 Unity（会自动导入）；
  - 环境变量 `HOTEL_NO_UNITY_REFRESH=1`（或脚本自己的 `--no-refresh`）可跳过；
  - 失败不抛异常：只打印日志摘要，不打断脚本本身的成功结果。

可用方法（Assets/Editor 里的静态入口）：
  - `FurnitureGenerator.RefreshPrefabs`：按 FBX/外观表重建家具 prefab（FurnitureGenerator.cs）
  - `AssetRefreshRunner.Refresh`：只做 AssetDatabase.Refresh 同步导入（AssetRefreshRunner.cs）
"""
import os
import re
import shutil
import subprocess
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SKIP_ENV = "HOTEL_NO_UNITY_REFRESH"


def find_unity_exe():
    env = os.environ.get("UNITY_EXE")
    if env and os.path.isfile(env):
        return env

    candidates = []
    roots = [
        os.environ.get("ProgramFiles", r"C:\Program Files"),
        r"C:\Program Files",
        r"C:\Program Files (x86)",
        r"D:\Program Files",
        r"E:\Program Files",
    ]
    seen = set()
    for base in roots:
        if not base or base in seen:
            continue
        seen.add(base)
        hub = os.path.join(base, "Unity", "Hub", "Editor")
        if not os.path.isdir(hub):
            continue
        for ver in os.listdir(hub):
            exe = os.path.join(hub, ver, "Editor", "Unity.exe")
            if os.path.isfile(exe):
                candidates.append((ver, exe))
    if candidates:
        # 2022.3.14f1c1 这类版本号取数字段排序，最高版本优先
        candidates.sort(key=lambda t: [int(p) for p in re.findall(r"\d+", t[0])])
        return candidates[-1][1]
    return shutil.which("Unity.exe") or shutil.which("Unity")


def unity_editor_running():
    """本机有没有 Unity.exe 进程（编辑器打开着工程时批处理跑不了）。"""
    if os.name != "nt":
        return False
    try:
        out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Unity.exe", "/NH"],
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=15)
        return "unity.exe" in out.stdout.decode("utf-8", errors="ignore").lower()
    except Exception:
        return False


def _print_log_excerpt(log_path, keywords, limit=6):
    if not os.path.isfile(log_path):
        return
    hits = []
    try:
        with open(log_path, encoding="utf-8", errors="ignore") as f:
            for line in f:
                if any(k in line for k in keywords):
                    hits.append(line.rstrip())
                    if len(hits) >= limit:
                        break
    except OSError:
        return
    for line in hits:
        print("    " + line[:200])


def run_unity_method(method, log_name=None, title=None, timeout=1800):
    """跑一个 Unity 批处理静态方法。成功返回 True；被跳过/失败返回 False（不抛异常）。"""
    if os.environ.get(SKIP_ENV, "").strip().lower() in ("1", "true", "yes"):
        print("[刷新] 已设 %s=1，跳过自动刷新（%s）" % (SKIP_ENV, method))
        return False

    if unity_editor_running():
        print("[刷新] Unity 编辑器正开着工程，先不跑批处理（%s）；切回 Unity 会自动导入，或关掉编辑器后重跑脚本。"
              % method)
        return False

    exe = find_unity_exe()
    if not exe:
        print("[刷新] 找不到 Unity.exe，跳过自动刷新（%s）；可设环境变量 UNITY_EXE 指定。" % method)
        return False

    log_path = os.path.join(ROOT, "Temp", log_name or "batch_refresh.log")
    os.makedirs(os.path.dirname(log_path), exist_ok=True)
    cmd = [
        exe, "-batchMode", "-projectPath", ROOT,
        "-executeMethod", method, "-logFile", log_path, "-quit",
    ]
    print("[刷新] %s（%s）…" % (title or method, method))
    t0 = time.time()
    try:
        proc = subprocess.run(cmd, timeout=timeout)
    except subprocess.TimeoutExpired:
        print("[刷新] 超时（%d 秒）：%s" % (timeout, os.path.relpath(log_path, ROOT)))
        return False

    elapsed = time.time() - t0
    rel_log = os.path.relpath(log_path, ROOT)
    if proc.returncode != 0:
        print("[刷新] 失败（退出码 %d，%.0f 秒），日志：%s" % (proc.returncode, elapsed, rel_log))
        _print_log_excerpt(log_path, ("error CS", "Exception", "NullReference", "Error:"))
        return False

    print("[刷新] 完成（%.0f 秒），日志：%s" % (elapsed, rel_log))
    _print_log_excerpt(log_path, ("[FurnitureGenerator]", "[InnShellBaker]", "[AssetRefreshRunner]"))
    return True


if __name__ == "__main__":
    # 手动用：python Tools/unity_refresh.py <executeMethod> [日志文件名]
    import sys
    if len(sys.argv) < 2:
        print("用法：python Tools/unity_refresh.py <executeMethod> [日志文件名]")
        sys.exit(2)
    ok = run_unity_method(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
    sys.exit(0 if ok else 1)
