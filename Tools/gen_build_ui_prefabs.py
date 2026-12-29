#!/usr/bin/env python3
"""生成建造 UI 预制体（不依赖 Unity 编辑器）。

产物：
  1. Assets/Prefabs/UI/BuildPanel.prefab（+ .meta）：两级选择面板
       BuildPanel
       └ root
         ├ bg
         ├ txt_title / txt_money / btn_close
         ├ tra_typeStep（第 1 级：建筑类型）
         │   ├ txt_typeHint
         │   └ tra_typeGrid（GridLayoutGroup，3 列）
         │       └ btn_type（模板，inactive）─ Label
         ├ tra_itemStep（第 2 级：具体建筑，初始 inactive）
         │   ├ btn_back ─ Label
         │   ├ txt_itemTitle
         │   └ scroll_items ─ Viewport(RectMask2D) ─ Content(VLG+CSF)
         │       └ btn_item（模板，inactive）─ Name / Function / Price
         └ txt_message
  2. 给 Assets/Prefabs/UI/HUDPanel.prefab 追加「建造」按钮 btn_build 并绑定到 HUDPanel 组件。

节点命名遵守 Assets/Editor/UI/UIPanelCodeGenerator.cs 的前缀规则，
在 Unity 里对该预制体右键「生成UIPanel代码」会刷出与 BuildPanelBase.cs 相同的字段。

用法：python Tools/gen_build_ui_prefabs.py
"""
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UI_DIR = os.path.join(ROOT, "Assets", "Prefabs", "UI")

BUILD_PANEL_PREFAB = os.path.join(UI_DIR, "BuildPanel.prefab")
BUILD_PANEL_META = BUILD_PANEL_PREFAB + ".meta"
HUD_PANEL_PREFAB = os.path.join(UI_DIR, "HUDPanel.prefab")

BUILD_PANEL_GUID = "b41d9e7c2f6a4d8b9e3c0a5f7d2b6c18"
BUILD_PANEL_SCRIPT_GUID = "b41d9e7c2f6a4d8b9e3c0a5f7d2b6c16"
ROOT_GO_ID = 8410000000000000001

# uGUI 内建脚本 GUID（与 Library/PackageCache/com.unity.ugui@1.0.0 下的 .cs.meta 一致）
GUID_IMAGE = "fe87c0e1cc204ed48ad3b37840f39efc"
GUID_BUTTON = "4e29b1a8efbd4b44bb3f3716e73f07ff"
GUID_TEXT = "5f7201a12d95ffc409449d95f23cf332"
GUID_SCROLL_RECT = "1aa08ab6e0800fa44ae55d278d1423e3"
GUID_RECT_MASK_2D = "3312d7739989d2b4e91e6319e9a96d76"
GUID_VLG = "59f8146938fff824cb5fd77236b75775"
GUID_CSF = "3245ec927659c4140ac4f8d17403cc18"
GUID_GLG = "8a8695521f0d02e499659fee002a26c2"

LINE = "--- !u!{cls} &{fid}"


def fmt(x):
    """Unity YAML 里的浮点写法：整数补成 0 / 1 这类短写法，其余最多 6 位小数。"""
    if isinstance(x, int):
        return str(x)
    if abs(x - round(x)) < 1e-9:
        return str(int(round(x)))
    return ("%.6f" % x).rstrip("0").rstrip(".")


def vec2(x, y):
    return "{{x: {}, y: {}}}".format(fmt(x), fmt(y))


def rect4(x, y, z, w):
    return "{{x: {}, y: {}, z: {}, w: {}}}".format(fmt(x), fmt(y), fmt(z), fmt(w))


def color(r, g, b, a):
    return "{{r: {}, g: {}, b: {}, a: {}}}".format(fmt(r), fmt(g), fmt(b), fmt(a))


def ystr(text):
    """YAML 双引号字符串；非 ASCII 按 Unity 习惯写成 \\uXXXX。"""
    out = ['"']
    for ch in text:
        code = ord(ch)
        if ch == '"':
            out.append('\\"')
        elif ch == "\\":
            out.append("\\\\")
        elif ch == "\n":
            out.append("\\n")
        elif code > 127:
            if code <= 0xFFFF:
                out.append("\\u%04X" % code)
            else:
                code -= 0x10000
                out.append("\\u%04X\\u%04X" % (0xD800 + (code >> 10), 0xDC00 + (code & 0x3FF)))
        else:
            out.append(ch)
    out.append('"')
    return "".join(out)


