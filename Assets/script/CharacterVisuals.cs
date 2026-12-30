using UnityEngine;

/// <summary>
/// 人物视觉资源的唯一入口：客人 / 员工场景实体都从这里拿模型（Blender 生成的 FBX）。
/// 模型 id 约定：
/// - 客人：char_guest_&lt;guestTypeId&gt;（8 类：traveler/scholar/swordsman/merchant/official/escort/beggar/spy）
/// - 员工：char_staff_&lt;role&gt;（waiter/cook/steward/storyteller/guard）
/// - 工人：char_worker
/// 模型按目录（CharacterModelCatalog）取；目录缺件时退回胶囊占位，不让画面空。
/// </summary>
public static class CharacterVisuals
{
    public const string GuestPrefix = "char_guest_";
    public const string StaffPrefix = "char_staff_";
    public const string WorkerId = "char_worker";

    /// <summary>客人模型 id：传 GuestData.guestTypeId（如 scholar）。空串返回 null。</summary>
    public static string GuestModelId(string guestTypeId)
    {
        if (string.IsNullOrEmpty(guestTypeId))
        {
            return null;
        }

        return GuestPrefix + guestTypeId;
    }

    /// <summary>员工岗位模型 id（InnStaffRole → char_staff_&lt;role&gt;）。</summary>
    public static string StaffModelId(InnStaffRole role)
    {
        switch (role)
        {
            case InnStaffRole.Waiter: return StaffPrefix + "waiter";
            case InnStaffRole.Cook: return StaffPrefix + "cook";
            case InnStaffRole.Steward: return StaffPrefix + "steward";
            case InnStaffRole.Storyteller: return StaffPrefix + "storyteller";
            case InnStaffRole.Guard: return StaffPrefix + "guard";
            default: return null;
        }
    }

    public static GameObject FindModel(string modelId)
    {
        if (string.IsNullOrEmpty(modelId))
        {
            return null;
        }

        CharacterModelCatalog catalog = CharacterModelCatalog.Load();
        return catalog != null ? catalog.Find(modelId) : null;
    }

    public static bool HasModel(string modelId)
    {
        return FindModel(modelId) != null;
    }

    /// <summary>
    /// 在 parent 下挂一份人物视觉（子物体名 childName，默认 Model）。
    /// 有模型用 FBX（实例化原资产，材质随资产走），没有就退回胶囊占位；
    /// 统一清零本地位置/旋转/缩放、清掉碰撞体、整棵子树设到 parent 所在层（客人/员工都在 Ignore Raycast 层）。
    /// </summary>
    public static GameObject Attach(Transform parent, string modelId, string childName = "Model", bool allowFallback = true)
    {
        if (parent == null)
        {
            return null;
        }

        GameObject visual = null;
        GameObject prefab = FindModel(modelId);
        if (prefab != null)
        {
            visual = Object.Instantiate(prefab, parent, false);
            visual.name = childName;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            StripColliders(visual);
            // 骨骼动画：挂 Animator + 共享 controller（Walk / Idle），由 CharacterAnim 按 Speed 切换
            CharacterAnim anim = visual.GetComponent<CharacterAnim>();
            if (anim == null)
            {
                anim = visual.AddComponent<CharacterAnim>();
            }

            anim.Ensure();
        }
        else if (allowFallback)
        {
            visual = BuildFallback(parent, childName);
        }

        if (visual != null)
        {
            SetLayerRecursive(visual, parent.gameObject.layer);
        }

        return visual;
    }

    public static void SetLayerRecursive(GameObject go, int layer)
    {
        if (go == null)
        {
            return;
        }

        go.layer = layer;
        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }
    }

    private static void StripColliders(GameObject go)
    {
        Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] == null)
            {
                continue;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(colliders[i]);
            }
            else
            {
                Object.DestroyImmediate(colliders[i]);
            }
        }
    }

    /// <summary>缺模型时的兜底占位：一个胶囊（约 1.7 m 高），保证画面不空。</summary>
    private static GameObject BuildFallback(Transform parent, string childName)
    {
        GameObject root = new GameObject(childName);
        root.transform.SetParent(parent, false);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "FallbackBody";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(0.34f, 0.5f, 0.34f);
        body.transform.localPosition = new Vector3(0f, 0.86f, 0f);

        Collider col = body.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying)
            {
                Object.Destroy(col);
            }
            else
            {
                Object.DestroyImmediate(col);
            }
        }

        return root;
    }
}
