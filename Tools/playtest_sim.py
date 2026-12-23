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
  - InnKitchen.Tick / Enqueue / DrainAll（第 15 周：串行厨房 + 队列上限）
  - InnWaiterStamina（体力与歇脚）、InnDirector.TryServeGuest 的小费口径
  - InnPayroll.TotalWage / InnDirector.PayDailyWages（第 15 周：开工预付工钱）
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
import math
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
EVENT_PATH = os.path.join(ROOT, "Assets", "script", "FactionEventCatalog.cs")
EVENT_BOOK_PATH = os.path.join(ROOT, "Assets", "script", "FactionEventBook.cs")

# ── 与代码对齐的常量 ───────────────────────────────────────
FIRST_GUEST_DELAY = 3.0      # InnDirector.firstGuestDelay
WALK_SECONDS = 1.2           # Guest.walkDuration
CHECK_INTERVAL = 0.4         # Guest.CheckInterval
INITIAL_SATISFACTION = 60.0  # InnDirector.initialSatisfaction
SERVE_SATISFACTION_GAIN = 3.0
INITIAL_REPUTATION = 50.0     # InnReputation.Initial
REP_MAX = 120.0               # InnReputation.Max（第 23 周由 100 提到 120）
REP_GAIN_PER_SERVE = 1.5      # InnReputation.GainPerServed
REP_TAPER = 0.7               # InnReputation.OnServed 的递减系数：接近上限时只剩三成速度
REP_LOSS_BAD_REVIEW = 3.0     # InnReputation.LossPerBadReview
REP_LOSS_TROUBLE = 5.0        # InnReputation.LossPerTrouble


def apply_rep_delta(value, delta):
    """与 InnReputation.OnServed 同口径：正增长按当前值递减，扣分不递减。

    用当天开始时的声誉近似 taper（代码里是逐位实时算），误差在 0.1 点内，
    不影响「第几天顶满」这个结论。
    """
    if delta > 0:
        delta *= 1.0 - REP_TAPER * (value / REP_MAX)
    return min(REP_MAX, max(0.0, value + delta))

# 第 15 周第 4 步：护院（InnGuard）。在岗时闹事只按「差评」那一档扣。
# 口径来源：InnGuard.TroubleLoss —— 5 点压回 3 点，满意度照扣。
GUARD_TROUBLE_LOSS = 3.0

STEAL_RATE_MIN, STEAL_RATE_MAX = 0.02, 0.40   # InnRival.MinStealRate / MaxStealRate

# 第 17 周：三档预设难度，与 InnDifficultyTable 逐项对齐。
# 「江湖掌柜」必须全 1 —— 第 9–16 周所有仿真结论都按这一档量。
DIFFICULTIES = {
    "闲云野鹤": {"silver": 1.5, "wage": 0.8, "patience": 1.3, "picky": 0.0,
                 "chance": 0.7, "severity": 0.6},
    "江湖掌柜": {"silver": 1.0, "wage": 1.0, "patience": 1.0, "picky": 0.0,
                 "chance": 1.0, "severity": 1.0},
    "龙门客栈": {"silver": 0.7, "wage": 1.25, "patience": 0.9, "picky": 0.5,
                 "chance": 1.3, "severity": 1.4},
}

def difficulty_tier(name):
    return DIFFICULTIES.get(name, DIFFICULTIES["江湖掌柜"])

def scaled_wage(base, tier):
    return int(math.ceil(base * tier["wage"]))

def scaled_severity(base, tier):
    """只放大负面；奖励不动（InnDifficultyTable.Severity）。"""
    return base if base >= 0 else -max(1, int(round(-base * tier["severity"])))

def take_rival_guests(rivals, town_flow, reputation):
    """三家对手分账，与 InnRivals.TakeGuests 同口径。

    rivals 每项 = [名字, 声誉, 日涨, 基准份额, 每点份额, carry]。
    每家按「本镇总客流」独立算想抢几位（并行口径），额度按先后顺序发放（串行口径），
    合计不超过 town_flow - 1。被额度截断的部分留在 carry 里，不作废。
    """
    if town_flow <= 0:
        return 0
    room = max(0, town_flow - 1)
    taken_total = 0
    for rv in rivals:
        # v1.1 方向三：对手阶段 —— 扩张(≥80) 基准 +0.02、拼命(≤25) 基准 +0.04；关门(≤10) 不再分客
        if rv[1] <= 10.0:
            rv[5] = 0.0
            continue
        mood_bonus = 0.04 if rv[1] <= 25.0 else (0.02 if rv[1] >= 80.0 else 0.0)
        steal_rate = min(1.0, rv[3] + mood_bonus) + (rv[1] - reputation) * rv[4]
        steal_rate = min(STEAL_RATE_MAX, max(STEAL_RATE_MIN, steal_rate))
        want = town_flow * steal_rate + rv[5]
        quota = max(0, room - taken_total)
        taken = min(int(want), quota)
        rv[5] = max(0.0, min(1.0, want - taken))
        taken_total += taken
    return taken_total


# 第 16 周：前瞻风闻，与 InnForecast 同口径（今天预告、明天生效）
FORECAST_CYCLE = [0, 1, 0, 2, 3, 0, 1, 2]   # 0=无 1=涨价 2=节日 3=淡日
FORECAST_PRICE_MULT = 2.0                    # 米菜单价 1 两，×1.5 取整后也是 ×2
FORECAST_FESTIVAL_FEE = 4
FORECAST_FESTIVAL_GUESTS = 2
FORECAST_QUIET_GUESTS = 2


def forecast_for_day(day):
    if day <= 0 or day < 3:
        return 0
    return FORECAST_CYCLE[(day - 3) % len(FORECAST_CYCLE)]


def forecast_active(day):
    return forecast_for_day(day - 1)


def forecast_guest_delta(day):
    k = forecast_active(day)
    return FORECAST_FESTIVAL_GUESTS if k == 2 else (-FORECAST_QUIET_GUESTS if k == 3 else 0)


def forecast_room_fee_bonus(day):
    return FORECAST_FESTIVAL_FEE if forecast_active(day) == 2 else 0


def forecast_price_mult(day):
    return FORECAST_PRICE_MULT if forecast_active(day) == 1 else 1.0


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
# Phase 2/5 开局自带（免费）：大堂 1 木桌 + 4 板凳 + 1 柜台（5 餐位）+ 后院 1 口土灶
# 口径来源：Assets/script/InnStarterLayout.cs。开局家具不可卖/不可拆、不花银两。
STARTER_OWNED = [("table_01", 1), ("stool_01", 4), ("counter_01", 1), ("stove_01", 1)]

# 后厨工位（Phase 5，KitchenStation 枚举值 → 掩码位）：1 土灶 / 2 大灶 / 3 蒸笼 / 4 烤炉
# 口径来源：Assets/script/InnKitchenStation.cs。土灶档 = 任意明火（土灶/大灶/烤炉）。
STATION_MASK = {"Stove": 1 << 0, "BigStove": 1 << 1, "Steamer": 1 << 2, "Grill": 1 << 3}
FIRE_MASK = STATION_MASK["Stove"] | STATION_MASK["BigStove"] | STATION_MASK["Grill"]

MENU_MIN_SERVED = 3          # InnMenu.MinServed
MENU_MAX_SERVED = 5          # InnMenu.MaxServed
MENU_CROWD_WEIGHT = 3        # InnMenu.CrowdWeight

# ── 厨房 / 跑堂 / 工钱（第 15 周）─────────────────────────
# 口径来源：InnDirector.KitchenSpeed / PumpKitchen / TryServeGuest、InnKitchen（串行 + 上限）、
#           InnWaiterStamina（体力与歇脚）、InnPayroll（工钱）。改 C# 必须同步改这里。
KITCHEN_BASE_SPEED = 1.6        # 一个厨子 + 一口灶（InnDirector.KitchenSpeed 的 1.6f）
KITCHEN_SPEED_PER_STOVE = 0.15  # 第 2 口灶起每口 +0.15
KITCHEN_SPEED_MAX = 4.0         # 上限：刀法是花银子买的，不该被满灶台吃掉
# 打烊前的等待（InnDirector.WaitForDayEnd）：客人走完但厨房还有单时，先等出菜再结账。
# 有厨子等 20 秒、没厨子只等 6 秒（给玩家按 K 的机会），超时就走打烊清算。
CLOSING_WAIT_WITH_COOK = 20.0
CLOSING_WAIT_NO_COOK = 6.0
WAITER_STAMINA_TIRED = 20.0     # InnWaiterStamina.TiredAt（=20 算累）
WAITER_STAMINA_RESUME = 60.0    # InnWaiterStamina.ResumeAt
# 跑堂待命位（入口往里 1.5 格）到客人排队位的直线距离：5×5 格子、cellSize 2m，
# 客人走 1.2s 后停在门口一带，取 2.5m 作平均 —— 这是全脚本唯一一个「量出来的估计值」，
# 只影响「能不能在 6 秒宽限内接到人」，不影响收入结构。
WAITER_TRIP_METERS = 2.5

FAIL_LEAVE_FLAT, FAIL_LEAVE_WITH_PENALTY, FAIL_CAUSE_TROUBLE = 0, 1, 2

# ── 第 15 周第 3 步：说书人（InnStoryteller）────────────────
# 口径来源：InnStoryteller 的四个常量。改 C# 必须同步改这里。
STORYTELLER_GUEST_ID = "scholar"   # 客池里文人那条（guest_scholar.asset 的 guestTypeId）
STORYTELLER_TEA_SEATS = 2          # 茶座门槛：大堂餐位 ≥ 2 才开得了讲
STORYTELLER_SCHOLAR_PER_DAY = 1    # 开讲时每天多招一位文人
STORYTELLER_REP_BONUS = 0.5        # 每接待一位多攒的声望
STORYTELLER_RUMOR_BONUS = 0.15     # 江湖传闻触发率 +15 个点

# ── 势力好感（InnFavor 的等价实现，第 14 周）──────────────
# 口径来源：Assets/script/InnFavor.cs。阈值与权重必须两边一致，否则仿真会算出
# 「押一派很划算」而实际游戏里根本摸不到敬重。
FAVOR_MIN, FAVOR_MAX = -50, 50
FAVOR_HOSTILE_AT, FAVOR_COLD_AT = -20, -15   # InnFavor.HostileAt（第 23 周由 -35 放宽）
FAVOR_FRIENDLY_AT, FAVOR_RESPECTED_AT = 15, 35
FAVOR_PER_SERVED, FAVOR_SERVE_CAP = 1, 3
FAVOR_FACTIONS = [1, 2, 3, 4]          # 正派 / 邪派 / 朝廷 / 商帮（0 = 旅人，恒权重 1.0）
FAVOR_TIER_NAME = {0: "敌对", 1: "冷淡", 2: "中立", 3: "友善", 4: "敬重"}


def favor_tier_of(value):
    if value <= FAVOR_HOSTILE_AT:
        return 0
    if value <= FAVOR_COLD_AT:
        return 1
    if value >= FAVOR_RESPECTED_AT:
        return 4
    if value >= FAVOR_FRIENDLY_AT:
        return 3
    return 2


def favor_weight_of(value):
    """敌对 0（不来）/ 冷淡 0.5 / 中立 1.0 / 友善与敬重 1.5。"""
    tier = favor_tier_of(value)
    if tier == 0:
        return 0.0
    if tier == 1:
        return 0.5
    if tier >= 3:
        return 1.5
    return 1.0


class FavorState:
    """四势力好感 + 当日接待额度。值直接存字典，没有势力（旅人）不参与。"""

    def __init__(self):
        self.values = {f: 0 for f in FAVOR_FACTIONS}
        self.served_today = {f: 0 for f in FAVOR_FACTIONS}

    def get(self, faction):
        return self.values.get(faction, 0)

    def weight(self, faction):
        return favor_weight_of(self.get(faction)) if faction in self.values else 1.0

    def add(self, faction, delta):
        if faction not in self.values or delta == 0:
            return 0
        before = self.values[faction]
        self.values[faction] = max(FAVOR_MIN, min(FAVOR_MAX, before + delta))
        return self.values[faction] - before

    def on_served(self, faction):
        """接待 +1，每势力每天封顶 +3；到 +50 时不白占额度（与 C# 同口径）。"""
        if faction not in self.values:
            return 0
        room = FAVOR_SERVE_CAP - self.served_today[faction]
        if room <= 0:
            return 0
        gain = min(FAVOR_PER_SERVED, room)
        before = self.values[faction]
        self.values[faction] = max(FAVOR_MIN, min(FAVOR_MAX, before + gain))
        applied = self.values[faction] - before
        self.served_today[faction] += applied
        return applied

    def begin_day(self):
        for faction in FAVOR_FACTIONS:
            self.served_today[faction] = 0

    def is_respected(self, faction):
        return faction in self.values and self.get(faction) >= FAVOR_RESPECTED_AT

    def hostile_factions(self):
        return [f for f in FAVOR_FACTIONS if favor_tier_of(self.get(f)) == 0]


def pick_guest(guests, favor, rng):
    """与 InnFavor.PickIndex 同口径的加权抽客：权重 ≤0 的项永不返回。"""
    weights = [favor.weight(g["faction"]) for g in guests]
    total = sum(weights)
    if total <= 0:
        return rng.choice(guests)          # 全敌对且没有旅人：退化为等概率，不让整局没人

    roll = rng.random() * total
    last = None
    for guest, weight in zip(guests, weights):
        if weight <= 0:
            continue
        if roll < weight:
            return guest
        roll -= weight
        last = guest
    return last if last is not None else guests[-1]