class Node:
    def __init__(self, name, anchor_min, anchor_max, pivot, pos=None, size=None,
                 offsets=None, active=True):
        self.name = name
        self.anchor_min = anchor_min
        self.anchor_max = anchor_max
        self.pivot = pivot
        self.active = active
        if offsets is not None:
            # offsets = (offsetMin, offsetMax)；换算成 Unity 存的 anchoredPosition / sizeDelta
            (x0, y0), (x1, y1) = offsets
            self.size = (x1 - x0, y1 - y0)
            self.pos = (x0 + pivot[0] * self.size[0], y0 + pivot[1] * self.size[1])
        else:
            self.pos = pos if pos is not None else (0, 0)
            self.size = size if size is not None else (0, 0)
        self.children = []
        self.image = None
        self.button = None
        self.text = None
        self.scroll = None
        self.mask = False
        self.vlg = None
        self.csf = None
        self.glg = None
        self.script = None  # (guid, {field: node_attr})
        self.go_id = None
        self.rt_id = None
        self.image_id = None
        self.button_id = None
        self.text_id = None
        self.scroll_id = None

    def add(self, node):
        self.children.append(node)
        return node

    def find(self, name):
        if self.name == name:
            return self
        for child in self.children:
            found = child.find(name)
            if found is not None:
                return found
        return None


def image(color_rgba, raycast=True):
    return {"color": color_rgba, "raycast": 1 if raycast else 0}


def button(transition=1):
    return {"transition": transition}


def text(content, size=20, align=4, color_rgba=(1, 1, 1, 1), rich=True):
    return {"text": content, "size": size, "align": align, "color": color_rgba, "rich": 1 if rich else 0}


# ── 序列化 ──────────────────────────────────────────────

