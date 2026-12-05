using UnityEngine;
using UnityEngine.Events;
using Yarn.Unity;

namespace LevelsKit {
    // Разговоры с жителями. Один DialogueRunner на уровень: переменные Yarn общие, жители помнят, кто что сказал.
    // Пока идёт разговор, управление персонажем выключено (LevelsPlayer.SetControl), курсор показан
    // (ответы можно выбирать мышью), персонаж и собеседник поворачиваются друг к другу.
    public class LevelsDialogue : MonoBehaviour
    {
        public static LevelsDialogue Instance { get; private set; }

        public DialogueRunner runner;
        public float playerTurnSpeed = 8f;
        [Tooltip("Поворачивать персонажа к собеседнику. Выключите, если ваш контроллер сам управляет поворотом")]
        public bool turnPlayer = true;
        public UnityEvent onDialogueStart = new UnityEvent();
        public UnityEvent onDialogueEnd = new UnityEvent();

        Villager current;
        Transform player;
        bool talking;
        int startFrame;
        CursorLockMode savedLock;
        bool savedVisible;

        public bool IsTalking => talking;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Talk(Villager villager)
        {
            if (talking || runner == null || runner.IsDialogueRunning || string.IsNullOrEmpty(villager.dialogueNode))
                return;

            current = villager;
            player = LevelsPlayer.Find();
            SetDialogueMode(true);
            startFrame = Time.frameCount;
            current.LookAt(player);
            _ = runner.StartDialogue(villager.dialogueNode);
        }

        void Update()
        {
            if (!talking)
                return;

            if (turnPlayer && player != null && current != null)
            {
                Vector3 dir = current.transform.position - player.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    player.rotation = Quaternion.Slerp(player.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-playerTurnSpeed * Time.deltaTime));
            }

            if (Time.frameCount > startFrame + 1 && !runner.IsDialogueRunning)
                EndTalk();
        }

        void EndTalk()
        {
            if (current != null)
                current.LookAt(null);
            current = null;
            SetDialogueMode(false);
        }

        void SetDialogueMode(bool on)
        {
            talking = on;
            if (on)
            {
                savedLock = Cursor.lockState;
                savedVisible = Cursor.visible;
            }
            LevelsPlayer.SetControl(!on);
            if (on)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                onDialogueStart.Invoke();
            }
            else
            {
                Cursor.lockState = savedLock;
                Cursor.visible = savedVisible;
                onDialogueEnd.Invoke();
            }
        }
    }
}
