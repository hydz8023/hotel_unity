using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 人物模型接入自检（菜单：Tools/客栈/自检 人物接入）。
/// 查「模型资产 → 运行时角色」这条链没断：
/// 1) 人物模型目录 CharacterModelCatalog 存在，14 件齐全且都指向 Assets/Models/Characters/*.fbx；
/// 2) 映射：8 类客人 guestTypeId → char_guest_&lt;id&gt;、5 个岗位 → char_staff_&lt;role&gt;、工人 char_worker；
/// 3) CharacterVisuals.Attach：挂出 Model 子物体、网格引用真实 FBX、材质来自人物调色板、无碰撞体、层统一 2（Ignore Raycast）；缺模型退回胶囊占位；
/// 4) 员工场景实体：InnStaffActor 按岗位挂模型、换岗换模型不重复、显隐/站位/微动生效；
/// 5) 员工站位：厨子（后院灶台右侧）、掌柜（大堂柜台后）、说书人（大堂茶桌斜后方）、护院（大堂入口内侧）都在各自分区内、朝向正确。
/// 全绿才写「通过」。
/// </summary>
public static class InnCharacterSelfTest
{
    private static readonly List<string> failures = new List<string>();
    private static int passed;

    private static readonly string[] GuestTypeIds =
    {
        "traveler", "scholar", "swordsman", "merchant", "official", "escort", "beggar", "spy",
    };

    [MenuItem("Tools/客栈/自检 人物接入")]
    public static void Run()
    {
        failures.Clear();
        passed = 0;

        CharacterModelCatalog.ClearCache();
        CharacterModelCatalog catalog = CheckCatalog();
        CheckMappings(catalog);
        CheckAttach();
        CheckGuestVisual();
        CheckStaffActor();
        CheckAnimationClips();
        CheckStaffStations();

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== 人物接入自检 ===");
        sb.AppendLine($"通过 {passed} 项，失败 {failures.Count} 项");
        for (int i = 0; i < failures.Count; i++)
        {
            sb.AppendLine("  ✗ " + failures[i]);
        }

        if (failures.Count == 0)
        {
            Debug.Log(sb.ToString());
        }
        else
        {
            Debug.LogError(sb.ToString());
        }
    }

    private static CharacterModelCatalog CheckCatalog()
    {
        CharacterModelCatalog catalog = CharacterModelCatalog.Load();
        Check("人物模型目录存在", catalog != null);
        if (catalog == null)
        {
            return null;
        }

        Check("人物模型目录 14 件", catalog.Count, CharacterModelCatalogBuilder.ExpectedIds.Length);
        for (int i = 0; i < CharacterModelCatalogBuilder.ExpectedIds.Length; i++)
        {
            string id = CharacterModelCatalogBuilder.ExpectedIds[i];
            GameObject model = catalog.Find(id);
            bool ok = model != null
                      && AssetDatabase.GetAssetPath(model) == $"{CharacterModelCatalogBuilder.ModelFolder}/{id}.fbx";
            Check($"目录条目 {id} 指向对应 FBX", ok);
        }

        return catalog;
    }

    private static void CheckMappings(CharacterModelCatalog catalog)
    {
        Check("空客型不给模型 id", CharacterVisuals.GuestModelId(null) == null
                                    && CharacterVisuals.GuestModelId(string.Empty) == null);
        for (int i = 0; i < GuestTypeIds.Length; i++)
        {
            string guestId = GuestTypeIds[i];
            string modelId = CharacterVisuals.GuestModelId(guestId);
            Check($"客人 {guestId} → {modelId}", modelId == "char_guest_" + guestId
                                                && catalog != null && catalog.Find(modelId) != null);
        }

        InnStaffRole[] roles = (InnStaffRole[])System.Enum.GetValues(typeof(InnStaffRole));
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < roles.Length; i++)
        {
            InnStaffRole role = roles[i];
            string modelId = CharacterVisuals.StaffModelId(role);
            Check($"岗位 {role} 有模型 {modelId}", !string.IsNullOrEmpty(modelId)
                                                    && seen.Add(modelId)
                                                    && catalog != null && catalog.Find(modelId) != null);
        }

