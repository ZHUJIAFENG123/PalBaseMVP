using UnityEngine;
using PalBaseMVP.Core;

namespace PalBaseMVP.Storage
{
    /// <summary>
    /// 饲料箱：只收食物（MVP 阶段就是浆果）。
    /// 搬运帕鲁会把食物优先送进饲料箱，饿了的帕鲁也优先来这里吃。
    /// </summary>
    public class FeedBox : StorageContainerBase
    {
        public static bool IsFood(ResourceType type)
        {
            return type == ResourceType.Berry;
        }

        public override bool Accepts(ResourceType type)
        {
            return IsFood(type);
        }

        public int FoodAmount
        {
            get { return GetAmount(ResourceType.Berry); }
        }

        public bool HasFood
        {
            get { return FoodAmount > 0; }
        }

        /// <summary>取出食物（不校验饱食度，由调用方决定吃多少）。</summary>
        public int TakeFood(int amount)
        {
            return Remove(ResourceType.Berry, Mathf.Max(1, amount));
        }
    }
}
