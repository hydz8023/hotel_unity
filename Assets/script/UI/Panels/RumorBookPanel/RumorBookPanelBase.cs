using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 由代码生成器自动生成（首版手写，字段名与 `btn_`/`txt_` 前缀规则一致，
/// 之后在 Project 视图选中 RumorBookPanel.prefab 右键「生成UIPanel代码」会刷出同样的字段）。
/// 对应预制体：RumorBookPanel.prefab
/// </summary>
public abstract class RumorBookPanelBase : UIPanelBase
{
    [SerializeField] protected Button closeButton;
    [SerializeField] protected Button nextButton;
    [SerializeField] protected Button prevButton;
    [SerializeField] protected Text pageText;
    [SerializeField] protected Text titleText;
    [SerializeField] protected Text bodyText;
    [SerializeField] protected Text unreadText;
}
