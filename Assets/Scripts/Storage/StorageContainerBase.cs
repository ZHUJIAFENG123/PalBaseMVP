using System;
using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;

namespace PalBaseMVP.Storage
{
    /// <summary>
    /// 储物容器基类：储物箱、饲料箱都从这里继承。
    /// 只有本容器接受某类资源时才会存入（饲料箱只收浆果）。
    /// </summary>
    public abstract class StorageContainerBase : MonoBehaviour
    {
        [Header("容量（总件数上限）")]
        public int Capacity = 400;

        readonly Dictionary<ResourceType, int> items = new Dictionary<ResourceType, int>();

        /// <summary>容器内容变化时触发。</summary>
        public event Action<StorageContainerBase> OnChanged;

        /// <summary>是否接受该类资源。</summary>
        public abstract bool Accepts(ResourceType type);

        public IReadOnlyDictionary<ResourceType, int> Items
        {
            get { return items; }
        }

        public int TotalStored
        {
            get
            {
                int total = 0;
                foreach (var pair in items) total += pair.Value;
                return total;
            }
        }

        public bool IsFull
        {
            get { return TotalStored >= Capacity; }
        }

        public int FreeRoom
        {
            get { return Mathf.Max(0, Capacity - TotalStored); }
        }

        public int GetAmount(ResourceType type)
        {
            int value;
            return items.TryGetValue(type, out value) ? value : 0;
        }

        /// <summary>存入资源，返回实际存入的数量（容量不足时可能少于 amount）。</summary>
        public int Add(ResourceType type, int amount)
        {
            if (amount <= 0 || !Accepts(type)) return 0;

            int accepted = Mathf.Min(FreeRoom, amount);
            if (accepted <= 0) return 0;

            items[type] = GetAmount(type) + accepted;
            NotifyChanged();
            return accepted;
        }

        /// <summary>取出资源，返回实际取出的数量。</summary>
        public int Remove(ResourceType type, int amount)
        {
            if (amount <= 0) return 0;

            int have = GetAmount(type);
            int taken = Mathf.Min(have, amount);
            if (taken <= 0) return 0;

            if (taken >= have) items.Remove(type);
            else items[type] = have - taken;

            NotifyChanged();
            return taken;
        }

        public void Clear()
        {
            if (items.Count == 0) return;
            items.Clear();
            NotifyChanged();
        }

        /// <summary>把本容器内容复制到列表，供 HUD 显示。</summary>
        public void FillDisplayList(List<ItemStack> buffer)
        {
            if (buffer == null) return;
            buffer.Clear();
            foreach (var pair in items)
            {
                if (pair.Value <= 0) continue;
                buffer.Add(new ItemStack(pair.Key, pair.Value));
            }
        }

        protected void NotifyChanged()
        {
            if (OnChanged != null) OnChanged(this);

            // 通知据点仓库管理器刷新统计
            var terminal = BaseTerminal.Instance;
            if (terminal != null && terminal.Storage != null) terminal.Storage.RaiseChanged();
        }
    }
}
