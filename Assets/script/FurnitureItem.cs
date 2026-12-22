using UnityEngine;

//家具组件
public class FurnitureItem : MonoBehaviour
{
    public FurnitureData furnitureData;

    /// <summary>所属分区（InnZoneId 的整数值；0 = 大堂）。家具坐标 x/z 已是世界坐标，y 由分区地面高度决定。</summary>
    public int zone;
    
    public void Initialize(FurnitureData data)
    {
        furnitureData = data;
    }
    
    public void SavePosition(Vector3 pos, Quaternion rot)
    {
        transform.position = pos;
        transform.rotation = rot;
    }
}