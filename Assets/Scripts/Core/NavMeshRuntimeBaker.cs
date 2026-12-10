using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using PalBaseMVP.Base;

namespace PalBaseMVP.Core
{
    /// <summary>
    /// 运行时 NavMesh 烘焙器（3D 防卡死的第二道保险）。
    ///
    /// 设计取舍：
    /// - 不强制依赖 AI Navigation 包。若项目里有 NavMeshSurface 且已在编辑器里烘焙过，
    ///   这里会自动让位，改用编辑器烘焙结果。
    /// - 否则就用内置的 NavMeshBuilder 手工组装「一整块地面 + 所有建筑/障碍盒」，
    ///   建筑建成或拆除后调用 MarkDirty() 做节流重建。
    /// </summary>
    public class NavMeshRuntimeBaker : MonoBehaviour
    {
        public static NavMeshRuntimeBaker Instance { get; private set; }

        [Header("烘焙范围（世界坐标）")]
        public Vector3 bakeCenter = Vector3.zero;
        public Vector3 bakeSize = new Vector3(140f, 40f, 140f);

        [Header("地面参数")]
        public float groundTopY = 0f;
        public float groundThickness = 0.5f;
        public float groundSize = 120f;

        [Header("重建节流")]
        [Tooltip("收到烘焙请求后最少间隔多少秒才真正重建，避免连续建造时卡顿。")]
        public float rebuildInterval = 0.35f;

        [Header("Agent 体型（对应 NavMeshAgent 默认 Humanoid 参数）")]
        public float agentRadius = 0.4f;
        public float agentHeight = 1.7f;
        public float agentClimb = 0.45f;
        public float agentSlope = 45f;

        readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();

        NavMeshData navMeshData;
        NavMeshDataInstance navMeshInstance;
        bool dirty;
        bool ready;
        bool useExternalBake;
        float timer;

        public bool IsReady { get { return ready; } }

        void Awake()
        {
            Instance = this;

            // Awake 阶段先铺一块只有地面的 NavMesh，保证帕鲁出生就有路可走。
            // 建筑的第二次完整烘焙放到 Start 之后由 dirty 标记触发。
            Rebuild(false);
            dirty = true;
        }

        void Start()
        {
            useExternalBake = HasBakedSurface();
            if (useExternalBake)
            {
                Debug.Log("[PalBaseMVP] 检测到已烘焙的 NavMeshSurface，改用编辑器烘焙结果，运行时烘焙关闭。");
                if (navMeshInstance.valid) navMeshInstance.Remove();
                ready = true;
                enabled = false;
                return;
            }

            Rebuild(true);
        }

        void Update()
        {
            if (!dirty) return;
            timer += Time.unscaledDeltaTime;
            if (timer < rebuildInterval) return;
            timer = 0f;
            dirty = false;
            Rebuild(true);
        }

        void OnDestroy()
        {
            if (navMeshInstance.valid) navMeshInstance.Remove();
            if (Instance == this) Instance = null;
        }

        /// <summary>请求重建（节流后执行）。建造/拆除建筑时调用。</summary>
        public void MarkDirty()
        {
            dirty = true;
        }

        /// <summary>立刻重建一次。</summary>
        public void RebuildImmediate()
        {
            dirty = false;
            timer = 0f;
            Rebuild(true);
        }

        void Rebuild(bool includeBuildings)
        {
            if (useExternalBake) return;

            sources.Clear();

            int walkableArea = NavMesh.GetAreaFromName("Walkable");
            if (walkableArea < 0) walkableArea = 0;
            int blockedArea = NavMesh.GetAreaFromName("Not Walkable");
            if (blockedArea < 0) blockedArea = 1;

            // 1. 地面：一整块厚 Box，顶面正好位于 groundTopY
            AddBoxSource(
                new Vector3(bakeCenter.x, groundTopY - groundThickness * 0.5f, bakeCenter.z),
                new Vector3(groundSize, groundThickness, groundSize),
                walkableArea);

            // 2. 建筑：所有已建成的建筑按占地面挖空
            if (includeBuildings)
            {
                var terminal = BaseTerminal.Instance;
                if (terminal != null)
                {
                    var buildings = terminal.Buildings;
                    for (int i = 0; i < buildings.Count; i++)
                    {
                        var building = buildings[i];
                        if (building == null || !building.IsActive) continue;
                        Vector3 size = building.ObstacleSize;
                        AddBoxSource(building.transform.position + Vector3.up * (size.y * 0.5f), size, blockedArea);
                    }
                }

                // 3. 静态装饰障碍（树、石头）
                var blockers = Object.FindObjectsOfType<NavMeshBlocker>();
                for (int i = 0; i < blockers.Length; i++)
                {
                    var blocker = blockers[i];
                    if (blocker == null) continue;
                    AddBoxSource(blocker.WorldCenter, blocker.WorldSize, blockedArea);
                }
            }

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            settings.agentHeight = agentHeight;
            settings.agentClimb = agentClimb;
            settings.agentSlope = agentSlope;

            Bounds bounds = new Bounds(
                new Vector3(bakeCenter.x, bakeCenter.y + 5f, bakeCenter.z),
                new Vector3(bakeSize.x, bakeSize.y, bakeSize.z));

            if (navMeshInstance.valid) navMeshInstance.Remove();
            navMeshData = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);

            if (navMeshData == null)
            {
                Debug.LogWarning("[PalBaseMVP] NavMesh 烘焙失败（NavMeshBuilder 返回空），帕鲁将无法寻路。");
                ready = false;
                return;
            }

            navMeshInstance = NavMesh.AddNavMeshData(navMeshData);
            ready = navMeshInstance.valid;
        }

        void AddBoxSource(Vector3 worldCenter, Vector3 size, int area)
        {
            if (size.x <= 0.01f || size.y <= 0.01f || size.z <= 0.01f) return;

            NavMeshBuildSource source = new NavMeshBuildSource();
            source.shape = NavMeshBuildSourceShape.Box;
            source.size = size;
            source.area = area;
            source.transform = Matrix4x4.TRS(worldCenter, Quaternion.identity, Vector3.one);
            sources.Add(source);
        }

        /// <summary>通过反射探测 AI Navigation 包里的 NavMeshSurface 是否已经烘焙过数据。</summary>
        static bool HasBakedSurface()
        {
            System.Type surfaceType = System.Type.GetType("Unity.AI.Navigation.NavMeshSurface, Unity.AI.Navigation");
            if (surfaceType == null) return false;

            Object[] found = Object.FindObjectsOfType(surfaceType);
            for (int i = 0; i < found.Length; i++)
            {
                Object obj = found[i];
                if (obj == null) continue;

                Behaviour behaviour = obj as Behaviour;
                if (behaviour != null && !behaviour.enabled) continue;

                PropertyInfo prop = surfaceType.GetProperty("navMeshData", BindingFlags.Public | BindingFlags.Instance);
                if (prop != null && prop.GetValue(obj, null) != null) return true;

                FieldInfo field = surfaceType.GetField("m_NavMeshData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field != null && field.GetValue(obj) != null) return true;
            }
            return false;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.25f);
            Gizmos.DrawWireCube(new Vector3(bakeCenter.x, bakeCenter.y + 5f, bakeCenter.z), bakeSize);
        }
    }
}