class PrefabWriter:
    def __init__(self, next_id):
        self._next = next_id
        self.docs = []

    def nid(self):
        self._next += 1
        return self._next

    def assign(self, node):
        node.go_id = self.nid()
        node.rt_id = self.nid()
        if node.image is not None:
            node.image_id = self.nid()
        if node.button is not None:
            node.button_id = self.nid()
        if node.text is not None:
            node.text_id = self.nid()
        if node.scroll is not None:
            node.scroll_id = self.nid()
        for child in node.children:
            self.assign(child)

    # 各组件块 ---------------------------------------------------

    def go_block(self, node, comp_ids):
        lines = [
            LINE.format(cls=1, fid=node.go_id),
            "GameObject:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  serializedVersion: 6",
            "  m_Component:",
        ]
        lines += ["  - component: {fileID: %d}" % cid for cid in comp_ids]
        lines += [
            "  m_Layer: 5",
            "  m_Name: %s" % node.name,
            "  m_TagString: Untagged",
            "  m_Icon: {fileID: 0}",
            "  m_NavMeshLayer: 0",
            "  m_StaticEditorFlags: 0",
            "  m_IsActive: %d" % (1 if node.active else 0),
        ]
        self.docs.append("\n".join(lines))

    def rt_block(self, node, parent):
        lines = [
            LINE.format(cls=224, fid=node.rt_id),
            "RectTransform:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: %d}" % node.go_id,
            "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}",
            "  m_LocalPosition: {x: 0, y: 0, z: 0}",
            "  m_LocalScale: {x: 1, y: 1, z: 1}",
            "  m_ConstrainProportionsScale: 0",
        ]
        if node.children:
            lines.append("  m_Children:")
            lines += ["  - {fileID: %d}" % c.rt_id for c in node.children]
        else:
            lines.append("  m_Children: []")
        lines += [
            "  m_Father: {fileID: %d}" % (parent.rt_id if parent is not None else 0),
            "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
            "  m_AnchorMin: " + vec2(*node.anchor_min),
            "  m_AnchorMax: " + vec2(*node.anchor_max),
            "  m_AnchoredPosition: " + vec2(*node.pos),
            "  m_SizeDelta: " + vec2(*node.size),
            "  m_Pivot: " + vec2(*node.pivot),
        ]
        self.docs.append("\n".join(lines))

    def cr_block(self, cid, go_id):
        self.docs.append("\n".join([
            LINE.format(cls=222, fid=cid),
            "CanvasRenderer:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: %d}" % go_id,
            "  m_CullTransparentMesh: 1",
        ]))

    def mb_header(self, cid, node, guid):
        return [
            LINE.format(cls=114, fid=cid),
            "MonoBehaviour:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: %d}" % node.go_id,
            "  m_Enabled: 1",
            "  m_EditorHideFlags: 0",
            "  m_Script: {fileID: 11500000, guid: %s, type: 3}" % guid,
            "  m_Name: ",
            "  m_EditorClassIdentifier: ",
        ]

    def image_block(self, node):
        p = node.image
        lines = self.mb_header(node.image_id, node, GUID_IMAGE) + [
            "  m_Material: {fileID: 0}",
            "  m_Color: " + color(*p["color"]),
            "  m_RaycastTarget: %d" % p["raycast"],
            "  m_RaycastPadding: {x: 0, y: 0, z: 0, w: 0}",
            "  m_Maskable: 1",
            "  m_OnCullStateChanged:",
            "    m_PersistentCalls:",
            "      m_Calls: []",
            "  m_Sprite: {fileID: 0}",
            "  m_Type: 0",
            "  m_PreserveAspect: 0",
            "  m_FillCenter: 1",
            "  m_FillMethod: 4",
            "  m_FillAmount: 1",
            "  m_FillClockwise: 1",
            "  m_FillOrigin: 0",
            "  m_UseSpriteMesh: 0",
            "  m_PixelsPerUnitMultiplier: 1",
        ]
        self.docs.append("\n".join(lines))

    def button_block(self, node):
        lines = self.mb_header(node.button_id, node, GUID_BUTTON) + [
            "  m_Navigation:",
            "    m_Mode: 3",
            "    m_WrapAround: 0",
            "    m_SelectOnUp: {fileID: 0}",
            "    m_SelectOnDown: {fileID: 0}",
            "    m_SelectOnLeft: {fileID: 0}",
            "    m_SelectOnRight: {fileID: 0}",
            "  m_Transition: %d" % node.button["transition"],
            "  m_Colors:",
            "    m_NormalColor: {r: 1, g: 1, b: 1, a: 1}",
            "    m_HighlightedColor: {r: 0.9607843, g: 0.9607843, b: 0.9607843, a: 1}",
            "    m_PressedColor: {r: 0.78431374, g: 0.78431374, b: 0.78431374, a: 1}",
            "    m_SelectedColor: {r: 0.9607843, g: 0.9607843, b: 0.9607843, a: 1}",
            "    m_DisabledColor: {r: 0.78431374, g: 0.78431374, b: 0.78431374, a: 0.5019608}",
            "    m_ColorMultiplier: 1",
            "    m_FadeDuration: 0.1",
            "  m_SpriteState:",
            "    m_HighlightedSprite: {fileID: 0}",
            "    m_PressedSprite: {fileID: 0}",
            "    m_SelectedSprite: {fileID: 0}",
            "    m_DisabledSprite: {fileID: 0}",
            "  m_AnimationTriggers:",
            "    m_NormalTrigger: Normal",
            "    m_HighlightedTrigger: Highlighted",
            "    m_PressedTrigger: Pressed",
            "    m_SelectedTrigger: Selected",
            "    m_DisabledTrigger: Disabled",
            "  m_Interactable: 1",
            "  m_TargetGraphic: {fileID: %d}" % node.image_id,
            "  m_OnClick:",
            "    m_PersistentCalls:",
            "      m_Calls: []",
        ]
        self.docs.append("\n".join(lines))

    def text_block(self, node):
        p = node.text
        lines = self.mb_header(node.text_id, node, GUID_TEXT) + [
            "  m_Material: {fileID: 0}",
            "  m_Color: " + color(*p["color"]),
            "  m_RaycastTarget: 0",
            "  m_RaycastPadding: {x: 0, y: 0, z: 0, w: 0}",
            "  m_Maskable: 1",
            "  m_OnCullStateChanged:",
            "    m_PersistentCalls:",
            "      m_Calls: []",
            "  m_FontData:",
            "    m_Font: {fileID: 10102, guid: 0000000000000000e000000000000000, type: 0}",
            "    m_FontSize: %d" % p["size"],
            "    m_FontStyle: 0",
            "    m_BestFit: 0",
            "    m_MinSize: 10",
            "    m_MaxSize: 40",
            "    m_Alignment: %d" % p["align"],
            "    m_AlignByGeometry: 0",
            "    m_RichText: %d" % p["rich"],
            "    m_HorizontalOverflow: 0",
            "    m_VerticalOverflow: 0",
            "    m_LineSpacing: 1",
            "  m_Text: " + ystr(p["text"]),
        ]
        self.docs.append("\n".join(lines))

    def scroll_block(self, node):
        p = node.scroll
        lines = self.mb_header(node.scroll_id, node, GUID_SCROLL_RECT) + [
            "  m_Content: {fileID: %d}" % p["content"].rt_id,
            "  m_Horizontal: 0",
            "  m_Vertical: 1",
            "  m_MovementType: 2",
            "  m_Elasticity: 0.1",
            "  m_Inertia: 1",
            "  m_DecelerationRate: 0.135",
            "  m_ScrollSensitivity: 40",
            "  m_Viewport: {fileID: %d}" % p["viewport"].rt_id,
            "  m_HorizontalScrollbar: {fileID: 0}",
            "  m_VerticalScrollbar: {fileID: 0}",
            "  m_HorizontalScrollbarVisibility: 0",
            "  m_VerticalScrollbarVisibility: 0",
            "  m_HorizontalScrollbarSpacing: 0",
            "  m_VerticalScrollbarSpacing: 0",
            "  m_OnValueChanged:",
            "    m_PersistentCalls:",
            "      m_Calls: []",
        ]
        self.docs.append("\n".join(lines))

    def mask_block(self, node):
        cid = self.nid()
        if self._comp_ids_stack is not None:
            self._comp_ids_stack.append(cid)
        lines = self.mb_header(cid, node, GUID_RECT_MASK_2D) + [
            "  m_Padding: {x: 0, y: 0, z: 0, w: 0}",
            "  m_Softness: {x: 0, y: 0}",
        ]
        self.docs.append("\n".join(lines))

    def vlg_block(self, node):
        p = node.vlg
        cid = self.nid()
        self._comp_ids_stack.append(cid)
        lines = self.mb_header(cid, node, GUID_VLG) + [
            "  m_Padding:",
            "    m_Left: %d" % p["padding"],
            "    m_Right: %d" % p["padding"],
            "    m_Top: %d" % p["padding"],
            "    m_Bottom: %d" % p["padding"],
            "  m_ChildAlignment: %d" % p["align"],
            "  m_Spacing: %d" % p["spacing"],
            "  m_ChildForceExpandWidth: %d" % p["expand_width"],
            "  m_ChildForceExpandHeight: %d" % p["expand_height"],
            "  m_ChildControlWidth: %d" % p["control_width"],
            "  m_ChildControlHeight: %d" % p["control_height"],
            "  m_ChildScaleWidth: 0",
            "  m_ChildScaleHeight: 0",
            "  m_ReverseArrangement: 0",
        ]
        self.docs.append("\n".join(lines))

    def csf_block(self, node):
        cid = self.nid()
        self._comp_ids_stack.append(cid)
        lines = self.mb_header(cid, node, GUID_CSF) + [
            "  m_HorizontalFit: 0",
            "  m_VerticalFit: 2",
        ]
        self.docs.append("\n".join(lines))

    def glg_block(self, node):
        p = node.glg
        cid = self.nid()
        self._comp_ids_stack.append(cid)
        lines = self.mb_header(cid, node, GUID_GLG) + [
            "  m_Padding:",
            "    m_Left: %d" % p["padding"],
            "    m_Right: %d" % p["padding"],
            "    m_Top: %d" % p["padding"],
            "    m_Bottom: %d" % p["padding"],
            "  m_ChildAlignment: %d" % p["align"],
            "  m_StartCorner: 0",
            "  m_StartAxis: 0",
            "  m_CellSize: " + vec2(*p["cell"]),
            "  m_Spacing: " + vec2(*p["spacing"]),
            "  m_Constraint: 1",
            "  m_ConstraintCount: %d" % p["columns"],
        ]
        self.docs.append("\n".join(lines))

    def script_block(self, node):
        guid, fields = node.script
        cid = self.nid()
        self._comp_ids_stack.append(cid)
        lines = self.mb_header(cid, node, guid)
        for field, value in fields.items():
            if value is None:
                lines.append("  %s: {fileID: 0}" % field)
            else:
                lines.append("  %s: {fileID: %d}" % (field, self._resolve_field(node, value)))
        self.docs.append("\n".join(lines))

    def _resolve_field(self, owner, value):
        if callable(value):
            return value(owner)
        return value

    _comp_ids_stack = None

    def write(self, root):
        self.assign(root)
        self._collect(root, None, [root.prefab_name if hasattr(root, "prefab_name") else ""])
        flat = []
        self._walk(root, None, flat)
        return flat

    def _pre(self, node):
        node._pending_mb = []

    def _emit(self, node, parent):
        # 组件顺序：RectTransform → CanvasRenderer → Image → Button → Text → 布局/遮罩/滚动 → 脚本
        comp_ids = [node.rt_id]
        if node.image is not None or node.text is not None:
            comp_ids.append(self.nid())  # CanvasRenderer
            node._cr_id = comp_ids[-1]
        if node.image is not None:
            comp_ids.append(node.image_id)
        if node.button is not None:
            comp_ids.append(node.button_id)
        if node.text is not None:
            comp_ids.append(node.text_id)

        layout_ids = []
        self._comp_ids_stack = layout_ids
        self._emit_layout_docs(node)
        self._comp_ids_stack = None
        comp_ids += layout_ids

        if node.scroll is not None:
            comp_ids.append(node.scroll_id)

        if node.script is not None:
            script_ids = []
            self._comp_ids_stack = script_ids
            self.script_block(node)
            self._comp_ids_stack = None
            comp_ids += script_ids

        self.go_block(node, comp_ids)
        self.rt_block(node, parent)
        if node.image is not None or node.text is not None:
            self.cr_block(node._cr_id, node.go_id)
        if node.image is not None:
            self.image_block(node)
        if node.button is not None:
            self.button_block(node)
        if node.text is not None:
            self.text_block(node)
        if node.scroll is not None:
            self.scroll_block(node)
        for child in node.children:
            self._emit(child, node)

    def _emit_layout_docs(self, node):
        if node.mask:
            self.mask_block(node)
        if node.vlg is not None:
            self.vlg_block(node)
        if node.csf is not None:
            self.csf_block(node)
        if node.glg is not None:
            self.glg_block(node)


