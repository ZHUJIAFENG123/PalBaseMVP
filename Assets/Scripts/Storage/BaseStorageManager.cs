using System;
using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;

namespace PalBaseMVP.Storage
{
    /// <summary>
    /// 据点共享仓库。
    ///
    /// 核心体验点：基地内所有工作台共享储物箱里的材料，玩家和帕鲁都不用跑来跑去翻箱子。
    /// 建造扣材料、生产放产物、帕鲁吃饭，全部通过这个入口读写。
    /// </summary>
    public class BaseStorageManager : MonoBehaviour
    {
        public BaseTerminal Terminal;

        readonly List<StorageContainerBase> containers = new List<StorageContainerBase>();
        readonly List<ItemStack> displayBuffer = new List<ItemStack>();

        bool listDirty = true;

        /// <summary>仓库总内容变化时触发（HUD 刷新用）。</summary>
        public event Action OnStorageChanged;

        public IReadOnlyList<StorageContainerBase> Containers
        {
            get
            {
                EnsureContainers();
                return containers;
            }
        }

        public void MarkDirty()
        {
            listDirty = true;
            RaiseChanged();
        }

        public void RaiseChanged()
        {
            if (OnStorageChanged != null) OnStorageChanged();
        }

        /// <summary>资源变化时调用（内容变了但容器列表未必变，直接广播即可）。</summary>
        void EnsureContainers()
        {
            if (!listDirty) return;

            listDirty = false;
            containers.Clear();

            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null) return;

            var buildings = Terminal.Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                var building = buildings[i];
                if (building == null || !building.IsActive) continue;

                var container = building.GetComponent<StorageContainerBase>();
                if (container != null && !containers.Contains(container)) containers.Add(container);
            }
        }

        /// <summary>某类资源在整个据点里的总量。</summary>
        public int GetTotal(ResourceType type)
        {
            EnsureContainers();
            int total = 0;
            for (int i = 0; i < containers.Count; i++)
            {
                if (!containers[i].Accepts(type)) continue;
                total += containers[i].GetAmount(type);
            }
            return total;
        }

        /// <summary>食物总量（浆果），HUD 与吃饭逻辑用。</summary>
        public int GetFoodTotal()
        {
            return GetTotal(ResourceType.Berry);
        }

        /// <summary>是否有足够材料支付一份配方。</summary>
        public bool CanAfford(ItemStack[] cost)
        {
            if (cost == null || cost.Length == 0) return true;
            for (int i = 0; i < cost.Length; i++)
            {
                if (cost[i].amount <= 0) continue;
                if (GetTotal(cost[i].type) < cost[i].amount) return false;
            }
            return true;
        }

        /// <summary>原子扣材料：材料不够时不扣任何东西。</summary>
        public bool TryConsume(ItemStack[] cost)
        {
            if (!CanAfford(cost)) return false;
            if (cost == null || cost.Length == 0) return true;

            EnsureContainers();
            for (int i = 0; i < cost.Length; i++)
            {
                int remaining = cost[i].amount;
                if (remaining <= 0) continue;

                for (int c = 0; c < containers.Count && remaining > 0; c++)
                {
                    if (!containers[c].Accepts(cost[i].type)) continue;
                    remaining -= containers[c].Remove(cost[i].type, remaining);
                }
            }

            RaiseChanged();
            return true;
        }

        /// <summary>
        /// 存入资源：食物优先饲料箱，其余优先普通储物箱。
        /// 返回实际存进仓库的数量（仓库满了会少存）。
        /// </summary>
        public int Deposit(ResourceType type, int amount, Vector3 fromWorldPosition)
        {
            if (amount <= 0) return 0;

            EnsureContainers();

            int remaining = amount;
            int guard = 0;
            bool isFood = FeedBox.IsFood(type);

            while (remaining > 0 && guard++ < 32)
            {
                StorageContainerBase target = null;
                float bestDistance = float.MaxValue;

                // 第一轮按偏好找（食物→饲料箱，其他→储物箱），找不到就放宽到任意容器
                for (int pass = 0; pass < 2 && target == null; pass++)
                {
                    for (int i = 0; i < containers.Count; i++)
                    {
                        var container = containers[i];
                        if (container == null || !container.Accepts(type) || container.FreeRoom <= 0) continue;

                        bool isFeedBox = container is FeedBox;
                        bool preferred = isFood ? isFeedBox : !isFeedBox;
                        if (pass == 0 && !preferred) continue;

                        float distance = Vector3.Distance(fromWorldPosition, container.transform.position);
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            target = container;
                        }
                    }
                }

                if (target == null) break;

                int accepted = target.Add(type, remaining);
                if (accepted <= 0) break;
                remaining -= accepted;
            }

            if (remaining < amount) RaiseChanged();
            return amount - remaining;
        }

        /// <summary>找最近的可存入目标；食物优先饲料箱，其余优先储物箱。</summary>
        public StorageContainerBase FindDepositTarget(ResourceType type, Vector3 fromWorldPosition)
        {
            EnsureContainers();

            bool isFood = FeedBox.IsFood(type);
            StorageContainerBase bestPreferred = null;
            float bestPreferredDist = float.MaxValue;
            StorageContainerBase bestAny = null;
            float bestAnyDist = float.MaxValue;

            for (int i = 0; i < containers.Count; i++)
            {
                var container = containers[i];
                if (container == null || !container.Accepts(type) || container.IsFull) continue;

                float distance = Vector3.Distance(fromWorldPosition, container.transform.position);
                bool isFeedBox = container is FeedBox;

                if (distance < bestAnyDist)
                {
                    bestAnyDist = distance;
                    bestAny = container;
                }

                bool preferred = isFood ? isFeedBox : !isFeedBox;
                if (preferred && distance < bestPreferredDist)
                {
                    bestPreferredDist = distance;
                    bestPreferred = container;
                }
            }

            return bestPreferred != null ? bestPreferred : bestAny;
        }

        /// <summary>找有食物的饲料箱（饿了的帕鲁去吃饭的目标）。</summary>
        public FeedBox FindFeedBoxWithFood(Vector3 fromWorldPosition)
        {
            EnsureContainers();

            FeedBox best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < containers.Count; i++)
            {
                var box = containers[i] as FeedBox;
                if (box == null || !box.HasFood) continue;

                float distance = Vector3.Distance(fromWorldPosition, box.transform.position);
                if (distance < bestDist)
                {
                    bestDist = distance;
                    best = box;
                }
            }
            return best;
        }

        /// <summary>整个仓库的库存快照，HUD 用。</summary>
        public List<ItemStack> GetSnapshot()
        {
            displayBuffer.Clear();
            displayBuffer.Add(new ItemStack(ResourceType.Wood, GetTotal(ResourceType.Wood)));
            displayBuffer.Add(new ItemStack(ResourceType.Stone, GetTotal(ResourceType.Stone)));
            displayBuffer.Add(new ItemStack(ResourceType.Fiber, GetTotal(ResourceType.Fiber)));
            displayBuffer.Add(new ItemStack(ResourceType.Berry, GetTotal(ResourceType.Berry)));
            return displayBuffer;
        }

        void Update()
        {
            // 容器列表在有建筑建成/拆除后才会变，这里被动刷新即可
            if (listDirty) EnsureContainers();
        }
    }
}
