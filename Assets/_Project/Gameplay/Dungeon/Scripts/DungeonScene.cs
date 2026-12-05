using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Yarn.Unity;

namespace SG {
    // Пыточная Dungeon Master'а. Команды для Dungeon.yarn:
    //   <<pull_lever>>  — рычаг опускается, цепи раскачиваются и звенят
    //   <<give_torch>>  — Эйден берёт факел в левую руку (щит убирается)
    //   <<open_way>>    — решётка выхода из зала поднимается
    // В конце коридора (у решётки налево, лестница наверх) — выход: затемнение и переход в деревню.
    public class DungeonScene : MonoBehaviour
    {
        public DialogueRunner runner;
        public Transform lever;
        public Transform exitGate;
        public float exitGateRise = 3.6f;
        public List<Transform> chains = new List<Transform>();
        public AudioClip chainsSound;
        public Transform exitPoint;
        public float exitRadius = 1.6f;
        public string exitScene = "Village";
        public Material torchFireMaterial;
        public string exitHint = "Наверх, к людям";

        bool leverPulled, gateOpen, leaving;
        float chainSwing;
        Transform player;
        Image fade;
        Text hint;

        void Awake()
        {
            if (runner != null)
            {
                runner.AddCommandHandler("pull_lever", PullLever);
                runner.AddCommandHandler("give_torch", GiveTorch);
                runner.AddCommandHandler("open_way", OpenWay);
            }
            BuildOverlay();
        }

        void Update()
        {
            if (player == null)
            {
                PlayerManager pm = FindFirstObjectByType<PlayerManager>();
                if (pm != null)
                    player = pm.transform;
            }

            // Цепи качаются и затухают
            chainSwing = Mathf.MoveTowards(chainSwing, 0f, Time.deltaTime * 0.25f);
            for (int i = 0; i < chains.Count; i++)
                if (chains[i] != null)
                    chains[i].localRotation = Quaternion.Euler(
                        Mathf.Sin(Time.time * 3.1f + i) * 14f * chainSwing, 0f, Mathf.Cos(Time.time * 2.7f + i * 1.7f) * 10f * chainSwing);

            if (player == null || exitPoint == null || leaving)
                return;
            float distance = Vector3.Distance(player.position, exitPoint.position);
            hint.enabled = distance < exitRadius * 3f;
            if (distance < exitRadius)
                StartCoroutine(Leave());
        }

        void PullLever()
        {
            if (leverPulled)
                return;
            leverPulled = true;
            chainSwing = 1f;
            if (lever != null)
                StartCoroutine(Rotate(lever, Quaternion.Euler(70f, 0f, 0f), 0.35f));
            if (chainsSound != null)
                AudioSource.PlayClipAtPoint(chainsSound, lever != null ? lever.position : transform.position);
        }

        void OpenWay()
        {
            if (gateOpen || exitGate == null)
                return;
            gateOpen = true;
            chainSwing = Mathf.Max(chainSwing, 0.4f);
            StartCoroutine(Move(exitGate, exitGate.localPosition + Vector3.up * exitGateRise, 2.5f));
        }

        void GiveTorch()
        {
            if (player == null)
                return;
            Animator animator = player.GetComponentInChildren<Animator>();
            Transform hand = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            if (hand == null || hand.Find("Torch") != null)
                return;

            // Щит убираем: в левой руке теперь факел
            foreach (WeaponHolderSlot slot in player.GetComponentsInChildren<WeaponHolderSlot>())
                if (slot.isLeftHandSlot && slot.currentWeaponModel != null)
                    slot.currentWeaponModel.SetActive(false);

            GameObject torch = new GameObject("Torch");
            torch.transform.SetParent(hand, false);
            torch.transform.localPosition = new Vector3(0f, 0.08f, 0.02f);
            torch.transform.localRotation = Quaternion.identity;

            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.name = "Handle";
            Destroy(handle.GetComponent<Collider>());
            handle.transform.SetParent(torch.transform, false);
            handle.transform.localScale = new Vector3(0.05f, 0.3f, 0.05f);
            handle.GetComponent<Renderer>().material.color = new Color(0.3f, 0.2f, 0.12f);

            // Пламя смотрит вверх в мире, как бы ни поворачивалась кисть
            GameObject flame = new GameObject("Flame");
            flame.transform.SetParent(torch.transform, false);
            flame.transform.localPosition = new Vector3(0f, 0.32f, 0f);
            flame.AddComponent<KeepUpright>();
            ParticleSystem ps = flame.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.18f, 0.9f), new Color(1f, 0.8f, 0.35f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 35f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10f;
            shape.radius = 0.05f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            if (torchFireMaterial != null)
                flame.GetComponent<ParticleSystemRenderer>().sharedMaterial = torchFireMaterial;

            Light light = flame.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.62f, 0.3f);
            light.range = 9f;
            light.intensity = 2.2f;
            flame.AddComponent<FlickerLight>();
        }

        IEnumerator Leave()
        {
            leaving = true;
            InputHandler input = player.GetComponent<InputHandler>();
            if (input != null)
                input.enabled = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
            {
                fade.color = new Color(0f, 0f, 0f, t);
                yield return null;
            }
            fade.color = Color.black;
            SceneManager.LoadScene(exitScene);
        }

        static IEnumerator Rotate(Transform target, Quaternion to, float time)
        {
            Quaternion from = target.localRotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / time)
            {
                target.localRotation = Quaternion.Slerp(from, to, t);
                yield return null;
            }
            target.localRotation = to;
        }

        static IEnumerator Move(Transform target, Vector3 to, float time)
        {
            Vector3 from = target.localPosition;
            for (float t = 0f; t < 1f; t += Time.deltaTime / time)
            {
                target.localPosition = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            target.localPosition = to;
        }

        void BuildOverlay()
        {
            GameObject canvasGo = new GameObject("Dungeon Overlay", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            GameObject hintGo = new GameObject("Exit Hint", typeof(RectTransform));
            hintGo.transform.SetParent(canvasGo.transform, false);
            hint = hintGo.AddComponent<Text>();
            hint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint.fontSize = 30;
            hint.alignment = TextAnchor.MiddleCenter;
            hint.color = new Color(0.95f, 0.9f, 0.8f);
            hint.text = exitHint;
            hint.raycastTarget = false;
            RectTransform hr = hint.rectTransform;
            hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.3f);
            hr.sizeDelta = new Vector2(800f, 60f);
            hint.enabled = false;

            GameObject fadeGo = new GameObject("Fade", typeof(RectTransform));
            fadeGo.transform.SetParent(canvasGo.transform, false);
            fade = fadeGo.AddComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = false;
            RectTransform fr = fade.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = Vector2.one;
            fr.offsetMin = fr.offsetMax = Vector2.zero;
        }
    }
}
