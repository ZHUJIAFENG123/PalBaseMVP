using System;
using UnityEngine;

namespace PalBaseMVP.Core
{
    /// <summary>
    /// 昼夜循环：驱动太阳光旋转/强度/颜色，并广播夜晚开始与结束事件。
    /// 帕鲁在夜晚自动回床睡觉，白天自动上工。
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        public static DayNightCycle Instance { get; private set; }

        [Header("时间流速")]
        [Tooltip("现实多少秒等于游戏内一整天。演示用 300 秒（5 分钟一天）。")]
        public float dayLengthSeconds = 300f;
        [Range(0f, 24f)] public float startHour = 8f;

        [Header("夜晚区间")]
        [Range(0f, 24f)] public float nightStartHour = 22f;
        [Range(0f, 24f)] public float nightEndHour = 4f;

        [Header("光照")]
        public Light sunLight;
        public Color dayColor = new Color(1f, 0.96f, 0.86f);
        public Color nightColor = new Color(0.36f, 0.46f, 0.78f);
        public float dayIntensity = 1.15f;
        public float nightIntensity = 0.22f;

        [Header("环境光")]
        public Color dayAmbient = new Color(0.42f, 0.45f, 0.5f);
        public Color nightAmbient = new Color(0.16f, 0.19f, 0.3f);
        public bool driveAmbientLight = true;

        /// <summary>当前游戏内小时（0~24）。</summary>
        public float CurrentHour { get; private set; }

        /// <summary>是否处于夜晚。</summary>
        public bool IsNight { get; private set; }

        /// <summary>夜晚状态变化时触发：true=入夜，false=天亮。</summary>
        public event Action<bool> OnNightChanged;

        void Awake()
        {
            Instance = this;
            CurrentHour = Mathf.Repeat(startHour, 24f);
            if (sunLight == null) sunLight = GetComponentInChildren<Light>();
            Evaluate(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (dayLengthSeconds <= 0.01f) return;

            float hoursPerSecond = 24f / dayLengthSeconds;
            CurrentHour = Mathf.Repeat(CurrentHour + Time.deltaTime * hoursPerSecond, 24f);
            Evaluate(false);
        }

        void Evaluate(bool force)
        {
            bool night = IsNightTime(CurrentHour);
            bool nightChanged = night != IsNight || force;
            IsNight = night;

            UpdateSun(night);

            if (nightChanged)
            {
                if (OnNightChanged != null) OnNightChanged(night);
            }
        }

        void UpdateSun(bool night)
        {
            if (sunLight == null) return;

            // 6:00 日出（东方）→ 12:00 正上方 → 18:00 日落（西方）
            float sunAngle = (CurrentHour / 24f) * 360f - 90f;
            sunLight.transform.rotation = Quaternion.Euler(sunAngle, 30f, 0f);

            // 用余弦曲线做平滑的强度/颜色过渡
            float daylight = Mathf.Clamp01(Mathf.Cos((CurrentHour - 12f) / 24f * Mathf.PI * 2f) * 0.5f + 0.5f);
            sunLight.intensity = Mathf.Lerp(nightIntensity, dayIntensity, daylight);
            sunLight.color = Color.Lerp(nightColor, dayColor, daylight);

            if (driveAmbientLight)
            {
                RenderSettings.ambientLight = Color.Lerp(nightAmbient, dayAmbient, daylight);
            }

            // 夜晚时让太阳保持微弱贡献，避免完全死黑
            if (night && sunLight.intensity < nightIntensity) sunLight.intensity = nightIntensity;
        }

        /// <summary>判断某个小时是否属于夜晚（自动处理跨午夜的区间）。</summary>
        public bool IsNightTime(float hour)
        {
            if (nightStartHour > nightEndHour)
            {
                return hour >= nightStartHour || hour < nightEndHour;
            }
            return hour >= nightStartHour && hour < nightEndHour;
        }

        /// <summary>HH:mm 格式的时钟文本，给 HUD 用。</summary>
        public string GetTimeString()
        {
            int hour = Mathf.FloorToInt(CurrentHour);
            int minute = Mathf.FloorToInt((CurrentHour - hour) * 60f);
            if (minute > 59) minute = 59;
            return string.Format("{0:00}:{1:00}", hour, minute);
        }

        /// <summary>跳过一段游戏内时间，调试用。</summary>
        public void SkipHours(float hours)
        {
            CurrentHour = Mathf.Repeat(CurrentHour + hours, 24f);
            Evaluate(false);
        }
    }
}
