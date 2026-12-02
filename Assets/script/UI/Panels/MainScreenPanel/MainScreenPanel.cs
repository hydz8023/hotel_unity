using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面：启动时展示，点击「开始经营」关闭自身并打开 HUD 进入游戏。
/// 生成器模式：字段绑定位于 MainScreenPanelBase，此处仅承载业务逻辑。
/// </summary>
public class MainScreenPanel : MainScreenPanelBase
{
    private bool enteringGame;

    private void Awake()
    {
        // 兜底：prefab 字段未绑定时按节点名查找，避免重新生成 prefab 后丢引用
        if (button == null)
            button = FindRecursive(transform, "btn_Button")?.GetComponent<Button>();
    }

    public override void OnShow(object param)
    {
        enteringGame = false;

        if (button != null)
        {
            button.onClick.RemoveListener(OnStartClicked);
            button.onClick.AddListener(OnStartClicked);
        }
    }

    public override void OnClose()
    {
        if (button != null)
            button.onClick.RemoveListener(OnStartClicked);

        enteringGame = false;
    }

    private void OnStartClicked()
    {
        if (enteringGame)
        {
            return;
        }

        enteringGame = true;

        if (UIManager.Instance != null)
        {
            UIManager.Instance.EnterGame();
        }
        else
        {
            RequestClose();
        }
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
