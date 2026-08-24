using UnityEngine;

/// <summary>
/// 所有 UI 面板 Prefab 根节点脚本基类。
/// </summary>
public abstract class UIPanelBase : MonoBehaviour
{
    public string PanelId { get; private set; }

    internal void BindPanelId(string panelId)
    {
        PanelId = panelId;
    }

    public virtual void OnShow(object param) { }

    public virtual void OnClose() { }

    public virtual void OnRefresh(object param) { }

    /// <summary>
    /// 从 object[] 参数中按索引安全取值（越界或类型不符时返回 fallback）。
    /// </summary>
    protected static T Arg<T>(object[] args, int index, T fallback = default)
    {
        return index < args.Length && args[index] is T value ? value : fallback;
    }

    protected void RequestClose()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.Close(PanelId);
        }
    }
}
