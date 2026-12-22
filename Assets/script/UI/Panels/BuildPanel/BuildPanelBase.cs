using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 由代码生成器生成（字段名与 `btn_`/`txt_`/`tra_`/`scroll_` 前缀规则一致，
/// 之后在 Project 视图选中 BuildPanel.prefab 右键「生成UIPanel代码」会刷出同样的字段）。
/// 对应预制体：BuildPanel.prefab
/// </summary>
public abstract class BuildPanelBase : UIPanelBase
{
    [SerializeField] protected Button backButton;
    [SerializeField] protected Button closeButton;
    [SerializeField] protected Button itemButton;
    [SerializeField] protected ScrollRect itemsScrollRect;
    [SerializeField] protected Text itemTitleText;
    [SerializeField] protected Text messageText;
    [SerializeField] protected Text moneyText;
    [SerializeField] protected Text titleText;
    [SerializeField] protected Button typeButton;
    [SerializeField] protected RectTransform typeGridRectTransform;
    [SerializeField] protected Text typeHintText;
    [SerializeField] protected RectTransform typeStepRectTransform;
    [SerializeField] protected RectTransform itemStepRectTransform;
}