# ── BuildPanel 预制体 ───────────────────────────────────

def build_build_panel():
    # 根：铺满父级（UIManager 把它挂在 PopupLayer 下）
    root = Node("BuildPanel", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0))

    # 窗口 760×640 居中
    win = root.add(Node("root", (0.5, 0.5), (0.5, 0.5), (0.5, 0.5), pos=(0, 0), size=(760, 640)))

    bg = win.add(Node("bg", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0)))
    bg.image = image((0.12941177, 0.12941177, 0.16078432, 1), raycast=True)

    title = win.add(Node("txt_title", (0.5, 1), (0.5, 1), (0.5, 0.5), pos=(0, -26), size=(240, 40)))
    title.text = text("建造", size=30, align=4)

    money = win.add(Node("txt_money", (0, 1), (0, 1), (0, 0.5), pos=(20, -26), size=(340, 34)))
    money.text = text("银两：0", size=20, align=3)

    close = win.add(Node("btn_close", (1, 1), (1, 1), (1, 1), pos=(0, -2), size=(96, 38)))
    close.image = image((0.25, 0.45, 0.25, 1), raycast=True)
    close.button = button(transition=1)
    close_label = close.add(Node("Label", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0)))
    close_label.text = text("关闭", size=19, align=4)

    # 第 1 级：建筑类型
    type_step = win.add(Node("tra_typeStep", (0, 0), (1, 1), (0.5, 0.5),
                             offsets=((20, 46), (-20, -64))))
    hint = type_step.add(Node("txt_typeHint", (0.5, 1), (0.5, 1), (0.5, 1), pos=(0, -6), size=(420, 32)))
    hint.text = text("选择建筑类型", size=22, align=4, color_rgba=(0.95, 0.86, 0.66, 1))

    grid = type_step.add(Node("tra_typeGrid", (0, 0), (1, 1), (0.5, 0.5),
                              offsets=((16, 10), (-16, -50))))
    grid.glg = {"padding": 0, "align": 1, "cell": (216, 110), "spacing": (18, 16), "columns": 3}

    type_tpl = grid.add(Node("btn_type", (0, 0), (0, 0), (0.5, 0.5), pos=(0, 0), size=(216, 110),
                             active=False))
    type_tpl.image = image((0.22, 0.22, 0.26, 1), raycast=True)
    type_tpl.button = button(transition=0)
    type_label = type_tpl.add(Node("Label", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0)))
    type_label.text = text("类型", size=22, align=4)

    # 第 2 级：具体建筑（初始隐藏，点类型后由 BuildPanel 打开）
    item_step = win.add(Node("tra_itemStep", (0, 0), (1, 1), (0.5, 0.5),
                             offsets=((20, 46), (-20, -64)), active=False))
    back = item_step.add(Node("btn_back", (0, 1), (0, 1), (0, 1), pos=(0, -2), size=(96, 36)))
    back.image = image((0.3, 0.3, 0.36, 1), raycast=True)
    back.button = button(transition=1)
    back_label = back.add(Node("Label", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0)))
    back_label.text = text("返回", size=18, align=4)

    item_title = item_step.add(Node("txt_itemTitle", (0.5, 1), (0.5, 1), (0.5, 1), pos=(0, -2), size=(420, 36)))
    item_title.text = text("建筑", size=24, align=4)

    scroll = item_step.add(Node("scroll_items", (0, 0), (1, 1), (0.5, 0.5),
                                offsets=((0, 0), (0, -46))))
    scroll.image = image((0.09, 0.09, 0.11, 0.9), raycast=True)

    viewport = scroll.add(Node("Viewport", (0, 0), (1, 1), (0.5, 0.5), pos=(0, 0), size=(0, 0)))
    viewport.mask = True

    content = viewport.add(Node("Content", (0, 1), (1, 1), (0.5, 1), pos=(0, 0), size=(0, 0)))
    content.vlg = {"padding": 8, "align": 1, "spacing": 8, "expand_width": 1, "expand_height": 0,
                   "control_width": 1, "control_height": 0}
    content.csf = {"vertical": 2}

    scroll.scroll = {"content": content, "viewport": viewport}

    item_tpl = content.add(Node("btn_item", (0, 1), (1, 1), (0.5, 1), pos=(0, 0), size=(0, 84),
                                active=False))
    item_tpl.image = image((0.22, 0.22, 0.26, 1), raycast=True)
    item_tpl.button = button(transition=0)

    name = item_tpl.add(Node("Name", (0, 0.5), (0.62, 1), (0.5, 0.5),
                             offsets=((18, -2), (0, -8))))
    name.text = text("建筑名", size=21, align=6)

    function = item_tpl.add(Node("Function", (0, 0), (0.62, 0.5), (0.5, 0.5),
                                 offsets=((18, 6), (0, 2))))
    function.text = text("", size=15, align=0, color_rgba=(0.72, 0.78, 0.72, 1))

    price = item_tpl.add(Node("Price", (0.62, 0), (1, 1), (0.5, 0.5),
                              offsets=((0, 0), (-16, 0))))
    price.text = text("0 两", size=21, align=5)

    msg = win.add(Node("txt_message", (0.5, 0), (0.5, 0), (0.5, 0.5), pos=(0, 17), size=(560, 30)))
    msg.text = text("", size=20, align=4, color_rgba=(1, 0.85, 0.4, 1))

    # 脚本绑定（字段名与 BuildPanelBase 一致；子节点查找在 assign 之后做）
    def ref(name, attr):
        def resolve(_owner):
            found = root.find(name)
            assert found is not None, name
            return getattr(found, attr)
        return resolve

    root.script = (BUILD_PANEL_SCRIPT_GUID, {
        "backButton": ref("btn_back", "button_id"),
        "closeButton": ref("btn_close", "button_id"),
        "itemButton": ref("btn_item", "button_id"),
        "itemsScrollRect": ref("scroll_items", "scroll_id"),
        "itemTitleText": ref("txt_itemTitle", "text_id"),
        "messageText": ref("txt_message", "text_id"),
        "moneyText": ref("txt_money", "text_id"),
        "titleText": ref("txt_title", "text_id"),
        "typeButton": ref("btn_type", "button_id"),
        "typeGridRectTransform": ref("tra_typeGrid", "rt_id"),
        "typeHintText": ref("txt_typeHint", "text_id"),
        "typeStepRectTransform": ref("tra_typeStep", "rt_id"),
        "itemStepRectTransform": ref("tra_itemStep", "rt_id"),
        "database": None,
        "placementPreview": None,
    })

    # 根 GameObject 固定用 8410000000000000001（场景里的 UIManager.buildPrefab 按它引用）
    w = PrefabWriter(ROOT_GO_ID - 1)
    w.assign(root)
    w._emit(root, None)
    body = "\n".join(w.docs)
    return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n" + body + "\n"


