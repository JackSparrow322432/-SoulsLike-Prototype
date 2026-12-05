#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Yarn.Unity;

namespace SG {
    // Серафима: окно диалога в стиле экшен-RPG.
    // Слева портрет в рамке, рядом имя заглавными буквами с тонкой линией, под ним реплика
    // на тёмной полосе, которая растворяется вправо. Варианты ответа (если showChoices) — список посередине
    // экрана, как в Skyrim: строки по центру, выбранная светлая с подсветкой, остальные приглушены.
    // Без showChoices выбора нет: берётся первый доступный вариант.
    // Сюжет: реплика ждёт ЛКМ / Пробел / Enter (первое нажатие — дописать текст сразу).
    // Боевые реплики (autoAdvance): сами исчезают через autoAdvanceDelay секунд.
    // UI строится в Awake, в сцене нужен только этот компонент (ссылки на шрифты — по желанию).
    public class SeraphimaDialoguePresenter : DialoguePresenterBase
    {
        [System.Serializable]
        public class CharacterPortrait
        {
            public string characterName = "";
            public Sprite? portrait;
            public Color accent = Color.white;
        }

        [Header("Режим")]
        [Tooltip("Боевые реплики: строка исчезает сама, ответов нет")]
        public bool autoAdvance;
        [Tooltip("Показывать варианты ответа. Выключено — только реплики (выбирается первый доступный вариант)")]
        public bool showChoices;
        [Tooltip("Окно реплики по центру экрана (как субтитры); выключено — слева")]
        public bool centered;
        public float autoAdvanceDelay = 1.6f;
        [Tooltip("Букв в секунду (0 — сразу весь текст)")]
        public float lettersPerSecond = 45f;

        [Header("Вид")]
        public Font? nameFont;
        public Font? textFont;
        public int nameSize = 34;
        public int textSize = 27;
        [Tooltip("Смещение окна от левого края и от центра экрана по вертикали")]
        public Vector2 position = new Vector2(40f, 90f);
        public int sortingOrder = 60;
        public Color textColor = new Color(0.92f, 0.90f, 0.86f);
        public Color dimTextColor = new Color(0.62f, 0.60f, 0.58f);
        public Color bandColor = new Color(0.02f, 0.02f, 0.03f, 0.82f);

        [System.Serializable]
        public class VoiceClip
        {
            [Tooltip("Метка строки из .yarn без «line:», например dm_01")]
            public string lineId = "";
            public AudioClip? clip;
        }

        [Header("Озвучка (по меткам #line)")]
        public List<VoiceClip> voiceClips = new List<VoiceClip>();
        [Range(0f, 1f)] public float voiceVolume = 1f;

        [Header("Портреты (по имени из .yarn)")]
        public List<CharacterPortrait> portraits = new List<CharacterPortrait>
        {
            new CharacterPortrait { characterName = "Серафима", accent = new Color(0.95f, 0.86f, 0.58f) },
            new CharacterPortrait { characterName = "Эйден", accent = new Color(0.78f, 0.16f, 0.16f) },
        };

        const float BandWidth = 920f;
        const float BandHeight = 150f;
        const float PortraitSize = 150f;
        const float TextLeft = PortraitSize + 34f;
        const float OptionsWidth = 900f;
        const float OptionHeight = 50f;
        const float OptionsPadding = 14f;
        const float OptionsCenterY = -170f;

        RectTransform root = null!;
        CanvasGroup group = null!;
        Image portraitImage = null!, portraitFrame = null!, portraitBack = null!, accentDiamond = null!;
        Text portraitInitial = null!, nameText = null!, bodyText = null!, continueMarker = null!;
        Image nameLine = null!;
        RectTransform optionsRoot = null!;
        RectTransform optionsPanel = null!;
        Image optionsBack = null!;
        static Sprite? centerFadeSprite;
        readonly List<OptionRow> rows = new List<OptionRow>();
        static Sprite? gradientSprite;

