using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 委托面板：一屏看完 5 条委托的进度、奖励，以及和「对街」的声誉形势。
/// 生成器模式：字段绑定位于 <see cref="QuestPanelBase"/>，此处只做取数与刷新。
///
/// 内容全部由 <see cref="InnQuestBoard.BuildPanelText"/> 拼好（带 rich text 配色），
/// 面板只负责把它们放进一个 Text —— 这样改文案不用碰预制体，排版也不会因为行数变化而崩。
/// </summary>
public class QuestPanel : QuestPanelBase
{
    private void Awake()
    {
        if (titleText == null)
            titleText = FindRecursive(transform, "txt_title")?.GetComponent<Text>();
        if (bodyText == null)
            bodyText = FindRecursive(transform, "txt_body")?.GetComponent<Text>();
        if (closeButton == null)
            closeButton = FindRecursive(transform, "btn_close")?.GetComponent<Button>();

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    public override void OnShow(object param)
    {
        RefreshText();
    }

    public override void OnRefresh(object param)
    {
        RefreshText();
    }

    private void Update()
    {
        // 面板打开时玩法是暂停的，进度不会变；这里只兜「面板开着时领奖/切会话」的极端情况。
        // 0.5s 一次，字符串拼接开销可忽略。
        if (Time.frameCount % 30 == 0)
        {
            RefreshText();
        }
    }

    private void RefreshText()
    {
        if (titleText != null)
        {
            titleText.text = "客栈委托";
        }

        if (bodyText == null)
        {
            return;
        }

        InnQuestBoard board = InnQuestBoard.Instance;
        bodyText.text = board != null
            ? board.BuildPanelText()
            : "委托板未就绪（场景里缺少 InnDirector？）";

        // 第 22 周：引导提示在这里可回看 —— toast 会消失，任务面板不会
        if (InnTutorialBoard.Instance != null)
        {
            string guide = InnTutorialBoard.Finished
                ? InnOnboardingCatalog.FollowUpHint
                : InnOnboardingCatalog.Get(InnTutorialBoard.LastStep).hint;
            bodyText.text += $"\n\n<color=#E8C77A>【新手引导】</color>\n{guide}";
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
