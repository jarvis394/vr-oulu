using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace Spacewalk
{
    /// <summary>
    /// Central controller for Spacewalk EVA: boots straight into the World-Space Oculus VR Lobby,
    /// coordinates auto-hosted LAN multiplayer rooms, Solo AI & Free Roam modes, Fade Snap teleportation,
    /// Left Hand control plane, 4 cooperative physics chores, and orbital debris waves.
    /// </summary>
    public class SpacewalkGameManager : MonoBehaviour
    {
        [Header("Core Systems")]
        public XRModeSwitcher xrSwitcher;
        public EVAHeadController headController;
        public EVAGazeInteractor gazeInteractor;
        public HandrailNavigator navigator;
        public LanSpacewalkNetwork lanNetwork;
        public AICrewmateController aiCrewmate;
        public DebrisStormManager debrisManager;
        public EVAAudioDirector audioDirector;

        [Header("UI")]
        public PixelLauncherUI launcherUI;
        public PixelVisorHUD visorHUD;
        public SpacecraftInfoBoardUI infoBoardUI;

        [Header("Spacecraft Lobby")]
        public GameObject spacecraftLobbyRoot;
        public Transform lobbyPlayerSlot;
        public GameObject freeRoamCardsRoot;

        [Header("Scene Actors")]
        public EVATaskBase[] evaTasks;
        public AstronautAvatar holderAvatar;
        public AstronautAvatar wrenchAvatar;
        public Transform earthSphereRoot;
        public Transform earthCloudsSphere;
        public Transform orbitalSunLight;

        public float OrbitalTimeScale { get; private set; } = 1f;

        private static readonly int CloudDrift = Shader.PropertyToID("_SpacewalkCloudDrift");
        private static readonly int AuroraActivity = Shader.PropertyToID("_SpacewalkAuroraActivity");
        private const float OrbitSeconds = 92f * 60f;
        private const float DaySeconds = 24f * 3600f;
        private double orbitTime;
        private float pendingOrbitDegrees, pendingSpinDegrees;
        private Quaternion initialEarth, initialSun, initialClouds;
        private Vector3 orbitAxis;
        private bool orbitInitialized;
        private Light orbitalSunLightComp;
        private bool lobbyShadowsDisabledApplied;

        private AstronautRigAnimator rigAnimator;
        private ISpacewalkNetwork activeNetwork;
        private SpacewalkStatePacket state;
        private EVAGameMode selectedMode = EVAGameMode.MissionSoloAI;
        private EVARole localRole = EVARole.Wrench;
        private EVAComfortMode selectedComfort = EVAComfortMode.FadeSnap;

        private readonly Dictionary<string, PlayerPosePacket> remotePeers = new Dictionary<string, PlayerPosePacket>();
        private readonly Dictionary<string, int> handledTwistSeq = new Dictionary<string, int>();
        private int lastLocalTwistSeq;
        private int lastClickSeq;
        private int lastStepSeq;
        private int lastTaskSeq;
        private int lastRecoilSeq;
        private int lastDebrisWave;
        private int lastWarnSec = -1;
        private int lastSessionSeed = -1;
        private int lastActiveTaskIndex = -1;
        private int lastBriefedSessionSeed = -1;
        private int lastBriefedTaskIndex = -1;
        private EVAPhase lastEffectsPhase = EVAPhase.Launcher;

        [Header("Scene Transition")]
        public float entryFadeInDuration = 5.0f;

        private static float? pendingEntryFadeInDuration;
        private static bool pendingEntryRecenter;

        public static void RequestEntryFadeIn(float durationSeconds, bool recenterView = false)
        {
            pendingEntryFadeInDuration = Mathf.Max(0f, durationSeconds);
            pendingEntryRecenter = recenterView;
        }

        private float netSendTimer;
        private float damageFlashAlpha;
        private float lobbyFadeAlpha = 1f;
        private float roomTwoPlayersTimer;
        private string activePlacardText = "";
        private float placardDisplayTimer;
        private Coroutine transitionCoroutine;
        private Coroutine autoTeleportCoroutine;
        private bool isReturningToCupolaFromMission;
        private bool isLaunchingFromCupola;

        // Open-space scenic vantage point above the ISS (zero objects within 10m in front of the VR Lobby)
        private static readonly Vector3 LobbyVantagePos = new Vector3(0f, 16.5f, -12.0f);
        private static readonly Quaternion LobbyVantageRot = Quaternion.Euler(4f, 0f, 0f);
        private const float AutoTeleportDelaySeconds = 2.5f;
        private const float MissionWinReturnDelaySeconds = 1.5f;
        private const float MissionLoseReturnDelaySeconds = 0.45f;

        public EVAGameMode SelectedMode => selectedMode;
        public EVARole LocalRole => localRole;
        public EVAComfortMode SelectedComfort => selectedComfort;
        public SpacewalkStatePacket CurrentState => state;
        public ISpacewalkNetwork ActiveNetwork => activeNetwork;

        public int ConnectedPlayerCount
        {
            get
            {
                if (activeNetwork == null || !activeNetwork.IsConnected) return 1;
                if (activeNetwork.IsHost) return 1 + activeNetwork.RemotePeerCount;
                return Mathf.Max(state.connectedPlayers, activeNetwork.RemotePeerCount > 0 ? 2 : 1);
            }
        }

        public EVARole PartnerRole
        {
            get
            {
                if (activeNetwork == null || !activeNetwork.IsConnected) return EVARole.None;
                if (activeNetwork.IsHost)
                {
                    foreach (var kv in remotePeers)
                    {
                        if (kv.Value.role != 0) return (EVARole)kv.Value.role;
                    }
                    return EVARole.None;
                }
                return (EVARole)state.hostRole;
            }
        }

        public EVATaskBase ActiveTask =>
            (evaTasks != null && state.activeTaskIndex >= 0 && state.activeTaskIndex < evaTasks.Length)
                ? evaTasks[state.activeTaskIndex]
                : null;

        public bool IsAuthoritative =>
            selectedMode == EVAGameMode.MissionSoloAI ||
            selectedMode == EVAGameMode.MissionLanHost ||
            selectedMode == EVAGameMode.FreelookTour ||
            (activeNetwork != null && activeNetwork.IsHost);

        private void Awake()
        {
            EVAInteractable.ActiveLocalRole = localRole;
            if (lanNetwork != null)
            {
                lanNetwork.OnStateReceived += HandleRemoteState;
                lanNetwork.OnPeerPoseReceived += HandleRemotePeerPose;
                lanNetwork.OnControlCommandReceived += HandleControlCommand;
            }
            if (gazeInteractor != null)
            {
                gazeInteractor.OnDwellOrTriggerActivated += HandleDwellOrTrigger;
            }
            if (visorHUD != null)
            {
                visorHUD.OnExitToLobbyRequested += ReturnToLauncher;
                visorHUD.OnTeleportAnchorRequested += HandleTeleportRequested;
            }
            if (xrSwitcher != null)
            {
                xrSwitcher.OnVrModeChanged += HandleVrModeChanged;
            }
        }

        private void Start()
        {
            rigAnimator = FindAnyObjectByType<AstronautRigAnimator>();
            selectedComfort = EVAComfortMode.FadeSnap;
            navigator?.SetComfortMode(selectedComfort);

            if (visorHUD != null && navigator != null)
            {
                visorHUD.ConfigureTeleportStations(navigator.Anchors, evaTasks);
            }

            ResetToLauncher();
            lanNetwork?.StartDiscovery();

            float initialFadeDur = pendingEntryFadeInDuration ?? entryFadeInDuration;
            bool shouldRecenterOnEntry = pendingEntryRecenter;
            pendingEntryFadeInDuration = null;
            pendingEntryRecenter = false;
            if (initialFadeDur > 0.01f)
            {
                lobbyFadeAlpha = 1f;
                visorHUD?.UpdateLobbyReticleAndFade(false, 0f, 1f);
                if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
                transitionCoroutine = StartCoroutine(EntryFadeInRoutine(initialFadeDur, shouldRecenterOnEntry));
            }
            else
            {
                if (shouldRecenterOnEntry)
                {
                    xrSwitcher?.RecenterView();
                }
                lobbyFadeAlpha = 0f;
                visorHUD?.UpdateLobbyReticleAndFade(false, 0f, 0f);
            }
        }

        private void OnDestroy()
        {
            if (gazeInteractor != null) gazeInteractor.OnDwellOrTriggerActivated -= HandleDwellOrTrigger;
            if (visorHUD != null)
            {
                visorHUD.OnExitToLobbyRequested -= ReturnToLauncher;
                visorHUD.OnTeleportAnchorRequested -= HandleTeleportRequested;
            }
            if (xrSwitcher != null)
            {
                xrSwitcher.OnVrModeChanged -= HandleVrModeChanged;
            }
        }

        private void HandleVrModeChanged(bool vrActive)
        {
            if (vrActive && (EVAPhase)state.phase == EVAPhase.Launcher)
            {
                launcherUI?.PositionLobbyInFrontOfPlayer();
            }
        }

        public void SetMode(EVAGameMode mode)
        {
            selectedMode = mode;
        }

        public void SetRole(EVARole role)
        {
            if (role == EVARole.None) return;

            if (activeNetwork != null && activeNetwork.IsConnected)
            {
                if (!IsAuthoritative)
                {
                    // Clients cannot select the role currently held by the Host
                    EVARole hostRole = (EVARole)state.hostRole;
                    if (hostRole != EVARole.None && role == hostRole)
                    {
                        return;
                    }
                    localRole = role;
                    return;
                }

                // Host can always switch roles; auto-swap connected partner to the complementary role immediately
                localRole = role;
                state.hostRole = (int)localRole;
                EVARole partnerComplementary = localRole == EVARole.Holder ? EVARole.Wrench : EVARole.Holder;
                if (remotePeers.Count > 0)
                {
                    var keys = new List<string>(remotePeers.Keys);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        PlayerPosePacket p = remotePeers[keys[i]];
                        p.role = (int)partnerComplementary;
                        remotePeers[keys[i]] = p;
                    }
                }
                activeNetwork.BroadcastState(state);
                return;
            }

            localRole = role;
        }

        public void SetComfort(EVAComfortMode comfort)
        {
            selectedComfort = comfort;
            navigator?.SetComfortMode(comfort);
        }

        public void HostLocalLan(string roomName)
        {
            HostLocalLan(roomName, SpacewalkDeviceIdentity.DeviceColorHex);
        }

        public void HostLocalLan(string roomName, string colorHex)
        {
            activeNetwork = lanNetwork;
            selectedMode = EVAGameMode.MissionLanHost;
            remotePeers.Clear();
            roomTwoPlayersTimer = 0f;
            lanNetwork?.StartHost(roomName, colorHex);
        }

        public void JoinLocalLan(string ip, int port)
        {
            activeNetwork = lanNetwork;
            selectedMode = EVAGameMode.MissionLanClient;
            remotePeers.Clear();
            roomTwoPlayersTimer = 0f;
            state.connectedPlayers = 1;
            state.roomReadyElapsed = 0f;
            lanNetwork?.JoinAddress(ip, port);
        }

        public void DisconnectNetwork()
        {
            lanNetwork?.Disconnect();
            activeNetwork = null;
            remotePeers.Clear();
            roomTwoPlayersTimer = 0f;
            state.connectedPlayers = 1;
            state.roomReadyElapsed = 0f;
            selectedMode = EVAGameMode.MissionSoloAI;
        }

        public bool IsMultiplayerRoomStartReady(out float secondsRemaining)
        {
            if (ConnectedPlayerCount < 2)
            {
                secondsRemaining = SpacewalkConstants.RoomStartDelaySeconds;
                return false;
            }

            float elapsed = IsAuthoritative ? roomTwoPlayersTimer : state.roomReadyElapsed;
            secondsRemaining = Mathf.Max(0f, SpacewalkConstants.RoomStartDelaySeconds - elapsed);
            return elapsed >= SpacewalkConstants.RoomStartDelaySeconds;
        }

        public void BeginLaunchSequence(bool enterCardboardVr)
        {
            bool launchingMission = selectedMode != EVAGameMode.FreelookTour;
            isLaunchingFromCupola = launchingMission;
            audioDirector?.StopTaskRadioBriefing();
            if (launchingMission)
            {
                audioDirector?.SetCupolaMusicActive(false);
            }
            if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
            transitionCoroutine = StartCoroutine(FadeTransitionRoutine(() => StartPlayNow(enterCardboardVr)));
        }

        public void ReturnToLauncher()
        {
            if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
            transitionCoroutine = StartCoroutine(FadeTransitionRoutine(() =>
            {
                activeNetwork?.SendControlCommand("LOBBY");
                DisconnectNetwork();
                ResetToLauncher();
            }));
        }

        private IEnumerator FadeTransitionRoutine(System.Action onMidpoint, float delayBeforeFade = 0f)
        {
            const float fadeDur = 0.40f;
            const float holdBlackDur = 0.20f;
            if (delayBeforeFade > 0f)
            {
                yield return new WaitForSeconds(delayBeforeFade);
            }

            float startAlpha = lobbyFadeAlpha;
            float t = 0f;
            while (t < fadeDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / fadeDur);
                float ease = u * u * (3f - 2f * u);
                lobbyFadeAlpha = Mathf.Lerp(startAlpha, 1f, ease);
                yield return null;
            }
            lobbyFadeAlpha = 1f;

            onMidpoint?.Invoke();

            if (holdBlackDur > 0f)
            {
                yield return new WaitForSeconds(holdBlackDur);
            }

            t = 0f;
            while (t < fadeDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / fadeDur);
                lobbyFadeAlpha = 1f - (u * u * (3f - 2f * u));
                yield return null;
            }
            lobbyFadeAlpha = 0f;
            transitionCoroutine = null;
        }

        private IEnumerator EntryFadeInRoutine(float durationSeconds, bool recenterView)
        {
            // Keep screen opaque black for 2 frames while scene meshes and 8K textures upload.
            lobbyFadeAlpha = 1f;
            yield return null;
            yield return null;

            if (recenterView)
            {
                xrSwitcher?.RecenterView();
            }

            float dur = Mathf.Max(0.01f, durationSeconds);
            float t = 0f;
            while (t < dur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float u = Mathf.Clamp01(t / dur);
                float ease = u * u * (3f - 2f * u);
                lobbyFadeAlpha = 1f - ease;
                yield return null;
            }
            lobbyFadeAlpha = 0f;
            transitionCoroutine = null;
        }

        private void BeginMissionEndTransition(bool won)
        {
            CancelAutoTeleport();
            audioDirector?.StopTaskRadioBriefing();
            lastBriefedTaskIndex = -1;
            isReturningToCupolaFromMission = true;
            SpacewalkStatePacket reportState = state;
            if (!won)
            {
                audioDirector?.PlayMissionLose();
            }

            if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
            float delay = won ? MissionWinReturnDelaySeconds : MissionLoseReturnDelaySeconds;
            transitionCoroutine = StartCoroutine(FadeTransitionRoutine(() =>
            {
                isReturningToCupolaFromMission = false;
                navigator?.CancelTransition();
                if (won)
                {
                    audioDirector?.PlayMissionWin();
                }
                visorHUD?.SetHudVisible(false);
                SetSpacesuitVisible(false);
                if (spacecraftLobbyRoot != null) spacecraftLobbyRoot.SetActive(true);
                if (freeRoamCardsRoot != null) freeRoamCardsRoot.SetActive(false);
                audioDirector?.SetCupolaMusicActive(true);
                PlacePlayerAtLobbyVantage();
                headController?.SetFacing(0f, 0f);
                infoBoardUI?.RecordMissionOutcome(in reportState, won);
                infoBoardUI?.ShowBoard();
                launcherUI?.ShowMissionReport(reportState, evaTasks);
            }, delay));
        }

        private void ResetToLauncher()
        {
            CancelAutoTeleport();
            audioDirector?.StopTaskRadioBriefing();
            lastBriefedSessionSeed = -1;
            lastBriefedTaskIndex = -1;
            isReturningToCupolaFromMission = false;
            isLaunchingFromCupola = false;
            navigator?.CancelTransition();
            state = CreateFreshState(EVAPhase.Launcher);
            lastEffectsPhase = EVAPhase.Launcher;
            remotePeers.Clear();
            handledTwistSeq.Clear();
            roomTwoPlayersTimer = 0f;
            lastLocalTwistSeq = gazeInteractor != null ? gazeInteractor.TwistSequence : 0;
            activePlacardText = "";
            placardDisplayTimer = 0f;

            navigator?.SetComfortMode(selectedComfort);
            PlacePlayerAtLobbyVantage();

            // Keep head look enabled inside the World-Space VR Lobby!
            headController?.SetLookInputEnabled(true);
            headController?.SetFacing(0f, 0f);
            SetSpacesuitVisible(false);
            audioDirector?.SetBreathingActive(false, 1f);
            audioDirector?.SetCupolaMusicActive(true);

            visorHUD?.SetHudVisible(false);
            if (spacecraftLobbyRoot != null) spacecraftLobbyRoot.SetActive(true);
            if (freeRoamCardsRoot != null) freeRoamCardsRoot.SetActive(false);
            launcherUI?.ShowLauncher();
            infoBoardUI?.ShowBoard();
        }

        private void PlacePlayerAtLobbyVantage()
        {
            Transform rig = headController != null ? headController.RigRoot : null;
            if (rig != null)
            {
                if (lobbyPlayerSlot != null)
                {
                    rig.position = lobbyPlayerSlot.position;
                    rig.rotation = lobbyPlayerSlot.rotation;
                }
                else
                {
                    rig.position = LobbyVantagePos;
                    rig.rotation = LobbyVantageRot;
                }
            }
        }

        private void SetSpacesuitVisible(bool visible)
        {
            if (rigAnimator != null && rigAnimator.suitBodyRoot != null)
            {
                rigAnimator.suitBodyRoot.gameObject.SetActive(visible);
            }
        }

        private void CancelAutoTeleport()
        {
            if (autoTeleportCoroutine != null)
            {
                StopCoroutine(autoTeleportCoroutine);
                autoTeleportCoroutine = null;
            }
        }

        private IEnumerator AutoTeleportAfterTaskRoutine(int targetAnchorIndex, float delaySeconds)
        {
            float elapsed = 0f;
            while (elapsed < delaySeconds)
            {
                if ((EVAPhase)state.phase != EVAPhase.Playing)
                {
                    autoTeleportCoroutine = null;
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            autoTeleportCoroutine = null;
            if ((EVAPhase)state.phase != EVAPhase.Playing || navigator == null) yield break;

            if (navigator.CurrentAnchorIndex != targetAnchorIndex)
            {
                var anc = navigator.GetAnchor(targetAnchorIndex);
                audioDirector?.PlayTetherZip();
                navigator.TravelToAnchor(targetAnchorIndex, localRole);
                if (anc != null) visorHUD?.ShowToast(SpacewalkLocalization.T($"Arrived at {anc.stationName}", $"Saavuttiin: {SpacewalkLocalization.StationShortTitle(anc.anchorIndex, anc.stationName)}"));
            }
        }

        private void StartPlayNow(bool enterVr)
        {
            CancelAutoTeleport();
            isReturningToCupolaFromMission = false;
            isLaunchingFromCupola = false;
            bool freelook = selectedMode == EVAGameMode.FreelookTour;
            audioDirector?.SetCupolaMusicActive(freelook);
            if (!freelook) SetOrbitalTimeScale(1f);

            // Ensure both players have complementary roles if they picked the same one in MP
            if (selectedMode == EVAGameMode.MissionLanHost && PartnerRole == localRole && PartnerRole != EVARole.None)
            {
                localRole = localRole == EVARole.Holder ? EVARole.Wrench : EVARole.Holder;
            }

            if (IsAuthoritative)
            {
                state = CreateFreshState(freelook ? EVAPhase.Freelook : EVAPhase.Playing);
                if (!freelook && evaTasks != null && evaTasks.Length > 0)
                {
                    evaTasks[0].ResetTask(ref state);
                }
                aiCrewmate?.ResetAI();
                handledTwistSeq.Clear();
            }
            else
            {
                activeNetwork?.SendControlCommand("START");
                if (state.phase == (int)EVAPhase.Launcher || state.phase == (int)EVAPhase.Countdown)
                {
                    state.phase = (int)(freelook ? EVAPhase.Freelook : EVAPhase.Playing);
                }
            }

            lastEffectsPhase = (EVAPhase)state.phase;
            lastLocalTwistSeq = gazeInteractor != null ? gazeInteractor.TwistSequence : 0;
            navigator?.SetComfortMode(selectedComfort);
            navigator?.SnapImmediate(0, localRole);
            headController?.SetLookInputEnabled(true);
            headController?.SetFacing(0f, -6f);
            SetSpacesuitVisible(true);
            rigAnimator?.SyncBodyYawToHead();

            if (spacecraftLobbyRoot != null) spacecraftLobbyRoot.SetActive(false);
            if (freeRoamCardsRoot != null) freeRoamCardsRoot.SetActive(freelook);
            launcherUI?.HideAll();
            infoBoardUI?.HideBoard();
            visorHUD?.SetHudVisible(true, freelook ? this : null);

            if (enterVr && xrSwitcher != null && !xrSwitcher.IsVrActive)
            {
                xrSwitcher.EnterVR();
            }
        }

        private SpacewalkStatePacket CreateFreshState(EVAPhase phase)
        {
            return new SpacewalkStatePacket
            {
                phase = (int)phase,
                sessionSeed = Random.Range(1000, 999999),
                missionTime = 0f,
                o2Seconds = SpacewalkConstants.DefaultO2Seconds,
                suitIntegrity = 100f,
                score = 0,
                activeTaskIndex = 0,
                completedMask = 0,
                taskStability = 0.25f,
                taskStep = 0,
                taskSubProgress = 0,
                debrisNextTime = 18f,
                debrisWarning = 0,
                debrisWaveCount = 0,
                debrisHitMask = 0,
                endReason = "",
                hostName = SpacewalkDeviceIdentity.DeviceName,
                hostColorHex = SpacewalkDeviceIdentity.DeviceColorHex,
                connectedPlayers = 1,
                roomReadyElapsed = 0f
            };
        }

        public void SetOrbitalTimeScale(float scale)
        {
            OrbitalTimeScale = Mathf.Clamp(scale, 0.25f, 64f);
        }

        public void SkipOrbitalTimeHours(float hours)
        {
            if (Mathf.Approximately(hours, 0f)) return;
            EnsureOrbitalSunLight();
            orbitTime += hours * 3600.0;
            // Skip complete revolutions without spinning the view through every pass.
            pendingOrbitDegrees += hours * 3600f % OrbitSeconds * (360f / OrbitSeconds);
            pendingSpinDegrees += hours * 15f;
        }

        private void EnsureOrbitalSunLight()
        {
            if (orbitalSunLight == null)
            {
                if (RenderSettings.sun != null)
                {
                    orbitalSunLight = RenderSettings.sun.transform;
                }
                else
                {
                    GameObject sunGo = GameObject.Find("OrbitalSun_MainLight");
                    if (sunGo != null) orbitalSunLight = sunGo.transform;
                }
            }
            if (orbitalSunLightComp == null && orbitalSunLight != null)
            {
                orbitalSunLightComp = orbitalSunLight.GetComponent<Light>();
            }
        }

        private void ApplyLobbyNoShadows()
        {
            if (lobbyShadowsDisabledApplied) return;
            lobbyShadowsDisabledApplied = true;

            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                l.shadows = LightShadows.None;
            }
        }

        private void SyncMainLightShadowsForLobby(bool inLobby)
        {
            if (orbitalSunLightComp == null) return;
            if (orbitalSunLightComp.shadows != LightShadows.None)
            {
                orbitalSunLightComp.shadows = LightShadows.None;
            }
        }

        private void AdvanceOrbit(float dt)
        {
            if (earthSphereRoot == null) return;
            if (!orbitInitialized)
            {
                initialEarth = earthSphereRoot.rotation;
                initialSun = orbitalSunLight != null ? orbitalSunLight.rotation : Quaternion.identity;
                initialClouds = earthCloudsSphere != null ? earthCloudsSphere.localRotation : Quaternion.identity;

                // In the station frame the orbit normal must be perpendicular to
                // the local vertical. Its angle to geographic north sets inclination.
                Vector3 pole = initialEarth * Vector3.up;
                Vector3 north = Vector3.ProjectOnPlane(pole, Vector3.up).normalized;
                Vector3 east = Vector3.Cross(Vector3.up, north);
                float heading = Mathf.Clamp01(Mathf.Cos(51.6f * Mathf.Deg2Rad) / Vector3.Dot(north, pole));
                orbitAxis = north * heading - east * Mathf.Sqrt(1f - heading * heading);
                orbitInitialized = true;
            }

            orbitTime += dt * OrbitalTimeScale;
            float remaining = Mathf.Exp(-dt * 6.5f);
            pendingOrbitDegrees *= remaining;
            pendingSpinDegrees *= remaining;
            float orbitAngle = (float)(orbitTime % OrbitSeconds) * (360f / OrbitSeconds);
            // The cloud deck drifts one revolution relative to Earth every 25 days.
            float spin = (float)(orbitTime % DaySeconds) * (360f / DaySeconds);
            float phase = Mathf.Repeat(orbitAngle - pendingOrbitDegrees, 360f);
            float rotation = spin - pendingSpinDegrees;

            // Both the planet and sunlight move through the same orbital frame.
            // Earth also spins eastward under the station (east is +Z at longitude 0).
            Quaternion frame = Quaternion.AngleAxis(phase, orbitAxis);
            earthSphereRoot.rotation = frame * initialEarth * Quaternion.AngleAxis(-rotation, Vector3.up);
            if (orbitalSunLight != null) orbitalSunLight.rotation = frame * initialSun;
            if (earthCloudsSphere != null)
            {
                float drift = (float)(orbitTime % (25f * DaySeconds)) * (360f / (25f * DaySeconds))
                    - pendingSpinDegrees / 25f;
                earthCloudsSphere.localRotation = initialClouds * Quaternion.AngleAxis(drift, Vector3.up);
                Shader.SetGlobalFloat(CloudDrift, drift / 360f);
            }

            // Brief activity on approach to each high-latitude pass. Local
            // illumination and the viewing angle determine what is visible.
            float pass = Mathf.Abs(Mathf.DeltaAngle(phase * 2f, 16f)) * .5f;
            Shader.SetGlobalFloat(AuroraActivity, Mathf.SmoothStep(1f, 0f, pass / 1.6f));
        }

        private void Update()
        {
            EVAInteractable.ActiveLocalRole = localRole;
            float dt = Mathf.Min(0.05f, Time.deltaTime);

            // Slowly rotate Earth, cloud shell, and orbital sunlight (scaled by lobby 1x/4x/16x & +12h skip)
            EnsureOrbitalSunLight();
            ApplyLobbyNoShadows();
            bool inLobby = spacecraftLobbyRoot != null && spacecraftLobbyRoot.activeInHierarchy;
            SyncMainLightShadowsForLobby(inLobby);
            AdvanceOrbit(dt);

            // Poll LAN discovery & multiplayer packets
            lanNetwork?.Poll();

            EVAPhase phase = (EVAPhase)state.phase;

#if UNITY_EDITOR
            // Quick keyboard return to VR Lobby for Unity Editor Play Mode testing only
            if ((phase == EVAPhase.Playing || phase == EVAPhase.Freelook) &&
                Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            {
                ReturnToLauncher();
                return;
            }
#endif

            // Track 2-player connected + 5-second ready timer while in Multiplayer Room
            if (phase == EVAPhase.Launcher && IsAuthoritative && activeNetwork != null && activeNetwork.IsConnected)
            {
                if (ConnectedPlayerCount >= 2)
                    roomTwoPlayersTimer += dt;
                else
                    roomTwoPlayersTimer = 0f;
            }
            else if (phase != EVAPhase.Launcher)
            {
                roomTwoPlayersTimer = 0f;
            }

            // Lock suit body yaw while hovering any Left Hand / Teleportation Menu button for generous Frugal VR comfort
            if (rigAnimator != null)
            {
                bool lockBody = phase == EVAPhase.Launcher ||
                                (gazeInteractor != null && gazeInteractor.IsHoveringHandUI) ||
                                (visorHUD != null && visorHUD.IsTeleportMenuOpen);
                rigAnimator.freezeBodyYaw = lockBody;
            }

            PlayerPosePacket localPose = CaptureLocalPose();

            if (phase == EVAPhase.Playing && IsAuthoritative)
            {
                SimulateMissionAuthoritative(dt, localPose);
            }
            else if (phase == EVAPhase.Freelook)
            {
                state.missionTime += dt;
            }

            // Network sync at ~18 Hz (active in both Lobby Room and EVA Play)
            netSendTimer += dt;
            if (activeNetwork != null && activeNetwork.IsConnected && netSendTimer >= 0.055f)
            {
                netSendTimer = 0f;
                if (IsAuthoritative)
                {
                    state.hostRole = (int)localRole;
                    state.hostAnchorIndex = localPose.anchorIndex;
                    state.hostYaw = localPose.yaw;
                    state.hostPitch = localPose.pitch;
                    state.hostRoll = localPose.roll;
                    state.hostIsHolding = localPose.isHolding;
                    state.hostIsAimingTool = localPose.isAimingTool;
                    state.hostIsCovered = localPose.isCovered;
                    state.hostName = SpacewalkDeviceIdentity.DeviceName;
                    state.hostColorHex = SpacewalkDeviceIdentity.DeviceColorHex;
                    state.connectedPlayers = ConnectedPlayerCount;
                    state.roomReadyElapsed = roomTwoPlayersTimer;
                    activeNetwork.BroadcastState(state);
                }
                else
                {
                    activeNetwork.SendPose(localPose);
                }
            }

            ApplySceneVisuals(dt, localPose);
            ProcessEffects();
            UpdateUiAndAudio(dt);
        }

        private PlayerPosePacket CaptureLocalPose()
        {
            int anchorIdx = navigator != null ? navigator.CurrentAnchorIndex : 0;
            bool holding = gazeInteractor != null && gazeInteractor.IsHoldingHandle;
            bool aiming = gazeInteractor != null && gazeInteractor.IsAimingTool;
            bool covered = gazeInteractor != null && gazeInteractor.IsCoveredByShield;

            return new PlayerPosePacket
            {
                role = (int)localRole,
                anchorIndex = anchorIdx,
                yaw = headController != null ? headController.HeadYaw : 0f,
                pitch = headController != null ? headController.HeadPitch : 0f,
                roll = headController != null ? headController.HeadRollDeg : 0f,
                isHolding = holding ? 1 : 0,
                isAimingTool = aiming ? 1 : 0,
                isCovered = covered ? 1 : 0,
                twistSeq = gazeInteractor != null ? gazeInteractor.TwistSequence : 0,
                twistDir = gazeInteractor != null ? gazeInteractor.LastTwistDirection : 0,
                targetId = gazeInteractor != null && gazeInteractor.CurrentTarget != null ? gazeInteractor.CurrentTarget.interactableId : ""
            };
        }

        private void SimulateMissionAuthoritative(float dt, PlayerPosePacket localPose)
        {
            state.missionTime += dt;
            state.o2Seconds = Mathf.Max(0f, state.o2Seconds - dt);

            EVATaskBase activeTask = ActiveTask;
            int taskAnchorIdx = activeTask != null ? activeTask.anchorIndex : 0;

            bool hasHolder = false;
            bool hasWrench = false;
            PlayerPosePacket holderPose = default;
            PlayerPosePacket wrenchPose = default;
            string holderKey = "local";
            string wrenchKey = "local";

            if (localRole == EVARole.Holder) { hasHolder = true; holderPose = localPose; holderKey = "local"; }
            else if (localRole == EVARole.Wrench) { hasWrench = true; wrenchPose = localPose; wrenchKey = "local"; }

            foreach (var kv in remotePeers)
            {
                EVARole pr = (EVARole)kv.Value.role;
                if (pr == EVARole.Holder && !hasHolder) { hasHolder = true; holderPose = kv.Value; holderKey = kv.Key; }
                else if (pr == EVARole.Wrench && !hasWrench) { hasWrench = true; wrenchPose = kv.Value; wrenchKey = kv.Key; }
            }

            EVARole aiRole = !hasHolder ? EVARole.Holder : (!hasWrench ? EVARole.Wrench : EVARole.None);
            state.aiRole = (int)aiRole;

            if (aiRole != EVARole.None && aiCrewmate != null)
            {
                // Keep the AI crewmate at the human player's current station so it never teleports
                // ahead to the next task before the local player arrives.
                int aiTargetAnchorIdx = localRole != EVARole.None ? localPose.anchorIndex : taskAnchorIdx;
                if (localRole == EVARole.None && remotePeers.Count > 0)
                {
                    foreach (var kv in remotePeers)
                    {
                        aiTargetAnchorIdx = kv.Value.anchorIndex;
                        break;
                    }
                }

                HandrailAnchor aiAnchor = navigator != null ? navigator.GetAnchor(aiTargetAnchorIdx) : null;
                Vector3 aiEye = aiAnchor != null ? aiAnchor.GetEyePosition(aiRole) : Vector3.zero;
                Quaternion aiBaseRot = aiAnchor != null ? aiAnchor.GetBaseFacingRotation(aiRole) : Quaternion.identity;
                Vector3 aiShield = aiAnchor != null ? aiAnchor.GetShieldPosition(aiRole) : Vector3.down;
                bool debrisImminent = state.missionTime > state.debrisNextTime - 1.6f;
                EVATaskBase aiTask = aiTargetAnchorIdx == taskAnchorIdx ? activeTask : null;

                PlayerPosePacket aiPose = aiCrewmate.EvaluateAI(
                    aiRole, dt, state.missionTime, aiTargetAnchorIdx, aiTask, aiEye, aiBaseRot, aiShield, debrisImminent, in state);

                state.aiAnchorIndex = aiPose.anchorIndex;
                state.aiYaw = aiPose.yaw;
                state.aiPitch = aiPose.pitch;
                state.aiRoll = aiPose.roll;
                state.aiIsHolding = aiPose.isHolding;
                state.aiIsAimingTool = aiPose.isAimingTool;
                state.aiIsCovered = aiPose.isCovered;

                if (aiRole == EVARole.Holder) { hasHolder = true; holderPose = aiPose; holderKey = "ai"; }
                else if (aiRole == EVARole.Wrench) { hasWrench = true; wrenchPose = aiPose; wrenchKey = "ai"; }
            }

            int holderTwistDir = 0;
            if (hasHolder)
            {
                int prevSeq = holderKey == "local"
                    ? lastLocalTwistSeq
                    : (handledTwistSeq.TryGetValue(holderKey, out int hs) ? hs : 0);

                if (holderPose.twistSeq != prevSeq)
                {
                    if (holderKey == "local") lastLocalTwistSeq = holderPose.twistSeq;
                    else handledTwistSeq[holderKey] = holderPose.twistSeq;
                    holderTwistDir = holderPose.twistDir;
                }
            }

            int wrenchTwistDir = 0;
            if (hasWrench)
            {
                int prevSeq = wrenchKey == "local"
                    ? lastLocalTwistSeq
                    : (handledTwistSeq.TryGetValue(wrenchKey, out int ws) ? ws : 0);

                if (wrenchPose.twistSeq != prevSeq)
                {
                    if (wrenchKey == "local") lastLocalTwistSeq = wrenchPose.twistSeq;
                    else handledTwistSeq[wrenchKey] = wrenchPose.twistSeq;
                    wrenchTwistDir = wrenchPose.twistDir;
                }
            }

            bool holderHoldingAtStation = hasHolder && holderPose.anchorIndex == taskAnchorIdx && holderPose.isHolding == 1;
            bool holderAimingAtStation = hasHolder && holderPose.anchorIndex == taskAnchorIdx && holderPose.isAimingTool == 1;
            bool wrenchAtStation = hasWrench && wrenchPose.anchorIndex == taskAnchorIdx && wrenchPose.isAimingTool == 1;

            if (activeTask != null)
            {
                TaskStepResult res = activeTask.SimulateAuthoritativeDual(
                    dt, ref state, holderHoldingAtStation, holderAimingAtStation, holderTwistDir, wrenchAtStation, wrenchTwistDir, true);

                state.score += res.pointsAwarded;

                if (res.taskCompleted)
                {
                    state.completedMask |= (1 << (int)activeTask.taskKind);
                    state.taskCompleteSeq++;

                    int nextIdx = state.activeTaskIndex + 1;
                    if (evaTasks != null && nextIdx < evaTasks.Length)
                    {
                        state.activeTaskIndex = nextIdx;
                        evaTasks[nextIdx].ResetTask(ref state);
                        // Give astronauts clean grace time during celebratory delay + auto-teleport
                        state.debrisNextTime = Mathf.Max(state.debrisNextTime, state.missionTime + 10f);
                        state.debrisWarning = 0;
                    }
                    else
                    {
                        state.phase = (int)EVAPhase.Win;
                        state.endReason = "secured";
                        state.debrisWarning = 0;
                        state.score += Mathf.RoundToInt(state.o2Seconds * 2f + state.suitIntegrity * 5f);
                        return;
                    }
                }
            }

            state.debrisWarning = state.missionTime >= state.debrisNextTime - SpacewalkConstants.DebrisWarnSeconds ? 1 : 0;

            if (state.missionTime >= state.debrisNextTime)
            {
                int hitMask = 0;
                if (hasHolder && holderPose.isCovered == 0)
                {
                    hitMask |= 1;
                    state.suitIntegrity = Mathf.Max(0f, state.suitIntegrity - 25f);
                    state.taskStability = Mathf.Max(0f, state.taskStability - 0.5f);
                }
                if (hasWrench && wrenchPose.isCovered == 0)
                {
                    hitMask |= 2;
                    state.suitIntegrity = Mathf.Max(0f, state.suitIntegrity - 25f);
                }

                if (hitMask == 0) state.score += 75;

                state.debrisWaveCount++;
                state.debrisHitMask = hitMask;
                state.debrisWarning = 0;

                float interval = activeTask != null && activeTask.taskKind == EVATaskKind.ThermalPatch
                    ? Random.Range(15f, 21f)
                    : Random.Range(22f, 30f);
                state.debrisNextTime = state.missionTime + interval;
            }

            if (state.suitIntegrity <= 0f)
            {
                state.phase = (int)EVAPhase.Lose;
                state.endReason = "suit";
                state.debrisWarning = 0;
            }
            else if (state.o2Seconds <= 0f)
            {
                state.phase = (int)EVAPhase.Lose;
                state.endReason = "o2";
                state.debrisWarning = 0;
            }
        }

        private void ApplySceneVisuals(float dt, PlayerPosePacket localPose)
        {
            EVAPhase phase = (EVAPhase)state.phase;
            bool playing = phase == EVAPhase.Playing;

            if (evaTasks != null)
            {
                for (int i = 0; i < evaTasks.Length; i++)
                {
                    if (evaTasks[i] == null) continue;
                    evaTasks[i].ApplyVisuals(in state, playing && i == state.activeTaskIndex);
                }
            }

            int highlightAnchor = (playing && ActiveTask != null) ? ActiveTask.anchorIndex : -1;
            navigator?.RefreshAnchorVisuals(highlightAnchor);

            UpdatePartnerAvatar(holderAvatar, EVARole.Holder, phase);
            UpdatePartnerAvatar(wrenchAvatar, EVARole.Wrench, phase);

            if (rigAnimator != null)
            {
                bool localHold = playing && localPose.isHolding == 1;
                bool localAim = playing && localPose.isAimingTool == 1;
                bool localCover = playing && localPose.isCovered == 1;
                EVAInteractable curInteract = gazeInteractor != null ? gazeInteractor.CurrentTarget : null;
                bool hasTgt = curInteract != null && (localHold || localAim);
                Vector3 tgtWorld = hasTgt ? curInteract.transform.position : Vector3.zero;
                bool twoHanded = ActiveTask != null && ActiveTask.taskKind == EVATaskKind.ThermalPatch;
                rigAnimator.SetInteractionState(localHold, localAim, localCover, twoHanded, hasTgt, tgtWorld);
            }

            if (placardDisplayTimer > 0f)
            {
                placardDisplayTimer -= dt;
                if (placardDisplayTimer <= 0f) activePlacardText = "";
            }
            damageFlashAlpha = Mathf.MoveTowards(damageFlashAlpha, 0f, dt * 1.4f);
        }

        private void UpdatePartnerAvatar(AstronautAvatar avatar, EVARole role, EVAPhase phase)
        {
            if (avatar == null) return;
            bool inCupolaOutcome = (phase == EVAPhase.Win || phase == EVAPhase.Lose) && !isReturningToCupolaFromMission;
            if (localRole == role || phase == EVAPhase.Launcher || phase == EVAPhase.Countdown || inCupolaOutcome)
            {
                avatar.Hide();
                return;
            }

            bool found = false;
            int anchorIdx = 0;
            float yaw = 0f, pitch = 0f, roll = 0f;
            bool partnerHolding = false;
            bool partnerAimingTool = false;
            bool partnerCovered = false;

            if (!IsAuthoritative && (EVARole)state.hostRole == role)
            {
                found = true;
                anchorIdx = state.hostAnchorIndex;
                yaw = state.hostYaw;
                pitch = state.hostPitch;
                roll = state.hostRoll;
                partnerHolding = state.hostIsHolding == 1;
                partnerAimingTool = state.hostIsAimingTool == 1;
                partnerCovered = state.hostIsCovered == 1;
            }

            if (!found)
            {
                foreach (var kv in remotePeers)
                {
                    if ((EVARole)kv.Value.role == role)
                    {
                        found = true;
                        anchorIdx = kv.Value.anchorIndex;
                        yaw = kv.Value.yaw;
                        pitch = kv.Value.pitch;
                        roll = kv.Value.roll;
                        partnerHolding = kv.Value.isHolding == 1;
                        partnerAimingTool = kv.Value.isAimingTool == 1;
                        partnerCovered = kv.Value.isCovered == 1;
                        break;
                    }
                }
            }

            if (!found && (EVARole)state.aiRole == role && (phase == EVAPhase.Playing || isReturningToCupolaFromMission))
            {
                found = true;
                anchorIdx = state.aiAnchorIndex;
                yaw = state.aiYaw;
                pitch = state.aiPitch;
                roll = state.aiRoll;
                partnerHolding = state.aiIsHolding == 1;
                partnerAimingTool = state.aiIsAimingTool == 1;
                partnerCovered = state.aiIsCovered == 1;
            }

            if (found && navigator != null)
            {
                HandrailAnchor anc = navigator.GetAnchor(anchorIdx);
                if (anc != null)
                {
                    bool activePlay = phase == EVAPhase.Playing || isReturningToCupolaFromMission;
                    avatar.SetPose(anc.GetEyePosition(role), anc.GetBaseFacingRotation(role), yaw, pitch, roll, activePlay);

                    EVATaskBase activeTask = ActiveTask;
                    bool atActiveTask = phase == EVAPhase.Playing && activeTask != null && anchorIdx == activeTask.anchorIndex;
                    bool hasTarget = atActiveTask && (partnerHolding || partnerAimingTool);
                    Vector3 targetWorld = Vector3.zero;
                    if (hasTarget)
                    {
                        targetWorld = role == EVARole.Holder
                            ? activeTask.GetHolderTargetWorldPosition()
                            : activeTask.GetToolTargetWorldPosition();
                    }
                    bool twoHandedHold = atActiveTask && activeTask.taskKind == EVATaskKind.ThermalPatch;
                    avatar.SetInteractionState(
                        atActiveTask && partnerHolding,
                        atActiveTask && partnerAimingTool,
                        activePlay && partnerCovered,
                        twoHandedHold,
                        hasTarget,
                        targetWorld);
                    return;
                }
            }

            avatar.Hide();
        }

        private float ComputeTaskProgressRatio(EVATaskKind kind, bool justCompleted)
        {
            if (justCompleted) return 1f;
            switch (kind)
            {
                case EVATaskKind.ThermalPatch:
                    return Mathf.Clamp01(state.taskSubProgress / (float)ThermalPatchTask.ClicksPerClamp);
                case EVATaskKind.SolarPanel:
                    return Mathf.Clamp01(state.taskStability);
                case EVATaskKind.CommsDish:
                    int dialPos = localRole == EVARole.Holder ? state.taskStep : state.taskSubProgress;
                    return Mathf.Clamp01((dialPos - CommsDishTask.MinPos) / (float)Mathf.Max(1, CommsDishTask.MaxPos - CommsDishTask.MinPos));
                case EVATaskKind.CoolantValve:
                    return Mathf.Clamp01(state.taskStep / (float)CoolantValveTask.RequiredTurns);
                default:
                    return 0f;
            }
        }

        private void ProcessEffects()
        {
            if (state.sessionSeed != lastSessionSeed)
            {
                lastSessionSeed = state.sessionSeed;
                lastActiveTaskIndex = state.activeTaskIndex;

            // Play Mission Control radio briefing right when the player arrives at each new EVA task
            if ((EVAPhase)state.phase == EVAPhase.Playing && ActiveTask != null)
            {
                bool needsBriefing = state.sessionSeed != lastBriefedSessionSeed || state.activeTaskIndex != lastBriefedTaskIndex;
                bool atTaskStation = navigator == null || (navigator.CurrentAnchorIndex == ActiveTask.anchorIndex && !navigator.IsTransitioning);
                if (needsBriefing && atTaskStation && lobbyFadeAlpha < 0.25f)
                {
                    lastBriefedSessionSeed = state.sessionSeed;
                    lastBriefedTaskIndex = state.activeTaskIndex;
                    audioDirector?.PlayTaskRadioBriefing(ActiveTask.taskKind, 0.25f);
                }
            }
                lastClickSeq = state.clickSeq;
                lastStepSeq = state.stepCompleteSeq;
                lastTaskSeq = state.taskCompleteSeq;
                lastRecoilSeq = state.recoilSeq;
                lastDebrisWave = state.debrisWaveCount;
                lastWarnSec = -1;
            }

            bool clickFired = state.clickSeq > lastClickSeq;
            bool stepFired = state.stepCompleteSeq > lastStepSeq;
            bool taskCompletedFired = state.taskCompleteSeq > lastTaskSeq;

            if (clickFired || stepFired || taskCompletedFired)
            {
                int eventTaskIndex = taskCompletedFired && lastActiveTaskIndex >= 0
                    ? lastActiveTaskIndex
                    : state.activeTaskIndex;
                EVATaskBase eventTask = (evaTasks != null && eventTaskIndex >= 0 && eventTaskIndex < evaTasks.Length)
                    ? evaTasks[eventTaskIndex]
                    : ActiveTask;
                EVATaskKind eventTaskKind = eventTask != null ? eventTask.taskKind : EVATaskKind.ThermalPatch;

                if (clickFired)
                {
                    lastClickSeq = state.clickSeq;
                    bool stepClipCarriesMechanicalSnap = stepFired && !taskCompletedFired &&
                        (eventTaskKind == EVATaskKind.ThermalPatch || eventTaskKind == EVATaskKind.SolarPanel);

                    if (!stepClipCarriesMechanicalSnap)
                    {
                        float progress01 = ComputeTaskProgressRatio(eventTaskKind, taskCompletedFired);
                        audioDirector?.PlayTaskProgress(eventTaskKind, progress01, taskCompletedFired ? 0.78f : 1f);
                    }
                }

                if (stepFired)
                {
                    lastStepSeq = state.stepCompleteSeq;
                    if (!taskCompletedFired)
                    {
                        audioDirector?.PlayTaskStepLock(eventTaskKind);
                    }
                }

                if (taskCompletedFired)
                {
                    lastTaskSeq = state.taskCompleteSeq;
                    audioDirector?.StopTaskRadioBriefing();
                    audioDirector?.PlayTaskComplete(clickFired ? 0.08f : 0f);

                    if ((EVAPhase)state.phase == EVAPhase.Playing && ActiveTask != null)
                    {
                        var nextAnc = navigator != null ? navigator.GetAnchor(ActiveTask.anchorIndex) : null;
                        string dest = nextAnc != null ? nextAnc.stationName : "next station";
                        visorHUD?.ShowToast(SpacewalkLocalization.T($"Task complete! Moving to {dest}", $"Tehtävä valmis! Siirrytään: {SpacewalkLocalization.TranslateRuntimeText(dest)}"));
                        CancelAutoTeleport();
                        autoTeleportCoroutine = StartCoroutine(AutoTeleportAfterTaskRoutine(ActiveTask.anchorIndex, AutoTeleportDelaySeconds));
                    }
                    else
                    {
                        visorHUD?.ShowToast(SpacewalkLocalization.T("All tasks complete!", "Kaikki tehtävät suoritettu!"));
                    }
                }
            }

            lastActiveTaskIndex = state.activeTaskIndex;

            // Play Mission Control radio briefing right when the player arrives at each new EVA task
            if ((EVAPhase)state.phase == EVAPhase.Playing && ActiveTask != null)
            {
                bool needsBriefing = state.sessionSeed != lastBriefedSessionSeed || state.activeTaskIndex != lastBriefedTaskIndex;
                bool atTaskStation = navigator == null || (navigator.CurrentAnchorIndex == ActiveTask.anchorIndex && !navigator.IsTransitioning);
                if (needsBriefing && atTaskStation && lobbyFadeAlpha < 0.25f)
                {
                    lastBriefedSessionSeed = state.sessionSeed;
                    lastBriefedTaskIndex = state.activeTaskIndex;
                    audioDirector?.PlayTaskRadioBriefing(ActiveTask.taskKind, 0.25f);
                }
            }

            if (state.recoilSeq > lastRecoilSeq)
            {
                audioDirector?.PlayRecoilHiss();
                headController?.TriggerShake(0.45f);
                visorHUD?.ShowToast(SpacewalkLocalization.T("Wait for your partner to brace", "Odota, että parisi tukee osaa"));
                lastRecoilSeq = state.recoilSeq;
            }

            if (state.debrisWaveCount > lastDebrisWave)
            {
                lastDebrisWave = state.debrisWaveCount;
                HandrailAnchor anc = navigator != null ? navigator.GetAnchor(navigator.CurrentAnchorIndex) : null;
                if (debrisManager != null && anc != null)
                {
                    debrisManager.SpawnWaveNear(anc.transform.position, anc.transform.right, anc.transform.forward);
                }

                int myBit = localRole == EVARole.Holder ? 1 : (localRole == EVARole.Wrench ? 2 : 0);
                bool iWasHit = myBit != 0 && (state.debrisHitMask & myBit) != 0;
                audioDirector?.PlayDebrisWave(iWasHit);

                if (iWasHit)
                {
                    damageFlashAlpha = 0.72f;
                    headController?.TriggerShake(1f);
                    visorHUD?.ShowToast(SpacewalkLocalization.T("Suit hit! Look down at shield", "Osuma pukuun! Katso alas kilpeesi"));
                }
                else if (myBit != 0)
                {
                    visorHUD?.ShowToast(SpacewalkLocalization.T("Shielded +75 pts", "Suojattu +75 pist."));
                }
            }

            EVAPhase phase = (EVAPhase)state.phase;
            if (phase == EVAPhase.Playing && state.debrisWarning == 1)
            {
                int warnSec = Mathf.Max(0, Mathf.CeilToInt(state.debrisNextTime - state.missionTime));
                if (warnSec != lastWarnSec)
                {
                    lastWarnSec = warnSec;
                    audioDirector?.PlayWarningBeep(warnSec);
                }
            }
            else
            {
                lastWarnSec = -1;
            }

            if (phase != lastEffectsPhase)
            {
                if (phase == EVAPhase.Win)
                {
                    BeginMissionEndTransition(true);
                }
                else if (phase == EVAPhase.Lose)
                {
                    BeginMissionEndTransition(false);
                }
                lastEffectsPhase = phase;
            }
        }

        private void UpdateUiAndAudio(float dt)
        {
            EVAPhase phase = (EVAPhase)state.phase;
            bool inSpace = phase == EVAPhase.Playing || phase == EVAPhase.Freelook || isReturningToCupolaFromMission;
            bool inCupola = !inSpace && !isLaunchingFromCupola && (spacecraftLobbyRoot == null || spacecraftLobbyRoot.activeInHierarchy);
            bool playSpaceMusic = inCupola || phase == EVAPhase.Freelook;
            audioDirector?.SetBreathingActive(inSpace, state.o2Seconds / SpacewalkConstants.DefaultO2Seconds);
            audioDirector?.SetCupolaMusicActive(playSpaceMusic);

            float combinedFade = Mathf.Max(lobbyFadeAlpha, navigator != null ? navigator.ScreenFadeAlpha : 0f);
            bool hoveringBtn = gazeInteractor != null && gazeInteractor.IsHoveringVRButton;
            float dwellProg = gazeInteractor != null ? gazeInteractor.DwellProgress : 0f;

            if (!inSpace)
            {
                visorHUD?.UpdateLobbyReticleAndFade(hoveringBtn, dwellProg, combinedFade);
                return;
            }

            if (visorHUD == null) return;

            string objective = "";
            string taskTitle = phase == EVAPhase.Freelook
                ? SpacewalkLocalization.T("Free Roam", "Vapaa lento")
                : (ActiveTask != null ? SpacewalkLocalization.TranslateRuntimeText(ActiveTask.displayTitle) : "EVA");
            string progressBadge = phase == EVAPhase.Freelook
                ? SpacewalkLocalization.T("Free", "Vapaa")
                : (ActiveTask != null ? ActiveTask.GetProgressBadge(in state) : "");
            string gaugeLabel = ActiveTask != null ? ActiveTask.GetGaugeLabel() : SpacewalkLocalization.T("Stability", "Vakaus");

            if (phase == EVAPhase.Freelook)
            {
                objective = !string.IsNullOrEmpty(activePlacardText)
                    ? SpacewalkLocalization.TranslateRuntimeText(activePlacardText)
                    : SpacewalkLocalization.T("Use Left Hand Teleport to move around the ISS", "Käytä vasemman käden pikasiirtymää liikkuaksesi ISS:llä");
            }
            else if (state.debrisWarning == 1)
            {
                objective = SpacewalkLocalization.T("Debris incoming! Look down at your gold shield", "Avaruusromua tulossa! Katso alas kultaiseen kilpeesi");
            }
            else if (ActiveTask != null)
            {
                if (navigator != null && navigator.CurrentAnchorIndex != ActiveTask.anchorIndex)
                {
                    var targetAnc = navigator.GetAnchor(ActiveTask.anchorIndex);
                    string ancName = targetAnc != null ? targetAnc.stationName : "next station";
                    objective = $"Teleport to {ancName}";
                }
                else if (localRole == EVARole.Holder) objective = ActiveTask.GetHolderObjective(in state);
                else objective = ActiveTask.GetWrenchObjective(in state);
            }

            int currentAnchor = navigator != null ? navigator.CurrentAnchorIndex : 0;
            int activeTaskAnchor = ActiveTask != null ? ActiveTask.anchorIndex : -1;

            visorHUD.UpdateTelemetry(
                in state,
                localRole,
                taskTitle,
                objective,
                progressBadge,
                gaugeLabel,
                gazeInteractor != null ? gazeInteractor.CurrentTarget : null,
                hoveringBtn,
                gazeInteractor != null ? gazeInteractor.DwellProgress : 0f,
                navigator != null ? navigator.ComfortTunnelAlpha : 0f,
                combinedFade,
                damageFlashAlpha,
                currentAnchor,
                activeTaskAnchor);
        }

        private void HandleTeleportRequested(int anchorIndex)
        {
            EVAPhase phase = (EVAPhase)state.phase;
            if (phase != EVAPhase.Playing && phase != EVAPhase.Freelook) return;
            if (navigator == null) return;

            var anc = navigator.GetAnchor(anchorIndex);
            if (anc == null) return;

            audioDirector?.PlayTetherZip();
            navigator.TravelToAnchor(anchorIndex, localRole);
            visorHUD?.ShowToast(SpacewalkLocalization.T($"Moved to {anc.stationName}", $"Siirryttiin: {SpacewalkLocalization.StationShortTitle(anc.anchorIndex, anc.stationName)}"));
        }

        private void HandleDwellOrTrigger(EVAInteractable target)
        {
            if (target == null) return;
            EVAPhase phase = (EVAPhase)state.phase;
            if (phase != EVAPhase.Playing && phase != EVAPhase.Freelook) return;

            if (target.interactKind == EVAInteractKind.HandrailAnchor)
            {
                var anc = target.GetComponentInParent<HandrailAnchor>();
                if (anc != null) HandleTeleportRequested(anc.anchorIndex);
            }
            else if (target.interactKind == EVAInteractKind.SciencePlacard)
            {
                audioDirector?.PlayStepLock();
                activePlacardText = target.scienceInfoText;
                placardDisplayTimer = 9f;
                visorHUD?.ShowToast(SpacewalkLocalization.TranslateRuntimeText(target.promptLabel));
            }
        }

        private void HandleRemoteState(SpacewalkStatePacket incoming)
        {
            EVAPhase prevPhase = (EVAPhase)state.phase;
            EVAPhase nextPhase = (EVAPhase)incoming.phase;
            state = incoming;

            // Keep Client on the complementary role whenever Host selects or switches their role
            if (!IsAuthoritative && state.hostRole != 0 && (EVARole)state.hostRole == localRole)
            {
                localRole = localRole == EVARole.Holder ? EVARole.Wrench : EVARole.Holder;
            }

            // Client auto-launches into EVA when Host starts the room!
            if (!IsAuthoritative && prevPhase == EVAPhase.Launcher && (nextPhase == EVAPhase.Playing || nextPhase == EVAPhase.Freelook))
            {
                StartPlayNow(true);
            }
            else if (!IsAuthoritative && prevPhase != EVAPhase.Launcher && nextPhase == EVAPhase.Launcher)
            {
                if (transitionCoroutine != null)
                {
                    StopCoroutine(transitionCoroutine);
                    transitionCoroutine = null;
                }
                lobbyFadeAlpha = 0f;
                ResetToLauncher();
            }
        }

        private void HandleRemotePeerPose(string peerKey, PlayerPosePacket pose)
        {
            // Enforce complementary role on Host so a stale in-flight packet never shows duplicate roles
            if (IsAuthoritative && pose.role == (int)localRole && localRole != EVARole.None)
            {
                pose.role = (int)(localRole == EVARole.Holder ? EVARole.Wrench : EVARole.Holder);
            }
            remotePeers[peerKey] = pose;
        }

        private void HandleControlCommand(string cmd)
        {
            if (!IsAuthoritative) return;
            if (cmd == "START" && (EVAPhase)state.phase != EVAPhase.Playing)
            {
                BeginLaunchSequence(true);
            }
            else if (cmd == "LOBBY")
            {
                ReturnToLauncher();
            }
        }
    }
}
