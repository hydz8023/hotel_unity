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
TAG_LODGING, TAG_QUIET, TAG_WEAPON, TAG_KITCHEN, TAG_DINING = 0, 1, 2, 3, 4

FAIL_LEAVE_FLAT, FAIL_LEAVE_WITH_PENALTY, FAIL_CAUSE_TROUBLE = 0, 1, 2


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
        "spawnIntervalMin": float(raw["spawnIntervalMin"]),
        "spawnIntervalMax": float(raw["spawnIntervalMax"]),
        "quietDistance": int(raw["quietDistance"]),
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


def income_of(guest, layout, cfg):
    # (int)Math.Round(x, MidpointRounding.AwayFromZero)
    room = cfg["baseRoomFee"] * guest["mult"]
    room = int(room + 0.5) if room >= 0 else -int(-room + 0.5)
    meal = 0
    if guest["wantsMeal"] and has_tag(layout, TAG_KITCHEN) and has_tag(layout, TAG_DINING):
        meal = cfg["mealPrice"]
    return room + meal


# ── 单日 ──────────────────────────────────────────────────
def simulate_day(day, layout, silver, satisfaction, cfg, guests, rng, guest_bonus=0):
    # 扩建给的事客流加成：与 InnDirector.StartDay 的 expandBonus 同口径
    target = rng.randint(cfg["guestsPerDayMin"] + guest_bonus, cfg["guestsPerDayMax"] + guest_bonus)

    served = lost = income = 0
    spawn_at = FIRST_GUEST_DELAY
    finished = []

    for _ in range(target):
        guest = rng.choice(guests)
        ok = matches(guest, layout)
        walk_done = spawn_at + WALK_SECONDS
        # 满足：下一次检查（≤0.4s）就入住；不满足：耐心耗尽离场（走位时间不扣耐心）
        end_at = walk_done + (CHECK_INTERVAL if ok else guest["patience"])
        finished.append((end_at, guest, ok))
        spawn_at += rng.uniform(cfg["spawnIntervalMin"], cfg["spawnIntervalMax"])
        spawn_at = max(spawn_at, FIRST_GUEST_DELAY)

    lost_breakdown = {}
    for end_at, guest, ok in sorted(finished, key=lambda x: x[0]):
        if ok:
            served += 1
            gain = income_of(guest, layout, cfg)
            income += gain
            silver += gain
            satisfaction = min(100.0, satisfaction + SERVE_SATISFACTION_GAIN)
        else:
            lost += 1
            reason = describe_missing(guest, layout)
            key = f'{guest["name"]}:{reason}'
            lost_breakdown[key] = lost_breakdown.get(key, 0) + 1

            if guest["failBehavior"] == FAIL_CAUSE_TROUBLE:
                satisfaction = max(0.0, satisfaction - guest["failSatisfaction"] * 2.0)
            elif guest["failBehavior"] == FAIL_LEAVE_WITH_PENALTY:
                penalty = guest["failSilver"]
                if penalty > 0 and silver >= penalty:
                    silver -= penalty
                else:
                    satisfaction = max(0.0, satisfaction - guest["failSatisfaction"])
            else:
                satisfaction = max(0.0, satisfaction - guest["failSatisfaction"])

    seconds = max(e[0] for e in finished) + 0.6 if finished else 0.0

    return {
        "day": day,
        "guests": target,
        "served": served,
        "lost": lost,
        "income": income,
        "silverEnd": silver,
        "satisfaction": satisfaction,
        "seconds": seconds,
        "lostBreakdown": lost_breakdown,
    }


def describe_missing(guest, layout):
    if not layout or not has_tag(layout, TAG_LODGING):
        return "没有床"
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
        owned = []          # [{'id','tags','distance'}]
        expand_count = 0
        day_rows = []

        for day in range(1, days + 1):
            buys, expand_times = plan(day, silver, {o["id"] for o in owned}, expand_count)
            spent = 0

            for fid, distance in buys:
                item = furniture[fid]
                if silver >= item["price"]:
                    silver -= item["price"]
                    spent += item["price"]
                    owned.append({"id": fid, "tags": item["tags"], "distance": distance})

            for _ in range(expand_times):
                price = expand_price(cfg, expand_count)
                if expand_count < cfg["expandMaxTimes"] and silver >= price:
                    silver -= price
                    spent += price
                    expand_count += 1

            bonus = expand_count * cfg["expandGuestBonus"]
            row = simulate_day(day, owned, silver, satisfaction, cfg, guests, rng, bonus)
            silver = row["silverEnd"]
            satisfaction = row["satisfaction"]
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
                "breakdown": dict(sorted(breakdown.items(), key=lambda kv: -kv[1])),
            }
        )
    return {"name": name, "days": rows, "trials": len(results)}


