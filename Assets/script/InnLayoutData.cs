using System;
using System.Collections.Generic;
using UnityEngine;
//客栈布局数据
[Serializable]
public class InnLayoutData
{
    /// <summary>当前存档格式版本；Load 时校验，新增字段或改语义时递增。</summary>
    public const int CurrentVersion = 2;

    public List<PlacedFurniture> furnitures = new List<PlacedFurniture>();
    public string innId; //客栈ID

    /// <summary>扩建后的网格尺寸（0 表示旧存档没有该字段，加载时保持场景当前尺寸）。</summary>
    public int gridWidth;
    public int gridHeight;

    public int version = CurrentVersion;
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