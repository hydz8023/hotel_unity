using System;
using System.Collections.Generic;
using UnityEngine;
//客栈布局数据
[Serializable]
public class InnLayoutData
{
    /// <summary>当前存档格式版本；Load 时校验，新增字段或改语义时递增。</summary>
    public const int CurrentVersion = 4;

    public List<PlacedFurniture> furnitures = new List<PlacedFurniture>();
    public string innId; //客栈ID

    /// <summary>扩建后的网格尺寸（0 表示旧存档没有该字段，加载时保持场景当前尺寸）。</summary>
    public int gridWidth;
    public int gridHeight;

    /// <summary>客房挂牌（第 12 周，version 3 起）。旧存档没有该字段，读出来是空表。</summary>
    public List<RoomRecord> rooms = new List<RoomRecord>();

    /// <summary>
    /// 客栈等级（第 13 周，version 4 起）。旧存档没有该字段 → 0，
    /// 读档时统一按 1 级兜底（见 InnDirector.SetRankFromSave 里的 Clamp）。
    /// 等级存布局档而不是另开一份：它决定哪些家具买得到，跟布局是同一件事。
    /// </summary>
    public int innRank = 1;

    public int version = CurrentVersion;
}

/// <summary>
/// 一间房的挂牌记录。房间用**床的占地格**标识 —— 不存世界坐标，
/// 浮点数不该参与存档对齐（移动一格就必须算另一间房）。
/// </summary>
[Serializable]
public class RoomRecord
{
    public int gridX;
    public int gridZ;

    /// <summary>挂牌标签（<see cref="RoomTag"/> 的位值）。</summary>
    public RoomTag tag;
}

//放置的家具数据
[Serializable]
public class PlacedFurniture
{
    public string furnitureId; //家具ID
    public float x, z;          // 位置
    public float rotationY;     // 旋转角度

    public PlacedFurniture(string id, Vector3 pos, float rot)
    {
        furnitureId = id;
        x = pos.x;
        z = pos.z;
        rotationY = rot;
    }
    
    public Vector3 GetPosition() => new Vector3(x, 0, z);
}