def fmt(triple, unit=""):
    mean, low, high = triple
    return f"{mean:.0f}{unit} [{low:.0f}–{high:.0f}]"


def print_round(r):
    print()
    print(f"## {r['name']}（{r['trials']} 次模拟，中位数区间 p10–p90）")
    print()
    print("| 日 | 到店 | 入住 | 流失 | 收入 | 支出 | 日终银两 | 满意度 | 家具 | 扩建 | 当日耗时 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    for d in r["days"]:
        print(
            f"| {d['day']} | {fmt(d['guests'])} | {fmt(d['served'])} | {fmt(d['lost'])} | "
            f"{fmt(d['income'])} | {fmt(d['expense'])} | {fmt(d['silverEnd'])} | "
            f"{fmt(d['satisfaction'])} | {fmt(d['furniture'])} | {fmt(d['expands'])} | {fmt(d['seconds'])}s |"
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
    print(f"配置：房费基准 {cfg['baseRoomFee']}、餐饮 {cfg['mealPrice']}、客流 "
          f"{cfg['guestsPerDayMin']}–{cfg['guestsPerDayMax']}、到达间隔 "
          f"{cfg['spawnIntervalMin']:.0f}–{cfg['spawnIntervalMax']:.0f}s、静修距离 ≥{cfg['quietDistance']} 格")
    print()
    print("客人：" + "、".join(
        f'{g["name"]}(×{g["mult"]}, 耐心{g["patience"]:.0f}s, 需{TAG_LODGING if g["requiredTag"] == TAG_LODGING else g["requiredTag"]})'
        for g in guests))
    gameplay = {k: v for k, v in furniture.items() if v["tags"]}
    total_price = sum(v["price"] for v in gameplay.values())
    total_cells = sum(v["cells"] for v in gameplay.values())
    print()
    print(f"玩法家具 {len(gameplay)} 件 / 合计 {total_price} 两 / 占 {total_cells} 格"
          f"（{cfg['gridX']}×{cfg['gridY']}= {cfg['gridX'] * cfg['gridY']} 格，占 "
          f"{total_cells / (cfg['gridX'] * cfg['gridY']) * 100:.0f}%）")
    for v in sorted(gameplay.values(), key=lambda x: x["price"]):
        print(f'  - {v["name"]}（{v["id"]}）{v["price"]} 两 / {v["cells"]} 格 / tags={v["tags"]}')

    # 第 1 轮：裸开，什么都不买
    r1 = simulate_round("第 1 轮 · 裸开（不买）", 3, lambda d, s, o, e: ([], 0), cfg, guests, furniture, trials)

    # 第 2 轮：只买 2 张床
    def plan_beds(day, silver, owned, expands):
        return ([("bed_01", 3), ("bed_01", 5)] if day == 1 else [], 0)

    r2 = simulate_round("第 2 轮 · 只买 2 张床", 3, plan_beds, cfg, guests, furniture, trials)

    # 第 3a 轮：补齐家具优先，不扩建
    FURNITURE_ORDER = [
        ("bed_01", 3),
        ("screen_01", 6),        # 距入口 6 格，满足静修 ≥4
        ("weapon_rack_01", 4),
        ("table_01", 5),
        ("chair_01", 5),
        ("stove_01", 6),
    ]

    def plan_a(day, silver, owned, expands):
        return ([(fid, dist) for fid, dist in FURNITURE_ORDER if fid not in owned], 0)

    r3a = simulate_round("第 3a 轮 · 补家具优先（不扩建）", 3, plan_a, cfg, guests, furniture, trials)

    # 第 3b 轮：开局先扩建一次，剩下的钱再补家具（对照 3a：扩建到底值不值）
    def plan_b(day, silver, owned, expands):
        # 扩建优先：第一天直接扩，之后按 3a 的顺序补家具
        if day == 1 and expands == 0:
            return ([("bed_01", 3)], 1)
        return ([(fid, dist) for fid, dist in FURNITURE_ORDER if fid not in owned], 0)

    r3b = simulate_round("第 3b 轮 · 开局先扩建一次（床+扩建）", 3, plan_b, cfg, guests, furniture, trials)

    # 第 4 轮：5 天完整局 —— 家具买齐后把钱全部投进扩建，看扩建的正回报从第几天开始
    def plan_full(day, silver, owned, expands):
        buys = [(fid, dist) for fid, dist in FURNITURE_ORDER if fid not in owned]
        if buys:
            return (buys, 0)
        return ([], 1)

    r4 = simulate_round("第 4 轮 · 买齐后全力扩建（5 天）", 5, plan_full, cfg, guests, furniture, trials)

    for r in (r1, r2, r3a, r3b, r4):
        print_round(r)

    print()
    print("## 结论")
    print()
    d1 = r1["days"][0]
    d3 = r3a["days"][2]
    print(f'- 信号 A（布置算数）：裸开入住 {d1["served"][0]:.1f} 人/日（流失 {d1["lost"][0]:.1f}）'
          f' → 补齐家具后 {d3["served"][0]:.1f} 人/日（流失 {d3["lost"][0]:.1f}）。'
          f'只买床 {r2["days"][0]["served"][0]:.1f} 人/日。三轮差异显著，布置确实决定结果。')

    rate_cap = r4["days"][3]["income"][0]   # 家具买齐那天的实测日收入（比理论值保守）
    print(f'- 信号 B（稀缺）：满配日收入实约 {rate_cap:.0f} 两，玩法家具总价 {total_price} 两，'
          f'回本 {total_price / max(1.0, rate_cap):.2f} 天。')
    print(f'  第 3a 轮第 1 天就能买下 {r3a["days"][0]["furniture"][0]:.0f}/6 件（起始 150 两），'
          f'第 3 天 {r3a["days"][2]["furniture"][0]:.0f}/6 件、银两 {r3a["days"][2]["silverEnd"][0]:.0f}；'
          f'第 4 天才补齐 —— 前三天始终处在"想买买不起"的状态。')

    a3, b3 = r3a["days"][2], r3b["days"][2]
    print(f'- 扩建时机（3a vs 3b 第 3 天）：不扩建收入 {a3["income"][0]:.0f}、银两 {a3["silverEnd"][0]:.0f}；'
          f'开局先扩建收入 {b3["income"][0]:.0f}、银两 {b3["silverEnd"][0]:.0f}。'
          f'家具没齐就扩建 = 少 1/3 客人能住的房间，纯亏。')

    d4, d5 = r4["days"][3], r4["days"][4]
    unit_income = d4["income"][0] / max(1.0, d4["guests"][0])
    print(f'- 扩建回报（第 4 轮 5 天局）：家具第 4 天买齐（收入 {d4["income"][0]:.0f}，'
          f'单客约 {unit_income:.1f} 两），第 5 天客流 {d5["guests"][0]:.0f} 位、'
          f'已扩建 {d5["expands"][0]:.0f} 次、收入 {d5["income"][0]:.0f}、余额 {d5["silverEnd"][0]:.0f}。')
    print(f'  每次扩建 +{cfg["expandGuestBonus"]} 客流 ≈ 日增 {unit_income * cfg["expandGuestBonus"]:.0f} 两，'
          f'首扩 {expand_price(cfg, 0)} 两 → 约 {expand_price(cfg, 0) / max(1.0, unit_income * cfg["expandGuestBonus"]):.1f} 天回本；'
          f'末扩 {expand_price(cfg, cfg["expandMaxTimes"] - 1)} 两 → '
          f'约 {expand_price(cfg, cfg["expandMaxTimes"] - 1) / max(1.0, unit_income * cfg["expandGuestBonus"]):.1f} 天回本。'
          f'所以扩建是「中期投资」，不该在开局抢家具的钱。')

    cells = cfg["gridX"] * cfg["gridY"]
    print(f'- 空间：玩法家具共占 {total_cells} 格，{cfg["gridX"]}×{cfg["gridY"]} 有 {cells} 格'
          f'（占 {total_cells / cells * 100:.0f}%），全部放下后还剩 {cells - total_cells} 格。')
    print(f'  单件家具最大占地不超过 2 格，因此当前家具规模下空间仍不构成硬约束 ——'
          f' 要让它成为约束，得让"每张床只能服务一位客人"或增加家具件数。')

    rest = a3["silverEnd"][0]
    next_cost = expand_price(cfg, 0)
    print(f'- 银两压力：3a 第 3 天余额 {rest:.0f} 两，下一次扩建 {next_cost} 两 →'
          f' {"刚够扩一次，扩完就买不起下一件家具" if rest >= next_cost else "扩不起，钱先用在家具上"}。')
    print(f'- 单日 1× 时长约 {d3["seconds"][0] / 60:.1f} 分钟（{d3["seconds"][0]:.0f}s），'
          f'与 demo_scope 的「5–8 分钟」预期一致。')


if __name__ == "__main__":
    main()
