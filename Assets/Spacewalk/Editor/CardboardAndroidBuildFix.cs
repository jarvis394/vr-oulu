#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
#if UNITY_ANDROID
using UnityEditor.Android;
#endif

namespace Spacewalk.Editor
{
    /// <summary>
    /// Guarantees Android Cardboard VR builds and Spacewalk scenes always have:
    /// 1. XRGeneralSettings with Cardboard XRLoader enabled and Initialize XR on Startup = true.
    /// 2. UnitySubsystems/GfxPluginCardboard/UnitySubsystemsManifest.json in unityLibrary assets
    ///    (works around Unity 6 / Bee omitting the subsystem manifest with com.vrsystems.cardboard-calibration).
    /// 3. Main Camera configured per the Oulu Cardboard tutorial: TrackedPoseDriver, Cardboard-safe URP
    ///    camera settings (HDR off, FXAA off, XR rendering on), and CardboardInteract/Interactor.prefab
    ///    parented directly under Main Camera at local (0, 0, 0).
    /// </summary>
    public sealed class CardboardAndroidBuildFix : IPreprocessBuildWithReport, IProcessSceneWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        public const string InteractorPrefabPath = "Assets/CardboardInteract/Interactor.prefab";
        private const string AppIconAssetPath = "Assets/Spacewalk/Textures/AppIcon.png";

        private const string FallbackSubsystemManifestJson =
@"{
	""name"": ""Cardboard"",
	""version"": ""1.32.0"",
	""libraryName"": ""GfxPluginCardboard"",
	""displays"": [
		{
			""id"": ""CardboardDisplay""
		}
	],
	""inputs"": [
		{
			""id"": ""CardboardInput""
		}
	]
}";

        public int callbackOrder => 100;

        public static void ApplyToOpenSceneMenu()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid()) return;

            bool changed = EnsureSpacewalkCardboardRig(active, isBuild: false, savePrefabInstance: true);
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(active);
                Debug.Log("[CardboardAndroidBuildFix] Applied TrackedPoseDriver, Cardboard camera settings, and Interactor.prefab to " + active.name);
            }
            else
            {
                Debug.Log("[CardboardAndroidBuildFix] Scene already configured (or not a Spacewalk scene): " + active.name);
            }
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            // Runs automatically both when pressing Play in Unity (report == null)
            // and when building an APK (report != null), without dirtying the saved scene.
            EnsureSpacewalkCardboardRig(scene, isBuild: report != null, savePrefabInstance: false);
        }

        public static bool EnsureSpacewalkCardboardRig(Scene scene, bool isBuild, bool savePrefabInstance)
        {
            EVAHeadController headCtrl = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                headCtrl = root.GetComponentInChildren<EVAHeadController>(true);
                if (headCtrl != null) break;
            }

            // Only touch Spacewalk scenes (never alter HelloCardboard or DPI Ruler scenes).
            if (headCtrl == null) return false;

            Transform headCamTransform = headCtrl.HeadTransform;
            if (headCamTransform == null)
            {
                var mainCam = Camera.main;
                if (mainCam != null) headCamTransform = mainCam.transform;
            }
            if (headCamTransform == null) return false;

            bool modified = false;

            // 1. Cardboard-safe URP camera settings (matches working HelloCardboard.unity)
            var cam = headCamTransform.GetComponent<Camera>();
            if (cam != null && (isBuild || savePrefabInstance))
            {
                if (cam.allowHDR)
                {
                    cam.allowHDR = false;
                    modified = true;
                }
            }

            var urpCam = headCamTransform.GetComponent<UniversalAdditionalCameraData>();
            if (urpCam != null)
            {
                if (!urpCam.allowXRRendering)
                {
                    urpCam.allowXRRendering = true;
                    modified = true;
                }
                if ((isBuild || savePrefabInstance) && urpCam.antialiasing != AntialiasingMode.None)
                {
                    urpCam.antialiasing = AntialiasingMode.None;
                    urpCam.renderPostProcessing = false;
                    modified = true;
                }
            }

            // 2. Ensure TrackedPoseDriver is on Main Camera
            var tpd = headCamTransform.GetComponent<TrackedPoseDriver>();
            if (tpd == null)
            {
                tpd = headCamTransform.gameObject.AddComponent<TrackedPoseDriver>();
                tpd.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
                tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
                tpd.ignoreTrackingState = true;
                tpd.rotationInput = new InputActionProperty(new InputAction(
                    "Rotation Input",
                    InputActionType.Value,
                    "<XRHMD>/centerEyeRotation",
                    expectedControlType: "Quaternion"));
                tpd.positionInput = new InputActionProperty(new InputAction(
                    "Position Input",
                    InputActionType.Value,
                    "<XRHMD>/centerEyePosition",
                    expectedControlType: "Vector3"));
                modified = true;
            }

            // In builds, TrackedPoseDriver must be enabled; in Editor Play Mode, EVAHeadController disables it for desktop preview.
            if (isBuild && !tpd.enabled)
            {
                tpd.enabled = true;
                modified = true;
            }

            // 3. Ensure CardboardInteract/Interactor.prefab is child of Main Camera at exact local (0, 0, 0)
            //    scaled to 0.45 so its z=2.0m reticles sit at z=0.90m (matching MinimalReticleCanvas) at identical angular size.
            var existingInteractor = headCamTransform.GetComponentInChildren<CameraInteract>(true);
            if (existingInteractor == null)
            {
                GameObject interactorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InteractorPrefabPath);
                if (interactorPrefab != null)
                {
                    GameObject instance = savePrefabInstance
                        ? (GameObject)PrefabUtility.InstantiatePrefab(interactorPrefab, headCamTransform)
                        : Object.Instantiate(interactorPrefab, headCamTransform);
                    instance.name = "Interactor";
                    instance.transform.localPosition = Vector3.zero;
                    instance.transform.localRotation = Quaternion.identity;
                    instance.transform.localScale = Vector3.one * 0.45f;
                    modified = true;
                }
            }
            else if (existingInteractor.transform.localScale != Vector3.one * 0.45f)
            {
                existingInteractor.transform.localScale = Vector3.one * 0.45f;
                modified = true;
            }

            return modified;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android)
            {
                return;
            }

            var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (settings != null)
            {
                if (!settings.InitManagerOnStart)
                {
                    settings.InitManagerOnStart = true;
                    EditorUtility.SetDirty(settings);
                    Debug.Log("[CardboardAndroidBuildFix] Enabled Initialize XR on Startup for Android.");
                }

                if (settings.Manager != null)
                {
                    string cardboardLoaderType = typeof(Google.XR.Cardboard.XRLoader).FullName;
                    bool hasCardboardLoader = false;
                    foreach (var loader in settings.Manager.activeLoaders)
                    {
                        if (loader != null && loader.GetType().FullName == cardboardLoaderType)
                        {
                            hasCardboardLoader = true;
                            break;
                        }
                    }

                    if (!hasCardboardLoader)
                    {
                        bool assigned = XRPackageMetadataStore.AssignLoader(
                            settings.Manager,
                            cardboardLoaderType,
                            BuildTargetGroup.Android);
                        Debug.Log($"[CardboardAndroidBuildFix] Assigned Cardboard XRLoader for Android (success={assigned}).");
                    }
                }
            }
            else
            {
                Debug.LogWarning("[CardboardAndroidBuildFix] Android XRGeneralSettings asset not found. Enable Cardboard XR Plugin under Project Settings > XR Plug-in Management > Android.");
            }

            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            if (apis == null || apis.Length == 0 || apis[0] != GraphicsDeviceType.OpenGLES3)
            {
                Debug.LogWarning("[CardboardAndroidBuildFix] Primary Android Graphics API is not OpenGLES3; Cardboard Calibration Tool recommends OpenGLES3.");
            }

            EnsureAndroidAppIcons();
        }

        private static void EnsureAndroidAppIcons()
        {
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
            if (icon == null) return;

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
#if UNITY_ANDROID
            PlatformIcon[] slots = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive);
            if (slots != null && slots.Length > 0)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    // Preserve the optional monochrome layer on newer Android targets.
                    slots[i].SetTexture(icon, 0);
                    slots[i].SetTexture(icon, 1);
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive, slots);
            }
