using System.Collections.Generic;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Data;
using PalBaseMVP.Pal;

namespace PalBaseMVP.Player
{
    /// <summary>
    /// 建造放置器：负责幽灵预览、吸附、合法性校验和落地成蓝图。
    /// 输入由 PlayerInteraction 驱动，这里不直接读按键。
    /// </summary>
    public class BuildingPlacer : MonoBehaviour
    {
        [Header("引用")]
        public BaseTerminal Terminal;
        public Camera playerCamera;
        public LayerMask groundMask = ~0;
        public LayerMask obstacleMask = ~0;

        [Header("可建造配方（顺序对应数字键 1-7）")]
        public BuildingRecipeSO[] recipes = new BuildingRecipeSO[0];

        [Header("吸附")]
        [Tooltip("位置吸附网格，0 表示不吸附")]
        public float gridSize = 1f;

        [Tooltip("每次按 R 旋转的角度")]
        public float rotationStep = 90f;

        public bool IsPlacing { get; private set; }
        public int SelectedIndex { get; private set; }
        public BuildingRecipeSO CurrentRecipe
        {
            get
            {
                if (recipes == null || recipes.Length == 0) return null;
                return recipes[Mathf.Clamp(SelectedIndex, 0, recipes.Length - 1)];
            }
        }

        public bool CurrentPlacementValid { get; private set; }
        public string InvalidReason { get; private set; }

        GameObject ghost;
        Renderer ghostRenderer;
        Material ghostMaterial;
        float ghostYaw;

        void Awake()
        {
            if (playerCamera == null)
            {
                var controller = GetComponent<PlayerController>();
                if (controller != null) playerCamera = controller.playerCamera;
            }
            if (playerCamera == null) playerCamera = Camera.main;
            if (Terminal == null) Terminal = BaseTerminal.Instance;
        }

        void Update()
        {
            if (!IsPlacing) return;
            UpdateGhost();
        }

        // ------------------------------------------------------------------
        // 模式切换
        // ------------------------------------------------------------------

        public void BeginPlacement(int index)
        {
            if (recipes == null || recipes.Length == 0)
            {
                Debug.LogWarning("[PalBaseMVP] 没有配置可建造配方");
                return;
            }

            SelectedIndex = Mathf.Clamp(index, 0, recipes.Length - 1);
            IsPlacing = true;
            ghostYaw = 0f;
            BuildGhost();
        }

        public void SelectRecipe(int index)
        {
            if (!IsPlacing) BeginPlacement(index);
            else
            {
                SelectedIndex = Mathf.Clamp(index, 0, recipes.Length - 1);
                ghostYaw = 0f;
                BuildGhost();
            }
        }

        public void ExitPlacement()
        {
            IsPlacing = false;
            DestroyGhost();
        }

        public void RotateGhost()
        {
            ghostYaw = Mathf.Repeat(ghostYaw + rotationStep, 360f);
            if (ghost != null) ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);
        }

        // ------------------------------------------------------------------
        // 幽灵
        // ------------------------------------------------------------------

        void BuildGhost()
        {
            DestroyGhost();

            var recipe = CurrentRecipe;
            if (recipe == null) return;

            ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ghost.name = "BuildGhost";
            ghost.layer = 2; // Ignore Raycast

            var colliderRef = ghost.GetComponent<Collider>();
            if (colliderRef != null) DestroySafe(colliderRef);

            Vector3 size = recipe.footprint;
            ghost.transform.localScale = new Vector3(size.x * 0.92f, size.y * 0.72f, size.z * 0.92f);
            ghost.transform.position = new Vector3(0f, size.y * 0.36f, 0f);

            ghostRenderer = ghost.GetComponent<Renderer>();
            if (ghostRenderer != null)
            {
                ghostMaterial = ghostRenderer.material;
                if (ghostMaterial == null) ghostMaterial = MaterialLibrary.Create(new Color(0.4f, 0.9f, 0.5f), "BuildGhost");
                ghostRenderer.sharedMaterial = ghostMaterial;
            }
        }

        void DestroyGhost()
        {
            if (ghost != null) DestroySafe(ghost);
            ghost = null;
            ghostRenderer = null;
        }

