using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 每日结算面板 —— 显示当日收支与满意度。
/// 生成器模式：字段绑定位于 DailyReportPanelBase，此处仅承载业务逻辑。
/// </summary>
public class DailyReportPanel : DailyReportPanelBase
{
    private void Awake()
    {
        if (titleText == null)
            titleText = FindRecursive(transform, "TitleText")?.GetComponent<Text>();
        if (incomeText == null)
            incomeText = FindRecursive(transform, "IncomeText")?.GetComponent<Text>();
        if (expenseText == null)
            expenseText = FindRecursive(transform, "ExpenseText")?.GetComponent<Text>();
        if (profitText == null)
            profitText = FindRecursive(transform, "ProfitText")?.GetComponent<Text>();
        if (satisfactionText == null)
            satisfactionText = FindRecursive(transform, "SatisfactionText")?.GetComponent<Text>();
        if (lossText == null)
            lossText = FindRecursive(transform, "LossText")?.GetComponent<Text>();
        if (closeButton == null)
            closeButton = FindRecursive(transform, "CloseButton")?.GetComponent<Button>();

        if (closeButton != null)
            closeButton.onClick.AddListener(OnCloseClicked);
    }

    public override void OnRefresh(object param)
    {
        if (param is object[] args)
        {
            int income = Arg<int>(args, 1);
            int expense = Arg<int>(args, 2);

            if (titleText != null)
                titleText.text = $"第 {Arg<int>(args, 0)} 日结算";
            if (incomeText != null)
                incomeText.text = $"收入：{income}";
            if (expenseText != null)
                expenseText.text = $"支出：{expense}";
            if (profitText != null)
                profitText.text = $"盈亏：{income - expense}";
            if (satisfactionText != null)
                satisfactionText.text = $"满意度：{Arg<float>(args, 3):F1}";

            ApplyLossText(args);
        }
    }

    /// <summary>
    /// 显示当日流失明细与对街形势。参数约定：args[4]=丢客归因（分号分隔），args[5..7]=到店/入住/流失人数，
    /// args[8]=对街形势与委托进度（由 InnDirector.BuildRivalLine 拼好）。
    /// 只传前四个参数（旧的调试调用）时隐藏这一行，不显示误导性的「无人到店」。
    /// </summary>
    private void ApplyLossText(object[] args)
    {
        if (lossText == null)
            return;

        if (args.Length <= 4)
        {
            lossText.text = string.Empty;
            return;
        }

        int guests = Arg<int>(args, 5);
        int served = Arg<int>(args, 6);
        int lost = Arg<int>(args, 7);
        string breakdown = Arg<string>(args, 4);

        string body;
        if (lost <= 0)
        {
            body = guests > 0
                ? $"今日到店 {guests} 人 · 入住 {served} 人\n无人流失"
                : "今日无人到店";
        }
        else
        {
            string detail = string.IsNullOrEmpty(breakdown) || breakdown == "none"
                ? "流失原因未记录"
                : breakdown.Replace(";", "\n").Replace(":", "：");
            body = $"今日到店 {guests} · 入住 {served} · 流失 {lost}\n{detail}";
        }

        // 对街形势（声誉/分流/委托）单独一段，和流失明细用空行隔开，避免两件事糊在一起
        string extra = args.Length > 8 ? Arg<string>(args, 8) : null;
        lossText.text = string.IsNullOrEmpty(extra) ? body : $"{body}\n\n{extra}";
    }

    private void OnCloseClicked()
    {
        RequestClose();
    }

    private static Transform FindRecursive(Transform root, string name)
    {
        if (root.name == name)
            return root;

        foreach (Transform child in root)
        {
            Transform found = FindRecursive(child, name);
            if (found != null)
                return found;
        }

        return null;
    }
}
