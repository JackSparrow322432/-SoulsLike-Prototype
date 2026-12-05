using UnityEngine;
using UnityEngine.UI;

namespace LevelsKit {
    // Подсказка внизу экрана: «Поговорить: Купец Савва [E]», «Спуститься в подземелье».
    // Показывает одну подсказку — от того, кто ближе всех к персонажу.
    public class LevelsPrompt : MonoBehaviour
    {
        static LevelsPrompt instance;
        Text text;
        Object owner;
        float ownerDistance;
        int ownerFrame = -1;

        static LevelsPrompt Instance
        {
            get
            {
                if (instance == null)
                {
                    GameObject go = new GameObject("Levels Prompt");
                    instance = go.AddComponent<LevelsPrompt>();
                    instance.Build();
                }
                return instance;
            }
        }

        // Вызывать каждый кадр, пока подсказка нужна. distance — чем меньше, тем важнее.
        public static void Show(Object from, string message, float distance)
        {
            LevelsPrompt p = Instance;
            if (p.ownerFrame == Time.frameCount && p.owner != from && distance >= p.ownerDistance)
                return;
            p.owner = from;
            p.ownerDistance = distance;
            p.ownerFrame = Time.frameCount;
            p.text.text = message;
        }

        void LateUpdate()
        {
            text.enabled = ownerFrame == Time.frameCount;
        }

        void Build()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            GameObject textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(transform, false);
            text = textGo.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.95f, 0.9f, 0.8f);
            text.raycastTarget = false;
            Outline outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            RectTransform r = text.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.3f);
            r.sizeDelta = new Vector2(900f, 60f);
            text.enabled = false;
        }
    }
}
