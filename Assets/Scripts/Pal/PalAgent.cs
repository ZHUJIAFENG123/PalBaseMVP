using System;
using UnityEngine;
using UnityEngine.AI;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Data;
using PalBaseMVP.Jobs;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Pal
{
    /// <summary>
    /// 帕鲁本体：状态机 + 寻路 + 认领工单 + 饥饿/SAN 照料。
    ///
    /// 五个核心状态（对应设计方案）：
    ///   空闲 → 前往工作 → 工作中 → 需要照料 → 睡觉
    /// 玩家抱起时额外进入 Carried，扔出去时由 PalCarryInteraction 接管。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PalAgent : MonoBehaviour
    {
        /// <summary>移动目的，决定到达之后做什么。</summary>
        enum MovePurpose
        {
            None,
            ToJob,
            ToDrop,
            ToStorage,
            ToFeedBox,
            ToBed,
            Wander
        }

        [Header("身份")]
        public string palName = "帕鲁";
        public PalSpeciesSO species;
        public TraitSO[] traits = new TraitSO[0];

        [Header("引用（为空则自动查找）")]
        public BaseTerminal Terminal;
        public PalStats stats = new PalStats();
        public PalCarryInteraction Carry;

        [Header("行为参数")]
        [Tooltip("多久找一次活")]
        public float workSearchInterval = 0.6f;

        [Tooltip("空闲乱逛半径")]
        public float wanderRadius = 5f;

        [Tooltip("判定到达目的地的距离")]
        public float arriveDistance = 1.8f;

        [Tooltip("一颗浆果恢复多少饱食度")]
        public float feedPerBerry = 35f;

        [Tooltip("SAN 低于多少回床睡觉")]
        public float sleepSanityThreshold = 30f;

        [Tooltip("SAN 恢复到多少才起床")]
        public float wakeSanityThreshold = 70f;

        [Tooltip("睡在床上每秒回 SAN")]
        public float bedRecoverPerSecond = 8f;

        [Tooltip("地上打盹每秒回 SAN")]
        public float groundRecoverPerSecond = 3f;

        [Header("外观")]
        public Color bodyColor = new Color(0.98f, 0.85f, 0.45f);
        public Color accentColor = new Color(0.95f, 0.55f, 0.35f);

        // ------------------------------------------------------------------
        // 对外状态
        // ------------------------------------------------------------------

        public PalState State { get; private set; }
        public JobTicket CurrentTicket { get; private set; }
        public WorkSlot CurrentSlot { get; private set; }
        public CareTask ActiveCareTask { get; private set; }

        public bool IsCarried
        {
            get { return Carry != null && Carry.IsCarried; }
        }

        public bool IsThrowing
        {
            get { return Carry != null && Carry.IsThrowing; }
        }

        public bool IsWorking
        {
            get { return State == PalState.Working; }
        }

        public bool ShouldBeMoving
        {
            get
            {
                return State == PalState.MoveToJob
                       && movePurpose != MovePurpose.None
                       && !IsCarried
                       && !IsThrowing;
            }
        }

        public string DisplayName
        {
            get { return string.IsNullOrEmpty(palName) ? "帕鲁" : palName; }
        }

        /// <summary>头顶气泡 / 日志用的消息通道。</summary>
        public event Action<PalAgent, string> Message;

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        NavMeshAgent agent;

        MovePurpose movePurpose = MovePurpose.None;
        Vector3 moveTarget;
        float workTimer;
        float idleTimer;
        float careTimer;

        WorldItemDrop carriedDrop;
        ResourceType carriedType;
        int carriedAmount;
        StorageContainerBase depositTarget;
        FeedBox careFeedBox;
        BuildingInstance bedOccupied;

        GameObject carryVisual;
        Transform bodyTransform;
        Material bodyMaterial;
        Material accentMaterial;
        Material carryMaterial;

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (Carry == null) Carry = GetComponent<PalCarryInteraction>();
            if (Carry == null) Carry = gameObject.AddComponent<PalCarryInteraction>();
            Carry.Setup(this);

            if (Terminal == null) Terminal = BaseTerminal.Instance;

            stats.traits = traits;
            stats.ApplySpecies(species);

            EnsureCollider();
            EnsureVisuals();
            ConfigureAgent();
            EnsureCarryVisual();

            State = PalState.Idle;
        }

        void Start()
        {
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal != null) Terminal.RegisterPal(this);
        }

        void OnDestroy()
        {
            if (Terminal != null) Terminal.UnregisterPal(this);
        }

        // ------------------------------------------------------------------
        // 每帧
        // ------------------------------------------------------------------

        void Update()
        {
            float deltaTime = Time.deltaTime;

            if (IsCarried || IsThrowing)
            {
                return;
            }

            stats.Tick(deltaTime, State == PalState.Working);
            UpdateAgentSpeed();

            switch (State)
            {
                case PalState.Idle:
                    UpdateIdle(deltaTime);
                    break;
                case PalState.MoveToJob:
                    UpdateMove(deltaTime);
                    break;
                case PalState.Working:
                    UpdateWorking(deltaTime);
                    break;
                case PalState.NeedCare:
                    UpdateNeedCare(deltaTime);
                    break;
                case PalState.Sleeping:
                    UpdateSleeping(deltaTime);
                    break;
            }
        }

        void UpdateAgentSpeed()
        {
            if (agent == null || !agent.enabled) return;

            float baseSpeed = species != null ? species.moveSpeed : 3.6f;
            agent.speed = baseSpeed * stats.MoveSpeedMultiplier;
        }

        // ------------------------------------------------------------------
        // 空闲
        // ------------------------------------------------------------------

        void UpdateIdle(float deltaTime)
        {
            // 饿了先吃饭
            if (stats.IsHungry && TryStartEating()) return;

            // 晚上找地方睡
            if (IsNight() && stats.sanity < stats.MaxSanity * 0.95f)
            {
                StartSleeping();
                return;
            }

            // SAN 太低就去休息
            if (stats.sanity <= sleepSanityThreshold)
            {
                StartSleeping();
                return;
            }

            idleTimer += deltaTime;
            if (idleTimer < workSearchInterval) return;
            idleTimer = 0f;

            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null || Terminal.Jobs == null) return;

            JobTicket ticket = Terminal.Jobs.RequestJob(this);
            if (ticket != null)
            {
                AcceptTicket(ticket);
                return;
            }

            Wander();
        }

        void Wander()
        {
            Vector3 origin = Terminal != null ? Terminal.transform.position : transform.position;
            Vector3 random = origin + new Vector3(
                UnityEngine.Random.Range(-wanderRadius, wanderRadius),
                0f,
                UnityEngine.Random.Range(-wanderRadius, wanderRadius));

            NavMeshHit hit;
            if (!NavMesh.SamplePosition(random, out hit, 6f, NavMesh.AllAreas)) return;
            if (Vector3.Distance(transform.position, hit.position) < 1.5f) return;

            BeginMove(hit.position, MovePurpose.Wander);
        }

        // ------------------------------------------------------------------
        // 移动
        // ------------------------------------------------------------------

        void BeginMove(Vector3 target, MovePurpose purpose)
        {
            movePurpose = purpose;
            moveTarget = target;
            State = PalState.MoveToJob;

            if (agent == null) return;
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = false;
                agent.SetDestination(target);
            }
        }

        void UpdateMove(float deltaTime)
        {
            if (movePurpose == MovePurpose.ToJob && CurrentTicket != null && !CurrentTicket.IsValid())
            {
                AbandonCurrentJob("工单失效");
                return;
            }

            if (!HasArrived()) return;

            OnArrived();
        }

        bool HasArrived()
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            {
                return Vector3.Distance(transform.position, moveTarget) <= arriveDistance;
            }

            if (agent.pathPending) return false;

            float remaining = agent.remainingDistance;
            if (remaining > arriveDistance) return false;

            return true;
        }

        void OnArrived()
        {
            var purpose = movePurpose;
            movePurpose = MovePurpose.None;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            switch (purpose)
            {
                case MovePurpose.ToJob:
                    StartWorking();
                    break;
                case MovePurpose.ToDrop:
                    PickUpDrop();
                    break;
                case MovePurpose.ToStorage:
                    DepositCarried();
                    break;
                case MovePurpose.ToFeedBox:
                    EatAtFeedBox();
                    break;
                case MovePurpose.ToBed:
                    EnterBed();
                    break;
                default:
                    State = PalState.Idle;
                    break;
            }
        }

        public void RepathCurrentTarget()
        {
            if (agent == null) return;
            if (!agent.enabled || !agent.isOnNavMesh) return;
            if (movePurpose == MovePurpose.None) return;

            agent.ResetPath();
            agent.SetDestination(moveTarget);
        }

        public void WarpTo(Vector3 worldPosition)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(worldPosition);
            }
            else
            {
                transform.position = worldPosition;
            }

            if (State == PalState.MoveToJob) RepathCurrentTarget();
        }

        // ------------------------------------------------------------------
        // 工作
        // ------------------------------------------------------------------

        void AcceptTicket(JobTicket ticket)
        {
            CurrentTicket = ticket;
            CurrentSlot = ticket.Slot;
            ActiveCareTask = CareTask.None;

            switch (ticket.Type)
            {
                case JobType.Haul:
                    if (ticket.Drop == null)
                    {
                        AbandonCurrentJob("掉落物不存在");
                        return;
                    }
                    BeginMove(ticket.Drop.transform.position, MovePurpose.ToDrop);
                    break;

                default:
                    BeginMove(ticket.GetWorkPosition(), MovePurpose.ToJob);
                    break;
            }
        }

        void StartWorking()
        {
            if (CurrentTicket == null)
            {
                State = PalState.Idle;
                return;
            }

            workTimer = 0f;
            State = PalState.Working;
            FaceTowards(CurrentTicket.GetWorkPosition());
        }

        void UpdateWorking(float deltaTime)
        {
            if (CurrentTicket == null || !CurrentTicket.IsValid())
            {
                AbandonCurrentJob("工单失效");
                return;
            }

            workTimer += deltaTime * stats.WorkSpeedMultiplier;
            if (workTimer < CurrentTicket.Duration) return;

            FinishCurrentTicket();
        }

        void FinishCurrentTicket()
        {
            var ticket = CurrentTicket;
            if (ticket == null) return;

            switch (ticket.Type)
            {
                case JobType.Build:
                    if (ticket.Building != null) ticket.Building.AddBuildProgress(ticket.BuildChunk);
                    break;
                case JobType.Production:
                case JobType.Manual:
                    if (ticket.Building != null) ticket.Building.ProduceOnce();
                    break;
            }

            CurrentTicket = null;
            CurrentSlot = null;
            State = PalState.Idle;
            workTimer = 0f;

            if (Terminal != null && Terminal.Jobs != null) Terminal.Jobs.CompleteTicket(ticket);
        }

        /// <summary>本帧应该推进的工作量，供 HUD 显示进度条。</summary>
        public float CurrentWorkProgress
        {
            get
            {
                if (CurrentTicket == null || CurrentTicket.Duration <= 0f) return 0f;
                return Mathf.Clamp01(workTimer / CurrentTicket.Duration);
            }
        }

        // ------------------------------------------------------------------
        // 搬运
        // ------------------------------------------------------------------

        void PickUpDrop()
        {
            if (CurrentTicket == null || CurrentTicket.Drop == null)
            {
                AbandonCurrentJob("没有掉落物");
                return;
            }

            var drop = CurrentTicket.Drop;

            if (drop.IsPickedUp && drop.Carrier != this)
            {
                AbandonCurrentJob("被别人捡走了");
                return;
            }

            carriedDrop = drop;
            carriedType = drop.resource;
            carriedAmount = drop.amount;

            // 注意：这会取消这条搬运工单，但不会让本帕鲁停下，接着往仓库送
            drop.OnPickedUp(this);
            CurrentTicket = null;
            CurrentSlot = null;

            ShowCarryVisual(carriedType);

            if (Terminal == null) Terminal = BaseTerminal.Instance;
            depositTarget = Terminal != null && Terminal.Storage != null
                ? Terminal.Storage.FindDepositTarget(carriedType, transform.position)
                : null;

            if (depositTarget == null)
            {
                ReturnCarried();
                return;
            }

            BeginMove(depositTarget.transform.position, MovePurpose.ToStorage);
        }

        void DepositCarried()
        {
            if (carriedDrop == null)
            {
                State = PalState.Idle;
                return;
            }

            ResourceType type = carriedType;
            int amount = carriedAmount;
            var drop = carriedDrop;

            carriedDrop = null;
            carriedAmount = 0;
            depositTarget = null;
            HideCarryVisual();

            if (Terminal != null && Terminal.Storage != null)
            {
                Terminal.Storage.Deposit(type, amount, transform.position);
            }

            if (drop != null) drop.Consume(amount);

            State = PalState.Idle;
            OnPalMessage("送到仓库：" + type.ToChinese() + " ×" + amount);
        }

        void ReturnCarried()
        {
            var drop = carriedDrop;
            carriedDrop = null;
            carriedAmount = 0;
            depositTarget = null;
            HideCarryVisual();

            if (drop != null)
            {
                Vector3 forward = transform.forward * 0.8f;
                drop.DropBack(transform.position + forward);
            }

            State = PalState.Idle;
            OnPalMessage("仓库满了，先放下");
        }

        // ------------------------------------------------------------------
        // 照料
        // ------------------------------------------------------------------

        bool TryStartEating()
        {
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null || Terminal.Storage == null) return false;

            FeedBox feedBox = Terminal.Storage.FindFeedBoxWithFood(transform.position);
            if (feedBox == null) return false;

            careFeedBox = feedBox;
            ActiveCareTask = CareTask.Eat;
            BeginMove(feedBox.transform.position, MovePurpose.ToFeedBox);
            return true;
        }

        void EatAtFeedBox()
        {
            int eaten = careFeedBox != null ? careFeedBox.TakeFood(1) : 0;
            careFeedBox = null;
            ActiveCareTask = CareTask.None;

            if (eaten > 0)
            {
                stats.Feed(feedPerBerry);
                OnPalMessage("吃饭 +" + Mathf.RoundToInt(feedPerBerry) + " 饱食度");
            }

            State = PalState.Idle;
        }

        void StartSleeping()
        {
            ActiveCareTask = CareTask.Sleep;

            BuildingInstance bed = Terminal != null ? Terminal.FindBedFor(this) : null;
            if (bed != null && bed.TryOccupyBed(this))
            {
                bedOccupied = bed;
                ActiveCareTask = CareTask.Sleep;
                BeginMove(bed.SleepPosition, MovePurpose.ToBed);
                return;
            }

            // 没床就原地打盹
            bedOccupied = null;
            State = PalState.Sleeping;
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }

        void EnterBed()
        {
            if (bedOccupied != null)
            {
                transform.position = bedOccupied.SleepPosition;
            }
            State = PalState.Sleeping;
        }

        void UpdateSleeping(float deltaTime)
        {
            float recover = bedOccupied != null ? bedRecoverPerSecond : groundRecoverPerSecond;
            stats.RestoreSanity(recover * deltaTime);

            bool restedEnough = stats.sanity >= wakeSanityThreshold;
            bool hungry = stats.IsHungry;

            if (restedEnough || hungry)
            {
                WakeUp();
            }
        }

        void WakeUp()
        {
            if (bedOccupied != null)
            {
                bedOccupied.ReleaseBed(this);
                bedOccupied = null;
            }

            ActiveCareTask = CareTask.None;
            State = PalState.Idle;
        }

        void UpdateNeedCare(float deltaTime)
        {
            careTimer += deltaTime;
            if (careTimer < 0.5f) return;
            careTimer = 0f;

            if (stats.IsHungry && TryStartEating()) return;
            if (stats.sanity <= sleepSanityThreshold) StartSleeping();
            else State = PalState.Idle;
        }

        // ------------------------------------------------------------------
        // 抱起 / 扔出
        // ------------------------------------------------------------------

        /// <summary>被玩家抱起：先释放手上的活，切到 Carried。</summary>
        public void NotifyPickedUp()
        {
            ReleaseCurrentJob();
            State = PalState.Carried;
            OnPalMessage("被抱起来了");
        }

        /// <summary>落到地上：就近找设施直接指派，找不到就回空闲。</summary>
        public void NotifyLanded()
        {
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            State = PalState.Idle;

            if (Terminal == null) return;

            BuildingInstance building = Terminal.FindNearestBuilding(transform.position, 4.5f);
            if (building != null)
            {
                ForceAssignTo(building);
                return;
            }

            OnPalMessage("落地");
        }

        /// <summary>直接把这只帕鲁指派到某个设施上（抱摔派活）。</summary>
        public void ForceAssignTo(BuildingInstance building)
        {
            if (building == null) return;
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null || Terminal.Jobs == null) return;

            ReleaseCurrentJob();

            JobTicket ticket = Terminal.Jobs.CreateManualTicket(building, null, this);
            if (ticket == null)
            {
                OnPalMessage(building.DisplayName + " 没空位了");
                State = PalState.Idle;
                return;
            }

            CurrentTicket = ticket;
            CurrentSlot = ticket.Slot;
            ActiveCareTask = CareTask.None;
            BeginMove(ticket.GetWorkPosition(), MovePurpose.ToJob);
            OnPalMessage("被派去 " + building.DisplayName);
        }

        /// <summary>放下手上的活并清空工位（睡觉、被抱走、工单失效都走这里）。</summary>
        public void ReleaseCurrentJob()
        {
            if (CurrentTicket != null && Terminal != null && Terminal.Jobs != null)
            {
                Terminal.Jobs.Release(CurrentTicket);
            }
            CurrentTicket = null;

            if (CurrentSlot != null)
            {
                CurrentSlot.Release(this);
                CurrentSlot = null;
            }

            if (bedOccupied != null)
            {
                bedOccupied.ReleaseBed(this);
                bedOccupied = null;
            }

            if (carriedDrop != null)
            {
                ReturnCarried();
            }

            movePurpose = MovePurpose.None;
            workTimer = 0f;

            if (State != PalState.Carried) State = PalState.Idle;
        }

        void AbandonCurrentJob(string reason)
        {
            // 只放弃自己这一张，不要牵连同建筑上其他帕鲁的工单
            if (Terminal != null && Terminal.Jobs != null && CurrentTicket != null)
            {
                Terminal.Jobs.Release(CurrentTicket);
            }

            ReleaseCurrentJob();
            OnPalMessage(reason);
        }

        // ------------------------------------------------------------------
        // 工具
        // ------------------------------------------------------------------

        bool IsNight()
        {
            return DayNightCycle.Instance != null && DayNightCycle.Instance.IsNight;
        }

        void FaceTowards(Vector3 worldPosition)
        {
            Vector3 direction = worldPosition - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        public void OnPalMessage(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (Message != null) Message(this, text);
        }

        // ------------------------------------------------------------------
        // 表现
        // ------------------------------------------------------------------

        void ConfigureAgent()
        {
            if (agent == null) return;

            agent.speed = species != null ? species.moveSpeed : 3.6f;
            agent.acceleration = 14f;
            agent.angularSpeed = 720f;
            agent.stoppingDistance = 0.35f;
            agent.radius = 0.4f;
            agent.height = 0.9f;
            agent.baseOffset = 0f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        }

        void EnsureCollider()
        {
            if (GetComponent<Collider>() != null) return;

            var capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.45f, 0f);
            capsule.height = 0.9f;
            capsule.radius = 0.35f;
        }

        void EnsureVisuals()
        {
            float width = species != null ? species.bodyWidth : 0.7f;
            float height = species != null ? species.bodyHeight : 0.55f;

            bodyTransform = transform.Find("Body");
            if (bodyTransform == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Body";
                var childCollider = go.GetComponent<Collider>();
                if (childCollider != null) SafeDestroy(childCollider);
                go.transform.SetParent(transform, false);
                bodyTransform = go.transform;
            }

            bodyTransform.localScale = new Vector3(width, height, width * 1.05f);
            bodyTransform.localPosition = new Vector3(0f, height * 0.5f + 0.09f, 0f);

            var renderer = bodyTransform.GetComponent<Renderer>();
            if (renderer != null)
            {
                Color target = species != null ? species.bodyColor : bodyColor;
                bodyMaterial = MaterialLibrary.EnsureMaterial(renderer, ref bodyMaterial, target, "PalBody");
            }

            EnsureEyes(width, height);
        }

        void EnsureEyes(float width, float height)
        {
            Transform eyes = transform.Find("Eyes");
            if (eyes == null)
            {
                var holder = new GameObject("Eyes");
                holder.transform.SetParent(transform, false);
                eyes = holder.transform;
            }

            Color eyeColor = species != null ? species.accentColor : accentColor;

            for (int i = 0; i < 2; i++)
            {
                string eyeName = i == 0 ? "EyeL" : "EyeR";
                Transform eye = eyes.Find(eyeName);
                if (eye == null)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = eyeName;
                    var childCollider = go.GetComponent<Collider>();
                    if (childCollider != null) SafeDestroy(childCollider);
                    go.transform.SetParent(eyes, false);
                    eye = go.transform;
                }

                eye.localScale = new Vector3(width * 0.14f, height * 0.2f, 0.08f);
                eye.localPosition = new Vector3((i == 0 ? -1f : 1f) * width * 0.24f, height * 0.62f, width * 0.5f);

                var renderer = eye.GetComponent<Renderer>();
                if (renderer != null)
                {
                    accentMaterial = MaterialLibrary.EnsureMaterial(renderer, ref accentMaterial, eyeColor, "PalEye");
                }
            }
        }

        void EnsureCarryVisual()
        {
            if (carryVisual != null) return;

            carryVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            carryVisual.name = "CarryVisual";
            var childCollider = carryVisual.GetComponent<Collider>();
            if (childCollider != null) SafeDestroy(childCollider);
            carryVisual.transform.SetParent(transform, false);
            carryVisual.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
            carryVisual.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            carryVisual.SetActive(false);
        }

        void ShowCarryVisual(ResourceType type)
        {
            EnsureCarryVisual();
            if (carryVisual == null) return;

            carryVisual.SetActive(true);
            var renderer = carryVisual.GetComponent<Renderer>();
            if (renderer != null)
            {
                carryMaterial = MaterialLibrary.EnsureMaterial(renderer, ref carryMaterial, MaterialLibrary.ColorOf(type), "PalCarry");
            }
        }

        void HideCarryVisual()
        {
            if (carryVisual != null) carryVisual.SetActive(false);
        }

        /// <summary>编辑器生成场景时也调用一次，保证白盒外观已经搭好。</summary>
        public void BuildVisualsNow()
        {
            EnsureCollider();
            EnsureVisuals();
            EnsureCarryVisual();
        }

        static void SafeDestroy(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
