using UnityEngine;

[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private bool clampToMap = true;
    [SerializeField] private Vector2 mapMin = new Vector2(-14f, -9f);
    [SerializeField] private Vector2 mapMax = new Vector2(14f, 9f);
    private Camera view;
    private void Awake() { view = GetComponent<Camera>(); }
    private void LateUpdate()
    {
        if (target == null) return;
        Vector3 p = target.position;
        if (clampToMap && view.orthographic)
        {
            float halfHeight = view.orthographicSize;
            float halfWidth = halfHeight * view.aspect;
            p.x = ClampAxis(p.x, mapMin.x, mapMax.x, halfWidth);
            p.y = ClampAxis(p.y, mapMin.y, mapMax.y, halfHeight);
        }
        transform.position = new Vector3(p.x, p.y, -10f);
    }
    private static float ClampAxis(float value, float min, float max, float half)
    {
        if (max - min <= 2f * half) return (min + max) * 0.5f;
        return Mathf.Clamp(value, min + half, max - half);
    }
}