# 玩法家具购买优先级（模拟"理性玩家"：先买床垫底 → 解锁文人/侠客两条客流线 → 补床位 → 补餐饮线）
# 床可以重复买：一张床每天只接一位客人，床数就是接客上限。
# Phase 5：土灶/木桌/4 凳开局自带（STARTER_OWNED），愿望单里不再买；
# Phase 1 三区：床/屏风/兵器架在二楼、桌椅在大堂、灶在后院（各自 5×5 独立）。
# 床上面的购买序号仍是「第 2 床挂静修、第 3 床挂兵器」（WISH_ROOM_TAGS 按床的次序取）。
WISHLIST = [
    ("bed_01", 3, "second"), ("bed_01", 5, "second"),
    ("screen_01", 6, "second"),                       # 文人线（屏风放二楼静修房）
    ("bed_01", 3, "second"), ("bed_01", 5, "second"),
    ("weapon_rack_01", 4, "second"),                  # 侠客线（二楼兵器房）
    ("chair_01", 5, "hall"),                          # 餐饮线：大堂再加 1 席
    ("bed_01", 3, "second"), ("bed_01", 5, "second"), ("bed_01", 3, "second"), ("bed_01", 5, "second"),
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
        "expandMaxTotal": int(raw["expandMaxTimes"]) * 3,
        "gridX": int(raw["gridSize"]["x"]),
        "gridY": int(raw["gridSize"]["y"]),
        # Phase 6：大堂 7×7、二楼 / 后院各 5×5（按区扩建，每区各自上限）
        "sideGridX": int(raw.get("secondFloorGridSize", {}).get("x", 5)),
        "sideGridY": int(raw.get("secondFloorGridSize", {}).get("y", 5)),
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
        # 第 17 周补：第 16 周加第二家时漏读了老店名字，主函数只要一打印就 KeyError
        "rivalName": str(raw.get("rivalName", "悦来客栈")),
        "rivalReputation": float(raw.get("rivalReputation", 70)),
        "rivalDailyGrowth": float(raw.get("rivalDailyGrowth", 1.2)),
        "rivalStealBase": float(raw.get("rivalStealBase", 0.06)),
        "rivalStealPerPoint": float(raw.get("rivalStealPerPoint", 0.004)),
        # 第 16 周：第二家对手（起点低、成长快、对声誉更敏感）
        "rival2Name": str(raw.get("rival2Name", "醉仙楼")),
        "rival2Reputation": float(raw.get("rival2Reputation", 55)),
        "rival2DailyGrowth": float(raw.get("rival2DailyGrowth", 1.8)),
        "rival2StealBase": float(raw.get("rival2StealBase", 0.03)),
        "rival2StealPerPoint": float(raw.get("rival2StealPerPoint", 0.006)),
        # Phase 6：第三家对手（黑风栈：基准高、记仇重、夜里摸店）
        "rival3Name": str(raw.get("rival3Name", "黑风栈")),
        "rival3Reputation": float(raw.get("rival3Reputation", 40)),
        "rival3DailyGrowth": float(raw.get("rival3DailyGrowth", 2.4)),
        "rival3StealBase": float(raw.get("rival3StealBase", 0.09)),
        "rival3StealPerPoint": float(raw.get("rival3StealPerPoint", 0.005)),
        # 第 11 周：缺料时客人吃不上饭的满意度惩罚
        "outOfStockPenalty": float(raw.get("outOfStockPenalty", 3)),
        # 第 12 周：标签房溢价 / 匹配加成 / 不匹配惩罚
        "roomTagFeeBonus": int(raw.get("roomTagFeeBonus", 4)),
        "roomTagMatchGain": float(raw.get("roomTagMatchGain", 2)),
        "roomTagMismatchPenalty": float(raw.get("roomTagMismatchPenalty", 5)),
        # 第 15 周：厨房队列 / 忙不过来的惩罚 / 工钱 / 跑堂
        "kitchenQueueLimit": int(raw.get("kitchenQueueLimit", 3)),
        "kitchenBusyPenalty": float(raw.get("kitchenBusyPenalty", 2)),
        # 第 15 周末：打烊压单按「做了几成」分流（InnKitchenClose / FlushKitchenBeforeReport）
        "kitchenLateDoneRatio": float(raw.get("kitchenLateDoneRatio", 0.6)),
        "kitchenLatePenalty": float(raw.get("kitchenLatePenalty", 4)),
        "kitchenClosingWaitWithCook": float(raw.get("kitchenClosingWaitWithCook", CLOSING_WAIT_WITH_COOK)),
        "kitchenClosingWaitNoCook": float(raw.get("kitchenClosingWaitNoCook", CLOSING_WAIT_NO_COOK)),
        "waiterTip": int(raw.get("waiterTip", 2)),
        "waiterSpeed": float(raw.get("waiterSpeed", 2.2)),
        "waiterGraceSeconds": float(raw.get("waiterGraceSeconds", 6)),
        # 第 15 周第 3 步：说书人（钱在 config，效果常量在 InnStoryteller）
        "storytellerHireCost": int(raw.get("storytellerHireCost", 20)),
        "storytellerDailyWage": int(raw.get("storytellerDailyWage", 6)),
        "guardHireCost": int(raw.get("guardHireCost", 8)),
        "guardDailyWage": int(raw.get("guardDailyWage", 3)),
        "waiterStaminaMax": float(raw.get("waiterStaminaMax", 100)),
        "waiterServeCost": float(raw.get("waiterServeCost", 20)),
        "waiterIdleRegen": float(raw.get("waiterIdleRegen", 6)),
        "waiterWalkRegen": float(raw.get("waiterWalkRegen", 2)),
        "waiterRestRegen": float(raw.get("waiterRestRegen", 20)),
        "waiterOnDutyAtStart": bool(int(raw.get("waiterOnDutyAtStart", 1))),
        "waiterDailyWage": int(raw.get("waiterDailyWage", 6)),
        "cookDailyWage": int(raw.get("cookDailyWage", 4)),
        "stewardDailyWage": int(raw.get("stewardDailyWage", 8)),
        "qinggongSpeedMul1": float(raw.get("qinggongSpeedMul1", 1.3)),
        "qinggongSpeedMul2": float(raw.get("qinggongSpeedMul2", 1.6)),
        "daofaSpeedBonus1": float(raw.get("daofaSpeedBonus1", 0.4)),
        "daofaSpeedBonus2": float(raw.get("daofaSpeedBonus2", 0.8)),
        "daofaCost1": int(raw.get("daofaCost1", 15)),
        "daofaCost2": int(raw.get("daofaCost2", 35)),
        "qinggongCost1": int(raw.get("qinggongCost1", 20)),
        "qinggongCost2": int(raw.get("qinggongCost2", 45)),
        # v1.1：满意度口碑（InnSatisfactionRules，阈值/金额来自 InnConfig）
        "satisfactionHighLine": float(raw.get("satisfactionHighLine", 80)),
        "satisfactionLowLine": float(raw.get("satisfactionLowLine", 40)),
        "satisfactionTip": int(raw.get("satisfactionTip", 1)),
        "satisfactionHighRepBonus": int(raw.get("satisfactionHighRepBonus", 2)),
        "satisfactionLowRepPenalty": int(raw.get("satisfactionLowRepPenalty", 2)),
        # v1.1 方向七：合口味（InnTasteRules，数值来自 InnConfig）
        "tasteMatchGain": float(raw.get("tasteMatchGain", 2)),
        "tasteMatchTip": int(raw.get("tasteMatchTip", 1)),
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
            # Phase 5：后厨工位（1 土灶 / 2 大灶 / 3 蒸笼 / 4 烤炉）与院子夜防
            "station": int(raw.get("kitchenStation", 0) or 0),
            "guard": int(raw.get("nightGuardBonus", 0) or 0),
            "zoneMask": int(raw.get("allowedZoneMask", 0) or 0),
        }
    return items


# `new Recipe(Congee, "白粥", 10, 6f, GuestFaction.None, new[] { IngredientType.Rice }, new[] { 2 }),`
# 独家菜（第 14 周）在尾部多两个参数：`GuestFaction.Orthodox, ExclusiveFavor`，所以末段是可选的。
_RECIPE_LINE = re.compile(
    r'new\s+Recipe\(\s*(\w+)\s*,\s*"([^"]+)"\s*,\s*(\d+)\s*,\s*([\d.]+)f\s*,\s*'
    r'GuestFaction\.(\w+)\s*,\s*new\[\]\s*\{([^}]*)\}\s*,\s*new\[\]\s*\{([^}]*)\}'
    r'(?:\s*,\s*GuestFaction\.(\w+)\s*,\s*(\w+))?'
    r'(?:\s*,\s*KitchenStation\.(\w+))?'
    r'(?:\s*,\s*KitchenStation\.(\w+))?',
    re.S,
)
_FACTION_BY_NAME = {"None": 0, "Orthodox": 1, "Evil": 2, "Court": 3, "Guild": 4}
_ING_BY_NAME = {"Rice": ING_RICE, "Vegetable": ING_VEG, "Meat": ING_MEAT, "Wine": ING_WINE}


def load_recipes():
    """从 RecipeCatalog.cs 抓菜谱，避免脚本里再抄一份价格表。"""
    with open(RECIPE_PATH, encoding="utf-8") as f:
        source = f.read()

    # 解锁门槛是个常量名（ExclusiveFavor），从源码里读，别在脚本里抄一份 35
    m_threshold = re.search(r'public\s+const\s+int\s+ExclusiveFavor\s*=\s*(\d+)', source)
    exclusive_favor = int(m_threshold.group(1)) if m_threshold else 35

    recipes = []
    for m in _RECIPE_LINE.finditer(source):
        (rid, name, price, cook, crowd, types, counts, unlock_faction, unlock_value,
         req_station, alt_station) = m.groups()
        type_list = [t.strip().split(".")[-1] for t in types.split(",") if t.strip()]
        count_list = [int(c) for c in counts.split(",") if c.strip()]

        favor = 0
        if unlock_faction:
            favor = exclusive_favor if not unlock_value.isdigit() else int(unlock_value)

        recipes.append(
            {
                "id": rid,
                "name": name,
                "price": int(price),
                "cook": float(cook),
                "crowd": _FACTION_BY_NAME.get(crowd, 0),
                "types": [_ING_BY_NAME[t] for t in type_list],
                "counts": count_list,
                # unlock_favor == 0 表示家常菜；>0 表示要该势力好感摸到这个数才上得了架
                "unlock_faction": _FACTION_BY_NAME.get(unlock_faction, 0) if unlock_faction else 0,
                "unlock_favor": favor,
                # Phase 5：设备门槛（None = 无门槛；动态菜不设门槛）
                "required_station": req_station or "None",
                "alternate_station": alt_station or "None",
            }
        )
    return recipes


# ── 势力事件（FactionEventCatalog.cs 解析，第 14 周）─────────
# 事件的数值改动频繁，抄一份到脚本里必然漂移；直接抓 C# 源码。
# 结构：new FactionEvent(Id常量, "标题", "上门人", "正文", new FactionEventOption(...), ...)
# 选项：new FactionEventOption("label", "hint", 花费, 声誉, new FavorDelta(GuestFaction.X, ±N), ...)
_EVENT_HEAD = re.compile(r'\s*(\w+|"[^"]*")\s*,\s*"([^"]*)"\s*,\s*"([^"]*)"\s*,')
_EVENT_OPTION = re.compile(r'\s*"([^"]*)"\s*,\s*"([^"]*)"\s*,\s*([\w-]+)\s*,\s*(-?\d+)')
_FAVOR_DELTA = re.compile(r'new\s+FavorDelta\(\s*GuestFaction\.(\w+)\s*,\s*(-?\d+)\s*\)')


def load_faction_events():
    """返回 [{id,title,speaker,options:[{label,hint,cost,rep,deltas}]}]。"""
    with open(EVENT_PATH, encoding="utf-8") as f:
        source = f.read()

    string_consts = dict(re.findall(r'public\s+const\s+string\s+(\w+)\s*=\s*"([^"]+)"', source))
    int_consts = {k: int(v) for k, v in re.findall(r'public\s+const\s+int\s+(\w+)\s*=\s*(-?\d+)', source)}

    events = []
    for chunk in source.split("new FactionEvent(")[1:]:
        head = _EVENT_HEAD.match(chunk)
        if head is None:
            continue
        raw_id = head.group(1).strip('"')
        options = []
        for opt_chunk in chunk.split("new FactionEventOption(")[1:]:
            om = _EVENT_OPTION.match(opt_chunk)
            if om is None:
                continue
            cost_text = om.group(3)
            if cost_text.lstrip("-").isdigit():
                cost = int(cost_text)
            else:
                cost = int_consts.get(cost_text, 0)
            deltas = {}
            for fac_name, amount in _FAVOR_DELTA.findall(opt_chunk):
                fac = _FACTION_BY_NAME.get(fac_name, 0)
                if fac:
                    deltas[fac] = deltas.get(fac, 0) + int(amount)
            options.append({
                "label": om.group(1),
                "hint": om.group(2),
                "cost": cost,
                "rep": int(om.group(4)),
                "deltas": deltas,
            })
        events.append({
            "id": string_consts.get(raw_id, raw_id),
            "title": head.group(2),
            "speaker": head.group(3),
            "options": options,
        })

    # 解析失败要大声报错 —— 静默返回空表会让「势力模式」看起来像「这版没有事件」
    assert events, "FactionEventCatalog.cs 解析失败：一条事件都没读到"
    assert len(events) == 8, f"事件表应为 8 条，解析到 {len(events)} 条"
    for ev in events:
        assert 2 <= len(ev["options"]) <= 3, f'{ev["title"]} 选项数 {len(ev["options"])}，应为 2–3'
        assert any(o["cost"] == 0 for o in ev["options"]), f'{ev["title"]} 没有免费项，没钱玩家会卡死'
        for o in ev["options"]:
            assert all(abs(v) <= 15 for v in o["deltas"].values()), f'{ev["title"]} 单条 delta 超过 15'
    return events


def load_event_rules():
    """从 FactionEventBook.cs 读触发率与冷却天数，避免脚本里的数字和游戏对不上。"""
    with open(EVENT_BOOK_PATH, encoding="utf-8") as f:
        source = f.read()

    trigger = re.search(r'TriggerChance\s*=\s*([\d.]+)f', source)
    cooldown = re.search(r'CooldownDays\s*=\s*(\d+)', source)
    assert trigger, "FactionEventBook.cs 里没找到 TriggerChance"
    assert cooldown, "FactionEventBook.cs 里没找到 CooldownDays"
    return {"trigger": float(trigger.group(1)), "cooldown": int(cooldown.group(1))}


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
            "mealBonus": item["mealBonus"],
            "station": item.get("station", 0), "guard": item.get("guard", 0)}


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
def station_mask(layout):
    """后院设备的工位掩码（口径：KitchenStationRules.MaskOf；只有后院的设备算数）。"""
    mask = 0
    for f in layout:
        st = int(f.get("station", 0) or 0)
        if 1 <= st <= 4:
            mask |= 1 << (st - 1)
    return mask


def station_has(name, present):
    if name in (None, "None"):
        return True
    if name == "Stove":
        return bool(present & FIRE_MASK)          # 土灶档 = 任意明火
    return bool(present & STATION_MASK.get(name, 0))


def station_satisfied(recipe, present):
    """KitchenStationRules.Satisfied：required 不行再看 alternate。"""
    if station_has(recipe.get("required_station"), present):
        return True
    alt = recipe.get("alternate_station")
    return alt not in (None, "None") and station_has(alt, present)


def can_cook(recipe, stock):
    return all(stock.get(t, 0) >= c for t, c in zip(recipe["types"], recipe["counts"]))


def pick_dish(faction, menu_ids, recipes, stock, rng, station=0):
    """只在「在售 且 料够 且 设备够」里挑，客群匹配的菜权重 ×MENU_CROWD_WEIGHT。返回 None = 今天做不出任何一道。"""
    candidates = []
    for rid in menu_ids:
        recipe = recipes.get(rid)
        if recipe is not None and can_cook(recipe, stock) and station_satisfied(recipe, station):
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


def restock_daily(stock, capacity, price_mult=1.0):
    """每日开门自动到货（只给米和菜），返回花掉的钱。"""
    cost = 0
    for ing, amount in ING_DAILY.items():
        room = capacity - stock.get(ing, 0)
        add = min(amount, max(0, room))
        if add <= 0:
            continue
        stock[ing] = stock.get(ing, 0) + add
        cost += max(1, round(ING_PRICE[ing] * price_mult)) * add
    return cost


def buy_ingredient(stock, ing, amount, capacity, price_mult=1.0):
    """手动采买（受上限截断），返回实际花费。"""
    room = capacity - stock.get(ing, 0)
    add = min(amount, max(0, room))
    if add <= 0:
        return 0
    stock[ing] = stock.get(ing, 0) + add
    return max(1, round(ING_PRICE[ing] * price_mult)) * add


# ── 跑堂与工钱（第 15 周）────────────────────────────────
class WaiterDay:
    """跑堂当日的体力与档期，对齐 InnWaiterStamina + InnWaiter.Think。

    跑堂一次只接一位：走到客人面前 → 接人 → 扣体力。体力 ≤20 去歇脚，歇到 ≥60 才回岗。
    客人只等 waiterGraceSeconds 秒，超时自己进屋 —— 那条路没有小费（InnServeSource.Self）。
    所以小费是「跑堂够不够快」唯一的经济出口，这也是轻功唯一的用武之地。
    """

    def __init__(self, cfg, on_duty, speed):
        self.on_duty = on_duty
        self.speed = max(0.1, speed)
        self.max = cfg["waiterStaminaMax"]
        self.value = self.max
        self.cost = cfg["waiterServeCost"]
        self.idle_regen = cfg["waiterIdleRegen"]
        self.rest_regen = cfg["waiterRestRegen"]
        self.grace = max(1.0, cfg["waiterGraceSeconds"])
        self.free_at = 0.0        # 手上这单什么时候腾出手
        self.rest_until = 0.0     # 歇到什么时候
        self.last_t = 0.0
        self.trips = 0

    def _regen_to(self, t):
        """待命回复：只按待命速率补（走路 2/s、歇脚 20/s 的差别在秒级，这里从略）。"""
        if t > self.last_t and t >= self.rest_until:
            self.value = min(self.max, self.value + self.idle_regen * (t - self.last_t))
        self.last_t = max(self.last_t, t)

    def serve(self, t):
        """试着在 t 时刻接一位客人。返回「接到人的时刻」；没在岗返回 None。"""
        if not self.on_duty:
            return None

        start = max(t, self.free_at, self.rest_until)
        self._regen_to(start)
        arrive = start + WAITER_TRIP_METERS / self.speed
        self.free_at = arrive
        self.trips += 1
        self.value = max(0.0, self.value - self.cost)

        if self.value <= WAITER_STAMINA_TIRED and start >= self.rest_until:
            # 累倒：立刻去椅子歇脚，回到 ResumeAt 才回岗（20/s，从 20 补到 60 是 2 秒）
            self.rest_until = arrive + (WAITER_STAMINA_RESUME - self.value) / self.rest_regen
            self.value = WAITER_STAMINA_RESUME

        return arrive


def wage_cost(cfg, waiter, cook, steward, storyteller=False, guard=False, wage_mul=1.0):
    """开工预付的工钱：按「在岗」算，不按「有没有这个岗位」（InnPayroll.TotalWage）。
    第 17 周：倍率只作用于日薪，雇金是一次性投资不放大。"""
    total = 0
    if waiter:
        total += scaled_wage(cfg["waiterDailyWage"], {"wage": wage_mul})
    if cook:
        total += scaled_wage(cfg["cookDailyWage"], {"wage": wage_mul})
    if steward:
        total += scaled_wage(cfg["stewardDailyWage"], {"wage": wage_mul})
    if storyteller:
        total += scaled_wage(cfg["storytellerDailyWage"], {"wage": wage_mul})
    if guard:
        total += scaled_wage(cfg["guardDailyWage"], {"wage": wage_mul})
    return total


def pay_wages(cfg, silver, waiter, cook, steward, storyteller=False, guard=False, wage_mul=1.0):
    """返回 (实付, 欠着)。真机上 InnPayroll.WhoToCut 会逐个岗位能付就先付，这里只留总额。"""
    owed = wage_cost(cfg, waiter, cook, steward, storyteller, guard, wage_mul)
    paid = min(silver, owed)
    return paid, owed - paid


# ── 单日 ──────────────────────────────────────────────────
def bed_slots(rooms, cfg):
    """本日总铺位 = 房间数 × 每房每日接待数（InnDirector.GetSnapshot → InnRoomLedger.Configure）。"""
    return len(rooms) * max(1, cfg["bedCapacityPerDay"])


