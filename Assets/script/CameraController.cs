using UnityEngine;

public class CameraController : MonoBehaviour
{
    /// <summary>切区时的默认机位偏移（相对分区网格中心的地面点）：场景初始机位。</summary>
    public static readonly Vector3 DefaultOffset = new Vector3(-11.71f, 11.22f, -14.17f);

    [Header("Move")]
    public float moveSpeed = 8f;

    [Header("Rotate")]
    public float rotateSpeed = 180f; // 度/秒

    [Header("Rotate Pivot")]
    public float pivotPlaneY = 0f;

    [Header("Zoom")]
    public float zoomSpeed = 20f;
    public float minHeight = 3f;
    public float maxHeight = 30f;

    [Header("Occlusion")]
    // 内壁内缩量：留出墙厚，避免把相机停在墙体内部。
    public float wallPadding = 0.45f;

    // 相机离焦点的最小距离，防止贴脸到穿模。
    public float minFocusDistance = 1.4f;

    private Vector3 rotatePivot;
    private bool isRotatingLastFrame;

    /// <summary>
    /// 玩家"想要"的机位。实际位置在 LateUpdate 里按房间边界解算。
    /// **解算结果绝不能写回这里** —— 写回的话，贴着墙推远一次，desired 就永久变成墙内的点，
    /// 相机再也回不到外面（这正是改之前"贴墙必穿"的成因之一）。
    /// </summary>
    private Vector3 desiredPosition;

    private GridSystem grid;

    private void Start()
    {
        desiredPosition = transform.position;
        InnZoneManager zones = InnZoneManager.Instance;
        if (zones != null && zones.CurrentGrid != null)
        {
            grid = zones.CurrentGrid;
            pivotPlaneY = grid.BaseY;
        }
        rotatePivot = GetViewCenterPointOnPlane();
    }

    /// <summary>
    /// 切到某个分区：换网格（遮挡裁剪用）、抬高枢轴平面，并把机位摆到本区的固定视角。
    /// 只改 desiredPosition，实际位置仍由 LateUpdate 的遮挡解算收边。
    /// </summary>
    public void FocusZone(InnZone zone)
    {
        if (zone == null || zone.grid == null)
        {
            return;
        }

        grid = zone.grid;
        pivotPlaneY = zone.FloorY;
        isRotatingLastFrame = false;

        Vector3 center = zone.CenterWorld;
        Vector3 position = zone.CameraPosition;
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(center - position);
        desiredPosition = position;
        rotatePivot = center;
    }

    private void Update()
    {
        if (!GameInputGate.AllowsWorldInput)
        {
            return;
        }

        HandleMove();
        HandleRotate();
        HandleZoom();
    }

    private void LateUpdate()
    {
        // 面板打开时 Update 会早退，但相机仍要停在合法位置：
        // 打开商店前后拖动视角，不该因为一次弹窗就把相机留在墙里
        transform.position = ResolveOcclusion(desiredPosition);
    }

    private void HandleMove()
    {
        float horizontal = 0f;
        float vertical = 0f;

        if (Input.GetKey(KeyCode.A)) horizontal -= 1f;
        if (Input.GetKey(KeyCode.D)) horizontal += 1f;
        if (Input.GetKey(KeyCode.S)) vertical -= 1f;
        if (Input.GetKey(KeyCode.W)) vertical += 1f;

        Vector3 forward = transform.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 right = transform.right;
        right.y = 0f;
        right.Normalize();

        Vector3 moveDir = (right * horizontal + forward * vertical).normalized;
        desiredPosition += moveDir * moveSpeed * Time.deltaTime;
    }

    private void HandleRotate()
    {
        float rotateInput = 0f;
        if (Input.GetKey(KeyCode.Q)) rotateInput -= 1f;
        if (Input.GetKey(KeyCode.E)) rotateInput += 1f;

        bool isRotatingNow = Mathf.Abs(rotateInput) > 0.01f;

        // 开始旋转时锁定一次视角中心，避免旋转过程中枢轴抖动
        if (isRotatingNow && !isRotatingLastFrame)
        {
            rotatePivot = GetViewCenterPointOnPlane();
        }

        if (isRotatingNow)
        {
            float deltaYaw = rotateInput * rotateSpeed * Time.deltaTime;

            Vector3 offset = desiredPosition - rotatePivot;
            offset = Quaternion.Euler(0f, deltaYaw, 0f) * offset;
            desiredPosition = rotatePivot + offset;

            transform.Rotate(Vector3.up, deltaYaw, Space.World);
        }

        isRotatingLastFrame = isRotatingNow;
    }


