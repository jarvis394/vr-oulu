using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace Spacewalk
{
    /// <summary>
    /// Meta/Oculus-styled Diegetic Astronaut UI:
    /// - Left Hand Plane: Interactive Oculus tablet with Debris Alert card, Teleport Menu toggle, and Exit to Lobby button.
    /// - Teleportation Menu: Floats cleanly above the left hand plane to jump between all ISS tasks & viewpoints.
    /// - Right Hand Telemetry: Sleek Oculus dark glass gauges for O2, Suit Integrity, and Task Progress.
    /// - World-Anchored Object Prompt + crisp center reticle & Fade Snap overlay.
    /// </summary>
    public class PixelVisorHUD : MonoBehaviour
    {
        [Header("Pixelated Diegetic Icon Sprites (T_DiegeticIcons_Pixel.png)")]
        public Sprite[] diegeticIconSprites;
        public Texture2D diegeticIconSheetFallback;

        [Header("Diegetic Rig Mounts (Assigned by SpacewalkProjectBuilder)")]
        public Transform leftWristMount;
        public Transform rightWristMount;

        public event Action OnExitToLobbyRequested;
        public event Action<int> OnTeleportAnchorRequested;

        private Canvas leftHandCanvas;
        private CanvasGroup leftHandFadeGroup;
        private GameObject leftHandMainView;
        private GameObject leftHandTeleportView;
        private RectTransform leftHandPanelRt;
        private Coroutine leftHandSwapCoroutine;
        private Canvas rightWristCanvas;
        private Canvas worldPromptCanvas;
        private Canvas reticleCanvas;

        // Left Hand Plane (Oculus Control Plane)
        private Image debrisCardBg;
        private GameObject orbitCard;
        private OrbitControls orbitControls;
        private PixelLabel orbitTitle, orbitSkipLabel;
        private Image debrisIconImg;
        private PixelLabel debrisTitleLabel;
        private PixelLabel debrisSubLabel;
        private VRGazeButton teleportToggleBtn;
        private VRGazeButton exitLobbyBtn;
        private PixelLabel teleportBtnTitle;
        private PixelLabel teleportBtnSub;
        private PixelLabel exitBtnTitle;
        private PixelLabel exitBtnSub;
        private PixelLabel tpHeaderTitle;
        private PixelLabel tpBackTitle;
        private HandrailAnchor[] cachedAnchors;
        private EVATaskBase[] cachedTasks;

        // Teleportation Menu
        private bool teleportMenuOpen;
        private Transform teleportGridRoot;
        private readonly List<TeleportStationCard> teleportCards = new List<TeleportStationCard>();

        private struct TeleportStationCard
        {
            public int anchorIndex;
            public VRGazeButton button;
            public PixelLabel subLabel;
        }

        // Right Wrist (Oculus Telemetry: labels left, values right)
        private PixelLabel rightScoreTitleLabel;
        private PixelLabel rightO2TitleLabel;
        private PixelLabel rightSuitTitleLabel;
        private PixelLabel rightScoreValueLabel;
        private PixelLabel rightO2ValueLabel;
        private PixelLabel rightSuitValueLabel;
        private PixelLabel rightTaskNameLabel;
        private PixelLabel rightTaskValueLabel;
        private Image o2Fill;
        private Image suitFill;
        private Image taskFill;

        // World-Anchored Object Prompt
        private Image promptIconImg;
        private PixelLabel promptTitleLabel;
        private Image promptDwellFill;
        private GameObject promptDwellBgGo;

        // Minimal Center Reticle + Comfort/Damage Visor Overlay
        private Image reticleCenterDot;
        private Image reticleProgressRing;
        private Image damageFlashImg;
        private float debrisGlowFade;
        private Image comfortFadeImg;

        private Material alwaysOnTopUiMat;
        private Material alwaysOnTopFontMat;
        private Material alertVignetteMat;
        private Sprite fallbackVignetteSprite;
        private XRModeSwitcher xrModeSwitcher;
        private Sprite[] runtimeSprites;
        private float toastTimer;
        private string currentToast = "";
        private bool hudVisible;

        // Cached telemetry state to prevent per-frame string allocations & Canvas rebuilds
        private int lastScore = int.MinValue;
        private int lastO2TotalSec = int.MinValue;
        private int lastSuitPct = int.MinValue;
        private int lastTaskPct = int.MinValue;
        private bool lastFreelook;
        private bool telemetryCacheValid;
        private string lastGaugeLabel;
        private int lastDebrisMode = -1; // 0=clear, 1=toast, 2=warn
        private int lastDebrisSec = int.MinValue;
        private bool lastDebrisBlink;
        private EVARole lastDebrisRole = (EVARole)(-1);
        private string lastDebrisTaskTitle;
        private string lastDebrisToast;
        private int lastPromptIconIdx = -1;
        private string lastPromptText;
        private int lastTpHere = int.MinValue;
        private int lastTpMission = int.MinValue;
        private bool lastTpFreelook;
        private bool lastTpValid;

        private static readonly int VrLensModePropId = Shader.PropertyToID("_VrLensMode");

        private static readonly Color ColCyan = new Color(0.32f, 0.78f, 1.0f, 1f);
        private static readonly Color ColAmber = new Color(0.98f, 0.72f, 0.22f, 1f);
        private static readonly Color ColOk = new Color(0.28f, 0.88f, 0.56f, 1f);
        private static readonly Color ColAlert = new Color(0.96f, 0.28f, 0.32f, 1f);
        private static readonly Color ColWhite = PixelFontFactory.OculusTextPrimary;

        public bool IsTeleportMenuOpen => teleportMenuOpen && hudVisible;

        private void Awake()
        {
            Shader overlayShader = Shader.Find("Spacewalk/UIAlwaysOnTop");
            if (overlayShader != null)
            {
                alwaysOnTopUiMat = new Material(overlayShader);
                alwaysOnTopUiMat.SetFloat("_AlphaOnly", 0f);

                alwaysOnTopFontMat = new Material(overlayShader);
                alwaysOnTopFontMat.SetFloat("_AlphaOnly", 1f);
                Font.textureRebuilt += OnFontAtlasRebuilt;
            }

            Material alertTemplate = Resources.Load<Material>("M_AlertVignette");
            if (alertTemplate != null)
            {
                alertVignetteMat = new Material(alertTemplate);
            }
            else
            {
                Shader alertShader = Shader.Find("Spacewalk/AlertVignette");
                if (alertShader != null)
                {
                    alertVignetteMat = new Material(alertShader);
                }
            }

            xrModeSwitcher = FindAnyObjectByType<XRModeSwitcher>();

            PrepareIconSprites();
            HideLegacyWristBezel(leftWristMount, "LeftWristBezel");
            HideLegacyWristBezel(rightWristMount, "RightWristBezel");

            BuildMinimalReticleCanvas();
            BuildLeftHandControlPlane();
            BuildRightWristDisplay();
            BuildWorldAnchoredPromptCanvas();
            SetHudVisible(false);
        }

        private void Start()
        {
            ConfigureCardboardInteractorVisuals();
        }

        private void OnEnable()
        {
            SpacewalkLocalization.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            SpacewalkLocalization.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(SpacewalkLanguage _)
        {
            InvalidateTelemetryCache();
            RefreshStaticLocalizedLabels();
            if (cachedAnchors != null)
            {
                ConfigureTeleportStations(cachedAnchors, cachedTasks);
            }
        }

        private void InvalidateTelemetryCache()
        {
            telemetryCacheValid = false;
            lastDebrisMode = -1;
            lastPromptText = null;
            lastTpValid = false;
        }

        private void RefreshStaticLocalizedLabels()
        {
            orbitTitle?.SetText(SpacewalkLocalization.T("Orbit speed", "Kiertonopeus"));
            orbitSkipLabel?.SetText(SpacewalkLocalization.T("Skip 12h", "Ohita 12h"));
            orbitControls?.Sync();
            teleportBtnTitle?.SetText(SpacewalkLocalization.T("Teleport", "Pikasiirtymä"));
            teleportBtnSub?.SetText(SpacewalkLocalization.T("Open stations", "Avaa asemat"));
            exitBtnTitle?.SetText(SpacewalkLocalization.T("Exit", "Poistu"));
            exitBtnSub?.SetText(SpacewalkLocalization.T("Back to lobby", "Takaisin aulaan"));
            tpHeaderTitle?.SetText(SpacewalkLocalization.T("Teleport", "Pikasiirtymä"));
            tpBackTitle?.SetText(SpacewalkLocalization.T("Back", "Takaisin"));
            rightScoreTitleLabel?.SetText(SpacewalkLocalization.T("Score", "Pisteet"));
            rightO2TitleLabel?.SetText(SpacewalkLocalization.T("Oxygen", "Happi"));
            rightSuitTitleLabel?.SetText(SpacewalkLocalization.T("Suit", "Puku"));
        }

        private void ConfigureCardboardInteractorVisuals()
        {
            var camInteract = FindAnyObjectByType<CameraInteract>();
            if (camInteract == null) return;

            Transform interactorRoot = camInteract.transform;
            // Bring Interactor's z=2.0m reticles to z=0.90m (matching MinimalReticleCanvas) at identical angular size
            // so stereo depth never falls behind the 1.95m VR Lobby or Left Hand planes.
            interactorRoot.localPosition = Vector3.zero;
            interactorRoot.localRotation = Quaternion.identity;
            interactorRoot.localScale = Vector3.one * 0.45f;

            // Keep our crisp Oculus circular center dot (ReticleOutline + ReticleDot) and fixed-12-o'clock
            // Radial360 progress ring, and hide Interactor's chunky BaseReticle, DwellReticle, and LoadCircle
            // (whose wrap-around gradient seam drifts left) via Renderer.enabled so CameraInteract/TriggerInteract
            // SetActive() calls never re-show them while TwistCrosshair and GlobalTriggerHoldProgress stay active.
            DisableRenderersUnder(interactorRoot.Find("BaseReticle"));
            DisableRenderersUnder(interactorRoot.Find("DwellReticle"));
            DisableRenderersUnder(interactorRoot.Find("LoadCircle"));

            // Ensure all remaining Interactor visuals (TwistCrosshair, HoldCircle, PressReticleRing, RESET text)
            // sort cleanly above every WorldSpace UI panel.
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

        public void SetHudVisible(bool visible, SpacewalkGameManager freeRoamManager = null)
        {
            bool showOrbit = visible && freeRoamManager != null;
            if (showOrbit && orbitCard == null) BuildWristOrbitControls(freeRoamManager);
            if (showOrbit) orbitControls.Sync();
            if (orbitCard != null) orbitCard.SetActive(showOrbit);
            if (debrisCardBg != null) debrisCardBg.gameObject.SetActive(!showOrbit);
            hudVisible = visible;
            if (leftHandCanvas != null) leftHandCanvas.gameObject.SetActive(visible);
            if (rightWristCanvas != null) rightWristCanvas.gameObject.SetActive(visible);
            if (!visible)
            {
                debrisGlowFade = 0f;
                ApplyLeftHandViewImmediate(false);
                if (worldPromptCanvas != null) worldPromptCanvas.gameObject.SetActive(false);
            }
            // Keep reticle canvas alive in both VR Lobby and EVA play!
            if (reticleCanvas != null) reticleCanvas.gameObject.SetActive(true);
        }

        public void SetTeleportMenuOpen(bool open)
        {
            bool target = open && hudVisible;
            if (target == teleportMenuOpen && leftHandSwapCoroutine == null) return;
            teleportMenuOpen = target;
            teleportToggleBtn?.SetSelected(teleportMenuOpen);

            if (!gameObject.activeInHierarchy || leftHandCanvas == null || !leftHandCanvas.gameObject.activeInHierarchy)
            {
                ApplyLeftHandViewImmediate(teleportMenuOpen);
                return;
            }

            if (leftHandSwapCoroutine != null) StopCoroutine(leftHandSwapCoroutine);
            leftHandSwapCoroutine = StartCoroutine(SwapLeftHandViewRoutine(teleportMenuOpen));
        }

        private System.Collections.IEnumerator SwapLeftHandViewRoutine(bool showTeleport)
        {
            const float halfDur = 0.11f;
            if (leftHandFadeGroup != null)
            {
                float t = 0f;
                while (t < halfDur)
                {
                    t += Time.deltaTime;
                    leftHandFadeGroup.alpha = 1f - Mathf.Clamp01(t / halfDur);
                    yield return null;
                }
                leftHandFadeGroup.alpha = 0f;
            }

            ApplyLeftHandViewImmediate(showTeleport);

            if (leftHandFadeGroup != null)
            {
                float t = 0f;
                while (t < halfDur)
                {
                    t += Time.deltaTime;
                    leftHandFadeGroup.alpha = Mathf.Clamp01(t / halfDur);
                    yield return null;
                }
                leftHandFadeGroup.alpha = 1f;
            }

            leftHandSwapCoroutine = null;
        }

        private void ApplyLeftHandViewImmediate(bool showTeleport)
        {
            teleportMenuOpen = showTeleport;
            if (leftHandMainView != null) leftHandMainView.SetActive(!showTeleport);
            if (leftHandTeleportView != null) leftHandTeleportView.SetActive(showTeleport);

            Vector2 panelSize = showTeleport ? new Vector2(560f, 348f) : new Vector2(500f, 300f);
            if (leftHandPanelRt != null) leftHandPanelRt.sizeDelta = panelSize;
            if (leftHandCanvas != null) leftHandCanvas.GetComponent<RectTransform>().sizeDelta = panelSize;
            if (leftHandFadeGroup != null && leftHandSwapCoroutine == null) leftHandFadeGroup.alpha = 1f;
            teleportToggleBtn?.SetSelected(showTeleport);
        }

        public void ConfigureTeleportStations(HandrailAnchor[] anchors, EVATaskBase[] tasks)
        {
            cachedAnchors = anchors;
            cachedTasks = tasks;
            if (teleportGridRoot == null || anchors == null) return;

            for (int i = teleportGridRoot.childCount - 1; i >= 0; i--)
                Destroy(teleportGridRoot.GetChild(i).gameObject);
            teleportCards.Clear();

            const int cols = 2;
            const float gapX = 14f;
            const float gapY = 12f;
            const float totalW = 520f;
            float cellW = (totalW - gapX) / cols;
            float cellH = 74f;

            for (int i = 0; i < anchors.Length; i++)
            {
                var anc = anchors[i];
                if (anc == null) continue;

                string title = SpacewalkLocalization.StationShortTitle(anc.anchorIndex, anc.stationName);

                int col = i % cols;
                int row = i / cols;
                Vector2 pos = new Vector2(col * (cellW + gapX), -row * (cellH + gapY));
                int targetIndex = anc.anchorIndex;

                var btn = CreateOculusHandButton(
                    teleportGridRoot,
                    "Tp_" + targetIndex,
                    title,
                    anc.isScenicLookout ? SpacewalkLocalization.T("Viewpoint", "Näköala") : SpacewalkLocalization.T("Station", "Asema"),
                    OculusIconKind.Teleport,
                    pos,
                    new Vector2(cellW, cellH),
                    () =>
                    {
                        SetTeleportMenuOpen(false);
                        OnTeleportAnchorRequested?.Invoke(targetIndex);
                    },
                    out PixelLabel subLbl,
                    true);

                teleportCards.Add(new TeleportStationCard
                {
                    anchorIndex = targetIndex,
                    button = btn,
                    subLabel = subLbl
                });
            }
        }

        public void UpdateLobbyReticleAndFade(bool hoveringVRButton, float dwellProgress, float screenFadeAlpha)
        {
            if (reticleCenterDot != null)
            {
                reticleCenterDot.color = hoveringVRButton ? PixelFontFactory.OculusTileActive : ColWhite;
            }
            UpdateReticleProgressRing(dwellProgress);
            if (comfortFadeImg != null)
            {
                float alpha = Mathf.Clamp01(screenFadeAlpha);
                bool showFade = alpha > 0.002f;
                if (comfortFadeImg.enabled != showFade) comfortFadeImg.enabled = showFade;
                if (showFade) comfortFadeImg.color = new Color(0f, 0f, 0f, alpha);
            }
            if (damageFlashImg != null)
            {
                damageFlashImg.color = Color.clear;
                damageFlashImg.enabled = false;
            }
        }

        private void UpdateReticleProgressRing(float dwellProgress)
        {
            if (reticleProgressRing == null) return;
            float clamped = Mathf.Clamp01(dwellProgress);
            bool show = clamped > 0.005f;
            if (reticleProgressRing.enabled != show) reticleProgressRing.enabled = show;
            if (show && Mathf.Abs(reticleProgressRing.fillAmount - clamped) > 0.002f)
            {
                reticleProgressRing.fillAmount = clamped;
            }
        }

        public void ShowToast(string message)
        {
            currentToast = message;
            toastTimer = 3.2f;
        }

        public void UpdateTelemetry(
            in SpacewalkStatePacket state,
            EVARole localRole,
            string taskTitle,
            string objective,
            string progressBadge,
            string gaugeLabel,
            EVAInteractable hoveredTarget,
            bool hoveringVRButton,
            float dwellProgress,
            float comfortTunnelAlpha,
            float screenFadeAlpha,
            float damageFlashAlpha,
            int currentAnchorIndex,
            int activeTaskAnchorIndex)
        {
            if (!hudVisible) return;

            bool freelook = (EVAPhase)state.phase == EVAPhase.Freelook;
            bool debrisWarn = !freelook && state.debrisWarning == 1;

            if (toastTimer > 0f) toastTimer -= Time.deltaTime;

            // Keep temporary notifications readable, then restore the free-roam controls.
            bool showOrbit = freelook && orbitCard != null && toastTimer <= 0f;
            if (orbitCard != null && orbitCard.activeSelf != showOrbit)
            {
                orbitCard.SetActive(showOrbit);
                debrisCardBg.gameObject.SetActive(!showOrbit);
            }
            if (showOrbit)
                orbitControls.Tick(Time.unscaledDeltaTime);
            else if (debrisCardBg != null && debrisTitleLabel != null && debrisSubLabel != null)
            {
                if (debrisWarn)
                {
                    int sec = Mathf.Max(0, Mathf.CeilToInt(state.debrisNextTime - state.missionTime));
                    bool blink = Mathf.FloorToInt(Time.time * 5f) % 2 == 0;
                    if (lastDebrisMode != 2 || lastDebrisBlink != blink)
                    {
                        debrisCardBg.color = blink ? PixelFontFactory.OculusAlertRed : PixelFontFactory.OculusAlertAmber;
                        lastDebrisBlink = blink;
                    }
                    if (lastDebrisMode != 2)
                    {
                        if (debrisIconImg != null) debrisIconImg.color = ColWhite;
                        debrisTitleLabel.SetColor(ColWhite);
                        debrisSubLabel.SetText(SpacewalkLocalization.T("Look down at your gold shield", "Katso alas kultaiseen kilpeesi"));
                        debrisSubLabel.SetColor(ColWhite);
                        lastDebrisSec = int.MinValue;
                        lastDebrisMode = 2;
                    }
                    if (sec != lastDebrisSec)
                    {
                        lastDebrisSec = sec;
                        debrisTitleLabel.SetText(SpacewalkLocalization.T($"Debris Alert  {sec}s", $"Romuhälytys  {sec} s"));
                    }
                }
                else if (toastTimer > 0f && !string.IsNullOrEmpty(currentToast))
                {
                    if (lastDebrisMode != 1 || lastDebrisTaskTitle != taskTitle || lastDebrisToast != currentToast)
                    {
                        debrisCardBg.color = new Color(0.10f, 0.24f, 0.38f, 0.96f);
                        if (debrisIconImg != null) debrisIconImg.color = ColCyan;
                        debrisTitleLabel.SetText(SpacewalkLocalization.TranslateRuntimeText(taskTitle));
                        debrisTitleLabel.SetColor(ColWhite);
                        debrisSubLabel.SetText(currentToast);
                        debrisSubLabel.SetColor(ColCyan);
                        lastDebrisMode = 1;
                        lastDebrisTaskTitle = taskTitle;
                        lastDebrisToast = currentToast;
                    }
                }
                else
                {
                    if (lastDebrisMode != 0 || lastDebrisRole != localRole || lastDebrisTaskTitle != taskTitle)
                    {
                        debrisCardBg.color = PixelFontFactory.OculusTileIdle;
                        if (debrisIconImg != null) debrisIconImg.color = ColOk;
                        debrisTitleLabel.SetText(SpacewalkLocalization.T("Debris Clear", "Reitti selvä"));
                        debrisTitleLabel.SetColor(ColWhite);
                        string roleTask = $"{SpacewalkLocalization.RoleName(localRole)}   {SpacewalkLocalization.TranslateRuntimeText(taskTitle)}";
                        debrisSubLabel.SetText(roleTask);
                        debrisSubLabel.SetColor(PixelFontFactory.OculusTextSubtle);
                        lastDebrisMode = 0;
                        lastDebrisRole = localRole;
                        lastDebrisTaskTitle = taskTitle;
                    }
                }
            }

            // --- TELEPORTATION MENU LIVE HIGHLIGHTS ---
            if (teleportMenuOpen)
            {
                if (!lastTpValid || lastTpHere != currentAnchorIndex || lastTpMission != activeTaskAnchorIndex || lastTpFreelook != freelook)
                {
                    lastTpValid = true;
                    lastTpHere = currentAnchorIndex;
                    lastTpMission = activeTaskAnchorIndex;
                    lastTpFreelook = freelook;
                    for (int i = 0; i < teleportCards.Count; i++)
                    {
                        var card = teleportCards[i];
                        bool isHere = card.anchorIndex == currentAnchorIndex;
                        bool isMission = !freelook && card.anchorIndex == activeTaskAnchorIndex;
                        card.button?.SetSelected(isMission);
                        if (card.subLabel != null)
                        {
                            if (isHere) card.subLabel.SetText(SpacewalkLocalization.T("Current location", "Nykyinen sijainti"));
                            else if (isMission) card.subLabel.SetText(SpacewalkLocalization.T("Active task", "Aktiivinen tehtävä"));
                            else card.subLabel.SetText(card.anchorIndex >= 4 ? SpacewalkLocalization.T("Viewpoint", "Näköala") : SpacewalkLocalization.T("Station", "Asema"));
                        }
                    }
                }
            }
            else
            {
                lastTpValid = false;
            }

            // --- RIGHT WRIST: Oculus Suit Telemetry (Labels Left, Values Right) ---
            int o2TotalSec = Mathf.FloorToInt(state.o2Seconds);
            int suitPct = Mathf.RoundToInt(state.suitIntegrity);
            int taskPct = Mathf.RoundToInt(state.taskStability * 100f);

            if (!telemetryCacheValid || state.score != lastScore)
            {
                lastScore = state.score;
                if (rightScoreValueLabel != null) rightScoreValueLabel.SetText(state.score.ToString());
            }
            if (!telemetryCacheValid || freelook != lastFreelook || (!freelook && o2TotalSec != lastO2TotalSec))
            {
                lastO2TotalSec = o2TotalSec;
                if (rightO2ValueLabel != null)
                {
                    int o2Min = o2TotalSec / 60;
                    int o2Sec = o2TotalSec % 60;
                    rightO2ValueLabel.SetText(freelook ? SpacewalkLocalization.T("Unlimited", "Rajaton") : $"{o2Min}:{o2Sec:00}");
                }
            }
            if (!telemetryCacheValid || suitPct != lastSuitPct)
            {
                lastSuitPct = suitPct;
                if (rightSuitValueLabel != null) rightSuitValueLabel.SetText($"{suitPct}%");
            }
            if (!telemetryCacheValid || freelook != lastFreelook || (!freelook && lastGaugeLabel != gaugeLabel))
            {
                lastGaugeLabel = gaugeLabel;
                if (rightTaskNameLabel != null) rightTaskNameLabel.SetText(freelook ? SpacewalkLocalization.T("Mode", "Tila") : gaugeLabel);
            }
            if (!telemetryCacheValid || freelook != lastFreelook || (!freelook && taskPct != lastTaskPct))
            {
                lastTaskPct = taskPct;
                if (rightTaskValueLabel != null) rightTaskValueLabel.SetText(freelook ? SpacewalkLocalization.T("Free Roam", "Vapaa lento") : $"{taskPct}%");
            }
            lastFreelook = freelook;
            telemetryCacheValid = true;

            SetBar(o2Fill, freelook ? 1f : state.o2Seconds / SpacewalkConstants.DefaultO2Seconds, state.o2Seconds < 45f ? ColAlert : PixelFontFactory.OculusTileActive);
            SetBar(suitFill, state.suitIntegrity / 100f, state.suitIntegrity <= 25f ? ColAlert : (state.suitIntegrity <= 50f ? ColAmber : ColOk));
            SetBar(taskFill, freelook ? 1f : state.taskStability, freelook ? PixelFontFactory.OculusTileActive : (state.taskStability >= SpacewalkConstants.SteadyThreshold ? ColOk : ColAmber));

            // --- RETICLE & WORLD-ANCHORED OBJECT PROMPT ---
            bool hasTarget = !hoveringVRButton && hoveredTarget != null && hoveredTarget.isInteractable;
            if (reticleCenterDot != null)
            {
                Color dotCol = debrisWarn ? ColAlert : (hoveringVRButton ? PixelFontFactory.OculusTileActive : (hasTarget ? ColOk : ColWhite));
                if (reticleCenterDot.color != dotCol) reticleCenterDot.color = dotCol;
            }
            UpdateReticleProgressRing(dwellProgress);

            if (worldPromptCanvas != null)
            {
                if (worldPromptCanvas.gameObject.activeSelf != hasTarget)
                    worldPromptCanvas.gameObject.SetActive(hasTarget);
                if (hasTarget)
                {
                    PositionWorldPromptAt(hoveredTarget);

                    int iconIdx = Mathf.Clamp(hoveredTarget.iconIndex, 0, 3);
                    if (iconIdx != lastPromptIconIdx && runtimeSprites != null && iconIdx < runtimeSprites.Length && runtimeSprites[iconIdx] != null)
                    {
                        lastPromptIconIdx = iconIdx;
                        promptIconImg.sprite = runtimeSprites[iconIdx];
                    }

                    string labelText = SpacewalkLocalization.TranslateRuntimeText(hoveredTarget.promptLabel);
                    if (debrisWarn && hoveredTarget.interactKind == EVAInteractKind.WhippleShield)
                    {
                        labelText = SpacewalkLocalization.T("Shield Cover Active", "Suojakilpi aktiivinen");
                    }
                    if (labelText != lastPromptText)
                    {
                        lastPromptText = labelText;
                        promptTitleLabel.SetText(labelText);
                    }

                    bool showDwell = dwellProgress > 0.01f;
                    if (promptDwellBgGo != null && promptDwellBgGo.activeSelf != showDwell) promptDwellBgGo.SetActive(showDwell);
                    if (showDwell) SetBar(promptDwellFill, dwellProgress, PixelFontFactory.OculusTileActive);
                }
            }

            // Ease the warning independently so damage still flashes immediately.
            const float warningFadeSeconds = 0.3f;
            debrisGlowFade = Mathf.MoveTowards(debrisGlowFade, debrisWarn ? 1f : 0f, Time.deltaTime / warningFadeSeconds);
            float pulse = 0.54f + 0.12f * Mathf.Sin(Time.time * 9f);
            float warnEdgeFlash = pulse * Mathf.SmoothStep(0f, 1f, debrisGlowFade);
            float alertAlpha = Mathf.Clamp01(Mathf.Max(damageFlashAlpha * 0.85f, warnEdgeFlash));
            if (damageFlashImg != null)
            {
                bool showAlert = alertAlpha > 0.002f;
                if (damageFlashImg.enabled != showAlert)
                {
                    damageFlashImg.enabled = showAlert;
                }
                if (showAlert)
                {
                    if (alertVignetteMat != null)
                    {
                        bool isVr = (xrModeSwitcher != null && xrModeSwitcher.IsVrActive) || XRSettings.isDeviceActive;
                        alertVignetteMat.SetFloat(VrLensModePropId, isVr ? 1f : 0f);
                    }
                    damageFlashImg.color = new Color(1f, 0.14f, 0.18f, alertAlpha);
                }
            }

            if (comfortFadeImg != null)
            {
                float darkAlpha = Mathf.Clamp01(Mathf.Max(screenFadeAlpha, comfortTunnelAlpha * 0.65f));
                bool showFade = darkAlpha > 0.002f;
                if (comfortFadeImg.enabled != showFade) comfortFadeImg.enabled = showFade;
                if (showFade) comfortFadeImg.color = new Color(0f, 0f, 0f, darkAlpha);
            }
        }

        private static void HideLegacyWristBezel(Transform mount, string bezelName)
        {
            if (mount == null) return;
            Transform bezel = mount.Find(bezelName);
            if (bezel != null) bezel.gameObject.SetActive(false);
        }

        private void PositionWorldPromptAt(EVAInteractable target)
        {
            Vector3 eyePos = transform.position;
            Vector3 objPos = target.transform.position;

            Vector3 toEye = eyePos - objPos;
            float dist = toEye.magnitude;
            Vector3 dirToEye = dist > 0.001f ? toEye / dist : -transform.forward;

            float standOff = Mathf.Min(0.32f, dist * 0.28f);
            Vector3 anchorPos = objPos + dirToEye * standOff + Vector3.up * 0.18f;

            worldPromptCanvas.transform.position = anchorPos;
            worldPromptCanvas.transform.rotation = Quaternion.LookRotation(anchorPos - eyePos, Vector3.up);

            float visualDist = Vector3.Distance(eyePos, anchorPos);
            float scale = Mathf.Clamp(visualDist * 0.00095f, 0.0009f, 0.0042f);
            worldPromptCanvas.transform.localScale = Vector3.one * scale;
        }

        private void PrepareIconSprites()
        {
            if (diegeticIconSprites != null && diegeticIconSprites.Length >= 4 && diegeticIconSprites[0] != null)
            {
                runtimeSprites = diegeticIconSprites;
                return;
            }

            if (diegeticIconSheetFallback != null)
            {
                diegeticIconSheetFallback.filterMode = FilterMode.Point;
                int halfW = diegeticIconSheetFallback.width / 2;
                int halfH = diegeticIconSheetFallback.height / 2;
                runtimeSprites = new Sprite[4];
                runtimeSprites[0] = Sprite.Create(diegeticIconSheetFallback, new Rect(0, halfH, halfW, halfH), new Vector2(0.5f, 0.5f), 48f);
                runtimeSprites[1] = Sprite.Create(diegeticIconSheetFallback, new Rect(halfW, halfH, halfW, halfH), new Vector2(0.5f, 0.5f), 48f);
                runtimeSprites[2] = Sprite.Create(diegeticIconSheetFallback, new Rect(0, 0, halfW, halfH), new Vector2(0.5f, 0.5f), 48f);
                runtimeSprites[3] = Sprite.Create(diegeticIconSheetFallback, new Rect(halfW, 0, halfW, halfH), new Vector2(0.5f, 0.5f), 48f);
            }
        }

        private void BuildMinimalReticleCanvas()
        {
            GameObject go = new GameObject("MinimalReticleCanvas");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.90f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.0012f;

            reticleCanvas = go.AddComponent<Canvas>();
            reticleCanvas.renderMode = RenderMode.WorldSpace;
            reticleCanvas.sortingOrder = 100;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(960f, 540f);

            damageFlashImg = CreateAlertVignetteOverlay(go.transform, "DamageFlash");

            // Crisp Oculus circular center gaze dot with subtle dark rim
            GameObject ringGo = new GameObject("ReticleOutline", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(go.transform, false);
            ringGo.GetComponent<RectTransform>().sizeDelta = new Vector2(13f, 13f);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = PixelFontFactory.GetCircleSprite();
            ringImg.color = new Color(0.02f, 0.03f, 0.05f, 0.85f);
            ApplyAlwaysOnTop(ringImg);

            GameObject dotGo = new GameObject("ReticleDot", typeof(RectTransform), typeof(Image));
            dotGo.transform.SetParent(ringGo.transform, false);
            dotGo.GetComponent<RectTransform>().sizeDelta = new Vector2(7f, 7f);
            reticleCenterDot = dotGo.GetComponent<Image>();
            reticleCenterDot.sprite = PixelFontFactory.GetCircleSprite();
            reticleCenterDot.color = ColWhite;
            ApplyAlwaysOnTop(reticleCenterDot);

            // Crisp fixed-12-o'clock Radial360 circular dwell progress ring around the center dot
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

            // Created last so fade-to-black cleanly covers the entire viewport including the reticle.
            // Starts opaque black so entering from SpacewalkIntro has zero 1-frame flash before the 5s fade-in.
            comfortFadeImg = CreateOverlayImage(go.transform, "ComfortFade", Color.black);
            comfortFadeImg.enabled = true;
        }

        private void BuildWristOrbitControls(SpacewalkGameManager manager)
        {
            orbitCard = CreateTileBox(leftHandMainView.transform, "WristOrbitControls",
                new Vector2(20f, -20f), new Vector2(460f, 110f), PixelFontFactory.LobbyPanelBg).gameObject;
            var bar = orbitCard.transform;
            orbitTitle = CreateLabel(bar, "OrbitLabel", SpacewalkLocalization.T("Orbit speed", "Kiertonopeus"),
                new Vector2(14f, -2f), new Vector2(198f, 40f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, true, false);
            var speedLabel = CreateLabel(bar, "OrbitSpeed", "",
                new Vector2(212f, -2f), new Vector2(234f, 40f), 26, ColCyan, TextAnchor.MiddleRight, true, false);

            orbitControls = new OrbitControls(manager, speedLabel, (index, name, label, click) =>
            {
                bool skip = index == 3;
                var button = CreateOculusHandButton(bar, name, label, null, OculusIconKind.None,
                    new Vector2(10f + index * 102f, -44f), new Vector2(skip ? 134f : 82f, 56f),
                    click, out _, true);
                if (skip) orbitSkipLabel = button.transform.Find("Title").GetComponent<PixelLabel>();
                return button;
            });
        }

        private void BuildLeftHandControlPlane()
        {
            Transform mount = leftWristMount != null ? leftWristMount : transform.parent;
            GameObject go = new GameObject("LeftHandControlPlane");
            go.transform.SetParent(mount, false);

            if (leftWristMount != null)
            {
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
            }
            else
            {
                Vector3 p = new Vector3(-0.34f, -0.24f, 0.54f);
                go.transform.localPosition = p;
                go.transform.localRotation = Quaternion.LookRotation(p, Vector3.up);
            }
            // Generous Frugal VR scale (~27.5cm wide floating Oculus hand plane)
            go.transform.localScale = Vector3.one * 0.00055f;

            leftHandCanvas = go.AddComponent<Canvas>();
            leftHandCanvas.renderMode = RenderMode.WorldSpace;
            leftHandCanvas.sortingOrder = 30;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(500f, 310f);

            Image panel = CreateCard(go.transform, "OculusHandPanel", Vector2.zero, new Vector2(500f, 300f), PixelFontFactory.OculusPanelBg, false);
            leftHandPanelRt = panel.rectTransform;
            leftHandFadeGroup = panel.gameObject.AddComponent<CanvasGroup>();
            leftHandFadeGroup.alpha = 1f;

            // --- VIEW 1: Main Left Hand Controls (Debris Alert + Teleport + Exit) ---
            leftHandMainView = CreateSubView(panel.transform, "LeftHandMainView");

            // 1. Top Debris Alert Status Card
            debrisCardBg = CreateTileBox(leftHandMainView.transform, "DebrisAlertCard", new Vector2(20f, -20f), new Vector2(460f, 110f), PixelFontFactory.OculusTileIdle);

            GameObject iconGo = new GameObject("DebrisIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(debrisCardBg.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 0.5f);
            irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(20f, 0f);
            irt.sizeDelta = new Vector2(46f, 46f);
            debrisIconImg = iconGo.GetComponent<Image>();
            debrisIconImg.sprite = PixelFontFactory.GetOculusIcon(OculusIconKind.DebrisAlert);
            debrisIconImg.color = ColOk;
            debrisIconImg.raycastTarget = false;

            debrisTitleLabel = CreateLabel(debrisCardBg.transform, "DebrisTitle", "Debris Clear",
                new Vector2(82f, -14f), new Vector2(360f, 40f), 26, ColWhite, TextAnchor.MiddleLeft, true, false);
            debrisSubLabel = CreateLabel(debrisCardBg.transform, "DebrisSub", "EVA Active",
                new Vector2(82f, -56f), new Vector2(360f, 36f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);

            // 2. Teleportation Menu Button (bottom-left)
            teleportToggleBtn = CreateOculusHandButton(
                leftHandMainView.transform,
                "Btn_TeleportMenu",
                SpacewalkLocalization.T("Teleport", "Pikasiirtymä"),
                SpacewalkLocalization.T("Open stations", "Avaa asemat"),
                OculusIconKind.Teleport,
                new Vector2(20f, -146f),
                new Vector2(222f, 128f),
                () => SetTeleportMenuOpen(true),
                out teleportBtnSub,
                true);
            teleportBtnTitle = teleportToggleBtn.transform.Find("Title")?.GetComponent<PixelLabel>();

            // 3. Exit to Lobby Button (bottom-right)
            exitLobbyBtn = CreateOculusHandButton(
                leftHandMainView.transform,
                "Btn_ExitLobby",
                SpacewalkLocalization.T("Exit", "Poistu"),
                SpacewalkLocalization.T("Back to lobby", "Takaisin aulaan"),
                OculusIconKind.Exit,
                new Vector2(258f, -146f),
                new Vector2(222f, 128f),
                () =>
                {
                    SetTeleportMenuOpen(false);
                    OnExitToLobbyRequested?.Invoke();
                },
                out exitBtnSub,
                true);
            exitBtnTitle = exitLobbyBtn.transform.Find("Title")?.GetComponent<PixelLabel>();

            // --- VIEW 2: Teleportation Menu (opens IN PLACE of Left Hand Menu!) ---
            leftHandTeleportView = CreateSubView(panel.transform, "LeftHandTeleportView");

            tpHeaderTitle = CreateLabel(leftHandTeleportView.transform, "TpTitle", SpacewalkLocalization.T("Teleport", "Pikasiirtymä"),
                new Vector2(22f, -16f), new Vector2(320f, 44f), 28, ColWhite, TextAnchor.MiddleLeft, true, false);

            var tpBackBtn = CreateOculusHandButton(
                leftHandTeleportView.transform,
                "Btn_CloseTp",
                SpacewalkLocalization.T("Back", "Takaisin"),
                "",
                OculusIconKind.Back,
                new Vector2(408f, -16f),
                new Vector2(132f, 44f),
                () => SetTeleportMenuOpen(false),
                out _,
                true);
            tpBackTitle = tpBackBtn.transform.Find("Title")?.GetComponent<PixelLabel>();

            GameObject gridGo = new GameObject("StationGrid", typeof(RectTransform));
            gridGo.transform.SetParent(leftHandTeleportView.transform, false);
            var grt = gridGo.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0f, 1f);
            grt.anchorMax = new Vector2(0f, 1f);
            grt.pivot = new Vector2(0f, 1f);
            grt.anchoredPosition = new Vector2(20f, -76f);
            grt.sizeDelta = new Vector2(520f, 250f);
            teleportGridRoot = gridGo.transform;

            leftHandTeleportView.SetActive(false);
        }

        private static GameObject CreateSubView(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private void BuildRightWristDisplay()
        {
            Transform mount = rightWristMount != null ? rightWristMount : transform.parent;
            GameObject go = new GameObject("RightHandWristUI");
            go.transform.SetParent(mount, false);

            if (rightWristMount != null)
            {
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
            }
            else
            {
                Vector3 p = new Vector3(0.34f, -0.26f, 0.52f);
                go.transform.localPosition = p;
                go.transform.localRotation = Quaternion.LookRotation(p, Vector3.up);
            }
            go.transform.localScale = Vector3.one * 0.00046f;

            rightWristCanvas = go.AddComponent<Canvas>();
            rightWristCanvas.renderMode = RenderMode.WorldSpace;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(400f, 236f);

            var bg = CreateCard(go.transform, "RightWristScreen", Vector2.zero, new Vector2(400f, 236f), PixelFontFactory.OculusPanelBg, false);

            // Header row: Label left, Value right
            rightScoreTitleLabel = CreateLabel(bg.transform, "ScoreLbl", SpacewalkLocalization.T("Score", "Pisteet"), new Vector2(22, -16), new Vector2(180, 28), 22, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, true, false);
            rightScoreValueLabel = CreateLabel(bg.transform, "ScoreVal", "0", new Vector2(202, -16), new Vector2(176, 28), 24, ColWhite, TextAnchor.MiddleRight, true, false);

            // Oxygen row
            rightO2TitleLabel = CreateLabel(bg.transform, "O2Lbl", SpacewalkLocalization.T("Oxygen", "Happi"), new Vector2(22, -56), new Vector2(170, 24), 19, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);
            rightO2ValueLabel = CreateLabel(bg.transform, "O2Val", "4:30", new Vector2(192, -56), new Vector2(186, 24), 19, ColWhite, TextAnchor.MiddleRight, true, false);
            o2Fill = CreateGaugeBar(bg.transform, "O2Bar", new Vector2(22, -84), 356f, PixelFontFactory.OculusTileActive);

            // Suit row
            rightSuitTitleLabel = CreateLabel(bg.transform, "SuitLbl", SpacewalkLocalization.T("Suit", "Puku"), new Vector2(22, -110), new Vector2(170, 24), 19, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);
            rightSuitValueLabel = CreateLabel(bg.transform, "SuitVal", "100%", new Vector2(192, -110), new Vector2(186, 24), 19, ColWhite, TextAnchor.MiddleRight, true, false);
            suitFill = CreateGaugeBar(bg.transform, "SuitBar", new Vector2(22, -138), 356f, ColOk);

            // Task row
            rightTaskNameLabel = CreateLabel(bg.transform, "TaskLbl", "Stability", new Vector2(22, -164), new Vector2(170, 24), 19, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);
            rightTaskValueLabel = CreateLabel(bg.transform, "TaskVal", "0%", new Vector2(192, -164), new Vector2(186, 24), 19, ColWhite, TextAnchor.MiddleRight, true, false);
            taskFill = CreateGaugeBar(bg.transform, "TaskBar", new Vector2(22, -192), 356f, ColAmber);
        }

        private void BuildWorldAnchoredPromptCanvas()
        {
            GameObject go = new GameObject("WorldAnchoredObjectPrompt");
            go.transform.SetParent(null, false);

            worldPromptCanvas = go.AddComponent<Canvas>();
            worldPromptCanvas.renderMode = RenderMode.WorldSpace;
            worldPromptCanvas.sortingOrder = 90;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(340f, 118f);

            Image badge = CreateCard(go.transform, "PromptBadge", Vector2.zero, new Vector2(340f, 118f), PixelFontFactory.OculusPanelBg, true);

            GameObject iconGo = new GameObject("PixelIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(badge.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0, 0.5f);
            iconRt.anchorMax = new Vector2(0, 0.5f);
            iconRt.pivot = new Vector2(0, 0.5f);
            iconRt.anchoredPosition = new Vector2(18f, 6f);
            iconRt.sizeDelta = new Vector2(64f, 64f);
            promptIconImg = iconGo.GetComponent<Image>();
            promptIconImg.color = ColWhite;
            ApplyAlwaysOnTop(promptIconImg);

            promptTitleLabel = CreateLabel(badge.transform, "PromptTitle", "Interact", new Vector2(96f, -22f), new Vector2(228f, 54f), 24, ColWhite, TextAnchor.MiddleLeft, true, true);

            promptDwellFill = CreateGaugeBar(badge.transform, "DwellBar", new Vector2(18f, -94f), 304f, PixelFontFactory.OculusTileActive, true);
            promptDwellBgGo = promptDwellFill.transform.parent.gameObject;
            promptDwellBgGo.SetActive(false);

            go.SetActive(false);
        }

        private VRGazeButton CreateOculusHandButton(
            Transform parent,
            string name,
            string title,
            string subtitle,
            OculusIconKind icon,
            Vector2 pos,
            Vector2 size,
            Action onClick,
            out PixelLabel subtitleLabel,
            bool isHandUi)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VRGazeButton));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var bg = go.GetComponent<Image>();
            bg.sprite = PixelFontFactory.GetSolidButtonSprite();
            bg.type = Image.Type.Sliced;
            bg.color = PixelFontFactory.OculusTileIdle;

            bool hasSub = !string.IsNullOrEmpty(subtitle);
            bool tall = size.y >= 110f;

            if (icon != OculusIconKind.None)
            {
                GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(go.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0f, 1f);
                irt.anchorMax = new Vector2(0f, 1f);
                irt.pivot = new Vector2(0f, 1f);
                if (tall)
                {
                    irt.anchoredPosition = new Vector2(18f, -16f);
                    irt.sizeDelta = new Vector2(34f, 34f);
                }
                else
                {
                    irt.anchoredPosition = new Vector2(14f, -(size.y - 30f) * 0.5f);
                    irt.sizeDelta = new Vector2(30f, 30f);
                }
                var iImg = iconGo.GetComponent<Image>();
                iImg.sprite = PixelFontFactory.GetOculusIcon(icon);
                iImg.color = ColWhite;
                iImg.raycastTarget = false;
            }

            if (tall)
            {
                CreateLabel(go.transform, "Title", title,
                    new Vector2(18f, -58f), new Vector2(size.x - 36f, 32f), 24, ColWhite, TextAnchor.MiddleLeft, true, false);
                subtitleLabel = CreateLabel(go.transform, "Sub", subtitle,
                    new Vector2(18f, -90f), new Vector2(size.x - 36f, 24f), 17, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);
            }
            else if (hasSub)
            {
                float leftPad = icon != OculusIconKind.None ? 52f : 16f;
                var titleLbl = CreateLabel(go.transform, "Title", title,
                    new Vector2(leftPad, -10f), new Vector2(size.x - leftPad - 10f, 28f), 20, ColWhite, TextAnchor.MiddleLeft, true, false);
                var titleTxt = titleLbl.GetComponent<Text>();
                if (titleTxt != null) titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;

                subtitleLabel = CreateLabel(go.transform, "Sub", subtitle,
                    new Vector2(leftPad, -40f), new Vector2(size.x - leftPad - 10f, 22f), 15, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false, false);
            }
            else
            {
                float leftPad = icon != OculusIconKind.None ? 46f : 8f;
                TextAnchor align = icon != OculusIconKind.None ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                CreateLabel(go.transform, "Title", title,
                    new Vector2(leftPad, 0f), new Vector2(size.x - leftPad - 8f, size.y), 19, ColWhite, align, true, false);
                subtitleLabel = null;
            }

            // Stencil-free rounded left-to-right Oculus Blue dwell fill (reliable on both PC URP and Android Cardboard GLES3)
            GameObject fillGo = new GameObject("DwellFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(go.transform, false);
            fillGo.transform.SetAsFirstSibling(); // Renders above button background, behind icons & labels
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = new Vector2(0f, 1f);
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = PixelFontFactory.GetSolidButtonSprite();
            fillImg.type = Image.Type.Sliced;
            fillImg.color = new Color(0.106f, 0.455f, 0.894f, 0.78f);
            fillImg.raycastTarget = false;
            fillImg.enabled = false;

            var gazeBtn = go.GetComponent<VRGazeButton>();
            // Extra collider padding (10px) for effortless Frugal VR selection
            gazeBtn.Configure(bg, fillImg, onClick, 1.00f, isHandUi, 10f);
            return gazeBtn;
        }

        private Image CreateTileBox(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetSolidButtonSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Image CreateCard(Transform parent, string name, Vector2 centerPos, Vector2 size, Color color, bool alwaysOnTop)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = centerPos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetPixelBoxSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            if (alwaysOnTop) ApplyAlwaysOnTop(img);
            return img;
        }

        private PixelLabel CreateLabel(Transform parent, string name, string content, Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor align, bool bold, bool alwaysOnTop)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var lbl = go.AddComponent<PixelLabel>();
            lbl.Configure(fontSize, color, align, 1.15f, bold);
            lbl.SetText(content);

            if (alwaysOnTop)
            {
                var txt = go.GetComponent<Text>();
                if (txt != null && alwaysOnTopFontMat != null)
                {
                    if (txt.font != null && txt.font.material != null)
                        alwaysOnTopFontMat.mainTexture = txt.font.material.mainTexture;
                    txt.material = alwaysOnTopFontMat;
                }
            }
            return lbl;
        }

        private void OnFontAtlasRebuilt(Font f)
        {
            if (alwaysOnTopFontMat != null && f == PixelFontFactory.GetBoldFont() && f.material != null)
            {
                alwaysOnTopFontMat.mainTexture = f.material.mainTexture;
            }
        }

        private void OnDestroy()
        {
            Font.textureRebuilt -= OnFontAtlasRebuilt;
            if (alertVignetteMat != null) Destroy(alertVignetteMat);
        }

        private Image CreateGaugeBar(Transform parent, string name, Vector2 pos, float width, Color color, bool alwaysOnTop = false)
        {
            GameObject bgGo = new GameObject(name + "_Bg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(parent, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0, 1);
            bgRt.anchorMax = new Vector2(0, 1);
            bgRt.pivot = new Vector2(0, 1);
            bgRt.anchoredPosition = pos;
            bgRt.sizeDelta = new Vector2(width, 12f);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = PixelFontFactory.GetPillSprite();
            bgImg.type = Image.Type.Sliced;
            bgImg.color = new Color(1f, 1f, 1f, 0.14f);
            bgImg.raycastTarget = false;
            if (alwaysOnTop) ApplyAlwaysOnTop(bgImg);

            GameObject fillGo = new GameObject(name + "_Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(bgGo.transform, false);
            var fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = new Vector2(1f, 1f);
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            var fImg = fillGo.GetComponent<Image>();
            fImg.sprite = PixelFontFactory.GetPillSprite();
            fImg.type = Image.Type.Filled;
            fImg.fillMethod = Image.FillMethod.Horizontal;
            fImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fImg.fillAmount = 1f;
            fImg.color = color;
            fImg.raycastTarget = false;
            if (alwaysOnTop) ApplyAlwaysOnTop(fImg);
            return fImg;
        }

        private Image CreateAlertVignetteOverlay(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            // Generous margin (>150 deg FOV) so the quad spans 100% of every eye frustum in VR and wide desktop viewports;
            // the Spacewalk/AlertVignette shader evaluates exact per-eye/per-screen NDC coordinates.
            rt.offsetMin = new Vector2(-2400f, -2400f);
            rt.offsetMax = new Vector2(2400f, 2400f);

            var img = go.GetComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false;
            img.enabled = false;

            if (alertVignetteMat != null)
            {
                img.sprite = PixelFontFactory.GetSolidPixelSprite();
                img.material = alertVignetteMat;
            }
            else
            {
                // The fallback gradient uses sprite UVs, so fit it to the visible frustum.
                if (TryGetComponent(out Camera visorCamera))
                {
                    float depth = parent.localPosition.z;
                    Vector3 corner = parent.InverseTransformPoint(visorCamera.ViewportToWorldPoint(new Vector3(1f, 1f, depth)));
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(corner.x, corner.y) * 2f;
                }
                img.sprite = GetOrCreateFallbackVignetteSprite();
                ApplyAlwaysOnTop(img);
            }

            return img;
        }

        private Sprite GetOrCreateFallbackVignetteSprite()
        {
            if (fallbackVignetteSprite != null) return fallbackVignetteSprite;

            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 1f, r));
                    float alpha = Mathf.Pow(edge, 1.55f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            fallbackVignetteSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return fallbackVignetteSprite;
        }

        private Image CreateOverlayImage(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            // >150 deg FOV coverage at z=0.90m so fade-to-black covers 100% of desktop screens and both VR eye lenses
            rt.offsetMin = new Vector2(-2400f, -2400f);
            rt.offsetMax = new Vector2(2400f, 2400f);
            var img = go.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetSolidPixelSprite();
            img.color = color;
            img.raycastTarget = false;
            ApplyAlwaysOnTop(img);
            return img;
        }

        private void ApplyAlwaysOnTop(Graphic g)
        {
            if (g != null && alwaysOnTopUiMat != null)
            {
                g.material = alwaysOnTopUiMat;
            }
        }

        private static void SetBar(Image fill, float frac, Color col)
        {
            if (fill == null) return;
            float clamped = Mathf.Clamp01(frac);
            if (Mathf.Abs(fill.fillAmount - clamped) > 0.002f)
                fill.fillAmount = clamped;
            if (fill.color != col)
                fill.color = col;
        }
    }
}
