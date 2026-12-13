using UnityEngine;

namespace Showcase.Shared
{
    /// <summary>
    /// Source data in both sample packages uses a camera frame: x right, y down, z forward (right-handed).
    /// Unity is x right, y up, z forward (left-handed). Converting is a mirror across the XZ plane.
    /// </summary>
    public static class CameraFrame
    {
        public static Vector3 ToUnity(float x, float y, float z)
        {
            return new Vector3(x, -y, z);
        }

        public static Quaternion ToUnity(float qx, float qy, float qz, float qw)
        {
            return new Quaternion(-qx, qy, -qz, qw);
        }

        public static bool Near(Vector3 a, Vector3 b, float tolerance)
        {
            return Mathf.Abs(a.x - b.x) < tolerance
                && Mathf.Abs(a.y - b.y) < tolerance
                && Mathf.Abs(a.z - b.z) < tolerance;
        }

        public static bool Near(Quaternion a, Quaternion b, float tolerance)
        {
            return Mathf.Abs(a.x - b.x) < tolerance
                && Mathf.Abs(a.y - b.y) < tolerance
                && Mathf.Abs(a.z - b.z) < tolerance
                && Mathf.Abs(a.w - b.w) < tolerance;
        }
    }
}
