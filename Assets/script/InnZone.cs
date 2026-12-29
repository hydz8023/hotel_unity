using UnityEngine;

/// <summary>
/// 客栈的一级空间分区（同福客栈式三层空间）：大堂 / 二楼 / 后院。
/// 枚举值会写进存档（家具的 zone 字段），**发布后不要改数值**。
/// </summary>
public enum InnZoneId
{
    Hall = 0,
    SecondFloor = 1,
    Courtyard = 2,
}

/// <summary>分区的展示名与数量。UI、家具的区域说明、日志统一从这里取，不要在别处再写一份 switch。</summary>
public static class InnZones
{
    public const int Count = 3;

    public static string Label(int zoneIndex)
    {
        switch (zoneIndex)
        {
            case (int)InnZoneId.SecondFloor: return "二楼";
            case (int)InnZoneId.Courtyard: return "后院";
            default: return "大堂";
        }
    }

    public static string Label(InnZoneId id)
    {
        return Label((int)id);
    }

    /// <summary>
    /// 同屏剖层：二楼叠在大堂正上方（楼板会盖住大堂），只有当前操作二楼时才展开；
    /// 操作大堂 / 后院时把二楼当剖层收掉。大堂与后院同层，始终同时显示且相连。
    /// </summary>
    public static bool IsSecondFloorShown(int activeZoneIndex)
    {
        return activeZoneIndex == (int)InnZoneId.SecondFloor;
    }
}

/// <summary>
/// 一个分区的运行时描述：挂在分区根节点上，持有本区自己的 <see cref="GridSystem"/> 与相机机位。
/// 网格坐标仍是世界 XZ（<see cref="GridSystem.gridOrigin"/> 是世界中心），高度由根节点 Y 决定
/// （二楼根节点抬高到 y≈3.2，网格的世界坐标就整体抬起来）。
/// </summary>
public class InnZone : MonoBehaviour
{
    public InnZoneId zoneId = InnZoneId.Hall;
    public string displayName = "大堂";
    public GridSystem grid;

    [Tooltip("切到本区时相机相对网格中心（地面）的偏移；与场景初始机位一致")]
    public Vector3 cameraOffset = new Vector3(-11.7f, 11.2f, -14.2f);

    /// <summary>网格中心的地面世界坐标。</summary>
    public Vector3 CenterWorld
    {
        get
        {
            if (grid != null)
            {
                return new Vector3(grid.gridOrigin.x, grid.BaseY, grid.gridOrigin.y);
            }

            return transform.position;
        }
    }

    public float FloorY => grid != null ? grid.BaseY : transform.position.y;

    public Vector3 CameraPosition => CenterWorld + cameraOffset;
}
