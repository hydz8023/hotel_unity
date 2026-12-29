using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 门口的老乞丐：点他开风闻簿（v0.3 第 6 周）。
/// 场景里放一个空物体挂本脚本即可 —— 身体、碰撞体、头顶气泡全部运行时自建，
/// 和 `Guest` 一样用占位几何，省掉美术资源之前的空窗期。
///
/// 位置：`GridSystem` 就绪后按入口格向外算一次，之后不再动。乞丐是常驻 NPC，
/// 不进日循环、不参与客流，也不占床位。
/// </summary>
public class RumorBeggar : MonoBehaviour
{
    [Header("场景引用（留空自动查找）")]
    [SerializeField] private GridSystem gridSystem;

    [Tooltip("相对入口格中心的偏移（世界单位）。默认朝网格外，避免站在可摆家具的格子上挡射线")]
    [SerializeField] private Vector3 offsetFromEntry = new Vector3(-1.9f, 0f, -0.4f);

    [Tooltip("头顶气泡相对脚底的偏移")]
    [SerializeField] private float bubbleHeight = 1.35f;

    private const float BubbleRefreshInterval = 0.5f;

    private static readonly Color UnreadColor = new Color(1f, 0.78f, 0.38f);
    private static readonly Color AllReadColor = new Color(0.76f, 0.79f, 0.84f);

    private GuestBubble bubble;
    private BoxCollider clickCollider;
    private float visualHeight = 1.7f;
    private float nextBubbleRefresh;
    private int shownUnread = int.MinValue;
    private string shownLine = string.Empty;

    private void Start()
    {
        if (gridSystem == null)
        {
            gridSystem = InnZoneManager.ResolveHallGrid();
        }

        PlaceAtEntrance();
        BuildVisual();
        BuildCollider();
        BuildBubble();
    }

    private void Update()
    {
        if (Time.time >= nextBubbleRefresh)
        {
            nextBubbleRefresh = Time.time + BubbleRefreshInterval;
            RefreshBubble();
        }

        HandleClick();
    }

    /// <summary>入口格向外偏一格半，避开客人进门的那条线，也不占可摆家具的格子。</summary>
    private void PlaceAtEntrance()
    {
        Vector3 entry = gridSystem != null ? gridSystem.EntryWorldPosition : Vector3.zero;
        transform.position = entry + offsetFromEntry;
        // 面向画面（相机在 -X/-Z 侧），让玩家看清乞丐造型
        transform.rotation = Quaternion.LookRotation(new Vector3(-0.64f, 0f, -0.77f).normalized, Vector3.up);
    }

    private void BuildVisual()
    {
        // 老乞丐用真实人物模型（char_guest_beggar：灰破衣、竹杖、破碗），不再压扁胶囊
        GameObject model = CharacterVisuals.Attach(transform, CharacterVisuals.GuestModelId("beggar"), "Model");
        if (model != null)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }

                visualHeight = Mathf.Max(1.2f, bounds.max.y - transform.position.y);
            }
        }
    }

    private void BuildCollider()
    {
        clickCollider = GetComponent<BoxCollider>();
        if (clickCollider == null)
        {
            clickCollider = gameObject.AddComponent<BoxCollider>();
        }

        // 只把身子圈进来：头顶气泡不该有点击判定（气泡自己也没 Collider）
        clickCollider.center = new Vector3(0f, visualHeight * 0.5f, 0f);
        clickCollider.size = new Vector3(0.7f, visualHeight, 0.7f);
        clickCollider.isTrigger = false;
    }

    private void BuildBubble()
    {
        bubble = GuestBubble.Create(transform, Mathf.Max(bubbleHeight, visualHeight + 0.28f));
        bubble.SetHeadlineColor(new Color(0.85f, 0.78f, 0.62f));
        RefreshBubble();
    }

    private void RefreshBubble()
    {
        if (bubble == null)
        {
            return;
        }

        int unread = RumorBook.UnreadCount;

        // 台词只在未读数变化时重挑一次：这个方法每 0.5 秒跑一次，
        // 每次都随机的话气泡里的字会一直闪，比固定一句更糟
        if (unread != shownUnread)
        {
            shownUnread = unread;
            shownLine = InnDialogue.BeggarLine(unread);
        }

        // 未读条数必须留在句子里：那是玩家"该去问一句"的唯一提示，不能为了语气把它省掉
        bubble.SetContent("老乞丐", shownLine, unread > 0 ? UnreadColor : AllReadColor);
    }

    private void HandleClick()
    {
        if (!Input.GetMouseButtonDown(0) || !GameInputGate.AllowsWorldInput)
        {
            return;
        }

        // 点在 HUD 上不算点乞丐
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider == null)
        {
            return;
        }

        // 只认自己的碰撞体：别的家具被点中时这里什么都不做，交给 FurniturePlacer
        if (hit.collider != clickCollider && !hit.collider.transform.IsChildOf(transform))
        {
            return;
        }

        OpenBook();
    }

    private void OpenBook()
    {
        if (UIManager.Instance == null)
        {
            UIToast.ShowWarning("风闻簿未就绪（场景缺少 UIManager）");
            return;
        }

        UIManager.ShowPanel<RumorBookPanel>();
    }

    private void OnDestroy()
    {
        if (bubble != null)
        {
            bubble.Dispose();
            bubble = null;
        }
    }
}
