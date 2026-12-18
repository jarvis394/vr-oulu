using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Spacewalk
{
    /// <summary>
    /// Minimalist pure-black VR title/intro scene shown before entering SpacewalkEVA.
    /// Displays the Spacewalk title with app icon, three horizontally spaced credits
    /// (University of Oulu, Created by Vladislav Ekushev, FrugalVR), and a pill-shaped
    /// accent "Enter" gaze button with 1s fade-in/out, 5s fade-in into the game,
    /// smooth lazy-follow into the player's view, and automatic continuation after 15s.
    /// </summary>
    public class SpacewalkIntroController : MonoBehaviour
    {
        [Header("Core Systems")]
        public XRModeSwitcher xrSwitcher;
        public EVAHeadController headController;
        public EVAGazeInteractor gazeInteractor;

        [Header("Intro Assets")]
        public Texture2D appIconTexture;
        public Texture2D ouluLogoTexture;
        public Texture2D cardboardIconTexture;

        [Header("Transition")]
        public string targetSceneName = "SpacewalkEVA";
        public float fadeInDuration = 1.0f;
        public float fadeOutDuration = 1.0f;
        public float gameFadeInDuration = 5.0f;
        public float autoContinueDelay = 15.0f;

        [Header("View Follow")]
        public float recenterStartAngleDeg = 32f;
        public float recenterStopAngleDeg = 8f;
        public float followSmoothSpeed = 1.8f;
        public float maxFollowPitchDeg = 60f;

        private const float CanvasWidth = 1000f;
        private const float CanvasHeight = 560f;
        private const float WorldDistance = 2.00f;
        private const float WorldScale = 0.00165f;

        private Canvas introCanvas;
        private Canvas reticleCanvas;
        private VRGazeButton enterButton;
        private Image reticleCenterDot;
        private Image reticleProgressRing;
        private Image fadeOverlayImg;
        private Material alwaysOnTopUiMat;
        private readonly List<Sprite> runtimeSprites = new List<Sprite>();

        private Vector3 panelDirection = Vector3.forward;
        private float fadeAlpha = 1f;
        private bool isTransitioning;
        private bool isRecentering;
        private bool introReady;
        private float autoContinueElapsed;

        private void Awake()
        {
            Shader overlayShader = Shader.Find("Spacewalk/UIAlwaysOnTop");
            if (overlayShader != null)
            {
                alwaysOnTopUiMat = new Material(overlayShader);
                alwaysOnTopUiMat.SetFloat("_AlphaOnly", 0f);
            }

            BuildIntroCanvas();
            BuildReticleAndFadeCanvas();
            ApplyFadeAlpha(1f);

            if (xrSwitcher != null)
            {
                xrSwitcher.OnVrModeChanged += HandleVrModeChanged;
            }
        }

        private void Start()
        {
            headController?.SetLookInputEnabled(true);
            headController?.SetFacing(0f, 0f);
            ConfigureCardboardInteractorVisuals();
            PositionCanvasInFrontOfPlayer(immediate: true);
            StartCoroutine(FadeInRoutine());
        }

        private void OnDestroy()
        {
            if (xrSwitcher != null)
            {
                xrSwitcher.OnVrModeChanged -= HandleVrModeChanged;
            }
            if (alwaysOnTopUiMat != null)
            {
                Destroy(alwaysOnTopUiMat);
            }
            for (int i = 0; i < runtimeSprites.Count; i++)
            {
                if (runtimeSprites[i] != null) Destroy(runtimeSprites[i]);
            }
            runtimeSprites.Clear();
        }

        private void HandleVrModeChanged(bool vrActive)
        {
            if (vrActive)
            {
                PositionCanvasInFrontOfPlayer(immediate: true);
            }
        }

        private void Update()
        {
            bool hoveringBtn = gazeInteractor != null && gazeInteractor.IsHoveringVRButton;
            float dwellProg = gazeInteractor != null ? gazeInteractor.DwellProgress : 0f;

            if (reticleCenterDot != null)
            {
                reticleCenterDot.color = hoveringBtn
                    ? PixelFontFactory.OculusTileActive
                    : PixelFontFactory.OculusTextPrimary;
            }

            if (reticleProgressRing != null)
            {
                float clamped = Mathf.Clamp01(dwellProg);
                reticleProgressRing.fillAmount = clamped;
                reticleProgressRing.enabled = !isTransitioning && clamped > 0.005f;
            }

            if (!isTransitioning)
            {
                UpdatePanelFollow(hoveringBtn);

                if (introReady && autoContinueDelay > 0f)
                {
                    autoContinueElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    if (autoContinueElapsed >= autoContinueDelay)
                    {
                        BeginTransition();
                    }
                }
            }
        }

        private IEnumerator FadeInRoutine()
        {
            // Keep screen pure black for 2 frames while XR display / layout settles.
            ApplyFadeAlpha(1f);
            yield return null;
            yield return null;
            PositionCanvasInFrontOfPlayer(immediate: true);

            float dur = Mathf.Max(0.01f, fadeInDuration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float u = Mathf.Clamp01(elapsed / dur);
                float ease = u * u * (3f - 2f * u);
                ApplyFadeAlpha(1f - ease);
                yield return null;
            }

            ApplyFadeAlpha(0f);
            introReady = true;
            autoContinueElapsed = 0f;
            if (enterButton != null && !isTransitioning)
            {
                enterButton.SetInteractable(true);
            }
        }

        private void OnEnterClicked()
        {
            BeginTransition();
        }

        private void BeginTransition()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            isRecentering = false;

            if (enterButton != null)
            {
                enterButton.SetInteractable(false);
            }

            StartCoroutine(FadeOutAndLoadGameRoutine());
        }

        private IEnumerator FadeOutAndLoadGameRoutine()
        {
            float startAlpha = fadeAlpha;
            float dur = Mathf.Max(0.01f, fadeOutDuration);
            float elapsed = 0f;

            while (elapsed < dur)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float u = Mathf.Clamp01(elapsed / dur);
                float ease = u * u * (3f - 2f * u);
                ApplyFadeAlpha(Mathf.Lerp(startAlpha, 1f, ease));
                yield return null;
            }

            ApplyFadeAlpha(1f);
            // Render one full frame of pure black before recentering and starting scene load.
            yield return null;

            xrSwitcher?.RecenterView();
            SpacewalkGameManager.RequestEntryFadeIn(gameFadeInDuration, recenterView: true);

            AsyncOperation loadOp = null;
            if (!string.IsNullOrEmpty(targetSceneName) && Application.CanStreamedLevelBeLoaded(targetSceneName))
            {
                loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            }
            else
            {
                int nextIdx = SceneManager.GetActiveScene().buildIndex + 1;
                if (nextIdx < SceneManager.sceneCountInBuildSettings)
                {
                    loadOp = SceneManager.LoadSceneAsync(nextIdx, LoadSceneMode.Single);
                }
            }

            if (loadOp != null)
            {
                while (!loadOp.isDone)
                {
                    yield return null;
                }
            }
            else
            {
                Debug.LogError("[SpacewalkIntroController] Target game scene is not in Build Settings: " + targetSceneName);
            }
        }

        private void ApplyFadeAlpha(float alpha)
        {
            fadeAlpha = Mathf.Clamp01(alpha);
            if (fadeOverlayImg == null) return;
            bool visible = fadeAlpha > 0.002f;
            if (fadeOverlayImg.enabled != visible) fadeOverlayImg.enabled = visible;
            if (visible) fadeOverlayImg.color = new Color(0f, 0f, 0f, fadeAlpha);
        }

        private void PositionCanvasInFrontOfPlayer(bool immediate)
        {
            if (introCanvas == null) return;

            Transform head = headController != null ? headController.HeadTransform : (Camera.main != null ? Camera.main.transform : null);
            Vector3 origin = head != null ? head.position : Vector3.zero;
            Vector3 targetDir = GetComfortableViewDirection(head);

            if (immediate)
            {
                panelDirection = targetDir;
                isRecentering = false;
            }
            else
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float k = 1f - Mathf.Exp(-dt * Mathf.Max(0.1f, followSmoothSpeed));

                // Avoid ambiguous 180-degree Slerp flip by nudging horizontally around the player.
                if (Vector3.Dot(panelDirection, targetDir) < -0.995f)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, panelDirection);
                    if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
                    panelDirection = (panelDirection + side.normalized * 0.05f).normalized;
                }

                panelDirection = Vector3.Slerp(panelDirection, targetDir, k).normalized;
            }

            ApplyPanelTransform(origin);
        }

        private void UpdatePanelFollow(bool hoveringBtn)
        {
            if (introCanvas == null) return;
            Transform head = headController != null ? headController.HeadTransform : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return;

            // Keep the panel completely steady while the player is aiming/dwelling on the Enter button.
            if (hoveringBtn)
            {
                isRecentering = false;
                ApplyPanelTransform(head.position);
                return;
            }

            Vector3 targetDir = GetComfortableViewDirection(head);
            float angle = Vector3.Angle(panelDirection, targetDir);

            if (!isRecentering && angle > recenterStartAngleDeg)
            {
                isRecentering = true;
            }

            if (isRecentering)
            {
                PositionCanvasInFrontOfPlayer(immediate: false);
                if (Vector3.Angle(panelDirection, targetDir) <= recenterStopAngleDeg)
                {
                    isRecentering = false;
                }
            }
            else
            {
                ApplyPanelTransform(head.position);
            }
        }

        private Vector3 GetComfortableViewDirection(Transform head)
        {
            if (head == null) return Vector3.forward;

            Vector3 fwd = head.forward;
            if (fwd.sqrMagnitude < 0.0001f) return Vector3.forward;
            fwd.Normalize();

            Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
            if (flatFwd.sqrMagnitude < 0.0001f)
            {
                flatFwd = Vector3.ProjectOnPlane(fwd.y >= 0f ? -head.up : head.up, Vector3.up);
                if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
            }
            flatFwd.Normalize();

            float pitchDeg = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            float maxPitch = Mathf.Clamp(maxFollowPitchDeg, 0f, 85f);
            float clampedPitchRad = Mathf.Clamp(pitchDeg, -maxPitch, maxPitch) * Mathf.Deg2Rad;

            return (flatFwd * Mathf.Cos(clampedPitchRad) + Vector3.up * Mathf.Sin(clampedPitchRad)).normalized;
        }

        private void ApplyPanelTransform(Vector3 origin)
        {
            introCanvas.transform.position = origin + panelDirection * WorldDistance;
            introCanvas.transform.rotation = Quaternion.LookRotation(panelDirection, Vector3.up);
            introCanvas.transform.localScale = Vector3.one * WorldScale;
        }

        private void BuildIntroCanvas()
        {
            GameObject canvasGo = new GameObject("SpacewalkIntroCanvas");
            canvasGo.transform.SetParent(transform, false);

            introCanvas = canvasGo.AddComponent<Canvas>();
            introCanvas.renderMode = RenderMode.WorldSpace;
            introCanvas.sortingOrder = 20;

            var canvasRt = canvasGo.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);

            BuildTitleRow(canvasGo.transform);
            BuildCreditsRow(canvasGo.transform);
            BuildEnterButton(canvasGo.transform);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRt);
        }

        private void BuildTitleRow(Transform parent)
        {
            GameObject rowGo = new GameObject("TitleRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            rowGo.transform.SetParent(parent, false);

            var rt = rowGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 118f);

            var layout = rowGo.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 26f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = rowGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Left: App icon
            if (appIconTexture != null)
            {
                GameObject iconGo = new GameObject("AppIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                iconGo.transform.SetParent(rowGo.transform, false);
                var iconLayout = iconGo.GetComponent<LayoutElement>();
                iconLayout.preferredWidth = 96f;
                iconLayout.preferredHeight = 96f;

                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = CreateRuntimeSprite(appIconTexture);
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
                iconImg.raycastTarget = false;
            }

            // Middle/Right: Moderately big "Spacewalk" title
            GameObject titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(rowGo.transform, false);
            var titleTxt = titleGo.GetComponent<Text>();
            titleTxt.font = PixelFontFactory.GetBoldFont();
            titleTxt.fontSize = 72;
            titleTxt.text = "Spacewalk";
            titleTxt.color = PixelFontFactory.OculusTextPrimary;
            titleTxt.alignment = TextAnchor.MiddleLeft;
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            titleTxt.verticalOverflow = VerticalWrapMode.Overflow;
            titleTxt.raycastTarget = false;
        }

        private void BuildCreditsRow(Transform parent)
        {
            const float rowY = -18f;
            const float columnOffset = 315f;

            // 1. Left item: University of Oulu (English top variant)
            if (ouluLogoTexture != null)
            {
                GameObject ouluGo = new GameObject("UniversityOfOuluLogo", typeof(RectTransform), typeof(Image));
                ouluGo.transform.SetParent(parent, false);
                var ort = ouluGo.GetComponent<RectTransform>();
                ort.anchorMin = new Vector2(0.5f, 0.5f);
                ort.anchorMax = new Vector2(0.5f, 0.5f);
                ort.pivot = new Vector2(0.5f, 0.5f);
                ort.anchoredPosition = new Vector2(-columnOffset, rowY + 6f);
                ort.sizeDelta = new Vector2(220f, 82f);

                var ouluImg = ouluGo.GetComponent<Image>();
                ouluImg.sprite = CreateRuntimeSprite(ouluLogoTexture);
                ouluImg.preserveAspect = true;
                ouluImg.color = Color.white;
                ouluImg.raycastTarget = false;
            }

            // 2. Center item: "Created by\nVladislav Ekushev"
            GameObject authorGo = new GameObject("AuthorCredit", typeof(RectTransform));
            authorGo.transform.SetParent(parent, false);
            var art = authorGo.GetComponent<RectTransform>();
            art.anchorMin = new Vector2(0.5f, 0.5f);
            art.anchorMax = new Vector2(0.5f, 0.5f);
            art.pivot = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = new Vector2(0f, rowY);
            art.sizeDelta = new Vector2(280f, 82f);

            CreateCenteredText(authorGo.transform, "CreatedByLabel", "Created by",
                new Vector2(0f, 16f), new Vector2(280f, 28f), 19,
                PixelFontFactory.OculusTextSubtle, bold: false);
            CreateCenteredText(authorGo.transform, "AuthorNameLabel", "Vladislav Ekushev",
                new Vector2(0f, -15f), new Vector2(280f, 36f), 25,
                PixelFontFactory.OculusTextPrimary, bold: true);

            // 3. Right item: Cardboard VR icon + "FrugalVR" title
            GameObject frugalGo = new GameObject("FrugalVRItem", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            frugalGo.transform.SetParent(parent, false);
            var frt = frugalGo.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0.5f, 0.5f);
            frt.anchorMax = new Vector2(0.5f, 0.5f);
            frt.pivot = new Vector2(0.5f, 0.5f);
            frt.anchoredPosition = new Vector2(columnOffset, rowY);

            var fLayout = frugalGo.GetComponent<HorizontalLayoutGroup>();
            fLayout.childAlignment = TextAnchor.MiddleCenter;
            fLayout.spacing = 14f;
            fLayout.childControlWidth = true;
            fLayout.childControlHeight = true;
            fLayout.childForceExpandWidth = false;
            fLayout.childForceExpandHeight = false;

            var fFitter = frugalGo.GetComponent<ContentSizeFitter>();
            fFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (cardboardIconTexture != null)
            {
                GameObject cbGo = new GameObject("CardboardIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                cbGo.transform.SetParent(frugalGo.transform, false);
                var cbLayout = cbGo.GetComponent<LayoutElement>();
                cbLayout.preferredWidth = 64f;
                cbLayout.preferredHeight = 46f;

                var cbImg = cbGo.GetComponent<Image>();
                cbImg.sprite = CreateRuntimeSprite(cardboardIconTexture);
                cbImg.preserveAspect = true;
                cbImg.color = Color.white;
                cbImg.raycastTarget = false;
            }

            GameObject frugalTitleGo = new GameObject("FrugalVRTitle", typeof(RectTransform), typeof(Text));
            frugalTitleGo.transform.SetParent(frugalGo.transform, false);
            var frugalTxt = frugalTitleGo.GetComponent<Text>();
            frugalTxt.font = PixelFontFactory.GetBoldFont();
            frugalTxt.fontSize = 28;
            frugalTxt.text = "FrugalVR";
            frugalTxt.color = PixelFontFactory.OculusTextPrimary;
            frugalTxt.alignment = TextAnchor.MiddleLeft;
            frugalTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            frugalTxt.verticalOverflow = VerticalWrapMode.Overflow;
            frugalTxt.raycastTarget = false;
        }

        private void BuildEnterButton(Transform parent)
        {
            Vector2 btnSize = new Vector2(248f, 72f);

            GameObject go = new GameObject("Btn_Enter", typeof(RectTransform), typeof(Image), typeof(Button), typeof(VRGazeButton));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -150f);
            rt.sizeDelta = btnSize;

            Sprite pillSprite = PixelFontFactory.GetCapsulePillSprite(Mathf.RoundToInt(btnSize.x), Mathf.RoundToInt(btnSize.y));

            var bg = go.GetComponent<Image>();
            bg.sprite = pillSprite;
            bg.type = Image.Type.Simple;
            bg.color = PixelFontFactory.OculusTileActive;

            // Exact-silhouette horizontal Image.Type.Filled sweep (stencil-free, zero overflow on pill caps)
            GameObject fillGo = new GameObject("DwellFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(go.transform, false);
            fillGo.transform.SetAsFirstSibling();
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = pillSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(1f, 1f, 1f, 0.34f);
            fillImg.raycastTarget = false;
            fillImg.enabled = false;

            CreateCenteredText(go.transform, "Label", "Enter",
                Vector2.zero, btnSize, 30,
                PixelFontFactory.OculusTextPrimary, bold: true);

            enterButton = go.GetComponent<VRGazeButton>();
            enterButton.Configure(bg, fillImg, OnEnterClicked, 1.00f, false, 12f);
            enterButton.SetColors(
                PixelFontFactory.OculusTileActive,
                Color.Lerp(PixelFontFactory.OculusTileActive, Color.white, 0.16f),
                PixelFontFactory.OculusTileActive);
            // Keep disabled state visually identical to accent blue during the 1s fade-in.
            enterButton.disabledColor = PixelFontFactory.OculusTileActive;
            enterButton.SetSelected(true);
            enterButton.SetInteractable(false);
        }

        private void BuildReticleAndFadeCanvas()
        {
            Transform camParent = headController != null ? headController.HeadTransform : (Camera.main != null ? Camera.main.transform : transform);

            GameObject go = new GameObject("IntroReticleCanvas");
            go.transform.SetParent(camParent, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.90f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.0012f;

            reticleCanvas = go.AddComponent<Canvas>();
            reticleCanvas.renderMode = RenderMode.WorldSpace;
            reticleCanvas.sortingOrder = 100;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(960f, 540f);

            // Crisp Oculus circular center gaze dot with subtle dark rim
            GameObject ringGo = new GameObject("ReticleOutline", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(go.transform, false);
            ringGo.GetComponent<RectTransform>().sizeDelta = new Vector2(13f, 13f);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = PixelFontFactory.GetCircleSprite();
            ringImg.color = new Color(0.02f, 0.03f, 0.05f, 0.85f);
            ringImg.raycastTarget = false;
            ApplyAlwaysOnTop(ringImg);

            GameObject dotGo = new GameObject("ReticleDot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(ringGo.transform, false);
            dotGo.GetComponent<RectTransform>().sizeDelta = new Vector2(7f, 7f);
            reticleCenterDot = dotGo.GetComponent<Image>();
            reticleCenterDot.sprite = PixelFontFactory.GetCircleSprite();
            reticleCenterDot.color = PixelFontFactory.OculusTextPrimary;
            reticleCenterDot.raycastTarget = false;
            ApplyAlwaysOnTop(reticleCenterDot);

            // Fixed-12-o'clock Radial360 circular dwell progress ring
            GameObject progressGo = new GameObject("ReticleProgressRing", typeof(RectTransform), typeof(Image));
            progressGo.transform.SetParent(go.transform, false);
            progressGo.GetComponent<RectTransform>().sizeDelta = new Vector2(38f, 38f);
            reticleProgressRing = progressGo.GetComponent<Image>();
            reticleProgressRing.sprite = PixelFontFactory.GetRingSprite();
            reticleProgressRing.type = Image.Type.Filled;
            reticleProgressRing.fillMethod = Image.FillMethod.Radial360;
            reticleProgressRing.fillOrigin = (int)Image.Origin360.Top;
            reticleProgressRing.fillClockwise = true;
            reticleProgressRing.fillAmount = 0f;
            reticleProgressRing.color = new Color(0.96f, 0.98f, 1f, 0.96f);
            reticleProgressRing.raycastTarget = false;
            reticleProgressRing.enabled = false;
            ApplyAlwaysOnTop(reticleProgressRing);

            // Full-viewport black fade overlay created last so it cleanly covers everything including the reticle
            GameObject fadeGo = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image));
            fadeGo.transform.SetParent(go.transform, false);
            var fadeRt = fadeGo.GetComponent<RectTransform>();
            fadeRt.anchorMin = Vector2.zero;
            fadeRt.anchorMax = Vector2.one;
            fadeRt.offsetMin = new Vector2(-2400f, -2400f);
            fadeRt.offsetMax = new Vector2(2400f, 2400f);
            fadeOverlayImg = fadeGo.GetComponent<Image>();
            fadeOverlayImg.sprite = PixelFontFactory.GetSolidPixelSprite();
            fadeOverlayImg.color = Color.black;
            fadeOverlayImg.raycastTarget = false;
            fadeOverlayImg.enabled = true;
            ApplyAlwaysOnTop(fadeOverlayImg);
        }

        private void ConfigureCardboardInteractorVisuals()
        {
            var camInteract = FindAnyObjectByType<CameraInteract>();
            if (camInteract == null) return;

            Transform interactorRoot = camInteract.transform;
            interactorRoot.localPosition = Vector3.zero;
            interactorRoot.localRotation = Quaternion.identity;
            interactorRoot.localScale = Vector3.one * 0.45f;

            DisableRenderersUnder(interactorRoot.Find("BaseReticle"));
            DisableRenderersUnder(interactorRoot.Find("DwellReticle"));
            DisableRenderersUnder(interactorRoot.Find("LoadCircle"));

            foreach (var r in interactorRoot.GetComponentsInChildren<Renderer>(true))
            {
                r.sortingOrder = 110;
            }
            foreach (var c in interactorRoot.GetComponentsInChildren<Canvas>(true))
            {
                c.sortingOrder = 120;
            }
        }

        private static void DisableRenderersUnder(Transform root)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }
        }

        private Sprite CreateRuntimeSprite(Texture2D tex)
        {
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            runtimeSprites.Add(sp);
            return sp;
        }

        private static void CreateCenteredText(Transform parent, string name, string content, Vector2 anchoredPos, Vector2 size, int fontSize, Color color, bool bold)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var txt = go.GetComponent<Text>();
            txt.font = bold ? PixelFontFactory.GetBoldFont() : PixelFontFactory.GetBodyFont();
            txt.fontSize = fontSize;
            txt.text = content;
            txt.color = color;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
        }

        private void ApplyAlwaysOnTop(Graphic g)
        {
            if (g != null && alwaysOnTopUiMat != null)
            {
                g.material = alwaysOnTopUiMat;
            }
        }
    }
}
