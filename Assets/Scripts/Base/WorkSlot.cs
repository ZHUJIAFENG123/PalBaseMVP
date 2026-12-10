using UnityEngine;
using PalBaseMVP.Core;
using PalBaseMVP.Pal;

namespace PalBaseMVP.Base
{
    /// <summary>
    /// 建筑外围工作槽。
    ///
    /// 这是 3D 防卡死的第一道保险：一个建筑配多个外围工位，
    /// 帕鲁各自站在自己的工位旁边干活，而不是全部挤向建筑中心点互相推挤。
    /// </summary>
    [System.Serializable]
    public class WorkSlot
    {
        public BuildingInstance Owner;
        public int Index;
        public PalAgent Occupant;

        public WorkSlot(BuildingInstance owner, int index)
        {
            Owner = owner;
            Index = index;
        }

        /// <summary>这个工位需要的工作适应性。</summary>
        public WorkType SlotWorkType
        {
            get
            {
                if (Owner == null || Owner.Recipe == null) return WorkType.None;
                return Owner.Recipe.workType;
            }
        }

        public bool IsFree
        {
            get { return Occupant == null; }
        }

        /// <summary>工位在建筑周围环形均分，朝向建筑外侧。</summary>
        public Vector3 StandPosition
        {
            get
            {
                if (Owner == null) return Vector3.zero;

                int total = Owner.WorkSlots.Count;
                if (total <= 1) return Owner.transform.position + Owner.transform.forward * Owner.SlotRadius;

                float angle = 360f / total * Index;
                float radius = Owner.SlotRadius;
                Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, radius);
                return Owner.transform.position + offset + Vector3.up * 0.02f;
            }
        }

        /// <summary>干活时帕鲁朝向的方向（面向建筑中心）。</summary>
        public Vector3 LookDirection
        {
            get
            {
                if (Owner == null) return Vector3.forward;
                Vector3 dir = Owner.transform.position - StandPosition;
                dir.y = 0f;
                return dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            }
        }

        public bool TryOccupy(PalAgent pal)
        {
            if (pal == null) return false;
            if (Occupant != null && Occupant != pal) return false;

            Occupant = pal;
            return true;
        }

        public void Release(PalAgent pal = null)
        {
            if (pal != null && Occupant != pal) return;
            Occupant = null;
        }
    }
}