        float targetAlpha;
        float slide;
        AudioSource? voiceSource;
        Dictionary<string, AudioClip>? voiceLookup;

        class OptionRow
        {
            public RectTransform rect = null!;
            public Image band = null!;
            public Text marker = null!;
            public Text? markerRight;
            public Text label = null!;
        }

        // ---------- Построение UI ----------

        void Awake()
        {
            if (textFont == null)
                textFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (nameFont == null)
                nameFont = textFont;

            BuildUI();
            group.alpha = 0f;
            root.gameObject.SetActive(false);
        }

        void BuildUI()
        {
            GameObject canvasGo = new GameObject("Seraphima Dialogue Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            root = NewRect("Dialogue", canvasGo.transform);
            root.anchorMin = root.anchorMax = new Vector2(centered ? 0.5f : 0f, 0.5f);
            root.pivot = new Vector2(centered ? 0.5f : 0f, 0.5f);
            root.sizeDelta = new Vector2(BandWidth, BandHeight);
            root.anchoredPosition = position;
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            // Полоса: тёмная слева, растворяется вправо
            // По центру полоса растворяется к обоим краям
            float bandLeft = centered ? 0f : PortraitSize * 0.5f;
            Sprite bandSprite = centered ? CenterFadeSprite() : GradientSprite();
            Image band = NewImage("Band", root, bandSprite, bandColor);
            Stretch(band.rectTransform, new Vector2(bandLeft, 6f), new Vector2(0f, -6f));

            // Тонкие светлые линии по краям полосы
            Image top = NewImage("Line Top", root, bandSprite, new Color(1f, 1f, 1f, 0.35f));
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.offsetMin = new Vector2(bandLeft, -7f);
            top.rectTransform.offsetMax = new Vector2(0f, -6f);
            Image bottom = NewImage("Line Bottom", root, bandSprite, new Color(1f, 1f, 1f, 0.2f));
            bottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottom.rectTransform.offsetMin = new Vector2(bandLeft, 6f);
            bottom.rectTransform.offsetMax = new Vector2(0f, 7f);

            // Портрет: рамка, фон, картинка (или буква имени, пока картинки нет)
            portraitFrame = NewImage("Portrait Frame", root, null, Color.white);
            portraitFrame.rectTransform.anchorMin = portraitFrame.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            portraitFrame.rectTransform.pivot = new Vector2(0f, 0.5f);
            portraitFrame.rectTransform.sizeDelta = new Vector2(PortraitSize, PortraitSize);
            portraitFrame.rectTransform.anchoredPosition = new Vector2(centered ? 40f : 0f, 0f);

            portraitBack = NewImage("Portrait Back", portraitFrame.rectTransform, null, new Color(0.07f, 0.06f, 0.07f, 1f));
            Stretch(portraitBack.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            portraitInitial = NewText("Initial", portraitBack.rectTransform, nameFont!, 76, Color.white, TextAnchor.MiddleCenter);
            Stretch(portraitInitial.rectTransform, Vector2.zero, Vector2.zero);

            portraitImage = NewImage("Portrait", portraitBack.rectTransform, null, Color.white);
            portraitImage.preserveAspect = true;
            Stretch(portraitImage.rectTransform, Vector2.zero, Vector2.zero);

            // Ромб-акцент в углу портрета
            accentDiamond = NewImage("Accent", portraitFrame.rectTransform, null, Color.white);
            accentDiamond.rectTransform.anchorMin = accentDiamond.rectTransform.anchorMax = new Vector2(0f, 0f);
            accentDiamond.rectTransform.sizeDelta = new Vector2(22f, 22f);
            accentDiamond.rectTransform.anchoredPosition = new Vector2(2f, 2f);
            accentDiamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            // Имя и линия под ним
            float side = centered ? 0.5f : 0f;
            nameText = NewText("Name", root, nameFont!, nameSize, Color.white, centered ? TextAnchor.LowerCenter : TextAnchor.LowerLeft);
            nameText.rectTransform.anchorMin = nameText.rectTransform.anchorMax = new Vector2(side, 1f);
            nameText.rectTransform.pivot = new Vector2(side, 1f);
            nameText.rectTransform.sizeDelta = new Vector2(centered ? BandWidth - TextLeft * 2f : BandWidth - TextLeft, 46f);
            nameText.rectTransform.anchoredPosition = new Vector2(centered ? 0f : TextLeft, -10f);

            nameLine = NewImage("Name Line", root, centered ? CenterFadeSprite() : GradientSprite(), Color.white);
            nameLine.rectTransform.anchorMin = nameLine.rectTransform.anchorMax = new Vector2(side, 1f);
            nameLine.rectTransform.pivot = new Vector2(side, 1f);
            nameLine.rectTransform.sizeDelta = new Vector2(420f, 2f);
            nameLine.rectTransform.anchoredPosition = new Vector2(centered ? 0f : TextLeft - 4f, -58f);

            // Текст реплики
            bodyText = NewText("Text", root, textFont!, textSize, textColor, centered ? TextAnchor.UpperCenter : TextAnchor.UpperLeft);
            bodyText.rectTransform.anchorMin = new Vector2(0f, 0f);
            bodyText.rectTransform.anchorMax = new Vector2(1f, 1f);
            bodyText.rectTransform.offsetMin = new Vector2(TextLeft, 12f);
            bodyText.rectTransform.offsetMax = new Vector2(centered ? -TextLeft : -150f, -66f);
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;

            continueMarker = NewText("Continue", root, textFont!, 20, new Color(1f, 1f, 1f, 0.8f), TextAnchor.MiddleCenter);
            continueMarker.text = "▼";
            continueMarker.rectTransform.anchorMin = continueMarker.rectTransform.anchorMax = new Vector2(0f, 0f);
            continueMarker.rectTransform.sizeDelta = new Vector2(30f, 30f);
            continueMarker.rectTransform.anchoredPosition = new Vector2(BandWidth - 180f, 22f);
            continueMarker.enabled = false;

            // Варианты ответа — посередине экрана: тёмная подложка и тонкие линии сверху и снизу,
            // растворяющиеся к краям
            optionsPanel = NewRect("Options Panel", canvasGo.transform);
            optionsPanel.anchorMin = optionsPanel.anchorMax = new Vector2(0.5f, 0.5f);
            optionsPanel.pivot = new Vector2(0.5f, 0.5f);
            optionsPanel.anchoredPosition = new Vector2(0f, OptionsCenterY);
            optionsPanel.sizeDelta = new Vector2(OptionsWidth, 100f);

            optionsBack = NewImage("Back", optionsPanel, CenterFadeSprite(), new Color(0f, 0f, 0f, 0.72f));
            Stretch(optionsBack.rectTransform, Vector2.zero, Vector2.zero);

            Image lineTop = NewImage("Line Top", optionsPanel, CenterFadeSprite(), new Color(1f, 1f, 1f, 0.45f));
            lineTop.rectTransform.anchorMin = new Vector2(0f, 1f);
            lineTop.rectTransform.anchorMax = new Vector2(1f, 1f);
            lineTop.rectTransform.offsetMin = new Vector2(0f, -1f);
            lineTop.rectTransform.offsetMax = new Vector2(0f, 1f);
            Image lineBottom = NewImage("Line Bottom", optionsPanel, CenterFadeSprite(), new Color(1f, 1f, 1f, 0.45f));
            lineBottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            lineBottom.rectTransform.anchorMax = new Vector2(1f, 0f);
            lineBottom.rectTransform.offsetMin = new Vector2(0f, -1f);
            lineBottom.rectTransform.offsetMax = new Vector2(0f, 1f);

            optionsRoot = NewRect("Options", optionsPanel);
            optionsRoot.anchorMin = optionsRoot.anchorMax = new Vector2(0.5f, 1f);
            optionsRoot.pivot = new Vector2(0.5f, 1f);
            optionsRoot.anchoredPosition = new Vector2(0f, -OptionsPadding);
            optionsRoot.sizeDelta = new Vector2(OptionsWidth, 0f);
            optionsPanel.gameObject.SetActive(false);
        }

        OptionRow CreateRow(int index)
        {
            var row = new OptionRow();
            row.rect = NewRect($"Option {index + 1}", optionsRoot);
            row.rect.anchorMin = row.rect.anchorMax = new Vector2(0.5f, 1f);
            row.rect.pivot = new Vector2(0.5f, 1f);
            row.rect.sizeDelta = new Vector2(OptionsWidth, OptionHeight);
            row.rect.anchoredPosition = new Vector2(0f, -index * OptionHeight);

            // Подсветка выбранной строки — светлая полоса, растворяющаяся к краям
            row.band = NewImage("Highlight", row.rect, CenterFadeSprite(), Color.white);
            Stretch(row.band.rectTransform, new Vector2(60f, 3f), new Vector2(-60f, -3f));

            row.marker = NewText("Marker", row.rect, textFont!, 16, Color.white, TextAnchor.MiddleCenter);
            row.marker.text = "◆";
            row.marker.rectTransform.anchorMin = row.marker.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            row.marker.rectTransform.sizeDelta = new Vector2(30f, 30f);

            row.label = NewText("Label", row.rect, textFont!, textSize, textColor, TextAnchor.MiddleCenter);
            row.label.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(row.label.rectTransform, new Vector2(20f, 0f), new Vector2(-20f, 0f));
            return row;
        }

        // ---------- Yarn ----------

        public override YarnTask OnDialogueStartedAsync()
        {
            ClearOptions();
            nameText.text = "";
            bodyText.text = "";
            return YarnTask.CompletedTask;
        }

        public override YarnTask OnDialogueCompleteAsync()
        {
            Hide();
            return YarnTask.CompletedTask;
        }

        public override async YarnTask RunLineAsync(LocalizedLine line, LineCancellationToken token)
        {
            ClearOptions();
            Show();
            SetSpeaker(line.CharacterName);
            PlayVoice(line.TextID);

            string text = line.TextWithoutCharacterName.Text;
            continueMarker.enabled = false;

            // Печать по буквам; нажатие или «поторопись» от раннера — сразу весь текст
            await YarnTask.Yield(); // нажатие, выбравшее ответ или пролиставшее прошлую строку, не должно пролистать новую
            if (lettersPerSecond > 0f)
            {
                float shown = 0f;
                while (shown < text.Length)
                {
                    if (token.NextContentToken.IsCancellationRequested)
                        return;
                    if (token.HurryUpToken.IsCancellationRequested || (!autoAdvance && AdvancePressed()))
                        break;
                    shown += lettersPerSecond * Time.unscaledDeltaTime;
                    bodyText.text = text.Substring(0, Mathf.Min(text.Length, Mathf.FloorToInt(shown)));
                    await YarnTask.Yield();
                }
            }
            bodyText.text = text;

            if (autoAdvance)
            {
                float until = Time.unscaledTime + autoAdvanceDelay;
                while (Time.unscaledTime < until && !token.NextContentToken.IsCancellationRequested)
                    await YarnTask.Yield();
                return;
            }

            // Ждём нажатия
            continueMarker.enabled = true;
            await YarnTask.Yield();
            while (!token.NextContentToken.IsCancellationRequested && !AdvancePressed())
                await YarnTask.Yield();
            continueMarker.enabled = false;
        }

        public override async YarnTask<DialogueOption?> RunOptionsAsync(DialogueOption[] dialogueOptions, LineCancellationToken token)
        {
            var available = new List<DialogueOption>();
            foreach (DialogueOption option in dialogueOptions)
                if (option.IsAvailable)
                    available.Add(option);
            if (available.Count == 0)
                return null;

            // Без выбора: сразу первый доступный вариант
            if (autoAdvance || !showChoices)
                return available[0];

            // Окно реплики — только если перед выбором уже была реплика (иначе пустая полоса над ответами)
            if (!string.IsNullOrEmpty(bodyText.text))
                Show();
            continueMarker.enabled = false;
            ClearOptions();
            for (int i = 0; i < available.Count; i++)
            {
                if (rows.Count <= i)
                    rows.Add(CreateRow(i));
                rows[i].rect.gameObject.SetActive(true);
                rows[i].label.text = available[i].Line.TextWithoutCharacterName.Text;
            }
            optionsPanel.sizeDelta = new Vector2(OptionsWidth, available.Count * OptionHeight + OptionsPadding * 2f);
            optionsPanel.gameObject.SetActive(true);

            int selected = 0;
            Vector2 lastMouse = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            await YarnTask.Yield();

            while (!token.NextContentToken.IsCancellationRequested)
            {
                Keyboard? kb = Keyboard.current;
                Mouse? mouse = Mouse.current;

                if (kb != null)
                {
                    if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
                        selected = (selected + 1) % available.Count;
                    if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
                        selected = (selected - 1 + available.Count) % available.Count;
                }

                int hovered = -1;
                if (mouse != null)
                {
                    Vector2 mp = mouse.position.ReadValue();
                    for (int i = 0; i < available.Count; i++)
                        if (RectTransformUtility.RectangleContainsScreenPoint(rows[i].rect, mp, null))
                            hovered = i;
                    if (hovered >= 0 && (mp - lastMouse).sqrMagnitude > 0.5f)
                        selected = hovered;
                    lastMouse = mp;
                }

                for (int i = 0; i < available.Count; i++)
                    PaintRow(rows[i], i == selected);

                bool confirmKey = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
                bool confirmClick = mouse != null && mouse.leftButton.wasPressedThisFrame && hovered >= 0;
                if (confirmClick)
                    selected = hovered;
                if (confirmKey || confirmClick)
                {
                    ClearOptions();
                    PlayVoice(available[selected].Line.TextID);
                    return available[selected];
                }

                await YarnTask.Yield();
            }

            ClearOptions();
            return null;
        }

        // ---------- Озвучка ----------

        void PlayVoice(string? textId)
        {
            if (voiceClips.Count == 0 || string.IsNullOrEmpty(textId))
                return;
            if (voiceLookup == null)
            {
                voiceLookup = new Dictionary<string, AudioClip>();
                foreach (VoiceClip v in voiceClips)
                    if (v.clip != null && !string.IsNullOrEmpty(v.lineId))
                        voiceLookup[v.lineId] = v.clip;
            }
            if (voiceSource == null)
            {
                voiceSource = gameObject.AddComponent<AudioSource>();
                voiceSource.playOnAwake = false;
                voiceSource.spatialBlend = 0f;
            }

            voiceSource.Stop();
            string id = textId!.StartsWith("line:") ? textId.Substring(5) : textId;
            if (voiceLookup.TryGetValue(id, out AudioClip clip))
                voiceSource.PlayOneShot(clip, voiceVolume);
        }

        // ---------- Показ ----------

        void Update()
        {
            if (group == null)
                return;

            group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, Time.unscaledDeltaTime * 6f);
            slide = Mathf.MoveTowards(slide, targetAlpha > 0f ? 0f : -40f, Time.unscaledDeltaTime * 260f);
            root.anchoredPosition = position + (centered ? new Vector2(0f, slide * 0.5f) : new Vector2(slide, 0f));

            if (targetAlpha <= 0f && group.alpha <= 0f && root.gameObject.activeSelf)
                root.gameObject.SetActive(false);

            if (continueMarker.enabled)
                continueMarker.color = new Color(1f, 1f, 1f, 0.45f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f)));
        }

