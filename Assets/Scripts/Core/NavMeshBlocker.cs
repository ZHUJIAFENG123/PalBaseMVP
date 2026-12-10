using UnityEngine;

namespace PalBaseMVP.Core
{
    /// <summary>
    /// 挂在树 / 石头等装饰障碍物上，运行时烘焙 NavMesh 时会被挖成不可行走区域，
    /// 保证帕鲁不会穿过布景。
    /// </summary>
    public class NavMeshBlocker : MonoBehaviour
    {
        [Tooltip("障碍盒尺寸（本地空间）")]
        public Vector3 size = new Vector3(1f, 2f, 1f);

        [Tooltip("障碍盒中心（本地空间）")]
        public Vector3 center = new Vector3(0f, 1f, 0f);

        public Vector3 WorldCenter
        {
            get { return transform.TransformPoint(center); }
        }

        public Vector3 WorldSize
        {
            get
            {
                Vector3 s = transform.lossyScale;
                return new Vector3(
                    Mathf.Abs(size.x * s.x),
                    Mathf.Abs(size.y * s.y),
                    Mathf.Abs(size.z * s.z));
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(center, size);
        }
    }
}
