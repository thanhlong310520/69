using UnityEngine;

/// <summary>
/// Giữ ParticleSystem tuyết rơi luôn bao trùm vùng camera đang nhìn.
/// Particle mô phỏng trong World space nên bông tuyết không bị kéo theo khi camera di chuyển.
/// Được tạo/cấu hình bởi menu Raccoon/Christmas Snow (SnowEffectTool).
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class SnowFall : MonoBehaviour
{
    [Tooltip("Để trống = Camera.main")]
    public Camera targetCamera;
    [Tooltip("Độ cao mặt sàn (y)")]
    public float groundY;
    [Tooltip("Độ cao vùng sinh tuyết so với sàn")]
    public float height = 14f;
    [Tooltip("Đẩy vùng tuyết về phía trước camera (theo hướng nhìn trên mặt phẳng ngang)")]
    public float forwardOffset = 10f;
    [Tooltip("Vùng sinh tuyết luôn cao hơn camera ít nhất chừng này")]
    public float minAboveCamera = 5f;
    [Tooltip("Mặt phẳng va chạm (module Collision > Planes) để bông tuyết biến mất khi chạm sàn")]
    public Transform groundPlane;

    void OnEnable() => Follow();
    void LateUpdate() => Follow();

    void Follow()
    {
        var cam = targetCamera ? targetCamera : Camera.main;
        if (!cam) return;
        var t = cam.transform;
        var fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(t.up, Vector3.up); // camera nhìn thẳng xuống
        var p = t.position + fwd.normalized * forwardOffset;
        p.y = Mathf.Max(groundY + height, t.position.y + minAboveCamera);
        transform.SetPositionAndRotation(p, Quaternion.identity);
        if (groundPlane) groundPlane.SetPositionAndRotation(new Vector3(p.x, groundY, p.z), Quaternion.identity);
    }
}
