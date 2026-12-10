using UnityEngine;

namespace PalBaseMVP.Core
{
    /// <summary>
    /// 运行时材质工厂：自动适配 URP / 内置渲染管线，避免白盒场景出现粉色材质。
    /// 编辑器生成器也复用它来创建 .mat 资源。
    /// </summary>
    public static class MaterialLibrary
    {
        static Shader cachedShader;

        /// <summary>按优先级找一个当前管线可用的不透明 Lit Shader。</summary>
        public static Shader FindBestShader()
        {
            if (cachedShader != null) return cachedShader;

            string[] candidates = new string[]
            {
                "Universal Render Pipeline/Lit",
                "Standard",
                "HDRP/Lit",
                "Legacy Shaders/Diffuse",
                "Unlit/Color"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                var shader = Shader.Find(candidates[i]);
                if (shader != null)
                {
                    cachedShader = shader;
                    return cachedShader;
                }
            }

            Debug.LogError("[PalBaseMVP] 找不到可用的 Shader，请检查项目渲染管线配置。");
            return null;
        }

        /// <summary>创建一个单色不透明材质（运行时临时材质，不写入磁盘）。</summary>
        public static Material Create(Color color, string name = null)
        {
            var shader = FindBestShader();
            if (shader == null) return null;

            var material = new Material(shader);
            material.name = string.IsNullOrEmpty(name) ? "PalBaseMVP_" + ColorUtility.ToHtmlStringRGB(color) : name;
            ApplyColor(material, color);
            return material;
        }

        /// <summary>同时兼容 URP（_BaseColor）与内置管线（_Color）的着色写法。</summary>
        public static void ApplyColor(Material material, Color color)
        {
            if (material == null) return;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.15f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.15f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        }

        /// <summary>是不是 Unity 自带的共享默认材质：这种材质不能改颜色，会污染全场景。</summary>
        public static bool IsBuiltinDefault(Material material)
        {
            if (material == null) return true;

            string name = material.name;
            return name == "Default-Material"
                || name == "Default-Diffuse"
                || name == "Default-Line"
                || name == "Default-Particle";
        }

        /// <summary>
        /// 给 Renderer 准备一个可以安全改色的实例材质：
        /// 优先复用缓存，其次复用现有的非默认材质，最后新建。
        /// </summary>
        public static Material EnsureMaterial(Renderer renderer, ref Material cached, Color color, string name)
        {
            if (renderer == null) return cached;

            if (cached == null)
            {
                Material shared = renderer.sharedMaterial;
                if (!IsBuiltinDefault(shared)) cached = shared;
                if (cached == null) cached = Create(color, name);
            }

            renderer.sharedMaterial = cached;
            ApplyColor(cached, color);
            return cached;
        }

        /// <summary>资源类型的代表色，掉落物、HUD 图标统一用。</summary>
        public static Color ColorOf(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood: return new Color(0.55f, 0.36f, 0.18f);
                case ResourceType.Stone: return new Color(0.62f, 0.63f, 0.66f);
                case ResourceType.Berry: return new Color(0.84f, 0.22f, 0.32f);
                case ResourceType.Fiber: return new Color(0.45f, 0.72f, 0.32f);
                default: return Color.white;
            }
        }
    }
}
