using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Core;
using PalBaseMVP.Data;
using PalBaseMVP.Pal;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Base
{
    /// <summary>
    /// 建筑实例。一份 BuildingRecipeSO 数据驱动出白盒外观、工作槽、生产循环和功能组件。
    ///
    /// 状态机：Blueprint（蓝图待建造）→ Active（已建成）。
    /// 建造进度通过 AddBuildProgress 累积，达到配方工作量后自动 Activate。
    /// </summary>
    public class BuildingInstance : MonoBehaviour
    {
        [Header("数据")]
        public BuildingRecipeSO Recipe;
        public BaseTerminal Terminal;

        [Header("状态")]
        public BuildingState State = BuildingState.Blueprint;
        [Tooltip("累计投入的建造工作量")]
        public float BuildWork;
        [Range(0f, 1f)] public float BuildProgress;

        [Header("工位")]
        public List<WorkSlot> WorkSlots = new List<WorkSlot>();
        public float SlotRadius = 1.8f;

        [Header("外观")]
        public Color bodyColor = Color.gray;
        public Color accentColor = Color.white;

        Transform bodyTransform;
        Transform accentTransform;
        Renderer bodyRenderer;
        Renderer accentRenderer;
        BoxCollider boxCollider;

        Vector3 bodyNominalScale = Vector3.one;
        Vector3 bodyNominalPosition = Vector3.zero;
        Vector3 accentNominalScale = Vector3.one;
        Vector3 accentNominalPosition = Vector3.zero;

        Material bodyMaterial;
        Material accentMaterial;

        readonly List<PalAgent> bedOccupants = new List<PalAgent>();

        /// <summary>用来挖 NavMesh 的障碍盒尺寸。</summary>
        public Vector3 ObstacleSize
        {
            get
            {
                if (Recipe == null) return Vector3.one;
                return new Vector3(Recipe.footprint.x, Recipe.footprint.y, Recipe.footprint.z);
            }
        }

        public bool IsActive
        {
            get { return State == BuildingState.Active; }
        }

        public bool IsBlueprint
        {
            get { return State == BuildingState.Blueprint; }
        }

        public string DisplayName
        {
            get { return Recipe != null ? Recipe.displayName : name; }
        }

        /// <summary>剩余建造工作量。</summary>
        public float RemainingBuildWork
        {
            get
            {
                if (Recipe == null) return 0f;
                return Mathf.Max(0f, Recipe.buildWorkAmount - BuildWork);
            }
        }

        void Awake()
        {
            if (Recipe != null && bodyColor == Color.gray && accentColor == Color.white)
            {
                bodyColor = Recipe.bodyColor;
                accentColor = Recipe.accentColor;
            }
            EnsureVisuals();
            ApplyVisualState();
        }

        // ------------------------------------------------------------------
        // 初始化 / 注册
        // ------------------------------------------------------------------

        /// <summary>由建造器或场景生成器调用，完成数据绑定与初始状态。</summary>
        public void Initialize(BuildingRecipeSO recipe, BaseTerminal terminal, bool completeNow)
        {
            Recipe = recipe;
            Terminal = terminal;
            SlotRadius = recipe != null ? recipe.slotRadius : 1.8f;
            bodyColor = recipe != null ? recipe.bodyColor : Color.gray;
            accentColor = recipe != null ? recipe.accentColor : Color.white;

            if (recipe != null)
            {
                name = "Building_" + recipe.buildingId;
                gameObject.layer = 0;
            }

            if (completeNow)
            {
                BuildWork = recipe != null ? recipe.buildWorkAmount : 0f;
                BuildProgress = 1f;
                State = BuildingState.Active;
                EnsureVisuals();
                EnsureFunctionalComponents();
                CreateSlots();
                ApplyVisualState();
            }
            else
            {
                BuildWork = 0f;
                BuildProgress = 0f;
                State = BuildingState.Blueprint;
                EnsureVisuals();
                // 蓝图也要有工位：建造工单同样需要占一个空位，否则帕鲁永远领不到活
                CreateSlots();
                var colliderRef = GetComponent<Collider>();
                if (colliderRef != null) colliderRef.enabled = false;
                ApplyVisualState();
            }

            if (terminal != null) terminal.RegisterBuilding(this);
        }

        /// <summary>建成那一刻：切状态、建组件、建工位、刷新寻路。</summary>
        public void Activate()
        {
            if (State == BuildingState.Active) return;

            State = BuildingState.Active;
            BuildProgress = 1f;
            if (Recipe != null) BuildWork = Recipe.buildWorkAmount;

            var colliderRef = GetComponent<Collider>();
            if (colliderRef != null) colliderRef.enabled = true;

            EnsureFunctionalComponents();
            CreateSlots();
            ApplyVisualState();

            if (Terminal != null)
            {
                Terminal.OnBuildingActivated(this);
                Terminal.RequestNavMeshRebuild();
            }

            Debug.Log("[PalBaseMVP] 建筑完成：" + DisplayName);
        }

        /// <summary>投入建造工作量，够了就自动建成。</summary>
        public void AddBuildProgress(float workAmount)
        {
            if (State != BuildingState.Blueprint || Recipe == null) return;
            if (workAmount <= 0f) return;

            BuildWork += workAmount;
            BuildProgress = Mathf.Clamp01(BuildWork / Mathf.Max(1f, Recipe.buildWorkAmount));
            ApplyVisualState();

            if (BuildProgress >= 1f) Activate();
        }

        // ------------------------------------------------------------------
        // 工作槽
        // ------------------------------------------------------------------

        /// <summary>按配方的工位数量在建筑外围环形建槽；重复调用不会打断已经站好的帕鲁。</summary>
        public void CreateSlots()
        {
            if (Recipe == null || !Recipe.NeedsWorker)
            {
                WorkSlots.Clear();
                return;
            }

            int count = Mathf.Clamp(Recipe.workSlotCount, 1, 8);

            while (WorkSlots.Count > count) WorkSlots.RemoveAt(WorkSlots.Count - 1);
            for (int i = WorkSlots.Count; i < count; i++) WorkSlots.Add(new WorkSlot(this, i));
        }

        /// <summary>找一个空闲工位；等级筛选交给任务板，这里只要空位。</summary>
        public WorkSlot GetFreeSlot(PalAgent pal)
        {
            for (int i = 0; i < WorkSlots.Count; i++)
            {
                var slot = WorkSlots[i];
                if (slot.IsFree || slot.Occupant == pal) return slot;
            }
            return null;
        }

        public void ReleaseAllSlots()
        {
            for (int i = 0; i < WorkSlots.Count; i++) WorkSlots[i].Release();
        }

        // ------------------------------------------------------------------
        // 床
        // ------------------------------------------------------------------

        public bool IsBed
        {
            get { return Recipe != null && Recipe.isBed; }
        }

        public bool IsBedFull
        {
            get { return bedOccupants.Count > 0; }
        }

        public bool TryOccupyBed(PalAgent pal)
        {
            if (!IsBed || pal == null) return false;
            if (bedOccupants.Contains(pal)) return true;
            if (bedOccupants.Count > 0) return false;

            bedOccupants.Add(pal);
            return true;
        }

        public void ReleaseBed(PalAgent pal)
        {
            if (pal == null) return;
            bedOccupants.Remove(pal);
        }

        public Vector3 SleepPosition
        {
            get { return transform.position + Vector3.up * (ObstacleSize.y + 0.15f); }
        }

        // ------------------------------------------------------------------
        // 生产
        // ------------------------------------------------------------------

        /// <summary>一次生产循环完成，在建筑前方吐出实体掉落物（交给搬运帕鲁入库）。</summary>
        public void ProduceOnce()
        {
            if (Recipe == null || !Recipe.producesResources) return;

            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 spawn = transform.position + forward * (Recipe.footprint.z * 0.5f + 0.9f);
            WorldItemDrop.Spawn(Recipe.producedResource, Mathf.Max(1, Recipe.producedAmount), spawn);
        }

        /// <summary>一次生产需要的工作量（工作速度由帕鲁提供）。</summary>
        public float ProduceDuration
        {
            get { return Recipe != null ? Mathf.Max(0.5f, Recipe.produceDuration) : 6f; }
        }

        // ------------------------------------------------------------------
        // 功能组件
        // ------------------------------------------------------------------

        /// <summary>按配方标记挂上储物/饲料箱等运行时组件（已存在则不重复挂）。</summary>
        public void EnsureFunctionalComponents()
        {
            if (Recipe == null) return;

            if (Recipe.isStorage)
            {
                var chest = GetComponent<StorageChest>();
                if (chest == null) chest = gameObject.AddComponent<StorageChest>();
                chest.Capacity = Mathf.Max(1, Recipe.storageCapacity);
            }
            else if (Recipe.isFeedBox)
            {
                var feedBox = GetComponent<FeedBox>();
                if (feedBox == null) feedBox = gameObject.AddComponent<FeedBox>();
                feedBox.Capacity = Mathf.Max(1, Recipe.storageCapacity);
            }
        }

        // ------------------------------------------------------------------
        // 外观
        // ------------------------------------------------------------------

        /// <summary>
        /// 用基础几何体搭出白盒外观；编辑器生成场景时也会调用。
        /// 幂等：已存在的子节点直接复用，避免运行时在场景里重复堆一层方块。
        /// </summary>
        public void EnsureVisuals()
        {
            Vector3 size = ObstacleSize;

            bodyTransform = FindOrCreateBox("Body", out bodyRenderer);
            accentTransform = FindOrCreateBox("Accent", out accentRenderer);

            // 主体
            bodyTransform.localScale = new Vector3(size.x * 0.92f, size.y * 0.72f, size.z * 0.92f);
            bodyTransform.localPosition = new Vector3(0f, size.y * 0.36f, 0f);

            // 顶部装饰板
            accentTransform.localScale = new Vector3(size.x * 0.98f, Mathf.Max(0.08f, size.y * 0.1f), size.z * 0.98f);
            accentTransform.localPosition = new Vector3(0f, size.y * 0.72f + size.y * 0.05f, 0f);

            ApplyShapeTweak(size);

            bodyNominalScale = bodyTransform.localScale;
            bodyNominalPosition = bodyTransform.localPosition;
            accentNominalScale = accentTransform.localScale;
            accentNominalPosition = accentTransform.localPosition;

            // 建筑自身的碰撞盒（蓝图阶段会被关掉）
            boxCollider = GetComponent<BoxCollider>();
            if (boxCollider == null) boxCollider = gameObject.AddComponent<BoxCollider>();
            boxCollider.size = new Vector3(size.x, size.y, size.z);
            boxCollider.center = new Vector3(0f, size.y * 0.5f, 0f);

            if (Recipe != null)
            {
                bodyColor = Recipe.bodyColor;
                accentColor = Recipe.accentColor;
            }
        }

        /// <summary>不同类别的建筑用不同比例做出区分度，避免全场都是同一个方块。</summary>
        void ApplyShapeTweak(Vector3 size)
        {
            if (Recipe == null || bodyTransform == null) return;

            if (Recipe.isBed)
            {
                bodyTransform.localScale = new Vector3(size.x, 0.22f, size.z);
                bodyTransform.localPosition = new Vector3(0f, 0.11f, 0f);
                accentTransform.localScale = new Vector3(size.x * 0.8f, 0.12f, size.z * 0.72f);
                accentTransform.localPosition = new Vector3(0f, 0.26f, 0f);
            }
            else if (Recipe.isStorage || Recipe.isFeedBox)
            {
                bodyTransform.localScale = new Vector3(size.x * 0.9f, size.y * 0.62f, size.z * 0.9f);
                bodyTransform.localPosition = new Vector3(0f, size.y * 0.31f, 0f);
                accentTransform.localScale = new Vector3(size.x * 0.96f, 0.1f, size.z * 0.96f);
                accentTransform.localPosition = new Vector3(0f, size.y * 0.66f, 0f);
            }
            else if (Recipe.isTerminal)
            {
                bodyTransform.localScale = new Vector3(size.x * 0.5f, size.y * 0.9f, size.z * 0.5f);
                bodyTransform.localPosition = new Vector3(0f, size.y * 0.45f, 0f);
                accentTransform.localScale = new Vector3(size.x * 0.9f, size.y * 0.1f, size.z * 0.9f);
                accentTransform.localPosition = new Vector3(0f, size.y * 0.95f, 0f);
            }
            else if (Recipe.producesResources)
            {
                // 生产建筑：矮一点的主体 + 高出的一块机关
                bodyTransform.localScale = new Vector3(size.x * 0.86f, size.y * 0.5f, size.z * 0.86f);
                bodyTransform.localPosition = new Vector3(0f, size.y * 0.25f, 0f);
                accentTransform.localScale = new Vector3(size.x * 0.34f, size.y * 0.5f, size.z * 0.34f);
                accentTransform.localPosition = new Vector3(0f, size.y * 0.75f, 0f);
            }
        }

        Transform FindOrCreateBox(string childName, out Renderer renderer)
        {
            Transform existing = transform.Find(childName);
            if (existing != null)
            {
                renderer = existing.GetComponent<Renderer>();
                return existing;
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = childName;
            go.transform.SetParent(transform, false);

            var childCollider = go.GetComponent<Collider>();
            if (childCollider != null) SafeDestroy(childCollider);

            renderer = go.GetComponent<Renderer>();
            return go.transform;
        }

        /// <summary>按状态刷新尺寸/颜色/碰撞：蓝图阶段随进度"长高"，建成后还原配方外观。</summary>
        public void ApplyVisualState()
        {
            if (bodyTransform == null) return;

            if (State == BuildingState.Blueprint)
            {
                float grow = Mathf.Lerp(0.18f, 1f, Mathf.Clamp01(BuildProgress));

                bodyTransform.localScale = new Vector3(bodyNominalScale.x, Mathf.Max(0.05f, bodyNominalScale.y * grow), bodyNominalScale.z);
                bodyTransform.localPosition = new Vector3(bodyNominalPosition.x, bodyNominalPosition.y * grow, bodyNominalPosition.z);

                accentTransform.localScale = new Vector3(accentNominalScale.x, Mathf.Max(0.05f, accentNominalScale.y * grow), accentNominalScale.z);
                accentTransform.localPosition = new Vector3(accentNominalPosition.x, accentNominalPosition.y * grow, accentNominalPosition.z);

                SetColors(new Color(0.42f, 0.72f, 0.92f), new Color(0.82f, 0.94f, 1f));
            }
            else
            {
                bodyTransform.localScale = bodyNominalScale;
                bodyTransform.localPosition = bodyNominalPosition;
                accentTransform.localScale = accentNominalScale;
                accentTransform.localPosition = accentNominalPosition;

                SetColors(Recipe != null ? Recipe.bodyColor : bodyColor,
                          Recipe != null ? Recipe.accentColor : accentColor);
            }

            if (boxCollider != null) boxCollider.enabled = State == BuildingState.Active;
        }

        /// <summary>材质只创建一次，后续只改颜色，避免建造进度刷新时不断产生新材质。</summary>
        void SetColors(Color body, Color accent)
        {
            if (bodyRenderer != null)
            {
                bodyMaterial = MaterialLibrary.EnsureMaterial(bodyRenderer, ref bodyMaterial, body, "BldBody");
            }

            if (accentRenderer != null)
            {
                accentMaterial = MaterialLibrary.EnsureMaterial(accentRenderer, ref accentMaterial, accent, "BldAccent");
            }
        }

        static void SafeDestroy(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }

        /// <summary>拆除时用：先从据点注销，再销毁。</summary>
        public void DestroySafe()
        {
            if (Terminal != null)
            {
                Terminal.UnregisterBuilding(this);
                Terminal.RequestNavMeshRebuild();
            }
            SafeDestroy(gameObject);
        }

        void OnDrawGizmos()
        {
            if (Recipe == null) return;

            Vector3 size = ObstacleSize;
            Gizmos.color = State == BuildingState.Active
                ? new Color(0.2f, 0.9f, 0.5f, 0.35f)
                : new Color(0.3f, 0.7f, 1f, 0.35f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * size.y * 0.5f, size);

            // 工位
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.5f);
            for (int i = 0; i < WorkSlots.Count; i++)
            {
                Gizmos.DrawSphere(WorkSlots[i].StandPosition, 0.12f);
            }
        }
    }
}
