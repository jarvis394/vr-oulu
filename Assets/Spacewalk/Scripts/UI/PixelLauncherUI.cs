using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Spacewalk
{
    /// <summary>
    /// World-Space Meta/Oculus-styled VR Lobby floating comfortably in orbit.
    /// Supports gaze-dwell + Cardboard trigger + mouse clicks, smooth fade swaps between screens,
    /// simplified no-dot typography, Solo role selection, and auto-hosted Wi-Fi Multiplayer rooms.
    /// </summary>
    public class PixelLauncherUI : MonoBehaviour
    {
        public SpacewalkGameManager gameManager;
        public Transform lobbyMenuMount;

        private enum LobbyView
        {
            None,
            Main,
            Solo,
            MultiplayerMenu,
            MultiplayerList,
            MultiplayerRoom,
            Report
        }

        private Canvas rootCanvas;
        private CanvasGroup panelFadeGroup;
        private GameObject mainPanel;
        private GameObject soloPanel;
        private GameObject mpMenuPanel;
        private GameObject mpListPanel;
        private GameObject mpRoomPanel;
        private GameObject reportPanel;

        private LobbyView currentView = LobbyView.None;
        private Coroutine fadeSwapCoroutine;

        // Solo role buttons
        private readonly Dictionary<EVARole, VRGazeButton> soloRoleButtons = new Dictionary<EVARole, VRGazeButton>();

        // Top-of-lobby orbital time speed buttons (1x / 4x / 16x)
        private readonly Dictionary<int, VRGazeButton> orbitSpeedButtons = new Dictionary<int, VRGazeButton>();

        // Multiplayer menu widgets
        private PixelLabel mpMenuSelfNameLabel;
        private PixelLabel mpMenuSelfIpLabel;
        private Image mpMenuSelfColorDot;
        private bool roomEnteredFromJoinList;

        // Multiplayer list widgets
        private Transform lobbyListContainer;
        private PixelLabel mpSelfNameLabel;
        private PixelLabel mpSelfIpLabel;
        private Image mpSelfColorDot;
        private float hostRefreshTimer;
        private string lastLobbySignature = "";

        // Multiplayer room widgets
        private PixelLabel roomTitleLabel;
        private Image roomColorDot;
        private PixelLabel roomPlayersLabel;
        private readonly Dictionary<EVARole, VRGazeButton> roomRoleButtons = new Dictionary<EVARole, VRGazeButton>();
        private readonly Dictionary<EVARole, PixelLabel> roomRoleSubLabels = new Dictionary<EVARole, PixelLabel>();
        private VRGazeButton roomStartBtn;
        private PixelLabel roomStartLabel;
        private string activeRoomName = "";
        private Color activeRoomColor = PixelFontFactory.OculusTileActive;

        // Mission report widgets
        private PixelLabel reportTitleLabel;
        private PixelLabel reportBodyLabel;
        private PixelLabel reportStatsLabel;

        // Dimensions (canvas pixels -> scaled at 0.00165 => ~1.52m wide at 1.95m distance)
        private const float PanelWidth = 920f;
        private const float PanelHeight = 540f;
        private const float WorldDistance = 1.95f;
        private const float WorldScale = 0.00165f;

        private void Awake()
        {
            BuildWorldSpaceCanvas();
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
            bool wasActive = rootCanvas != null && rootCanvas.gameObject.activeSelf;
            LobbyView prevView = currentView;

            if (rootCanvas != null)
            {
                Destroy(rootCanvas.gameObject);
                rootCanvas = null;
            }
            soloRoleButtons.Clear();
            orbitSpeedButtons.Clear();
            roomRoleButtons.Clear();
            roomRoleSubLabels.Clear();
            lastLobbySignature = "";

            BuildWorldSpaceCanvas();
            PositionLobbyInFrontOfPlayer();
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(wasActive);
            if (prevView != LobbyView.None)
            {
                SwitchViewImmediate(prevView);
                RefreshRoleHighlights();
                RefreshOrbitSpeedHighlights();
                if (prevView == LobbyView.MultiplayerList) RefreshDiscoveredLobbies(true);
                else if (prevView == LobbyView.MultiplayerRoom) UpdateMultiplayerRoomUI();
            }
        }

        private void Update()
        {
            if (gameManager == null || rootCanvas == null || !rootCanvas.gameObject.activeSelf) return;

            if (currentView == LobbyView.MultiplayerList)
            {
                hostRefreshTimer += Time.deltaTime;
                if (hostRefreshTimer >= 0.9f)
                {
                    hostRefreshTimer = 0f;
                    RefreshDiscoveredLobbies(false);
                }
            }
            else if (currentView == LobbyView.MultiplayerRoom)
            {
                UpdateMultiplayerRoomUI();
            }
        }

        public void ShowLauncher()
        {
            PositionLobbyInFrontOfPlayer();
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(true);
            SwitchViewImmediate(LobbyView.Main);
            RefreshRoleHighlights();
            RefreshOrbitSpeedHighlights();
        }

        public void ShowCountdown(float secondsRemaining)
        {
            // Kept for API compatibility; VR Lobby starts directly via Fade Snap.
        }

        public void ShowMissionReport(SpacewalkStatePacket state, EVATaskBase[] tasks)
        {
            PositionLobbyInFrontOfPlayer();
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(true);

            bool win = (EVAPhase)state.phase == EVAPhase.Win;
            reportTitleLabel?.SetText(win
                ? SpacewalkLocalization.T("Mission Complete", "Tehtävä suoritettu")
                : (state.endReason == "o2"
                    ? SpacewalkLocalization.T("Oxygen Depleted", "Happi loppui")
                    : SpacewalkLocalization.T("Suit Breached", "Puku vaurioitui")));
            reportTitleLabel?.SetColor(win ? new Color(0.32f, 0.92f, 0.62f) : new Color(1f, 0.38f, 0.42f));

            reportBodyLabel?.SetText(win
                ? SpacewalkLocalization.T("All exterior repairs are complete.", "Kaikki ulkokorjaukset on suoritettu.")
                : state.endReason == "o2"
                    ? SpacewalkLocalization.T("Oxygen ran out before repairs finished.", "Happi loppui ennen korjausten valmistumista.")
                    : SpacewalkLocalization.T("Suit damaged by orbital debris. Look down at your shield during alerts.", "Avaruusromu vaurioitti pukua. Katso alas suojakilpeesi hälytysten aikana."));

            int mins = Mathf.FloorToInt(state.missionTime / 60f);
            int secs = Mathf.FloorToInt(state.missionTime % 60f);
            reportStatsLabel?.SetText(SpacewalkLocalization.T(
                $"Score {state.score}    Time {mins}:{secs:00}    Suit {Mathf.RoundToInt(state.suitIntegrity)}%",
                $"Pisteet {state.score}    Aika {mins}:{secs:00}    Puku {Mathf.RoundToInt(state.suitIntegrity)}%"));

            FadeToView(LobbyView.Report);
        }

        public void HideAll()
        {
            if (fadeSwapCoroutine != null)
            {
                StopCoroutine(fadeSwapCoroutine);
                fadeSwapCoroutine = null;
            }
            currentView = LobbyView.None;
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(false);
        }

        public void PositionLobbyInFrontOfPlayer()
        {
            if (rootCanvas == null) return;

            if (lobbyMenuMount != null)
            {
                rootCanvas.transform.position = lobbyMenuMount.position;
                rootCanvas.transform.rotation = lobbyMenuMount.rotation;
                rootCanvas.transform.localScale = Vector3.one * 0.00148f;
                return;
            }

            if (gameManager == null || gameManager.headController == null) return;

            Transform rig = gameManager.headController.RigRoot;
            Transform head = gameManager.headController.HeadTransform;
            Vector3 origin = head != null ? head.position : (rig != null ? rig.position : Vector3.zero);
            Vector3 fwd = head != null ? head.forward : (rig != null ? rig.forward : Vector3.forward);
            Vector3 flatFwd = Vector3.ProjectOnPlane(fwd, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = rig != null ? Vector3.ProjectOnPlane(rig.forward, Vector3.up) : Vector3.forward;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            rootCanvas.transform.position = origin + flatFwd * WorldDistance + Vector3.up * 0.04f;
            rootCanvas.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            rootCanvas.transform.localScale = Vector3.one * WorldScale;
        }

        private void FadeToView(LobbyView nextView, Action onMidpoint = null)
        {
            if (fadeSwapCoroutine != null) StopCoroutine(fadeSwapCoroutine);
            fadeSwapCoroutine = StartCoroutine(FadeSwapRoutine(nextView, onMidpoint));
        }

        private IEnumerator FadeSwapRoutine(LobbyView nextView, Action onMidpoint)
        {
            const float halfDur = 0.15f;
            if (panelFadeGroup != null)
            {
                float t = 0f;
                while (t < halfDur)
                {
                    t += Time.deltaTime;
                    panelFadeGroup.alpha = 1f - Mathf.Clamp01(t / halfDur);
                    yield return null;
                }
                panelFadeGroup.alpha = 0f;
            }

            onMidpoint?.Invoke();
            SwitchViewImmediate(nextView);

            if (panelFadeGroup != null)
            {
                float t = 0f;
                while (t < halfDur)
                {
                    t += Time.deltaTime;
                    panelFadeGroup.alpha = Mathf.Clamp01(t / halfDur);
                    yield return null;
                }
                panelFadeGroup.alpha = 1f;
            }

            fadeSwapCoroutine = null;
        }

        private void SwitchViewImmediate(LobbyView view)
        {
            currentView = view;
            if (mainPanel != null) mainPanel.SetActive(view == LobbyView.Main);
            if (soloPanel != null) soloPanel.SetActive(view == LobbyView.Solo);
            if (mpMenuPanel != null) mpMenuPanel.SetActive(view == LobbyView.MultiplayerMenu);
            if (mpListPanel != null) mpListPanel.SetActive(view == LobbyView.MultiplayerList);
            if (mpRoomPanel != null) mpRoomPanel.SetActive(view == LobbyView.MultiplayerRoom);
            if (reportPanel != null) reportPanel.SetActive(view == LobbyView.Report);
            if (panelFadeGroup != null && fadeSwapCoroutine == null) panelFadeGroup.alpha = 1f;
        }

        private void EnterMultiplayerMenu()
        {
            FadeToView(LobbyView.MultiplayerMenu, () =>
            {
                gameManager?.DisconnectNetwork();
                if (mpMenuSelfNameLabel != null) mpMenuSelfNameLabel.SetText(SpacewalkDeviceIdentity.DeviceName);
                if (mpMenuSelfIpLabel != null) mpMenuSelfIpLabel.SetText(LanSpacewalkNetwork.GetLocalIPv4());
                if (mpMenuSelfColorDot != null) mpMenuSelfColorDot.color = SpacewalkDeviceIdentity.DeviceColor;
            });
        }

        private void EnterCreateLobby()
        {
            roomEnteredFromJoinList = false;
            gameManager?.HostLocalLan(SpacewalkDeviceIdentity.DeviceName, SpacewalkDeviceIdentity.DeviceColorHex);
            EnterRoomView(SpacewalkDeviceIdentity.DeviceName, SpacewalkDeviceIdentity.DeviceColor);
        }

        private void EnterMultiplayerList()
        {
            FadeToView(LobbyView.MultiplayerList, () =>
            {
                gameManager?.DisconnectNetwork();
                if (mpSelfNameLabel != null) mpSelfNameLabel.SetText(SpacewalkDeviceIdentity.DeviceName);
                if (mpSelfIpLabel != null) mpSelfIpLabel.SetText(LanSpacewalkNetwork.GetLocalIPv4());
                if (mpSelfColorDot != null) mpSelfColorDot.color = SpacewalkDeviceIdentity.DeviceColor;
                lastLobbySignature = "";
                hostRefreshTimer = 0f;
                RefreshDiscoveredLobbies(true);
            });
        }

        private void EnterRoomView(string roomName, Color roomColor)
        {
            activeRoomName = string.IsNullOrEmpty(roomName) ? SpacewalkDeviceIdentity.DeviceName : roomName;
            activeRoomColor = roomColor;

            FadeToView(LobbyView.MultiplayerRoom, () =>
            {
                if (roomTitleLabel != null) roomTitleLabel.SetText(activeRoomName);
                if (roomColorDot != null) roomColorDot.color = activeRoomColor;
                RefreshRoleHighlights();
                UpdateMultiplayerRoomUI();
            });
        }

        private void UpdateMultiplayerRoomUI()
        {
            if (gameManager == null) return;

            int players = gameManager.ConnectedPlayerCount;
            bool twoConnected = players >= 2;

            if (roomPlayersLabel != null)
            {
                roomPlayersLabel.SetText(twoConnected
                    ? SpacewalkLocalization.T("2 / 2 Players Connected", "2 / 2 Pelaajaa yhdistetty")
                    : SpacewalkLocalization.T("1 / 2 Waiting for partner", "1 / 2 Odotetaan paria"));
                roomPlayersLabel.SetColor(twoConnected ? new Color(0.36f, 0.90f, 0.62f) : PixelFontFactory.OculusTextSubtle);
            }

            // Enforce exclusive roles: gray out the Host's role for Client; allow Host to click either role to swap both players
            bool isHost = gameManager.IsAuthoritative;
            EVARole partnerRole = gameManager.PartnerRole;
            EVARole localRole = gameManager.LocalRole;

            foreach (var kv in roomRoleButtons)
            {
                if (kv.Value == null) continue;
                bool takenByHost = !isHost && partnerRole == kv.Key && partnerRole != EVARole.None;
                kv.Value.SetInteractable(!takenByHost);
                kv.Value.SetSelected(!takenByHost && kv.Key == localRole);
            }

            if (roomRoleSubLabels.TryGetValue(EVARole.Holder, out var holderSub))
            {
                if (!isHost && partnerRole == EVARole.Holder)
                    holderSub.SetText(SpacewalkLocalization.T("Taken by Host", "Isännän rooli"));
                else if (isHost && twoConnected && partnerRole == EVARole.Holder)
                    holderSub.SetText(SpacewalkLocalization.T("Partner (select to swap)", "Pari (valitse vaihtaaksesi)"));
                else
                    holderSub.SetText(SpacewalkLocalization.T("Steady loose parts", "Pidä irtonaiset osat paikallaan"));
            }
            if (roomRoleSubLabels.TryGetValue(EVARole.Wrench, out var wrenchSub))
            {
                if (!isHost && partnerRole == EVARole.Wrench)
                    wrenchSub.SetText(SpacewalkLocalization.T("Taken by Host", "Isännän rooli"));
                else if (isHost && twoConnected && partnerRole == EVARole.Wrench)
                    wrenchSub.SetText(SpacewalkLocalization.T("Partner (select to swap)", "Pari (valitse vaihtaaksesi)"));
                else
                    wrenchSub.SetText(SpacewalkLocalization.T("Twist head to tighten", "Kierrä päätä kiristääksesi"));
            }

            // Start button stays inactive until 2 players are connected + 5 seconds elapsed
            bool canStart = gameManager.IsMultiplayerRoomStartReady(out float remainingSec);
            if (roomStartBtn != null)
            {
                roomStartBtn.SetInteractable(canStart);
                roomStartBtn.SetSelected(canStart);
            }
            if (roomStartLabel != null)
            {
                if (!twoConnected)
                    roomStartLabel.SetText(SpacewalkLocalization.T("Waiting for 2 players", "Odotetaan 2 pelaajaa"));
                else if (!canStart)
                    roomStartLabel.SetText(SpacewalkLocalization.T($"Start in {Mathf.CeilToInt(remainingSec)}s", $"Aloitus {Mathf.CeilToInt(remainingSec)} s"));
                else
                    roomStartLabel.SetText(SpacewalkLocalization.T("Start", "Aloita"));
            }
        }

        private void BuildWorldSpaceCanvas()
        {
            GameObject canvasGo = new GameObject("SpacewalkVRLobbyCanvas");
            canvasGo.transform.SetParent(transform, false);

            rootCanvas = canvasGo.AddComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.WorldSpace;
            rootCanvas.sortingOrder = 20;

            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            // VR buttons are selected via gaze dwell (and Cardboard trigger on device), never via mouse clicks.

            // Translucent Oculus glass window container
            GameObject windowGo = CreateRoundedPanel(canvasGo.transform, "OculusWindow", Vector2.zero, new Vector2(PanelWidth, PanelHeight), PixelFontFactory.OculusPanelBg);
            panelFadeGroup = windowGo.AddComponent<CanvasGroup>();
            panelFadeGroup.alpha = 1f;

            // Top-of-lobby orbital time speed & 12h skip control bar
            BuildOrbitTimeBar(canvasGo.transform);

            BuildMainPanel(windowGo.transform);
            BuildSoloPanel(windowGo.transform);
            BuildMultiplayerMenuPanel(windowGo.transform);
            BuildMultiplayerListPanel(windowGo.transform);
            BuildMultiplayerRoomPanel(windowGo.transform);
            BuildReportPanel(windowGo.transform);
        }

        private void BuildOrbitTimeBar(Transform parent)
        {
            const float barW = 684f;
            const float barH = 68f;
            Vector2 barPos = new Vector2(0f, PanelHeight * 0.5f + barH * 0.5f + 14f);
            GameObject barGo = CreateRoundedPanel(parent, "OrbitTimeBar", barPos, new Vector2(barW, barH), PixelFontFactory.OculusPanelBg);

            CreateLabel(barGo.transform, "OrbitLabel",
                SpacewalkLocalization.T("Orbit", "Kiertorata"),
                new Vector2(22f, 0f), new Vector2(138f, barH), 22, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, true);

            int[] speeds = { 1, 4, 16 };
            float x = 166f;
            const float speedBtnW = 94f;
            const float btnH = 48f;
            const float btnY = -10f;
            const float gap = 12f;

            foreach (int speed in speeds)
            {
                int capturedSpeed = speed;
                VRGazeButton btn = CreateLanguagePillButton(
                    barGo.transform,
                    $"Btn_OrbitSpeed_{speed}x",
                    $"{speed}x",
                    new Vector2(x, btnY),
                    new Vector2(speedBtnW, btnH),
                    () =>
                    {
                        gameManager?.SetOrbitalTimeScale(capturedSpeed);
                        RefreshOrbitSpeedHighlights();
                    });
                orbitSpeedButtons[speed] = btn;
                x += speedBtnW + gap;
            }

            CreateLanguagePillButton(
                barGo.transform,
                "Btn_OrbitSkip12h",
                SpacewalkLocalization.T("Skip 12h", "Ohita 12h"),
                new Vector2(x + 8f, btnY),
                new Vector2(174f, btnH),
                () =>
                {
                    gameManager?.SkipOrbitalTimeHours(12f);
                });

            RefreshOrbitSpeedHighlights();
        }

        private void RefreshOrbitSpeedHighlights()
        {
            int activeSpeed = gameManager != null ? Mathf.RoundToInt(gameManager.OrbitalTimeScale) : 1;
            foreach (var kv in orbitSpeedButtons)
            {
                kv.Value?.SetSelected(kv.Key == activeSpeed);
            }
        }

        private void BuildMainPanel(Transform parent)
        {
            mainPanel = CreateSubPanel(parent, "MainPanel");

            // Top row: [ 🇬🇧 EN | 🇫🇮 FI ] segmented language switcher, [ Spacewalk ], [ Calibrate with QR Code ] flush right
            CreateLanguageSegmentedSwitcher(mainPanel.transform, new Vector2(44f, -38f), new Vector2(192f, 62f));

            CreateLabel(mainPanel.transform, "Title", SpacewalkLocalization.T("Spacewalk", "Avaruuskävely"),
                new Vector2(252f, -38f), new Vector2(320f, 64f), 40, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            CreateIconButton(mainPanel.transform, "Btn_ScanQR", OculusIconKind.QrCode,
                SpacewalkLocalization.T("Calibrate with QR Code", "Kalibroi QR-koodilla"),
                new Vector2(584f, -38f), new Vector2(292f, 62f), () =>
                {
                    gameManager?.xrSwitcher?.ScanCardboardQR();
                });

            // Middle row: [ Solo / Play with AI partner ]   [ Multiplayer / Connect over Wi-Fi ]
            CreateOculusTileButton(mainPanel.transform,
                SpacewalkLocalization.T("Solo", "Yksinpeli"),
                SpacewalkLocalization.T("Play with AI partner", "Pelaa tekoälyparin kanssa"),
                OculusIconKind.Solo,
                new Vector2(44f, -142f), new Vector2(404f, 196f), () =>
                {
                    gameManager?.DisconnectNetwork();
                    gameManager?.SetMode(EVAGameMode.MissionSoloAI);
                    FadeToView(LobbyView.Solo, RefreshRoleHighlights);
                });

            CreateOculusTileButton(mainPanel.transform,
                SpacewalkLocalization.T("Multiplayer", "Moninpeli"),
                SpacewalkLocalization.T("Connect over Wi-Fi", "Yhdistä Wi-Fi-verkossa"),
                OculusIconKind.Wifi,
                new Vector2(472f, -142f), new Vector2(404f, 196f), EnterMultiplayerMenu);

            // Bottom row: [ Free Roam ] centered
            CreateOculusTileButton(mainPanel.transform,
                SpacewalkLocalization.T("Free Roam", "Vapaa lento"), "",
                OculusIconKind.FreeRoam,
                new Vector2(236f, -368f), new Vector2(448f, 118f), () =>
                {
                    gameManager?.DisconnectNetwork();
                    gameManager?.SetMode(EVAGameMode.FreelookTour);
                    gameManager?.BeginLaunchSequence(true);
                });
        }

        private void BuildSoloPanel(Transform parent)
        {
            soloPanel = CreateSubPanel(parent, "SoloPanel");

            CreateIconButton(soloPanel.transform, "Btn_BackSolo", OculusIconKind.Back,
                SpacewalkLocalization.T("Back", "Takaisin"),
                new Vector2(44f, -36f), new Vector2(156f, 58f), () =>
                {
                    FadeToView(LobbyView.Main);
                });

            CreateLabel(soloPanel.transform, "Title", SpacewalkLocalization.T("Solo", "Yksinpeli"),
                new Vector2(220f, -36f), new Vector2(480f, 58f), 40, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            CreateLabel(soloPanel.transform, "Prompt", SpacewalkLocalization.T("Choose your role", "Valitse roolisi"),
                new Vector2(44f, -110f), new Vector2(832f, 32f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);

            soloRoleButtons[EVARole.Holder] = CreateOculusTileButton(soloPanel.transform,
                SpacewalkLocalization.T("Holder", "Pitäjä"),
                SpacewalkLocalization.T("Steady loose parts", "Pidä irtonaiset osat paikallaan"),
                OculusIconKind.Holder,
                new Vector2(44f, -154f), new Vector2(404f, 192f), () =>
                {
                    gameManager?.SetRole(EVARole.Holder);
                    RefreshRoleHighlights();
                });

            soloRoleButtons[EVARole.Wrench] = CreateOculusTileButton(soloPanel.transform,
                SpacewalkLocalization.T("Wrench", "Kiristäjä"),
                SpacewalkLocalization.T("Twist head to tighten", "Kierrä päätä kiristääksesi"),
                OculusIconKind.Wrench,
                new Vector2(472f, -154f), new Vector2(404f, 192f), () =>
                {
                    gameManager?.SetRole(EVARole.Wrench);
                    RefreshRoleHighlights();
                });

            var startBtn = CreatePrimaryButton(soloPanel.transform, "Btn_SoloStart",
                SpacewalkLocalization.T("Start", "Aloita"),
                new Vector2(236f, -384f), new Vector2(448f, 102f), () =>
                {
                    gameManager?.SetMode(EVAGameMode.MissionSoloAI);
                    gameManager?.BeginLaunchSequence(true);
                }, out _);
            startBtn.SetSelected(true);

            soloPanel.SetActive(false);
        }

        private void BuildMultiplayerMenuPanel(Transform parent)
        {
            mpMenuPanel = CreateSubPanel(parent, "MultiplayerMenuPanel");

            CreateIconButton(mpMenuPanel.transform, "Btn_BackMPMenu", OculusIconKind.Back,
                SpacewalkLocalization.T("Back", "Takaisin"),
                new Vector2(44f, -34f), new Vector2(156f, 56f), () =>
                {
                    gameManager?.DisconnectNetwork();
                    FadeToView(LobbyView.Main);
                });

            CreateLabel(mpMenuPanel.transform, "Title", SpacewalkLocalization.T("Multiplayer", "Moninpeli"),
                new Vector2(216f, -34f), new Vector2(360f, 56f), 38, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            GameObject selfPill = CreateRoundedPanel(mpMenuPanel.transform, "MenuSelfIdentityPill", Vector2.zero, new Vector2(280f, 64f), PixelFontFactory.OculusTileIdle);
            var srt = selfPill.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(0f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.anchoredPosition = new Vector2(596f, -30f);

            mpMenuSelfColorDot = CreateCircleImage(selfPill.transform, "SelfDot", new Vector2(26f, -32f), 22f, SpacewalkDeviceIdentity.DeviceColor);
            mpMenuSelfNameLabel = CreateLabel(selfPill.transform, "SelfName", SpacewalkDeviceIdentity.DeviceName,
                new Vector2(50f, -8f), new Vector2(218f, 28f), 22, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
            mpMenuSelfIpLabel = CreateLabel(selfPill.transform, "SelfIp", LanSpacewalkNetwork.GetLocalIPv4(),
                new Vector2(50f, -36f), new Vector2(218f, 22f), 16, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            CreateLabel(mpMenuPanel.transform, "Prompt", SpacewalkLocalization.T("Choose how to connect over Wi-Fi", "Valitse yhteystapa Wi-Fi-verkossa"),
                new Vector2(44f, -114f), new Vector2(832f, 32f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);

            // Side-by-side Create lobby / Join lobby buttons
            CreateOculusTileButton(mpMenuPanel.transform,
                SpacewalkLocalization.T("Create lobby", "Luo aula"),
                SpacewalkLocalization.T("Host a room for a partner", "Isännöi huone parillesi"),
                OculusIconKind.CreateLobby,
                new Vector2(44f, -168f), new Vector2(404f, 240f), EnterCreateLobby);

            CreateOculusTileButton(mpMenuPanel.transform,
                SpacewalkLocalization.T("Join lobby", "Liity aulaan"),
                SpacewalkLocalization.T("Browse nearby Wi-Fi rooms", "Selaa lähiverkon huoneita"),
                OculusIconKind.Wifi,
                new Vector2(472f, -168f), new Vector2(404f, 240f), EnterMultiplayerList);

            mpMenuPanel.SetActive(false);
        }

        private void BuildMultiplayerListPanel(Transform parent)
        {
            mpListPanel = CreateSubPanel(parent, "MultiplayerListPanel");

            CreateIconButton(mpListPanel.transform, "Btn_BackMP", OculusIconKind.Back,
                SpacewalkLocalization.T("Back", "Takaisin"),
                new Vector2(44f, -34f), new Vector2(156f, 56f), () =>
                {
                    gameManager?.DisconnectNetwork();
                    EnterMultiplayerMenu();
                });

            CreateLabel(mpListPanel.transform, "Title", SpacewalkLocalization.T("Join Lobby", "Liity aulaan"),
                new Vector2(216f, -34f), new Vector2(360f, 56f), 38, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            // This device's identity pill on top-right
            GameObject selfPill = CreateRoundedPanel(mpListPanel.transform, "SelfIdentityPill", Vector2.zero, new Vector2(280f, 64f), PixelFontFactory.OculusTileIdle);
            var srt = selfPill.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(0f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.anchoredPosition = new Vector2(596f, -30f);

            mpSelfColorDot = CreateCircleImage(selfPill.transform, "SelfDot", new Vector2(26f, -32f), 22f, SpacewalkDeviceIdentity.DeviceColor);
            mpSelfNameLabel = CreateLabel(selfPill.transform, "SelfName", SpacewalkDeviceIdentity.DeviceName,
                new Vector2(50f, -8f), new Vector2(218f, 28f), 22, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
            mpSelfIpLabel = CreateLabel(selfPill.transform, "SelfIp", LanSpacewalkNetwork.GetLocalIPv4(),
                new Vector2(50f, -36f), new Vector2(218f, 22f), 16, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            CreateLabel(mpListPanel.transform, "Subtitle", SpacewalkLocalization.T("Select a lobby to join", "Valitse aula, johon liityt"),
                new Vector2(44f, -104f), new Vector2(832f, 28f), 18, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            // Dynamic list / grid container for discovered nearby lobbies
            GameObject listGo = new GameObject("LobbyListContainer", typeof(RectTransform));
            listGo.transform.SetParent(mpListPanel.transform, false);
            var lrt = listGo.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 1f);
            lrt.anchoredPosition = new Vector2(44f, -142f);
            lrt.sizeDelta = new Vector2(832f, 356f);
            lobbyListContainer = listGo.transform;

            mpListPanel.SetActive(false);
        }

        private void BuildMultiplayerRoomPanel(Transform parent)
        {
            mpRoomPanel = CreateSubPanel(parent, "MultiplayerRoomPanel");

            CreateIconButton(mpRoomPanel.transform, "Btn_LeaveRoom", OculusIconKind.Back,
                SpacewalkLocalization.T("Leave", "Poistu"),
                new Vector2(44f, -34f), new Vector2(152f, 56f), () =>
                {
                    gameManager?.DisconnectNetwork();
                    if (roomEnteredFromJoinList)
                    {
                        EnterMultiplayerList();
                    }
                    else
                    {
                        EnterMultiplayerMenu();
                    }
                });

            roomColorDot = CreateCircleImage(mpRoomPanel.transform, "RoomDot", new Vector2(226f, -62f), 26f, PixelFontFactory.OculusTileActive);
            roomTitleLabel = CreateLabel(mpRoomPanel.transform, "RoomTitle",
                string.IsNullOrEmpty(activeRoomName) ? SpacewalkLocalization.T("Room", "Huone") : activeRoomName,
                new Vector2(252f, -34f), new Vector2(300f, 56f), 36, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            roomPlayersLabel = CreateLabel(mpRoomPanel.transform, "RoomPlayers",
                SpacewalkLocalization.T("1 / 2 Waiting for partner", "1 / 2 Odotetaan paria"),
                new Vector2(540f, -38f), new Vector2(336f, 48f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleRight, true);

            CreateLabel(mpRoomPanel.transform, "RolePrompt", SpacewalkLocalization.T("Choose your role", "Valitse roolisi"),
                new Vector2(44f, -110f), new Vector2(832f, 30f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);

            roomRoleButtons[EVARole.Holder] = CreateOculusTileButton(mpRoomPanel.transform,
                SpacewalkLocalization.T("Holder", "Pitäjä"),
                SpacewalkLocalization.T("Steady loose parts", "Pidä irtonaiset osat paikallaan"),
                OculusIconKind.Holder,
                new Vector2(44f, -152f), new Vector2(404f, 192f), () =>
                {
                    gameManager?.SetRole(EVARole.Holder);
                    RefreshRoleHighlights();
                }, out var holderSub);
            roomRoleSubLabels[EVARole.Holder] = holderSub;

            roomRoleButtons[EVARole.Wrench] = CreateOculusTileButton(mpRoomPanel.transform,
                SpacewalkLocalization.T("Wrench", "Kiristäjä"),
                SpacewalkLocalization.T("Twist head to tighten", "Kierrä päätä kiristääksesi"),
                OculusIconKind.Wrench,
                new Vector2(472f, -152f), new Vector2(404f, 192f), () =>
                {
                    gameManager?.SetRole(EVARole.Wrench);
                    RefreshRoleHighlights();
                }, out var wrenchSub);
            roomRoleSubLabels[EVARole.Wrench] = wrenchSub;

            roomStartBtn = CreatePrimaryButton(mpRoomPanel.transform, "Btn_RoomStart",
                SpacewalkLocalization.T("Waiting for 2 players", "Odotetaan 2 pelaajaa"),
                new Vector2(216f, -384f), new Vector2(488f, 102f), () =>
                {
                    if (gameManager != null && gameManager.IsMultiplayerRoomStartReady(out _))
                    {
                        gameManager.BeginLaunchSequence(true);
                    }
                }, out roomStartLabel);
            roomStartBtn.SetInteractable(false);

            mpRoomPanel.SetActive(false);
        }

        private void BuildReportPanel(Transform parent)
        {
            reportPanel = CreateSubPanel(parent, "ReportPanel");

            reportTitleLabel = CreateLabel(reportPanel.transform, "ReportTitle",
                SpacewalkLocalization.T("Mission Complete", "Tehtävä suoritettu"),
                new Vector2(44f, -52f), new Vector2(832f, 64f), 44, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            reportBodyLabel = CreateLabel(reportPanel.transform, "ReportBody", "",
                new Vector2(74f, -138f), new Vector2(772f, 92f), 24, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);

            reportStatsLabel = CreateLabel(reportPanel.transform, "ReportStats", "",
                new Vector2(44f, -252f), new Vector2(832f, 48f), 28, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            var backBtn = CreatePrimaryButton(reportPanel.transform, "Btn_ReportLobby",
                SpacewalkLocalization.T("Back to Lobby", "Takaisin aulaan"),
                new Vector2(236f, -368f), new Vector2(448f, 104f), () =>
                {
                    gameManager?.ReturnToLauncher();
                }, out _);
            backBtn.SetSelected(true);

            reportPanel.SetActive(false);
        }

        private void RefreshDiscoveredLobbies(bool forceRebuild)
        {
            if (lobbyListContainer == null || gameManager == null || gameManager.lanNetwork == null) return;

            var discovered = gameManager.lanNetwork.GetDiscoveredHosts();
            var localIps = LanSpacewalkNetwork.GetAllLocalIPv4s();

            // Filter out any local room entries so only remote lobbies appear
            var entries = new List<DiscoveredHostInfo>(discovered.Count);
            for (int i = 0; i < discovered.Count; i++)
            {
                if (!string.IsNullOrEmpty(discovered[i].ipAddress) && !localIps.Contains(discovered[i].ipAddress))
                {
                    entries.Add(discovered[i]);
                }
            }

            string sig = entries.Count == 0 ? "__EMPTY__" : "";
            for (int i = 0; i < entries.Count; i++)
                sig += $"{entries[i].hostName}|{entries[i].colorHex}|{entries[i].ipAddress};";

            if (!forceRebuild && sig == lastLobbySignature) return;
            lastLobbySignature = sig;

            for (int i = lobbyListContainer.childCount - 1; i >= 0; i--)
                Destroy(lobbyListContainer.GetChild(i).gameObject);

            if (entries.Count == 0)
            {
                Color placeholderCol = PixelFontFactory.OculusTileIdle;
                placeholderCol.a = 0.55f;
                GameObject emptyCard = CreateRoundedPanel(lobbyListContainer, "EmptyLobbiesPlaceholder", Vector2.zero, new Vector2(832f, 220f), placeholderCol);
                var ert = emptyCard.GetComponent<RectTransform>();
                ert.anchorMin = new Vector2(0f, 1f);
                ert.anchorMax = new Vector2(0f, 1f);
                ert.pivot = new Vector2(0f, 1f);
                ert.anchoredPosition = new Vector2(0f, -24f);

                CreateLabel(emptyCard.transform, "EmptyTitle", SpacewalkLocalization.T("No lobbies found", "Auloja ei löytynyt"),
                    new Vector2(32f, -58f), new Vector2(768f, 44f), 28, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);
                CreateLabel(emptyCard.transform, "EmptySub", SpacewalkLocalization.T("Create a lobby on another device over the same Wi-Fi", "Luo aula toisella laitteella samassa Wi-Fi-verkossa"),
                    new Vector2(32f, -112f), new Vector2(768f, 36f), 19, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);
                return;
            }

            int count = entries.Count;
            // List for up to 3 lobbies; automatically switch to a clean 2-column or 3-column Grid if there are too many!
            int cols = count <= 3 ? 1 : (count <= 6 ? 2 : 3);
            int rows = Mathf.CeilToInt((float)count / cols);
            const float gapX = 18f;
            const float gapY = 14f;
            float cellW = (832f - gapX * (cols - 1)) / cols;
            float cellH = Mathf.Clamp((352f - gapY * (rows - 1)) / Mathf.Max(rows, 1), 76f, 104f);

            for (int i = 0; i < count && i < 9; i++)
            {
                var info = entries[i];
                int col = i % cols;
                int row = i / cols;
                Vector2 pos = new Vector2(col * (cellW + gapX), -row * (cellH + gapY));
                Color badgeCol = SpacewalkDeviceIdentity.ParseColor(info.colorHex);

                CreateLobbyEntryButton(lobbyListContainer, info.hostName, info.ipAddress, badgeCol, pos, new Vector2(cellW, cellH), () =>
                {
                    roomEnteredFromJoinList = true;
                    gameManager.JoinLocalLan(info.ipAddress, info.port);
                    EnterRoomView(info.hostName, badgeCol);
                });
            }
        }

        private void RefreshRoleHighlights()
        {
            if (gameManager == null) return;
            foreach (var kv in soloRoleButtons)
                kv.Value?.SetSelected(kv.Key == gameManager.LocalRole);
            foreach (var kv in roomRoleButtons)
                kv.Value?.SetSelected(kv.Key == gameManager.LocalRole);
        }

        // --- Oculus UI Builders ---

        private static GameObject CreateSubPanel(Transform parent, string name)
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

        private static GameObject CreateRoundedPanel(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetPixelBoxSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static Image CreateCircleImage(Transform parent, string name, Vector2 topLeftCenter, float diameter, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = topLeftCenter;
            rt.sizeDelta = new Vector2(diameter, diameter);
            var img = go.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetCircleSprite();
            img.color = color;
            img.raycastTarget = false;
            return img;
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
            lbl.Configure(fontSize, color, align, 1.15f, bold);
            lbl.SetText(text);
            return lbl;
        }

        private static VRGazeButton CreateOculusTileButton(
            Transform parent,
            string title,
            string subtitle,
            OculusIconKind icon,
            Vector2 pos,
            Vector2 size,
            Action onClick)
        {
            return CreateOculusTileButton(parent, title, subtitle, icon, pos, size, onClick, out _);
        }

        private static VRGazeButton CreateOculusTileButton(
            Transform parent,
            string title,
            string subtitle,
            OculusIconKind icon,
            Vector2 pos,
            Vector2 size,
            Action onClick,
            out PixelLabel subtitleLabel)
        {
            GameObject go = new GameObject("Tile_" + title, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VRGazeButton));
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
            bool tallTile = size.y >= 150f;

            if (icon != OculusIconKind.None)
            {
                GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(go.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0f, 1f);
                irt.anchorMax = new Vector2(0f, 1f);
                irt.pivot = new Vector2(0f, 1f);
                if (tallTile)
                {
                    irt.anchoredPosition = new Vector2(28f, -24f);
                    irt.sizeDelta = new Vector2(44f, 44f);
                }
                else
                {
                    irt.anchoredPosition = new Vector2(28f, -(size.y - 40f) * 0.5f);
                    irt.sizeDelta = new Vector2(40f, 40f);
                }
                var iImg = iconGo.GetComponent<Image>();
                iImg.sprite = PixelFontFactory.GetOculusIcon(icon);
                iImg.color = PixelFontFactory.OculusTextPrimary;
                iImg.raycastTarget = false;
            }

            if (tallTile)
            {
                CreateLabel(go.transform, "Title", title,
                    new Vector2(28f, -94f), new Vector2(size.x - 56f, 44f), 32, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
                subtitleLabel = CreateLabel(go.transform, "Sub", subtitle,
                    new Vector2(28f, -140f), new Vector2(size.x - 56f, 32f), 20, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);
            }
            else if (hasSub)
            {
                CreateLabel(go.transform, "Title", title,
                    new Vector2(84f, -16f), new Vector2(size.x - 108f, 44f), 30, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
                subtitleLabel = CreateLabel(go.transform, "Sub", subtitle,
                    new Vector2(84f, -60f), new Vector2(size.x - 108f, 30f), 19, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);
            }
            else
            {
                CreateLabel(go.transform, "Title", title,
                    new Vector2(24f, 0f), new Vector2(size.x - 48f, size.y), 32, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);
                subtitleLabel = null;
            }

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 1.00f, false, 8f);
            return gazeBtn;
        }

        private static void CreateLanguageSegmentedSwitcher(Transform parent, Vector2 pos, Vector2 size)
        {
            // Recessed segmented switch track
            GameObject track = new GameObject("LangSegmentedSwitcher", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(parent, false);
            var trt = track.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = pos;
            trt.sizeDelta = size;

            var trackImg = track.GetComponent<Image>();
            trackImg.sprite = PixelFontFactory.GetSolidButtonSprite();
            trackImg.type = Image.Type.Sliced;
            trackImg.color = new Color(0.110f, 0.145f, 0.184f, 0.96f);
            trackImg.raycastTarget = false;

            const float pad = 4f;
            const float gap = 4f;
            float segW = (size.x - pad * 2f - gap) * 0.5f;
            float segH = size.y - pad * 2f;

            var enBtn = CreateLanguageSegmentButton(
                track.transform, "Btn_Lang_EN", false, "EN",
                new Vector2(pad, -pad), new Vector2(segW, segH),
                () => SpacewalkLocalization.SetLanguage(SpacewalkLanguage.English));

            var fiBtn = CreateLanguageSegmentButton(
                track.transform, "Btn_Lang_FI", true, "FI",
                new Vector2(pad + segW + gap, -pad), new Vector2(segW, segH),
                () => SpacewalkLocalization.SetLanguage(SpacewalkLanguage.Finnish));

            enBtn.SetSelected(!SpacewalkLocalization.IsFinnish);
            fiBtn.SetSelected(SpacewalkLocalization.IsFinnish);
        }

        private static VRGazeButton CreateLanguageSegmentButton(
            Transform parent,
            string name,
            bool finnish,
            string shortCode,
            Vector2 pos,
            Vector2 size,
            Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VRGazeButton));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Color segIdle = new Color(0.155f, 0.195f, 0.238f, 0.72f);
            var bg = go.GetComponent<Image>();
            bg.sprite = PixelFontFactory.GetSolidButtonSprite();
            bg.type = Image.Type.Sliced;
            bg.color = segIdle;

            // Left flag icon (30x20)
            GameObject flagGo = new GameObject("FlagIcon", typeof(RectTransform), typeof(Image));
            flagGo.transform.SetParent(go.transform, false);
            var frt = flagGo.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0f, 0.5f);
            frt.anchorMax = new Vector2(0f, 0.5f);
            frt.pivot = new Vector2(0f, 0.5f);
            frt.anchoredPosition = new Vector2(11f, 0f);
            frt.sizeDelta = new Vector2(30f, 20f);

            var flagImg = flagGo.GetComponent<Image>();
            flagImg.sprite = PixelFontFactory.GetLanguageFlagSprite(finnish);
            flagImg.color = Color.white;
            flagImg.preserveAspect = true;
            flagImg.raycastTarget = false;

            // Short EN / FI label right of flag
            CreateLabel(go.transform, "Code", shortCode,
                new Vector2(45f, 0f), new Vector2(size.x - 50f, size.y), 20, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 0.80f, false, 4f);
            gazeBtn.SetColors(segIdle, PixelFontFactory.OculusTileHover, PixelFontFactory.OculusTileActive);
            return gazeBtn;
        }

        private static VRGazeButton CreateLanguagePillButton(
            Transform parent,
            string name,
            string label,
            Vector2 pos,
            Vector2 size,
            Action onClick)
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
            bg.color = PixelFontFactory.OculusPillIdle;

            CreateLabel(go.transform, "Lbl", label,
                new Vector2(8f, 0f), new Vector2(size.x - 16f, size.y), 24, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 0.85f, false, 8f);
            return gazeBtn;
        }

        private static VRGazeButton CreateIconButton(
            Transform parent,
            string name,
            OculusIconKind icon,
            string label,
            Vector2 pos,
            Vector2 size,
            Action onClick)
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
            bg.color = PixelFontFactory.OculusPillIdle;

            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 0.5f);
            irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(16f, 0f);
            irt.sizeDelta = new Vector2(30f, 30f);
            var iImg = iconGo.GetComponent<Image>();
            iImg.sprite = PixelFontFactory.GetOculusIcon(icon);
            iImg.color = PixelFontFactory.OculusTextPrimary;
            iImg.raycastTarget = false;

            if (!string.IsNullOrEmpty(label))
            {
                var lbl = CreateLabel(go.transform, "Lbl", label,
                    new Vector2(54f, 0f), new Vector2(size.x - 62f, size.y), 20, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
                var txt = lbl.GetComponent<Text>();
                if (txt != null) txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 1.00f, false, 8f);
            return gazeBtn;
        }

        private static VRGazeButton CreatePrimaryButton(
            Transform parent,
            string name,
            string label,
            Vector2 pos,
            Vector2 size,
            Action onClick,
            out PixelLabel titleLabel)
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
            bg.color = PixelFontFactory.OculusTileActive;

            titleLabel = CreateLabel(go.transform, "Title", label,
                new Vector2(16f, 0f), new Vector2(size.x - 32f, size.y), 30, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 1.00f, false, 8f);
            return gazeBtn;
        }

        private static VRGazeButton CreateLobbyEntryButton(
            Transform parent,
            string botName,
            string ipAddress,
            Color badgeColor,
            Vector2 pos,
            Vector2 size,
            Action onClick)
        {
            GameObject go = new GameObject("Lobby_" + botName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VRGazeButton));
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
            // Subtle tint of the phone's color blended into Oculus dark slate
            Color tintedIdle = Color.Lerp(PixelFontFactory.OculusTileIdle, badgeColor, 0.22f);
            tintedIdle.a = 0.95f;
            Color tintedHover = Color.Lerp(PixelFontFactory.OculusTileHover, badgeColor, 0.34f);
            tintedHover.a = 0.98f;
            bg.color = tintedIdle;

            CreateCircleImage(go.transform, "BadgeDot", new Vector2(30f, -size.y * 0.5f), 26f, badgeColor);

            int titleSize = size.x < 300f ? 22 : 26;
            CreateLabel(go.transform, "BotName", botName,
                new Vector2(56f, -10f), new Vector2(size.x - 72f, size.y * 0.48f), titleSize, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);
            CreateLabel(go.transform, "IpAddr", ipAddress,
                new Vector2(56f, -(size.y * 0.52f)), new Vector2(size.x - 72f, size.y * 0.38f), 17, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            Image dwellFill = CreateDwellProgressBar(go.transform, size.x);
            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, dwellFill, onClick, 1.00f, false, 6f);
            gazeBtn.SetColors(tintedIdle, tintedHover, badgeColor);
            return gazeBtn;
        }

        private static Image CreateDwellProgressBar(Transform parent, float width)
        {
            // Stencil-free rounded left-to-right Oculus Blue dwell fill (reliable on both PC URP and Android Cardboard GLES3)
            GameObject fillGo = new GameObject("DwellFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(parent, false);
            fillGo.transform.SetAsFirstSibling(); // Render over button background, behind button icons & text
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = new Vector2(0f, 1f);
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var img = fillGo.GetComponent<Image>();
            img.sprite = PixelFontFactory.GetSolidButtonSprite();
            img.type = Image.Type.Sliced;
            img.color = new Color(0.106f, 0.455f, 0.894f, 0.78f);
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }
    }
}