    private void HandleZoom()
    {
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) < 0.0001f)
        {
            return;
        }

        Vector3 target = desiredPosition + transform.forward * (scroll * zoomSpeed);
        target.y = Mathf.Clamp(target.y, minHeight, maxHeight);
        desiredPosition = target;
    }

    /// <summary>
    /// 把想去的机位收进房间水平范围内（第 23 周）。
    ///
    /// 为什么不用物理射线：`InnShell` 生成的墙体在 Ignore Raycast 层且**没有 Collider**，
    /// SphereCast 什么也打不到。与其给几十块墙补碰撞体（物理开销 + 影响烘焙的隐患），
    /// 不如直接用场地矩形做解析裁剪：从焦点沿视线往外走，撞到内壁就停在那儿。
    ///
    /// 只裁水平方向：相机在房间正上方的高度是 3–30，若把高度也算进包围盒，
    /// 每次都会被误判成"在屋外"而强行压到屋顶以下。
    /// </summary>
    private Vector3 ResolveOcclusion(Vector3 desired)
    {
        if (grid == null)
        {
            InnZoneManager zones = InnZoneManager.Instance;
            grid = zones != null ? zones.CurrentGrid : InnZoneManager.ResolveHallGrid();
        }

        if (grid == null)
        {
            return desired;
        }

        Bounds bounds = grid.WorldBounds;
        float minX = bounds.min.x + wallPadding;
        float maxX = bounds.max.x - wallPadding;
        float minZ = bounds.min.z + wallPadding;
        float maxZ = bounds.max.z - wallPadding;

        if (maxX - minX <= 0.5f || maxZ - minZ <= 0.5f)
        {
            return desired;   // 场地小到没有室内可言（场景没配置网格），不要瞎夹
        }

        if (desired.x >= minX && desired.x <= maxX && desired.z >= minZ && desired.z <= maxZ)
        {
            return desired;   // 已经在屋里，正常俯视/摇镜
        }

        Vector3 focus = FocusPoint(desired);
        focus.x = Mathf.Clamp(focus.x, minX, maxX);
        focus.z = Mathf.Clamp(focus.z, minZ, maxZ);

        Vector3 dir = desired - focus;
        float distance = dir.magnitude;
        if (distance < 0.01f)
        {
            return desired;
        }

        dir /= distance;

        float exit = HorizontalExit(focus, dir, minX, maxX, minZ, maxZ);
        if (float.IsInfinity(exit) || exit <= 0f)
        {
            return desired;
        }

        float allowed = Mathf.Max(minFocusDistance, exit - 0.08f);
        if (allowed >= distance)
        {
            return desired;
        }

        return focus + dir * allowed;
    }

    /// <summary>视线落点：相机朝下时取与地面附近平面的交点，否则取前方 6 格。</summary>
    private Vector3 FocusPoint(Vector3 cameraPosition)
    {
        Vector3 forward = transform.forward;
        if (forward.y < -0.05f)
        {
            float height = pivotPlaneY + 0.6f;
            float t = (height - cameraPosition.y) / forward.y;
            if (t > 0.5f && t < 90f)
            {
                return cameraPosition + forward * t;
            }
        }

        Vector3 flat = cameraPosition + forward * 6f;
        flat.y = pivotPlaneY + 0.6f;
        return flat;
    }

    /// <summary>从盒内的焦点沿 dir 走到水平边界所需距离（只算 x/z 两面）。</summary>
    private static float HorizontalExit(
        Vector3 origin, Vector3 dir,
        float minX, float maxX, float minZ, float maxZ)
    {
        float exit = float.PositiveInfinity;

        if (Mathf.Abs(dir.x) > 1e-6f)
        {
            float tx = ((dir.x > 0f ? maxX : minX) - origin.x) / dir.x;
            exit = Mathf.Min(exit, tx);
        }

        if (Mathf.Abs(dir.z) > 1e-6f)
        {
            float tz = ((dir.z > 0f ? maxZ : minZ) - origin.z) / dir.z;
            exit = Mathf.Min(exit, tz);
        }

        return exit;
    }

    private Vector3 GetViewCenterPointOnPlane()
    {
        Camera cam = GetComponent<Camera>();
        if (cam == null)
        {
            cam = Camera.main;
        }

        if (cam == null)
        {
            return new Vector3(transform.position.x, pivotPlaneY, transform.position.z);
        }

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Plane plane = new Plane(Vector3.up, new Vector3(0f, pivotPlaneY, 0f));
        if (plane.Raycast(ray, out float enter))
        {
            return ray.GetPoint(enter);
        }

        return new Vector3(transform.position.x, pivotPlaneY, transform.position.z);
    }
}
