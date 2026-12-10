using UnityEngine;

namespace PalBaseMVP.Player
{
    /// <summary>
    /// 第三人称角色控制：WASD 移动、Shift 冲刺、空格跳跃，
    /// 相机用自己算的轨道相机 + SphereCast 防穿墙，不依赖 Cinemachine。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("引用")]
        public Camera playerCamera;
        public Transform carryAnchor;

        [Header("移动")]
        public float walkSpeed = 5f;
        public float sprintSpeed = 8.5f;
        public float acceleration = 18f;
        public float rotationSpeed = 14f;
        public float jumpHeight = 1.25f;
        public float gravity = -24f;

        [Header("相机")]
        public float cameraDistance = 5.5f;
        public float minCameraDistance = 1.8f;
        public float maxCameraDistance = 9f;
        public float cameraHeight = 1.55f;
        public float mouseSensitivity = 2.6f;
        public float minPitch = -22f;
        public float maxPitch = 62f;
        public float cameraCollisionRadius = 0.3f;
        public LayerMask cameraCollisionMask = ~0;

        [Header("按键")]
        public KeyCode sprintKey = KeyCode.LeftShift;
        public KeyCode jumpKey = KeyCode.Space;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public bool IsSprinting { get; private set; }
        public Vector3 Velocity { get { return velocity; } }
        public Transform CarryAnchor { get { return carryAnchor; } }

        CharacterController controller;
        Vector3 velocity;
        Vector3 horizontalVelocity;
        float currentCameraDistance;
        float verticalVelocity;

        void Awake()
        {
            controller = GetComponent<CharacterController>();

            if (playerCamera == null) playerCamera = Camera.main;

            if (carryAnchor == null)
            {
                var anchor = new GameObject("CarryAnchor");
                anchor.transform.SetParent(transform, false);
                anchor.transform.localPosition = new Vector3(0f, 1.05f, 0.95f);
                carryAnchor = anchor.transform;
            }

            Yaw = transform.eulerAngles.y;
            Pitch = 12f;
            currentCameraDistance = cameraDistance;
        }

        void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Update()
        {
            UpdateLook();
            UpdateMove();
        }

        void LateUpdate()
        {
            UpdateCamera();
        }

        // ------------------------------------------------------------------
        // 视角
        // ------------------------------------------------------------------

        void UpdateLook()
        {
            // 按住右键转视角，松开右键把鼠标还给建造/交互
            if (Input.GetMouseButton(1))
            {
                Yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
                Pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
                Pitch = Mathf.Clamp(Pitch, minPitch, maxPitch);
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                cameraDistance = Mathf.Clamp(cameraDistance - scroll * 4f, minCameraDistance, maxCameraDistance);
            }
        }

        // ------------------------------------------------------------------
        // 移动
        // ------------------------------------------------------------------

        void UpdateMove()
        {
            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");

            Vector3 input = new Vector3(horizontal, 0f, vertical);
            if (input.sqrMagnitude > 1f) input.Normalize();

            Quaternion yawRotation = Quaternion.Euler(0f, Yaw, 0f);
            Vector3 wishDirection = yawRotation * Vector3.forward * input.z + yawRotation * Vector3.right * input.x;

            IsSprinting = Input.GetKey(sprintKey) && input.sqrMagnitude > 0.01f;
            float targetSpeed = IsSprinting ? sprintSpeed : walkSpeed;

            Vector3 targetVelocity = wishDirection * targetSpeed;
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, acceleration * Time.deltaTime);

            // 朝向跟着移动方向走（没有输入时保持不动）
            if (wishDirection.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(wishDirection, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }

            // 重力与跳跃
            if (controller.isGrounded)
            {
                if (verticalVelocity < 0f) verticalVelocity = -2f;

                if (Input.GetKeyDown(jumpKey))
                {
                    verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                }
            }

            verticalVelocity += gravity * Time.deltaTime;

            velocity = horizontalVelocity + Vector3.up * verticalVelocity;
            controller.Move(velocity * Time.deltaTime);
        }

        // ------------------------------------------------------------------
        // 相机
        // ------------------------------------------------------------------

        void UpdateCamera()
        {
            if (playerCamera == null) return;

            Vector3 pivot = transform.position + Vector3.up * cameraHeight;
            Quaternion rotation = Quaternion.Euler(Pitch, Yaw, 0f);

            Vector3 back = rotation * Vector3.back;
            float targetDistance = cameraDistance;

            RaycastHit hit;
            if (Physics.SphereCast(pivot, cameraCollisionRadius, back, out hit, cameraDistance, cameraCollisionMask, QueryTriggerInteraction.Ignore))
            {
                targetDistance = Mathf.Max(minCameraDistance, hit.distance - 0.05f);
            }

            currentCameraDistance = Mathf.Lerp(currentCameraDistance, targetDistance, 1f - Mathf.Exp(-18f * Time.deltaTime));

            playerCamera.transform.position = pivot + back * currentCameraDistance;
            playerCamera.transform.rotation = rotation;
        }

        /// <summary>抱摔时用：把帕鲁放下的位置。</summary>
        public Vector3 GetDropPosition()
        {
            Vector3 forward = Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward;
            return transform.position + forward * 1.6f + Vector3.up * 0.4f;
        }
    }
}