        void UpdateGhost()
        {
            var recipe = CurrentRecipe;
            if (recipe == null) return;

            if (ghost == null) BuildGhost();
            if (ghost == null) return;

            Vector3 position;
            if (!TryGetGroundPoint(out position))
            {
                CurrentPlacementValid = false;
                InvalidReason = "鼠标没指到地面";
                ghost.SetActive(false);
                return;
            }

            ghost.SetActive(true);

            if (gridSize > 0.01f)
            {
                position.x = Mathf.Round(position.x / gridSize) * gridSize;
                position.z = Mathf.Round(position.z / gridSize) * gridSize;
            }

            Vector3 size = recipe.footprint;
            ghost.transform.position = new Vector3(position.x, position.y + size.y * 0.36f, position.z);
            ghost.transform.rotation = Quaternion.Euler(0f, ghostYaw, 0f);

            CurrentPlacementValid = CheckPlacement(recipe, position, out string reason);
            InvalidReason = reason;

            if (ghostMaterial != null)
            {
                Color color = CurrentPlacementValid
                    ? new Color(0.35f, 0.9f, 0.45f)
                    : new Color(0.95f, 0.35f, 0.3f);
                MaterialLibrary.ApplyColor(ghostMaterial, color);
            }
        }

        bool TryGetGroundPoint(out Vector3 point)
        {
            point = Vector3.zero;

            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 200f, groundMask, QueryTriggerInteraction.Ignore)) return false;

            point = hit.point;
            return true;
        }

        // ------------------------------------------------------------------
        // 校验
        // ------------------------------------------------------------------

        public bool CheckPlacement(BuildingRecipeSO recipe, Vector3 position, out string reason)
        {
            reason = string.Empty;
            if (recipe == null) { reason = "没有配方"; return false; }

            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null) { reason = "场景里没有帕鲁终端"; return false; }

            if (!Terminal.IsInsideRadius(position))
            {
                reason = "超出据点范围";
                return false;
            }

            Vector3 size = recipe.footprint;
            Vector3 center = new Vector3(position.x, position.y + size.y * 0.5f + 0.05f, position.z);
            Vector3 half = new Vector3(size.x * 0.45f, size.y * 0.45f, size.z * 0.45f);

            Collider[] hits = Physics.OverlapBox(center, half, Quaternion.Euler(0f, ghostYaw, 0f), obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit == null) continue;

                // 地面和玩家自己不算阻挡
                if (hit.gameObject.layer == LayerMask.NameToLayer("Ignore Raycast")) continue;
                if (hit.GetComponentInParent<BuildingInstance>() != null)
                {
                    reason = "和已有建筑重叠";
                    return false;
                }
                if (hit.GetComponentInParent<PalAgent>() != null)
                {
                    reason = "有帕鲁挡着";
                    return false;
                }
                if (hit.GetComponentInParent<CharacterController>() != null)
                {
                    reason = "有角色挡着";
                    return false;
                }
                if (hit.GetComponentInParent<PalBaseMVP.Storage.WorldItemDrop>() != null) continue;

                // 剩下就是地形，只在顶面附近才算阻挡
                if (hit.bounds.max.y < position.y + 0.15f) continue;

                reason = "这里放不下";
                return false;
            }

            if (Terminal.Storage != null && !Terminal.Storage.CanAfford(recipe.buildCost))
            {
                reason = "材料不足";
                return false;
            }

            return true;
        }

        // ------------------------------------------------------------------
        // 落地
        // ------------------------------------------------------------------

        /// <summary>把当前幽灵位置变成一张真实蓝图，成功返回新建筑。</summary>
        public BuildingInstance Place()
        {
            if (!IsPlacing) return null;

            var recipe = CurrentRecipe;
            if (recipe == null) return null;
            if (ghost == null) return null;

            Vector3 position = new Vector3(ghost.transform.position.x, ghost.transform.position.y - recipe.footprint.y * 0.36f, ghost.transform.position.z);

            if (!CheckPlacement(recipe, position, out string reason))
            {
                Debug.Log("[PalBaseMVP] 建造失败：" + reason);
                return null;
            }

            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal.Storage != null && !Terminal.Storage.TryConsume(recipe.buildCost))
            {
                Debug.Log("[PalBaseMVP] 建造失败：材料不足");
                return null;
            }

            BuildingInstance instance = SpawnBlueprint(recipe, position, ghostYaw);
            Terminal.RequestNavMeshRebuild();

            // 连续建造：材料不够就自动退出
            if (Terminal.Storage != null && !Terminal.Storage.CanAfford(recipe.buildCost))
            {
                ExitPlacement();
            }

            return instance;
        }

        public BuildingInstance SpawnBlueprint(BuildingRecipeSO recipe, Vector3 position, float yaw)
        {
            if (recipe == null) return null;

            GameObject root = GameObject.Find("Buildings");
            if (root == null) root = new GameObject("Buildings");

            var go = new GameObject("Building_" + recipe.buildingId);
            go.transform.SetParent(root.transform, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            var instance = go.AddComponent<BuildingInstance>();
            instance.Initialize(recipe, Terminal, false);
            return instance;
        }

        static void DestroySafe(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
