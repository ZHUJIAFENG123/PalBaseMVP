using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Data;
using PalBaseMVP.Pal;
using PalBaseMVP.Player;

namespace PalBaseMVP.UI
{
    /// <summary>
    /// 白盒 HUD（OnGUI）：时钟、资源、帕鲁状态、建造菜单、操作提示。
    /// 不依赖 UGUI，随便丢到一个空物体上就能跑。
    /// </summary>
    public class BaseHudUI : MonoBehaviour
    {
        [Header("引用（为空自动查找）")]
        public BaseTerminal Terminal;
        public PlayerInteraction Interaction;
        public BuildingPlacer Placer;

        [Header("显示开关")]
        public bool showHud = true;
        public bool showPalList = true;
        public bool showBuildMenu = true;

        Texture2D white;

        GUIStyle titleStyle;
        GUIStyle labelStyle;
        GUIStyle smallStyle;
        GUIStyle centerStyle;

        readonly List<PalAgent> palBuffer = new List<PalAgent>();

        void Awake()
        {
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Interaction == null) Interaction = FindObjectOfType<PlayerInteraction>();
            if (Placer == null) Placer = FindObjectOfType<BuildingPlacer>();

            white = new Texture2D(1, 1);
            white.SetPixel(0, 0, Color.white);
            white.Apply();
        }

        void OnDestroy()
        {
            if (white != null) Destroy(white);
        }

        void EnsureStyles()
        {
            if (titleStyle != null) return;

            titleStyle = new GUIStyle(GUI.skin.label);
            titleStyle.fontSize = 15;
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.normal.textColor = Color.white;

            labelStyle = new GUIStyle(GUI.skin.label);
            labelStyle.fontSize = 13;
            labelStyle.normal.textColor = new Color(0.92f, 0.94f, 0.98f);

            smallStyle = new GUIStyle(GUI.skin.label);
            smallStyle.fontSize = 11;
            smallStyle.normal.textColor = new Color(0.78f, 0.82f, 0.9f);

            centerStyle = new GUIStyle(GUI.skin.label);
            centerStyle.fontSize = 14;
            centerStyle.alignment = TextAnchor.MiddleCenter;
            centerStyle.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (!showHud) return;

            EnsureStyles();
            if (Terminal == null) Terminal = BaseTerminal.Instance;

            DrawBackdrop(new Rect(10f, 10f, 260f, 172f));
            DrawClock(new Rect(22f, 14f, 240f, 24f));
            DrawResources(new Rect(22f, 42f, 240f, 130f));

            if (showPalList) DrawPalList();

            if (showBuildMenu && Placer != null && Placer.IsPlacing) DrawBuildMenu();

            DrawCrosshair();
            DrawHint();
            DrawFooter();
        }

        // ------------------------------------------------------------------
        // 左上：时钟与资源
        // ------------------------------------------------------------------

        void DrawClock(Rect rect)
        {
            string time = DayNightCycle.Instance != null ? DayNightCycle.Instance.GetTimeString() : "--:--";
            bool night = DayNightCycle.Instance != null && DayNightCycle.Instance.IsNight;

            GUI.Label(rect, night ? ("夜晚 " + time) : ("白天 " + time), titleStyle);

            if (Terminal != null)
            {
                GUI.Label(new Rect(rect.x + 108f, rect.y + 1f, 160f, 22f),
                    "建筑 " + Terminal.ActiveBuildingCount + "　帕鲁 " + Terminal.Pals.Count, smallStyle);
            }
        }

        void DrawResources(Rect rect)
        {
            if (Terminal == null || Terminal.Storage == null) return;

            float y = rect.y;
            DrawResourceRow(rect.x, y, "木材", Terminal.Storage.GetTotal(ResourceType.Wood), new Color(0.85f, 0.6f, 0.32f));
            y += 26f;
            DrawResourceRow(rect.x, y, "石头", Terminal.Storage.GetTotal(ResourceType.Stone), new Color(0.7f, 0.72f, 0.76f));
            y += 26f;
            DrawResourceRow(rect.x, y, "浆果", Terminal.Storage.GetTotal(ResourceType.Berry), new Color(0.85f, 0.35f, 0.4f));
            y += 26f;
            DrawResourceRow(rect.x, y, "纤维", Terminal.Storage.GetTotal(ResourceType.Fiber), new Color(0.55f, 0.78f, 0.45f));
            y += 30f;

            GUI.Label(new Rect(rect.x, y, rect.width, 20f), "食物储备 " + Terminal.Storage.GetFoodTotal(), smallStyle);
        }

        void DrawResourceRow(float x, float y, string name, int amount, Color color)
        {
            DrawRect(new Rect(x, y, 8f, 18f), color);
            GUI.Label(new Rect(x + 14f, y - 2f, 90f, 22f), name, labelStyle);
            GUI.Label(new Rect(x + 96f, y - 2f, 100f, 22f), amount.ToString(), labelStyle);
        }

        // ------------------------------------------------------------------
        // 右侧：帕鲁状态
        // ------------------------------------------------------------------

