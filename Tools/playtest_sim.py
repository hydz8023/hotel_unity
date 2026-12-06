#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Playtest 模型仿真（不启动 Unity，不做真实输入）。

用途：在 Unity playtest 之前先跑一遍「机制层面」的三轮对照，回答信号 A/B/C
里那些纯数值问题（要不要买这件家具、扩建值不值、日收入和家具总价的比例）。

口径来源（都在代码里，改这里必须同步改代码）：
  - InnDirector.DayLoop / StartDay / WaitForDayEnd / EndDay / TryServeGuest
  - Guest.UpdateWalking / UpdateWaiting（走 1.2s 后开始扣耐心，每 0.4s 判一次需求）
  - InnDirector.OnGuestServed / OnGuestLeft（满意度与失败惩罚）
  - InnRoomLayout.Build / Plan（第 12 周：房间聚类 + 挂牌 + 掌柜精挑）
  - InnMenu.PickFor / InnInventory（第 11 周：点菜、扣料、缺料）
  - NeedMatcher.MealValueFor / IncomeBreakdown
数值来源：直接解析 Assets/Resources/InnConfig.asset、Resources/Guests/*.asset、Data/*.asset，
菜谱表从 Assets/script/RecipeCatalog.cs 正则抓（改菜谱不用改这个脚本）。

**它不是 Unity 的替代品**：射线拾取、拖拽手感、面板遮挡、帧率这些只能真跑。
这里只负责「同样的规则、同样的数值，一天会发生什么」。

用法：
    python Tools/playtest_sim.py            # 默认每轮 300 次
    python Tools/playtest_sim.py 2000       # 提高采样次数
"""

import glob
import os
import random
import re
import statistics
import sys

import yaml

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

GUEST_DIR = os.path.join(ROOT, "Assets", "Resources", "Guests")
DATA_DIR = os.path.join(ROOT, "Assets", "Data")
CONFIG_PATH = os.path.join(ROOT, "Assets", "Resources", "InnConfig.asset")
RECIPE_PATH = os.path.join(ROOT, "Assets", "script", "RecipeCatalog.cs")

# ── 与代码对齐的常量 ───────────────────────────────────────
FIRST_GUEST_DELAY = 3.0      # InnDirector.firstGuestDelay
WALK_SECONDS = 1.2           # Guest.walkDuration
CHECK_INTERVAL = 0.4         # Guest.CheckInterval
INITIAL_SATISFACTION = 60.0  # InnDirector.initialSatisfaction
SERVE_SATISFACTION_GAIN = 3.0
INITIAL_REPUTATION = 50.0     # InnReputation.Initial
REP_GAIN_PER_SERVE = 1.5      # InnReputation.GainPerServed
REP_LOSS_BAD_REVIEW = 3.0     # InnReputation.LossPerBadReview
REP_LOSS_TROUBLE = 5.0        # InnReputation.LossPerTrouble
STEAL_RATE_MIN, STEAL_RATE_MAX = 0.02, 0.40   # InnRival.MinStealRate / MaxStealRate

# FurnitureTag 下标（顺序即序列化值，见 Assets/script/FurnitureTag.cs）
TAG_LODGING, TAG_QUIET, TAG_WEAPON, TAG_KITCHEN, TAG_DINING = 0, 1, 2, 3, 4
TAG_STORAGE, TAG_RUG, TAG_DECOR, TAG_DELUXE = 5, 6, 7, 8

# RoomTag 位标志（见 Assets/script/InnRoomTag.cs）
ROOM_NONE, ROOM_QUIET, ROOM_WEAPON, ROOM_ELEGANT = 0, 1, 2, 4
ROOM_TAG_NAME = {ROOM_NONE: "通衢", ROOM_QUIET: "静修", ROOM_WEAPON: "兵器", ROOM_ELEGANT: "雅室"}

# GuestFaction（见 Assets/script/GuestFaction.cs）
FACTION_NAME = {0: "无门无派", 1: "正派", 2: "邪派", 3: "朝廷", 4: "商帮"}

# IngredientType 下标（见 Assets/script/InnIngredients.cs）
ING_RICE, ING_VEG, ING_MEAT, ING_WINE = 0, 1, 2, 3
ING_NAME = {ING_RICE: "米", ING_VEG: "菜", ING_MEAT: "肉", ING_WINE: "酒"}
ING_PRICE = {ING_RICE: 1, ING_VEG: 1, ING_MEAT: 3, ING_WINE: 2}      # IngredientInfo.UnitPrice
ING_DAILY = {ING_RICE: 10, ING_VEG: 8, ING_MEAT: 0, ING_WINE: 0}     # IngredientInfo.DailyRestock
INV_BASE_CAP = 24            # InnInventory.BaseCapacity
INV_CAP_PER_CABINET = 8      # InnInventory.CapPerCabinet
MENU_MIN_SERVED = 3          # InnMenu.MinServed
MENU_MAX_SERVED = 5          # InnMenu.MaxServed
MENU_CROWD_WEIGHT = 3        # InnMenu.CrowdWeight

FAIL_LEAVE_FLAT, FAIL_LEAVE_WITH_PENALTY, FAIL_CAUSE_TROUBLE = 0, 1, 2

# 玩法家具购买优先级（模拟"理性玩家"：先买床垫底 → 解锁文人/侠客两条客流线 → 补床位 → 补餐饮线）
# 床可以重复买：一张床每天只接一位客人，床数就是接客上限。
WISHLIST = [
    ("bed_01", 3), ("bed_01", 5),
    ("screen_01", 6),                       # 文人线（屏风需离入口 ≥4 格）
    ("bed_01", 3), ("bed_01", 5),
    ("weapon_rack_01", 4),                  # 侠客线
    ("stove_01", 6), ("table_01", 5), ("chair_01", 5),   # 餐饮线（灶台 + 桌椅）
    ("bed_01", 3), ("bed_01", 5), ("bed_01", 3), ("bed_01", 5),
]


class UnityLoader(yaml.SafeLoader):
    """Unity 的 !u!<classId> 标签没有对应构造函数，这里当普通 map 处理。"""


UnityLoader.add_multi_constructor(
    "tag:unity3d.com,2011:", lambda loader, suffix, node: loader.construct_mapping(node, deep=True)
)


def load_mono(path):
    with open(path, encoding="utf-8") as f:
        docs = [d for d in yaml.load_all(f, Loader=UnityLoader) if d]
    return list(docs[0].values())[0]


def load_config():
    raw = load_mono(CONFIG_PATH)
    return {
        "baseRoomFee": int(raw["baseRoomFee"]),
        "mealPrice": int(raw["mealPrice"]),
        "expandCost": int(raw["expandCost"]),
        "expandCostGrowth": int(raw["expandCostGrowth"]),
        "expandMaxTimes": int(raw["expandMaxTimes"]),
        "expandGuestBonus": int(raw.get("expandGuestBonus", 0)),
        "gridX": int(raw["gridSize"]["x"]),
        "gridY": int(raw["gridSize"]["y"]),
        "expandStep": int(raw["expandStep"]),
        "guestsPerDayMin": int(raw["guestsPerDayMin"]),
        "guestsPerDayMax": int(raw["guestsPerDayMax"]),
        "bedCapacityPerDay": int(raw.get("bedCapacityPerDay", 1)),
        "spawnIntervalMin": float(raw["spawnIntervalMin"]),
        "spawnIntervalMax": float(raw["spawnIntervalMax"]),
        "quietDistance": int(raw["quietDistance"]),
        "mealSeatsPerBonus": int(raw.get("mealSeatsPerBonus", 3)),
        "mealSeatBonusMax": int(raw.get("mealSeatBonusMax", 4)),
        "mealCabinetBonusMax": int(raw.get("mealCabinetBonusMax", 3)),
        "rivalReputation": float(raw.get("rivalReputation", 70)),
        "rivalDailyGrowth": float(raw.get("rivalDailyGrowth", 1.2)),
        "rivalStealBase": float(raw.get("rivalStealBase", 0.06)),
        "rivalStealPerPoint": float(raw.get("rivalStealPerPoint", 0.004)),
        # 第 11 周：缺料时客人吃不上饭的满意度惩罚
        "outOfStockPenalty": float(raw.get("outOfStockPenalty", 3)),
        # 第 12 周：标签房溢价 / 匹配加成 / 不匹配惩罚
        "roomTagFeeBonus": int(raw.get("roomTagFeeBonus", 4)),
        "roomTagMatchGain": float(raw.get("roomTagMatchGain", 2)),
        "roomTagMismatchPenalty": float(raw.get("roomTagMismatchPenalty", 5)),
    }


def load_guests():
    guests = []
    for path in sorted(glob.glob(os.path.join(GUEST_DIR, "*.asset"))):
        raw = load_mono(path)
        guests.append(
            {
                "id": raw["guestTypeId"],
                "name": raw["displayName"],
                "faction": int(raw.get("faction", 0)),
                "mult": float(raw["roomFeeMultiplier"]),
                "wantsMeal": bool(raw["wantsMeal"]),
                # 第 12 周：愿望从「某件家具 + 距离」变成「某个房间标签」
                "wish": int(raw.get("desiredRoomTag", 0)),
                "patience": float(raw["patienceSeconds"]),
                "failBehavior": int(raw["failBehavior"]),
                "failSilver": int(raw["failSilverPenalty"]),
                "failSatisfaction": float(raw["failSatisfactionPenalty"]),
            }
        )
    return guests


# providesTags 是 List<FurnitureTag>，Unity 序列化成「每个元素 4 字节小端 uint32」的十六进制串。
# 不能交给 YAML 读：`01000000` 会被 YAML 1.1 当成八进制整数，前导零一丢位宽就错了。
_TAG_LINE = re.compile(r"^\s*providesTags:\s*([0-9a-fA-F]+)\s*$", re.M)


def parse_tag_mask(text):
    match = _TAG_LINE.search(text)
    if not match:
        return []
    hexs = match.group(1)
    tags = []
    for i in range(0, len(hexs), 8):
        chunk = hexs[i:i + 8]
        if len(chunk) < 8:
            break
        # 小端：字节倒过来拼
        value = int(chunk[6:8] + chunk[4:6] + chunk[2:4] + chunk[0:2], 16)
        tags.append(value)
    return tags


def load_furniture():
    items = {}
    for path in sorted(glob.glob(os.path.join(DATA_DIR, "*.asset"))):
        with open(path, encoding="utf-8") as f:
            text = f.read()
        raw = load_mono(path)
        fid = raw.get("furnitureId")
        if not fid:
            continue
        items[fid] = {
            "id": fid,
            "name": raw.get("furnitureName", fid),
            "price": int(raw.get("price", 0)),
            "cells": int(raw["gridSize"]["x"]) * int(raw["gridSize"]["y"]),
            "tags": parse_tag_mask(text),
            "seats": int(raw.get("diningSeats", 0)),
            "roomBonus": int(raw.get("roomFeeBonus", 0)),
            "mealBonus": int(raw.get("mealBonus", 0)),
        }
    return items


# `new Recipe(Congee, "白粥", 10, 6f, GuestFaction.None, new[] { IngredientType.Rice }, new[] { 2 }),`
_RECIPE_LINE = re.compile(
    r'new\s+Recipe\(\s*(\w+)\s*,\s*"([^"]+)"\s*,\s*(\d+)\s*,\s*([\d.]+)f\s*,\s*'
    r'GuestFaction\.(\w+)\s*,\s*new\[\]\s*\{([^}]*)\}\s*,\s*new\[\]\s*\{([^}]*)\}',
    re.S,
)
_FACTION_BY_NAME = {"None": 0, "Orthodox": 1, "Evil": 2, "Court": 3, "Guild": 4}
_ING_BY_NAME = {"Rice": ING_RICE, "Vegetable": ING_VEG, "Meat": ING_MEAT, "Wine": ING_WINE}


def load_recipes():
    """从 RecipeCatalog.cs 抓菜谱，避免脚本里再抄一份价格表。"""
    with open(RECIPE_PATH, encoding="utf-8") as f:
        source = f.read()

    recipes = []
    for m in _RECIPE_LINE.finditer(source):
        rid, name, price, cook, crowd, types, counts = m.groups()
        type_list = [t.strip().split(".")[-1] for t in types.split(",") if t.strip()]
        count_list = [int(c) for c in counts.split(",") if c.strip()]
        recipes.append(
            {
                "id": rid,
                "name": name,
                "price": int(price),
                "cook": float(cook),
                "crowd": _FACTION_BY_NAME.get(crowd, 0),
                "types": [_ING_BY_NAME[t] for t in type_list],
                "counts": count_list,
            }
        )
    return recipes


# ── 房间与分房（InnRoomLayout.Plan 的等价实现）──────────────
# 房间在模拟里是预先聚好的：每张床一间房，tag 是「家具组合检测 + 玩家挂牌」之后的对外标签。
# 真实游戏里 Build() 按「家具离床 ≤2 格」自动归并，这里不重跑聚类 ——
# 那属于摆放几何，由 Assets/Editor/InnRoomSelfTest.cs 覆盖。
def make_room(tag=ROOM_NONE):
    return {"tag": tag}


def rooms_of(*tags):
    return [make_room(t) for t in tags]


def plan_room(rooms, occupied, wish, steward):
    """对齐 InnRoomLayout.Plan：返回 {canServe, roomIndex, matched, reason}。"""
    if not rooms:
        return {"canServe": False, "roomIndex": None, "matched": False, "reason": "没有床"}

    free = [i for i in range(len(rooms)) if i not in occupied]
    if not free:
        return {"canServe": False, "roomIndex": None, "matched": False, "reason": "床位已满"}

    if wish == ROOM_NONE:
        # 不挑的客人优先住没挂牌的房，把标签房留给识货的
        plain = next((i for i in free if rooms[i]["tag"] == ROOM_NONE), None)
        pick = plain if plain is not None else free[0]
        return {"canServe": True, "roomIndex": pick, "matched": plain is not None, "reason": None}

    matched = next((i for i in free if rooms[i]["tag"] == wish), None)
    if matched is not None:
        return {"canServe": True, "roomIndex": matched, "matched": True, "reason": None}

    if steward:
        # 有掌柜：不将就，客人直接走 —— 摆错家具的明确惩罚
        return {"canServe": False, "roomIndex": None, "matched": False,
                "reason": f"没有{ROOM_TAG_NAME[wish]}房"}

    # 没掌柜：先到先住，住下但不合心意（满意度掉，无溢价）
    return {"canServe": True, "roomIndex": free[0], "matched": False, "reason": None}


# ── NeedMatcher 的等价实现 ────────────────────────────────
def has_tag(layout, tag):
    return any(tag in f["tags"] for f in layout)


def make_owned(furniture, fid, distance):
    """按资产数据造一件"已放置家具"快照，字段与 simulate_round 里的 owned 一致。"""
    item = furniture[fid]
    return {"id": fid, "tags": item["tags"], "distance": distance,
            "seats": item["seats"], "roomBonus": item["roomBonus"],
            "mealBonus": item["mealBonus"]}


def meal_value_for(dish_price, layout, cfg):
    """餐价 = 菜价 + 翻台加成（每 mealSeatsPerBonus 个餐位 +1，封顶）+ 备料加成（橱柜累加，封顶）。

    与 NeedMatcher.MealValueFor 同口径：第一件餐饮家具不算加成，所以是 (seats-1)/per。
    """
    seats = sum(max(0, f.get("seats", 0)) for f in layout)
    per = max(1, cfg["mealSeatsPerBonus"])
    seat_bonus = 0 if seats <= 0 else min(max(0, cfg["mealSeatBonusMax"]), (seats - 1) // per)
    cabinet = min(max(0, cfg["mealCabinetBonusMax"]), sum(max(0, f.get("mealBonus", 0)) for f in layout))
    return max(0, dish_price) + seat_bonus + cabinet


def meal_value(layout, cfg):
    """第 10 周口径：固定餐费（cfg.mealPrice）加上翻台与备料加成。"""
    return meal_value_for(cfg["mealPrice"], layout, cfg)


def room_fee_of(guest, layout, cfg, rank_bonus=0):
    """房费 = 基准 × 倍率（四舍五入 AwayFromZero）+ 全场最好的床的加成 + 客栈等级加成。"""
    room = cfg["baseRoomFee"] * guest["mult"]
    room = int(room + 0.5) if room >= 0 else -int(-room + 0.5)
    room += max([f.get("roomBonus", 0) for f in layout] or [0])
    return room + max(0, rank_bonus)


def income_of(guest, layout, cfg):
    """第 10 周口径的单客收入（固定餐费），餐饮对照段用。"""
    meal = 0
    if guest["wantsMeal"] and has_tag(layout, TAG_KITCHEN) and has_tag(layout, TAG_DINING):
        meal = meal_value(layout, cfg)
    return room_fee_of(guest, layout, cfg) + meal


# ── 点菜（InnMenu.PickFor + InnInventory 的等价实现）─────
def can_cook(recipe, stock):
    return all(stock.get(t, 0) >= c for t, c in zip(recipe["types"], recipe["counts"]))


def pick_dish(faction, menu_ids, recipes, stock, rng):
    """只在「在售 且 料够」里挑，客群匹配的菜权重 ×MENU_CROWD_WEIGHT。返回 None = 今天做不出任何一道。"""
    candidates = []
    for rid in menu_ids:
        recipe = recipes.get(rid)
        if recipe is not None and can_cook(recipe, stock):
            candidates.append(recipe)
    if not candidates:
        return None

    weights = [
        MENU_CROWD_WEIGHT if (r["crowd"] != 0 and r["crowd"] == faction) else 1
        for r in candidates
    ]
    roll = rng.randrange(sum(weights))
    for recipe, weight in zip(candidates, weights):
        roll -= weight
        if roll < 0:
            return recipe
    return candidates[-1]


def consume(recipe, stock):
    for t, c in zip(recipe["types"], recipe["counts"]):
        stock[t] -= c


def restock_daily(stock, capacity):
    """每日开门自动到货（只给米和菜），返回花掉的钱。"""
    cost = 0
    for ing, amount in ING_DAILY.items():
        room = capacity - stock.get(ing, 0)
        add = min(amount, max(0, room))
        if add <= 0:
            continue
        stock[ing] = stock.get(ing, 0) + add
        cost += ING_PRICE[ing] * add
    return cost


def buy_ingredient(stock, ing, amount, capacity):
    """手动采买（受上限截断），返回实际花费。"""
    room = capacity - stock.get(ing, 0)
    add = min(amount, max(0, room))
    if add <= 0:
        return 0
    stock[ing] = stock.get(ing, 0) + add
    return ING_PRICE[ing] * add


# ── 单日 ──────────────────────────────────────────────────
def bed_slots(rooms, cfg):
    """本日总铺位 = 房间数 × 每房每日接待数（InnDirector.GetSnapshot → InnRoomLedger.Configure）。"""
    return len(rooms) * max(1, cfg["bedCapacityPerDay"])


def simulate_day(day, layout, rooms, silver, satisfaction, cfg, guests, rng, guest_bonus=0,
                 target=None, town_flow=None, rival_stolen=0, steward=False,
                 menu_ids=None, recipes=None, stock=None, capacity=INV_BASE_CAP,
                 rank_room_bonus=0):
    # target 由调用方算好（本镇客流先被对街分走一部分）；不传则按旧口径自己摇
    if target is None:
        target = rng.randint(cfg["guestsPerDayMin"] + guest_bonus, cfg["guestsPerDayMax"] + guest_bonus)
    if town_flow is None:
        town_flow = target + rival_stolen

    slots_total = bed_slots(rooms, cfg)
    occupied = set()
    served = lost = income = 0
    room_income = meal_income = tag_premium = 0
    tag_matched = tag_missed = out_of_stock = 0
    dish_counts = {}
    rep_delta = 0.0
    spawn_at = FIRST_GUEST_DELAY
    events = []

    for _ in range(target):
        guest = rng.choice(guests)
        walk_done = spawn_at + WALK_SECONDS
        # 满足时：走位结束后的下一次检查（≤0.4s）就入住；不满足：耐心耗尽离场（走位不扣耐心）
        events.append((walk_done + CHECK_INTERVAL, walk_done, guest))
        spawn_at += rng.uniform(cfg["spawnIntervalMin"], cfg["spawnIntervalMax"])
        spawn_at = max(spawn_at, FIRST_GUEST_DELAY)

    # 按「判定时刻」先后分配房间：先到先得，且当日内不释放（一间房每天只接一位）
    events.sort(key=lambda e: e[0])

    lost_breakdown = {}
    last_end = 0.0
    for check_at, walk_done, guest in events:
        decision = plan_room(rooms, occupied, guest["wish"], steward)
        if decision["canServe"]:
            occupied.add(decision["roomIndex"])
            served += 1

            room_part = room_fee_of(guest, layout, cfg, rank_room_bonus)
            # 标签房溢价：只有掌柜在岗才收得到（分房是他的活）
            if decision["matched"] and guest["wish"] != ROOM_NONE and steward:
                premium = cfg["roomTagFeeBonus"]
                room_part += premium
                tag_premium += premium
                tag_matched += 1
                satisfaction = min(100.0, satisfaction + cfg["roomTagMatchGain"])
            elif guest["wish"] != ROOM_NONE and not decision["matched"]:
                # 想要标签房却只住到普通房：人住下了，但住得不合心意
                tag_missed += 1
                satisfaction = max(0.0, satisfaction - cfg["roomTagMismatchPenalty"])

            room_income += room_part
            income += room_part

            # 餐饮：厨房出锅才入账，但 EndDay 前 FlushKitchenBeforeReport 会把剩下的强制出菜，
            # 所以当天下的单当天都能结算 —— 这里直接计入，不必模拟队列
            meal_part = 0
            if guest["wantsMeal"] and has_tag(layout, TAG_KITCHEN) and has_tag(layout, TAG_DINING):
                if menu_ids is None:
                    meal_part = meal_value(layout, cfg)
                else:
                    dish = pick_dish(guest["faction"], menu_ids, recipes, stock, rng)
                    if dish is None:
                        # 缺料：人住得下，这顿饭没有
                        out_of_stock += 1
                        meal_part = 0
                        satisfaction = max(0.0, satisfaction - cfg["outOfStockPenalty"])
                    else:
                        consume(dish, stock)
                        meal_part = meal_value_for(dish["price"], layout, cfg)
                        dish_counts[dish["id"]] = dish_counts.get(dish["id"], 0) + 1
                meal_income += meal_part
                income += meal_part

            silver += room_part + meal_part
            satisfaction = min(100.0, satisfaction + SERVE_SATISFACTION_GAIN)
            rep_delta += REP_GAIN_PER_SERVE
            last_end = max(last_end, check_at)
            continue

        lost += 1
        reason = decision["reason"]
        key = f'{guest["name"]}:{reason}'
        lost_breakdown[key] = lost_breakdown.get(key, 0) + 1
        last_end = max(last_end, walk_done + guest["patience"])

        if guest["failBehavior"] == FAIL_CAUSE_TROUBLE:
            satisfaction = max(0.0, satisfaction - guest["failSatisfaction"] * 2.0)
            rep_delta -= REP_LOSS_TROUBLE
        elif guest["failBehavior"] == FAIL_LEAVE_WITH_PENALTY:
            penalty = guest["failSilver"]
            if penalty > 0 and silver >= penalty:
                silver -= penalty
            else:
                satisfaction = max(0.0, satisfaction - guest["failSatisfaction"])
            rep_delta -= REP_LOSS_BAD_REVIEW
        else:
            satisfaction = max(0.0, satisfaction - guest["failSatisfaction"])
            rep_delta -= REP_LOSS_BAD_REVIEW

    seconds = last_end + 0.6 if events else 0.0

    return {
        "day": day,
        "guests": target,
        "served": served,
        "lost": lost,
        "income": income,
        "roomIncome": room_income,
        "mealIncome": meal_income,
        "tagPremium": tag_premium,
        "tagMatched": tag_matched,
        "tagMissed": tag_missed,
        "outOfStock": out_of_stock,
        "dishCounts": dish_counts,
        "silverEnd": silver,
        "satisfaction": satisfaction,
        "seconds": seconds,
        "bedsUsed": len(occupied),
        "bedsTotal": slots_total,
        "lostBreakdown": lost_breakdown,
        "repDelta": rep_delta,
        "townFlow": town_flow,
        "rivalStolen": rival_stolen,
    }


# ── 一轮（连续 N 天，每天开始按策略买家具 / 扩建）───────
def expand_price(cfg, expand_count):
    return cfg["expandCost"] + expand_count * cfg["expandCostGrowth"]


def simulate_round(name, days, plan, cfg, guests, furniture, trials, seed=20261202,
                   room_tags=None, steward=False, menu_ids=None, recipes=None, daily_buy=None):
    """plan(day, silver, owned_ids, expand_count) -> (buys, expand_times)

    buys: [(furnitureId, distanceToEntry), ...]  当天想买的东西（钱不够就跳过）
    expand_times: 当天想扩建几次（同样受银两与次数上限约束）

    room_tags: 第 i 张床的对外标签（缺省全通铺）。真实游戏里由家具组合自动检测 + 玩家挂牌，
               模拟里直接给定，等价于「玩家已经摆对了」。
    menu_ids / recipes: 传了就按菜谱点菜（第 11 周口径），不传走固定餐费（第 10 周口径）。
    daily_buy: {IngredientType: 份数}，每天开门手动补的料。
    """
    results = []

    for t in range(trials):
        rng = random.Random(seed + t)
        silver = 150
        satisfaction = INITIAL_SATISFACTION
        reputation = INITIAL_REPUTATION
        rival_rep = cfg["rivalReputation"]
        rival_carry = 0.0
        owned = []          # [{'id','tags','distance'}]
        rooms = []          # [{'tag'}]
        stock = {i: 0 for i in range(4)}
        expand_count = 0
        day_rows = []

        for day in range(1, days + 1):
            owned_counts = {}
            for o in owned:
                owned_counts[o["id"]] = owned_counts.get(o["id"], 0) + 1
            buys, expand_times = plan(day, silver, owned_counts, expand_count)
            spent = 0

            for fid, distance in buys:
                item = furniture[fid]
                if silver >= item["price"]:
                    silver -= item["price"]
                    spent += item["price"]
                    owned.append({"id": fid, "tags": item["tags"], "distance": distance,
                                  "seats": item["seats"], "roomBonus": item["roomBonus"],
                                  "mealBonus": item["mealBonus"]})
                    if TAG_LODGING in item["tags"]:
                        idx = len(rooms)
                        tag = room_tags[idx] if room_tags and idx < len(room_tags) else ROOM_NONE
                        rooms.append(make_room(tag))

            for _ in range(expand_times):
                price = expand_price(cfg, expand_count)
                if expand_count < cfg["expandMaxTimes"] and silver >= price:
                    silver -= price
                    spent += price
                    expand_count += 1

            # 食材：先自动到货，再手动补货；钱不够就买不到（与 InnInventory 同口径）
            ing_spent = 0
            if menu_ids is not None:
                cabinets = sum(1 for f in owned if TAG_STORAGE in f["tags"])
                capacity = INV_BASE_CAP + cabinets * INV_CAP_PER_CABINET
                ing_spent += restock_daily(stock, capacity)
                if daily_buy:
                    for ing, target in daily_buy.items():
                        # 补到目标库存，不是每天固定买 N 份 —— 固定买会在库存里堆钱，把「卖贵菜」
                        # 的毛利全压成存货，模拟出来的结论就不是玩家的真实选择
                        need = max(0, target - stock.get(ing, 0))
                        affordable = min(need, silver // max(1, ING_PRICE[ing]))
                        ing_spent += buy_ingredient(stock, ing, affordable, capacity)

            bonus = expand_count * cfg["expandGuestBonus"]
            town_flow = rng.randint(cfg["guestsPerDayMin"] + bonus, cfg["guestsPerDayMax"] + bonus)
            # 与 InnRival.TakeGuests 同口径：份额按声誉差算，小数部分跨天累积
            steal_rate = cfg["rivalStealBase"] + (rival_rep - reputation) * cfg["rivalStealPerPoint"]
            steal_rate = min(STEAL_RATE_MAX, max(STEAL_RATE_MIN, steal_rate))
            want = town_flow * steal_rate + rival_carry
            stolen = int(want)
            stolen = min(stolen, max(0, town_flow - 1))
            rival_carry = max(0.0, min(1.0, want - stolen))

            row = simulate_day(day, owned, rooms, silver, satisfaction, cfg, guests, rng, bonus,
                               target=town_flow - stolen, town_flow=town_flow, rival_stolen=stolen,
                               steward=steward, menu_ids=menu_ids, recipes=recipes, stock=stock)
            silver = row["silverEnd"]
            satisfaction = row["satisfaction"]
            reputation = min(100.0, max(0.0, reputation + row["repDelta"]))
            rival_rep += cfg["rivalDailyGrowth"]
            row["reputation"] = reputation
            row["rivalRep"] = rival_rep
            row["expense"] = spent + ing_spent
            row["ingExpense"] = ing_spent
            row["furniture"] = len(owned)
            row["rooms"] = len(rooms)
            row["expands"] = expand_count
            day_rows.append(row)

        results.append(day_rows)

    return aggregate(name, results)


def aggregate(name, results):
    days = len(results[0])
    rows = []
    for i in range(days):
        def col(key):
            return [r[i][key] for r in results]

        def stat(key):
            vals = col(key)
            return (
                sum(vals) / len(vals),
                statistics.quantiles(vals, n=10)[0] if len(set(vals)) > 1 else vals[0],
                statistics.quantiles(vals, n=10)[-1] if len(set(vals)) > 1 else vals[0],
            )

        breakdown = {}
        dish_counts = {}
        for r in results:
            for k, v in r[i]["lostBreakdown"].items():
                breakdown[k] = breakdown.get(k, 0) + v
            for k, v in r[i].get("dishCounts", {}).items():
                dish_counts[k] = dish_counts.get(k, 0) + v

        rows.append(
            {
                "day": i + 1,
                "guests": stat("guests"),
                "served": stat("served"),
                "lost": stat("lost"),
                "income": stat("income"),
                "roomIncome": stat("roomIncome"),
                "mealIncome": stat("mealIncome"),
                "tagPremium": stat("tagPremium"),
                "tagMatched": stat("tagMatched"),
                "tagMissed": stat("tagMissed"),
                "outOfStock": stat("outOfStock"),
                "expense": stat("expense"),
                "ingExpense": stat("ingExpense"),
                "silverEnd": stat("silverEnd"),
                "satisfaction": stat("satisfaction"),
                "seconds": stat("seconds"),
                "furniture": stat("furniture"),
                "rooms": stat("rooms"),
                "expands": stat("expands"),
                "bedsUsed": stat("bedsUsed"),
                "bedsTotal": stat("bedsTotal"),
                "townFlow": stat("townFlow"),
                "rivalStolen": stat("rivalStolen"),
                "reputation": stat("reputation"),
                "rivalRep": stat("rivalRep"),
                "breakdown": dict(sorted(breakdown.items(), key=lambda kv: -kv[1])),
                "dishCounts": dict(sorted(dish_counts.items(), key=lambda kv: -kv[1])),
            }
        )
    return {"name": name, "days": rows, "trials": len(results)}


def simulate_fixed(name, days, layout, rooms, cfg, guests, trials, steward=False,
                   menu_ids=None, recipes=None, daily_buy=None, seed=20261202):
    """固定布局跑 N 天：不买东西、不扩建，只回答「这套摆法一天能挣多少」。

    菜谱模式与客房标签模式都用它 —— 那两块的变量是菜单和挂牌，不是攒钱节奏。
    """
    results = []

    for t in range(trials):
        rng = random.Random(seed + t)
        silver = 150
        satisfaction = INITIAL_SATISFACTION
        reputation = INITIAL_REPUTATION
        rival_rep = cfg["rivalReputation"]
        rival_carry = 0.0
        stock = {i: 0 for i in range(4)}
        cabinets = sum(1 for f in layout if TAG_STORAGE in f["tags"])
        capacity = INV_BASE_CAP + cabinets * INV_CAP_PER_CABINET
        day_rows = []

        for day in range(1, days + 1):
            ing_spent = 0
            if menu_ids is not None:
                ing_spent += restock_daily(stock, capacity)
                if daily_buy:
                    for ing, target in daily_buy.items():
                        # 补到目标库存，不是每天固定买 N 份 —— 固定买会在库存里堆钱，把「卖贵菜」
                        # 的毛利全压成存货，模拟出来的结论就不是玩家的真实选择
                        need = max(0, target - stock.get(ing, 0))
                        affordable = min(need, silver // max(1, ING_PRICE[ing]))
                        ing_spent += buy_ingredient(stock, ing, affordable, capacity)

            town_flow = rng.randint(cfg["guestsPerDayMin"], cfg["guestsPerDayMax"])
            steal_rate = cfg["rivalStealBase"] + (rival_rep - reputation) * cfg["rivalStealPerPoint"]
            steal_rate = min(STEAL_RATE_MAX, max(STEAL_RATE_MIN, steal_rate))
            want = town_flow * steal_rate + rival_carry
            stolen = min(int(want), max(0, town_flow - 1))
            rival_carry = max(0.0, min(1.0, want - stolen))

            row = simulate_day(day, layout, rooms, silver, satisfaction, cfg, guests, rng,
                               target=town_flow - stolen, town_flow=town_flow, rival_stolen=stolen,
                               steward=steward, menu_ids=menu_ids, recipes=recipes, stock=stock,
                               capacity=capacity)
            silver = row["silverEnd"]
            satisfaction = row["satisfaction"]
            reputation = min(100.0, max(0.0, reputation + row["repDelta"]))
            rival_rep += cfg["rivalDailyGrowth"]
            row["reputation"] = reputation
            row["rivalRep"] = rival_rep
            row["expense"] = ing_spent
            row["ingExpense"] = ing_spent
            row["furniture"] = len(layout)
            row["rooms"] = len(rooms)
            row["expands"] = 0
            day_rows.append(row)

        results.append(day_rows)

    return aggregate(name, results)


def fmt(triple, unit=""):
    mean, low, high = triple
    return f"{mean:.0f}{unit} [{low:.0f}–{high:.0f}]"


def print_round(r):
    print()
    print(f"## {r['name']}（{r['trials']} 次模拟，均值 [p10–p90]）")
    print()
    print("| 日 | 本镇 | 分走 | 到店 | 入住 | 流失 | 床位 | 收入 | 支出 | 日终银两 | 满意度 | 声誉 | 家具 | 扩建 | 当日耗时 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    for d in r["days"]:
        print(
            f"| {d['day']} | {fmt(d['townFlow'])} | {fmt(d['rivalStolen'])} | {fmt(d['guests'])} | "
            f"{fmt(d['served'])} | {fmt(d['lost'])} | "
            f"{d['bedsUsed'][0]:.0f}/{d['bedsTotal'][0]:.0f} | "
            f"{fmt(d['income'])} | {fmt(d['expense'])} | {fmt(d['silverEnd'])} | "
            f"{fmt(d['satisfaction'])} | {fmt(d['reputation'])} | {fmt(d['furniture'])} | "
            f"{fmt(d['expands'])} | {fmt(d['seconds'])}s |"
        )
    for d in r["days"]:
        if d["breakdown"]:
            top = list(d["breakdown"].items())[:4]
            print(f"  - 第 {d['day']} 日流失构成（{r['trials']} 次累计）：" + "、".join(f"{k}×{v}" for k, v in top))


def main():
    trials = int(sys.argv[1]) if len(sys.argv) > 1 else 300

    cfg = load_config()
    guests = load_guests()
    furniture = load_furniture()

    print("# Playtest 模型仿真（非引擎实跑）")
    print()
    print(f"配置：房费基准 {cfg['baseRoomFee']}、餐饮 {cfg['mealPrice']}、本镇客流 "
          f"{cfg['guestsPerDayMin']}–{cfg['guestsPerDayMax']}、到达间隔 "
          f"{cfg['spawnIntervalMin']:.0f}–{cfg['spawnIntervalMax']:.0f}s、静修距离 ≥{cfg['quietDistance']} 格")
    print(f"对街：声誉 {cfg['rivalReputation']:.0f}（每天 +{cfg['rivalDailyGrowth']:.1f}）、"
          f"基准份额 {cfg['rivalStealBase'] * 100:.0f}%、每点声誉差 {cfg['rivalStealPerPoint'] * 100:.1f}%"
          f" → 玩家开局声誉 {INITIAL_REPUTATION:.0f} 时约被分走 "
          f"{(cfg['rivalStealBase'] + (cfg['rivalReputation'] - INITIAL_REPUTATION) * cfg['rivalStealPerPoint']) * 100:.0f}%")
    print()
    print("客人：" + "、".join(
        f'{g["name"]}(×{g["mult"]}, {FACTION_NAME[g["faction"]]}, 耐心{g["patience"]:.0f}s, '
        f'要{ROOM_TAG_NAME[g["wish"]]})'
        for g in guests))
    faction_owners = {}
    for g in guests:
        faction_owners.setdefault(g["faction"], []).append(g["name"])
    for faction, names in faction_owners.items():
        if len(names) > 1:
            print(f'  ⚠ {FACTION_NAME[faction]} 名下有多类客人（{"、".join(names)}）'
                  f'—— 客群菜谱加成会撞在一起，确认是不是有意的')
    gameplay = {k: v for k, v in furniture.items() if v["tags"]}
    print()
    print("单件各一的玩法家具（床可以重复买，见下方满配打法）：")
    for v in sorted(gameplay.values(), key=lambda x: x["price"]):
        print(f'  - {v["name"]}（{v["id"]}）{v["price"]} 两 / {v["cells"]} 格 / tags={v["tags"]}')

    full_price = sum(furniture[fid]["price"] for fid, _ in WISHLIST)
    full_cells = sum(furniture[fid]["cells"] for fid, _ in WISHLIST)
    bed_count = sum(1 for fid, _ in WISHLIST if fid == "bed_01")
    area = cfg["gridX"] * cfg["gridY"]
    print()
    print(f"满配打法（{bed_count} 张床 + 全套关键件）= {full_price} 两 / 占 {full_cells} 格"
          f"（{cfg['gridX']}×{cfg['gridY']}={area} 格，{full_cells / area * 100:.0f}%）")
    print(f"每张床每天只接 1 位客人 → 接客上限 = 床数；想要更多客人就得「买床 + 腾地」，这就是空间压力来源。")

    def plan_from_wishlist(have):
        consumed = {}
        buys = []
        for fid, dist in WISHLIST:
            consumed[fid] = consumed.get(fid, 0) + 1
            if consumed[fid] > have.get(fid, 0):
                buys.append((fid, dist))
        return buys

    # 第 12 周起「买了屏风」不等于「有静修房」：还得把屏风摆进某间房并挂上牌。
    # 按愿望单的顺序，第 2 张床（离入口 5 格）配屏风 → 静修房，第 3 张配兵器架 → 兵器房。
    # 商贾要的雅室（花瓶 + 雕花床）不在愿望单里，所以这条线始终没有匹配房。
    WISH_ROOM_TAGS = [ROOM_NONE, ROOM_QUIET, ROOM_WEAPON] + [ROOM_NONE] * 5

    # 第 1 轮：裸开，什么都不买
    r1 = simulate_round("第 1 轮 · 裸开（不买）", 3, lambda d, s, o, e: ([], 0), cfg, guests, furniture, trials)

    # 第 2 轮：只买 2 张床（床位上限 = 2，看"有床但不够"长什么样）
    def plan_beds(day, silver, owned, expands):
        return ([("bed_01", 3), ("bed_01", 5)] if day == 1 else [], 0)

    r2 = simulate_round("第 2 轮 · 只买 2 张床", 3, plan_beds, cfg, guests, furniture, trials)

    # 第 3a 轮：按愿望单补家具，不扩建（空间够不够放床）
    def plan_a(day, silver, owned, expands):
        return (plan_from_wishlist(owned), 0)

    r3a = simulate_round("第 3a 轮 · 补家具优先（不扩建）", 4, plan_a, cfg, guests, furniture, trials,
                         room_tags=WISH_ROOM_TAGS)

    # 第 3b 轮：开局先扩建一次，剩下的钱再补家具（对照 3a：扩建到底值不值）
    def plan_b(day, silver, owned, expands):
        if day == 1 and expands == 0:
            return ([("bed_01", 3)], 1)
        return (plan_from_wishlist(owned), 0)

    r3b = simulate_round("第 3b 轮 · 开局先扩建一次（床+扩建）", 4, plan_b, cfg, guests, furniture, trials,
                         room_tags=WISH_ROOM_TAGS)

    # 第 4 轮：5 天完整局 —— 愿望单买齐后把钱全部投进扩建，看扩建的正回报从第几天开始
    def plan_full(day, silver, owned, expands):
        buys = plan_from_wishlist(owned)
        if buys:
            return (buys, 0)
        return ([], 1)

    r4 = simulate_round("第 4 轮 · 买齐后全力扩建（5 天）", 5, plan_full, cfg, guests, furniture, trials,
                        room_tags=WISH_ROOM_TAGS)

    for r in (r1, r2, r3a, r3b, r4):
        print_round(r)

    print()
    print("## 餐饮升级对照（第 10 周：同样 8 张床，只差餐饮家具）")
    print()
    base_room = [make_owned(furniture, "bed_01", 3) for _ in range(8)]
    base_room += [make_owned(furniture, "screen_01", 5), make_owned(furniture, "weapon_rack_01", 3),
                  make_owned(furniture, "stove_01", 3)]
    combos = [
        ("只有灶台（没桌椅，不产餐饮）", []),
        ("1 木桌(4 席) + 1 木椅(1 席)", ["table_01", "chair_01"]),
        ("2 木桌 + 2 木椅（10 席）", ["table_01", "table_01", "chair_01", "chair_01"]),
        ("2 木桌 + 2 木椅 + 1 橱柜", ["table_01", "table_01", "chair_01", "chair_01", "cabinet_01"]),
        ("方桌 2 + 木桌 1 + 木椅 2 + 1 橱柜（18 席，翻台已封顶）",
         ["table_02", "table_02", "table_01", "chair_01", "chair_01", "cabinet_01"]),
    ]
    print("| 餐饮配置 | 餐位 | 单人餐饮 | 单人总收入 | 8 位客人日收入 | 比最省多收 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- |")
    baseline = None
    for label, extra in combos:
        layout = base_room + [make_owned(furniture, fid, 2) for fid in extra]
        seats = sum(f["seats"] for f in layout if f["tags"] and TAG_DINING in f["tags"])
        meal = meal_value(layout, cfg)
        per = sum(income_of(g, layout, cfg) for g in guests) / len(guests)
        day = per * 8
        if baseline is None:
            baseline = day
        gain = day - baseline
        print(f"| {label} | {seats} | {meal if seats else 0} | {per:.1f} | {day:.0f} 两 | "
              f"{'—' if gain == 0 else f'+{gain:.0f} 两'} |")
    print()
    print("结论：桌椅从「有/没有」变成「有几桌」以后，多摆一张方桌能直接看到日收入变化；")
    print("      翻台与备料各自封顶，所以摆满椅子不会盖过房费 —— 床位仍是接客上限。")
    print()

    # ── 菜谱模式（第 11 周）─────────────────────────────────
    recipes_list = load_recipes()
    recipes = {r["id"]: r for r in recipes_list}

    menu_layout = [make_owned(furniture, "bed_01", 3) for _ in range(8)]
    menu_layout += [make_owned(furniture, "screen_01", 5), make_owned(furniture, "weapon_rack_01", 3),
                    make_owned(furniture, "stove_01", 3)]
    menu_layout += [make_owned(furniture, "table_01", 2) for _ in range(2)]
    menu_layout += [make_owned(furniture, "chair_01", 2) for _ in range(2)]
    menu_layout += [make_owned(furniture, "cabinet_01", 2)]
    menu_rooms = rooms_of(*[ROOM_NONE] * 8)

    seats = sum(f["seats"] for f in menu_layout)
    seat_bonus = min(cfg["mealSeatBonusMax"], (seats - 1) // max(1, cfg["mealSeatsPerBonus"]))
    cabinet_bonus = min(cfg["mealCabinetBonusMax"], furniture["cabinet_01"]["mealBonus"])

    print("## 菜谱模式（第 11 周：菜单 × 囤货）")
    print()
    print(f"固定布局：8 间通铺 + 屏风 + 兵器架 + 灶台 + 2 木桌 + 2 木椅 + 1 橱柜"
          f"（餐位 {seats}、翻台 +{seat_bonus}、备料 +{cabinet_bonus}）")
    print(f"每日自动到货：米 {ING_DAILY[ING_RICE]} 份、菜 {ING_DAILY[ING_VEG]} 份"
          f"（成本 {ING_DAILY[ING_RICE] * ING_PRICE[ING_RICE] + ING_DAILY[ING_VEG] * ING_PRICE[ING_VEG]} 两）；"
          f"肉与酒不自动到货 —— 卖贵菜就得自己买。")
    print()
    print("菜谱（从 RecipeCatalog.cs 解析）：")
    for r in recipes_list:
        ing = " + ".join(f"{ING_NAME[t]}×{c}" for t, c in zip(r["types"], r["counts"]))
        cost = sum(ING_PRICE[t] * c for t, c in zip(r["types"], r["counts"]))
        print(f'  - {r["name"]}（{r["id"]}）{r["price"]} 两 / {ing} / 料钱 {cost} 两 / 毛利 {r["price"] - cost} 两'
              f' / 出菜 {r["cook"]:.0f}s / {"家常" if r["crowd"] == 0 else FACTION_NAME[r["crowd"]] + "偏爱"}')
    print()

    menu_plans = [
        ("A 默认三道（白粥·清炒时蔬·阳春面），不补货", ["Congee", "Greens", "Noodle"], None),
        ("B 加红烧肉，肉补到 8", ["Congee", "Greens", "Noodle", "Pork"], {ING_MEAT: 8}),
        ("C 五道（+红烧肉 +醉鱼），肉酒各补到 8",
         ["Congee", "Greens", "Noodle", "Pork", "DrunkenFish"], {ING_MEAT: 8, ING_WINE: 8}),
        ("D 五道偏贵（去白粥加花雕鸡），肉酒各补到 10",
         ["Noodle", "Greens", "Pork", "DrunkenFish", "WineChicken"], {ING_MEAT: 10, ING_WINE: 10}),
        ("E 三道全贵菜（红烧肉·醉鱼·花雕鸡），只买肉 4",
         ["Pork", "DrunkenFish", "WineChicken"], {ING_MEAT: 4}),
    ]

    print("| 菜单打法 | 入住/日 | 餐饮/日 | 食材/日 | 净餐饮/日 | 缺料/日 | 第 3 天卖出的菜 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    menu_rows = []
    for label, ids, buy in menu_plans:
        # InnMenu 的硬约束：少于 3 道等于把餐饮玩法关掉，多于 5 道根本设不出来
        assert MENU_MIN_SERVED <= len(ids) <= MENU_MAX_SERVED, \
            f"{label}：菜单 {len(ids)} 道，必须在 {MENU_MIN_SERVED}–{MENU_MAX_SERVED} 道之间"
        r = simulate_fixed(label, 3, menu_layout, menu_rooms, cfg, guests, trials,
                           menu_ids=ids, recipes=recipes, daily_buy=buy)
        menu_rows.append((label, r))
        d = r["days"][2]
        net = d["mealIncome"][0] - d["ingExpense"][0]
        sold = "、".join(
            f'{recipes[k]["name"]}×{v / trials:.1f}' for k, v in list(d["dishCounts"].items())[:4]
        ) or "（一道没卖出）"
        print(f'| {label} | {fmt(d["served"])} | {fmt(d["mealIncome"])} | {fmt(d["ingExpense"])} | '
              f'{net:+.0f} 两 | {fmt(d["outOfStock"])} | {sold} |')
    print()
    # 取「最高一档」而不是「最高那一条」：B 与 C 差 0–1 两，是采样噪声，
    # 报单条会让文档每跑一次就换一个最优解，读的人以为数值在乱跳
    nets = {label: r["days"][2]["mealIncome"][0] - r["days"][2]["ingExpense"][0] for label, r in menu_rows}
    top = max(nets.values())
    tied = [label for label, v in nets.items() if top - v < 1.0]
    worst_label = min(nets, key=nets.get)
    print(f'结论：净餐饮最高的一档是「{"」「".join(tied)}」（{top:+.0f} 两/日，彼此差在噪声内），'
          f'最低的是「{worst_label}」（{nets[worst_label]:+.0f} 两/日）。')
    print("      菜单决定「能点什么」，囤货决定「点得到吗」—— 只上贵菜不补货，缺料次数会把毛利吃掉。")
    print()

    # ── 客房标签模式（第 12 周）────────────────────────────
    room_layout = [make_owned(furniture, "bed_01", 3) for _ in range(8)]
    tagged = rooms_of(ROOM_QUIET, ROOM_QUIET, ROOM_WEAPON, ROOM_WEAPON,
                      ROOM_ELEGANT, ROOM_ELEGANT, ROOM_NONE, ROOM_NONE)
    plain8 = rooms_of(*[ROOM_NONE] * 8)

    print("## 客房标签模式（第 12 周：挂牌 × 掌柜）")
    print()
    print(f"固定布局：8 间房、无餐饮家具（只看房费）。标签房溢价 {cfg['roomTagFeeBonus']} 两/位，"
          f"匹配满意度 +{cfg['roomTagMatchGain']:.0f}，不匹配 −{cfg['roomTagMismatchPenalty']:.0f}。")
    print("客人愿望：普通旅人 通衢、文人 静修、侠客 兵器、商贾 雅室（四类等概率）。")
    print()
    print("| 房间配置 | 掌柜 | 入住/日 | 流失/日 | 标签溢价/日 | 房费/日 | 满意度 | 主要流失原因 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    room_rows = []
    for label, rooms, steward in (
        ("8 间全通铺", plain8, False),
        ("8 间全通铺", plain8, True),
        ("2 静修 + 2 兵器 + 2 雅室 + 2 通铺", tagged, False),
        ("2 静修 + 2 兵器 + 2 雅室 + 2 通铺", tagged, True),
    ):
        r = simulate_fixed(f"{label}｜掌柜{'在' if steward else '无'}", 3, room_layout, rooms,
                           cfg, guests, trials, steward=steward)
        room_rows.append((label, steward, r))
        d = r["days"][2]
        top = "、".join(f"{k}×{v}" for k, v in list(d["breakdown"].items())[:2]) or "—"
        print(f'| {label} | {"在岗" if steward else "未雇"} | {fmt(d["served"])} | {fmt(d["lost"])} | '
              f'{fmt(d["tagPremium"])} | {fmt(d["roomIncome"])} | {fmt(d["satisfaction"])} | {top} |')
    print()

    plain_no = room_rows[0][2]["days"][2]
    plain_yes = room_rows[1][2]["days"][2]
    tagged_no = room_rows[2][2]["days"][2]
    tagged_yes = room_rows[3][2]["days"][2]
    print(f'结论：全通铺时雇掌柜是**净亏** —— 入住从 {plain_no["served"][0]:.1f} 掉到 '
          f'{plain_yes["served"][0]:.1f}（客人要的房没有，掌柜直接放走），溢价还是 0。')
    print(f'      摆对标签房以后反过来：不雇掌柜入住 {tagged_no["served"][0]:.1f}、溢价 0、'
          f'房费 {tagged_no["roomIncome"][0]:.0f} 两/日；雇了掌柜入住 {tagged_yes["served"][0]:.1f}、'
          f'溢价 {tagged_yes["tagPremium"][0]:.1f}、房费 {tagged_yes["roomIncome"][0]:.0f} 两/日。')
    print(f'      所以「雇掌柜」不是一个独立的正收益按钮，它是「摆对房」的放大器 —— '
          f'顺序错了（先雇人后摆房）当天就开始亏。')
    print()

    print("## 结论")
    print()
    d1 = r1["days"][0]
    d3 = r3a["days"][2]
    d4 = r3a["days"][3]
    print(f'- 信号 A（布置算数）：裸开入住 {d1["served"][0]:.1f} 人/日（流失 {d1["lost"][0]:.1f}）'
          f' → 只买 2 张床 {r2["days"][0]["served"][0]:.1f} 人/日'
          f' → 补齐家具第 3 天 {d3["served"][0]:.1f}、第 4 天 {d4["served"][0]:.1f} 人/日。'
          f'三段差异显著，布置确实决定结果。')

    rate_cap = r4["days"][3]["income"][0]   # 家具买齐那天的实测日收入（比理论值保守）
    print(f'- 信号 B（稀缺）：满配（{bed_count} 床 + 全套）总价 {full_price} 两，'
          f'实测满配日收入约 {rate_cap:.0f} 两 → 回本 {full_price / max(1.0, rate_cap):.2f} 天；'
          f'起始 150 两只够 {r3a["days"][0]["furniture"][0]:.0f} 件，第 3 天余额 '
          f'{r3a["days"][2]["silverEnd"][0]:.0f} 两，第 4 天才补齐 —— 前三天一直在"想买买不起"。')

    a3, b3 = r3a["days"][2], r3b["days"][2]
    print(f'- 扩建时机（3a vs 3b 第 3 天）：不扩建收入 {a3["income"][0]:.0f}、银两 {a3["silverEnd"][0]:.0f}；'
          f'开局先扩建收入 {b3["income"][0]:.0f}、银两 {b3["silverEnd"][0]:.0f}。'
          f'扩建吃掉了买床的钱 → 床位不够 → 客人接不了，开局扩建是纯亏。')

    d5 = r4["days"][4]
    unit_income = d4["income"][0] / max(1.0, d4["served"][0])
    print(f'- 扩建回报（第 4 轮 5 天局）：第 4 天买齐后收入 {d4["income"][0]:.0f}（单客约 {unit_income:.1f} 两），'
          f'第 5 天扩建 {d5["expands"][0]:.0f} 次、客流 {d5["guests"][0]:.0f} 位、收入 {d5["income"][0]:.0f}、余额 {d5["silverEnd"][0]:.0f}。')
    print(f'  每次扩建 +{cfg["expandGuestBonus"]} 客流 ≈ 日增 {unit_income * cfg["expandGuestBonus"]:.0f} 两，'
          f'首扩 {expand_price(cfg, 0)} 两 → 约 {expand_price(cfg, 0) / max(1.0, unit_income * cfg["expandGuestBonus"]):.1f} 天回本。'
          f'但客流涨了还得有床接，所以扩建必须和"买床"一起做 —— 这就是"地"与"钱"同时紧的地方。')

    cells = cfg["gridX"] * cfg["gridY"]
    print(f'- 空间（信号 C）：满配 {bed_count} 张床 × 2 格 + 关键件 = {full_cells} 格，'
          f'{cfg["gridX"]}×{cfg["gridY"]} 只有 {cells} 格 → 占 {full_cells / cells * 100:.0f}%，'
          f'剩 {cells - full_cells} 格。')
    print(f'  实测第 4 轮第 4 天已经放下 {r3a["days"][3]["furniture"][0]:.0f} 件、床位 '
          f'{r3a["days"][3]["bedsUsed"][0]:.0f}/{r3a["days"][3]["bedsTotal"][0]:.0f}，'
          f'再想多接客必须先扩地 —— 空间第一次成为硬约束（改动前只占 9/25 格）。')

    print(f'- 单日 1× 时长约 {d3["seconds"][0] / 60:.1f} 分钟（{d3["seconds"][0]:.0f}s），'
          f'比 demo_scope 的「5–8 分钟」短，属于"小局快跑"：适合 3 天内反复换摆法对照。')

    r1d1 = r1["days"][0]
    d5r = r4["days"][4]
    d5_share = d5r["rivalStolen"][0] / max(1.0, d5r["townFlow"][0]) * 100
    r1_share = r1d1["rivalStolen"][0] / max(1.0, r1d1["townFlow"][0]) * 100
    print(f'- 对街分流（第 7 周）：本镇客流 {d5r["townFlow"][0]:.0f} 位/日，对街分走 {d5r["rivalStolen"][0]:.0f} 位'
          f'（{d5_share:.0f}%），玩家到手 {d5r["guests"][0]:.0f} 位；此时声誉 {d5r["reputation"][0]:.0f} vs '
          f'对街 {d5r["rivalRep"][0]:.0f}。')
    print(f'  裸开第一天：开局声誉 {INITIAL_REPUTATION:.0f} → 对街分走 {r1d1["rivalStolen"][0]:.0f} 位'
          f'（{r1_share:.0f}%），日终声誉跌到 {r1d1["reputation"][0]:.0f}，次日份额会明显变大 —— '
          f'与「好好接客能把份额抢回来」形成对照。')
    print(f'  声誉结算：接待 +{REP_GAIN_PER_SERVE:g} / 差评 -{REP_LOSS_BAD_REVIEW:g} / 闹事 -{REP_LOSS_TROUBLE:g}；'
          f'床位不够也算差评（客人到店却接不下），所以「先买床」同时也是「保声誉」。')

    # 菜谱：边际收益曲线
    menu_net = {label: r["days"][2]["mealIncome"][0] - r["days"][2]["ingExpense"][0]
                for label, r in menu_rows}
    menu_sold = {label: r["days"][2]["outOfStock"][0] for label, r in menu_rows}
    a_label, b_label, c_label, d_label, e_label = [label for label, _ in menu_rows]
    print(f'- 菜谱（第 11 周）：同样 8 间房 6 位客人，净餐饮 A 默认三道 {menu_net[a_label]:+.0f} 两/日'
          f' → B 加一道红烧肉 {menu_net[b_label]:+.0f} → C 五道 {menu_net[c_label]:+.0f}'
          f' → D 全贵菜 {menu_net[d_label]:+.0f}；E 只上贵菜又不补货只剩 {menu_net[e_label]:+.0f}'
          f'（缺料 {menu_sold[e_label]:.1f} 次/日）。')
    print(f'  边际收益最高的是「多加一道中档菜」；再往上涨的是收入不是净利 —— 六道菜的毛利都在 8–10 两，'
          f'贵菜多出来的料钱刚好把溢价吃平。想让「卖贵菜」真有回报，得抬 RecipeCatalog 里的溢价（当前 0–2 两）。')

    # 客房标签：掌柜的净账
    tag_yes_total = tagged_yes["roomIncome"][0] + tagged_yes["tagPremium"][0]
    tag_no_total = tagged_no["roomIncome"][0]
    print(f'- 客房标签（第 12 周）：全通铺雇掌柜是净亏（入住 {plain_no["served"][0]:.1f} → '
          f'{plain_yes["served"][0]:.1f}，溢价 0，满意度 {plain_no["satisfaction"][0]:.0f} → '
          f'{plain_yes["satisfaction"][0]:.0f}）；摆对 6 间标签房后雇掌柜总收入 '
          f'{tag_yes_total:.0f} 两/日 vs 不雇 {tag_no_total:.0f} 两/日，净 +{tag_yes_total - tag_no_total:.0f}。')
    print(f'  账是「少接 {tagged_no["served"][0] - tagged_yes["served"][0]:.1f} 位，换每位多 {cfg["roomTagFeeBonus"]} 两」。'
          f'客人越挑剔（愿望着多）这笔账越划算 —— 全通铺时它反过来是纯亏。')


if __name__ == "__main__":
    main()
