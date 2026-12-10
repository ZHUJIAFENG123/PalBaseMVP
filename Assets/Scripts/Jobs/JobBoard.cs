using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Pal;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Jobs
{
    /// <summary>
    /// 统一任务板（Job Scheduler）。
    ///
    /// 核心设计：帕鲁不自己满场扫描找活，而是由据点维护一个中央队列。
    /// 建筑/掉落物发布带类型和优先级的工单，空闲帕鲁按
    /// 「优先级 → 工作适应性等级 → 距离」认领并加锁，
    /// 保证不会 5 只帕鲁扎堆抢同一根木头。
    /// </summary>
    public class JobBoard : MonoBehaviour
    {
        public BaseTerminal Terminal;
        public List<JobTicket> Tickets = new List<JobTicket>();

        [Header("工单上限（防泄漏）")]
        public int maxTickets = 200;

        [Header("定时补单间隔")]
        public float republishInterval = 1f;

        float republishTimer;

        void Awake()
        {
            if (Terminal == null) Terminal = GetComponent<BaseTerminal>();
        }

        void Update()
        {
            republishTimer += Time.deltaTime;
            if (republishTimer < republishInterval) return;
            republishTimer = 0f;

            PruneDeadTickets();
            PublishBuildingJobs();
        }

        // ------------------------------------------------------------------
        // 发布工单
        // ------------------------------------------------------------------

        /// <summary>扫描所有建筑，补足建造/生产工单。</summary>
        public void PublishBuildingJobs()
        {
            if (Terminal == null) return;

            var buildings = Terminal.Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                var building = buildings[i];
                if (building == null || building.Recipe == null) continue;

                if (building.IsBlueprint)
                {
                    if (!building.Recipe.NeedsWorker) continue;
                    if (HasOpenTicket(building, JobType.Build)) continue;
                    PublishBuildTicket(building);
                    continue;
                }

                if (!building.Recipe.producesResources || !building.Recipe.NeedsWorker) continue;

                int capacity = Mathf.Max(1, building.WorkSlots.Count);
                if (CountTickets(building, JobType.Production) >= capacity) continue;
                PublishProductionTicket(building);
            }
        }

        public JobTicket PublishBuildTicket(BuildingInstance building)
        {
            if (building == null || building.Recipe == null) return null;

            var ticket = new JobTicket();
            ticket.Type = JobType.Build;
            ticket.Priority = JobPriority.Build;
            ticket.WorkType = building.Recipe.workType;
            ticket.Building = building;
            ticket.Duration = Mathf.Clamp(building.RemainingBuildWork, 1f, 10f);
            ticket.BuildChunk = ticket.Duration;
            ticket.Repeat = true;
            return Add(ticket);
        }

        public JobTicket PublishProductionTicket(BuildingInstance building)
        {
            if (building == null || building.Recipe == null) return null;

            var ticket = new JobTicket();
            ticket.Type = JobType.Production;
            ticket.Priority = JobPriority.Production;
            ticket.WorkType = building.Recipe.workType;
            ticket.Building = building;
            ticket.Duration = building.ProduceDuration;
            ticket.Repeat = true;
            return Add(ticket);
        }

        /// <summary>掉落物发布一条搬运工单（同一条掉落只挂一张）。</summary>
        public JobTicket PublishHaulTicket(WorldItemDrop drop)
        {
            if (drop == null) return null;

            for (int i = 0; i < Tickets.Count; i++)
            {
                var existing = Tickets[i];
                if (existing.Drop == drop && !existing.Completed && !existing.Canceled) return existing;
            }

            var ticket = new JobTicket();
            ticket.Type = JobType.Haul;
            ticket.Priority = JobPriority.Haul;
            ticket.WorkType = WorkType.Hauling;
            ticket.Drop = drop;
            ticket.Duration = 1f;
            ticket.Repeat = false;
            return Add(ticket);
        }

        /// <summary>玩家把帕鲁抱起来扔到某个设施上：直接给这只帕鲁一张专属工单。</summary>
        public JobTicket CreateManualTicket(BuildingInstance building, WorkSlot slot, PalAgent pal)
        {
            if (building == null || pal == null) return null;

            if (slot == null) slot = building.GetFreeSlot(pal);
            if (slot == null) return null;
            if (!slot.TryOccupy(pal)) return null;

            var ticket = new JobTicket();
            ticket.Type = JobType.Manual;
            ticket.Priority = JobPriority.Manual;
            ticket.WorkType = building.Recipe != null ? building.Recipe.workType : WorkType.None;
            ticket.Building = building;
            ticket.Slot = slot;
            ticket.AssignedPal = pal;
            ticket.RequirePal = true;
            ticket.Duration = building.ProduceDuration;
            ticket.Repeat = false;

            if (Tickets.Count < maxTickets) Tickets.Add(ticket);
            return ticket;
        }

        JobTicket Add(JobTicket ticket)
        {
            if (ticket == null) return null;
            if (Tickets.Count >= maxTickets)
            {
                Debug.LogWarning("[PalBaseMVP] 工单数量达到上限 " + maxTickets + "，跳过：" + ticket);
                return null;
            }
            Tickets.Add(ticket);
            return ticket;
        }

        // ------------------------------------------------------------------
        // 认领 / 完成 / 释放
        // ------------------------------------------------------------------

        /// <summary>空闲帕鲁来领活：优先级降序 → 等级降序 → 距离升序。</summary>
        public JobTicket RequestJob(PalAgent pal)
        {
            if (pal == null || pal.stats == null) return null;

            JobTicket best = null;
            int bestPriority = int.MinValue;
            int bestLevel = -1;
            float bestDistance = float.MaxValue;

            Vector3 palPosition = pal.transform.position;

            for (int i = 0; i < Tickets.Count; i++)
            {
                var ticket = Tickets[i];
                if (!ticket.IsOpen || !ticket.IsValid()) continue;
                if (ticket.RequirePal) continue;

                int level = pal.stats.GetWorkLevel(ticket.WorkType);
                if (level <= 0) continue;

                bool needsSlot = ticket.Building != null && ticket.Type != JobType.Haul
                                 && ticket.Building.Recipe != null && ticket.Building.Recipe.NeedsWorker;
                if (needsSlot && ticket.Building.GetFreeSlot(pal) == null) continue;

                int priority = (int)ticket.Priority;
                float distance = Vector3.Distance(palPosition, ticket.GetWorkPosition());

                bool better;
                if (best == null) better = true;
                else if (priority != bestPriority) better = priority > bestPriority;
                else if (level != bestLevel) better = level > bestLevel;
                else better = distance < bestDistance;

                if (!better) continue;

                best = ticket;
                bestPriority = priority;
                bestLevel = level;
                bestDistance = distance;
            }

            if (best == null) return null;
            return Claim(best, pal) ? best : null;
        }

        /// <summary>认领并占位（搬运工单不需要工位）。</summary>
        public bool Claim(JobTicket ticket, PalAgent pal)
        {
            if (ticket == null || pal == null) return false;
            if (!ticket.IsValid()) return false;
            if (ticket.AssignedPal != null && ticket.AssignedPal != pal) return false;

            if (ticket.Building != null && ticket.Type != JobType.Haul)
            {
                bool needsSlot = ticket.Building.Recipe != null && ticket.Building.Recipe.NeedsWorker;
                var slot = ticket.Building.GetFreeSlot(pal);

                if (slot != null)
                {
                    if (!slot.TryOccupy(pal)) return false;
                    ticket.Slot = slot;
                }
                else if (needsSlot)
                {
                    return false;
                }
            }

            ticket.AssignedPal = pal;
            return true;
        }

        /// <summary>帕鲁放弃工单（回床睡觉、被抱走、卡死重置等）。</summary>
        public void Release(JobTicket ticket)
        {
            if (ticket == null) return;

            if (ticket.Slot != null) ticket.Slot.Release(ticket.AssignedPal);
            ticket.AssignedPal = null;

            if (ticket.Completed || ticket.Canceled) Tickets.Remove(ticket);
        }

        /// <summary>工单完成：结算、续单、清理。</summary>
        public void CompleteTicket(JobTicket ticket)
        {
            if (ticket == null || ticket.Completed) return;

            ticket.MarkCompleted();
            Tickets.Remove(ticket);

            if (!ticket.Repeat) return;

            if (ticket.Type == JobType.Build)
            {
                if (ticket.Building != null && ticket.Building.IsBlueprint) PublishBuildTicket(ticket.Building);
            }
            else if (ticket.Type == JobType.Production)
            {
                if (ticket.Building != null && ticket.Building.IsActive) PublishProductionTicket(ticket.Building);
            }
        }

        // ------------------------------------------------------------------
        // 取消
        // ------------------------------------------------------------------

        public void CancelTicketsFor(BuildingInstance building)
        {
            if (building == null) return;

            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                var ticket = Tickets[i];
                if (ticket.Building != building) continue;

                var assigned = ticket.AssignedPal;
                ticket.MarkCanceled();
                ticket.AssignedPal = null;
                if (ticket.Slot != null) ticket.Slot.Release(assigned);
                Tickets.RemoveAt(i);

                if (assigned != null) assigned.ReleaseCurrentJob();
            }
        }

        public void CancelTicketsFor(WorldItemDrop drop)
        {
            if (drop == null) return;

            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                var ticket = Tickets[i];
                if (ticket.Drop != drop) continue;

                // 注意：不要在这里让帕鲁 ReleaseCurrentJob()。
                // 捡起掉落物的是"它自己"，工单作废后它还要继续把东西送回仓库。
                ticket.MarkCanceled();
                ticket.AssignedPal = null;
                Tickets.RemoveAt(i);
            }
        }

        public void CancelAll()
        {
            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                var ticket = Tickets[i];
                var assigned = ticket.AssignedPal;
                ticket.MarkCanceled();
                ticket.AssignedPal = null;
                if (ticket.Slot != null) ticket.Slot.Release(assigned);
                Tickets.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------
        // 查询 / 清理
        // ------------------------------------------------------------------

        public int CountTickets(BuildingInstance building, JobType type)
        {
            int count = 0;
            for (int i = 0; i < Tickets.Count; i++)
            {
                var ticket = Tickets[i];
                if (ticket.Completed || ticket.Canceled) continue;
                if (ticket.Building != building || ticket.Type != type) continue;
                count++;
            }
            return count;
        }

        public bool HasOpenTicket(BuildingInstance building, JobType type)
        {
            return CountTickets(building, type) > 0;
        }

        public int OpenTicketCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Tickets.Count; i++)
                {
                    if (Tickets[i].IsOpen) count++;
                }
                return count;
            }
        }

        /// <summary>清掉已失效/已完成的工单，并把占位还回去。</summary>
        public void PruneDeadTickets()
        {
            for (int i = Tickets.Count - 1; i >= 0; i--)
            {
                var ticket = Tickets[i];
                if (ticket.AssignedPal != null) continue;
                if (ticket.Completed || ticket.Canceled || !ticket.IsValid())
                {
                    if (ticket.Slot != null) ticket.Slot.Release();
                    ticket.MarkCanceled();
                    Tickets.RemoveAt(i);
                }
            }
        }
    }
}