        void Show()
        {
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
                slide = -40f;
            }
            targetAlpha = 1f;
        }

        void Hide()
        {
            targetAlpha = 0f;
            continueMarker.enabled = false;
            ClearOptions();
        }

        void ClearOptions()
        {
            foreach (OptionRow row in rows)
                row.rect.gameObject.SetActive(false);
            if (optionsPanel != null)
                optionsPanel.gameObject.SetActive(false);
        }

        void PaintRow(OptionRow row, bool selected)
        {
            row.label.color = selected ? Color.white : dimTextColor;
            row.band.color = new Color(1f, 1f, 1f, selected ? 0.1f : 0f);

            // Ромбы по бокам выбранной строки, вплотную к тексту
            row.marker.enabled = false;
            if (selected)
            {
                float half = Mathf.Min(row.label.preferredWidth, OptionsWidth - 80f) * 0.5f + 26f;
                row.marker.enabled = true;
                row.marker.text = "◆";
                row.marker.rectTransform.anchoredPosition = new Vector2(-half, 0f);
                if (row.markerRight == null)
                {
                    row.markerRight = Instantiate(row.marker, row.rect);
                    row.markerRight.name = "Marker Right";
                }
                row.markerRight.rectTransform.anchoredPosition = new Vector2(half, 0f);
            }
            if (row.markerRight != null)
                row.markerRight.enabled = selected;
        }

        void SetSpeaker(string? characterName)
        {
            string name = characterName ?? "";
            nameText.text = name.ToUpperInvariant();

            CharacterPortrait? entry = portraits.Find(p => p.characterName == name);
            Color accent = entry != null ? entry.accent : Color.white;

            bool hasName = name.Length > 0;
            portraitFrame.gameObject.SetActive(hasName);
            nameLine.gameObject.SetActive(hasName);

            portraitFrame.color = new Color(accent.r, accent.g, accent.b, 0.9f);
            nameLine.color = new Color(accent.r, accent.g, accent.b, 0.85f);
            accentDiamond.color = accent;

            bool hasPortrait = entry != null && entry.portrait != null;
            portraitImage.enabled = hasPortrait;
            portraitImage.sprite = hasPortrait ? entry!.portrait : null;
            portraitInitial.enabled = !hasPortrait && hasName;
            portraitInitial.text = hasName ? name.Substring(0, 1).ToUpperInvariant() : "";
            portraitInitial.color = accent;
        }

        bool AdvancePressed()
        {
            Keyboard? kb = Keyboard.current;
            Mouse? mouse = Mouse.current;
            return (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame));
        }

        // ---------- Помощники ----------

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static Image NewImage(string name, Transform parent, Sprite? sprite, Color color)
        {
            RectTransform rt = NewRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text NewText(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor)
        {
            RectTransform rt = NewRect(name, parent);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            t.supportRichText = false;
            Shadow shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        // Градиент к краям: прозрачный по бокам, плотный в середине (подложка и линии вариантов ответа)
        static Sprite CenterFadeSprite()
        {
            if (centerFadeSprite != null)
                return centerFadeSprite;

            const int width = 256;
            var tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "Seraphima Dialogue Center Fade"
            };
            for (int x = 0; x < width; x++)
            {
                float t = Mathf.Abs(x / (width - 1f) * 2f - 1f); // 0 в центре, 1 по краям
                float a = t < 0.45f ? 1f : Mathf.Pow(1f - (t - 0.45f) / 0.55f, 1.5f);
                tex.SetPixel(x, 0, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            centerFadeSprite = Sprite.Create(tex, new Rect(0, 0, width, 1), new Vector2(0.5f, 0.5f));
            return centerFadeSprite;
        }

        // Горизонтальный градиент: непрозрачный слева, прозрачный справа
        static Sprite GradientSprite()
        {
            if (gradientSprite != null)
                return gradientSprite;

            const int width = 256;
            var tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "Seraphima Dialogue Gradient"
            };
            for (int x = 0; x < width; x++)
            {
                float t = x / (width - 1f);
                float a = t < 0.35f ? 1f : Mathf.Pow(1f - (t - 0.35f) / 0.65f, 1.6f);
                tex.SetPixel(x, 0, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            gradientSprite = Sprite.Create(tex, new Rect(0, 0, width, 1), new Vector2(0.5f, 0.5f));
            return gradientSprite;
        }
    }
}
