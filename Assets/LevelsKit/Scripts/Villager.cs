using UnityEngine;

namespace LevelsKit {
    // Житель: подойти и нажать E — начнётся разговор (узел dialogueNode из .yarn уровня).
    // Во время разговора житель поворачивается к собеседнику, после — возвращается к прежнему направлению.
    // Когда персонаж проходит мимо, житель бросает короткую фразу (сбоку экрана, с голосом, если он есть).
    // После разговора (переменная Yarn talkedVariable = true) фразы берутся из barksAfterTalk.
    public class Villager : MonoBehaviour
    {
        [Tooltip("Узел Yarn, с которого начинается разговор")]
        public string dialogueNode;
        [Tooltip("Имя для подсказки «Поговорить: ...»")]
        public string displayName;
        [Tooltip("С какого расстояния можно заговорить")]
        public float radius = 1.4f;
        [Tooltip("Объект, который поворачивается к собеседнику (пусто — этот же)")]
        public Transform body;
        public float turnSpeed = 6f;

        [Header("Реплики на ходу")]
        public string[] barks = new string[0];
        public AudioClip[] barkClips = new AudioClip[0];
        public string[] barksAfterTalk = new string[0];
        public AudioClip[] barkAfterTalkClips = new AudioClip[0];
        [Tooltip("Переменная Yarn: после разговора (true) — фразы из barksAfterTalk")]
        public string talkedVariable;
        public Color barkColor = Color.white;
        public float barkRadius = 5f;
        [Tooltip("Не чаще, чем раз в столько секунд")]
        public float barkCooldown = 12f;
        [Tooltip("Если персонаж стоит рядом, повторить через столько секунд")]
        public float lingerRepeat = 25f;

        // Двое жителей не говорят одновременно
        static float lastAnyBarkTime = -100f;
        const float GlobalBarkGap = 2.5f;

        Quaternion restRotation;
        Transform lookTarget;
        Transform player;
        AudioSource voice;
        bool wasNear, pending;
        float lastBarkTime = -100f;
        int lastIndex = -1;

        void Awake()
        {
            if (body == null)
                body = transform;
            restRotation = body.rotation;

            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0.75f;
            voice.minDistance = 3f;
            voice.maxDistance = 18f;
            voice.rolloffMode = AudioRolloffMode.Linear;
        }

        public void LookAt(Transform target) => lookTarget = target;

        void Update()
        {
            Quaternion goal = restRotation;
            if (lookTarget != null)
            {
                Vector3 dir = lookTarget.position - body.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    goal = Quaternion.LookRotation(dir);
            }
            body.rotation = Quaternion.Slerp(body.rotation, goal, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));

            if (player == null)
                player = LevelsPlayer.Find();
            if (player == null)
                return;
            UpdateTalkPrompt();
            UpdateBarks();
        }

        void UpdateTalkPrompt()
        {
            LevelsDialogue dialogue = LevelsDialogue.Instance;
            if (dialogue == null || dialogue.IsTalking || string.IsNullOrEmpty(dialogueNode))
                return;
            Vector3 offset = player.position - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance > radius + 0.6f)
                return;
            LevelsPrompt.Show(this, "Поговорить: " + displayName + "  [E]", distance);
            if (LevelsInput.InteractPressed())
                dialogue.Talk(this);
        }

        void UpdateBarks()
        {
            if (barks.Length == 0 && barksAfterTalk.Length == 0)
                return;

            // Static переживает перезапуск Play без перезагрузки домена, а Time.time — нет
            if (lastAnyBarkTime > Time.time)
                lastAnyBarkTime = -100f;
            bool talking = LevelsDialogue.Instance != null && LevelsDialogue.Instance.IsTalking;
            bool near = (player.position - transform.position).sqrMagnitude < barkRadius * barkRadius;
            if (near && !wasNear)
                pending = true;
            if (!near)
                pending = false;
            if (near && !talking && Time.time - lastBarkTime > lingerRepeat)
                pending = true;
            wasNear = near;

            if (!pending || talking || Time.time - lastBarkTime < barkCooldown || Time.time - lastAnyBarkTime < GlobalBarkGap)
                return;

            pending = false;
            Bark();
        }

        void Bark()
        {
            bool after = HasTalked() && barksAfterTalk.Length > 0;
            string[] lines = after ? barksAfterTalk : barks;
            AudioClip[] clips = after ? barkAfterTalkClips : barkClips;
            if (lines.Length == 0)
                return;

            int index = Random.Range(0, lines.Length);
            if (lines.Length > 1 && index == lastIndex)
                index = (index + 1) % lines.Length;
            lastIndex = index;

            lastBarkTime = lastAnyBarkTime = Time.time;
            if (LevelsBarks.Instance != null)
                LevelsBarks.Instance.Show(displayName, lines[index], barkColor);
            if (index < clips.Length && clips[index] != null)
                voice.PlayOneShot(clips[index]);
        }

        bool HasTalked()
        {
            if (string.IsNullOrEmpty(talkedVariable) || LevelsDialogue.Instance == null || LevelsDialogue.Instance.runner == null)
                return false;
            var storage = LevelsDialogue.Instance.runner.VariableStorage;
            return storage != null && storage.TryGetValue(talkedVariable, out bool talked) && talked;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
