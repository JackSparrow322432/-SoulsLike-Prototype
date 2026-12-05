using UnityEngine;

namespace LevelsKit {
    // Тестовый персонаж для проверки уровней без вашей игры: капсула от третьего лица.
    // WASD — идти, мышь — камера, E — говорить. Замените своим префабом в Level Setup → LevelsPlayerSpawner.
    [RequireComponent(typeof(CharacterController))]
    public class SimplePlayerController : MonoBehaviour
    {
        public float speed = 4.5f;
        public float turnSpeed = 12f;
        public float gravity = -20f;

        CharacterController controller;
        Transform cameraPivot;
        Camera cam;
        float yaw, pitch = 12f, verticalSpeed;
        bool controlEnabled = true;

        public static SimplePlayerController Create(Vector3 position, Quaternion rotation)
        {
            GameObject go = new GameObject("Test Player (LevelsKit)");
            go.tag = "Player";
            go.transform.SetPositionAndRotation(position, rotation);
            CharacterController cc = go.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.height = 1.8f;
            cc.radius = 0.3f;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(nose.GetComponent<Collider>());
            nose.transform.SetParent(go.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.5f, 0.3f);
            nose.transform.localScale = new Vector3(0.15f, 0.1f, 0.2f);

            return go.AddComponent<SimplePlayerController>();
        }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            yaw = transform.eulerAngles.y;

            cameraPivot = new GameObject("Test Camera Pivot").transform;
            cam = Camera.main;
            if (cam == null)
            {
                GameObject camGo = new GameObject("Test Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                cam.nearClipPlane = 0.1f;
            }
            cam.transform.SetParent(cameraPivot, false);
            cam.transform.localPosition = new Vector3(0f, 0f, -4f);
            cam.transform.localRotation = Quaternion.identity;
            SnapCamera();
            SetCursor(true);
        }

        void OnLevelsControl(bool enabled)
        {
            controlEnabled = enabled;
            SetCursor(enabled);
        }

        void OnLevelsTeleported()
        {
            yaw = transform.eulerAngles.y;
            pitch = 12f;
            SnapCamera();
        }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            Vector2 move = controlEnabled ? LevelsInput.Move() : Vector2.zero;
            if (controlEnabled)
            {
                Vector2 look = LevelsInput.Look();
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, -20f, 60f);
            }

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 velocity = (forward * move.y + right * move.x) * speed;
            if (velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(velocity), 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));

            verticalSpeed = controller.isGrounded ? -1f : verticalSpeed + gravity * Time.deltaTime;
            velocity.y = verticalSpeed;
            controller.Move(velocity * Time.deltaTime);
        }

        void LateUpdate() => SnapCamera();

        void SnapCamera()
        {
            cameraPivot.SetPositionAndRotation(transform.position + Vector3.up * 1.6f, Quaternion.Euler(pitch, yaw, 0f));
        }
    }
}
