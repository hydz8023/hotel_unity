#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Playtest 模型仿真（不启动 Unity，不做真实输入）。

用途：在 Unity playtest 之前先跑一遍「机制层面」的三轮对照，回答信号 A/B/C
里那些纯数值问题（要不要买这件家具、扩建值不值、日收入和家具总价的比例）。

口径来源（都在代码里，改这里必须同步改代码）：
  - InnDirector.DayLoop / StartDay / WaitForDayEnd / EndDay
  - Guest.UpdateWalking / UpdateWaiting（走 1.2s 后开始扣耐心，每 0.4s 判一次需求）
  - InnDirector.OnGuestServed / OnGuestLeft（满意度与失败惩罚）
  - NeedMatcher.Matches / CalculateIncome
数值来源：直接解析 Assets/Resources/InnConfig.asset、Resources/Guests/*.asset、Data/*.asset

**它不是 Unity 的替代品**：射线拾取、拖拽手感、面板遮挡、帧率这些只能真跑。
这里只负责「同样的规则、同样的数值，一天会发生什么」。

用法：
    python Tools/playtest_sim.py            # 默认每轮 300 次
    python Tools/playtest_sim.py 2000       # 提高采样次数
"""

import glob
import os
import random
import statistics
import sys

import yaml

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

GUEST_DIR = os.path.join(ROOT, "Assets", "Resources", "Guests")
DATA_DIR = os.path.join(ROOT, "Assets", "Data")
CONFIG_PATH = os.path.join(ROOT, "Assets", "Resources", "InnConfig.asset")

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
TAG_LODGING, TAG_QUIET, TAG_WEAPON, TAG_KITCHEN, TAG_DINING = 0, 1, 2, 3, 4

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
    }


def load_guests():
    guests = []
    for path in sorted(glob.glob(os.path.join(GUEST_DIR, "*.asset"))):
        raw = load_mono(path)
        guests.append(
            {
                "id": raw["guestTypeId"],
                "name": raw["displayName"],
                "mult": float(raw["roomFeeMultiplier"]),
                "wantsMeal": bool(raw["wantsMeal"]),
                "requiredTag": int(raw["requiredTag"]),
                "minDistance": int(raw["minDistanceToEntry"]),
                "patience": float(raw["patienceSeconds"]),
                "failBehavior": int(raw["failBehavior"]),
                "failSilver": int(raw["failSilverPenalty"]),
                "failSatisfaction": float(raw["failSatisfactionPenalty"]),
            }
        )
    return guests


def load_furniture():
    items = {}
    for path in sorted(glob.glob(os.path.join(DATA_DIR, "*.asset"))):
        raw = load_mono(path)
        fid = raw.get("furnitureId")
        if not fid:
            continue
        items[fid] = {
            "id": fid,
            "name": raw.get("furnitureName", fid),
            "price": int(raw.get("price", 0)),
            "cells": int(raw["gridSize"]["x"]) * int(raw["gridSize"]["y"]),
            "tags": [int(t) for t in (raw.get("providesTags") or [])],
            "seats": int(raw.get("diningSeats", 0)),
            "roomBonus": int(raw.get("roomFeeBonus", 0)),
            "mealBonus": int(raw.get("mealBonus", 0)),
        }
    return items


# ── NeedMatcher 的等价实现 ────────────────────────────────
def has_tag(layout, tag):
    return any(tag in f["tags"] for f in layout)


def has_qualifying(layout, tag, min_distance):
    return any(tag in f["tags"] and f["distance"] >= min_distance for f in layout)


def matches(guest, layout):
    if not layout:
        return False
    if not has_tag(layout, TAG_LODGING):
        return False
    if guest["requiredTag"] == TAG_LODGING:
        return True
    return has_qualifying(layout, guest["requiredTag"], guest["minDistance"])


def make_owned(furniture, fid, distance):
    """按资产数据造一件"已放置家具"快照，字段与 simulate_round 里的 owned 一致。"""
    item = furniture[fid]
    return {"id": fid, "tags": item["tags"], "distance": distance,
            "seats": item["seats"], "roomBonus": item["roomBonus"],
            "mealBonus": item["mealBonus"]}


def meal_value(layout, cfg):
    """餐费 = 基准 + 翻台加成（每 mealSeatsPerBonus 个餐位 +1，封顶）+ 备料加成（橱柜累加，封顶）。

    与 NeedMatcher.MealValue 同口径：第一件餐饮家具不算加成，所以是 (seats-1)/per。
    """
    seats = sum(max(0, f.get("seats", 0)) for f in layout)
    per = max(1, cfg["mealSeatsPerBonus"])
    seat_bonus = 0 if seats <= 0 else min(max(0, cfg["mealSeatBonusMax"]), (seats - 1) // per)
    cabinet = min(max(0, cfg["mealCabinetBonusMax"]), sum(max(0, f.get("mealBonus", 0)) for f in layout))
    return max(0, cfg["mealPrice"]) + seat_bonus + cabinet


def income_of(guest, layout, cfg):
    # (int)Math.Round(x, MidpointRounding.AwayFromZero)
    room = cfg["baseRoomFee"] * guest["mult"]
    room = int(room + 0.5) if room >= 0 else -int(-room + 0.5)
    # 房费加成取全场最好的那张床（NeedMatcher.BestRoomFeeBonus）
    room += max([f.get("roomBonus", 0) for f in layout] or [0])
    meal = 0
    if guest["wantsMeal"] and has_tag(layout, TAG_KITCHEN) and has_tag(layout, TAG_DINING):
        meal = meal_value(layout, cfg)
    return room + meal


# ── 单日 ──────────────────────────────────────────────────
def bed_slots(layout, cfg):
    """本日总铺位 = 床数 × 每床每日接待数（InnDirector.GetSnapshot → BedLedger.Configure）。"""
    beds = sum(1 for f in layout if TAG_LODGING in f["tags"])
    return beds * max(1, cfg["bedCapacityPerDay"])


def simulate_day(day, layout, silver, satisfaction, cfg, guests, rng, guest_bonus=0, target=None,
                 town_flow=None, rival_stolen=0):
    # target 由调用方算好（本镇客流先被对街分走一部分）；不传则按旧口径自己摇
    if target is None:
        target = rng.randint(cfg["guestsPerDayMin"] + guest_bonus, cfg["guestsPerDayMax"] + guest_bonus)
    if town_flow is None:
        town_flow = target + rival_stolen

    slots_total = bed_slots(layout, cfg)
    slots_used = 0
    served = lost = income = 0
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

    # 按「判定时刻」先后分配铺位：先到先得，且当日内不释放（一张床每天只接一位）
    events.sort(key=lambda e: e[0])

    lost_breakdown = {}
    last_end = 0.0
    for check_at, walk_done, guest in events:
        tags_ok = matches(guest, layout)
        if tags_ok and slots_used < slots_total:
            slots_used += 1
            served += 1
            gain = income_of(guest, layout, cfg)
            income += gain
            silver += gain
            satisfaction = min(100.0, satisfaction + SERVE_SATISFACTION_GAIN)
            rep_delta += REP_GAIN_PER_SERVE
            last_end = max(last_end, check_at)
            continue

        lost += 1
        reason = describe_missing(guest, layout, bed_full=tags_ok and slots_used >= slots_total)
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
        "silverEnd": silver,
        "satisfaction": satisfaction,
        "seconds": seconds,
        "bedsUsed": slots_used,
        "bedsTotal": slots_total,
        "lostBreakdown": lost_breakdown,
        "repDelta": rep_delta,
        "townFlow": town_flow,
        "rivalStolen": rival_stolen,
    }


def describe_missing(guest, layout, bed_full=False):
    if not layout or not has_tag(layout, TAG_LODGING):
        return "没有床"
    if bed_full:
        return "床位已满"
    if guest["requiredTag"] == TAG_LODGING:
        return "需求已满足"
    name = {TAG_QUIET: "屏风", TAG_WEAPON: "兵器架", TAG_KITCHEN: "灶台", TAG_DINING: "桌椅"}.get(
        guest["requiredTag"], str(guest["requiredTag"])
    )
    if not has_tag(layout, guest["requiredTag"]):
        return "缺少" + name
    return f"{name}离入口太近（需≥{guest['minDistance']}格）"


# ── 一轮（连续 N 天，每天开始按策略买家具 / 扩建）───────
def expand_price(cfg, expand_count):
    return cfg["expandCost"] + expand_count * cfg["expandCostGrowth"]


def simulate_round(name, days, plan, cfg, guests, furniture, trials, seed=20261202):
    """plan(day, silver, owned_ids, expand_count) -> (buys, expand_times)

    buys: [(furnitureId, distanceToEntry), ...]  当天想买的东西（钱不够就跳过）
    expand_times: 当天想扩建几次（同样受银两与次数上限约束）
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

            for _ in range(expand_times):
                price = expand_price(cfg, expand_count)
                if expand_count < cfg["expandMaxTimes"] and silver >= price:
                    silver -= price
                    spent += price
                    expand_count += 1

            bonus = expand_count * cfg["expandGuestBonus"]
            town_flow = rng.randint(cfg["guestsPerDayMin"] + bonus, cfg["guestsPerDayMax"] + bonus)
            # 与 InnRival.TakeGuests 同口径：份额按声誉差算，小数部分跨天累积
            steal_rate = cfg["rivalStealBase"] + (rival_rep - reputation) * cfg["rivalStealPerPoint"]
            steal_rate = min(STEAL_RATE_MAX, max(STEAL_RATE_MIN, steal_rate))
            want = town_flow * steal_rate + rival_carry
            stolen = int(want)
            stolen = min(stolen, max(0, town_flow - 1))
            rival_carry = max(0.0, min(1.0, want - stolen))

            row = simulate_day(day, owned, silver, satisfaction, cfg, guests, rng, bonus,
                               target=town_flow - stolen, town_flow=town_flow, rival_stolen=stolen)
            silver = row["silverEnd"]
            satisfaction = row["satisfaction"]
            reputation = min(100.0, max(0.0, reputation + row["repDelta"]))
            rival_rep += cfg["rivalDailyGrowth"]
            row["reputation"] = reputation
            row["rivalRep"] = rival_rep
            row["expense"] = spent
            row["furniture"] = len(owned)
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
        for r in results:
            for k, v in r[i]["lostBreakdown"].items():
                breakdown[k] = breakdown.get(k, 0) + v

        rows.append(
            {
                "day": i + 1,
                "guests": stat("guests"),
                "served": stat("served"),
                "lost": stat("lost"),
                "income": stat("income"),
                "expense": stat("expense"),
                "silverEnd": stat("silverEnd"),
                "satisfaction": stat("satisfaction"),
                "seconds": stat("seconds"),
                "furniture": stat("furniture"),
                "expands": stat("expands"),
                "bedsUsed": stat("bedsUsed"),
                "bedsTotal": stat("bedsTotal"),
                "townFlow": stat("townFlow"),
                "rivalStolen": stat("rivalStolen"),
                "reputation": stat("reputation"),
                "rivalRep": stat("rivalRep"),
                "breakdown": dict(sorted(breakdown.items(), key=lambda kv: -kv[1])),
            }
        )
    return {"name": name, "days": rows, "trials": len(results)}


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
        f'{g["name"]}(×{g["mult"]}, 耐心{g["patience"]:.0f}s, 需{TAG_LODGING if g["requiredTag"] == TAG_LODGING else g["requiredTag"]})'
        for g in guests))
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

    # 第 1 轮：裸开，什么都不买
    r1 = simulate_round("第 1 轮 · 裸开（不买）", 3, lambda d, s, o, e: ([], 0), cfg, guests, furniture, trials)

    # 第 2 轮：只买 2 张床（床位上限 = 2，看"有床但不够"长什么样）
    def plan_beds(day, silver, owned, expands):
        return ([("bed_01", 3), ("bed_01", 5)] if day == 1 else [], 0)

    r2 = simulate_round("第 2 轮 · 只买 2 张床", 3, plan_beds, cfg, guests, furniture, trials)

    # 第 3a 轮：按愿望单补家具，不扩建（空间够不够放床）
    def plan_a(day, silver, owned, expands):
        return (plan_from_wishlist(owned), 0)

    r3a = simulate_round("第 3a 轮 · 补家具优先（不扩建）", 4, plan_a, cfg, guests, furniture, trials)

    # 第 3b 轮：开局先扩建一次，剩下的钱再补家具（对照 3a：扩建到底值不值）
    def plan_b(day, silver, owned, expands):
        if day == 1 and expands == 0:
            return ([("bed_01", 3)], 1)
        return (plan_from_wishlist(owned), 0)

    r3b = simulate_round("第 3b 轮 · 开局先扩建一次（床+扩建）", 4, plan_b, cfg, guests, furniture, trials)

    # 第 4 轮：5 天完整局 —— 愿望单买齐后把钱全部投进扩建，看扩建的正回报从第几天开始
    def plan_full(day, silver, owned, expands):
        buys = plan_from_wishlist(owned)
        if buys:
            return (buys, 0)
        return ([], 1)

    r4 = simulate_round("第 4 轮 · 买齐后全力扩建（5 天）", 5, plan_full, cfg, guests, furniture, trials)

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


if __name__ == "__main__":
    main()
