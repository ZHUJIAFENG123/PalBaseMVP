using System.Collections;
using UnityEngine;
using PalBaseMVP.Base;
using PalBaseMVP.Core;
using PalBaseMVP.Pal;

namespace PalBaseMVP.Storage
{
    /// <summary>
    /// 世界掉落物。采集与生产产出实体掉落，搬运帕鲁把掉落物送进储物箱，
    /// 形成可视化物流闭环——玩家能直接看到基地自己转起来。
    /// </summary>
    public class WorldItemDrop : MonoBehaviour
    {
        [Header("内容")]
        public ResourceType resource = ResourceType.Wood;
        public int amount = 1;

        [Header("表现")]
        public float bobHeight = 0.12f;
        public float bobSpeed = 2.2f;
        public float spinSpeed = 55f;

        Vector3 basePosition;
        float bobPhase;
        Renderer cachedRenderer;
        Collider cachedCollider;

        public bool IsPickedUp { get; private set; }
        public PalAgent Carrier { get; private set; }

        /// <summary>生成一个掉落物，并把搬运工单挂到据点任务板。</summary>
        public static WorldItemDrop Spawn(ResourceType type, int amount, Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Drop_" + type + "_" + amount;

            float scale = 0.26f + 0.05f * Mathf.Clamp(amount, 1, 6);
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = position + Vector3.up * (scale * 0.5f);

            var drop = go.AddComponent<WorldItemDrop>();
            drop.resource = type;
            drop.amount = Mathf.Max(1, amount);
            drop.Setup();
            return drop;
        }

        void Setup()
        {
            cachedRenderer = GetComponent<Renderer>();
            if (cachedRenderer != null)
            {
                cachedRenderer.sharedMaterial = MaterialLibrary.Create(MaterialLibrary.ColorOf(resource), "DropMat_" + resource);
            }

            cachedCollider = GetComponent<Collider>();
            if (cachedCollider != null) cachedCollider.isTrigger = true;

            // 落到地面上，避免悬空
            RaycastHit hit;
            Vector3 origin = transform.position + Vector3.up * 3f;
            if (Physics.Raycast(origin, Vector3.down, out hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point + Vector3.up * transform.localScale.y * 0.5f;
            }

            basePosition = transform.position;
            bobPhase = Random.Range(0f, Mathf.PI * 2f);

            if (Application.isPlaying) StartCoroutine(PublishHaulJobNextFrame());
        }

        void Start()
        {
            // 场景里预置的掉落物（编辑器摆好的）走 Awake 时字段还没反序列化完，
            // 这里补一次初始化，避免它因为没有 basePosition 而瞬移到世界原点。
            if (cachedRenderer == null) Setup();
        }

        void Update()
        {
            if (IsPickedUp) return;

            bobPhase += Time.deltaTime * bobSpeed;
            transform.position = basePosition + Vector3.up * (Mathf.Sin(bobPhase) * bobHeight);
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        IEnumerator PublishHaulJobNextFrame()
        {
            yield return null;
            var terminal = BaseTerminal.Instance;
            if (terminal != null && terminal.Jobs != null)
            {
                terminal.Jobs.PublishHaulTicket(this);
            }
        }

        /// <summary>被帕鲁捡起：隐藏实体，取消该掉落物对应的搬运工单。</summary>
        public void OnPickedUp(PalAgent pal)
        {
            if (IsPickedUp) return;

            IsPickedUp = true;
            Carrier = pal;

            if (cachedRenderer != null) cachedRenderer.enabled = false;
            if (cachedCollider != null) cachedCollider.enabled = false;

            var terminal = BaseTerminal.Instance;
            if (terminal != null && terminal.Jobs != null) terminal.Jobs.CancelTicketsFor(this);
        }

        /// <summary>取走一部分内容，返回实际取走的数量。</summary>
        public int Consume(int count)
        {
            if (count <= 0) return 0;

            int taken = Mathf.Min(count, amount);
            amount -= taken;

            if (amount <= 0)
            {
                Destroy(gameObject);
            }
            return taken;
        }

        /// <summary>被放下：重新出现在地面上并重新发布搬运工单。</summary>
        public void DropBack(Vector3 worldPosition)
        {
            IsPickedUp = false;
            Carrier = null;

            transform.position = worldPosition;
            RaycastHit hit;
            Vector3 origin = worldPosition + Vector3.up * 3f;
            if (Physics.Raycast(origin, Vector3.down, out hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point + Vector3.up * transform.localScale.y * 0.5f;
            }
            basePosition = transform.position;

            if (cachedRenderer != null) cachedRenderer.enabled = true;
            if (cachedCollider != null) cachedCollider.enabled = true;

            if (Application.isPlaying) StartCoroutine(PublishHaulJobNextFrame());
        }

        /// <summary>取出内容并销毁自身（被玩家捡走 / 存档等场合用）。</summary>
        public ItemStack Take()
        {
            var stack = new ItemStack(resource, amount);
            amount = 0;
            Destroy(gameObject);
            return stack;
        }
    }
}
