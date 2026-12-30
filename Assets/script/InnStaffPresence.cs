using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 员工场景实体管理器（自举，场景里不用手工挂）：
/// 给厨子 / 掌柜 / 说书人 / 护院各建一个 <see cref="InnStaffActor"/>，每 0.5 秒按当前家具重算站位，
/// 每帧按 <see cref="InnDirector.IsStaffOnDuty"/> 显隐。跑堂有自己的移动逻辑（InnWaiter），不归这里管。
///
/// 只做表现：不改雇佣状态、不扣钱、不参与经营判定。大堂 + 后院同屏永显，
/// 这四岗都只站大堂或后院，所以不需要按当前分区隐藏。
/// 骨骼动作：厨子有活 Cook / 闲 Idle；掌柜定时播一轮 PourTea 倒茶；说书人、护院 Idle。
/// </summary>
public class InnStaffPresence : MonoBehaviour
{
    private const float StationRefreshSeconds = 0.5f;

    /// <summary>掌柜闲时斟茶：每 14 秒里前 2.4 秒播 PourTea（动作本身 1.6s 一个循环 ≈ 一轮半），其余 Idle。</summary>
    private const float StewardTeaPeriod = 14f;
    private const float StewardTeaSeconds = 2.4f;

    public static InnStaffPresence Instance { get; private set; }

    private static readonly InnStaffRole[] Roles =
    {
        InnStaffRole.Cook,
        InnStaffRole.Steward,
        InnStaffRole.Storyteller,
        InnStaffRole.Guard,
    };

    private class StaffSlot
    {
        public InnStaffRole role;
        public InnStaffActor actor;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public float seed;
    }

    private readonly List<StaffSlot> slots = new List<StaffSlot>();
    private float nextStationRefresh;
    private bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject go = new GameObject("InnStaffPresence");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<InnStaffPresence>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureBuilt();
    }

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }

        built = true;
        for (int i = 0; i < Roles.Length; i++)
        {
            InnStaffRole role = Roles[i];
            GameObject go = new GameObject("Staff_" + role);
            go.transform.SetParent(transform, false);
            go.layer = 2;
            InnStaffActor actor = go.AddComponent<InnStaffActor>();
            actor.Configure(role);
            actor.SetVisible(false);
            slots.Add(new StaffSlot
            {
                role = role,
                actor = actor,
                seed = i * 1.37f,
            });
        }
    }

    private void Update()
    {
        EnsureBuilt();
        InnDirector director = InnDirector.Instance;
        if (director == null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                slots[i].actor.SetVisible(false);
            }

            return;
        }

        if (Time.time >= nextStationRefresh)
        {
            nextStationRefresh = Time.time + StationRefreshSeconds;
            RefreshStations(director);
        }

        float now = Time.time;
        for (int i = 0; i < slots.Count; i++)
        {
            StaffSlot slot = slots[i];
            bool onDuty = director.IsStaffOnDuty(slot.role);
            slot.actor.SetVisible(onDuty);
            if (!onDuty)
            {
                continue;
            }

            slot.actor.SetStation(slot.position, slot.rotation);

            float frequency;
            float amplitude;
            if (slot.role == InnStaffRole.Cook)
            {
                bool busy = director.Kitchen != null && !director.Kitchen.IsEmpty;
                // 有骨骼动画的厨子忙时播「颠勺」Cook，闲着回 Idle；下面 freq/amplitude 只给胶囊占位兜底
                slot.actor.SetAction(busy ? CharacterAction.Cook : CharacterAction.Idle);
                frequency = busy ? 7.5f : 1.6f;
                amplitude = busy ? 0.025f : 0.008f;
            }
            else if (slot.role == InnStaffRole.Steward)
            {
                // 掌柜在柜台后闲时倒茶待客（骨骼动画 PourTea，按 seed 错开相位）；下面 freq/amplitude 只给胶囊占位兜底
                float phase = Mathf.Repeat(now + slot.seed * 3.1f, StewardTeaPeriod);
                bool pouring = phase < StewardTeaSeconds;
                slot.actor.SetAction(pouring ? CharacterAction.PourTea : CharacterAction.Idle);
                frequency = pouring ? 2.0f : 1.6f;
                amplitude = pouring ? 0.012f : 0.008f;
            }
            else if (slot.role == InnStaffRole.Storyteller)
            {
                bool performing = director.StorytellerPerforming;
                frequency = performing ? 2.6f : 1.6f;
                amplitude = performing ? 0.022f : 0.008f;
            }
            else
            {
                frequency = 1.6f;
                amplitude = 0.008f;
            }

            slot.actor.Animate(now + slot.seed, frequency, amplitude);
        }
    }

    private void RefreshStations(InnDirector director)
    {
        GridSystem hall = director.Grid;
        GridSystem courtyard = director.ResolveZoneGrid(InnZoneId.Courtyard);
        FurniturePlacer placer = FindObjectOfType<FurniturePlacer>();
        for (int i = 0; i < slots.Count; i++)
        {
            StaffSlot slot = slots[i];
            InnStaffStations.Station station = InnStaffStations.Resolve(slot.role, hall, courtyard, placer);
            slot.position = station.position;
            slot.rotation = station.rotation;
        }
    }
}
