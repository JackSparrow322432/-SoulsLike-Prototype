using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace LevelsKit {
    // Чёрный экран поверх всего; живёт между сценами
    public class LevelFader : MonoBehaviour
    {
        static LevelFader instance;
        Image image;

        public static LevelFader Instance
        {
            get
            {
                if (instance == null)
                {
                    GameObject go = new GameObject("Level Fader");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<LevelFader>();
                    instance.Build();
                }
                return instance;
            }
        }

        void Build()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            GameObject imageGo = new GameObject("Black", typeof(RectTransform));
            imageGo.transform.SetParent(transform, false);
            image = imageGo.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = false;
            RectTransform r = image.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        public IEnumerator Fade(float to, float seconds)
        {
            float from = image.color.a;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                image.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t));
                yield return null;
            }
            image.color = new Color(0f, 0f, 0f, to);
        }
    }
}
