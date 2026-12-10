using UnityEngine;
using PalBaseMVP.Core;
using PalBaseMVP.Pal;

namespace PalBaseMVP.UI
{
    /// <summary>
    /// 帕鲁头顶气泡：平时显示状态，收到消息时临时改成消息内容。
    /// 用 TextMesh 实现，不依赖 UGUI 和 Canvas。
    /// </summary>
    public class PalOverheadBubble : MonoBehaviour
    {
        [Header("绑定")]
        public PalAgent pal;

        [Header("样式")]
        public Vector3 localOffset = new Vector3(0f, 1.55f, 0f);
        public float messageDuration = 3f;
        public float characterSize = 0.12f;
        public int fontSize = 48;

        TextMesh textMesh;
        MeshRenderer textRenderer;
        string message;
        float messageTimer;
        float refreshTimer;

        void Awake()
        {
            if (pal == null) pal = GetComponentInParent<PalAgent>();
            CreateText();
        }

        void Start()
        {
            if (pal != null) pal.Message += HandlePalMessage;
            RefreshText();
        }

        void OnDestroy()
        {
            if (pal != null) pal.Message -= HandlePalMessage;
        }

        void CreateText()
        {
            if (textMesh != null) return;

            var go = new GameObject("BubbleText");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localOffset;
            go.transform.localRotation = Quaternion.identity;

            textMesh = go.AddComponent<TextMesh>();
            textMesh.anchor = TextAnchor.LowerCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.characterSize = characterSize;
            textMesh.fontSize = fontSize;
            textMesh.color = Color.white;

            Font font = LoadFont();
            if (font != null)
            {
                textMesh.font = font;
                textRenderer = go.GetComponent<MeshRenderer>();
                if (textRenderer != null)
                {
                    textRenderer.sharedMaterial = font.material;
                    textRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    textRenderer.receiveShadows = false;
                }
            }
        }

        static Font LoadFont()
        {
            Font font = null;

            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch { font = null; }

            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                catch { font = null; }
            }

            return font;
        }

        void Update()
        {
            if (messageTimer > 0f)
            {
                messageTimer -= Time.deltaTime;
                if (messageTimer <= 0f) RefreshText();
            }
            else
            {
                refreshTimer += Time.deltaTime;
                if (refreshTimer >= 0.25f)
                {
                    refreshTimer = 0f;
                    RefreshText();
                }
            }
        }

        void LateUpdate()
        {
            // 始终面向相机
            Camera cam = Camera.main;
            if (cam != null && textMesh != null)
            {
                textMesh.transform.rotation = cam.transform.rotation;
            }
        }

        void HandlePalMessage(PalAgent source, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            message = text;
            messageTimer = messageDuration;
            ApplyText(text, new Color(1f, 0.95f, 0.7f));
        }

        void RefreshText()
        {
            if (textMesh == null) return;

            if (messageTimer > 0f && !string.IsNullOrEmpty(message))
            {
                ApplyText(message, new Color(1f, 0.95f, 0.7f));
                return;
            }

            if (pal == null)
            {
                ApplyText(string.Empty, Color.white);
                return;
            }

            if (pal.ActiveCareTask == CareTask.Eat)
            {
                ApplyText("去吃饭", new Color(0.95f, 0.8f, 0.45f));
                return;
            }

            if (pal.ActiveCareTask == CareTask.Sleep || pal.State == PalState.Sleeping)
            {
                ApplyText("睡觉中", new Color(0.6f, 0.7f, 0.95f));
                return;
            }

            if (pal.stats != null && pal.stats.IsStarving)
            {
                ApplyText("饿坏了", new Color(1f, 0.45f, 0.4f));
                return;
            }

            switch (pal.State)
            {
                case PalState.Idle:
                    ApplyText("空闲", new Color(0.85f, 0.88f, 0.92f));
                    break;
                case PalState.MoveToJob:
                    ApplyText("赶路中", new Color(0.75f, 0.85f, 1f));
                    break;
                case PalState.Working:
                    ApplyText("工作中", new Color(0.6f, 0.95f, 0.65f));
                    break;
                case PalState.Carried:
                    ApplyText("被抱着", new Color(1f, 0.85f, 0.6f));
                    break;
                default:
                    ApplyText(pal.State.ToChinese(), Color.white);
                    break;
            }
        }

        void ApplyText(string text, Color color)
        {
            if (textMesh == null) return;

            textMesh.text = text;
            textMesh.color = color;
        }
    }
}
