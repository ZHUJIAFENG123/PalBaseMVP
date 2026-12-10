using System;
using UnityEngine;
using PalBaseMVP.Core;
using PalBaseMVP.Data;

namespace PalBaseMVP.Pal
{
    /// <summary>
    /// 帕鲁的数值状态：饱食度、SAN 值、词条加成、工作适应性等级。
    /// 纯数据类，不依赖 MonoBehaviour，方便以后搬到服务器逻辑。
    /// </summary>
    [Serializable]
    public class PalStats
    {
        public PalSpeciesSO species;

        public TraitSO[] traits = new TraitSO[0];

        [Header("当前状态")]
        [Range(0f, 200f)] public float hunger = 100f;
        [Range(0f, 200f)] public float sanity = 100f;

        [Header("消耗速度（每秒）")]
        public float hungerDrainPerSecond = 0.6f;
        public float sanityDrainPerSecond = 0.35f;

        [Header("工作时的额外消耗倍率")]
        public float workHungerMultiplier = 1.4f;

        [Header("休息时的 SAN 回复（每秒）")]
        public float sanityRegenPerSecond = 2.5f;

        /// <summary>任何数值变化时触发，HUD 与头顶气泡靠它刷新。</summary>
        [NonSerialized] public Action<PalStats> OnStatsChanged;

        public float MaxHunger
        {
            get { return species != null ? Mathf.Max(1f, species.maxHunger) : 100f; }
        }

        public float MaxSanity
        {
            get { return species != null ? Mathf.Max(1f, species.maxSanity) : 100f; }
        }

        /// <summary>0~1，HUD 进度条用。</summary>
        public float HungerPercent
        {
            get { return Mathf.Clamp01(hunger / MaxHunger); }
        }

        public float SanityPercent
        {
            get { return Mathf.Clamp01(sanity / MaxSanity); }
        }

        public bool IsStarving
        {
            get { return hunger <= 0.01f; }
        }

        public bool IsHungry
        {
            get { return hunger <= 30f; }
        }

        public bool IsLowSanity
        {
            get { return sanity <= 25f; }
        }

        public bool NeedsCare
        {
            get { return IsHungry || IsLowSanity; }
        }

        // ------------------------------------------------------------------
        // 词条加成
        // ------------------------------------------------------------------

        public float WorkSpeedMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < traits.Length; i++)
                {
                    if (traits[i] != null) multiplier *= traits[i].workSpeedMultiplier;
                }

                // SAN 低的时候手会抖：帕鲁帕鲁里的烦躁状态
                if (IsLowSanity) multiplier *= 0.65f;
                if (IsStarving) multiplier *= 0.5f;
                return Mathf.Max(0.1f, multiplier);
            }
        }

        public float MoveSpeedMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < traits.Length; i++)
                {
                    if (traits[i] != null) multiplier *= traits[i].moveSpeedMultiplier;
                }

                if (IsStarving) multiplier *= 0.6f;
                return Mathf.Max(0.2f, multiplier);
            }
        }

        public float HungerDrainMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < traits.Length; i++)
                {
                    if (traits[i] != null) multiplier *= traits[i].hungerDrainMultiplier;
                }
                return multiplier;
            }
        }

        public float SanityDrainMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < traits.Length; i++)
                {
                    if (traits[i] != null) multiplier *= traits[i].sanityDrainMultiplier;
                }
                return multiplier;
            }
        }

        // ------------------------------------------------------------------
        // 工作适应性
        // ------------------------------------------------------------------

        public int GetWorkLevel(WorkType workType)
        {
            return species != null ? species.GetWorkLevel(workType) : 0;
        }

        public bool CanWork(WorkType workType)
        {
            return GetWorkLevel(workType) > 0;
        }

        // ------------------------------------------------------------------
        // 更新
        // ------------------------------------------------------------------

        /// <summary>每帧推进数值。working=true 时消耗更快。</summary>
        public void Tick(float deltaTime, bool working)
        {
            if (deltaTime <= 0f) return;

            float hungerFactor = working ? workHungerMultiplier : 1f;
            float sanityFactor = working ? 1f : 0f;

            hunger -= hungerDrainPerSecond * HungerDrainMultiplier * hungerFactor * deltaTime;
            sanity -= sanityDrainPerSecond * SanityDrainMultiplier * sanityFactor * deltaTime;

            // 不工作时缓慢恢复 SAN
            if (!working && !IsHungry)
            {
                sanity += sanityRegenPerSecond * deltaTime;
            }

            hunger = Mathf.Clamp(hunger, 0f, MaxHunger);
            sanity = Mathf.Clamp(sanity, 0f, MaxSanity);

            NotifyChanged();
        }

        public void Feed(float amount)
        {
            if (amount <= 0f) return;
            hunger = Mathf.Clamp(hunger + amount, 0f, MaxHunger);
            NotifyChanged();
        }

        public void RestoreSanity(float amount)
        {
            if (amount <= 0f) return;
            sanity = Mathf.Clamp(sanity + amount, 0f, MaxSanity);
            NotifyChanged();
        }

        public void ConsumeSanity(float amount)
        {
            if (amount <= 0f) return;
            sanity = Mathf.Clamp(sanity - amount, 0f, MaxSanity);
            NotifyChanged();
        }

        /// <summary>切换种族时按新种族的上限修正当前值。</summary>
        public void ApplySpecies(PalSpeciesSO newSpecies)
        {
            species = newSpecies;
            hunger = Mathf.Clamp(hunger <= 0f ? MaxHunger : hunger, 0f, MaxHunger);
            sanity = Mathf.Clamp(sanity <= 0f ? MaxSanity : sanity, 0f, MaxSanity);
            NotifyChanged();
        }

        public void NotifyChanged()
        {
            if (OnStatsChanged != null) OnStatsChanged(this);
        }

        public string GetTraitSummary()
        {
            if (traits == null || traits.Length == 0) return "无词条";

            string text = "";
            for (int i = 0; i < traits.Length; i++)
            {
                if (traits[i] == null) continue;
                if (text.Length > 0) text += " / ";
                text += traits[i].GetEffectSummary();
            }
            return text.Length > 0 ? text : "无词条";
        }
    }
}