def simulate_day(day, layout, rooms, silver, satisfaction, cfg, guests, rng, guest_bonus=0,
                 target=None, town_flow=None, rival_stolen=0, steward=False,
                 menu_ids=None, recipes=None, stock=None, capacity=INV_BASE_CAP,
                 rank_room_bonus=0, favor=None,
                 waiter=None, cook=True, dao_bonus=0.0, qinggong_mul=1.0,
                 scholar_count=0, storyteller=False, guard=False, forecast_fee_bonus=0,
                 patience_mul=1.0):
    # target 由调用方算好（本镇客流先被对街分走一部分）；不传则按旧口径自己摇
    if target is None:
        target = rng.randint(cfg["guestsPerDayMin"] + guest_bonus, cfg["guestsPerDayMax"] + guest_bonus)
    if town_flow is None:
        town_flow = target + rival_stolen

    # 第 15 周：跑堂与厨房。waiter=None 表示按配置（开局在岗）；cook 决定厨房会不会自己转
    waiter_on = cfg["waiterOnDutyAtStart"] if waiter is None else waiter
    keeper = WaiterDay(cfg, waiter_on, cfg["waiterSpeed"] * qinggong_mul)
    stoves = sum(1 for f in layout if TAG_KITCHEN in f["tags"])
    kitchen_speed = 0.0
    if cook:
        kitchen_speed = min(KITCHEN_SPEED_MAX,
                            KITCHEN_BASE_SPEED
                            + max(0, stoves - 1) * KITCHEN_SPEED_PER_STOVE
                            + dao_bonus)
    kitchen_limit = max(1, cfg["kitchenQueueLimit"])
    # Phase 5：后厨设备掩码（决定哪些菜做得出来）
    present_station = station_mask(layout)
    # 串行队列：每单记「何时下锅 / 预计何时出锅 / 要几秒 / 这单多少钱」。
    # 打烊清算要按「做了几成」判收不收钱，所以不能只记出锅时刻。
    kitchen = []

    slots_total = bed_slots(rooms, cfg)
    occupied = set()
    served = lost = income = 0
    room_income = meal_income = tag_premium = tips = 0
    glad_tips = 0
    taste_matched = taste_tips = 0      # v1.1 方向七：合口味端上桌的菜数 / 赏钱
    taste_gain = 0.0                    # v1.1 方向七：合口味实际加上的满意度（已扣封顶）
    tag_matched = tag_missed = out_of_stock = kitchen_busy = 0
    kitchen_peak = 0      # 当天厨房同时压着几单（判断「上限 3 单」到底有没有被摸到）
    guard_curbed = 0      # 当天护院压下几起闹事（日结那行「护院压住 N 起」）
    trouble = 0           # 当天闹事几起（不管有没有护院）—— 这才是「他有没有活干」的口径
    dish_counts = {}
    faction_arrivals = {}
    mult_sum = 0.0
    rep_delta = 0.0
    spawn_at = FIRST_GUEST_DELAY
    events = []

    # 「敌对势力不来」在加权抽取里是「权重 0」，客流总量不变、由别家补上。
    # 这张折算表用来回答「敌对到底挡掉了多少本该来的客人」：按等权重口径算期望值。
    hostile_types = 0
    if favor is not None:
        hostile_types = sum(1 for g in guests if favor.weight(g["faction"]) <= 0.0)

    # 第 15 周第 3 步：说书人招来的文人。客池里没有文人就当作没招到
    # （和 InnDirector 的兜底一致：不加客流、也不欠着）。
    scholar_left = max(0, scholar_count)
    scholars = 0
    scholar_guest = next((g for g in guests if g["id"] == STORYTELLER_GUEST_ID), None)
    if scholar_guest is None:
        scholar_left = 0

    for _ in range(target):
        if scholar_left > 0:
            # 说书人招来的文人先安排（InnDirector.PickGuest 同口径）：
            # 他们不参与势力加权 —— 是「专门请来听书的」，不是按好感到访的过路人
            guest = scholar_guest
            scholar_left -= 1
            scholars += 1
        else:
            guest = pick_guest(guests, favor, rng) if favor is not None else rng.choice(guests)
        faction_arrivals[guest["faction"]] = faction_arrivals.get(guest["faction"], 0) + 1
        mult_sum += guest["mult"]
        walk_done = spawn_at + WALK_SECONDS
        # 满足时：走位结束后的下一次检查（≤0.4s）就入住；不满足：耐心耗尽离场（走位不扣耐心）
        events.append((walk_done + CHECK_INTERVAL, walk_done, guest))
        spawn_at += rng.uniform(cfg["spawnIntervalMin"], cfg["spawnIntervalMax"])
        spawn_at = max(spawn_at, FIRST_GUEST_DELAY)

    # 按「判定时刻」先后分配房间：先到先得，且当日内不释放（一间房每天只接一位）
    events.sort(key=lambda e: e[0])

    def settle_ready_orders(at, sat):
        """v1.1 方向七：到点出锅的单兑现合口味。

        与 PumpKitchen → SettleKitchenOrder 同口径：赏钱下单时就写进订单金额，
        满意度在出锅结算时加（加之前判定当日口碑赏钱，所以必须按出锅时刻结算，不能提前）。
        """
        nonlocal taste_matched, taste_tips, taste_gain
        while kitchen and kitchen[0]["ready_at"] <= at:
            order = kitchen.pop(0)
            if order.get("taste"):
                new_sat = min(100.0, sat + max(0.0, cfg["tasteMatchGain"]))
                taste_matched += 1
                taste_tips += order["tasteTip"]
                taste_gain += new_sat - sat
                sat = new_sat
        return sat

    lost_breakdown = {}
    last_end = 0.0
    for check_at, walk_done, guest in events:
        satisfaction = settle_ready_orders(check_at, satisfaction)
        decision = plan_room(rooms, occupied, guest["wish"], steward)
        if decision["canServe"]:
            occupied.add(decision["roomIndex"])
            served += 1

            room_part = room_fee_of(guest, layout, cfg, rank_room_bonus) + forecast_fee_bonus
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

            # 餐饮：厨房出锅才入账；打烊前 FlushKitchenBeforeReport 会把剩下的强制出菜，
            # 所以当天下的单当天都能结算 —— 但**队列满了就接不了单**，这才是出菜慢的代价
            meal_part = 0
            if guest["wantsMeal"] and has_tag(layout, TAG_KITCHEN) and has_tag(layout, TAG_DINING):
                if menu_ids is None:
                    meal_part = meal_value(layout, cfg)
                else:
                    dish = pick_dish(guest["faction"], menu_ids, recipes, stock, rng, present_station)
                    if dish is None:
                        # 缺料：人住得下，这顿饭没有
                        out_of_stock += 1
                        satisfaction = max(0.0, satisfaction - cfg["outOfStockPenalty"])
                    else:
                        # 顺序与 TryServeGuest 一致：先挑菜（挑不出来算缺料），再看队列满没满。
                        # 排满时**料不扣**（没做就不耗），日结单列「厨房忙不过来 N 位」。
                        # 已出锅的单在循环开头 settle_ready_orders 里统一弹出了，这里不再重复弹
                        if len(kitchen) >= kitchen_limit:
                            kitchen_busy += 1
                            satisfaction = max(0.0, satisfaction - cfg["kitchenBusyPenalty"])
                        else:
                            consume(dish, stock)
                            meal_part = meal_value_for(dish["price"], layout, cfg)
                            dish_counts[dish["id"]] = dish_counts.get(dish["id"], 0) + 1
                            # v1.1 方向七：合客人口味的菜（crowd == 客人势力，家常菜不算）
                            # 赏钱写进订单金额（与菜钱同一刻入账），满意度到出锅结算时才兑现
                            taste = dish["crowd"] != 0 and dish["crowd"] == guest["faction"]
                            dish_tip = max(0, cfg["tasteMatchTip"]) if taste else 0
                            meal_part += dish_tip
                            if kitchen_speed <= 0:
                                # 没有厨子、玩家也没按 K：这单永远排不到头，但队列照样占位
                                start = check_at
                                ready_at = float("inf")
                            else:
                                start = max(check_at, kitchen[-1]["ready_at"] if kitchen else check_at)
                                ready_at = start + dish["cook"] / kitchen_speed
                            kitchen.append({"start": start, "ready_at": ready_at,
                                            "cook": dish["cook"], "income": meal_part,
                                            "id": dish["id"], "name": dish["name"],
                                            "taste": taste, "tasteTip": dish_tip})
                            kitchen_peak = max(kitchen_peak, len(kitchen))
                meal_income += meal_part
                income += meal_part

            # 小费：只有跑堂在 6 秒宽限内接到人才有（客人自己进屋没有）
            tip = 0
            arrive = keeper.serve(check_at)
            if arrive is not None and arrive - check_at <= keeper.grace:
                tip = cfg["waiterTip"]
            # v1.1：当日口碑好时每位入住多一份赏钱（InnSatisfactionRules.TipBonus；
            # 与代码同序：用加本次 +3 满意度之前的当日值判定）
            if satisfaction >= cfg["satisfactionHighLine"]:
                glad = max(0, cfg["satisfactionTip"])
                tip += glad
                glad_tips += glad
            tips += tip
            income += tip

            silver += room_part + meal_part + tip
            satisfaction = min(100.0, satisfaction + SERVE_SATISFACTION_GAIN)
            rep_delta += REP_GAIN_PER_SERVE + (STORYTELLER_REP_BONUS if storyteller else 0.0)
            if favor is not None:
                favor.on_served(guest["faction"])
            last_end = max(last_end, check_at)
            continue

        lost += 1
        reason = decision["reason"]
        key = f'{guest["name"]}:{reason}'
        lost_breakdown[key] = lost_breakdown.get(key, 0) + 1
        last_end = max(last_end, walk_done + guest["patience"] * patience_mul)

        if guest["failBehavior"] == FAIL_CAUSE_TROUBLE:
            satisfaction = max(0.0, satisfaction - guest["failSatisfaction"] * 2.0)
            # 第 15 周第 4 步：护院在岗时闹事只按差评那一档扣（InnGuard.TroubleLoss），
            # 满意度照扣 —— 他护的是店的名声，不是这位客人的脾气
            if guard:
                rep_delta -= GUARD_TROUBLE_LOSS
                guard_curbed += 1
            else:
                rep_delta -= REP_LOSS_TROUBLE
            trouble += 1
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

    # ── 打烊清算（第 15 周末）─────────────────────────────
    # 真机 WaitForDayEnd 发现「客人走完但厨房还有单」时会先等出菜：有厨子等 20 秒、没厨子等 6 秒。
    # 等完还在队列里的，按「做了几成」分流：
    #   ≥ kitchenLateDoneRatio（0.6）→ 赶上，客人肯等，菜钱照收（钱在下单时已记账，这里不动）
    #   <  0.6                        → 客人上路了，这顿白做：钱退回、料已扣、满意度扣一笔
    # 以前这里是「统统强制出菜、全额入账」，等于打烊压着的菜白送钱，厨子快慢一分不差。
    closing_wait = cfg["kitchenClosingWaitWithCook"] if cook else cfg["kitchenClosingWaitNoCook"]
    close_at = seconds + closing_wait
    if kitchen:
        seconds = close_at
    # 打烊前已出锅的单照常兑现合口味（钱已入账，满意度在结算这一刻补上），
    # 之后还留在 kitchen 里的才是没赶上 / 赶上的候选
    satisfaction = settle_ready_orders(close_at, satisfaction)
    kitchen_flushed = kitchen_late_lost = kitchen_late_refund = 0
    for order in kitchen:
        if order["ready_at"] <= close_at:
            continue                     # 打烊前出锅了，钱已经算进当天
        kitchen_flushed += 1
        if kitchen_speed <= 0 or order["cook"] <= 0:
            done = 0.0
        else:
            done = min(1.0, max(0.0, (close_at - order["start"]) * kitchen_speed / order["cook"]))
        if done >= cfg["kitchenLateDoneRatio"]:
            continue                     # 差一口气但赶上了，菜钱照收
        kitchen_late_lost += 1
        kitchen_late_refund += order["income"]
        meal_income -= order["income"]
        income -= order["income"]
        silver -= order["income"]
        dish_counts[order["id"]] = dish_counts.get(order["id"], 0) - 1
        satisfaction = max(0.0, satisfaction - cfg["kitchenLatePenalty"])

    # v1.1：日结把当日满意度折成声誉（与代码同序：打烊清算之后、委托结算之前）
    if satisfaction >= cfg["satisfactionHighLine"]:
        sat_rep = max(0, cfg["satisfactionHighRepBonus"])
    elif satisfaction <= cfg["satisfactionLowLine"]:
        sat_rep = -max(0, cfg["satisfactionLowRepPenalty"])
    else:
        sat_rep = 0
    rep_delta += sat_rep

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
        "tips": tips,
        "gladTips": glad_tips,
        "tasteMatched": taste_matched,
        "tasteTips": taste_tips,
        "tasteGain": taste_gain,
        "satRepDelta": sat_rep,
        "kitchenBusy": kitchen_busy,
        "kitchenPeak": kitchen_peak,
        "kitchenFlushed": kitchen_flushed,
        "kitchenLateLost": kitchen_late_lost,
        "kitchenLateRefund": kitchen_late_refund,
        "kitchenSpeed": kitchen_speed,
        "dishCounts": dish_counts,
        "silverEnd": silver,
        "satisfaction": satisfaction,
        "seconds": seconds,
        "bedsUsed": len(occupied),
        "bedsTotal": slots_total,
        "lostBreakdown": lost_breakdown,
        "repDelta": rep_delta,
        "scholars": scholars,
        "guardCurbed": guard_curbed,
        "trouble": trouble,
        "townFlow": town_flow,
        "rivalStolen": rival_stolen,
        # 第 14 周势力模式：来的是哪一路、敌对挡掉了多少、日终好感
        "factionCounts": faction_arrivals,
        "guestMult": mult_sum / target if target else 0.0,
        "travelerShare": faction_arrivals.get(0, 0) / target if target else 0.0,
        "hostileSuppressed": target * hostile_types / len(guests) if guests else 0.0,
        "favors": {f: favor.get(f) for f in FAVOR_FACTIONS} if favor is not None else {},
    }


# ── 一轮（连续 N 天，每天开始按策略买家具 / 扩建）───────
def expand_price(cfg, expand_count):
    return cfg["expandCost"] + expand_count * cfg["expandCostGrowth"]