#endif
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            if (string.IsNullOrEmpty(unityLibraryPath))
            {
                return;
            }

            EnsureAndroidLanPermissions(unityLibraryPath);

            string manifestDir = Path.Combine(
                unityLibraryPath,
                "src", "main", "assets", "bin", "Data",
                "UnitySubsystems", "GfxPluginCardboard");
            string destManifestPath = Path.Combine(manifestDir, "UnitySubsystemsManifest.json");

            if (File.Exists(destManifestPath))
            {
                return;
            }

            Directory.CreateDirectory(manifestDir);

            string sourceManifest = FindPackageSubsystemManifest();
            if (!string.IsNullOrEmpty(sourceManifest) && File.Exists(sourceManifest))
            {
                File.Copy(sourceManifest, destManifestPath, overwrite: true);
                Debug.Log($"[CardboardAndroidBuildFix] Copied missing Cardboard subsystem manifest to Gradle project: {destManifestPath}");
            }
            else
            {
                File.WriteAllText(destManifestPath, FallbackSubsystemManifestJson);
                Debug.Log($"[CardboardAndroidBuildFix] Wrote fallback Cardboard subsystem manifest to Gradle project: {destManifestPath}");
            }
        }

        private static void EnsureAndroidLanPermissions(string unityLibraryPath)
        {
            string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath)) return;

            string xml = File.ReadAllText(manifestPath);
            string[] requiredPermissions =
            {
                "android.permission.INTERNET",
                "android.permission.ACCESS_NETWORK_STATE",
                "android.permission.ACCESS_WIFI_STATE",
                "android.permission.CHANGE_WIFI_MULTICAST_STATE"
            };

            string toInsert = "";
            for (int i = 0; i < requiredPermissions.Length; i++)
            {
                if (!xml.Contains(requiredPermissions[i]))
                {
                    toInsert += $"    <uses-permission android:name=\"{requiredPermissions[i]}\" />\n";
                }
            }

            if (string.IsNullOrEmpty(toInsert)) return;

            int appIdx = xml.IndexOf("<application");
            if (appIdx >= 0)
            {
                xml = xml.Insert(appIdx, toInsert);
                File.WriteAllText(manifestPath, xml);
                Debug.Log("[CardboardAndroidBuildFix] Added LAN Wi-Fi multicast/broadcast permissions to AndroidManifest.xml.");
            }
        }

        private static string FindPackageSubsystemManifest()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string[] candidates =
            {
                Path.Combine(projectRoot, "Packages", "com.vrsystems.cardboard-calibration", "Runtime", "UnitySubsystemsManifest.json"),
                Path.Combine(projectRoot, "Packages", "com.google.xr.cardboard", "Runtime", "UnitySubsystemsManifest.json")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    return candidates[i];
                }
            }

            string cacheDir = Path.Combine(projectRoot, "Library", "PackageCache");
            if (Directory.Exists(cacheDir))
            {
                foreach (string dir in Directory.GetDirectories(cacheDir, "*cardboard*"))
                {
                    string manifest = Path.Combine(dir, "Runtime", "UnitySubsystemsManifest.json");
                    if (File.Exists(manifest))
                    {
                        return manifest;
                    }
                }
            }

            return null;
        }
#endif
    }
}
#endif
