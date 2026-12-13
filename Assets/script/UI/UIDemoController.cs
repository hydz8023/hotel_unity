using UnityEngine;

/// <summary>
/// 开发期辅助：按键演示 HUD 刷新与日结面板开关。
/// 挂到场景中任意对象即可；正式经营逻辑接入后可移除此组件。
/// 快捷键：F1 HUD / F2 日结 / F3 打烊 / F4 来客 / F5 扩建 / F6 倍速 / F7 日志目录 / F8 重开一局 / F9 清空风闻已读 / L 委托 / G 领取委托奖励 / H 雇/解雇店小二 / Ctrl+Z 撤销 / Ctrl+Y 重做 / B 商店 / Y 账房 / N 伙计（雇人 + 武功词条） / I 图鉴与成就
/// </summary>
public class UIDemoController : MonoBehaviour
{
    [Header("演示数据")]
    [Tooltip("仅在场景没有 PlayerWallet 时作为兜底显示值")]
    public int demoSilver = 120;
    public float demoSatisfaction = 75f;
    public int demoDay = 1;
    public int demoIncome = 80;
    public int demoExpense = 30;

    private void Update()
    {
        if (UIManager.Instance == null)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.F1))
        {
            // 有真实钱包时以钱包为准，避免演示值覆盖 HUD 显示
            int silver = PlayerWallet.Instance != null ? PlayerWallet.Instance.Silver : demoSilver;
            UIManager.Instance.Refresh<HUDPanel>(silver, demoSatisfaction);
        }

        if (Input.GetKeyDown(KeyCode.F2))
        {
            UIManager.ShowPanel<DailyReportPanel>(demoDay, demoIncome, demoExpense, demoSatisfaction);
        }

        if (Input.GetKeyDown(KeyCode.B))
        {
            // 主界面/商店已打开时不再响应，避免叠层
            if (UIManager.Instance.IsOpen<MainScreenPanel>() || UIManager.Instance.IsOpen<ShopPanel>())
            {
                return;
            }

            UIManager.ShowPanel<ShopPanel>();
        }

        // F3：立刻打烊出日结（调试）
        if (Input.GetKeyDown(KeyCode.F3) && InnDirector.Instance != null)
        {
            InnDirector.Instance.EndDayNow();
        }

        // F4：立刻来一位客人（调试）
        if (Input.GetKeyDown(KeyCode.F4) && InnDirector.Instance != null)
        {
            InnDirector.Instance.SpawnGuestNow();
        }

        // F5：扩建一次（调试，等价于点 HUD 的扩建按钮）
        if (Input.GetKeyDown(KeyCode.F5) && InnExpansion.Instance != null)
        {
            if (InnExpansion.Instance.TryExpand(out string message))
            {
                UIToast.Show(message);
            }
            else
            {
                UIToast.ShowWarning(message);
            }
        }

        // F6：切换时间倍速（playtest 不用等满 5–8 分钟一天）
        if (Input.GetKeyDown(KeyCode.F6) && InnDirector.Instance != null)
        {
            float next = InnDirector.Instance.TimeScale < 1.5f ? 2f
                       : InnDirector.Instance.TimeScale < 3f ? 4f
                       : 1f;

            InnDirector.Instance.TimeScale = next;
            UIToast.Show(next <= 1f ? "时间倍速 ×1（正常）" : $"时间倍速 ×{next:0}");
        }

        // F7：打开 playtest 日志目录
        if (Input.GetKeyDown(KeyCode.F7))
        {
            InnPlaytestLog.OpenFolder();
            UIToast.Show(InnPlaytestLog.HasLog
                ? $"日志已就绪：{InnPlaytestLog.FilePath}"
                : "日志目录已打开；跑完一天才会产生记录");
        }

        // F8：重开一局（清家具、银两归位、回到第 1 天）
        if (Input.GetKeyDown(KeyCode.F8) && InnDirector.Instance != null)
        {
            InnDirector.Instance.RestartSession();
        }

        // F9 清空风闻已读：调文案或验证「第一次听老乞丐说话」时不用去清注册表
        if (Input.GetKeyDown(KeyCode.F9))
        {
            RumorBook.ResetRead();
            UIToast.Show($"风闻已读已清空：{RumorBook.UnreadCount} 条未读");
        }

        // F10 夜间面板（调试）：正常流程是日结关闭后自动弹，字母键全占满了，这里留个手动入口
        if (Input.GetKeyDown(KeyCode.F10) && InnDirector.Instance != null)
        {
            InnDirector.Instance.OpenNightPanel();
        }

        // L：委托面板（Popup，暂停玩法；再按一次合上）。不用 Q —— Q 是相机左旋
        if (Input.GetKeyDown(KeyCode.L))
        {
            if (UIManager.Instance.IsOpen<QuestPanel>())
            {
                UIManager.Instance.Close("Quest");
            }
            else if (!UIManager.Instance.IsOpen<MainScreenPanel>() && !UIManager.Instance.IsOpen<ShopPanel>())
            {
                UIManager.ShowPanel<QuestPanel>();
            }
        }

        // Y：账房（等级 + 钱庄）。Ctrl+Y 是重做，必须让开 —— 否则玩家按一下重做就弹面板
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (Input.GetKeyDown(KeyCode.Y) && !ctrl)
        {
            if (UIManager.Instance.IsOpen<LedgerPanel>())
            {
                UIManager.Instance.Close("Ledger");
            }
            else if (!UIManager.Instance.IsOpen<MainScreenPanel>() && !UIManager.Instance.IsOpen<ShopPanel>())
            {
                UIManager.ShowPanel<LedgerPanel>();
            }
        }

        // V：对街情报（第 16 周）。R 被家具旋转占了，取「View rivals」。
        // 只读面板，开关方式和账房 / 伙计一致
        if (Input.GetKeyDown(KeyCode.V))
        {
            if (UIManager.Instance.IsOpen<RivalPanel>())
            {
                UIManager.Instance.Close("Rival");
            }
            else if (!UIManager.Instance.IsOpen<MainScreenPanel>() && !UIManager.Instance.IsOpen<ShopPanel>())
            {
                UIManager.ShowPanel<RivalPanel>();
            }
        }

        // I：图鉴与成就（第 18 周）。取「Information / Illustrated」，和 V 一样是只读面板
        if (Input.GetKeyDown(KeyCode.I))
        {
            if (UIManager.Instance.IsOpen<CodexPanel>())
            {
                UIManager.Instance.Close("Codex");
            }
            else if (!UIManager.Instance.IsOpen<MainScreenPanel>() && !UIManager.Instance.IsOpen<ShopPanel>())
            {
                UIManager.ShowPanel<CodexPanel>();
            }
        }

        // N：伙计（雇人 + 武功词条，第 15 周）。字母键盘上还没被占的位置不多，
        // N 取「人」的读音，和 H/C/P 三个单键雇人并列
        if (Input.GetKeyDown(KeyCode.N))
        {
            if (UIManager.Instance.IsOpen<StaffPanel>())
            {
                UIManager.Instance.Close("Staff");
            }
            else if (!UIManager.Instance.IsOpen<MainScreenPanel>() && !UIManager.Instance.IsOpen<ShopPanel>())
            {
                UIManager.ShowPanel<StaffPanel>();
            }
        }
    }
}
