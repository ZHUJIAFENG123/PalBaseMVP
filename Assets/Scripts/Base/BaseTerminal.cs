using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using PalBaseMVP.Core;
using PalBaseMVP.Jobs;
using PalBaseMVP.Pal;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Base
{
    /// <summary>
    /// 帕鲁终端：整个据点的权威入口。
    ///
    /// 后面要接 FishNet / Mirror 联机时，只需要把这个类变成 NetworkBehaviour，
    /// 让建筑列表、库存、任务板的修改都走服务器权威，表现层不用改。
    /// </summary>
    public class BaseTerminal : MonoBehaviour
    {
        public static BaseTerminal Instance { get; private set; }

        [Header("基地范围")]
        [Tooltip("建造与工作的有效半径（米）")]
        public float buildRadius = 25f;

        [Header("子系统（自动补齐）")]
        public JobBoard Jobs;
        public BaseStorageManager Storage;

        [Header("注册表")]
        public List<BuildingInstance> Buildings = new List<BuildingInstance>();
        public List<PalAgent> Pals = new List<PalAgent>();

        [Header("外观")]
        public Material bodyMaterial;

        [Header("调试")]
        public bool logEvents;

        /// <summary>据点内任何影响 HUD 的变化。</summary>
        public event Action Changed;

        void Awake()
        {
            Instance = this;
            EnsureSystems();

            if (bodyMaterial == null) bodyMaterial = MaterialLibrary.Create(new Color(0.25f, 0.72f, 0.95f), "TerminalBody");
        }

        void Start()
        {
            ReconcileSceneObjects();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>补齐子系统的引用（AddComponent 后立刻可用）。</summary>
        public void EnsureSystems()
        {
            if (Jobs == null)
            {
                Jobs = GetComponent<JobBoard>();
                if (Jobs == null) Jobs = gameObject.AddComponent<JobBoard>();
            }
            Jobs.Terminal = this;

            if (Storage == null)
            {
                Storage = GetComponent<BaseStorageManager>();
                if (Storage == null) Storage = gameObject.AddComponent<BaseStorageManager>();
            }
            Storage.Terminal = this;
        }

        /// <summary>
        /// 启动时对场景里手工摆放的建筑/帕鲁做一次对账，
        /// 保证它们都在注册表里且都挂在同一个终端下。
        /// </summary>
        public void ReconcileSceneObjects()
        {
            var allBuildings = FindObjectsOfType<BuildingInstance>();
            for (int i = 0; i < allBuildings.Length; i++)
            {
                var building = allBuildings[i];
                if (building == null) continue;
                if (building.Terminal == null) building.Terminal = this;
                if (!Buildings.Contains(building)) Buildings.Add(building);
                if (building.IsActive) building.EnsureFunctionalComponents();
            }

            var allPals = FindObjectsOfType<PalAgent>();
            for (int i = 0; i < allPals.Length; i++)
            {
                var pal = allPals[i];
                if (pal == null) continue;
                if (pal.Terminal == null) pal.Terminal = this;
                if (!Pals.Contains(pal)) Pals.Add(pal);
            }

            Storage.MarkDirty();
            Jobs.PublishBuildingJobs();
            RaiseChanged();
        }

        // ------------------------------------------------------------------
        // 注册
        // ------------------------------------------------------------------

        public void RegisterBuilding(BuildingInstance building)
        {
            if (building == null) return;
            if (Buildings.Contains(building)) return;

            Buildings.Add(building);
            OnBuildingRegistered(building);
        }

        public void UnregisterBuilding(BuildingInstance building)
        {
            if (building == null) return;
            if (!Buildings.Remove(building)) return;

            if (Jobs != null) Jobs.CancelTicketsFor(building);
            if (Storage != null) Storage.MarkDirty();

            ReleaseClaimedSlots(building);
            RaiseChanged();
        }

        /// <summary>建筑注册后：刷新仓库、补工单、刷新 HUD。</summary>
        public void OnBuildingRegistered(BuildingInstance building)
        {
            if (Storage != null) Storage.MarkDirty();
            if (Jobs != null) Jobs.PublishBuildingJobs();
            RaiseChanged();

            if (logEvents) Debug.Log("[PalBaseMVP] 注册建筑：" + (building != null ? building.DisplayName : "null"));
        }

        /// <summary>建筑建成后：刷新寻路、补工单、刷新 HUD。</summary>
        public void OnBuildingActivated(BuildingInstance building)
        {
            if (Storage != null) Storage.MarkDirty();
            if (Jobs != null) Jobs.PublishBuildingJobs();
            RequestNavMeshRebuild();
            RaiseChanged();

            if (logEvents) Debug.Log("[PalBaseMVP] 建筑建成：" + (building != null ? building.DisplayName : "null"));
        }

        public void RegisterPal(PalAgent pal)
        {
            if (pal == null) return;
            if (Pals.Contains(pal)) return;
            Pals.Add(pal);
            RaiseChanged();
        }

        public void UnregisterPal(PalAgent pal)
        {
            if (pal == null) return;
            if (Pals.Remove(pal)) RaiseChanged();
        }

        void ReleaseClaimedSlots(BuildingInstance building)
        {
            for (int i = 0; i < building.WorkSlots.Count; i++)
            {
                var occupant = building.WorkSlots[i].Occupant;
                building.WorkSlots[i].Release();
                if (occupant != null) occupant.ReleaseCurrentJob();
            }
        }

        // ------------------------------------------------------------------
        // 查询
        // ------------------------------------------------------------------

        public bool IsInsideRadius(Vector3 worldPosition)
        {
            Vector3 delta = worldPosition - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= buildRadius * buildRadius;
        }

        public int ActiveBuildingCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Buildings.Count; i++)
                {
                    if (Buildings[i] != null && Buildings[i].IsActive) count++;
                }
                return count;
            }
        }

        public BuildingInstance FindNearestBuilding(Vector3 worldPosition, float maxDistance)
        {
            BuildingInstance best = null;
            float bestDistance = maxDistance;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var building = Buildings[i];
                if (building == null) continue;

                float distance = Vector3.Distance(worldPosition, building.transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = building;
                }
            }
            return best;
        }

        /// <summary>找一张有空位的床（每张床睡一只帕鲁）。</summary>
        public BuildingInstance FindBedFor(PalAgent pal)
        {
            BuildingInstance best = null;
            float bestDistance = float.MaxValue;
            Vector3 palPosition = pal != null ? pal.transform.position : transform.position;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var building = Buildings[i];
                if (building == null || !building.IsActive || !building.IsBed) continue;
                if (building.IsBedFull && !IsPalInBed(building, pal)) continue;

                float distance = Vector3.Distance(palPosition, building.transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = building;
                }
            }
            return best;
        }

        static bool IsPalInBed(BuildingInstance bed, PalAgent pal)
        {
            return false;
        }

        /// <summary>脱困用的安全落点：终端附近、贴在地面上、在 NavMesh 上。</summary>
        public Vector3 GetSafePoint()
        {
            Vector3 origin = transform.position;
            Vector3 candidate = origin + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0f, UnityEngine.Random.Range(-3f, 3f));

            NavMeshHit hit;
            if (NavMesh.SamplePosition(candidate, out hit, 8f, NavMesh.AllAreas)) return hit.position;
            if (NavMesh.SamplePosition(origin, out hit, 12f, NavMesh.AllAreas)) return hit.position;
            return origin;
        }

        public void RequestNavMeshRebuild()
        {
            var baker = NavMeshRuntimeBaker.Instance;
            if (baker != null) baker.MarkDirty();
        }

        public void RaiseChanged()
        {
            if (Changed != null) Changed();
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 0.95f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, buildRadius);
        }
    }
}
