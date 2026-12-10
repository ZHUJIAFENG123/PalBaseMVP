using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace PalBaseMVP.Pal
{
    /// <summary>
    /// 玩家抱起 / 扔出帕鲁的表现层。
    /// “把活物抱起来扔到指定设施上指派工作”是这套玩法最有手感的一环。
    /// </summary>
    [RequireComponent(typeof(PalAgent))]
    public class PalCarryInteraction : MonoBehaviour
    {
        public PalAgent pal;

        [Header("抱在手上的偏移")]
        public Vector3 carryLocalOffset = new Vector3(0f, 1.05f, 0.95f);

        [Header("扔出去")]
        public float throwForce = 7f;
        public float throwLift = 4.5f;

        public bool IsCarried { get; private set; }
        public bool IsThrowing { get; private set; }

        NavMeshAgent agent;
        Collider[] colliders = new Collider[0];
        Transform carryAnchor;
        Coroutine throwRoutine;

        void Awake()
        {
            if (pal == null) pal = GetComponent<PalAgent>();
            CacheComponents();
        }

        public void Setup(PalAgent owner)
        {
            pal = owner;
            CacheComponents();
        }

        void CacheComponents()
        {
            agent = GetComponent<NavMeshAgent>();
            colliders = GetComponentsInChildren<Collider>(true);
        }

        // ------------------------------------------------------------------
        // 抱起
        // ------------------------------------------------------------------

        public bool BeginCarry(Transform anchor)
        {
            if (IsCarried || IsThrowing) return false;
            if (anchor == null) return false;

            StopThrow();

            IsCarried = true;
            carryAnchor = anchor;

            SetAgentEnabled(false);
            SetCollidersEnabled(false);

            transform.SetParent(anchor, true);
            transform.localPosition = carryLocalOffset;
            transform.localRotation = Quaternion.identity;

            pal.NotifyPickedUp();
            return true;
        }

        /// <summary>原地放下（不扔）。</summary>
        public void DropHere()
        {
            if (!IsCarried) return;
            ReleaseCarry();
            Land();
        }

        // ------------------------------------------------------------------
        // 扔出
        // ------------------------------------------------------------------

        public void Throw(Vector3 direction, float force)
        {
            if (!IsCarried) return;

            DetachFromAnchor();

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) direction = transform.forward;
            direction.Normalize();

            Vector3 velocity = direction * Mathf.Max(1f, force) + Vector3.up * throwLift;

            IsCarried = false;
            IsThrowing = true;
            SetCollidersEnabled(false);

            if (throwRoutine != null) StopCoroutine(throwRoutine);
            throwRoutine = StartCoroutine(ThrowArc(velocity));
        }

        IEnumerator ThrowArc(Vector3 velocity)
        {
            float elapsed = 0f;
            float spin = Random.Range(-360f, 360f);

            while (elapsed < 4f)
            {
                elapsed += Time.deltaTime;

                velocity += Physics.gravity * Time.deltaTime;
                Vector3 step = velocity * Time.deltaTime;

                if (velocity.y < 0f)
                {
                    RaycastHit hit;
                    if (Physics.Raycast(transform.position + Vector3.up * 0.15f, Vector3.down, out hit, 1.2f))
                    {
                        transform.position = hit.point;
                        break;
                    }
                }

                transform.position += step;
                transform.Rotate(Vector3.up, spin * Time.deltaTime, Space.World);

                yield return null;
            }

            throwRoutine = null;
            IsThrowing = false;
            Land();
        }

        void StopThrow()
        {
            if (throwRoutine != null)
            {
                StopCoroutine(throwRoutine);
                throwRoutine = null;
            }
            IsThrowing = false;
        }

        // ------------------------------------------------------------------
        // 落地 / 恢复
        // ------------------------------------------------------------------

        void ReleaseCarry()
        {
            IsCarried = false;
            DetachFromAnchor();
            SetCollidersEnabled(true);
        }

        void DetachFromAnchor()
        {
            transform.SetParent(null, true);
            carryAnchor = null;
        }

        /// <summary>落地：贴回 NavMesh、恢复寻路，并通知 Agent 结算。</summary>
        void Land()
        {
            SetCollidersEnabled(true);

            Vector3 position = transform.position;
            NavMeshHit hit;
            if (NavMesh.SamplePosition(position + Vector3.up * 0.5f, out hit, 4f, NavMesh.AllAreas))
            {
                position = hit.position;
            }
            transform.position = position;

            SetAgentEnabled(true);
            if (agent != null && agent.isOnNavMesh) agent.Warp(position);

            pal.NotifyLanded();
        }

        void SetAgentEnabled(bool enabledState)
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (agent == null) return;

            if (enabledState)
            {
                agent.enabled = true;
                if (agent.isOnNavMesh) agent.isStopped = false;
            }
            else
            {
                if (agent.isOnNavMesh) agent.ResetPath();
                agent.enabled = false;
            }
        }

        void SetCollidersEnabled(bool enabledState)
        {
            if (colliders == null || colliders.Length == 0) CacheComponents();

            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null) continue;
                colliders[i].enabled = enabledState;
            }
        }
    }
}
