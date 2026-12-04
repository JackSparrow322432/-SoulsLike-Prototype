using System.Collections;
using UnityEngine;
using Yarn.Unity;

namespace SG {
    // Серафима: короткие реплики в бою через отдельный DialogueRunner (без кнопок, автопрокрутка).
    public class SeraphimaVoice : MonoBehaviour
    {
        [SerializeField] DialogueRunner barkRunner;
        [SerializeField] float barkCooldown = 6f;
        [Range(0f, 1f)] [SerializeField] float barkChance = 0.5f;

        float nextBark;
        DialogueRunner[] otherRunners;

        void Awake()
        {
            // Все остальные раннеры (сюжетные диалоги): пока они идут, реплики в бою молчат
            otherRunners = System.Array.FindAll(
                FindObjectsByType<DialogueRunner>(FindObjectsInactive.Include),
                r => r != barkRunner);
        }

        bool Busy
        {
            get
            {
                if (barkRunner.IsDialogueRunning)
                    return true;
                foreach (DialogueRunner r in otherRunners)
                    if (r != null && r.IsDialogueRunning)
                        return true;
                return false;
            }
        }

        public void Bark(SeraphimaAction action)
        {
            string node = action switch
            {
                SeraphimaAction.LightAttack => "Seraphima_Attack",
                SeraphimaAction.Shield      => "Seraphima_Shield",
                SeraphimaAction.Heal        => "Seraphima_Heal",
                SeraphimaAction.Distract    => "Seraphima_Distract",
                _ => null
            };
            if (node != null && Random.value < barkChance)
                BarkNode(node);
        }

        // force: важная реплика — без шанса и перезарядки, дождётся окончания текущей
        public void BarkNode(string node, bool force = false)
        {
            if (barkRunner == null)
                return;
            if (force)
            {
                StartCoroutine(BarkWhenFree(node));
                return;
            }
            if (Busy || Time.time < nextBark)
                return;
            nextBark = Time.time + barkCooldown;
            barkRunner.StartDialogue(node);
        }

        IEnumerator BarkWhenFree(string node)
        {
            while (Busy)
                yield return null;
            nextBark = Time.time + barkCooldown;
            barkRunner.StartDialogue(node);
        }
    }
}