        Check("工人模型 char_worker 在目录里", catalog != null && catalog.Find(CharacterVisuals.WorkerId) != null);
    }

    private static void CheckAttach()
    {
        GameObject root = new GameObject("CharacterTest_Root");
        try
        {
            root.layer = 2;
            GameObject model = CharacterVisuals.Attach(root.transform, "char_guest_scholar");
            Check("挂模型返回非空且命名 Model", model != null && model.name == "Model");
            if (model != null)
            {
                SkinnedMeshRenderer skinned = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Check("模型带蒙皮网格", skinned != null && skinned.sharedMesh != null);
                bool rightFbx = skinned != null && skinned.sharedMesh != null
                                && AssetDatabase.GetAssetPath(skinned.sharedMesh)
                                    == "Assets/Models/Characters/char_guest_scholar.fbx";
                Check("网格引用 scholar FBX", rightFbx);
                Check("模型带骨骼节点 Rig/Hips 与全部骨骼（含肘、膝）", model.transform.Find("Rig/Hips/Spine/Head") != null
                                                          && model.transform.Find("Rig/Hips/Spine/Arm.L/Forearm.L") != null
                                                          && model.transform.Find("Rig/Hips/Spine/Arm.R/Forearm.R") != null
                                                          && model.transform.Find("Rig/Hips/Leg.L/Shin.L/Foot.L") != null
                                                          && model.transform.Find("Rig/Hips/Leg.R/Shin.R/Foot.R") != null);
                CharacterAnim anim = model.GetComponent<CharacterAnim>();
                Check("模型挂 CharacterAnim 并认出骨骼", anim != null && anim.HasSkeleton);
                Check("模型不带碰撞体", model.GetComponentsInChildren<Collider>(true).Length == 0);
                Check("模型在 Ignore Raycast 层", AllLayer(model.transform, 2));

                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                bool palette = renderers.Length > 0;
                for (int i = 0; i < renderers.Length && palette; i++)
                {
                    Material[] mats = renderers[i].sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        string path = mat != null ? AssetDatabase.GetAssetPath(mat) : string.Empty;
                        if (!path.StartsWith("Assets/Materials/Characters/"))
                        {
                            palette = false;
                            break;
                        }
                    }
                }
                Check("模型材质全来自人物调色板", palette);
            }

            GameObject fallback = CharacterVisuals.Attach(root.transform, "char_does_not_exist");
            Check("缺模型退回胶囊占位（非空）", fallback != null && fallback.GetComponentInChildren<Renderer>(true) != null);
            Check("占位也不带碰撞体", fallback != null && fallback.GetComponentsInChildren<Collider>(true).Length == 0);
            Check("占位同样在 Ignore Raycast 层", fallback != null && AllLayer(fallback.transform, 2));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void CheckGuestVisual()
    {
        GameObject root = new GameObject("CharacterTest_Guest");
        try
        {
            Guest guest = root.AddComponent<Guest>();
            MethodInfo build = typeof(Guest).GetMethod("BuildVisual", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo refresh = typeof(Guest).GetMethod("RefreshVisualForType", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo applyPose = typeof(Guest).GetMethod("ApplyPose", BindingFlags.Instance | BindingFlags.NonPublic);
            Check("Guest 视觉入口齐全", build != null && refresh != null && applyPose != null);
            if (build == null || refresh == null || applyPose == null)
            {
                return;
            }

            build.Invoke(guest, null);
            GuestData data = ScriptableObject.CreateInstance<GuestData>();
            try
            {
                data.guestTypeId = "scholar";
                refresh.Invoke(guest, new object[] { data });

                Transform model = root.transform.Find("Model");
                Check("客人挂上文人真实模型",
                    model != null && MeshPath(model) == "Assets/Models/Characters/char_guest_scholar.fbx");
                Check("客人模型整棵在 Ignore Raycast 层", model != null && AllLayer(model, 2));
                Check("客人只有一个点击碰撞盒",
                    root.GetComponentsInChildren<Collider>(true).Length == 1
                    && root.transform.Find("ClickBox") != null);
                Check("客人脚下有需求标签色环",
                    root.transform.Find("TagMarker") != null
                    && root.transform.Find("TagMarker").GetComponent<Renderer>() != null);

                applyPose.Invoke(guest, new object[] { InnGuestPose.Walk, 0.1f });
                // 有骨骼动画的模型：走路摆腿摆臂交给 Animator（Walk），整件不再上下摇摆
                CharacterAnim walkAnim = model != null ? model.GetComponent<CharacterAnim>() : null;
                Check("走路姿态：骨骼动画接管，整件归零不摇摆",
                    walkAnim != null && walkAnim.HasSkeleton && model.localPosition.sqrMagnitude < 1e-6f
                    && Quaternion.Angle(model.localRotation, Quaternion.identity) < 0.01f);
                applyPose.Invoke(guest, new object[] { InnGuestPose.EatSit, 0.1f });
                Check("坐吃姿态：骨骼动画接管为 SitEat 且整件不歪",
                    walkAnim != null && walkAnim.Action == CharacterAction.SitEat
                    && model.localPosition.sqrMagnitude < 1e-6f
                    && Quaternion.Angle(model.localRotation, Quaternion.identity) < 0.01f);
                applyPose.Invoke(guest, new object[] { InnGuestPose.Sit, 0.1f });
                Check("坐等姿态：骨骼动画切 Sit",
                    walkAnim != null && walkAnim.Action == CharacterAction.Sit);
                applyPose.Invoke(guest, new object[] { InnGuestPose.Lie, 0.1f });
                Check("躺姿把模型放平到床垫高度",
                    model != null
                    && Quaternion.Angle(model.localRotation, Quaternion.Euler(-90f, 0f, 0f)) < 0.1f
                    && model.localPosition.y > 0.7f);
                applyPose.Invoke(guest, new object[] { InnGuestPose.Stand, 0f });
                Check("站姿还原模型贴地",
                    model != null
                    && model.localPosition.sqrMagnitude < 1e-6f
                    && Quaternion.Angle(model.localRotation, Quaternion.identity) < 0.01f);

                // 池化复用：换客型只换模型，不重复挂 Model
                data.guestTypeId = "merchant";
                refresh.Invoke(guest, new object[] { data });
                int modelCount = 0;
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    if (root.transform.GetChild(i).name == "Model")
                    {
                        modelCount++;
                    }
                }

                Transform swapped = root.transform.Find("Model");
                Check("换客型换到商人模型且不重复挂",
                    swapped != null
                    && MeshPath(swapped) == "Assets/Models/Characters/char_guest_merchant.fbx"
                    && modelCount == 1);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void CheckStaffActor()
    {
        GameObject root = new GameObject("CharacterTest_Actor");
        try
        {
            root.layer = 2;
            InnStaffActor actor = root.AddComponent<InnStaffActor>();
            actor.Configure(InnStaffRole.Cook);
            Check("厨子实体挂上角色", actor.role == InnStaffRole.Cook && actor.Model != null);
            Check("厨子模型引用 char_staff_cook.fbx", MeshPath(actor.Model) == "Assets/Models/Characters/char_staff_cook.fbx");
            Check("厨子实体有渲染器", actor.Renderers != null && actor.Renderers.Length >= 1);
            actor.SetAction(CharacterAction.Cook);
            Check("厨子切做菜动作", actor.Model.GetComponent<CharacterAnim>().Action == CharacterAction.Cook);
            actor.SetAction(CharacterAction.Idle);

            actor.SetStation(new Vector3(1f, 0.02f, 3f), Quaternion.Euler(0f, 90f, 0f));
            Check("员工站位可设置", (actor.transform.position - new Vector3(1f, 0.02f, 3f)).sqrMagnitude < 1e-6f
                                    && Mathf.Abs(actor.transform.eulerAngles.y - 90f) < 0.01f);

            actor.SetVisible(false);
            Check("员工离岗隐藏", !root.activeSelf);
            actor.SetVisible(true);
            Check("员工在岗显示", root.activeSelf);

            Vector3 before = actor.Model.localPosition;
            actor.Animate(0.4f, 2f, 0.05f);
            // 有骨骼动画的员工：站姿呼吸交给 Idle 动画，整件不再额外起伏（胶囊占位才走旧微动）
            CharacterAnim staffAnim = actor.Model.GetComponent<CharacterAnim>();
            Check("员工微动：骨骼动画接管，整件不额外起伏",
                staffAnim != null && staffAnim.HasSkeleton
                && Mathf.Abs(actor.Model.localPosition.y - before.y) < 1e-6f);

            actor.Configure(InnStaffRole.Steward);
            Check("换岗换模型到 char_staff_steward.fbx",
                MeshPath(actor.Model) == "Assets/Models/Characters/char_staff_steward.fbx");
            int modelCount = 0;
            for (int i = 0; i < actor.transform.childCount; i++)
            {
                if (actor.transform.GetChild(i).name == "Model")
                {
                    modelCount++;
                }
            }
            Check("换岗不重复挂模型", modelCount == 1);
            Check("换岗后角色同步", actor.role == InnStaffRole.Steward);

            CharacterAnim stewardAnim = actor.Model.GetComponent<CharacterAnim>();
            actor.SetAction(CharacterAction.PourTea);
            Check("掌柜可切倒茶动作 PourTea", stewardAnim != null && stewardAnim.Action == CharacterAction.PourTea);
            actor.SetAction(CharacterAction.PourWater);
            Check("员工可切倒水动作 PourWater", stewardAnim != null && stewardAnim.Action == CharacterAction.PourWater);
            actor.SetAction(CharacterAction.Bow);
            Check("员工可切作揖动作 Bow", stewardAnim != null && stewardAnim.Action == CharacterAction.Bow);
            actor.SetAction(CharacterAction.Wipe);
            Check("员工可切擦桌动作 Wipe", stewardAnim != null && stewardAnim.Action == CharacterAction.Wipe);
            actor.SetAction(CharacterAction.Idle);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>动作表对齐：CharacterAction 枚举序 = CharacterAnimationSetup.ActionNames 序（= controller 的 Action 参数值），
    /// 且每个动作的共享 clip 资产（Assets/Animations/Character&lt;动作&gt;.anim）存在、时长 &gt;0.5s。</summary>
    private static void CheckAnimationClips()
    {
        System.Array values = System.Enum.GetValues(typeof(CharacterAction));
        Check("动作枚举数量与动画表一致", values.Length == 12
                                             && CharacterAnimationSetup.ActionNames.Length == values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            string name = values.GetValue(i).ToString();
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(CharacterAnimationSetup.ClipPath(name));
            bool ok = i < CharacterAnimationSetup.ActionNames.Length
                      && CharacterAnimationSetup.ActionNames[i] == name
                      && clip != null && clip.length > 0.5f;
            Check($"动作 {name} 枚举序 / 动画表序 / clip 资产一致", ok);
        }
    }

    private static void CheckStaffStations()
    {
        GameObject hallGo = new GameObject("CharacterTest_Hall");
        GameObject yardGo = new GameObject("CharacterTest_Yard");
        try
        {
            GridSystem hall = hallGo.AddComponent<GridSystem>();
            hall.cellSize = 1f;
            hall.gridOrigin = Vector2.zero;
            hall.gridSize = InnZoneManager.DefaultHallGridSize;
            hall.entryCell = Vector2Int.zero;

            GridSystem yard = yardGo.AddComponent<GridSystem>();
            yard.cellSize = 1f;
            yard.gridOrigin = new Vector2(InnZoneManager.DefaultCourtyardOrigin.x, InnZoneManager.DefaultCourtyardOrigin.z);
            yard.gridSize = InnZoneManager.DefaultCourtyardSize;
            yard.entryCell = Vector2Int.zero;

            const float lift = InnStaffStations.FloorLift;

            InnStaffStations.Station cook = InnStaffStations.Resolve(InnStaffRole.Cook, hall, yard, null);
            Check("厨子在后院", cook.zone == InnZoneId.Courtyard);
            Check("厨子落在后院网格内", Inside(yard, cook.position));
            Check("厨子靠近土灶且面向灶台",
                Mathf.Abs(cook.position.x - (-3.55f)) < 0.05f
                && Mathf.Abs(cook.position.z - 5.72f) < 0.05f
                && Mathf.Abs(cook.position.y - lift) < 0.01f
                && FacingDot(cook.rotation, Vector3.left) > 0.99f);

            InnStaffStations.Station steward = InnStaffStations.Resolve(InnStaffRole.Steward, hall, yard, null);
            Check("掌柜在大堂", steward.zone == InnZoneId.Hall);
            Check("掌柜落在柜台后侧且面向大厅",
                Mathf.Abs(steward.position.x - 2.5f) < 0.05f
                && Mathf.Abs(steward.position.z - 4.45f) < 0.05f
                && FacingDot(steward.rotation, Vector3.back) > 0.99f);

            InnStaffStations.Station storyteller = InnStaffStations.Resolve(InnStaffRole.Storyteller, hall, yard, null);
            Check("说书人在大堂", storyteller.zone == InnZoneId.Hall);
            Check("说书人在茶桌斜后方且面向茶桌",
                Mathf.Abs(storyteller.position.x - (-1.55f)) < 0.05f
                && Mathf.Abs(storyteller.position.z - (-1.55f)) < 0.05f
                && FacingDot(storyteller.rotation, new Vector3(-1f, 0f, -1f).normalized) > 0.99f);

            InnStaffStations.Station guard = InnStaffStations.Resolve(InnStaffRole.Guard, hall, yard, null);
            Check("护院在大堂", guard.zone == InnZoneId.Hall);
            Vector3 entry = hall.EntryWorldPosition;
            Vector3 toDoor = entry - guard.position;
            toDoor.y = 0f;
            Check("护院在入口内侧且面向门口",
                (guard.position - (entry + new Vector3(0.9f, 0f, 0.6f))).sqrMagnitude < 0.01f
                && guard.position.y > 0f
                && toDoor.sqrMagnitude > 0.1f
                && FacingDot(guard.rotation, toDoor.normalized) > 0.99f);

            // 缺网格时不抛异常、位置退化为零向量
            InnStaffStations.Station noGrid = InnStaffStations.Resolve(InnStaffRole.Cook, null, null, null);
            Check("缺网格时厨子站位不抛异常", noGrid.position == Vector3.zero);
        }
        finally
        {
            Object.DestroyImmediate(hallGo);
            Object.DestroyImmediate(yardGo);
        }
    }

    private static bool AllLayer(Transform root, int layer)
    {
        if (root.gameObject.layer != layer)
        {
            return false;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            if (!AllLayer(root.GetChild(i), layer))
            {
                return false;
            }
        }

        return true;
    }

    private static string MeshPath(Transform model)
    {
        if (model == null)
        {
            return null;
        }

        SkinnedMeshRenderer skinned = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (skinned != null && skinned.sharedMesh != null)
        {
            return AssetDatabase.GetAssetPath(skinned.sharedMesh);
        }

        MeshFilter filter = model.GetComponentInChildren<MeshFilter>(true);
        if (filter == null || filter.sharedMesh == null)
        {
            return null;
        }

        return AssetDatabase.GetAssetPath(filter.sharedMesh);
    }

    private static bool Inside(GridSystem grid, Vector3 world)
    {
        Vector2 corner = new Vector2(
            grid.gridOrigin.x - grid.gridSize.x * grid.cellSize * 0.5f,
            grid.gridOrigin.y - grid.gridSize.y * grid.cellSize * 0.5f);
        float minX = corner.x;
        float maxX = corner.x + grid.gridSize.x * grid.cellSize;
        float minZ = corner.y;
        float maxZ = corner.y + grid.gridSize.y * grid.cellSize;
        return world.x >= minX - 0.01f && world.x <= maxX + 0.01f
               && world.z >= minZ - 0.01f && world.z <= maxZ + 0.01f;
    }

    private static float FacingDot(Quaternion rotation, Vector3 direction)
    {
        Vector3 forward = rotation * Vector3.forward;
        forward.y = 0f;
        Vector3 flat = direction;
        flat.y = 0f;
        if (forward.sqrMagnitude < 1e-6f || flat.sqrMagnitude < 1e-6f)
        {
            return 0f;
        }

        return Vector3.Dot(forward.normalized, flat.normalized);
    }

    private static void Check(string name, bool condition)
    {
        if (condition)
        {
            passed++;
            return;
        }

        failures.Add(name);
    }

    private static void Check(string name, int actual, int expected)
    {
        if (actual == expected)
        {
            passed++;
            return;
        }

        failures.Add($"{name}：期望 {expected}，实际 {actual}");
    }
}
