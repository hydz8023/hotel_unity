using System.Collections.Generic;

/// <summary>
/// 一条布局操作记录：操作前后的两份快照 + 这次操作带来的银两变化。
/// <para>
/// 为什么记快照而不是记「命令」：布局只是「一串家具 id + 位置 + 朝向」，满配也就二十几件，
/// 拍两份快照比实现 移动/旋转/删除/购买 各自的逆操作要可靠得多 ——
/// 命令式撤销最典型的 bug 就是「逆操作和正操作没对齐」，快照法根本不存在这个问题。
/// </para>
/// <para>
/// silverDelta 记的是「应用 after 时钱包的变化」，购买是负数（扣钱）。
/// 撤销时按 -silverDelta 退钱，重做时按 silverDelta 再扣一次 ——
/// 不直接存「钱包当时是多少」，否则中途的营业收会被撤销一起抹掉。
/// </para>
/// </summary>
public sealed class LayoutHistoryEntry
{
    public List<PlacedFurniture> before;
    public List<PlacedFurniture> after;
    public int silverDelta;
    public string label;
}

/// <summary>
/// 布局撤销/重做栈。纯 C#，不依赖场景，可直接断言（见 Assets/Editor/InnFurnitureSelfTest.cs）。
/// </summary>
public sealed class LayoutHistory
{
    /// <summary>最多记多少步。布局操作很密（一次拖放一条），栈太深只会占内存不增加体感。</summary>
    public const int MaxEntries = 30;

    private readonly List<LayoutHistoryEntry> undoStack = new List<LayoutHistoryEntry>();
    private readonly List<LayoutHistoryEntry> redoStack = new List<LayoutHistoryEntry>();

    public int UndoCount => undoStack.Count;
    public int RedoCount => redoStack.Count;
    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;

    /// <summary>栈顶的撤销项（只看不取），调用方用它先判断「重做要扣的钱够不够」。</summary>
    public LayoutHistoryEntry PeekUndo => undoStack.Count > 0 ? undoStack[undoStack.Count - 1] : null;

    /// <summary>栈顶的重做项（只看不取）。</summary>
    public LayoutHistoryEntry PeekRedo => redoStack.Count > 0 ? redoStack[redoStack.Count - 1] : null;

    /// <summary>
    /// 记一步。before/after 完全一致且没有银两变化时直接丢弃 ——
    /// 否则「点一下没挪动」也会占掉一步，玩家连按 Ctrl+Z 会觉得撤销没反应。
    /// </summary>
    public void Push(List<PlacedFurniture> before, List<PlacedFurniture> after, int silverDelta, string label)
    {
        if (SameLayout(before, after) && silverDelta == 0)
        {
            return;
        }

        undoStack.Add(new LayoutHistoryEntry
        {
            before = Clone(before),
            after = Clone(after),
            silverDelta = silverDelta,
            label = label
        });

        // 新操作让「重做」失效：这是所有编辑器撤销栈的共同语义
        redoStack.Clear();

        if (undoStack.Count > MaxEntries)
        {
            undoStack.RemoveAt(0);
        }
    }

    /// <summary>取一步撤销。取不到返回 false（不动任何状态）。</summary>
    public bool TryUndo(out LayoutHistoryEntry entry)
    {
        if (undoStack.Count == 0)
        {
            entry = null;
            return false;
        }

        entry = undoStack[undoStack.Count - 1];
        undoStack.RemoveAt(undoStack.Count - 1);
        redoStack.Add(entry);
        return true;
    }

    /// <summary>取一步重做。</summary>
    public bool TryRedo(out LayoutHistoryEntry entry)
    {
        if (redoStack.Count == 0)
        {
            entry = null;
            return false;
        }

        entry = redoStack[redoStack.Count - 1];
        redoStack.RemoveAt(redoStack.Count - 1);
        undoStack.Add(entry);
        return true;
    }

    /// <summary>清空（重开一局、读档时用）。</summary>
    public void Clear()
    {
        undoStack.Clear();
        redoStack.Clear();
    }

    public static List<PlacedFurniture> Clone(List<PlacedFurniture> source)
    {
        List<PlacedFurniture> copy = new List<PlacedFurniture>();
        if (source == null)
        {
            return copy;
        }

        for (int i = 0; i < source.Count; i++)
        {
            PlacedFurniture item = source[i];
            if (item == null)
            {
                continue;
            }

            copy.Add(new PlacedFurniture(item.furnitureId, item.GetPosition(), item.rotationY, item.zone));
        }

        return copy;
    }

    /// <summary>
    /// 两份快照是否等价。位置用容差比较：家具位置来自射线吸附，理论上落在格点上，
    /// 但浮点往返（world → 存档 → world）可能差最后一位，严格相等会把同一个位置判成变化。
    /// </summary>
    public static bool SameLayout(List<PlacedFurniture> a, List<PlacedFurniture> b)
    {
        int countA = a != null ? a.Count : 0;
        int countB = b != null ? b.Count : 0;
        if (countA != countB)
        {
            return false;
        }

        for (int i = 0; i < countA; i++)
        {
            PlacedFurniture x = a[i];
            PlacedFurniture y = b[i];
            if (x == null || y == null)
            {
                if (x != y)
                {
                    return false;
                }

                continue;
            }

            if (x.furnitureId != y.furnitureId)
            {
                return false;
            }

            if (System.Math.Abs(x.x - y.x) > 0.001f
                || System.Math.Abs(x.y - y.y) > 0.001f
                || System.Math.Abs(x.z - y.z) > 0.001f
                || System.Math.Abs(x.rotationY - y.rotationY) > 0.01f
                || x.zone != y.zone)
            {
                return false;
            }
        }

        return true;
    }
}
