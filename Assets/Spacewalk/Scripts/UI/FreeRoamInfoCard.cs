using UnityEngine;
using UnityEngine.UI;

namespace Spacewalk
{
    /// <summary>
    /// Sleek, readable World-Space Oculus-styled info card displayed ONLY during Free Roam mode.
    /// Replaces the old glowing cyan placeholder cubes with crisp, student-friendly space facts.
    /// </summary>
    public class FreeRoamInfoCard : MonoBehaviour
    {
        public string cardTitle = "ISS Fact";
        [TextArea(2, 4)]
        public string cardBody = "";

        private const float CardWidth = 560f;
        private const float CardHeight = 250f;
        private const float WorldScale = 0.0021f;

        private Canvas cardCanvas;
        private PixelLabel titleLabel;
        private PixelLabel bodyLabel;

        private void Awake()
        {
            BuildCardCanvas();
        }

        private void OnEnable()
        {
            SpacewalkLocalization.OnLanguageChanged += HandleLanguageChanged;
            RefreshLocalizedText();
        }

        private void OnDisable()
        {
            SpacewalkLocalization.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(SpacewalkLanguage _) => RefreshLocalizedText();

        private void RefreshLocalizedText()
        {
            titleLabel?.SetText(SpacewalkLocalization.TranslateRuntimeText(cardTitle));
            bodyLabel?.SetText(SpacewalkLocalization.TranslateRuntimeText(cardBody));
        }

        private void BuildCardCanvas()
        {
            GameObject canvasGo = new GameObject("FreeRoamCardCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = Vector3.zero;
            canvasGo.transform.localRotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * WorldScale;

            cardCanvas = canvasGo.AddComponent<Canvas>();
            cardCanvas.renderMode = RenderMode.WorldSpace;
            cardCanvas.sortingOrder = 15;

            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(CardWidth, CardHeight);

            // Dark Oculus glass card
            GameObject bgGo = new GameObject("CardBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchoredPosition = Vector2.zero;
            bgRt.sizeDelta = new Vector2(CardWidth, CardHeight);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = PixelFontFactory.GetPixelBoxSprite();
            bgImg.type = Image.Type.Sliced;
            bgImg.color = new Color(0.06f, 0.09f, 0.14f, 0.90f);
            bgImg.raycastTarget = false;

            // Subtle blue accent pill at top-left
            GameObject accentGo = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            accentGo.transform.SetParent(bgGo.transform, false);
            var aRt = accentGo.GetComponent<RectTransform>();
            aRt.anchorMin = new Vector2(0f, 1f);
            aRt.anchorMax = new Vector2(0f, 1f);
            aRt.pivot = new Vector2(0f, 1f);
            aRt.anchoredPosition = new Vector2(28f, -24f);
            aRt.sizeDelta = new Vector2(8f, 38f);
            var aImg = accentGo.GetComponent<Image>();
            aImg.sprite = PixelFontFactory.GetPillSprite();
            aImg.color = PixelFontFactory.OculusTileActive;
            aImg.raycastTarget = false;

            // Bold Title
            titleLabel = CreateLabel(bgGo.transform, "Title", SpacewalkLocalization.TranslateRuntimeText(cardTitle),
                new Vector2(48f, -20f), new Vector2(CardWidth - 76f, 46f),
                32, new Color(0.45f, 0.84f, 1f), TextAnchor.MiddleLeft, true);

            // Large, easy-to-read body text
            bodyLabel = CreateLabel(bgGo.transform, "Body", SpacewalkLocalization.TranslateRuntimeText(cardBody),
                new Vector2(28f, -80f), new Vector2(CardWidth - 56f, 148f),
                25, PixelFontFactory.OculusTextPrimary, TextAnchor.UpperLeft, false);
        }

        private static PixelLabel CreateLabel(Transform parent, string name, string text, Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor align, bool bold)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var lbl = go.AddComponent<PixelLabel>();
            lbl.Configure(fontSize, color, align, 1.22f, bold);
            lbl.SetText(text);
            return lbl;
        }
    }
}
