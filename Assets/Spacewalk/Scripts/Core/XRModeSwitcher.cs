using System;
using UnityEngine;
#if !UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Google.XR.Cardboard;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Management;
#endif

namespace Spacewalk
{
    /// <summary>
    /// Enforces Cardboard Stereo VR in production builds (no flat/desktop mode in production).
    /// When pressing Play inside the Unity Editor, runs in Desktop Preview mode without requiring an Android XR loader.
    /// </summary>
    public class XRModeSwitcher : MonoBehaviour
    {
#if !UNITY_EDITOR
        private static readonly List<XRDisplaySubsystem> DisplaySubsystems = new List<XRDisplaySubsystem>();
        private Coroutine startVrCoroutine;
        private bool hasCardboardTriggerInteract;
#endif

        /// <summary>
        /// True only when running inside the Unity Editor (Play Mode desktop preview).
        /// Always false in production builds.
        /// </summary>
        public bool IsEditorDesktopMode
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public bool IsVrActive
        {
            get
            {
#if UNITY_EDITOR
                return false;
#else
                return IsLoaderInitialized() && IsDisplaySubsystemRunning();
#endif
            }
        }

        public event Action<bool> OnVrModeChanged;

        private void Awake()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            ConfigureHighRefreshRate();
#if !UNITY_EDITOR
            Screen.brightness = 1.0f;
            if (Screen.orientation != ScreenOrientation.LandscapeLeft &&
                Screen.orientation != ScreenOrientation.LandscapeRight)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }
            ConfigureMainCameraForCardboardStereo();
#endif
        }

        private void Start()
        {
#if UNITY_EDITOR
            OnVrModeChanged?.Invoke(false);
#else
            hasCardboardTriggerInteract = FindAnyObjectByType<TriggerInteract>() != null;
            EnterVR();
#endif
        }

        private void Update()
        {
#if !UNITY_EDITOR
            if (!IsLoaderInitialized()) return;

            if (Api.IsCloseButtonPressed)
            {
                Application.Quit();
                return;
            }

            if (Api.IsGearButtonPressed)
            {
                Api.ScanDeviceParams();
            }

            // Recentering is handled by CardboardInteract's GlobalTriggerHold when TriggerInteract is present.
            if (!hasCardboardTriggerInteract && Api.IsTriggerHeldPressed)
            {
                Api.Recenter();
            }

            if (Api.HasNewDeviceParams())
            {
                Api.ReloadDeviceParams();
            }

            Api.UpdateScreenParams();
#endif
        }

#if !UNITY_EDITOR
        private void OnApplicationPause(bool paused)
        {
            if (!paused && IsLoaderInitialized())
            {
                RefreshCardboardParams();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && IsLoaderInitialized())
            {
                RefreshCardboardParams();
            }
        }
#endif

        public void EnterVR()
        {
#if UNITY_EDITOR
            // Unity Editor Play Mode stays in Desktop Preview mode.
            OnVrModeChanged?.Invoke(false);
#else
            if (startVrCoroutine != null)
            {
                return;
            }
            startVrCoroutine = StartCoroutine(EnsureCardboardVrActiveRoutine());
#endif
        }

        public void RecenterView()
        {
#if !UNITY_EDITOR
            if (IsLoaderInitialized())
            {
                Api.Recenter();
            }
#endif
        }

        public void ScanCardboardQR()
        {
#if !UNITY_EDITOR
            if (IsLoaderInitialized())
            {
                Api.ScanDeviceParams();
            }
#else
            Debug.Log("[Spacewalk] Cardboard QR scan is available on Android devices.");
#endif
        }

        private static void ConfigureHighRefreshRate()
        {
            QualitySettings.vSyncCount = 0;

            double maxHz = Screen.currentResolution.refreshRateRatio.value;
            var resolutions = Screen.resolutions;
            for (int i = 0; i < resolutions.Length; i++)
            {
                double hz = resolutions[i].refreshRateRatio.value;
                if (hz > maxHz) maxHz = hz;
            }

            Application.targetFrameRate = Mathf.Max(120, Mathf.RoundToInt((float)maxHz));
        }

#if !UNITY_EDITOR
        private IEnumerator EnsureCardboardVrActiveRoutine()
        {
            float waitElapsed = 0f;
            while ((XRGeneralSettings.Instance == null || XRGeneralSettings.Instance.Manager == null) && waitElapsed < 3f)
            {
                waitElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            var settings = XRGeneralSettings.Instance;
            if (settings == null || settings.Manager == null)
            {
                Debug.LogError("[XRModeSwitcher] XRGeneralSettings.Instance is missing! Enable Cardboard XR Plugin in Project Settings > XR Plug-in Management > Android.");
                startVrCoroutine = null;
                OnVrModeChanged?.Invoke(false);
                yield break;
            }

            var manager = settings.Manager;
            if (!manager.isInitializationComplete || manager.activeLoader == null)
            {
                yield return manager.InitializeLoader();
            }

            if (manager.activeLoader == null)
            {
                Debug.LogError("[XRModeSwitcher] Failed to initialize Cardboard XR loader.");
                startVrCoroutine = null;
                OnVrModeChanged?.Invoke(false);
                yield break;
            }

            if (!IsDisplaySubsystemRunning())
            {
                manager.StartSubsystems();
            }

            // Wait one frame for the Cardboard display surface and safe area to settle.
            yield return null;

            Api.UpdateScreenParams();

            if (!Api.HasDeviceParams())
            {
                Api.ScanDeviceParams();
            }
            else if (Api.HasNewDeviceParams())
            {
                Api.ReloadDeviceParams();
            }

            startVrCoroutine = null;
            OnVrModeChanged?.Invoke(IsVrActive);
        }

        private static void ConfigureMainCameraForCardboardStereo()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            // Match HelloCardboard.unity: disable HDR & FXAA on Android OpenGLES3 URP so Cardboard's
            // stereo distortion blit never conflicts with intermediate post-processing render targets.
            cam.allowHDR = false;
            var urpCam = cam.GetComponent<UniversalAdditionalCameraData>();
            if (urpCam != null)
            {
                urpCam.antialiasing = AntialiasingMode.None;
                urpCam.renderPostProcessing = false;
                urpCam.allowXRRendering = true;
            }
        }

        private static void RefreshCardboardParams()
        {
            ConfigureHighRefreshRate();
            if (Api.HasNewDeviceParams())
            {
                Api.ReloadDeviceParams();
            }
            Api.UpdateScreenParams();
        }

        private static bool IsLoaderInitialized()
        {
            var settings = XRGeneralSettings.Instance;
            return settings != null &&
                   settings.Manager != null &&
                   settings.Manager.isInitializationComplete &&
                   settings.Manager.activeLoader != null;
        }

        private static bool IsDisplaySubsystemRunning()
        {
            DisplaySubsystems.Clear();
            SubsystemManager.GetSubsystems(DisplaySubsystems);
            for (int i = 0; i < DisplaySubsystems.Count; i++)
            {
                if (DisplaySubsystems[i] != null && DisplaySubsystems[i].running)
                {
                    return true;
                }
            }
            return false;
        }
#endif
    }
}
