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
        }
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
