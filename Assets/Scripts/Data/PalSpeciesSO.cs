using System;
using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Core;

namespace PalBaseMVP.Data
{
    /// <summary>工作适应性等级（1~4），对应帕鲁在某一项工作上的效率。</summary>
    [Serializable]
    public struct WorkAdaptability
    {
        public WorkType workType;
        [Range(0, 4)] public int level;

        public WorkAdaptability(WorkType workType, int level)
        {
            this.workType = workType;
            this.level = level;
        }
    }

    /// <summary>
    /// 帕鲁种族数据。
    /// MVP 阶段只是数据容器 + 白盒外观参数，后面接真实模型/动画时只需要替换外观字段。
    /// </summary>
    [CreateAssetMenu(fileName = "PalSpecies", menuName = "PalBaseMVP/Pal Species", order = 0)]
    public class PalSpeciesSO : ScriptableObject
    {
        [Header("身份")]
        public string speciesId = "pal_species";
        public string displayName = "帕鲁";

        [Header("外观（白盒参数）")]
        public Color bodyColor = new Color(0.45f, 0.75f, 0.55f);
        public Color accentColor = new Color(0.95f, 0.92f, 0.8f);
        [Tooltip("身体胶囊的直径倍数")] public float bodyWidth = 0.7f;
        [Tooltip("身体胶囊的高度倍数")] public float bodyHeight = 0.55f;

        [Header("基础属性")]
        public float moveSpeed = 3.6f;
        public float maxHunger = 100f;
        public float maxSanity = 100f;

        [Header("工作适应性")]
        public List<WorkAdaptability> workAdaptabilities = new List<WorkAdaptability>();

        [Header("说明")]
        [TextArea(2, 5)] public string description = string.Empty;

        /// <summary>返回某项工作的适应性等级，0 表示不会做。</summary>
        public int GetWorkLevel(WorkType type)
        {
            for (int i = 0; i < workAdaptabilities.Count; i++)
            {
                if (workAdaptabilities[i].workType == type) return workAdaptabilities[i].level;
            }
            return 0;
        }

        /// <summary>"伐木 Lv3 / 搬运 Lv1" 这样的摘要，用于 HUD。</summary>
        public string GetWorkSummary()
        {
            if (workAdaptabilities.Count == 0) return "无工作能力";
            string result = string.Empty;
            for (int i = 0; i < workAdaptabilities.Count; i++)
            {
                var item = workAdaptabilities[i];
                if (item.level <= 0) continue;
                if (result.Length > 0) result += " / ";
                result += item.workType.ToChinese() + " Lv" + item.level;
            }
            return result.Length > 0 ? result : "无工作能力";
        }
    }
}
