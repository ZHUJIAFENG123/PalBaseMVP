using UnityEngine;
using PalBaseMVP.Base;

namespace PalBaseMVP.Pal
{
    /// <summary>
    /// 3D 里最容易踩的坑：帕鲁卡树上、卡屋顶、卡台阶，然后饿死在原地。
    /// 这里做两道保险：
    ///   1) 连续 3 秒位移过小 → 重新寻路
    ///   2) 再次卡住 → 直接瞬移回终端旁的安全点（绝不让产线卡停）
    /// </summary>
    [RequireComponent(typeof(PalAgent))]
    public class PalStuckRecovery : MonoBehaviour
    {
        public PalAgent pal;

        [Header("判定窗口")]
        [Tooltip("观察窗口（秒）")]
        public float checkWindow = 3f;

        [Tooltip("窗口内位移小于这个距离就算卡住")]
        public float minMoveDistance = 0.3f;

        [Header("脱困")]
        [Tooltip("连续卡住多少次后直接瞬移保底")]
        public int escapeLimit = 2;

        Vector3 windowStart;
        float windowTimer;
        int stuckCount;

        void Awake()
        {
            if (pal == null) pal = GetComponent<PalAgent>();
            windowStart = transform.position;
        }

        void Update()
        {
            if (pal == null) return;

            if (!pal.ShouldBeMoving)
            {
                windowTimer = 0f;
                windowStart = transform.position;
                return;
            }

            windowTimer += Time.deltaTime;
            if (windowTimer < checkWindow) return;

            float moved = Vector3.Distance(transform.position, windowStart);
            windowTimer = 0f;
            windowStart = transform.position;

            if (moved >= minMoveDistance)
            {
                stuckCount = 0;
                return;
            }

            stuckCount++;
            Escape();
        }

        void Escape()
        {
            if (stuckCount >= escapeLimit)
            {
                Vector3 safePoint = transform.position;

                var terminal = pal.Terminal != null ? pal.Terminal : BaseTerminal.Instance;
                if (terminal != null) safePoint = terminal.GetSafePoint();

                pal.WarpTo(safePoint);
                pal.OnPalMessage("卡住了，传送回终端");
                stuckCount = 0;
                return;
            }

            pal.RepathCurrentTarget();
            pal.OnPalMessage("卡住了，重新找路");
        }
    }
}
