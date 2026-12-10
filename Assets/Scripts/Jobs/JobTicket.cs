using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Pal;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Jobs
{
    /// <summary>
    /// 一条工作工单。建筑/掉落物发布工单，空闲帕鲁按 优先级 → 适应性等级 → 距离 认领并加锁，
    /// 避免 5 只帕鲁扎堆抢同一根木头。
    /// </summary>
    public class JobTicket
    {
        static int nextId = 1;

        public int Id { get; private set; }

        public JobType Type = JobType.Production;
        public JobPriority Priority = JobPriority.Production;
        public WorkType WorkType = WorkType.None;

        /// <summary>关联建筑（建造/生产/手动指派）。</summary>
        public BuildingInstance Building;

        /// <summary>认领后分配的工位。</summary>
        public WorkSlot Slot;

        /// <summary>关联掉落物（搬运）。</summary>
        public WorldItemDrop Drop;

        /// <summary>这条工单需要的总工作量（工作点数，会被帕鲁工作速度除）。</summary>
        public float Duration = 1f;

        /// <summary>建造工单完成时一次性投入的工作量。</summary>
        public float BuildChunk;

        /// <summary>完成后是否自动续下一张同类工单。</summary>
        public bool Repeat;

        /// <summary>是否只允许 AssignedPal 认领（玩家抱摔指定）。</summary>
        public bool RequirePal;

        public PalAgent AssignedPal;

        public bool Completed { get; private set; }
        public bool Canceled { get; private set; }

        public JobTicket()
        {
            Id = nextId++;
        }

        public bool IsAssigned
        {
            get { return AssignedPal != null; }
        }

        public bool IsOpen
        {
            get { return !Completed && !Canceled && AssignedPal == null; }
        }

        /// <summary>工位/掉落的位置，帕鲁寻路目标。</summary>
        public Vector3 GetWorkPosition()
        {
            if (Drop != null) return Drop.transform.position;
            if (Slot != null) return Slot.StandPosition;
            if (Building != null) return Building.transform.position;
            return Vector3.zero;
        }

        /// <summary>这张工单现在还成立吗（建筑被拆、掉落物被拿走就作废）。</summary>
        public bool IsValid()
        {
            if (Completed || Canceled) return false;

            if (Type == JobType.Haul)
            {
                if (Drop == null) return false;
                if (Drop.IsPickedUp && Drop.Carrier != AssignedPal) return false;
                return true;
            }

            if (Building == null) return false;

            if (Type == JobType.Build) return Building.IsBlueprint;
            return Building.IsActive;
        }

        public void MarkCompleted()
        {
            Completed = true;
            if (Slot != null) Slot.Release(AssignedPal);
            AssignedPal = null;
        }

        public void MarkCanceled()
        {
            Canceled = true;
        }

        public override string ToString()
        {
            string target = Building != null ? Building.DisplayName : (Drop != null ? Drop.resource.ToChinese() : "无");
            return "#" + Id + " " + Type + "(" + WorkType.ToChinese() + ") → " + target;
        }
    }
}
