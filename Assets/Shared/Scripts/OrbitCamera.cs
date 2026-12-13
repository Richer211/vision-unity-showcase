using UnityEngine;
using UnityEngine.EventSystems;

namespace Showcase.Shared
{
    /// <summary>
    /// Mouse-controlled view: left drag orbits, right or middle drag pans, scroll zooms.
    /// Only reacts while the component is enabled, and ignores drags that start on the HUD.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        public Vector3 Target;
        public float Distance = 3f;
        public float Yaw;
        public float Pitch = 30f;
        public float MinDistance = 0.2f;
        public float MaxDistance = 20f;

        private const float RotateSpeed = 4f;
        private const float ZoomStep = 0.12f;
        private bool dragging;

        public void Configure(Vector3 target, float distance, float yaw, float pitch)
        {
            Target = target;
            Distance = distance;
            Yaw = yaw;
            Pitch = pitch;
            Apply();
        }

        private void LateUpdate()
        {
            bool anyButtonDown = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
            if (anyButtonDown)
                dragging = EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject();
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                dragging = false;

            float dx = Input.GetAxis("Mouse X");
            float dy = Input.GetAxis("Mouse Y");

            if (dragging && Input.GetMouseButton(0))
            {
                Yaw += dx * RotateSpeed;
                Pitch = Mathf.Clamp(Pitch - dy * RotateSpeed, -85f, 89f);
            }
            else if (dragging && (Input.GetMouseButton(1) || Input.GetMouseButton(2)))
            {
                float panScale = Distance * 0.02f;
                Target -= (transform.right * dx + transform.up * dy) * panScale;
            }

            bool overHud = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            float scroll = Input.mouseScrollDelta.y;
            if (!overHud && Mathf.Abs(scroll) > 0.01f)
                Distance = Mathf.Clamp(Distance * (1f - scroll * ZoomStep), MinDistance, MaxDistance);

            Apply();
        }

        private void Apply()
        {
            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            transform.SetPositionAndRotation(Target + rotation * new Vector3(0f, 0f, -Distance), rotation);
        }
    }
}