def simulate_round(name, days, plan, cfg, guests, furniture, trials, seed=20261202,
                   room_tags=None, steward=False, menu_ids=None, recipes=None, daily_buy=None,
                   staff=None, dao_bonus=0.0, qinggong_mul=1.0):
    """plan(day, silver, owned_ids, expand_count) -> (buys, expand_times)

    buys: [(furnitureId, distanceToEntry), ...]  当天想买的东西（钱不够就跳过）
    expand_times: 当天想扩建几次（同样受银两与次数上限约束）

    room_tags: 第 i 张床的对外标签（缺省全通铺）。真实游戏里由家具组合自动检测 + 玩家挂牌，
               模拟里直接给定，等价于「玩家已经摆对了」。
    menu_ids / recipes: 传了就按菜谱点菜（第 11 周口径），不传走固定餐费（第 10 周口径）。
    daily_buy: {IngredientType: 份数}，每天开门手动补的料。
    staff: {"waiter": bool, "cook": bool}，缺省按配置（跑堂开局在岗、厨子开局在岗）。
    """
    results = []

    staff = staff or {}
    waiter_on = cfg["waiterOnDutyAtStart"] if staff.get("waiter") is None else staff["waiter"]
    cook_on = staff.get("cook", True)

    for t in range(trials):
        rng = random.Random(seed + t)
        silver = 150
        satisfaction = INITIAL_SATISFACTION
        reputation = INITIAL_REPUTATION
        rivals = [[cfg["rivalName"] if "rivalName" in cfg else "悦来客栈",
                   cfg["rivalReputation"], cfg["rivalDailyGrowth"],
                   cfg["rivalStealBase"], cfg["rivalStealPerPoint"], 0.0],
                  [cfg["rival2Name"], cfg["rival2Reputation"], cfg["rival2DailyGrowth"],
                   cfg["rival2StealBase"], cfg["rival2StealPerPoint"], 0.0],
                  [cfg["rival3Name"], cfg["rival3Reputation"], cfg["rival3DailyGrowth"],
                   cfg["rival3StealBase"], cfg["rival3StealPerPoint"], 0.0]]
        # Phase 2/5：开局自带（免费，不占银两）—— 1 桌 4 凳 1 柜台 + 后院土灶
        owned = []          # [{'id','tags','distance'}]
        for starter_id, starter_count in STARTER_OWNED:
            for _ in range(starter_count):
                owned.append(make_owned(furniture, starter_id, 2))
        rooms = []          # [{'tag'}]
        stock = {i: 0 for i in range(4)}
        expand_count = 0
        day_rows = []

        for day in range(1, days + 1):
            price_mult = forecast_price_mult(day)
            # 开工先付工钱（StartDay → PayDailyWages），在买家具与备料之前
            wage_paid, wage_unpaid = pay_wages(cfg, silver, waiter_on, cook_on, steward)
            silver -= wage_paid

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
                                  "mealBonus": item["mealBonus"],
                                  "station": item.get("station", 0), "guard": item.get("guard", 0)})
                    if TAG_LODGING in item["tags"]:
                        idx = len(rooms)
                        tag = room_tags[idx] if room_tags and idx < len(room_tags) else ROOM_NONE
                        rooms.append(make_room(tag))

            for _ in range(expand_times):
                price = expand_price(cfg, expand_count)
                if expand_count < cfg["expandMaxTotal"] and silver >= price:
                    silver -= price
                    spent += price
                    expand_count += 1

            # 食材：先自动到货，再手动补货；钱不够就买不到（与 InnInventory 同口径）
            ing_spent = 0
            if menu_ids is not None:
                cabinets = sum(1 for f in owned if TAG_STORAGE in f["tags"])
                capacity = INV_BASE_CAP + cabinets * INV_CAP_PER_CABINET
                ing_spent += restock_daily(stock, capacity, price_mult)
                if daily_buy:
                    for ing, target in daily_buy.items():
                        # 补到目标库存，不是每天固定买 N 份 —— 固定买会在库存里堆钱，把「卖贵菜」
                        # 的毛利全压成存货，模拟出来的结论就不是玩家的真实选择
                        need = max(0, target - stock.get(ing, 0))
                        affordable = min(need, silver // max(1, round(ING_PRICE[ing] * price_mult)))
                        ing_spent += buy_ingredient(stock, ing, affordable, capacity, price_mult)

            bonus = expand_count * cfg["expandGuestBonus"]
            town_flow = max(1, rng.randint(cfg["guestsPerDayMin"] + bonus, cfg["guestsPerDayMax"] + bonus) + forecast_guest_delta(day))
            # 与 InnRivals.TakeGuests 同口径：三家各按本镇总客流算份额（并行），
            # 按先后顺序发额度（串行、老店优先），小数各自跨天累积，至少留 1 位给玩家。
            stolen = take_rival_guests(rivals, town_flow, reputation)

            row = simulate_day(day, owned, rooms, silver, satisfaction, cfg, guests, rng, bonus,
                               target=town_flow - stolen, town_flow=town_flow, rival_stolen=stolen,
                               steward=steward, menu_ids=menu_ids, recipes=recipes, stock=stock,
                               waiter=waiter_on, cook=cook_on,
                               dao_bonus=dao_bonus, qinggong_mul=qinggong_mul,
                               forecast_fee_bonus=forecast_room_fee_bonus(day),
                               patience_mul=1.0)
            silver = row["silverEnd"]
            satisfaction = INITIAL_SATISFACTION   # v1.1：满意度是当日服务分，每天回基准
            reputation = apply_rep_delta(reputation, row["repDelta"])
            for rv in rivals:
                rv[1] = min(100.0, rv[1] + rv[2])
            row["reputation"] = reputation
            row["rivalRep"] = rivals[0][1]
            row["wage"] = wage_paid
            row["wageUnpaid"] = wage_unpaid
            row["expense"] = spent + ing_spent + wage_paid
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
                "tips": stat("tips"),
                "tasteMatched": stat("tasteMatched"),
                "tasteTips": stat("tasteTips"),
                "tasteGain": stat("tasteGain"),
                "satRep": stat("satRepDelta"),
                "kitchenBusy": stat("kitchenBusy"),
                "kitchenPeak": stat("kitchenPeak"),
                "kitchenFlushed": stat("kitchenFlushed"),
                "kitchenLateLost": stat("kitchenLateLost"),
                "kitchenLateRefund": stat("kitchenLateRefund"),
                "scholars": stat("scholars") if "scholars" in results[0][0] else (0.0, 0.0, 0.0),
                "guardCurbed": stat("guardCurbed") if "guardCurbed" in results[0][0]
                else (0.0, 0.0, 0.0),
                "trouble": stat("trouble") if "trouble" in results[0][0] else (0.0, 0.0, 0.0),
                "wage": stat("wage"),
                "wageUnpaid": stat("wageUnpaid"),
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
                   menu_ids=None, recipes=None, daily_buy=None, seed=20261202,
                   staff=None, dao_bonus=0.0, qinggong_mul=1.0,
                   storyteller=False, tea_seats=0, guard=False, difficulty=None):
    """固定布局跑 N 天：不买东西、不扩建，只回答「这套摆法一天能挣多少」。

    菜谱模式与客房标签模式都用它 —— 那两块的变量是菜单和挂牌，不是攒钱节奏。
    staff / dao_bonus / qinggong_mul 是第 15 周的三个开关：谁在岗、刀法几级、轻功几级。
    storyteller / tea_seats 是第 15 周第 3 步：雇了说书人没有、大堂有几个餐位。
    **在岗 ≠ 开讲**（InnStoryteller.CanPerform）：餐位不够就是每天白付 18 两工钱。
    difficulty 是第 17 周的三档预设：改开局银两 / 日薪 / 耐心，不改房费与菜价。
    """
    tier = difficulty_tier(difficulty)
    results = []

    staff = staff or {}
    waiter_on = cfg["waiterOnDutyAtStart"] if staff.get("waiter") is None else staff["waiter"]
    cook_on = staff.get("cook", True)
    # 开讲的唯一判定：雇了 + 茶座够（与 InnStoryteller.CanPerform 同一条）
    performing = bool(storyteller) and tea_seats >= STORYTELLER_TEA_SEATS

    for t in range(trials):
        rng = random.Random(seed + t)
        silver = round(150 * tier["silver"])
        satisfaction = INITIAL_SATISFACTION
        reputation = INITIAL_REPUTATION
        rivals = [[cfg["rivalName"] if "rivalName" in cfg else "悦来客栈",
                   cfg["rivalReputation"], cfg["rivalDailyGrowth"],
                   cfg["rivalStealBase"], cfg["rivalStealPerPoint"], 0.0],
                  [cfg["rival2Name"], cfg["rival2Reputation"], cfg["rival2DailyGrowth"],
                   cfg["rival2StealBase"], cfg["rival2StealPerPoint"], 0.0],
                  [cfg["rival3Name"], cfg["rival3Reputation"], cfg["rival3DailyGrowth"],
                   cfg["rival3StealBase"], cfg["rival3StealPerPoint"], 0.0]]
        stock = {i: 0 for i in range(4)}
        cabinets = sum(1 for f in layout if TAG_STORAGE in f["tags"])
        capacity = INV_BASE_CAP + cabinets * INV_CAP_PER_CABINET
        day_rows = []

        for day in range(1, days + 1):
            price_mult = forecast_price_mult(day)
            wage_paid, wage_unpaid = pay_wages(cfg, silver, waiter_on, cook_on, steward, storyteller,
                                               guard, tier["wage"])
            silver -= wage_paid

            ing_spent = 0
            if menu_ids is not None:
                ing_spent += restock_daily(stock, capacity, price_mult)
                if daily_buy:
                    for ing, target in daily_buy.items():
                        # 补到目标库存，不是每天固定买 N 份 —— 固定买会在库存里堆钱，把「卖贵菜」
                        # 的毛利全压成存货，模拟出来的结论就不是玩家的真实选择
                        need = max(0, target - stock.get(ing, 0))
                        affordable = min(need, silver // max(1, round(ING_PRICE[ing] * price_mult)))
                        ing_spent += buy_ingredient(stock, ing, affordable, capacity, price_mult)

            town_flow = max(1, rng.randint(cfg["guestsPerDayMin"], cfg["guestsPerDayMax"]) + forecast_guest_delta(day))
            # 与 InnRivals.TakeGuests 同口径：三家各按本镇总客流算份额（并行），
            # 按先后顺序发额度（串行、老店优先），小数各自跨天累积，至少留 1 位给玩家。
            stolen = take_rival_guests(rivals, town_flow, reputation)

            # 第 15 周第 3 步：说书人招来的文人是**增量客流**，接在分账之后加
            target = town_flow - stolen
            if performing:
                target += STORYTELLER_SCHOLAR_PER_DAY

            row = simulate_day(day, layout, rooms, silver, satisfaction, cfg, guests, rng,
                               target=target, town_flow=town_flow, rival_stolen=stolen,
                               steward=steward, menu_ids=menu_ids, recipes=recipes, stock=stock,
                               capacity=capacity, waiter=waiter_on, cook=cook_on,
                               dao_bonus=dao_bonus, qinggong_mul=qinggong_mul,
                               scholar_count=STORYTELLER_SCHOLAR_PER_DAY if performing else 0,
                               storyteller=performing, guard=guard,
                               forecast_fee_bonus=forecast_room_fee_bonus(day),
                               patience_mul=tier["patience"])
            silver = row["silverEnd"]
            satisfaction = INITIAL_SATISFACTION   # v1.1：满意度是当日服务分，每天回基准
            reputation = apply_rep_delta(reputation, row["repDelta"])
            for rv in rivals:
                rv[1] = min(100.0, rv[1] + rv[2])
            row["reputation"] = reputation
            row["rivalRep"] = rivals[0][1]
            row["wage"] = wage_paid
            row["wageUnpaid"] = wage_unpaid
            row["expense"] = ing_spent + wage_paid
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


# ── 势力模式（第 14 周）────────────────────────────────────
# 三件事只有在这里才被量化：
# ① 「押一派」到底比「四面讨好」多挣多少（独家菜 + 客群权重是唯一的两处回报）；
# ② 「敌对 ≤−35」在 demo 时长里走不走得到 —— 靠「押一派」的副作用走不到，
#    得有一条专门的「专压一派」打法才测得出来；
# ③ 事件改成「可重复（同一条隔 3 天）」之后，一局能演几次、重复率多少。
NEUTRAL_MODE = "neutral"
CRUSH_PREFIX = "crush:"


def choose_event_option(event, silver, mode):
    """付不起的选项直接排除（面板会把它们置灰），然后在剩下的里按打法挑一项。

    中立 = 挑「对局面扰动最小」的一项（同样扰动时选便宜的）—— 不打压谁，也不刻意讨好谁。
    押一派 = 先看给目标势力涨多少，再看给别人的副作用，最后看钱。
    打压一派（crush:N，只做压力测试）= 专挑把 N 压得最狠的那一项 —— 用来验「敌对」到底可不可达。
    """
    affordable = [o for o in event["options"] if o["cost"] <= silver]
    if not affordable:
        affordable = [o for o in event["options"] if o["cost"] == 0] or event["options"]

    if isinstance(mode, str) and mode.startswith(CRUSH_PREFIX):
        target = int(mode[len(CRUSH_PREFIX):])
        return min(affordable, key=lambda o: (o["deltas"].get(target, 0), o["cost"]))

    if mode == NEUTRAL_MODE:
        return min(affordable, key=lambda o: (sum(abs(v) for v in o["deltas"].values()),
                                              o["cost"], -abs(o["rep"])))

    return min(affordable, key=lambda o: (-o["deltas"].get(mode, 0),
                                          o["cost"],
                                          sum(abs(v) for k, v in o["deltas"].items() if k != mode)))


def simulate_faction_round(label, mode, days, layout, rooms, cfg, guests, trials,
                           recipes, base_menu, events, rules, daily_buy=None, steward=True,
                           seed=20261202, staff=None):
    """固定布局跑 N 天，每天按好感加权抽客、按打法回答江湖事、敬重后上独家菜。

    与 simulate_fixed 分开写，是为了不碰前四节已有表格的随机序列（改一个 rng 调用就会漂）。
    """
    exclusive = {r["unlock_faction"]: r["id"] for r in recipes.values()
                 if r["unlock_favor"] > 0 and r["unlock_faction"]}
    target_dish = exclusive.get(mode) if mode != NEUTRAL_MODE else None

    staff = staff or {}
    waiter_on = cfg["waiterOnDutyAtStart"] if staff.get("waiter") is None else staff["waiter"]
    cook_on = staff.get("cook", True)

    results = []
    for t in range(trials):
        rng = random.Random(seed + t)
        favor = FavorState()
        last_day = {}          # 事件 id → 最近一次演出的天数（与 FactionEventBook 同口径）
        event_total = 0        # 这一局演了几次（含重复）
        seen = set()
        silver = 150
        satisfaction = INITIAL_SATISFACTION
        reputation = INITIAL_REPUTATION
        rivals = [[cfg["rivalName"] if "rivalName" in cfg else "悦来客栈",
                   cfg["rivalReputation"], cfg["rivalDailyGrowth"],
                   cfg["rivalStealBase"], cfg["rivalStealPerPoint"], 0.0],
                  [cfg["rival2Name"], cfg["rival2Reputation"], cfg["rival2DailyGrowth"],
                   cfg["rival2StealBase"], cfg["rival2StealPerPoint"], 0.0],
                  [cfg["rival3Name"], cfg["rival3Reputation"], cfg["rival3DailyGrowth"],
                   cfg["rival3StealBase"], cfg["rival3StealPerPoint"], 0.0]]
        stock = {i: 0 for i in range(4)}
        cabinets = sum(1 for f in layout if TAG_STORAGE in f["tags"])
        capacity = INV_BASE_CAP + cabinets * INV_CAP_PER_CABINET
        unlocked_on = {}
        event_choices = {}
        day_rows = []
        min_favor = {f: 0.0 for f in FAVOR_FACTIONS}

        for day in range(1, days + 1):
            price_mult = forecast_price_mult(day)
            favor.begin_day()

            # 工钱开工预付，和真机 StartDay 同序（先付人，再备料）
            wage_paid, wage_unpaid = pay_wages(cfg, silver, waiter_on, cook_on, steward)
            silver -= wage_paid

            ing_spent = restock_daily(stock, capacity, price_mult)
            if daily_buy:
                for ing, target_stock in daily_buy.items():
                    # 补到目标库存（不是每天固定买 N 份），与 simulate_round 同口径
                    need = max(0, target_stock - stock.get(ing, 0))
                    affordable = min(need, silver // max(1, round(ING_PRICE[ing] * price_mult)))
                    ing_spent += buy_ingredient(stock, ing, affordable, capacity, price_mult)
            # 食材钱当场扣（simulate_fixed 里这笔没从银两里减，只记在 expense；
            # 势力模式要看 15 天的钱够不够买肉买酒，所以这里扣实）
            silver -= ing_spent

            # 开门时 35% 概率来一件江湖事；一局内每条只演一次
            event_cost = 0
            if rng.random() < rules["trigger"]:
                available = [e for e in events
                             if day - last_day.get(e["id"], -9999) >= rules["cooldown"]]
                if available:
                    ev = available[int(rng.random() * len(available))]
                    last_day[ev["id"]] = day
                    seen.add(ev["id"])
                    event_total += 1
                    opt = choose_event_option(ev, silver, mode)
                    event_cost = min(opt["cost"], silver)
                    silver -= event_cost
                    reputation = min(REP_MAX, max(0.0, reputation + opt["rep"]))
                    for fac, amount in opt["deltas"].items():
                        favor.add(fac, amount)
                    bucket = event_choices.setdefault(ev["title"], {})
                    bucket[opt["label"]] = bucket.get(opt["label"], 0) + 1

            # 菜单：默认三道 + 已解锁的独家菜（上限 5 道，先到先得）
            menu_today = list(base_menu)
            for fac in FAVOR_FACTIONS:
                rid = exclusive.get(fac)
                if rid and favor.is_respected(fac) and rid not in menu_today \
                        and len(menu_today) < MENU_MAX_SERVED:
                    menu_today.append(rid)
                    unlocked_on.setdefault(fac, day)

            town_flow = max(1, rng.randint(cfg["guestsPerDayMin"], cfg["guestsPerDayMax"]) + forecast_guest_delta(day))
            stolen = take_rival_guests(rivals, town_flow, reputation)

            row = simulate_day(day, layout, rooms, silver, satisfaction, cfg, guests, rng,
                               target=town_flow - stolen, town_flow=town_flow, rival_stolen=stolen,
                               steward=steward, menu_ids=menu_today, recipes=recipes, stock=stock,
                               capacity=capacity, favor=favor,
                               waiter=waiter_on, cook=cook_on,
                               forecast_fee_bonus=forecast_room_fee_bonus(day),
                               patience_mul=1.0)
            silver = row["silverEnd"]
            satisfaction = INITIAL_SATISFACTION   # v1.1：满意度是当日服务分，每天回基准
            reputation = apply_rep_delta(reputation, row["repDelta"])
            for rv in rivals:
                rv[1] = min(100.0, rv[1] + rv[2])
            row["reputation"] = reputation
            row["rivalRep"] = rivals[0][1]
            row["ingExpense"] = ing_spent
            row["eventCost"] = event_cost
            row["wage"] = wage_paid
            row["wageUnpaid"] = wage_unpaid
            # 净额 = 收入 − 食材 − 事件花费 − 工钱（工钱在开门前就付掉了，不进 dayExpense）
            row["net"] = row["income"] - ing_spent - event_cost - wage_paid
            day_rows.append(row)
            for f in FAVOR_FACTIONS:
                min_favor[f] = min(min_favor[f], favor.get(f))

        results.append({"rows": day_rows, "unlocked": unlocked_on,
                        "favorsEnd": {f: favor.get(f) for f in FAVOR_FACTIONS},
                        "minFavor": dict(min_favor), "eventTotal": event_total,
                        "distinct": len(seen),
                        "eventChoices": event_choices, "silverEnd": silver})

    rows = []
    for i in range(days):
        def mean(key):
            return sum(r["rows"][i][key] for r in results) / len(results)

        faction_counts = {}
        dish_counts = {}
        favors = {f: 0 for f in FAVOR_FACTIONS}
        hostile = 0
        for r in results:
            for k, v in r["rows"][i]["factionCounts"].items():
                faction_counts[k] = faction_counts.get(k, 0) + v
            for k, v in r["rows"][i]["dishCounts"].items():
                dish_counts[k] = dish_counts.get(k, 0) + v
            for f in FAVOR_FACTIONS:
                favors[f] += r["rows"][i]["favors"].get(f, 0)
            hostile += sum(1 for f in FAVOR_FACTIONS
                           if favor_tier_of(r["rows"][i]["favors"].get(f, 0)) == 0)
        rows.append({
            "day": i + 1,
            "income": mean("income"),
            "roomIncome": mean("roomIncome"),
            "mealIncome": mean("mealIncome"),
            "ingExpense": mean("ingExpense"),
            "eventCost": mean("eventCost"),
            "wage": mean("wage"),
            "tips": mean("tips"),
            "kitchenBusy": mean("kitchenBusy"),
            "net": mean("net"),
            "served": mean("served"),
            "lost": mean("lost"),
            "guests": mean("guests"),
            "guestMult": mean("guestMult"),
            "travelerShare": mean("travelerShare"),
            "hostileSuppressed": mean("hostileSuppressed"),
            "factionCounts": {k: v / len(results) for k, v in faction_counts.items()},
            "dishCounts": dish_counts,
            "favors": {f: favors[f] / len(results) for f in FAVOR_FACTIONS},
            "hostile": hostile / len(results),
        })

    unlock = {}
    for f in FAVOR_FACTIONS:
        ds = [r["unlocked"][f] for r in results if f in r["unlocked"]]
        unlock[f] = {"rate": len(ds) / len(results), "mean": sum(ds) / len(ds) if ds else None}

    choices = {}
    for r in results:
        for title, opts in r["eventChoices"].items():
            bucket = choices.setdefault(title, {})
            for opt_label, count in opts.items():
                bucket[opt_label] = bucket.get(opt_label, 0) + count

    min_favor_mean = {f: sum(r["minFavor"][f] for r in results) / len(results)
                      for f in FAVOR_FACTIONS}
    event_total_mean = sum(r["eventTotal"] for r in results) / len(results)
    repeats = sum(r["eventTotal"] - r["distinct"] for r in results)
    shown = sum(r["eventTotal"] for r in results)

    return {"label": label, "mode": mode, "targetDish": target_dish, "trials": len(results),
            "days": rows, "unlock": unlock, "choices": choices,
            "minFavor": min_favor_mean, "eventTotal": event_total_mean,
            "repeatShare": repeats / shown if shown else 0.0,
            "distinctMean": sum(r["distinct"] for r in results) / len(results),
            "cumNet": sum(row["net"] for row in rows)}


def simulate_dining_staff_section(cfg, guests, furniture, recipes, trials, menu_layout, tagged,
                                  plain8):
    """第 15 周：餐饮按实际规则跑一遍 —— 串行厨房 + 队列上限 + 工钱 + 小费。

    与 simulate_fixed 只差三处（其余口径完全一样，包括点菜、扣料、房费、声誉）：
      ① 下单后进串行队列（InnKitchen），队列满 = 这顿没吃上（料不扣、满意度 −2）；
      ② 每天开工先付工钱（InnPayroll），付不出记在 wageUnpaid；
      ③ 跑堂在 6 秒宽限内接到人才有小费，客人自己进屋没有（InnServeSource.Self）。
    """
    menu = ["Noodle", "Greens", "Pork", "DrunkenFish", "WineChicken"]
    buy = {ING_MEAT: 10, ING_WINE: 10}

    def speed_of(extra_stoves, dao, cook):
        if not cook:
            return 0.0
        return min(KITCHEN_SPEED_MAX,
                   KITCHEN_BASE_SPEED + max(0, extra_stoves) * KITCHEN_SPEED_PER_STOVE + dao)

    def layout_with(extra_stoves):
        out = list(menu_layout)
        out += [make_owned(furniture, "stove_01", 3) for _ in range(extra_stoves)]
        return out

    print("## 第 15 周追加 · 餐饮与人力（串行厨房 × 工钱 × 小费）")
    print()
    print(f"和第 11 周那张表的口径差别只有三处：厨房一次只做一道（不同口径的排队直接算「没吃上」）、"
          f"队列上限 {cfg['kitchenQueueLimit']} 单、每天开工先付工钱。")
    print(f"菜单五道家常（阳春面·清炒时蔬·红烧肉·醉鱼·花雕鸡，出菜 6–16s），肉酒各补到 10。")
    print(f"打烊清算（第 15 周末）：客人走完但厨房还有单时先等出菜 {cfg['kitchenClosingWaitWithCook']:.0f} 秒，"
          f"等完还没做完的按「做了几成」判 —— 做到 {cfg['kitchenLateDoneRatio']:.0%} 以上算赶上（菜钱照收），"
          f"不到就是客人上路了：钱退回、料白扣、满意度 −{cfg['kitchenLatePenalty']:.0f}。")
    print()
    print("| 厨房配置 | 出菜速度 | 入住/日 | 餐饮/日 | 忙不过来/日 | 缺料/日 | 打烊压单/日 | 没赶上/日 | 少收/日 | 净餐饮/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    kitchen_rows = []
    for label, extra_stoves, dao, cook in (
        ("无厨子（没人按 K）", 0, 0.0, False),
        ("1 灶 + 厨子", 0, 0.0, True),
        ("2 灶", 1, 0.0, True),
        ("3 灶", 2, 0.0, True),
        ("1 灶 + 刀法入门", 0, cfg["daofaSpeedBonus1"], True),
        ("1 灶 + 刀法精通", 0, cfg["daofaSpeedBonus2"], True),
    ):
        layout = layout_with(extra_stoves)
        r = simulate_fixed(f"{label}｜厨房", 3, layout, plain8, cfg, guests, trials,
                           menu_ids=menu, recipes=recipes, daily_buy=buy,
                           staff={"waiter": True, "cook": cook}, dao_bonus=dao)
        d = r["days"][2]
        net = d["mealIncome"][0] - d["ingExpense"][0]
        kitchen_rows.append({"label": label, "speed": speed_of(extra_stoves, dao, cook), "r": r})
        speed_text = "0（不转）" if not cook else f"{speed_of(extra_stoves, dao, cook):.2f}×"
        print(f'| {label} | {speed_text} | {fmt(d["served"])} | {fmt(d["mealIncome"])} | '
              f'{fmt(d["kitchenBusy"])} | {fmt(d["outOfStock"])} | {fmt(d["kitchenFlushed"])} | '
              f'{fmt(d["kitchenLateLost"])} | {fmt(d["kitchenLateRefund"])} | {net:+.0f} 两 |')
    print()

    # 队列上限本身是不是「刀法的载体」？把上限与菜单各扫一遍就看得出来：
    # 上限 3 且全是快菜时，厨房同时只压 1 单 —— 那么改刀法一定一分钱不差。
    print("| 场景（队列上限 / 菜单 / 速度 各扫一档） | 出菜速度 | 队列上限 | 厨房峰值 | 忙不过来/日 | 餐饮/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- |")
    slow_menu = ["Noodle", "Pork", "DrunkenFish", "WineChicken", "ImperialPot"]
    probe_rows = []
    for menu_label, ids, speed, cap in (
        ("家常五道（最快 16s）", menu, 1.60, 3),
        ("家常五道（最快 16s）", menu, 1.60, 1),
        ("家常五道（最快 16s）", menu, 2.40, 1),
        ("＋一品锅（22s，假设已解锁）", slow_menu, 1.60, 3),
        ("＋一品锅（22s，假设已解锁）", slow_menu, 1.60, 1),
        ("＋一品锅（22s，假设已解锁）", slow_menu, 2.40, 1),
    ):
        cfg_probe = dict(cfg)
        cfg_probe["kitchenQueueLimit"] = cap
        r = simulate_fixed(f"{menu_label}｜{speed:.2f}×｜{cap} 单", 3, menu_layout, plain8,
                           cfg_probe, guests, trials, menu_ids=ids, recipes=recipes,
                           daily_buy=buy, staff={"waiter": True, "cook": True},
                           dao_bonus=max(0.0, speed - KITCHEN_BASE_SPEED))
        d = r["days"][2]
        probe_rows.append({"menu": menu_label, "speed": speed, "cap": cap, "r": r})
        print(f'| {menu_label} | {speed:.2f}× | {cap} 单 | {d["kitchenPeak"][0]:.0f} 单 | '
              f'{fmt(d["kitchenBusy"])} | {fmt(d["mealIncome"])} |')
    print()

    # 打烊等待多久，A 这套规则才真的会触发？厨房峰值只有 1 单，等 20 秒永远来得及 ——
    # 所以「压单」不是有没有代价的问题，而是等得够不够久的问题。
    print("| 打烊等待 | 菜单 | 速度 | 打烊压单/日 | 没赶上/日 | 少收/日 | 餐饮/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    close_rows = []
    for wait in (20.0, 10.0, 8.0, 6.0):
        for menu_label, ids in (("家常五道", menu), ("＋一品锅", slow_menu)):
            for speed in (1.60, 2.40):
                c = dict(cfg)
                c["kitchenClosingWaitWithCook"] = wait
                r = simulate_fixed(f"等待 {wait:.0f}s｜{menu_label}｜{speed:.2f}×", 3, menu_layout,
                                   plain8, c, guests, trials, menu_ids=ids, recipes=recipes,
                                   daily_buy=buy, staff={"waiter": True, "cook": True},
                                   dao_bonus=max(0.0, speed - KITCHEN_BASE_SPEED))
                d = r["days"][2]
                close_rows.append({"wait": wait, "menu": menu_label, "speed": speed, "r": r})
                print(f'| {wait:.0f} 秒 | {menu_label} | {speed:.2f}× | {fmt(d["kitchenFlushed"])} | '
                      f'{fmt(d["kitchenLateLost"])} | {fmt(d["kitchenLateRefund"])} | {fmt(d["mealIncome"])} |')
    print()

    print("| 岗位配置（固定 1 灶、8 间通铺） | 入住/日 | 小费/日 | 小费拿到率 | 餐饮/日 | 工钱/日 | 净额/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    staff_rows = []
    for label, staff, dao, qinggong in (
        ("光杆：无跑堂 / 无厨子", {"waiter": False, "cook": False}, 0.0, 1.0),
        ("只雇跑堂", {"waiter": True, "cook": False}, 0.0, 1.0),
        ("跑堂 + 厨子（开局默认）", {"waiter": True, "cook": True}, 0.0, 1.0),
        ("  ＋ 轻功入门", {"waiter": True, "cook": True}, 0.0, cfg["qinggongSpeedMul1"]),
        ("  ＋ 轻功精通", {"waiter": True, "cook": True}, 0.0, cfg["qinggongSpeedMul2"]),
        ("  ＋ 刀法精通", {"waiter": True, "cook": True}, cfg["daofaSpeedBonus2"], 1.0),
    ):
        r = simulate_fixed(f"{label}｜人力", 3, menu_layout, plain8, cfg, guests, trials,
                           menu_ids=menu, recipes=recipes, daily_buy=buy,
                           staff=staff, dao_bonus=dao, qinggong_mul=qinggong)
        d = r["days"][2]
        served = d["served"][0]
        tip_full = cfg["waiterTip"] * served
        rate = d["tips"][0] / tip_full * 100 if staff["waiter"] and tip_full > 0 else 0.0
        net = d["income"][0] - d["wage"][0]
        staff_rows.append({"label": label, "staff": staff, "dao": dao,
                           "qinggong": qinggong, "r": r})
        print(f'| {label} | {fmt(d["served"])} | {fmt(d["tips"])} | '
              f'{"—" if not staff["waiter"] else f"{rate:.0f}%"} | {fmt(d["mealIncome"])} | '
              f'{fmt(d["wage"])} | {net:.0f} 两 |')
    print()

    print("| 掌柜（同一套 8 间标签房，只差雇不雇） | 入住/日 | 餐饮/日 | 房费/日 | 标签溢价/日 | 工钱/日 | 净额/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    steward_rows = []
    for label, steward in (("标签房 · 不雇掌柜", False), ("标签房 · 雇掌柜", True)):
        r = simulate_fixed(f"{label}｜掌柜", 3, menu_layout, tagged, cfg, guests, trials,
                           steward=steward, menu_ids=menu, recipes=recipes, daily_buy=buy,
                           staff={"waiter": True, "cook": True},
                           dao_bonus=cfg["daofaSpeedBonus2"])
        d = r["days"][2]
        net = d["income"][0] - d["wage"][0]
        steward_rows.append({"label": label, "steward": steward, "r": r})
        print(f'| {label} | {fmt(d["served"])} | {fmt(d["mealIncome"])} | {fmt(d["roomIncome"])} | '
              f'{fmt(d["tagPremium"])} | {fmt(d["wage"])} | {net:.0f} 两 |')
    print()

    # 说书人（第 15 周第 3 步）：**在岗 ≠ 开讲**。
    # 三档就是为了把「雇了但大堂没茶座」这一档单独晾出来 ——
    # 那是全店唯一一个「每天付钱、什么都不发生」的状态，也是最容易让玩家以为坏档的一处。
    tea_seats = sum(max(0, f["seats"]) for f in menu_layout)
    print(f"| 说书人（固定 1 灶 + 跑堂厨子、8 间通铺） | 大堂餐位 | 入住/日 | 文人/日 | 收入/日 | 工钱/日 | 净额/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    teller_rows = []
    for label, on_duty, seats in (
        ("不雇", False, tea_seats),
        ("雇 + 有茶座", True, tea_seats),
        ("雇 + 没茶座（空转）", True, 0),
    ):
        r = simulate_fixed(f"{label}｜说书人", 5, menu_layout, plain8, cfg, guests, trials,
                           menu_ids=menu, recipes=recipes, daily_buy=buy,
                           staff={"waiter": True, "cook": True}, storyteller=on_duty,
                           tea_seats=seats)
        d = r["days"][4]
        net = d["income"][0] - d["wage"][0]
        teller_rows.append({"label": label, "onDuty": on_duty, "seats": seats, "r": r})
        print(f'| {label} | {seats} | {fmt(d["served"])} | {fmt(d["scholars"])} | '
              f'{fmt(d["income"])} | {fmt(d["wage"])} | {net:.0f} 两 |')
    print()

    # 护院（第 15 周第 4 步）：他只管「闹事」—— 侠客饿着走人时声誉 −5，在岗压回 −3。
    # 所以这张表的关键不是「雇不雇」，是**闹事从哪来**：
    #   有掌柜却没挂兵器房 → 侠客嫌粗陋扭头就走 → 天天闹事 → 他值钱；
    #   标签房配齐（挂着兵器房）→ 闹事几乎为零 → 他天天白站。
    # 跑 10 天取第 10 天：声誉是**存量**，他的效果要几天才累积成客流的差别。
    no_weapon = rooms_of(ROOM_QUIET, ROOM_QUIET, ROOM_ELEGANT, ROOM_ELEGANT,
                         ROOM_NONE, ROOM_NONE, ROOM_NONE, ROOM_NONE)
    print("| 护院（固定 1 灶 + 跑堂厨子 + 掌柜、8 间房） | 兵器房 | 闹事/日 | 收入/日 | 工钱/日 | 净额/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- |")
    guard_rows = []
    for layout_label, rooms, has_weapon in (
        ("标签房配齐", tagged, "2 间"),
        ("缺兵器房", no_weapon, "0 间"),
    ):
        for label, on_duty in (("不雇", False), ("雇护院", True)):
            r = simulate_fixed(f"{layout_label}｜{label}｜护院", 10, menu_layout, rooms, cfg, guests,
                               trials, steward=True, menu_ids=menu, recipes=recipes,
                               daily_buy=buy, staff={"waiter": True, "cook": True},
                               dao_bonus=cfg["daofaSpeedBonus2"], guard=on_duty)
            d = r["days"][9]
            net = d["income"][0] - d["wage"][0]
            guard_rows.append({"layout": layout_label, "label": label, "onDuty": on_duty,
                               "weapon": has_weapon, "r": r})
            print(f'| {layout_label} · {label} | {has_weapon} | {fmt(d["trouble"])} | '
                  f'{fmt(d["income"])} | {fmt(d["wage"])} | {net:.0f} 两 |')
    print()

    return {"menu": menu, "kitchen": kitchen_rows, "probes": probe_rows,
            "close": close_rows, "staff": staff_rows, "steward": steward_rows,
            "teller": teller_rows, "guard": guard_rows}


def print_dining_staff_section(section, cfg):
    """把上表读成结论。数字全部来自表里，改数值后这段文字会自己跟着变。"""
    kitchen = {k["label"]: k["r"]["days"][2] for k in section["kitchen"]}
    probes = section["probes"]
    staff = [row["r"]["days"][2] for row in section["staff"]]
    keeper_rows = [row["r"]["days"][2] for row in section["steward"]]

    base = kitchen["1 灶 + 厨子"]
    no_cook = kitchen["无厨子（没人按 K）"]
    dao2 = kitchen["1 灶 + 刀法精通"]
    stove2 = kitchen["2 灶"]
    stove3 = kitchen["3 灶"]
    dao1 = kitchen["1 灶 + 刀法入门"]

    def net(d):
        return d["income"][0] - d["wage"][0]

    def tip_rate(d):
        full = cfg["waiterTip"] * d["served"][0]
        return d["tips"][0] / full * 100 if full > 0 else 0.0

    def probe(menu_kind, speed, cap):
        for p in probes:
            if p["menu"].startswith(menu_kind) and abs(p["speed"] - speed) < 1e-6 and p["cap"] == cap:
                return p["r"]["days"][2]
        raise AssertionError(f"没有这组探测：{menu_kind} {speed} {cap}")

    print(f'- 现状（1 灶 1.60×、队列 3 单、家常五道）：忙不过来 {base["kitchenBusy"][0]:.1f} 位/日，'
          f'2 灶 / 3 灶 / 刀法入门 / 刀法精通的餐饮日收入是 {stove2["mealIncome"][0]:.0f} / '
          f'{stove3["mealIncome"][0]:.0f} / {dao1["mealIncome"][0]:.0f} / {dao2["mealIncome"][0]:.0f} 两 —— 一模一样。')
    print(f'  原因不是「打烊全量清算」，而是到达节奏：客人 {cfg["spawnIntervalMin"]:.0f}–'
          f'{cfg["spawnIntervalMax"]:.0f} 秒才来一位，厨房峰值只有 '
          f'{probe("家常五道", 1.60, 1)["kitchenPeak"][0]:.0f} 单（上限压到 1 单、速度提到 2.40× 也一样）。'
          f'**上限和速度在这局里都不是瓶颈**，瓶颈是「一位客人一天只点一道 + 20 秒才来下一位」。')

    def close_of(wait, menu_kind, speed):
        for c in section["close"]:
            if abs(c["wait"] - wait) < 1e-6 and c["menu"].startswith(menu_kind) and abs(c["speed"] - speed) < 1e-6:
                return c["r"]["days"][2]
        raise AssertionError(f"没有这组打烊等待探测：{wait} {menu_kind} {speed}")

    close6_slow_fast = close_of(6.0, "＋一品锅", 2.40)
    close6_slow_slow = close_of(6.0, "＋一品锅", 1.60)
    print(f'- 打烊清算改完之后（第 15 周末）：客人走完先等 {cfg["kitchenClosingWaitWithCook"]:.0f} 秒出菜，'
          f'压单 {base["kitchenFlushed"][0]:.1f} 单、其中没赶上 {base["kitchenLateLost"][0]:.1f} 单 —— 一等等到了。'
          f'**这套规则在 demo 的到达节奏下几乎不触发**：队列峰值 1 单，家常菜 6–16s ÷ 1.60 = 4–10 秒就做完，'
          f'20 秒绰绰有余。它不是刀法的价值载体，是「万一压单不许白给钱」的兜底。')
    print(f'  但它顺手堵掉了一个真漏洞：以前 `DrainAll` 不管做没做完都全额入账，**不雇厨子也能白赚 '
          f'{no_cook["kitchenLateRefund"][0]:.0f} 两/日**。现在没做完的一分不收 —— 无厨子档的餐饮从 '
          f'{no_cook["kitchenLateRefund"][0]:.0f} 掉到 {no_cook["mealIncome"][0]:.0f}，'
          f'厨子那 {cfg["cookDailyWage"]} 两工钱第一次有了干净的对照数字（{base["mealIncome"][0]:.0f} vs 0）。')
    print(f'- 要让「等」真花钱，得把打烊等待压短（配置 `kitchenClosingWaitWithCook`）：等到 6 秒、'
          f'再上一道慢菜（一品锅 22s），1 灶 1.60× 才会出现没赶上（少收 '
          f'{close6_slow_slow["kitchenLateRefund"][0]:.1f} 两/日、满意度跟着掉），'
          f'同样 6 秒下 2.40× 只少收 {close6_slow_fast["kitchenLateRefund"][0]:.1f} 两。'
          f'这是刀法在这套规则里唯一见过的钱，量级 3 两/日 —— 离 {cfg["daofaCost2"]} 两学费还差得远。')

    no_staff, waiter_only, both, qing1, qing2, dao_row = staff
    print(f'- 跑堂（工钱与小费第一次进模型）：小费 {waiter_only["tips"][0]:.1f} 两/日、工钱 '
          f'{waiter_only["wage"][0]:.0f} 两/日 → 净 {net(waiter_only) - net(no_staff):+.1f} 两/日；'
          f'没跑堂时客人 6 秒后自己进屋，一分小费没有。拿到率 {tip_rate(waiter_only):.0f}% —— '
          f'6 秒宽限比跑堂的 1.1 秒路程宽松太多。')
    print(f'  轻功入门/精通把拿到率抬到 {tip_rate(qing1):.0f}% / {tip_rate(qing2):.0f}%，'
          f'日收入只动 {net(qing1) - net(both):+.1f} / {net(qing2) - net(both):+.1f} 两 —— '
          f'{cfg["qinggongCost1"]} / {cfg["qinggongCost2"]} 两学费靠小费回不了本。'
          f'轻功现在买到的是手感，不是钱（真机里体感差异比这组数字大得多，这条要实跑确认）。')
    print(f'- 厨子：雇了以后餐饮 {both["mealIncome"][0]:.0f} 两/日 vs 不雇 '
          f'{no_cook["mealIncome"][0]:.0f}（差 {both["mealIncome"][0] - no_cook["mealIncome"][0]:.0f} 两、'
          f'「忙不过来」{no_cook["kitchenBusy"][0]:.1f} 位/日），'
          f'扣 {cfg["cookDailyWage"]} 两工钱 → 净 {net(both) - net(waiter_only):+.1f} 两/日。'
          f'没厨子时厨房不转（speed 0），队列 3 单排满就再也不接；玩家按 K 能一单立刻出锅，一天要按 5–7 次。')
    dao_delta = net(dao_row) - net(both)
    dao_tail = (f'{cfg["daofaCost2"] / dao_delta:.0f} 天回本' if dao_delta > 0.05
                else f'{cfg["daofaCost2"]} 两学费回不了本（差额在噪声内）')
    print(f'- 刀法：+{cfg["daofaSpeedBonus2"]:.1f} 速度后净额 {dao_delta:+.1f} 两/日，{dao_tail}。'
          f'打烊清算改完也没救活它 —— 原因还是那个：队列峰值 1 单，「快」在默认节奏下买不到任何东西。'
          f'要让它值钱，只有两条路：把到达间隔压到 10 秒内（客人挤起来厨房才排队），'
          f'或者让客人一天点两道 / 上更慢的菜。都是改节奏，不是调倍率。')

    no_keeper, keeper = keeper_rows
    print(f'- 掌柜：同一套 8 间标签房里，雇了以后入住 {no_keeper["served"][0]:.1f} → '
          f'{keeper["served"][0]:.1f}、溢价 {keeper["tagPremium"][0]:.1f} 两/日、工钱 '
          f'{cfg["stewardDailyWage"]} 两 → 净 {net(keeper) - net(no_keeper):+.1f} 两/日。'
          f'第 12 周「先摆房再雇人」的顺序结论不变，只是现在每天多一笔固定成本，摆错房亏得更快。')

    idle, working, blind = section["teller"]
    teller_idle = idle["r"]["days"][4]
    teller_ok = working["r"]["days"][4]
    teller_dead = blind["r"]["days"][4]
    print(f'- 说书人（第 15 周第 3 步）：有茶座时每天多来 {teller_ok["scholars"][0]:.1f} 位文人、'
          f'收入 {teller_ok["income"][0]:.0f} 两/日 vs 不雇 {teller_idle["income"][0]:.0f}'
          f'（{teller_ok["income"][0] - teller_idle["income"][0]:+.0f}）、多付 '
          f'{teller_ok["wage"][0] - teller_idle["wage"][0]:.0f} 两工钱 → 净 '
          f'{net(teller_ok) - net(teller_idle):+.1f} 两/日，{cfg["storytellerHireCost"] / max(0.01, net(teller_ok) - net(teller_idle)):.1f} 天回本雇金。')
    print(f'  **没茶座那一档才是重点**：收入与不雇完全一样（{teller_dead["income"][0]:.0f} 两），'
          f'工钱却照付 {teller_dead["wage"][0] - teller_idle["wage"][0]:.0f} 两 —— 净 '
          f'{net(teller_dead) - net(teller_idle):+.1f} 两/日。所以面板上的「缺茶座」必须写在状态列里，'
          f'不能只在日结提一句：玩家会以为雇了个闲人是 bug。')
    print(f'  声望那 +{STORYTELLER_REP_BONUS:.1f}/位在这几天里换不到钱：声誉 '
          f'{INITIAL_REPUTATION:.0f} 起步、每天接 6–7 位；第 23 周加递减收益 + 上限 {REP_MAX:.0f} 后要 8–9 天才顶满，'
          f'加成只让「顶满」提前一天，折成少被对街分走的一两位客人（一次性、几两银子）。'
          f'说书人的钱在「每天一位文人」上，不在声望上。')

    fit_idle, fit_guard, bare_idle, bare_guard = section["guard"]
    fit_off = fit_idle["r"]["days"][9]
    fit_on = fit_guard["r"]["days"][9]
    bare_off = bare_idle["r"]["days"][9]
    bare_on = bare_guard["r"]["days"][9]
    bare_gain = net(bare_on) - net(bare_off)
    print(f'- 护院（第 15 周第 4 步，只做了半个岗位）：他压的是**闹事** —— 侠客饿着走人原本声誉 −'
          f'{REP_LOSS_TROUBLE:.0f}，在岗只扣 −{GUARD_TROUBLE_LOSS:.0f}。所以值多少钱全看「闹事从哪来」：')
    print(f'  · **缺兵器房又雇了掌柜**（侠客嫌粗陋扭头就走）：闹事 {bare_off["trouble"][0]:.2f} 起/日，'
          f'净额 {net(bare_off):.0f} → {net(bare_on):.0f}（{bare_gain:+.1f} 两/日）。'
          f'这是第 10 天的数，里面有声誉累积出来的存量优势（前几天没这么多），'
          f'但 {cfg["guardHireCost"]} 两雇金确实一天就回来了 —— 他唯一值钱的场景。')
    print(f'  · **标签房配齐**（挂着 2 间兵器房）：闹事 {fit_off["trouble"][0]:.2f} 起/日，'
          f'净额 {net(fit_off):.0f} → {net(fit_on):.0f}（{net(fit_on) - net(fit_off):+.1f} 两/日）—— '
          f'没有闹事可压，多付的 {cfg["guardDailyWage"]} 两工钱是**纯亏**'
          f'（收入列那点差是抽样差异，不是「他不干活也会掉收入」）。')
    print(f'  · 另一个边界：**没雇掌柜**时客人将就着住下、根本不走，闹事为 0，雇护院同样是纯支出。')
    print(f'  · 所以正确玩法其实是**去补一件兵器架**（25 两一次买断），而不是雇他去兜底 —— '
          f'这让护院在 demo 里更像「破局的止血贴」。定价按「正好需要他」那一档定 '
          f'{cfg["guardHireCost"]}/{cfg["guardDailyWage"]}（雇金/日薪），五个岗位里最便宜、钱紧时第一个走；'
          f'真正的价值载体是踢馆（v0.6 第 17 周）。')
    print()


def print_faction_section(rounds, events, rules, days):
    neutral = rounds[0]
    base_net = neutral["days"][-1]["net"]
    print()
    print(f"## 势力模式（第 14 周：讨好一派 vs 四面中立，{days} 天局）")
    print()
    print("固定布局：8 间标签房（2 静修 + 2 兵器 + 2 雅室 + 2 通衢）+ 掌柜在岗 + 全套餐饮；"
          "不买家具不扩建。")
    print(f"抽客按好感加权（敌对 0 / 冷淡 0.5 / 中立 1 / 友善与敬重 1.5），接待每位该势力客人 +1"
          f"（每势力每天封顶 +3）；开门 {rules['trigger'] * 100:.0f}% 概率来一件江湖事，"
          f"共 {len(events)} 条、同一条至少隔 {rules['cooldown']} 天。")
    print("基线菜单：白粥 / 清炒时蔬 / 阳春面；某势力摸到敬重后**第二天**把它的独家菜加进菜单（上限 5 道）。")
    print()
    print(f"江湖事密度（{days} 天）：一局平均演 {neutral['eventTotal']:.1f} 次、"
          f"其中重复 {neutral['repeatShare'] * 100:.0f}%、见到 {neutral['distinctMean']:.1f}/{len(events)} 条。")
    print()
    print("| 打法 | 第 {0} 天净/日 | {0} 天日均 | 比中立 | 客均房费倍率 | 旅人占比 | 敌对势力 | 独家菜卖出/日 |".format(days))
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    for r in rounds:
        d = r["days"][-1]
        dish = r["targetDish"]
        sold = (d["dishCounts"].get(dish, 0) / r["trials"]) if dish else 0.0
        delta = d["net"] - base_net
        delta_text = "—" if r is neutral else f"{delta:+.0f} 两"
        print(f'| {r["label"]} | {d["net"]:.0f} 两 | {r["cumNet"] / len(r["days"]):.0f} 两 | {delta_text} | '
              f'{d["guestMult"]:.2f} | {d["travelerShare"] * 100:.0f}% | {d["hostile"]:.1f} | {sold:.1f} 道 |')
    print()
    print("第 {0} 天四势力好感与档位：".format(days))
    print()
    print("| 打法 | 正派 | 邪派 | 朝廷 | 商帮 | 全程最低 | 独家菜解锁 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    for r in rounds:
        d = r["days"][-1]
        cells = [f'{d["favors"][f]:+.0f} {FAVOR_TIER_NAME[favor_tier_of(d["favors"][f])]}'
                 for f in FAVOR_FACTIONS]
        low = min(r["minFavor"].values())
        cells.append(f"{low:+.0f} {FAVOR_TIER_NAME[favor_tier_of(low)]}")
        unlock = r["unlock"].get(r["mode"]) if r["mode"] != NEUTRAL_MODE else None
        if unlock and unlock["mean"] is not None:
            unlock_text = f'第 {unlock["mean"]:.1f} 天 / {unlock["rate"] * 100:.0f}% 的局解锁'
        else:
            unlock_text = "—"
        print(f'| {r["label"]} | ' + " | ".join(cells) + f" | {unlock_text} |")
    print()
    print("江湖事怎么回（各行是出现最多的那一项）：")
    print()
    print("| 事件 | " + " | ".join(r["label"] for r in rounds) + " |")
    print("| :-- | " + " | ".join(":--" for _ in rounds) + " |")
    for ev in events:
        cells = []
        for r in rounds:
            opts = r["choices"].get(ev["title"], {})
            if not opts:
                cells.append("（没演到）")
                continue
            label, count = max(opts.items(), key=lambda kv: kv[1])
            total = sum(opts.values())
            cells.append(label if count / total > 0.98 else f"{label} {count / total * 100:.0f}%")
        print(f'| {ev["title"]} | ' + " | ".join(cells) + " |")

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
    rival_desc = "、".join(
        f"{cfg[p + 'Name']}（声誉 {cfg[p + 'Reputation']:.0f} / +{cfg[p + 'DailyGrowth']:.1f} / "
        f"基准 {cfg[p + 'StealBase'] * 100:.0f}% / 每点 {cfg[p + 'StealPerPoint'] * 100:.1f}%）"
        for p in ("rival", "rival2", "rival3"))
    print(f"对街三家：{rival_desc}")
    print("          三家各按本镇总客流算份额（并行）、按顺序发额度（老店优先、至少留 1 位给玩家）")
    print("前瞻风闻：第 4 天起 8 天循环 —— 涨价（食材 ×2）/ 节日（房费 +4、客流 +2）/ 淡日（客流 −2），今日预告明日生效")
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

    full_price = sum(furniture[fid]["price"] for fid, _, _ in WISHLIST)
    full_cells = sum(furniture[fid]["cells"] for fid, _, _ in WISHLIST)
    bed_count = sum(1 for fid, _, _ in WISHLIST if fid == "bed_01")
    starter_price = sum(furniture[fid]["price"] * n for fid, n in STARTER_OWNED)
    starter_cells = sum(furniture[fid]["cells"] * n for fid, n in STARTER_OWNED)
    hall_area = cfg["gridX"] * cfg["gridY"]
    side_area = cfg["sideGridX"] * cfg["sideGridY"]
    print()
    print(f"开局自带（免费）：{starter_price} 两 / {starter_cells} 格（大堂 1 桌 4 凳 1 柜台 + 后院 1 口土灶，5 餐位、只能卖 3 道土灶菜）")
    print(f"满配打法（{bed_count} 张床 + 全套关键件）= {full_price} 两 / 愿望单占 {full_cells} 格")
    print(f"三区：大堂 {cfg['gridX']}×{cfg['gridY']}={hall_area} 格、二楼 / 后院各 {cfg['sideGridX']}×{cfg['sideGridY']}={side_area} 格"
          f"（Phase 6 按区扩建：每区最多 {cfg['expandMaxTimes']} 次、每次 +1 格 → 大堂 7→9、二楼 / 后院 5→7）；"
          f"大堂摆桌椅、二楼摆床和布景、后院摆灶与设备；"
          f"每张床每天只接 1 位客人 → 接客上限 = 床数，二楼能摆几张床就是接客上限。")

    def plan_from_wishlist(have):
        consumed = {}
        buys = []
        for fid, dist, _z in WISHLIST:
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
                    # Phase 5：用大灶（一口灶、能做土灶档 + 大灶档）；土灶做不了红烧肉/醉鱼/花雕鸡
                    make_owned(furniture, "stove_02", 3)]
    menu_layout += [make_owned(furniture, "table_01", 2) for _ in range(2)]
    menu_layout += [make_owned(furniture, "chair_01", 2) for _ in range(2)]
    menu_layout += [make_owned(furniture, "cabinet_01", 2)]
    menu_rooms = rooms_of(*[ROOM_NONE] * 8)

    seats = sum(f["seats"] for f in menu_layout)
    seat_bonus = min(cfg["mealSeatBonusMax"], (seats - 1) // max(1, cfg["mealSeatsPerBonus"]))
    cabinet_bonus = min(cfg["mealCabinetBonusMax"], furniture["cabinet_01"]["mealBonus"])

    print("## 菜谱模式（第 11 周：菜单 × 囤货）")
    print()
    print(f"固定布局：8 间通铺 + 屏风 + 兵器架 + 大灶 + 2 木桌 + 2 木椅 + 1 橱柜"
          f"（餐位 {seats}、翻台 +{seat_bonus}、备料 +{cabinet_bonus}）")
    print(f"每日自动到货：米 {ING_DAILY[ING_RICE]} 份、菜 {ING_DAILY[ING_VEG]} 份"
          f"（成本 {ING_DAILY[ING_RICE] * ING_PRICE[ING_RICE] + ING_DAILY[ING_VEG] * ING_PRICE[ING_VEG]} 两）；"
          f"肉与酒不自动到货 —— 卖贵菜就得自己买。")
    print()
    print("菜谱（从 RecipeCatalog.cs 解析）：")
    home_profits, excl_profits = [], []
    for r in recipes_list:
        ing = " + ".join(f"{ING_NAME[t]}×{c}" for t, c in zip(r["types"], r["counts"]))
        cost = sum(ING_PRICE[t] * c for t, c in zip(r["types"], r["counts"]))
        profit = r["price"] - cost
        crowd = "家常" if r["crowd"] == 0 else FACTION_NAME[r["crowd"]] + "偏爱"
        if r["unlock_favor"] > 0:
            excl_profits.append(profit)
            tail = f' / 需{FACTION_NAME[r["unlock_faction"]]}好感 +{r["unlock_favor"]}（独家）'
        else:
            home_profits.append(profit)
            tail = ""
        station = r.get("required_station", "None")
        st_txt = "" if station == "None" else " / 需" + station
        print(f'  - {r["name"]}（{r["id"]}）{r["price"]} 两 / {ing} / 料钱 {cost} 两 / 毛利 {profit} 两'
              f' / 出菜 {r["cook"]:.0f}s / {crowd}{tail}{st_txt}')
    print()
    print(f'家常菜 {len(home_profits)} 道、毛利 {min(home_profits)}–{max(home_profits)} 两；'
          f'势力独家菜 {len(excl_profits)} 道、毛利 {min(excl_profits)}–{max(excl_profits)} 两。')
    print("下面的打法只用家常菜 —— 模拟基线是「四面中立」，独家菜要好感摸到敬重才解锁，前 3 天不可能。")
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
    print("客人愿望：普通旅人 通衢、官差 通衢、文人 静修、侠客 兵器、商贾 雅室"
          "（五类等概率；通衢占 2/5 —— 官差是第 14 周补的朝廷客型）。")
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

    # ── 势力模式（第 14 周）──────────────────────────────
    faction_events = load_faction_events()
    faction_rules = load_event_rules()
    # 调参口子：SIM_EVENT_TRIGGER=0.7 python Tools/playtest_sim.py 200 —— 只覆盖触发率，不动 C#
    if os.environ.get("SIM_EVENT_TRIGGER"):
        faction_rules["trigger"] = float(os.environ["SIM_EVENT_TRIGGER"])
    faction_days = 15
    base_menu = ["Congee", "Greens", "Noodle"]
    faction_plans = [
        ("四面中立", NEUTRAL_MODE, None),
        ("押正派（素斋）", 1, {ING_VEG: 14}),
        ("押邪派（炭火烤肉）", 2, {ING_MEAT: 9}),
        ("押朝廷（一品锅）", 3, {ING_MEAT: 8, ING_VEG: 12}),
        ("押商帮（八宝鸭）", 4, {ING_MEAT: 8, ING_WINE: 8}),
        # 压力测试：专压一派（不图赚钱，只验「冷淡 / 敌对」到底走不走得到）
        ("打压朝廷（专压）", f"{CRUSH_PREFIX}3", None),
        ("打压正派（专压）", f"{CRUSH_PREFIX}1", None),
    ]
    faction_rounds = []
    for label, mode, buy in faction_plans:
        faction_rounds.append(
            simulate_faction_round(label, mode, faction_days, menu_layout, tagged, cfg, guests,
                                   trials, recipes, base_menu, faction_events, faction_rules,
                                   daily_buy=buy)
        )
    print_faction_section(faction_rounds, faction_events, faction_rules, faction_days)

    # ── 餐饮与人力（第 15 周）—— 放在势力之后，按周次排序 ──
    dining = simulate_dining_staff_section(cfg, guests, furniture, recipes, trials,
                                           menu_layout, tagged, plain8)
    print_dining_staff_section(dining, cfg)

    print("## 结论")
    print()
    d1 = r1["days"][0]
    d3 = r3a["days"][2]
    d4 = r3a["days"][3]
    print(f'- 信号 A（布置算数）：裸开入住 {d1["served"][0]:.1f} 人/日（流失 {d1["lost"][0]:.1f}）'
          f' → 只买 2 张床 {r2["days"][0]["served"][0]:.1f} 人/日'
          f' → 补齐家具第 3 天 {d3["served"][0]:.1f}、第 4 天 {d4["served"][0]:.1f} 人/日。'
          f'三段差异显著，布置确实决定结果。')

    # 第 15 周起工钱进了模型，回本要用净收入算（毛收入会把「养人的钱」算成收益）
    rate_cap = r4["days"][3]["income"][0] - r4["days"][3]["wage"][0]
    starter_count = sum(n for _, n in STARTER_OWNED)
    full_count = starter_count + len(WISHLIST)
    done_day = next((i + 1 for i, d in enumerate(r3a["days"])
                     if d["furniture"][0] >= full_count - 0.01), len(r3a["days"]))
    print(f'- 信号 B（稀缺）：愿望单（{bed_count} 床 + 屏风 + 兵器架 + 1 椅）总价 {full_price} 两'
          f'（另有开局免费 {starter_price} 两）；实测满配日净收入约 {rate_cap:.0f} 两（已扣 10 两工钱）'
          f'→ 回本 {full_price / max(1.0, rate_cap):.2f} 天；起始 150 两只够 {r3a["days"][0]["furniture"][0]:.0f} 件'
          f'（含开局自带 {starter_count} 件），第 {done_day} 天补齐（余额 '
          f'{r3a["days"][done_day - 1]["silverEnd"][0]:.0f} 两）—— 前面几天一直在"想买买不起"。')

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

    hall_cells = cfg["gridX"] * cfg["gridY"]
    side_cells = cfg["sideGridX"] * cfg["sideGridY"]
    zone_cells = {"hall": 0, "second": 0, "yard": 0}
    zone_cells["hall"] += sum(furniture[fid]["cells"] * n for fid, n in STARTER_OWNED
                              if furniture[fid].get("zoneMask", 0) & 1)
    zone_cells["yard"] += sum(furniture[fid]["cells"] * n for fid, n in STARTER_OWNED
                              if furniture[fid].get("zoneMask", 0) & 4)
    for fid, _d, z in WISHLIST:
        zone_cells[z] += furniture[fid]["cells"]
    print(f'- 空间（信号 C）：三区各自独立 —— 大堂 {cfg["gridX"]}×{cfg["gridY"]}={hall_cells} 格、'
          f'二楼 / 后院各 {cfg["sideGridX"]}×{cfg["sideGridY"]}={side_cells} 格。'
          f'愿望单 + 开局自带占：大堂 {zone_cells["hall"]}/{hall_cells}、'
          f'二楼 {zone_cells["second"]}/{side_cells}、后院 {zone_cells["yard"]}/{side_cells}。')
    max_beds = side_cells // 2
    print(f'  二楼只放床最多 {max_beds} 张（每张 2 格）→ 接客上限 = 床数；'
          f'8 张床占 16/{side_cells} 格、再塞屏风/兵器架/地毯就到 {zone_cells["second"]}/{side_cells}，'
          f'二楼才是新的空间硬约束（大堂 7×7 给桌椅留足余地、后院只剩灶与设备）。')
    print(f'  实测第 4 轮第 4 天已经放下 {r3a["days"][3]["furniture"][0]:.0f} 件（含开局自带 {sum(n for _, n in STARTER_OWNED)} 件）、'
          f'床位 {r3a["days"][3]["bedsUsed"][0]:.0f}/{r3a["days"][3]["bedsTotal"][0]:.0f}。')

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
    print(f'  声誉结算：接待 +{REP_GAIN_PER_SERVE:g}（越接近上限 {REP_MAX:.0f} 越慢）/ 差评 -{REP_LOSS_BAD_REVIEW:g} / 闹事 -{REP_LOSS_TROUBLE:g}；'
          f'床位不够也算差评（客人到店却接不下），所以「先买床」同时也是「保声誉」。')
    print(f'  满意度口碑（v1.1）：满意度是当日服务分，每天回 {INITIAL_SATISFACTION:.0f}；'
          f'≥{cfg["satisfactionHighLine"]:.0f} 每位入住赏 {cfg["satisfactionTip"]} 两、日结声誉 +{cfg["satisfactionHighRepBonus"]}，'
          f'≤{cfg["satisfactionLowLine"]:.0f} 日结声誉 -{cfg["satisfactionLowRepPenalty"]}。')
    print(f'  菜谱与客人（v1.1 方向七）：客人吃到自己势力偏爱的菜上桌，满意度 +{cfg["tasteMatchGain"]:.0f}、'
          f'赏钱 +{cfg["tasteMatchTip"]} 两；家常菜不算、没吃到不罚（量化见下方「菜谱与客人」一节）。')

    # 菜谱：边际收益曲线
    menu_net = {label: r["days"][2]["mealIncome"][0] - r["days"][2]["ingExpense"][0]
                for label, r in menu_rows}
    menu_sold = {label: r["days"][2]["outOfStock"][0] for label, r in menu_rows}
    a_label, b_label, c_label, d_label, e_label = [label for label, _ in menu_rows]
    print(f'- 菜谱（第 11 周）：同样 8 间房 6 位客人，净餐饮 A 默认三道 {menu_net[a_label]:+.0f} 两/日'
          f' → B 加一道红烧肉 {menu_net[b_label]:+.0f} → C 五道 {menu_net[c_label]:+.0f}'
          f' → D 全贵菜 {menu_net[d_label]:+.0f}；E 只上贵菜又不补货只剩 {menu_net[e_label]:+.0f}'
          f'（缺料 {menu_sold[e_label]:.1f} 次/日）。')
    print(f'  净餐饮 A 与 B 打平（差在噪声内），加菜只是把点单权重分散出去；'
          f'家常菜 8 道（含 2 道蒸菜）毛利都在 8–11 两，贵菜多出来的料钱刚好把溢价吃平。')
    print(f'  想让「卖贵菜」真有回报，得抬 RecipeCatalog 里的溢价 —— 现在这是唯一一条'
          f'「加菜不涨净利」的来源。')

    # 客房标签：掌柜的净账（这里只看房费 + 溢价；含餐饮与工钱的完整账见「餐饮与人力」一节）
    tag_yes_total = tagged_yes["roomIncome"][0] + tagged_yes["tagPremium"][0]
    tag_no_total = tagged_no["roomIncome"][0]
    print(f'- 客房标签（第 12 周）：全通铺雇掌柜是净亏（入住 {plain_no["served"][0]:.1f} → '
          f'{plain_yes["served"][0]:.1f}，溢价 0，满意度 {plain_no["satisfaction"][0]:.0f} → '
          f'{plain_yes["satisfaction"][0]:.0f}）；摆对 6 间标签房后雇掌柜房费+溢价 '
          f'{tag_yes_total:.0f} 两/日 vs 不雇 {tag_no_total:.0f} 两/日，净 +{tag_yes_total - tag_no_total:.0f}'
          f'（**只算房费**，含餐饮与工钱后是另一笔账，见上一节）。')
    print(f'  账是「少接 {tagged_no["served"][0] - tagged_yes["served"][0]:.1f} 位，换每位多 {cfg["roomTagFeeBonus"]} 两」。'
          f'客人越挑剔（愿望着多）这笔账越划算 —— 全通铺时它反过来是纯亏。')

    # 势力模式：押一派的边际，以及两个负向档位到底走不走得到
    neutral_round = faction_rounds[0]
    neutral_final = neutral_round["days"][-1]
    allin = [r for r in faction_rounds if r["mode"] != NEUTRAL_MODE
             and not str(r["mode"]).startswith(CRUSH_PREFIX)]
    crush = [r for r in faction_rounds if str(r["mode"]).startswith(CRUSH_PREFIX)]
    best = max(allin, key=lambda r: r["days"][-1]["net"])
    worst = min(allin, key=lambda r: r["days"][-1]["net"])
    deltas = [r["days"][-1]["net"] - neutral_final["net"] for r in allin]
    unlock_means = [r["unlock"][r["mode"]]["mean"] for r in allin
                    if r["unlock"][r["mode"]]["mean"] is not None]
    lowest_favor = min(r["minFavor"][f] for r in faction_rounds for f in FAVOR_FACTIONS)
    crush_low = min((min(r["minFavor"].values()) for r in crush), default=0.0)
    crush_end = min((r["days"][-1]["favors"][f] for r in crush for f in FAVOR_FACTIONS), default=0.0)
    print(f'- 势力（第 14 周）：15 天局「四面中立」净 {neutral_final["net"]:.0f} 两/日；押一派最好的是'
          f'「{best["label"]}」{best["days"][-1]["net"]:.0f} 两/日（{best["days"][-1]["net"] - neutral_final["net"]:+.0f}），'
          f'最差「{worst["label"]}」{worst["days"][-1]["net"]:.0f}（{worst["days"][-1]["net"] - neutral_final["net"]:+.0f}）。')
    print(f'  押一派在 15 天里多赚 {min(deltas):+.0f} ~ {max(deltas):+.0f} 两/日'
          f'（{min(deltas) / neutral_final["net"] * 100:+.0f}% ~ {max(deltas) / neutral_final["net"] * 100:+.0f}%），'
          f'独家菜第 {min(unlock_means):.1f}~{max(unlock_means):.1f} 天解锁、每天卖 1 道上下；'
          f'钱还是薄，玩家站队的动机来自「解锁内容」而不是「多赚」。')
    print(f'  事件密度：一局平均演 {neutral_round["eventTotal"]:.1f} 次（重复 {neutral_round["repeatShare"] * 100:.0f}%）、'
          f'见到 {neutral_round["distinctMean"]:.1f}/{len(faction_events)} 条。改「可重复」之前一局只演 4–5 次、'
          f'四条内容演完就没了，押一派的回报直接被事件次数卡死；现在八条轮着来，独家菜能提前 2–3 天解锁。')
    if crush_low <= FAVOR_HOSTILE_AT:
        tail = f'「敌对 ≤{FAVOR_HOSTILE_AT}」这一档在 15 天里也压得到了（最低 {crush_low:.0f}），负向两条分支都活着。'
    elif crush_low <= FAVOR_COLD_AT:
        tail = (f'「冷淡 ≤{FAVOR_COLD_AT}」活了，但「敌对 ≤{FAVOR_HOSTILE_AT}」还是差一口气 —— '
                f'要走到敌对，得靠一条单边狠选项，或者把一局拉长到 20 天以上。')
    else:
        tail = (f'连「冷淡 ≤{FAVOR_COLD_AT}」都还没压到（最低 {crush_low:.0f}），'
                f'负向两条分支仍然等于没上线。')

    print()
    simulate_difficulty_section(cfg, guests, trials, menu_layout, menu_rooms, recipes, base_menu)
    simulate_event_section(os.path.join(ROOT, "Assets", "script", "InnEventCatalog.cs"))
    simulate_night_section(trials)
    simulate_competition_section(trials)
    simulate_story_section(trials)
    print(f'  负向半边：全局最低 {lowest_favor:.0f}；专压一派（不图赚钱、只挑最伤它的选项）'
          f'15 天最低 {crush_low:.0f}、末日 {crush_end:.0f}。{tail}')
    simulate_taste_section(cfg, guests, trials)


def simulate_difficulty_section(cfg, guests, trials, layout, rooms, recipes, base_menu, days=10):
    """第 17 周：同一套满配布局跑三档，量「本钱 / 工钱 / 净额 / 回本」差多少。

    难度不改房费与菜价 —— 收入端完全一致，差异全来自开局银两、日薪和客人耐心。
    耐心只影响客人离场时刻（当日时长），不影响接客判定，所以这里不会凭空多出收入。
    """
    print("## 三档难度（第 17 周：同一套满配布局 + 同一份菜单）")
    print()
    print("| 档位 | 开局银两 | 日薪合计 | 第10天净额 | 第10天声誉 | 当日时长 | 回本天数 |")
    print("| :-- | --: | --: | --: | --: | --: | --: |")
    rows = []
    for label, tier in DIFFICULTIES.items():
        r = simulate_fixed(label, days, layout, rooms, cfg, guests, trials,
                           menu_ids=base_menu, recipes=recipes, difficulty=label)
        d = r["days"][-1]
        starting = round(150 * tier["silver"])
        wage = d["wage"][0]
        net = d["income"][0] - d["expense"][0]
        payback = starting / net if net > 0 else float("inf")
        rows.append((label, starting, wage, net, d["reputation"][0], d["seconds"][0], payback))
        print(f'| {label} | {starting} 两 | {wage:.0f} 两 | {net:.0f} 两/日 | '
              f'{d["reputation"][0]:.0f} | {d["seconds"][0] / 60:.1f} 分 | {payback:.2f} 天 |')
    print()
    base = rows[1]
    print(f'  相对基准：闲云开局多 {rows[0][1] - base[1]} 两、日薪少 {base[2] - rows[0][2]:.0f} 两，'
          f'净额 {rows[0][3] - base[3]:+.0f} 两/日；龙门开局少 {base[1] - rows[2][1]} 两、'
          f'日薪多 {rows[2][2] - base[2]:.0f} 两，净额 {rows[2][3] - base[3]:+.0f} 两/日。')
    print('  事件率 0.35 / 0.45 / 0.585 是另一层压力：龙门不是把账本打折，是「钱更紧 + 事更多」。')
    print()


def simulate_event_section(catalog_path, days=10, trials=500, seed=20261211):
    """第 17 周：经营事件密度。只量「10 天能遇到几件」，后果结算走 C# 自检钉死。"""
    with open(catalog_path, encoding="utf-8") as f:
        src = f.read()
    total = src.count("new InnEvent(")
    print(f"## 随机事件（第 17 周：{total} 条经营事件 + 势力事件八条，两类互斥）")
    print()
    print("| 档位 | 事件触发率/天 | 10 天遇到件数 | 见到不同件数（上界） |")
    print("| :-- | --: | --: | --: |")
    for label, tier in DIFFICULTIES.items():
        chance = min(1.0, max(0.0, 0.45 * tier["chance"]))
        counts = []
        for t in range(trials):
            rng = random.Random(seed + t)
            counts.append(sum(1 for _ in range(days) if rng.random() < chance))
        mean = statistics.mean(counts)
        distinct = min(total, mean)
        print(f"| {label} | {chance:.3f} | {mean:.1f} 件 | {distinct:.1f}/{total} |")
    print()
    print(f'  默认 10 天局约 {0.45 * days:.1f} 件经营事件 + 势力事件约 {0.5 * days:.1f} 件，'
          f'合计远超「2 小时遇到 3 种」的里程碑。')
    print('  注意：这是「今天有没有事」的频率，不含冷却去重；同一条至少隔 4 天，'
          '真实不同件数会低于上界。事件后果由 InnDirector.TryResolveInnEventOption 兑现。')
    print()


def simulate_night_section(trials=500, days=10, seed=20261319):
    """第 19 周：夜间期望收益。只给期望值，不做逐日模拟。

    夜间是玩家决策（去不去、偷哪家、造谁的谣），塞进固定轮会让第 9–17 周那张表
    全部作废。这里只回答一个问题：点数不够时「造谣还是偷菜」是不是真取舍，
    以及说书人/中级客栈多给的那一点到底值多少。
    """
    print("## 夜间竞争（第 19 周：行动点取舍与期望收益，不改变上面的经营表）")
    print()
    print("| 开局条件 | 点数/夜 | 每晚分配方案 | 10 夜期望（偷菜成功 / 压对手声誉） |")
    print("| :-- | --: | :-- | :-- |")

    base, rumor_base, step, hard_max, hard_min = 0.35, 0.45, 0.06, 0.75, 0.05
    player_rep, rival_rep = 50.0, 70.0
    diff = (rival_rep - player_rep) / 10.0

    skills = [("裸店（无说书人）", 0, 0, 1),
              ("雇说书人（未教）", 0, 0, 2),
              ("中级 + 轻功入门", 1, 1, 2)]
    rows = []
    for label, steal_lv, story_lv, points in skills:
        steal_chance = min(hard_max, max(hard_min, base + steal_lv * 0.10 - diff * step))
        rumor_chance = min(hard_max, max(hard_min, rumor_base + story_lv * 0.08))

        # 每晚分配：2 点可以「造谣 + 偷菜」都做；1 点必须二选一。
        # 1 点时两种极端都列出来 —— 新手要能偷到菜（周里程碑），
        # 不能因为表中「最优」写了造谣就把偷菜这条路从呈现上抹掉。
        if points == 1:
            variants = [("全部偷菜", days, 0), ("全部造谣", 0, days)]
        else:
            variants = [("造谣 + 偷菜", days, days)]
        plan = " / ".join(v[0] for v in variants)

        cells = []
        for variant, steal_nights, rumor_nights in variants:
            hits = []
            for t in range(trials):
                rng = random.Random(seed + t)
                hits.append(sum(1 for _ in range(steal_nights) if rng.random() < steal_chance))
            cells.append(f'{statistics.mean(hits):.1f} 偷 / −{rumor_nights * rumor_chance * 5.0:.0f} 声誉')
        print(f'| {label} | {points} | {plan} | {"; ".join(cells)} |')
    print()
    print('  行动点：裸店 1 点/夜，说书人在岗或中级客栈 2 点，两者都满足仍 2 点（不叠加）。'
          '第二点的价值是「造谣 + 偷菜可以同一夜都做」，不是把某一件事的成功率翻倍。')
    print('  失败不罚银两，只扣声誉 2–3 并让对手警觉一夜（次日偷同一家成功率减半）；'
          '警觉会压低连偷第二晚的期望，上表是「无警觉」的上界。')
    print('  副本菜售价 ×0.9、被点权重 ×0.8，占在售 5 道名额 —— '
          '偷来的菜不会比研发/独家菜更强，第 20 周的招牌菜仍有位置。')
    print()
    print('  收买（v1.1 方向二，12 两换对手 −6 声誉，必成、不反噬、不惹警觉）：'
          '与造谣的分工是「造谣免费赌脸、收买花现钱买确定性」。')
    print()
    print('| 对手（开局声誉 / 日涨） | 纯造谣打垮（无说书 / 满说书） | 纯收买打垮 | 打垮线 |')
    print('| :-- | :-- | :-- | :-- |')
    retire_at = 10.0
    for name, rep, growth in [("悦来客栈", 70.0, 1.2), ("醉仙楼", 55.0, 1.8), ("黑风栈", 40.0, 2.4)]:
        need = rep - retire_at
        def nights(net):
            return f'{need / net:.0f} 夜' if net > 0.05 else '打不动'
        rumor0 = nights(0.45 * 5.0 - growth)
        rumor2 = nights(0.61 * 5.0 - growth)
        bribe = need / (6.0 - growth)
        print(f'| {name}（{rep:.0f} / +{growth:.1f}） | {rumor0} / {rumor2} | 约 {bribe:.0f} 夜、花 {bribe * 12:.0f} 两 | 声誉 ≤{retire_at:.0f} 关门 |')
    print()
    print('  关门（声誉 ≤10）后不再涨、不再分客、夜里也不来；要打垮只能靠持续压，'
          '自然日涨会吃掉一部分战果 —— 纯造谣对老店几乎打不动，收买才是稳定收尾。')
    print()


def simulate_competition_section(trials=500, days=10):
    """第 20 周验收：招牌菜客流与被偷预警。不做逐日经济模拟——会推翻第 9-17 周的表。"""
    print("## 竞争与菜谱深化（第 20 周：两项量化验收，不改变上面的经营表）")
    print()
    print("| 菜单方案 | 在售菜均分 | 客流加成 |")
    print("| :-- | --: | --: |")

    # 与 InnDishRanking.Score 对齐：score = round(price/4) + 招牌3 + 时令2 - 副本2 + 火候级
    def score(price, bonus=0, mastery=0):
        return int(price / 4 + 0.5) + bonus + mastery

    def bonus(avg):
        return 2 if avg >= 7.0 else (1 if avg >= 4.5 else 0)

    plans = [
        ("开局三道家常（白粥/时蔬/阳春面）", [score(10), score(10), score(11)]),
        ("两家常 + 研发招牌（21两）", [score(10), score(10), score(21, bonus=3)]),
        ("招牌火候3级 + 时令羊肉汤 + 一道家常", [score(21, bonus=3, mastery=3), score(19, bonus=2), score(10)]),
    ]
    for label, scores in plans:
        avg = sum(scores) / len(scores)
        print(f"| {label} | {avg:.1f} | +{bonus(avg)} 位/天 |")
    print()
    print("  招牌 21 两 vs 偷来的花雕鸡 16 两：研发花的 60 两 + 酒肉各 2 份，换来售价高 5 两、"
          "出菜快 1.6 秒、被点权重 ×1.25（副本 ×0.8）。偷是省钱，研发是变强，两条路不重叠。")
    print()

    print("| 夜里情形 | 黑店摸店概率 | 10 夜至少一次 | 次日风闻预警 |")
    print("| :-- | --: | --: | :-- |")
    p = 0.35
    at_least_once = 1.0 - (1.0 - p) ** days
    print(f"| 不守夜（守成，40 声誉） | {p:.0%} | {at_least_once:.1%} | 必出 1 条（night_theft） |")
    p2 = min(1.0, p * 2.0)
    at_least_once2 = 1.0 - (1.0 - p2) ** days
    print(f"| 不守夜（拼命，≤25 声誉；夜袭 ×2） | {p2:.0%} | {at_least_once2:.1%} | 必出 1 条（night_theft） |")
    print(f"| 守夜（花 1 点） | 0% | 0% | 不出（没被偷就不惊动） |")
    print()
    print("  守夜的价值不是「提高成功率」，而是把另一条路完全关掉：花掉唯一一点，"
          "换今夜绝不被抄。两点玩家（说书在岗或中级）才能「造谣/偷菜 + 守夜」兼得。")
    print("  被偷只扣声誉 2-3 + 对手声誉 +1，不罚银两；次日预警走 RumorBook.MarkUnread，"
          "不会再静默扣。")
    print("  对手阶段（v1.1 方向三）：声誉 ≥80「扩张」基准份额 +2%；≤25「拼命」基准 +4%、夜袭 ×2；"
          "≤10「关门」不再分客也不来夜里。")
    print()


def simulate_story_section(trials=500, days=10):
    """第 21 周验收：开局剧本的声誉差带来的分客差，与包打听的情报节奏。不做逐日经济模拟。"""
    print("## 包打听与主线（第 21 周：剧本取舍与情报节奏，不改变上面的经营表）")
    print()
    print("| 开局剧本 | 开局银两 | 开局声誉 | 首日对街分走（基准70声誉对手） |")
    print("| :-- | --: | --: | --: |")

    # 对街份额 = clamp(6% + (对手声誉 - 玩家声誉)*0.4%, 2%, 40%)，与 InnRival 对齐
    def share(player_rep, rival_rep=70.0):
        return min(0.40, max(0.02, 0.06 + (rival_rep - player_rep) * 0.004))

    for label, silver, rep in [("破败路边店", 150, 45), ("繁华镇店", 90, 60)]:
        p = share(rep)
        flow = 8  # 开局基准客流（InnConfig guestsPerDayMin）
        print(f"| {label} | {silver} 两 | {rep} | {flow * p:.1f} 位（份额 {p:.1%}） |")
    print()
    print("  繁华镇店开局声誉高 15 点 → 对街少分走约 0.5 位/日，但少 60 两 —— "
          "省下的分客要很多天才抵得回 60 两家具钱，剧本不是「繁华更强」。")
    print()
    print("| 包打听 | 每早情报 | 旧风闻上限 | 第 4 章「收 3 份动向」达成 |")
    print("| :-- | :-- | --: | :-- |")
    print("| 没雇 | 只提示门口有 N 条闲话 | 1 条/日 | 不会达成（目标锁着） |")
    print("| 雇了 | 昨夜动向 + 今晨分客逐家点名 | 2 条/日 | 入职后第 3 个早上达成 |")
    print()
    print("  情报份数 nightIntelCount 随存档走：读档不清零，F8 重开才清。"
          "章节门仍只在 InnQuestLog.RefreshLocks 一处，扩到 5 章没加第二套锁。")
    print()


def simulate_taste_section(cfg, guests, trials=300, days=3):
    """v1.1 方向七验收：合口味的菜到底值多少。

    固定布局（8 间通铺 + 灶台 + 2 桌 2 椅 + 橱柜，不雇掌柜/说书人，只跑餐饮与房费），
    只换菜单：默认三道（只覆盖正派/朝廷）vs 五道全势力 vs 五道带白粥。
    """
    print()
    furniture = load_furniture()
    recipes = {r["id"]: r for r in load_recipes()}
    layout = [make_owned(furniture, "bed_01", 3) for _ in range(8)]
    layout += [make_owned(furniture, "screen_01", 5), make_owned(furniture, "weapon_rack_01", 3),
               make_owned(furniture, "stove_02", 3)]
    layout += [make_owned(furniture, "table_01", 2) for _ in range(2)]
    layout += [make_owned(furniture, "chair_01", 2) for _ in range(2)]
    layout += [make_owned(furniture, "cabinet_01", 2)]
    rooms = rooms_of(*[ROOM_NONE] * 8)

    plans = [
        ("A 默认三道（白粥·时蔬·阳春面）", ["Congee", "Greens", "Noodle"], None),
        ("B 五道全势力（时蔬·阳春面·红烧肉·醉鱼·花雕鸡）",
         ["Greens", "Noodle", "Pork", "DrunkenFish", "WineChicken"],
         {ING_MEAT: 10, ING_WINE: 10}),
        ("C 五道带白粥（白粥·时蔬·阳春面·红烧肉·花雕鸡）",
         ["Congee", "Greens", "Noodle", "Pork", "WineChicken"],
         {ING_MEAT: 10, ING_WINE: 10}),
    ]

    print("## 菜谱与客人（v1.1 方向七：合口味，不改变上面的经营表）")
    print()
    print(f"客人吃到自己势力偏爱的菜（Recipe.crowd == 客人势力）上桌：满意度 +{cfg['tasteMatchGain']:.0f}、"
          f"赏钱 +{cfg['tasteMatchTip']} 两；家常菜（白粥）不算任何人的合口味；没吃到只是没奖，不扣分。")
    print("点菜权重本来就把偏爱菜 ×3（更愿意点），这里量的是「真吃到嘴里」那一下的回报。")
    print()
    print("| 菜单打法 | 入住/日 | 合口味/日 | 赏钱/日 | 餐饮/日 | 净餐饮/日 | 日终满意度 | 口碑声誉/日 |")
    print("| :-- | :-- | :-- | :-- | :-- | :-- | :-- | :-- |")
    rows = []
    for label, ids, buy in plans:
        r = simulate_fixed(label, days, layout, rooms, cfg, guests, trials,
                           menu_ids=ids, recipes=recipes, daily_buy=buy)
        d = r["days"][-1]
        net = d["mealIncome"][0] - d["ingExpense"][0]
        rows.append((label, d))
        print(f'| {label} | {fmt(d["served"])} | {fmt(d["tasteMatched"])} | {fmt(d["tasteTips"])} | '
              f'{fmt(d["mealIncome"])} | {net:+.0f} 两 | {fmt(d["satisfaction"])} | {d["satRep"][0]:+.1f} |')
    print()
    a, b, c = [d for _, d in rows]
    net_a = a["mealIncome"][0] - a["ingExpense"][0]
    net_b = b["mealIncome"][0] - b["ingExpense"][0]
    print(f'  默认三道只覆盖正派/朝廷：合口味 {a["tasteMatched"][0]:.1f} 道/日、赏钱 {a["tasteTips"][0]:.1f} 两/日、'
          f'满意度 {a["satisfaction"][0]:.0f}；五道全势力：合口味 {b["tasteMatched"][0]:.1f} 道/日、'
          f'赏钱 {b["tasteTips"][0]:.1f} 两/日、满意度 {b["satisfaction"][0]:.0f}。')
    print(f'  多上三道势力菜换到约 +{b["tasteTips"][0] - a["tasteTips"][0]:.1f} 两/日、'
          f'满意度 +{b["satisfaction"][0] - a["satisfaction"][0]:.0f}，净餐饮仍在噪声内'
          f'（A {net_a:+.0f} vs B {net_b:+.0f} 两/日）—— 合口味是「菜单跟着客人走」的可见小回报，'
          f'不是新的最优解（口碑声誉/日 两档都是 0，没把满意度顶到 80）。')
    print(f'  白粥谁都能吃但不算任何人的合口味：C 与 B 的合口味次数相同'
          f'（{c["tasteMatched"][0]:.1f} vs {b["tasteMatched"][0]:.1f} 道/日），'
          f'加不加它只看你要不要那道便宜菜。')
    print()


if __name__ == "__main__":
    main()
