using System;
using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Core;

namespace PalBaseMVP.Data
{
    /// <summary>
    /// 建筑配方：一份数据同时描述「建造消耗」「占地面」「需要什么工作适应性」
    /// 「建成后产出什么」，建造菜单、任务板、生产循环共用这一份配置。
    /// </summary>
    [CreateAssetMenu(fileName = "BuildingRecipe", menuName = "PalBaseMVP/Building Recipe", order = 2)]
    public class BuildingRecipeSO : ScriptableObject
    {
        [Header("身份")]
        public string buildingId = "building";
        public string displayName = "建筑";
        public BuildingCategory category = BuildingCategory.Production;

        [TextArea(2, 4)] public string description = string.Empty;

        [Header("建造")]
        [Tooltip("建造消耗的资源")]
        public ItemStack[] buildCost = new ItemStack[0];
        [Tooltip("建造所需的总工作量，按工作速度分批推进")]
        public float buildWorkAmount = 12f;
        [Tooltip("建造这个建筑需要的工作适应性")]
        public WorkType workType = WorkType.Handiwork;

        [Header("占地面（x=宽, y=高, z=深）")]
        public Vector3 footprint = new Vector3(2f, 2f, 2f);

        [Header("工位")]
        [Tooltip("建筑外围的工作槽数量，0 = 不需要帕鲁驻场（如帕鲁床）")]
        public int workSlotCount = 2;
        [Tooltip("工位到建筑中心的半径")]
        public float slotRadius = 1.8f;

        [Header("生产（仅生产类建筑）")]
        public bool producesResources;
        public ResourceType producedResource = ResourceType.Wood;
        public int producedAmount = 2;
        [Tooltip("一次生产循环需要多少秒（会再除以帕鲁工作速度）")]
        public float produceDuration = 6f;

        [Header("功能标记")]
        public bool isStorage;
        public bool isFeedBox;
        public bool isBed;
        public bool isTerminal;
        [Tooltip("储物容量，仅储物类有效")]
        public int storageCapacity = 400;

        [Header("外观（白盒）")]
        public Color bodyColor = new Color(0.62f, 0.5f, 0.36f);
        public Color accentColor = new Color(0.9f, 0.85f, 0.7f);

        [Header("是否允许玩家建造")]
        public bool playerBuildable = true;

        /// <summary>建造消耗的可读文本，HUD 建造菜单直接用。</summary>
        public string GetCostText()
        {
            return ItemStack.FormatList(buildCost);
        }

        /// <summary>这个建筑是否需要一个帕鲁工位（床、终端这类不需要）。</summary>
        public bool NeedsWorker
        {
            get { return workSlotCount > 0 && workType != WorkType.None; }
        }
    }
}
