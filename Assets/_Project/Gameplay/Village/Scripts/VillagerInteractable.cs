using UnityEngine;

namespace SG {
    // Житель деревни: подойти и нажать E — начнётся разговор (узел dialogueNode из Village.yarn).
    // Во время разговора житель поворачивается к Эйдену, после — возвращается к прежнему направлению.
    public class VillagerInteractable : Interactable
    {
        [Tooltip("Узел Yarn, с которого начинается разговор")]
        public string dialogueNode;
        [Tooltip("Имя для подсказки «Поговорить: ...»")]
        public string displayName;
        [Tooltip("Объект, который поворачивается к собеседнику (пусто — этот же)")]
        public Transform body;
        public float turnSpeed = 6f;

        Quaternion restRotation;
        Transform lookTarget;

        void Awake()
        {
            if (body == null)
                body = transform;
            restRotation = body.rotation;
            interactableText = "Поговорить: " + displayName;
        }

        public override void Interact(PlayerManager playerManager)
        {
            if (VillageDialogue.Instance != null)
                VillageDialogue.Instance.Talk(this, playerManager);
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
        }
    }
}