        void DrawPalList()
        {
            if (Terminal == null) return;

            palBuffer.Clear();
            for (int i = 0; i < Terminal.Pals.Count; i++)
            {
                if (Terminal.Pals[i] != null) palBuffer.Add(Terminal.Pals[i]);
            }

            if (palBuffer.Count == 0) return;

            float width = 262f;
            float rowHeight = 62f;
            float height = 34f + rowHeight * palBuffer.Count;
            var rect = new Rect(Screen.width - width - 10f, 10f, width, height);

            DrawBackdrop(rect);
            GUI.Label(new Rect(rect.x + 12f, rect.y + 6f, rect.width - 20f, 22f), "帕鲁状态", titleStyle);

            float y = rect.y + 30f;
            for (int i = 0; i < palBuffer.Count; i++)
            {
                DrawPalRow(palBuffer[i], rect.x + 12f, y, rect.width - 24f);
                y += rowHeight;
            }
        }

        void DrawPalRow(PalAgent pal, float x, float y, float width)
        {
            if (pal == null) return;

            string stateText = pal.State.ToChinese();
            if (pal.CurrentTicket != null && pal.State == PalState.Working)
            {
                stateText = "工作中 " + Mathf.RoundToInt(pal.CurrentWorkProgress * 100f) + "%";
            }

            GUI.Label(new Rect(x, y, width * 0.6f, 20f), pal.DisplayName, labelStyle);
            GUI.Label(new Rect(x + width * 0.55f, y, width * 0.45f, 20f), stateText, smallStyle);

            // 饱食度 / SAN
            DrawBar(new Rect(x, y + 22f, width * 0.48f, 9f), pal.stats.HungerPercent, new Color(0.95f, 0.7f, 0.3f));
            DrawBar(new Rect(x + width * 0.52f, y + 22f, width * 0.48f, 9f), pal.stats.SanityPercent, new Color(0.45f, 0.72f, 0.95f));

            string traitText = pal.stats.GetTraitSummary();
            if (!string.IsNullOrEmpty(traitText))
            {
                GUI.Label(new Rect(x, y + 34f, width, 18f), traitText, smallStyle);
            }
        }

        void DrawBar(Rect rect, float percent, Color color)
        {
            DrawRect(rect, new Color(0.1f, 0.12f, 0.16f, 0.85f));
            DrawRect(new Rect(rect.x + 1f, rect.y + 1f, (rect.width - 2f) * Mathf.Clamp01(percent), rect.height - 2f), color);
        }

        // ------------------------------------------------------------------
        // 建造菜单
        // ------------------------------------------------------------------

        void DrawBuildMenu()
        {
            if (Placer == null || Placer.recipes == null) return;

            int count = Placer.recipes.Length;
            if (count == 0) return;

            float width = 420f;
            float rowHeight = 34f;
            float height = 66f + rowHeight * count;
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height - height - 96f, width, height);

            DrawBackdrop(rect);
            GUI.Label(new Rect(rect.x + 14f, rect.y + 6f, rect.width - 28f, 22f), "建造模式　1-7 选建筑　R 旋转　左键放置　ESC 退出", titleStyle);

            float y = rect.y + 34f;
            for (int i = 0; i < count; i++)
            {
                var recipe = Placer.recipes[i];
                if (recipe == null) continue;

                bool selected = i == Placer.SelectedIndex;
                if (selected) DrawRect(new Rect(rect.x + 8f, y, rect.width - 16f, rowHeight - 4f), new Color(0.35f, 0.55f, 0.85f, 0.55f));

                GUI.Label(new Rect(rect.x + 16f, y + 4f, 24f, 22f), (i + 1).ToString(), labelStyle);
                GUI.Label(new Rect(rect.x + 42f, y + 4f, 150f, 22f), recipe.displayName, labelStyle);
                GUI.Label(new Rect(rect.x + 196f, y + 4f, 210f, 22f), recipe.GetCostText(), smallStyle);

                y += rowHeight;
            }
        }

        // ------------------------------------------------------------------
        // 准星与提示
        // ------------------------------------------------------------------

        void DrawCrosshair()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            DrawRect(new Rect(cx - 6f, cy - 1f, 12f, 2f), new Color(1f, 1f, 1f, 0.75f));
            DrawRect(new Rect(cx - 1f, cy - 6f, 2f, 12f), new Color(1f, 1f, 1f, 0.75f));
        }

        void DrawHint()
        {
            if (Interaction == null) return;

            string hint = Interaction.HintText;
            if (string.IsNullOrEmpty(hint)) return;

            var rect = new Rect(Screen.width * 0.5f - 220f, Screen.height - 62f, 440f, 28f);
            DrawRect(rect, new Color(0f, 0f, 0f, 0.45f));
            GUI.Label(rect, hint, centerStyle);
        }

        void DrawFooter()
        {
            var rect = new Rect(10f, Screen.height - 30f, 720f, 22f);
            GUI.Label(rect, "WASD 移动　Shift 冲刺　空格 跳跃　右键 转视角　滚轮 缩放　B/1-7 建造　F 抱/扔帕鲁　E 收物资", smallStyle);
        }

        // ------------------------------------------------------------------
        // 绘制工具
        // ------------------------------------------------------------------

        void DrawBackdrop(Rect rect)
        {
            DrawRect(rect, new Color(0.05f, 0.07f, 0.11f, 0.78f));
            DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color(0.45f, 0.65f, 0.95f, 0.5f));
        }

        void DrawRect(Rect rect, Color color)
        {
            if (white == null) return;

            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, white);
            GUI.color = previous;
        }
    }
}
