using UnityEngine;

namespace PalBaseMVP.Data
{
    /// <summary>
    /// 帕鲁词条（对应《幻兽帕鲁》的「工匠精神 / 社畜 / 神速」）。
    /// 用乘算修正叠在工作速度 / 移动速度 / 消耗上，方便后续做配种遗传。
    /// </summary>
    [CreateAssetMenu(fileName = "PalTrait", menuName = "PalBaseMVP/Pal Trait", order = 1)]
    public class TraitSO : ScriptableObject
    {
        [Header("身份")]
        public string traitId = "trait";
        public string displayName = "词条";

        [Header("修正系数（1 = 不变）")]
        [Tooltip("工作速度乘算")]
        public float workSpeedMultiplier = 1f;
        [Tooltip("移动速度乘算")]
        public float moveSpeedMultiplier = 1f;
        [Tooltip("饥饿消耗乘算")]
        public float hungerDrainMultiplier = 1f;
        [Tooltip("SAN 值消耗乘算")]
        public float sanityDrainMultiplier = 1f;

        [Header("表现")]
        public Color labelColor = new Color(0.35f, 0.8f, 0.95f);
        public bool isNegative;

        [TextArea(2, 4)] public string description = string.Empty;

        /// <summary>把系数转成人话，例如「工作速度 +50%」。</summary>
        public string GetEffectSummary()
        {
            string result = string.Empty;

            if (!Mathf.Approximately(workSpeedMultiplier, 1f))
                result += AppendPercent(result, "工作速度", workSpeedMultiplier);
            if (!Mathf.Approximately(moveSpeedMultiplier, 1f))
                result += AppendPercent(result, "移动速度", moveSpeedMultiplier);
            if (!Mathf.Approximately(hungerDrainMultiplier, 1f))
                result += AppendPercent(result, "饥饿消耗", hungerDrainMultiplier);
            if (!Mathf.Approximately(sanityDrainMultiplier, 1f))
                result += AppendPercent(result, "SAN 消耗", sanityDrainMultiplier);

            return result.Length > 0 ? result : "无效果";
        }

        static string AppendPercent(string current, string label, float multiplier)
        {
            float delta = (multiplier - 1f) * 100f;
            string sign = delta >= 0f ? "+" : string.Empty;
            string text = label + " " + sign + Mathf.RoundToInt(delta) + "%";
            return current.Length > 0 ? " / " + text : text;
        }
    }
}