# ── HUD 预制体：追加「建造」按钮 ─────────────────────────

HUD_BTN_IDS = {
    "go": 8400000000000000001,
    "rt": 8400000000000000002,
    "cr": 8400000000000000003,
    "img": 8400000000000000004,
    "btn": 8400000000000000005,
    "lbl_go": 8400000000000000006,
    "lbl_rt": 8400000000000000007,
    "lbl_cr": 8400000000000000008,
    "lbl_txt": 8400000000000000009,
}

HUD_BUTTON_BLOCK = """--- !u!1 &{go}
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  serializedVersion: 6
  m_Component:
  - component: {{fileID: {rt}}}
  - component: {{fileID: {cr}}}
  - component: {{fileID: {img}}}
  - component: {{fileID: {btn}}}
  m_Layer: 5
  m_Name: btn_build
  m_TagString: Untagged
  m_Icon: {{fileID: 0}}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
--- !u!224 &{rt}
RectTransform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalPosition: {{x: 0, y: 0, z: 0}}
  m_LocalScale: {{x: 1, y: 1, z: 1}}
  m_ConstrainProportionsScale: 0
  m_Children:
  - {{fileID: {lbl_rt}}}
  m_Father: {{fileID: 2493786978466873209}}
  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}
  m_AnchorMin: {{x: 0, y: 1}}
  m_AnchorMax: {{x: 0, y: 1}}
  m_AnchoredPosition: {{x: 240, y: -208}}
  m_SizeDelta: {{x: 420, y: 36}}
  m_Pivot: {{x: 0.5, y: 0.5}}
--- !u!222 &{cr}
CanvasRenderer:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_CullTransparentMesh: 1
--- !u!114 &{img}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {guid_img}, type: 3}}
  m_Name: 
  m_EditorClassIdentifier: 
  m_Material: {{fileID: 0}}
  m_Color: {{r: 0.82, g: 0.66, b: 0.32, a: 1}}
  m_RaycastTarget: 1
  m_RaycastPadding: {{x: 0, y: 0, z: 0, w: 0}}
  m_Maskable: 1
  m_OnCullStateChanged:
    m_PersistentCalls:
      m_Calls: []
  m_Sprite: {{fileID: 0}}
  m_Type: 0
  m_PreserveAspect: 0
  m_FillCenter: 1
  m_FillMethod: 4
  m_FillAmount: 1
  m_FillClockwise: 1
  m_FillOrigin: 0
  m_UseSpriteMesh: 0
  m_PixelsPerUnitMultiplier: 1
--- !u!114 &{btn}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {guid_btn}, type: 3}}
  m_Name: 
  m_EditorClassIdentifier: 
  m_Navigation:
    m_Mode: 3
    m_WrapAround: 0
    m_SelectOnUp: {{fileID: 0}}
    m_SelectOnDown: {{fileID: 0}}
    m_SelectOnLeft: {{fileID: 0}}
    m_SelectOnRight: {{fileID: 0}}
  m_Transition: 1
  m_Colors:
    m_NormalColor: {{r: 1, g: 1, b: 1, a: 1}}
    m_HighlightedColor: {{r: 0.9607843, g: 0.9607843, b: 0.9607843, a: 1}}
    m_PressedColor: {{r: 0.78431374, g: 0.78431374, b: 0.78431374, a: 1}}
    m_SelectedColor: {{r: 0.9607843, g: 0.9607843, b: 0.9607843, a: 1}}
    m_DisabledColor: {{r: 0.78431374, g: 0.78431374, b: 0.78431374, a: 0.5019608}}
    m_ColorMultiplier: 1
    m_FadeDuration: 0.1
  m_SpriteState:
    m_HighlightedSprite: {{fileID: 0}}
    m_PressedSprite: {{fileID: 0}}
    m_SelectedSprite: {{fileID: 0}}
    m_DisabledSprite: {{fileID: 0}}
  m_AnimationTriggers:
    m_NormalTrigger: Normal
    m_HighlightedTrigger: Highlighted
    m_PressedTrigger: Pressed
    m_SelectedTrigger: Selected
    m_DisabledTrigger: Disabled
  m_Interactable: 1
  m_TargetGraphic: {{fileID: {img}}}
  m_OnClick:
    m_PersistentCalls:
      m_Calls: []
--- !u!1 &{lbl_go}
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  serializedVersion: 6
  m_Component:
  - component: {{fileID: {lbl_rt}}}
  - component: {{fileID: {lbl_cr}}}
  - component: {{fileID: {lbl_txt}}}
  m_Layer: 5
  m_Name: Label
  m_TagString: Untagged
  m_Icon: {{fileID: 0}}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
--- !u!224 &{lbl_rt}
RectTransform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {lbl_go}}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalPosition: {{x: 0, y: 0, z: 0}}
  m_LocalScale: {{x: 1, y: 1, z: 1}}
  m_ConstrainProportionsScale: 0
  m_Children: []
  m_Father: {{fileID: {rt}}}
  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}
  m_AnchorMin: {{x: 0, y: 0}}
  m_AnchorMax: {{x: 1, y: 1}}
  m_AnchoredPosition: {{x: 0, y: 0}}
  m_SizeDelta: {{x: 0, y: 0}}
  m_Pivot: {{x: 0.5, y: 0.5}}
--- !u!222 &{lbl_cr}
CanvasRenderer:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {lbl_go}}}
  m_CullTransparentMesh: 1
--- !u!114 &{lbl_txt}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {lbl_go}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {guid_txt}, type: 3}}
  m_Name: 
  m_EditorClassIdentifier: 
  m_Material: {{fileID: 0}}
  m_Color: {{r: 0.15, g: 0.12, b: 0.08, a: 1}}
  m_RaycastTarget: 0
  m_RaycastPadding: {{x: 0, y: 0, z: 0, w: 0}}
  m_Maskable: 1
  m_OnCullStateChanged:
    m_PersistentCalls:
      m_Calls: []
  m_FontData:
    m_Font: {{fileID: 10102, guid: 0000000000000000e000000000000000, type: 0}}
    m_FontSize: 19
    m_FontStyle: 0
    m_BestFit: 0
    m_MinSize: 10
    m_MaxSize: 40
    m_Alignment: 4
    m_AlignByGeometry: 0
    m_RichText: 1
    m_HorizontalOverflow: 0
    m_VerticalOverflow: 0
    m_LineSpacing: 1
  m_Text: {label}
"""


