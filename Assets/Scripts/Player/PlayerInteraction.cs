using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Data;
using PalBaseMVP.Pal;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Player
{
    /// <summary>
    /// 玩家交互：建造模式开关、选配方、放置；
    /// 抱帕鲁 / 扔帕鲁；捡地上的掉落物直接塞仓库。
    /// </summary>
    public class PlayerInteraction : MonoBehaviour
    {
        [Header("引用")]
        public PlayerController controller;
        public Camera playerCamera;
        public BuildingPlacer placer;
        public BaseTerminal Terminal;

        [Header("参数")]
        [Tooltip("看向帕鲁时能抱起的最远距离")]
        public float carryDistance = 6.5f;

        [Tooltip("按 E 一键收物资的半径")]
        public float pickupRadius = 4f;

        [Tooltip("扔帕鲁的力度")]
        public float throwForce = 8f;

        public PalAgent CarriedPal { get; private set; }
        public string HintText { get; private set; }

        void Awake()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (placer == null) placer = GetComponent<BuildingPlacer>();
            if (playerCamera == null && controller != null) playerCamera = controller.playerCamera;
            if (playerCamera == null) playerCamera = Camera.main;
            if (Terminal == null) Terminal = BaseTerminal.Instance;
        }

        void Update()
        {
            if (placer != null && placer.IsPlacing)
            {
                HandleBuildMode();
                return;
            }

            HandleBuildShortcuts();

            if (Input.GetKeyDown(KeyCode.F)) ToggleCarry();
            if (Input.GetKeyDown(KeyCode.E)) CollectNearbyDrops();
            if (Input.GetMouseButtonDown(0)) TryCarryLookedPal();

            UpdateHint();
        }

        // ------------------------------------------------------------------
        // 建造
        // ------------------------------------------------------------------

        void HandleBuildShortcuts()
        {
            for (int i = 0; i < 7; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    if (placer != null) placer.BeginPlacement(i);
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.B) && placer != null)
            {
                placer.BeginPlacement(placer.SelectedIndex);
            }
        }

        void HandleBuildMode()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                placer.ExitPlacement();
                return;
            }

            if (Input.GetKeyDown(KeyCode.R)) placer.RotateGhost();

            for (int i = 0; i < 7; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    placer.SelectRecipe(i);
                    break;
                }
            }

            if (Input.GetMouseButtonDown(0))
            {
                var built = placer.Place();
                if (built != null)
                {
                    HintText = "已放置蓝图：" + built.DisplayName;
                }
            }

            var recipe = placer.CurrentRecipe;
            if (recipe != null)
            {
                string state = placer.CurrentPlacementValid ? "可以放置" : placer.InvalidReason;
                HintText = recipe.displayName + "　" + recipe.GetCostText() + "　" + state;
            }
        }

        // ------------------------------------------------------------------
        // 抱帕鲁
        // ------------------------------------------------------------------

        void ToggleCarry()
        {
            if (CarriedPal != null)
            {
                ThrowCarried();
                return;
            }

            PalAgent target = FindLookedPal();
            if (target == null) target = FindNearestPal();

            if (target == null) return;
            BeginCarry(target);
        }

        void TryCarryLookedPal()
        {
            if (CarriedPal != null) return;

            PalAgent target = FindLookedPal();
            if (target != null) BeginCarry(target);
        }

        void BeginCarry(PalAgent pal)
        {
            if (pal == null || pal.Carry == null) return;
            if (pal.IsCarried) return;

            Transform anchor = controller != null ? controller.CarryAnchor : null;
            if (anchor == null) anchor = transform;

            if (!pal.Carry.BeginCarry(anchor)) return;

            CarriedPal = pal;
            pal.NotifyPickedUp();
            HintText = "抱起了 " + pal.DisplayName + "，按 F 扔出去指派工作";
        }

        void ThrowCarried()
        {
            if (CarriedPal == null) return;

            var pal = CarriedPal;
            CarriedPal = null;

            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            Vector3 direction = cam != null ? cam.transform.forward : transform.forward;

            pal.Carry.Throw(direction, throwForce);
            HintText = "扔出 " + pal.DisplayName;
        }

        PalAgent FindLookedPal()
        {
            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            if (cam == null) return null;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, carryDistance, ~0, QueryTriggerInteraction.Collide)) return null;

            var pal = hit.collider.GetComponentInParent<PalAgent>();
            if (pal == null) return null;
            if (pal.IsCarried) return null;
            return pal;
        }

        PalAgent FindNearestPal()
        {
            Vector3 origin = transform.position + transform.forward * 1.5f;
            Collider[] hits = Physics.OverlapSphere(origin, 2.5f, ~0, QueryTriggerInteraction.Collide);

            PalAgent best = null;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                var pal = hits[i].GetComponentInParent<PalAgent>();
                if (pal == null || pal.IsCarried) continue;

                float distance = Vector3.Distance(transform.position, pal.transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = pal;
                }
            }

            return best;
        }

        // ------------------------------------------------------------------
        // 捡物资
        // ------------------------------------------------------------------

        void CollectNearbyDrops()
        {
            if (Terminal == null) Terminal = BaseTerminal.Instance;
            if (Terminal == null || Terminal.Storage == null) return;

            Collider[] hits = Physics.OverlapSphere(transform.position, pickupRadius, ~0, QueryTriggerInteraction.Collide);

            int collected = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                var drop = hits[i].GetComponentInParent<WorldItemDrop>();
                if (drop == null || drop.IsPickedUp) continue;

                int deposited = Terminal.Storage.Deposit(drop.resource, drop.amount, transform.position);
                if (deposited > 0)
                {
                    drop.Consume(deposited);
                    collected += deposited;
                }
            }

            if (collected > 0) HintText = "收进仓库：" + collected;
        }

        // ------------------------------------------------------------------
        // 提示
        // ------------------------------------------------------------------

        void UpdateHint()
        {
            if (CarriedPal != null)
            {
                HintText = "抱着 " + CarriedPal.DisplayName + "　按 F 扔出去";
                return;
            }

            PalAgent looked = FindLookedPal();
            if (looked != null)
            {
                HintText = "左键 / F 抱起 " + looked.DisplayName;
                return;
            }

            HintText = null;
        }
    }
}
