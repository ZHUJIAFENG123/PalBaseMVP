using System;
using UnityEngine;

namespace PalBaseMVP.Core
{
    /// <summary>资源堆叠：数量 + 类型。建造配方消耗、掉落物内容都用它表示。</summary>
    [Serializable]
    public struct ItemStack
    {
        public ResourceType type;
        public int amount;

        public ItemStack(ResourceType type, int amount)
        {
            this.type = type;
            this.amount = amount;
        }

        public string DisplayText
        {
            get { return type.ToChinese() + " x" + amount; }
        }

        public override string ToString()
        {
            return DisplayText;
        }

        /// <summary>把一组资源拼成 "木材 x20 / 石头 x10" 这样的提示文本。</summary>
        public static string FormatList(ItemStack[] stacks)
        {
            if (stacks == null || stacks.Length == 0) return "无消耗";
            string result = string.Empty;
            for (int i = 0; i < stacks.Length; i++)
            {
                if (stacks[i].amount <= 0) continue;
                if (result.Length > 0) result += " / ";
                result += stacks[i].DisplayText;
            }
            return result.Length > 0 ? result : "无消耗";
        }
    }
}