def patch_hud_prefab():
    with open(HUD_PANEL_PREFAB, "r", encoding="utf-8") as f:
        source = f.read()

    if "m_Name: btn_build\n" in source:
        print("HUDPanel.prefab 已有 btn_build，跳过")
        return

    # 1. 根 RectTransform 加子节点 + 高度 200 → 240（容纳第二行按钮）
    old_children = "  - {fileID: 3333333333333330302}\n  m_Father: {fileID: 0}\n"
    assert source.count(old_children) == 1, "找不到 HUDPanel 根节点的 m_Children 末尾"
    source = source.replace(
        old_children,
        "  - {fileID: 3333333333333330302}\n  - {fileID: %d}\n  m_Father: {fileID: 0}\n" % HUD_BTN_IDS["rt"],
    )

    old_size = "  m_SizeDelta: {x: 480, y: 200}\n"
    assert source.count(old_size) == 1, "找不到 HUDPanel 根尺寸"
    source = source.replace(old_size, "  m_SizeDelta: {x: 480, y: 240}\n")

    # 2. HUDPanel 组件加 buildButton 绑定（紧跟在 expandButton 后面）
    old_bind = "  expandButton: {fileID: 3333333333333330105}\n"
    assert source.count(old_bind) == 1, "找不到 HUDPanel.expandButton 绑定"
    source = source.replace(
        old_bind,
        old_bind + "  buildButton: {fileID: %d}\n" % HUD_BTN_IDS["btn"],
    )

    # 3. 追加按钮节点
    block = HUD_BUTTON_BLOCK.format(
        guid_img=GUID_IMAGE, guid_btn=GUID_BUTTON, guid_txt=GUID_TEXT,
        label=ystr("建造"), **HUD_BTN_IDS
    )
    if not source.endswith("\n"):
        source += "\n"
    source += block

    with open(HUD_PANEL_PREFAB, "w", encoding="utf-8", newline="\n") as f:
        f.write(source)
    print("HUDPanel.prefab：已追加 btn_build 并绑定 buildButton")


def main():
    prefab = build_build_panel()
    with open(BUILD_PANEL_PREFAB, "w", encoding="utf-8", newline="\n") as f:
        f.write(prefab)
    with open(BUILD_PANEL_META, "w", encoding="utf-8", newline="\n") as f:
        f.write(
            "fileFormatVersion: 2\n"
            "guid: %s\n"
            "PrefabImporter:\n"
            "  externalObjects: {}\n"
            "  userData: \n"
            "  assetBundleName: \n"
            "  assetBundleVariant: \n" % BUILD_PANEL_GUID
        )
    print("BuildPanel.prefab 已生成：%d 字节" % len(prefab))
    patch_hud_prefab()

    # 写盘后自动让 Unity 重新导入（不用手动切回编辑器 / 点刷新）
    if "--no-refresh" not in sys.argv:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import unity_refresh
        unity_refresh.run_unity_method("AssetRefreshRunner.Refresh", "batch_assetrefresh.log",
                                       title="Unity 重新导入 UI 预制体")


if __name__ == "__main__":
    main()
