#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
生成人物模型配色材质 Assets/Materials/Characters/<key>.mat（+ .meta）。

人物模型由 Tools/blender/build_character_models.py 程序化生成；
Blender 里材质名就是这里的键，Unity 侧 CharacterModelPostprocessor 按名字
映射回本目录材质。复用家具调色板的色值，另补肤色 / 发色 / 几种布料。

用法：
  python Tools/gen_character_materials.py          # 生成（已有 .meta 复用 GUID）
  python Tools/gen_character_materials.py --check  # 只校验不改文件
"""
import hashlib
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MAT_DIR = os.path.join(ROOT, "Assets/Materials/Characters")

STD_SHADER = "{fileID: 46, guid: 0000000000000000f000000000000000, type: 0}"

# key: (color, gloss, metal)
PALETTE = {
    # 与家具调色板同色值，人物独立目录不跟家具耦合
    "cloth_blue":   ((0.26, 0.32, 0.42), 0.06, 0.0),
    "cloth_red":    ((0.60, 0.24, 0.22), 0.06, 0.0),
    "paper_warm":   ((0.94, 0.86, 0.66), 0.22, 0.0),
    "metal":        ((0.42, 0.44, 0.47), 0.66, 0.75),
    "wood_dark":    ((0.32, 0.21, 0.13), 0.12, 0.0),
    "wood_light":   ((0.72, 0.54, 0.35), 0.18, 0.0),
    "wood_mid":     ((0.55, 0.37, 0.24), 0.15, 0.0),
    "lacquer_red":  ((0.55, 0.16, 0.14), 0.55, 0.0),
    "ceramic":      ((0.88, 0.85, 0.78), 0.62, 0.0),
    # 人物专用
    "skin":         ((0.87, 0.69, 0.53), 0.25, 0.0),
    "skin_tan":     ((0.72, 0.53, 0.38), 0.25, 0.0),
    "hair":         ((0.12, 0.10, 0.09), 0.15, 0.0),
    "cloth_white":  ((0.92, 0.89, 0.82), 0.06, 0.0),
    "cloth_green":  ((0.24, 0.42, 0.32), 0.06, 0.0),
    "cloth_purple": ((0.42, 0.24, 0.46), 0.06, 0.0),
    "cloth_yellow": ((0.80, 0.64, 0.28), 0.06, 0.0),
    "cloth_gray":   ((0.45, 0.44, 0.42), 0.06, 0.0),
    "cloth_dark":   ((0.18, 0.17, 0.20), 0.08, 0.0),
    "cloth_brown":  ((0.42, 0.28, 0.16), 0.06, 0.0),
    "leather":      ((0.30, 0.19, 0.12), 0.30, 0.0),
}


def num(v):
    s = f"{v:.4f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def stable_guid(key):
    return hashlib.md5(("hotel_unity/character/" + key).encode("utf-8")).hexdigest()


def material_yaml(name, color, gloss, metal):
    r, g, b = color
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
  m_ValidKeywords: []
  m_InvalidKeywords: []
  m_LightmapFlags: 4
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
    - _EmissionColor: {{r: 0, g: 0, b: 0, a: 1}}
  m_BuildTextureStacks: []
"""


META_TMPL = """fileFormatVersion: 2
guid: {guid}
NativeFormatImporter:
  externalObjects: {{}}
  mainObjectFileID: 2100000
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def main():
    check_only = "--check" in sys.argv
    os.makedirs(MAT_DIR, exist_ok=True)
    problems = []
    for key, (color, gloss, metal) in PALETTE.items():
        path = os.path.join(MAT_DIR, key + ".mat")
        meta = path + ".meta"
        if check_only:
            if not os.path.exists(path):
                problems.append("缺材质 " + key)
            elif key not in open(path, encoding="utf-8").read():
                problems.append("材质名不对 " + key)
            continue
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(material_yaml(key, color, gloss, metal))
        if not os.path.exists(meta):
            with open(meta, "w", encoding="utf-8", newline="\n") as f:
                f.write(META_TMPL.format(guid=stable_guid(key)))
    if check_only:
        if problems:
            print("问题：", "; ".join(problems))
            sys.exit(1)
        print(f"人物材质 {len(PALETTE)} 个齐全")
    else:
        print(f"已生成/更新 {len(PALETTE)} 个人物材质 -> {MAT_DIR}")


if __name__ == "__main__":
    main()
