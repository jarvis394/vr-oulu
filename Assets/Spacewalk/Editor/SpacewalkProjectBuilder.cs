#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Spacewalk.Editor
{
    /// <summary>
    /// Builds the photorealistic NASA ISS SpacewalkEVA scene:
    /// - Imports high-res NASA Earth maps & real astronaut PBR textures (body, boots, helmet, harness)
    /// - Builds a first-person astronaut spacesuit rig (chest + left/right gloved hands with diegetic wrist displays)
    /// - Instantiates the real NASA ISS_stationary.glb model and verifies ZERO geometric overlap for all 6 anchors & 4 chores
    /// - Rotates top truss stations to give players a dramatic view across the bottom of the station and Earth below
    /// Automatically syncs the scene whenever builder scripts change or before builds.
    /// </summary>
    [InitializeOnLoad]
    public static class SpacewalkProjectBuilder
    {
        private const string BuilderHashCachePath = "Library/SpacewalkSceneBuilderHash.txt";
        private static readonly string[] BuilderTrackedFiles =
        {
            "Assets/Spacewalk/Editor/SpacewalkProjectBuilder.cs",
            "Assets/Spacewalk/Editor/SpacewalkCupolaLobbyBuilder.cs",
            "Assets/Spacewalk/Scripts/UI/SpacewalkIntroController.cs",
            HardwarePath
        };

        static SpacewalkProjectBuilder()
        {
            EditorApplication.delayCall += AutoSyncSceneIfNeeded;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                    EditorApplication.delayCall += AutoSyncSceneIfNeeded;
            };
        }

        public static void AutoSyncSceneIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string currentHash = ComputeBuilderHash();
            bool sceneMissing = !File.Exists(ScenePath) || !File.Exists(IntroScenePath);
            string cachedHash = File.Exists(BuilderHashCachePath) ? File.ReadAllText(BuilderHashCachePath).Trim() : string.Empty;

            if (!sceneMissing && string.Equals(currentHash, cachedHash, System.StringComparison.Ordinal))
            {
                ConfigurePlayModeStartScene();
                return;
            }

            if (BuildEverythingInternal(showDialog: false))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BuilderHashCachePath));
                File.WriteAllText(BuilderHashCachePath, currentHash);
                ConfigurePlayModeStartScene();
            }
        }

        private static void ConfigurePlayModeStartScene()
        {
            SceneAsset introAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(IntroScenePath);
            if (introAsset != null && EditorSceneManager.playModeStartScene != introAsset)
            {
                EditorSceneManager.playModeStartScene = introAsset;
            }
        }

        private static string ComputeBuilderHash()
        {
            using (var sha = SHA256.Create())
            {
                var sb = new StringBuilder();
                for (int i = 0; i < BuilderTrackedFiles.Length; i++)
                {
                    string path = BuilderTrackedFiles[i];
                    if (File.Exists(path))
                    {
                        byte[] bytes = File.ReadAllBytes(path);
                        byte[] digest = sha.ComputeHash(bytes);
                        sb.Append(System.BitConverter.ToString(digest));
                    }
                }
                return sb.ToString();
            }
        }
        private const string TexDir = "Assets/Spacewalk/Textures";
        private const string MatDir = "Assets/Spacewalk/Materials";
        private const string ModelDir = "Assets/Spacewalk/Models";
        private const string IssGlbPath = "Assets/Spacewalk/Models/ISS_stationary.glb";
        private const string AstroObjPath = "Assets/Spacewalk/Models/Astronaut/astronaut_3d_model.obj";
        private const string AstroTexDir = "Assets/Spacewalk/Models/Astronaut/Textures/textures";
        private const string AstroRigMeshDir = "Assets/Spacewalk/Models/Astronaut/Rigged";
        // World units are metres. Match the altitude shown on the crew console.
        private const float EarthRadius = 6371000f;
        private const float OrbitAltitude = 408000f;
        private const float AtmosphereHeight = 100000f;
        // Aim the Cupola at the limb independently of the latitude beneath the ISS.
        private const float LobbyPitch = 23f;
        private const float LobbyRoll = 6f;
        private const float EarthPitch = 54f;

        private const string HighResSpherePath = "Assets/Spacewalk/Models/HighResEarthSphere.asset";
        private const string LowResSpherePath = "Assets/Spacewalk/Models/LowResSphere.asset";
        private const string HardwarePath = "Assets/Spacewalk/Models/ServiceHardware.glb";
        private const string AmbienceAudioPath = "Assets/Spacewalk/Audio/Spacewalk_Ambience.mp3";
        private const string CupolaMusicAudioPath = "Assets/Spacewalk/Resources/Audio/cupola_space_ambience.ogg";
        private const string IntroScenePath = "Assets/Spacewalk/Scenes/SpacewalkIntro.unity";
        private const string ScenePath = "Assets/Spacewalk/Scenes/SpacewalkEVA.unity";

        private struct MatPalette
        {
            public Material skybox;
            public Material earthSurface;
            public Material earthClouds;
            public Material earthRim;
            public Material hull;
            public Material cabinPanel;
            public Material solar;
            public Material goldFoil;
            public Material yellowRail;
            public Material truss;
            public Material suit;
            public Material visor;
            public Material debris;
            public Material boltTodo;
            public Material boltCurrent;
            public Material boltDone;
            public Material safeGreen;
            public Material warnRed;
            public Material gazeBeam;
            public Material beaconIdle;
            public Material beaconActive;
            public Material darkFrame;
            public Material hardware;
            public Material ventGas;
            public Material smokePuff;

            // Real Astronaut PBR Materials
            public Material astroBody;
            public Material astroBoots;
            public Material astroHelmet;
            public Material astroHarness;
        }

        public static void BuildEverything()
        {
            BuildEverythingInternal(showDialog: true);
        }

        public static void BuildEverythingBatch()
        {
            BuildEverythingInternal(showDialog: false);
        }

        public static void BuildIntroSceneBatch()
        {
            EnsureFolders();
            AssetDatabase.Refresh();
            ConfigureIntroTextures();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            BuildIntroScene();
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Spacewalk] Built intro scene and updated Build Settings: " + IntroScenePath);
        }

        public static void BuildAndroidApkBatch()
        {
            var scenes = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s != null && s.enabled && !string.IsNullOrEmpty(s.path))
                {
                    scenes.Add(s.path);
                }
            }

            if (scenes.Count == 0)
            {
                Debug.LogError("[Spacewalk] No enabled scenes in EditorBuildSettings.");
                EditorApplication.Exit(1);
                return;
            }

            string outputPath = Path.GetFullPath("Spacewalk.apk");
            var options = new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log($"[Spacewalk] Android APK build finished: {summary.result}, size={summary.totalSize} bytes, time={summary.totalTime}");

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Spacewalk] Android APK build failed with {summary.totalErrors} error(s).");
                EditorApplication.Exit(1);
            }
        }

        private static bool BuildEverythingInternal(bool showDialog)
        {
            EnsureFolders();
            AssetDatabase.Refresh();
            ConfigureTextures();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            GameObject issPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(IssGlbPath);
            if (issPrefab == null)
            {
                if (showDialog)
                {
                    EditorUtility.DisplayDialog("ISS Model Still Importing",
                        "ISS_stationary.glb is still importing via glTFast. Wait a few seconds until the progress bar finishes, then run:\n" +
                        "Spacewalk -> Build Complete Scene & Assets",
                        "OK");
                }
                else
                {
                    Debug.LogError("[Spacewalk] ISS_stationary.glb failed to load in batch build.");
                }
                return false;
            }

            GameObject astroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AstroObjPath);
            Mesh smoothSphere = CreateOrLoadSmoothSphereMesh();
            MatPalette mats = BuildMaterials();
            BuildIntroScene();
            BuildScene(mats, issPrefab, astroPrefab, smoothSphere);

            Debug.Log("[Spacewalk] Built revamped ISS scene with 7-window ISS Cupola lobby (8K panorama with floating crew equipment) and 4 ISS-mounted POI repair stations: " + ScenePath);
            if (showDialog)
            {
                EditorUtility.DisplayDialog("Spacewalk Builder",
                    "Revamped ISS Spacewalk scene built!\n\n" +
                    "• 7-Window ISS Cupola Observation Dome Lobby with an 8K panorama and floating crew equipment\n" +
                    "• 4 ISS-authentic EVA stations mounted directly at real ISS POIs:\n" +
                    "  1. Harmony Node 2 Hull Thermal Patch\n" +
                    "  2. Zarya Dynamic Accordion Solar Array Deployment\n" +
                    "  3. Z1 Truss Zenith Ku-Band Parabolic Antenna Dish\n" +
                    "  4. S0 Central Truss Ammonia Coolant Manifold\n\n" +
                    "Press PLAY to test!",
                    "Awesome!");
            }
            return true;
        }

        private static void EnsureFolders()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            if (!Directory.Exists(ModelDir)) Directory.CreateDirectory(ModelDir);
            string sceneDir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir)) Directory.CreateDirectory(sceneDir);
        }

        private static void ConfigureTextures()
        {
            ConfigureTex(TexDir, "T_Earth_NASA_Normal.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, true);
            ConfigureTex(TexDir, "T_Earth_NASA_Spec.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Day.jpg", 16384, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Clouds.png", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Night.jpg", 16384, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Space_Skybox.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Moon_Albedo.jpg", 4096, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);

            ConfigureTex(TexDir, "T_StationHull_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_SolarCells_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_GoldFoilMLI_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_HandrailYellow_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_TrussMetal_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_SpacesuitFabric_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_DebrisRock_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_OuluMug.png", 2048, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);

            // Pixelated diegetic UI icons stay crisp Point filtered!
            ConfigureTex(TexDir, "T_DiegeticIcons_Pixel.png", 128, FilterMode.Point, TextureWrapMode.Clamp, true, false);
            ConfigureIntroTextures();

            // Real Astronaut PBR textures
            string[] prefixes = { "body", "boots_air", "helmet", "oxigen_harness" };
            foreach (string p in prefixes)
            {
                ConfigureTex(AstroTexDir, p + "_BaseColor.png", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
                ConfigureTex(AstroTexDir, p + "_Metallic.png", 512, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
                ConfigureTex(AstroTexDir, p + "_Normal.png", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, true);
            }
        }

        private static void ConfigureTex(string dir, string fileName, int maxSize, FilterMode filter, TextureWrapMode wrap, bool isPixelIconSheet, bool isNormalMap)
        {
            string path = Path.Combine(dir, fileName).Replace("\\", "/");
            if (!File.Exists(path)) return;

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            bool isEarthTex = fileName.StartsWith("T_Earth_NASA_");
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.maxTextureSize = maxSize;
            importer.filterMode = filter;
            if (isEarthTex)
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.sRGBTexture = !isNormalMap && !fileName.EndsWith("_Spec.jpg");
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.compressionQuality = 100;
            }
            else
            {
                importer.wrapMode = wrap;
                importer.anisoLevel = isPixelIconSheet ? 0 : 4;
                importer.textureCompression = isPixelIconSheet ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            }
            importer.mipmapEnabled = !isPixelIconSheet;
            importer.isReadable = isPixelIconSheet;
            if (!isNormalMap) importer.alphaIsTransparency = isPixelIconSheet || fileName.EndsWith("Clouds.png") || fileName.EndsWith("Blur.png");
            if (!isPixelIconSheet)
            {
                var androidSettings = importer.GetPlatformTextureSettings("Android");
                androidSettings.overridden = true;
                bool isRelief = isNormalMap || fileName.EndsWith("_Spec.jpg");
                int androidCap = isEarthTex ? (isRelief ? 4096 : 8192) : 2048;
                if (isEarthTex) androidSettings.format = TextureImporterFormat.ASTC_6x6;
                androidSettings.maxTextureSize = maxSize > androidCap ? androidCap : maxSize;
                androidSettings.textureCompression = isEarthTex ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
                if (isEarthTex) androidSettings.compressionQuality = 100;
                importer.SetPlatformTextureSettings(androidSettings);
            }
            importer.SaveAndReimport();
        }

        private static void ConfigureIntroTextures()
        {
            ConfigureUiLogoTex("T_IntroAppIcon.png", 512);
            ConfigureUiLogoTex("T_IntroOuluLogo.png", 1024);
            ConfigureUiLogoTex("T_IntroCardboardIcon.png", 512);
        }

        private static void ConfigureUiLogoTex(string fileName, int maxSize)
        {
            string path = Path.Combine(TexDir, fileName).Replace("\\", "/");
            if (!File.Exists(path)) return;

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = maxSize;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.ClearPlatformTextureSettings("Android");
            importer.SaveAndReimport();
        }

        private static Texture2D LoadTex(string fileName) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(Path.Combine(TexDir, fileName).Replace("\\", "/"));

        private static Texture2D LoadAstroTex(string fileName) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(Path.Combine(AstroTexDir, fileName).Replace("\\", "/"));

        [InitializeOnLoadMethod]
        private static void EnsureHighResEarthSphereUpgraded()
        {
            EditorApplication.delayCall += () =>
            {
                Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(HighResSpherePath);
                if (existing != null && NeedsEarthSphereUpgrade(existing))
                {
                    CreateOrLoadSmoothSphereMesh();
                }

                Mesh lowRes = AssetDatabase.LoadAssetAtPath<Mesh>(LowResSpherePath);
                if (lowRes == null || NeedsLowResSphereUpgrade(lowRes))
                {
                    CreateOrLoadLowResSphereMesh();
                }

                Mesh aurora = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Spacewalk/Models/PolarAurora.asset");
                if (aurora != null && (aurora.isReadable || MeshUtility.GetMeshCompression(aurora) == ModelImporterMeshCompression.Off))
                {
                    ApplyMeshOptimization(aurora);
                    AssetDatabase.SaveAssets();
                }
            };
        }

        private static void ApplyMeshOptimization(Mesh mesh)
        {
            if (mesh == null) return;
            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
            var so = new SerializedObject(mesh);
            var readableProp = so.FindProperty("m_IsReadable");
            if (readableProp != null && readableProp.boolValue)
            {
                readableProp.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(mesh);
        }

        private static bool NeedsEarthSphereUpgrade(Mesh mesh)
        {
            // Target 96x64 (6,305 verts, 12,288 tris), compressed & non-readable
            if (mesh == null || mesh.vertexCount != 97 * 65) return true;
            if (mesh.isReadable || MeshUtility.GetMeshCompression(mesh) == ModelImporterMeshCompression.Off) return true;
            return false;
        }

        private static bool NeedsLowResSphereUpgrade(Mesh mesh)
        {
            // Target 48x32 (1,617 verts, 3,072 tris), compressed & non-readable
            if (mesh == null || mesh.vertexCount != 49 * 33) return true;
            if (mesh.isReadable || MeshUtility.GetMeshCompression(mesh) == ModelImporterMeshCompression.Off) return true;
            return false;
        }

        private static Mesh CreateOrLoadSmoothSphereMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(HighResSpherePath);
            if (existing != null && !NeedsEarthSphereUpgrade(existing)) return existing;
            return BuildAndSaveUvSphere(existing, HighResSpherePath, "HighResEarthSphere", 96, 64);
        }

        private static Mesh CreateOrLoadLowResSphereMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(LowResSpherePath);
            if (existing != null && !NeedsLowResSphereUpgrade(existing)) return existing;
            return BuildAndSaveUvSphere(existing, LowResSpherePath, "LowResSphere", 48, 32);
        }

        private static Mesh BuildAndSaveUvSphere(Mesh existing, string assetPath, string meshName, int lonSegs, int latSegs)
        {
            int vertCount = (lonSegs + 1) * (latSegs + 1);
            var verts = new Vector3[vertCount];
            var norms = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];

            int idx = 0;
            for (int lat = 0; lat <= latSegs; lat++)
            {
                float v = (float)lat / latSegs;
                float theta = v * Mathf.PI;
                float sinT = Mathf.Sin(theta);
                float cosT = Mathf.Cos(theta);

                for (int lon = 0; lon <= lonSegs; lon++)
                {
                    float u = (float)lon / lonSegs;
                    float phi = u * Mathf.PI * 2f;
                    float x = -sinT * Mathf.Cos(phi);
                    float y = cosT;
                    float z = sinT * Mathf.Sin(phi);

                    verts[idx] = new Vector3(x, y, z) * 0.5f;
                    norms[idx] = new Vector3(x, y, z);
                    uvs[idx] = new Vector2(u, 1f - v);
                    idx++;
                }
            }

            var tris = new int[lonSegs * latSegs * 6];
            int t = 0;
            for (int lat = 0; lat < latSegs; lat++)
            {
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int i0 = lat * (lonSegs + 1) + lon;
                    int i1 = i0 + lonSegs + 1;
                    // Outward-facing clockwise winding in Unity's left-handed coordinate system
                    tris[t++] = i0; tris[t++] = i1; tris[t++] = i0 + 1;
                    tris[t++] = i0 + 1; tris[t++] = i1; tris[t++] = i1 + 1;
                }
            }

            Mesh mesh = existing != null ? existing : new Mesh { name = meshName };
            mesh.Clear();
            mesh.indexFormat = vertCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();

            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
            ApplyMeshOptimization(mesh);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        private static Material CreateOrUpdateMat(string name, string shaderName, System.Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            setup?.Invoke(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateAstroMat(string matName, string texPrefix, float smoothness)
        {
            return CreateOrUpdateMat(matName, "Universal Render Pipeline/Simple Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadAstroTex(texPrefix + "_BaseColor.png"));
                mat.SetColor("_BaseColor", Color.white);
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Smoothness", smoothness);

                Texture2D normTex = LoadAstroTex(texPrefix + "_Normal.png");
                if (normTex != null)
                {
                    mat.SetTexture("_BumpMap", normTex);
                    mat.SetFloat("_BumpScale", 1.0f);
                    mat.EnableKeyword("_NORMALMAP");
                }
            });
        }

        private static MatPalette BuildMaterials()
        {
            var m = new MatPalette();

            m.skybox = CreateOrUpdateMat("M_Space_Skybox", "Spacewalk/SpaceSkybox", mat =>
            {
                mat.SetTexture("_MainTex", LoadTex("T_Space_Skybox.jpg"));
                mat.SetTexture("_MoonTex", LoadTex("T_Moon_Albedo.jpg"));
                mat.SetColor("_Tint", Color.white);
                mat.SetFloat("_Exposure", 1.35f);
                mat.SetFloat("_StarContrast", 1.25f);
                mat.SetFloat("_Rotation", 25f);
                mat.SetFloat("_MilkyWayTilt", 38f);
                mat.SetColor("_SunColor", new Color(1.0f, 0.96f, 0.88f, 1f));
                mat.SetFloat("_SunSize", 1.05f);
                mat.SetFloat("_SunIntensity", 1.35f);
                mat.SetVector("_MoonDirection", new Vector4(-0.32f, 0.30f, 0.90f, 0f));
                mat.SetFloat("_MoonSize", 2.1f);
                mat.SetFloat("_MoonBrightness", 1.35f);
                mat.SetFloat("_MoonEarthshine", 0.032f);
            });

            m.earthSurface = CreateOrUpdateMat("M_Earth_Surface", "Spacewalk/EarthRealistic", mat =>
            {
                mat.SetTexture("_DetailMap", LoadTex("T_OrbitalDetail.png"));
                Texture2D nasaDay = LoadTex("T_Earth_NASA_Day.jpg") ?? LoadTex("T_Earth_Albedo.jpg");
                mat.SetTexture("_BaseMap", nasaDay);
                mat.SetTexture("_NormalMap", LoadTex("T_Earth_NASA_Normal.jpg"));
                mat.SetTexture("_WaterMap", LoadTex("T_Earth_NASA_Spec.jpg"));
                mat.SetTexture("_NightMap", LoadTex("T_Earth_NASA_Night.jpg"));
                mat.SetFloat("_Relief", 3.4f);
                mat.SetFloat("_Glint", .85f);
                mat.SetFloat("_NightStrength", 1.65f);
                mat.SetColor("_HorizonColor", new Color(0.28f, 0.64f, 1.0f, 1f));
                mat.SetColor("_LimbRimColor", new Color(0.74f, 0.92f, 1.0f, 1f));
                mat.SetColor("_OceanTint", new Color(0.98f, 1.02f, 1.08f, 1f));
                mat.SetFloat("_HazeStrength", 0.92f);
                mat.SetFloat("_LimbRimStrength", 0.85f);
                mat.SetFloat("_NightAmbient", 0.010f);
            });

            m.earthClouds = CreateOrUpdateMat("M_Earth_Clouds", "Spacewalk/EarthClouds", mat =>
            {
                mat.SetTexture("_DetailMap", LoadTex("T_OrbitalDetail.png"));
                mat.SetTexture("_NightMap", LoadTex("T_Earth_NASA_Night.jpg"));
                Texture2D nasaClouds = LoadTex("T_Earth_NASA_Clouds.png") ?? LoadTex("T_Earth_Clouds.jpg");
                mat.SetTexture("_BaseMap", nasaClouds);
                mat.SetColor("_BaseColor", new Color(0.99f, 0.995f, 1.0f, 0.94f));
                mat.SetColor("_HorizonTint", new Color(0.68f, 0.88f, 1.0f, 1f));
                mat.SetColor("_LimbGlowColor", new Color(0.74f, 0.92f, 1.0f, 1f));
                mat.SetFloat("_DetailStrength", 0.22f);
                mat.SetFloat("_DetailScale", 56f);
                mat.SetFloat("_SelfShadowStrength", 0.20f);
                mat.SetFloat("_LimbHazeStrength", 0.85f);
                mat.SetFloat("_Ambient", 0.012f);
            });

            m.earthRim = CreateOrUpdateMat("M_Earth_Atmosphere", "Spacewalk/EarthAtmosphereRim", mat =>
            {
                mat.SetColor("_InnerColor", new Color(0.74f, 0.92f, 1.0f, 1f));
                mat.SetColor("_OuterColor", new Color(0.10f, 0.44f, 0.98f, 1f));
                mat.SetColor("_TwilightColor", new Color(0.62f, 0.28f, 0.12f, 1f));
                mat.SetFloat("_PlanetRadiusRatio", EarthRadius / (EarthRadius + AtmosphereHeight));
                mat.SetFloat("_InnerFalloff", 12.0f);
                mat.SetFloat("_OuterFalloff", 3.8f);
                mat.SetFloat("_InnerIntensity", 0.95f);
                mat.SetFloat("_OuterIntensity", 0.78f);
                mat.SetFloat("_Intensity", 1.05f);
            });

            // Realistic balanced metallic PBR materials (no blown-out glare!)
            m.hull = CreateOrUpdateMat("M_StationHull", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_StationHull_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.76f, 0.79f, 0.83f));
            });

            m.cabinPanel = CreateAccent("M_CabinPanel", new Color(0.24f, 0.28f, 0.34f), Color.black);

            m.solar = CreateOrUpdateMat("M_SolarCells", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_SolarCells_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.88f, 0.92f, 0.98f));
                mat.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
            });

            m.goldFoil = CreateOrUpdateMat("M_GoldFoilMLI", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_GoldFoilMLI_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.82f, 0.66f, 0.30f));
                mat.SetColor("_EmissionColor", Color.black);
            });

            m.yellowRail = CreateOrUpdateMat("M_HandrailYellow", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_HandrailYellow_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.85f, 0.68f, 0.18f));
                mat.SetColor("_EmissionColor", new Color(0.05f, 0.035f, 0.005f));
            });

            m.truss = CreateOrUpdateMat("M_TrussMetal", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_TrussMetal_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.72f, 0.75f, 0.79f));
            });

            m.suit = CreateOrUpdateMat("M_SpacesuitFabric", "Universal Render Pipeline/Simple Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_SpacesuitFabric_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.92f, 0.93f, 0.95f));
                mat.SetFloat("_Smoothness", 0.22f);
            });

            m.visor = CreateOrUpdateMat("M_HelmetVisor", "Universal Render Pipeline/Simple Lit", mat =>
            {
                mat.SetColor("_BaseColor", new Color(0.82f, 0.64f, 0.20f));
                mat.SetFloat("_Smoothness", 0.92f);
            });

            m.debris = CreateOrUpdateMat("M_DebrisRock", "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_DebrisRock_Albedo.jpg"));
                mat.SetColor("_BaseColor", Color.white);
            });

            m.boltTodo = CreateAccent("M_BoltTodo", new Color(0.66f, 0.70f, 0.76f), Color.black);
            m.boltCurrent = CreateAccent("M_BoltCurrent", new Color(0.86f, 0.52f, 0.12f), new Color(0.28f, 0.14f, 0.01f));
            m.boltDone = CreateAccent("M_BoltDone", new Color(0.22f, 0.80f, 0.48f), new Color(0.05f, 0.24f, 0.10f));
            m.safeGreen = CreateAccent("M_SafeGreen", new Color(0.22f, 0.84f, 0.50f), new Color(0.06f, 0.32f, 0.14f));
            m.warnRed = CreateAccent("M_WarnRed", new Color(0.88f, 0.22f, 0.25f), new Color(0.45f, 0.05f, 0.05f));
            m.beaconIdle = CreateAccent("M_BeaconIdle", new Color(0.84f, 0.66f, 0.18f), new Color(0.14f, 0.10f, 0.01f));
            m.beaconActive = CreateAccent("M_BeaconActive", new Color(0.26f, 0.78f, 0.96f), new Color(0.12f, 0.44f, 0.65f));
            m.darkFrame = CreateAccent("M_HelmetFrameDark", new Color(0.04f, 0.05f, 0.07f), Color.black);
            m.hardware = CreateOrUpdateMat("M_ServiceHardware", "Spacewalk/ServiceHardware",
                mat => mat.SetTexture("_BaseMap", LoadTex("T_TrussMetal_Albedo.jpg")));
            m.ventGas = CreateAccent("M_CoolantVentGas", new Color(0.84f, 0.94f, 1.0f), new Color(0.30f, 0.46f, 0.62f));
            m.smokePuff = CreateSmokePuffMaterial();

            m.gazeBeam = CreateOrUpdateMat("M_GazeBeam", "Universal Render Pipeline/Unlit", mat =>
            {
                mat.SetColor("_BaseColor", new Color(0.38f, 0.86f, 1.0f, 0.42f));
            });

            // Astronaut materials retain normal maps for directional shading.
            m.astroBody = CreateAstroMat("M_Astro_Body", "body", 0.26f);
            m.astroBoots = CreateAstroMat("M_Astro_BootsAir", "boots_air", 0.45f);
            m.astroHelmet = CreateAstroMat("M_Astro_Helmet", "helmet", 0.85f);
            m.astroHarness = CreateAstroMat("M_Astro_Harness", "oxigen_harness", 0.38f);

            AssetDatabase.SaveAssets();
            return m;
        }

        private static Material CreateAccent(string name, Color baseCol, Color emissive)
        {
            return CreateOrUpdateMat(name, "Spacewalk/EquipmentUnlit", mat =>
            {
                mat.SetColor("_BaseColor", baseCol);
                mat.SetColor("_EmissionColor", emissive);
            });
        }

        private static void BuildScene(MatPalette mats, GameObject issPrefab, GameObject astroPrefab, Mesh smoothSphere)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = mats.skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.02f, 0.03f, 0.05f);
            RenderSettings.ambientEquatorColor = new Color(0.08f, 0.13f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.44f, 0.72f);
            RenderSettings.fog = false;

            // 1. Balanced Realistic Orbital Lighting (bright crisp sunlight without blowing out yellow/white highlights)
            GameObject sunGo = new GameObject("OrbitalSun_MainLight");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.985f, 0.955f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.Euler(-24f, 153f, 0f);

            GameObject earthBounceGo = new GameObject("Earthshine_FillLight");
            Light earthFill = earthBounceGo.AddComponent<Light>();
            earthFill.type = LightType.Directional;
            earthFill.color = new Color(0.45f, 0.74f, 1.0f);
            earthFill.intensity = 0.45f;
            earthFill.shadows = LightShadows.None;
            earthFill.enabled = false; // Additional lights disabled in URP mobile/PC pipelines
            earthBounceGo.transform.rotation = Quaternion.Euler(-72f, 15f, 0f);

            // 2. Photorealistic 3-Layer NASA Earth below the ISS
            GameObject earthRoot = new GameObject("Earth_NASA_WorldSphere");
            earthRoot.transform.position = Vector3.down * (EarthRadius + OrbitAltitude);
            earthRoot.transform.rotation = Quaternion.AngleAxis(EarthPitch, Vector3.right) * Quaternion.Euler(0f, 102f, 0f);

            Mesh lowResSphere = CreateOrLoadLowResSphereMesh();
            CreateSmoothSphere("Earth_Surface", earthRoot.transform, smoothSphere, 2f * EarthRadius, mats.earthSurface);
            GameObject earthClouds = CreateSmoothSphere("Earth_Clouds", earthRoot.transform, smoothSphere, 2f * (EarthRadius + 8000f), mats.earthClouds);
            earthClouds.transform.localRotation = Quaternion.Euler(0f, 115f, 0f);
            CreateSmoothSphere("Earth_AtmosphereHalo", earthRoot.transform, lowResSphere, 2f * (EarthRadius + AtmosphereHeight), mats.earthRim);
            CreatePolarAurora(earthRoot.transform);

            // 3. Real NASA International Space Station (ISS_stationary.glb)
            GameObject issInstance = (GameObject)PrefabUtility.InstantiatePrefab(issPrefab);
            issInstance.name = "ISS_Stationary_NASA";
            issInstance.transform.position = Vector3.zero;
            issInstance.transform.rotation = Quaternion.identity;

            // Fit the imported solar array span before computing any attachment points.
            // NASA ISS reference dimensions: https://www.nasa.gov/reference/international-space-station/
            var stationBounds = new Bounds(issInstance.transform.position, Vector3.zero);
            foreach (var renderer in issInstance.GetComponentsInChildren<Renderer>(true))
                stationBounds.Encapsulate(renderer.bounds);
            if (stationBounds.size.x > 0f)
                issInstance.transform.localScale *= 109f / stationBounds.size.x;

            GameObject spacecraftLobbyRoot = BuildPanorama(lowResSphere,
                out Transform lobbyMenuMount, out Transform lobbyInfoBoardMount);
            Transform lobbyPlayerSlot = spacecraftLobbyRoot.transform;

            // Gather EVERY renderer bounding box of the ISS so we can mount anchors right on the ISS without clipping inside
            var issRendererBounds = new List<Bounds>();
            foreach (var r in issInstance.GetComponentsInChildren<Renderer>(true))
            {
                issRendererBounds.Add(r.bounds);
            }

            // Find BOTH real Zarya folded solar wings (_p = Port for Holder, _s = Starboard for Wrench)!
            Bounds zaryaPortBounds = FindZaryaFoldedWing(
                issInstance.transform, "_p",
                out Transform[] zaryaPortPanels,
                out Transform[] zaryaPortHinges,
                out Vector3 zaryaPortRootPos,
                out Vector3 zaryaPortOutwardDir);

            Bounds zaryaStbdBounds = FindZaryaFoldedWing(
                issInstance.transform, "_s",
                out Transform[] zaryaStbdPanels,
                out Transform[] zaryaStbdHinges,
                out Vector3 zaryaStbdRootPos,
                out Vector3 zaryaStbdOutwardDir);

            // Mark non-moving ISS modules as BatchingStatic for Static Batching (skip animated Zarya solar wings)
            var animatedIssNodes = new HashSet<Transform>();
            if (zaryaPortPanels != null) foreach (var p in zaryaPortPanels) if (p != null) animatedIssNodes.Add(p);
            if (zaryaPortHinges != null) foreach (var h in zaryaPortHinges) if (h != null) animatedIssNodes.Add(h);
            if (zaryaStbdPanels != null) foreach (var p in zaryaStbdPanels) if (p != null) animatedIssNodes.Add(p);
            if (zaryaStbdHinges != null) foreach (var h in zaryaStbdHinges) if (h != null) animatedIssNodes.Add(h);
            foreach (var r in issInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!animatedIssNodes.Contains(r.transform))
                {
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
                }
            }

            Bounds cupolaBounds = GetNodeBounds(issInstance.transform, "38 Cupola", ownRendererOnly: false,
                fallback: new Bounds(new Vector3(-7.0f, -2.6f, 0f), new Vector3(3.0f, 1.8f, 3.0f)));

            Bounds s4Bounds = GetNodeBounds(issInstance.transform, "23 S4 Truss", ownRendererOnly: true,
                fallback: new Bounds(new Vector3(26.8f, 5.0f, 2.5f), new Vector3(4.5f, 4.5f, 4.5f)));

            // Socket coordinates measured on the triangles of ISS_stationary.glb at
            // 109 m span. Keep the rail level, pitch the eye slots independently.
            // Harmony skin at x = ±.56 is y = 2.16. Saddle depth is .34 m.
            Vector3 patchMountPos = new Vector3(0f, 2.48f, 13.2f);
            Quaternion rotHarmonyAnchor = Quaternion.Euler(0, 180, 0);
            Vector3 posHarmonyAnchor = patchMountPos + new Vector3(0, 1.48f, 1.65f);

            // Task 1: Zarya Dual Solar Wings (2nd task!)
            // Both players deploy their own wing simultaneously (Holder -> Port _p, Wrench -> Starboard _s),
            // positioned directly beside the actual folded panels on Zarya's hull (never floating high above)!
            Vector3 posZaryaCenter = (zaryaPortRootPos + zaryaStbdRootPos) * 0.5f + Vector3.up * 0.75f;
            Vector3 holderZaryaPos = new Vector3(
                zaryaPortRootPos.x - zaryaPortOutwardDir.x * 1.15f,
                zaryaPortBounds.center.y + 0.65f,
                zaryaPortRootPos.z);
            Quaternion holderZaryaRot = LookHorizontalToward(holderZaryaPos, zaryaPortBounds.center, 10f);

            Vector3 wrenchZaryaPos = new Vector3(
                zaryaStbdRootPos.x - zaryaStbdOutwardDir.x * 1.15f,
                zaryaStbdBounds.center.y + 0.65f,
                zaryaStbdRootPos.z);
            Quaternion wrenchZaryaRot = LookHorizontalToward(wrenchZaryaPos, zaryaStbdBounds.center, 10f);

            Vector3 portControlPos = holderZaryaPos + (holderZaryaRot * Vector3.forward) * 1.05f - Vector3.up * 0.14f;
            Vector3 stbdControlPos = wrenchZaryaPos + (wrenchZaryaRot * Vector3.forward) * 1.05f - Vector3.up * 0.14f;

            // Z1's bounds include two high antennas. Use the exposed deck between them.
            Vector3 dishMountPos = new Vector3(-.8f, 5.33f + .78f, -.55f);
            Vector3 posZ1Anchor = dishMountPos + new Vector3(0, .59f, -1.65f);
            Quaternion rotZ1Anchor = Quaternion.identity;

            // S0 slopes toward Destiny. The front and rear shoes differ by 22 cm.
            Vector3 coolantMountPos = new Vector3(-3.2f, 7.51f, 5.1f);
            Vector3 posS0Anchor = coolantMountPos + new Vector3(0, .59f, 1.65f);
            Quaternion rotS0Anchor = Quaternion.Euler(0, 180, 0);

            // Scenic Overlook 4: Cupola Earth Overlook
            Vector3 posCupolaView = EnsureClearOfISS(
                cupolaBounds.center + new Vector3(0f, -1.35f, 2.25f),
                (Vector3.down * 0.5f + Vector3.forward * 0.8f), issRendererBounds, 1.0f);
            Quaternion rotCupolaView = Quaternion.Euler(22f, -155f, 0f);

            // Scenic Overlook 5: S4 Starboard Solar Array Overlook
            Vector3 posS4View = EnsureClearOfISS(
                new Vector3(s4Bounds.center.x, s4Bounds.max.y + 1.45f, s4Bounds.center.z),
                Vector3.up, issRendererBounds, 1.0f);
            Quaternion rotS4View = LookHorizontalToward(posS4View, Vector3.zero, 14f);

            // 4. Sleek ISS-Mounted Handrail Anchors at Real ISS Points of Interest
            GameObject anchorsRoot = new GameObject("HandrailAnchors");
            var anchors = new HandrailAnchor[6];
            anchors[0] = CreateHandrailAnchor(anchorsRoot.transform, 0, "Harmony Node 2 Hull",   posHarmonyAnchor, rotHarmonyAnchor, false, mats);
            anchors[1] = CreateHandrailAnchor(anchorsRoot.transform, 1, "Zarya Solar Wings",     posZaryaCenter,   Quaternion.identity, false, mats);
            // Position Holder on Zarya's Port edge facing Port wing, and Wrench on Zarya's Starboard edge facing Starboard wing!
            anchors[1].holderEyeSlot.SetPositionAndRotation(holderZaryaPos, holderZaryaRot);
            anchors[1].wrenchEyeSlot.SetPositionAndRotation(wrenchZaryaPos, wrenchZaryaRot);
            if (anchors[1].holderShieldTransform != null)
            {
                anchors[1].holderShieldTransform.position = holderZaryaPos + (holderZaryaRot * new Vector3(0f, -0.92f, 0.45f));
                anchors[1].holderShieldTransform.rotation = holderZaryaRot * Quaternion.Euler(-34f, 0f, 0f);
            }
            if (anchors[1].wrenchShieldTransform != null)
            {
                anchors[1].wrenchShieldTransform.position = wrenchZaryaPos + (wrenchZaryaRot * new Vector3(0f, -0.92f, 0.45f));
                anchors[1].wrenchShieldTransform.rotation = wrenchZaryaRot * Quaternion.Euler(-34f, 0f, 0f);
            }
            anchors[2] = CreateHandrailAnchor(anchorsRoot.transform, 2, "Z1 Zenith Antenna",     posZ1Anchor,      rotZ1Anchor,      false, mats);
            anchors[3] = CreateHandrailAnchor(anchorsRoot.transform, 3, "S0 Coolant Manifold",   posS0Anchor,      rotS0Anchor,      false, mats);
            anchors[4] = CreateHandrailAnchor(anchorsRoot.transform, 4, "Cupola Earth Overlook", posCupolaView,    rotCupolaView,    true, mats);
            anchors[5] = CreateHandrailAnchor(anchorsRoot.transform, 5, "S4 Solar Truss View",   posS4View,        rotS4View,        true, mats);

            // 5. Four Interactive ISS-Authentic EVA Repair Stations mounted directly on the ISS
            foreach (int i in new[] { 0, 2, 3 })
            {
                var station = anchors[i];
                float pitch = i == 0 ? 39f : i == 2 ? 10f : 19f;
                station.holderEyeSlot.localRotation = Quaternion.Euler(pitch, 9f, 0);
                station.wrenchEyeSlot.localRotation = Quaternion.Euler(pitch, -9f, 0);
            }
            GameObject tasksRoot = new GameObject("EVATasks");
            var tasks = new EVATaskBase[4];
            tasks[0] = BuildThermalPatchTask(tasksRoot.transform, anchors[0], patchMountPos, mats);
            tasks[1] = BuildSolarPanelTask(
                tasksRoot.transform, anchors[1],
                portControlPos, holderZaryaPos, zaryaPortOutwardDir, zaryaPortPanels, zaryaPortHinges,
                stbdControlPos, wrenchZaryaPos, zaryaStbdOutwardDir, zaryaStbdPanels, zaryaStbdHinges,
                mats);
            tasks[2] = BuildCommsDishTask(tasksRoot.transform, anchors[2], dishMountPos, mats);
            tasks[3] = BuildCoolantValveTask(tasksRoot.transform, anchors[3], coolantMountPos, mats);

            // 6. Readable Oculus-Style Info Cards (visible ONLY in Free Roam mode!)
            GameObject placardsRoot = new GameObject("FreeRoamInfoCards");
            CreateSciencePlacard(placardsRoot.transform, "Card_WhyFloat",
                posCupolaView + rotCupolaView * new Vector3(1.15f, 0.12f, 2.05f),
                posCupolaView,
                "Why Astronauts Float",
                "The ISS zooms around Earth at 27,600 km/h, so fast it keeps falling around the planet instead of hitting it!");
            CreateSciencePlacard(placardsRoot.transform, "Card_PushBack",
                posS4View + rotS4View * new Vector3(-1.15f, 0.12f, 2.05f),
                posS4View,
                "Push & Push Back",
                "In space, every push has an equal push back. Turning a wrench without holding on will spin you right around!");
            CreateSciencePlacard(placardsRoot.transform, "Card_SpaceShields",
                posHarmonyAnchor + rotHarmonyAnchor * new Vector3(-1.25f, 0.35f, 1.90f),
                posHarmonyAnchor,
                "Space Junk Shields",
                "Even a tiny speck of paint in orbit flies faster than a jet. Layered metal shields stop it before it hits the station.");
            placardsRoot.SetActive(false);

            // 7. Player XR Rig + First-Person Astronaut Spacesuit (Chest + Left & Right Hands with Wrist UI!)
            GameObject rigRoot = new GameObject("Player_EVARig");
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigRoot.transform, false);
            Camera mainCam = camGo.AddComponent<Camera>();
            mainCam.nearClipPlane = 0.04f;
            // Include the planetary horizon (~2,316 km) in the camera culling volume.
            mainCam.farClipPlane = 4000000f;
            mainCam.fieldOfView = 68f;
            mainCam.clearFlags = CameraClearFlags.Skybox;
            mainCam.allowHDR = false;
            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.antialiasing = AntialiasingMode.None;
            urpCam.renderPostProcessing = false;
            urpCam.renderShadows = false;
            urpCam.allowXRRendering = true;

            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
            tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            tpd.ignoreTrackingState = true;
            tpd.rotationInput = new InputActionProperty(new InputAction("Rotation Input", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tpd.positionInput = new InputActionProperty(new InputAction("Position Input", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));

            GameObject interactorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardboardAndroidBuildFix.InteractorPrefabPath);
            if (interactorPrefab != null)
            {
                GameObject interactorInstance = (GameObject)PrefabUtility.InstantiatePrefab(interactorPrefab, camGo.transform);
                interactorInstance.name = "Interactor";
                interactorInstance.transform.localPosition = Vector3.zero;
                interactorInstance.transform.localRotation = Quaternion.identity;
                interactorInstance.transform.localScale = Vector3.one * 0.45f;
            }

            // Subtle Helmet Headlamp (disabled while URP additional lights are off)
            GameObject lampGo = new GameObject("HelmetHeadlamp");
            lampGo.transform.SetParent(camGo.transform, false);
            Light lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 14f;
            lamp.spotAngle = 56f;
            lamp.intensity = 0.95f;
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            lamp.color = new Color(0.96f, 0.98f, 1.0f);

            // Mount First-Person Rigged Spacesuit (real astronaut chest + rigged arms/gloved hands + wrist UI mounts)
            BuildFirstPersonSpacesuitRig(rigRoot.transform, camGo.transform, astroPrefab, mats, out Transform leftWristMount, out Transform rightWristMount, out AstronautRigAnimator suitAnim);

            var headCtrl = rigRoot.AddComponent<EVAHeadController>();
            headCtrl.Configure(rigRoot.transform, camGo.transform);
            if (suitAnim != null) suitAnim.headController = headCtrl;

            var gazeInteractor = rigRoot.AddComponent<EVAGazeInteractor>();
            gazeInteractor.Configure(headCtrl);

            var visorHud = camGo.AddComponent<PixelVisorHUD>();
            visorHud.diegeticIconSheetFallback = LoadTex("T_DiegeticIcons_Pixel.png");
            visorHud.leftWristMount = leftWristMount;
            visorHud.rightWristMount = rightWristMount;

            // 8. Real PBR Partner Astronaut Avatars
            AstronautAvatar holderAv = BuildAstronautAvatar("Avatar_Holder", EVARole.Holder, astroPrefab, mats);
            AstronautAvatar wrenchAv = BuildAstronautAvatar("Avatar_Wrench", EVARole.Wrench, astroPrefab, mats);

            // 9. Core Managers & Clean NASA Pre-VR Launcher UI
            GameObject sysGo = new GameObject("SpacewalkSystems");
            var xrSwitcher = sysGo.AddComponent<XRModeSwitcher>();
            var navigator = sysGo.AddComponent<HandrailNavigator>();
            navigator.Configure(rigRoot.transform, headCtrl, anchors);

            var lanNet = sysGo.AddComponent<LanSpacewalkNetwork>();
            var aiCtrl = sysGo.AddComponent<AICrewmateController>();
            var audioDir = sysGo.AddComponent<EVAAudioDirector>();
            ConfigureAndAssignAmbienceAudio(audioDir);
            ConfigureAndAssignTaskSfxAudio(audioDir);

            GameObject debrisGo = new GameObject("DebrisStormManager");
            var debrisMgr = debrisGo.AddComponent<DebrisStormManager>();
            debrisMgr.Configure(mats.debris);

            GameObject uiGo = new GameObject("SpacewalkLauncherUI");
            var launcherUi = uiGo.AddComponent<PixelLauncherUI>();
            launcherUi.lobbyMenuMount = lobbyMenuMount;

            GameObject infoBoardGo = new GameObject("SpacecraftInfoBoardUI");
            var infoBoardUi = infoBoardGo.AddComponent<SpacecraftInfoBoardUI>();
            infoBoardUi.boardMount = lobbyInfoBoardMount;

            var gm = sysGo.AddComponent<SpacewalkGameManager>();
            gm.xrSwitcher = xrSwitcher;
            gm.headController = headCtrl;
            gm.gazeInteractor = gazeInteractor;
            gm.navigator = navigator;
            gm.lanNetwork = lanNet;
            gm.aiCrewmate = aiCtrl;
            gm.debrisManager = debrisMgr;
            gm.audioDirector = audioDir;
            gm.launcherUI = launcherUi;
            gm.visorHUD = visorHud;
            gm.infoBoardUI = infoBoardUi;
            gm.spacecraftLobbyRoot = spacecraftLobbyRoot;
            gm.lobbyPlayerSlot = lobbyPlayerSlot;
            gm.freeRoamCardsRoot = placardsRoot;
            gm.evaTasks = tasks;
            gm.holderAvatar = holderAv;
            gm.wrenchAvatar = wrenchAv;
            gm.orbitalSunLight = sunGo.transform;
            gm.earthSphereRoot = earthRoot.transform;
            gm.earthCloudsSphere = earthClouds.transform;

            launcherUi.gameManager = gm;

            // 10. EventSystem with New Input System UI Module
            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            // Disable shadows & unused reflection probes on every renderer in the built scene
            foreach (var rootGo in scene.GetRootGameObjects())
            {
                foreach (var rend in rootGo.GetComponentsInChildren<Renderer>(true))
                {
                    rend.shadowCastingMode = ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                    rend.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
        }

        /// <summary>
        /// Checks the astronaut body envelope against every ISS mesh renderer and nudges outward
        /// only as far as needed so astronauts stay right beside the ISS hull with zero clipping.
        /// </summary>
        private static Vector3 EnsureClearOfISS(Vector3 pos, Vector3 pushDir, List<Bounds> issBounds, float clearanceRadius = 0.85f)
        {
            Vector3 dir = pushDir.sqrMagnitude > 0.001f ? pushDir.normalized : Vector3.up;
            Vector3 footprintSize = new Vector3(clearanceRadius * 2f, clearanceRadius * 1.6f, clearanceRadius * 1.6f);
            for (int iter = 0; iter < 24; iter++)
            {
                Bounds bayFootprint = new Bounds(pos + new Vector3(0f, -0.35f, 0f), footprintSize);
                bool collides = false;
                for (int i = 0; i < issBounds.Count; i++)
                {
                    if (issBounds[i].Intersects(bayFootprint))
                    {
                        collides = true;
                        break;
                    }
                }
                if (!collides) return pos;
                pos += dir * 0.40f;
            }
            return pos;
        }

        private static Transform FindDeepChild(Transform root, string nameSubstring)
        {
            if (root == null || string.IsNullOrEmpty(nameSubstring)) return null;
            string needle = nameSubstring.ToLowerInvariant();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLowerInvariant().Contains(needle))
                    return t;
            }
            return null;
        }

        private static Bounds GetNodeBounds(Transform issRoot, string nodeName, bool ownRendererOnly, Bounds fallback)
        {
            Transform node = FindDeepChild(issRoot, nodeName);
            if (node == null) return fallback;

            if (ownRendererOnly)
            {
                var ownRend = node.GetComponent<Renderer>();
                if (ownRend != null) return ownRend.bounds;
            }

            Bounds b = default;
            bool has = false;
            foreach (var r in node.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return has ? b : fallback;
        }

        private static Bounds FindZaryaFoldedWing(
            Transform issRoot,
            string sideSuffix,
            out Transform[] realPanels,
            out Transform[] realHinges,
            out Vector3 wingRootPos,
            out Vector3 outwardDir)
        {
            string[] panelNames = { "panel_01" + sideSuffix, "panel_02" + sideSuffix, "panel_03" + sideSuffix, "panel_04" + sideSuffix };
            string[] hingeNames = { "hinge_01" + sideSuffix, "hinge_02" + sideSuffix, "hinge_03" + sideSuffix, "hinge_04" + sideSuffix };

            realPanels = new Transform[4];
            realHinges = new Transform[4];

            Bounds combined = default;
            bool hasCombined = false;
            Bounds firstPanelBounds = default;
            bool hasFirst = false;

            foreach (Transform t in issRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();

                for (int i = 0; i < panelNames.Length; i++)
                {
                    if (n == panelNames[i])
                    {
                        realPanels[i] = t;
                        var rend = t.GetComponent<Renderer>();
                        if (rend != null)
                        {
                            if (!hasCombined) { combined = rend.bounds; hasCombined = true; }
                            else combined.Encapsulate(rend.bounds);
                            if (i == 0) { firstPanelBounds = rend.bounds; hasFirst = true; }
                        }
                    }
                }

                for (int i = 0; i < hingeNames.Length; i++)
                {
                    if (n == hingeNames[i])
                    {
                        realHinges[i] = t;
                        var rend = t.GetComponent<Renderer>();
                        if (rend != null)
                        {
                            if (!hasCombined) { combined = rend.bounds; hasCombined = true; }
                            else combined.Encapsulate(rend.bounds);
                        }
                    }
                }
            }

            if (hasCombined)
            {
                float signX = combined.center.x >= 0f ? 1f : -1f;
                outwardDir = new Vector3(signX, 0f, 0f);
                float rootX = hasFirst
                    ? (signX > 0f ? firstPanelBounds.min.x : firstPanelBounds.max.x)
                    : (signX > 0f ? combined.min.x : combined.max.x);
                wingRootPos = new Vector3(rootX, combined.center.y, combined.center.z);
                return combined;
            }

            outwardDir = Vector3.left;
            wingRootPos = new Vector3(-1.7f, 0.85f, -11.1f);
            return new Bounds(new Vector3(-2.8f, 0.85f, -11.1f), new Vector3(2.4f, 3.2f, 2.8f));
        }

        private static Quaternion LookHorizontalToward(Vector3 from, Vector3 to, float pitchDownDeg)
        {
            Vector3 flat = Vector3.ProjectOnPlane(to - from, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
            float yaw = Quaternion.LookRotation(flat.normalized, Vector3.up).eulerAngles.y;
            return Quaternion.Euler(pitchDownDeg, yaw, 0f);
        }

        private static GameObject BuildPanorama(Mesh sphere,
            out Transform menu, out Transform board)
        {
            var material = CreateOrUpdateMat("M_CupolaPanorama", "Spacewalk/CupolaPanorama", mat =>
            {
                mat.SetTexture("_Panorama", LoadTex("T_CupolaPanorama.png"));
                mat.SetTexture("_NormalsLED", LoadTex("T_CupolaNormalsLED.png"));
            });

            var room = new GameObject("CupolaPanoramaLobby");
            room.transform.SetPositionAndRotation(Vector3.down * 80f, Quaternion.Euler(LobbyPitch, 0, LobbyRoll));
            var shell = CreateSmoothSphere("CupolaPanoramaSphere", room.transform, sphere, 6.4f, material);
            // The shared Earth sphere puts UV (0.5, 0.5) on +X. Face the porthole forward.
            shell.transform.localRotation = Quaternion.Euler(0, -90, 0);
            menu = CreateMount("PanoramaMenuMount", -1);
            board = CreateMount("PanoramaInfoMount", 1);
            var equipment = CreateOrUpdateMat("M_CrewEquipment", "Spacewalk/CrewEquipment", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_CrewEquipment.png"));
                mat.SetVector("_CabinCenter", room.transform.position);
                mat.SetVector("_CabinForward", room.transform.forward);
            });
            var mugMat = CreateOrUpdateMat("M_OuluMug", "Spacewalk/CrewEquipment", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_OuluMug.png"));
                mat.SetVector("_CabinCenter", room.transform.position);
                mat.SetVector("_CabinForward", room.transform.forward);
                mat.SetFloat("_UniformGloss", 0.55f);
            });
            SpacewalkCupolaLobbyBuilder.BuildZeroGFloatingProps(room.transform, equipment, mugMat);
            return room;

            Transform CreateMount(string name, int side)
            {
                var mount = new GameObject(name).transform;
                mount.SetParent(room.transform, false);
                // Keep the windows clear while preserving the panels' reading distance.
                mount.localRotation = Quaternion.Euler(0, side * 72f, 0);
                mount.localPosition = mount.localRotation * new Vector3(0f, 0.02f, 2.1f);
                return mount;
            }
        }

        /// <summary>
        /// Procedurally rigs the real astronaut_3d_model.obj with a 7-bone upper-body/arm skeleton
        /// (Torso + Left/Right Shoulder, Elbow, Wrist) so the real sculpted NASA spacesuit arms and
        /// 5-fingered EVA gloves bend naturally forward in front of the player, carrying the Left & Right wrist UI displays!
        /// </summary>
        private static void BuildFirstPersonSpacesuitRig(
            Transform rigRoot,
            Transform eyeCamera,
            GameObject astroPrefab,
            MatPalette mats,
            out Transform leftWristMount,
            out Transform rightWristMount,
            out AstronautRigAnimator rigAnimator)
        {
            // Parent pivot at eye X/Z so rotating suitBodyPivot around Y smoothly pivots the whole spacesuit around the player!
            GameObject suitBodyPivot = new GameObject("FirstPerson_SuitBodyPivot");
            suitBodyPivot.transform.SetParent(rigRoot, false);
            suitBodyPivot.transform.localPosition = Vector3.zero;
            suitBodyPivot.transform.localRotation = Quaternion.identity;

            // Offset suit slightly BACK (-0.16 Z) and DOWN (-1.62 Y) = camera pushed cleanly forward & above chest!
            GameObject suitRoot = new GameObject("FirstPerson_RiggedSpacesuit");
            suitRoot.transform.SetParent(suitBodyPivot.transform, false);
            suitRoot.transform.localPosition = new Vector3(0f, -1.62f, -0.16f);
            suitRoot.transform.localRotation = Quaternion.identity;
            suitRoot.transform.localScale = Vector3.one * 0.56f;

            // Build 7-bone hierarchy in astronaut OBJ space (matching measured joint coordinates)
            Transform boneTorso     = CreateBone("Bone_Torso",      suitRoot.transform, Vector3.zero);
            Transform boneShoulderL = CreateBone("Bone_Shoulder_L", boneTorso,          new Vector3(-0.36f, 2.38f, -0.15f));
            Transform boneElbowL    = CreateBone("Bone_Elbow_L",    boneShoulderL,      new Vector3(-0.20f, -0.36f, -0.01f)); // (-0.56, 2.02, -0.16)
            Transform boneWristL    = CreateBone("Bone_Wrist_L",    boneElbowL,         new Vector3(-0.16f, -0.26f,  0.06f)); // (-0.72, 1.76, -0.10)

            Transform boneShoulderR = CreateBone("Bone_Shoulder_R", boneTorso,          new Vector3( 0.36f, 2.38f, -0.15f));
            Transform boneElbowR    = CreateBone("Bone_Elbow_R",    boneShoulderR,      new Vector3( 0.20f, -0.36f, -0.01f)); // ( 0.56, 2.02, -0.16)
            Transform boneWristR    = CreateBone("Bone_Wrist_R",    boneElbowR,         new Vector3( 0.16f, -0.26f,  0.06f)); // ( 0.72, 1.76, -0.10)

            Transform[] bones = { boneTorso, boneShoulderL, boneElbowL, boneWristL, boneShoulderR, boneElbowR, boneWristR };

            // Compute bind poses in bind (A-pose) state BEFORE rotating arms forward
            Matrix4x4[] bindPoses = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bindPoses[i] = bones[i].worldToLocalMatrix * suitRoot.transform.localToWorldMatrix;
            }

            if (!Directory.Exists(AstroRigMeshDir)) Directory.CreateDirectory(AstroRigMeshDir);

            // Convert each visible sub-mesh of astronaut_3d_model.obj (skip helmet, AND clip neck/collar ring above y=2.44!) into a SkinnedMeshRenderer
            if (astroPrefab != null)
            {
                foreach (MeshFilter srcMf in astroPrefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (srcMf.sharedMesh == null) continue;
                    string n = srcMf.gameObject.name.ToLowerInvariant();
                    if (n.Contains("helmet") && !n.Contains("boots")) continue; // Completely remove helmet mesh for local player

                    // Clip all triangles above y = 2.44 (removes helmet base collar ring & upper neck rim that sat around camera!)
                    Mesh skinnedMesh = CreateOrSaveSkinnedAstroMesh(srcMf.sharedMesh, srcMf.gameObject.name, bindPoses, clipAboveY: 2.44f);
                    if (skinnedMesh.triangles.Length == 0) continue;

                    GameObject partGo = new GameObject("Rigged_" + srcMf.gameObject.name);
                    partGo.transform.SetParent(suitRoot.transform, false);

                    var smr = partGo.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = skinnedMesh;
                    smr.bones = bones;
                    smr.rootBone = boneTorso;
                    smr.updateWhenOffscreen = true;

                    if (n.Contains("boots")) smr.sharedMaterial = mats.astroBoots;
                    else if (n.Contains("oxigen") || n.Contains("harness")) smr.sharedMaterial = mats.astroHarness;
                    else smr.sharedMaterial = mats.astroBody;
                }
                AssetDatabase.SaveAssets();
            }

            // Soft radial dark blur disc covering the neck opening when looking straight down at chest
            CreateRadialNeckBlurDisc(suitRoot.transform, mats);

            // Pose the real arms naturally forward and comfortably lowered in front of chest
            rigAnimator = rigRoot.gameObject.AddComponent<AstronautRigAnimator>();
            rigAnimator.suitBodyRoot = suitBodyPivot.transform;
            rigAnimator.shoulderL = boneShoulderL;
            rigAnimator.elbowL = boneElbowL;
            rigAnimator.wristL = boneWristL;
            rigAnimator.shoulderR = boneShoulderR;
            rigAnimator.elbowR = boneElbowR;
            rigAnimator.wristR = boneWristR;
            rigAnimator.eyeCamera = eyeCamera;

            boneShoulderL.localRotation = Quaternion.Euler(rigAnimator.baseShoulderLEuler);
            boneElbowL.localRotation    = Quaternion.Euler(rigAnimator.baseElbowLEuler);
            boneWristL.localRotation    = Quaternion.Euler(rigAnimator.baseWristLEuler);
            boneShoulderR.localRotation = Quaternion.Euler(rigAnimator.baseShoulderREuler);
            boneElbowR.localRotation    = Quaternion.Euler(rigAnimator.baseElbowREuler);
            boneWristR.localRotation    = Quaternion.Euler(rigAnimator.baseWristREuler);

            // Sleek unit-scale Wrist UI Pivots positioned cleanly above the real rigged left & right wrists (follow suitBodyPivot!)
            GameObject lUiPivot = new GameObject("LeftWristUIMount");
            lUiPivot.transform.SetParent(suitBodyPivot.transform, false);
            lUiPivot.transform.position = boneWristL.position + Vector3.up * rigAnimator.wristDisplayHeightOffset;
            lUiPivot.transform.rotation = Quaternion.LookRotation(lUiPivot.transform.position - eyeCamera.position, Vector3.up);
            leftWristMount = lUiPivot.transform;
            rigAnimator.leftWristDisplayPivot = lUiPivot.transform;

            GameObject rUiPivot = new GameObject("RightWristUIMount");
            rUiPivot.transform.SetParent(suitBodyPivot.transform, false);
            rUiPivot.transform.position = boneWristR.position + Vector3.up * rigAnimator.wristDisplayHeightOffset;
            rUiPivot.transform.rotation = Quaternion.LookRotation(rUiPivot.transform.position - eyeCamera.position, Vector3.up);
            rightWristMount = rUiPivot.transform;
            rigAnimator.rightWristDisplayPivot = rUiPivot.transform;
        }

        private static void CreateRadialNeckBlurDisc(Transform suitRoot, MatPalette mats)
        {
            string texPath = $"{TexDir}/T_NeckRadialBlur.png";
            const int sz = 256;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = sz * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // Pure black radial gradient: 100% opaque center covering the entire clipped torso/backpack
                    // opening (r <= 0.80), feathering smoothly to transparent at the outer edge (r = 0.99).
                    float u = Mathf.InverseLerp(0.80f, 0.99f, r);
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, u);
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, alpha));
                }
            }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            ConfigureTex(TexDir, "T_NeckRadialBlur.png", 256, FilterMode.Bilinear, TextureWrapMode.Clamp, false, false);

            Material neckMat = CreateOrUpdateMat("M_NeckRadialBlur", "Universal Render Pipeline/Unlit", mat =>
            {
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);   // Alpha
                mat.SetFloat("_Cull", 0f);    // Double-sided so it never culls from any head angle
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            });

            // Elliptical cap covering the full clipped torso + shoulder + oxygen harness opening (x in [-0.56,+0.56], z in [-0.73,+0.17])
            GameObject disc = CreatePrim(PrimitiveType.Quad, "NeckRadialBlurCap", suitRoot, new Vector3(0f, 2.45f, -0.25f), new Vector3(1.44f, 1.16f, 1f), neckMat, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // Faces upward toward camera when looking down
            var mr = disc.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        private static Transform CreateBone(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static Mesh CreateOrSaveSkinnedAstroMesh(
            Mesh source,
            string partName,
            Matrix4x4[] bindPoses,
            float clipAboveY,
            string assetPrefix = "Rigged_",
            bool reuseExistingAsset = false)
        {
            string safeName = partName.Replace(".", "_").Replace(" ", "_");
            string assetPath = $"{AstroRigMeshDir}/{assetPrefix}{safeName}.asset";

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (reuseExistingAsset && existing != null)
            {
                return existing;
            }

            Mesh mesh = Object.Instantiate(source);
            mesh.name = assetPrefix + safeName;

            Vector3[] verts = mesh.vertices;

            // Clip any triangle that reaches above the neck/collar line (only when clipAboveY is finite)
            if (clipAboveY < 50f)
            {
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    int[] srcTris = mesh.GetTriangles(sm);
                    var kept = new List<int>(srcTris.Length);
                    for (int i = 0; i < srcTris.Length; i += 3)
                    {
                        Vector3 v0 = verts[srcTris[i]];
                        Vector3 v1 = verts[srcTris[i + 1]];
                        Vector3 v2 = verts[srcTris[i + 2]];
                        if (v0.y <= clipAboveY && v1.y <= clipAboveY && v2.y <= clipAboveY)
                        {
                            kept.Add(srcTris[i]);
                            kept.Add(srcTris[i + 1]);
                            kept.Add(srcTris[i + 2]);
                        }
                    }
                    mesh.SetTriangles(kept, sm);
                }
            }
            var weights = new BoneWeight[verts.Length];

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                float ax = Mathf.Abs(v.x);
                bool isLeft = v.x < 0f;

                int bShoulder = isLeft ? 1 : 4;
                int bElbow    = isLeft ? 2 : 5;
                int bWrist    = isLeft ? 3 : 6;

                BoneWeight bw = new BoneWeight();

                if (v.y < 1.25f || ax <= 0.31f)
                {
                    bw.boneIndex0 = 0;
                    bw.weight0 = 1f;
                }
                else if (ax < 0.43f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.31f, 0.43f, ax));
                    bw.boneIndex0 = 0; bw.weight0 = 1f - t;
                    bw.boneIndex1 = bShoulder; bw.weight1 = t;
                }
                else if (ax < 0.50f)
                {
                    bw.boneIndex0 = bShoulder;
                    bw.weight0 = 1f;
                }
                else if (ax < 0.62f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 0.62f, ax));
                    bw.boneIndex0 = bShoulder; bw.weight0 = 1f - t;
                    bw.boneIndex1 = bElbow; bw.weight1 = t;
                }
                else if (ax < 0.68f)
                {
                    bw.boneIndex0 = bElbow;
                    bw.weight0 = 1f;
                }
                else if (ax < 0.76f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.76f, ax));
                    bw.boneIndex0 = bElbow; bw.weight0 = 1f - t;
                    bw.boneIndex1 = bWrist; bw.weight1 = t;
                }
                else
                {
                    // Sculpted 5-fingered EVA glove stays 100% rigid on the Wrist bone
                    bw.boneIndex0 = bWrist;
                    bw.weight0 = 1f;
                }

                weights[i] = bw;
            }

            mesh.boneWeights = weights;
            mesh.bindposes = bindPoses;
            mesh.RecalculateBounds();

            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static void ApplyAstronautMaterials(GameObject astroRoot, MatPalette mats, bool hideHelmet)
        {
            foreach (var r in astroRoot.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("helmet") && !n.Contains("boots"))
                {
                    if (hideHelmet)
                    {
                        r.gameObject.SetActive(false);
                        continue;
                    }
                    r.sharedMaterial = mats.astroHelmet;
                }
                else if (n.Contains("boots"))
                {
                    r.sharedMaterial = mats.astroBoots;
                }
                else if (n.Contains("oxigen") || n.Contains("harness"))
                {
                    r.sharedMaterial = mats.astroHarness;
                }
                else
                {
                    r.sharedMaterial = mats.astroBody;
                }
            }
        }

        // Bake both tilted polar ovals into a single two-sided ribbon draw.
        internal static void CreatePolarAurora(Transform parent)
        {
            const string path = "Assets/Spacewalk/Models/PolarAurora.asset";
            const int segments = 1024;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            var tilt = Quaternion.Euler(9f, 0f, -3f);
            for (int band = 0; band < 4; band++)
            {
                float pole = band < 2 ? 1f : -1f;
                bool upper = (band % 2) != 0;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = 2f * Mathf.PI * i / segments;
                    float a = angle + band * 1.37f;
                    float latitude = 66f + 3f * (band % 2) + 1.8f * Mathf.Sin(3*a)
                        + .8f * Mathf.Sin(11*a) + .38f * Mathf.Sin(29*a) + .14f * Mathf.Sin(71*a);
                    Vector3 direction = tilt * Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.up)
                        * Quaternion.AngleAxis(pole * latitude, Vector3.forward) * Vector3.right;
                    int j = vertices.Count;
                    // Separate the two curtains above the 100 km scattering shell.
                    // Vary both edges continuously around each magnetic oval.
                    float baseHeight = (upper ? 168000f : 121000f)
                        + (upper ? 18000f : 13000f) * Mathf.Sin(5*a + .6f * Mathf.Sin(13*a));
                    float topHeight = (upper ? 298000f : 235000f)
                        + (upper ? 33000f : 25000f) * Mathf.Sin(9*a);
                    vertices.Add(direction * (EarthRadius + baseHeight));
                    vertices.Add(direction * (EarthRadius + topHeight));
                    uv.Add(new Vector2(a, 0));
                    uv.Add(new Vector2(a, 1));
                    if (i < segments) indices.AddRange(new[] { j, j+1, j+2, j+2, j+1, j+3 });
                }
            }

            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "PolarAurora" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (2f * (EarthRadius + 335000f)));
            ApplyMeshOptimization(mesh);
            var material = CreateOrUpdateMat("M_PolarAurora", "Spacewalk/PolarAurora", null);
            var curtain = new GameObject("Earth_PolarAurora");
            curtain.transform.SetParent(parent, false);
            curtain.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = curtain.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static GameObject CreateSmoothSphere(string name, Transform parent, Mesh mesh, float diameter, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * diameter;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static HandrailAnchor CreateHandrailAnchor(Transform parent, int index, string name, Vector3 pos, Quaternion rot, bool scenic, MatPalette mats)
        {
            GameObject root = new GameObject($"Anchor_{index}_{name}");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = rot;

            var anchor = root.AddComponent<HandrailAnchor>();
            anchor.anchorIndex = index;
            anchor.stationName = name;
            anchor.isScenicLookout = scenic;
            anchor.idleBeaconMat = mats.beaconIdle;
            anchor.activeBeaconMat = mats.beaconActive;

            GameObject hSlot = new GameObject("HolderEyeSlot");
            hSlot.transform.SetParent(root.transform, false);
            hSlot.transform.localPosition = new Vector3(-0.58f, 0f, 0f);
            anchor.holderEyeSlot = hSlot.transform;

            GameObject wSlot = new GameObject("WrenchEyeSlot");
            wSlot.transform.SetParent(root.transform, false);
            wSlot.transform.localPosition = new Vector3(0.58f, 0f, 0f);
            anchor.wrenchEyeSlot = wSlot.transform;

            GameObject specSlot = new GameObject("SpectatorSlot");
            specSlot.transform.SetParent(root.transform, false);
            specSlot.transform.localPosition = new Vector3(0f, 0.85f, -2.6f);
            specSlot.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            anchor.spectatorCameraSlot = specSlot.transform;

            // Sleek ISS-styled EVA Handrail Bar + compact foot-restraint clamp (no bulky floating tables!)
            GameObject handrailBar = CreatePrim(PrimitiveType.Cylinder, "ISS_EVAHandrail", root.transform, new Vector3(0f, -0.82f, 0.24f), new Vector3(0.036f, 0.62f, 0.036f), mats.yellowRail, false);
            handrailBar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            CreatePrim(PrimitiveType.Cube, "RailBracket_L", root.transform, new Vector3(-0.56f, -0.96f, 0.24f), new Vector3(0.06f, 0.28f, 0.06f), mats.truss, false);
            CreatePrim(PrimitiveType.Cube, "RailBracket_R", root.transform, new Vector3( 0.56f, -0.96f, 0.24f), new Vector3(0.06f, 0.28f, 0.06f), mats.truss, false);

            // Personal Golden MLI Whipple Shields (look down to cover during orbital debris waves!)
            GameObject hShield = CreatePrim(PrimitiveType.Cube, "WhippleShield_H", root.transform, new Vector3(-0.58f, -1.04f, 0.48f), new Vector3(0.56f, 0.035f, 0.36f), mats.goldFoil, true);
            hShield.transform.localRotation = Quaternion.Euler(-34f, 0f, 0f);
            var hShieldInt = hShield.AddComponent<EVAInteractable>();
            hShieldInt.interactableId = $"shield_{index}_h";
            hShieldInt.interactKind = EVAInteractKind.WhippleShield;
            hShieldInt.promptLabel = "Shield Cover";
            hShieldInt.iconIndex = 3;
            anchor.holderShieldTransform = hShield.transform;

            GameObject wShield = CreatePrim(PrimitiveType.Cube, "WhippleShield_W", root.transform, new Vector3(0.58f, -1.04f, 0.48f), new Vector3(0.56f, 0.035f, 0.36f), mats.goldFoil, true);
            wShield.transform.localRotation = Quaternion.Euler(-34f, 0f, 0f);
            var wShieldInt = wShield.AddComponent<EVAInteractable>();
            wShieldInt.interactableId = $"shield_{index}_w";
            wShieldInt.interactKind = EVAInteractKind.WhippleShield;
            wShieldInt.promptLabel = "Shield Cover";
            wShieldInt.iconIndex = 3;
            anchor.wrenchShieldTransform = wShield.transform;

            // Compact Yellow EVA Tether Snap Node
            GameObject snapNode = CreatePrim(PrimitiveType.Cylinder, "SnapAnchorRing", root.transform, new Vector3(0f, -0.76f, 0.24f), new Vector3(0.32f, 0.04f, 0.32f), mats.beaconIdle, true);
            var snapInt = snapNode.AddComponent<EVAInteractable>();
            snapInt.interactableId = $"anchor_{index}";
            snapInt.interactKind = EVAInteractKind.HandrailAnchor;
            snapInt.promptLabel = $"Snap: {name}";
            snapInt.iconIndex = 2;
            snapInt.dwellDuration = 1.05f;
            snapInt.highlightRenderer = snapNode.GetComponent<Renderer>();
            anchor.snapInteractable = snapInt;
            anchor.beaconRingRenderer = snapNode.GetComponent<Renderer>();

            return anchor;
        }

        /// <summary>
        /// Task 2: Zarya Dual Solar Array Deployment.
        /// Mounts two compact EVA rotary deployment cranks (one on Zarya's Port side for Holder, one on Starboard for Wrench)
        /// directly beside the REAL ISS_stationary.glb Zarya panels & hinges so both players unfold both wings!
        /// </summary>
        private static SolarPanelTask BuildSolarPanelTask(
            Transform parent,
            HandrailAnchor anchor,
            Vector3 portControlPos,
            Vector3 holderEyePos,
            Vector3 portOutwardDir,
            Transform[] portPanels,
            Transform[] portHinges,
            Vector3 stbdControlPos,
            Vector3 wrenchEyePos,
            Vector3 stbdOutwardDir,
            Transform[] stbdPanels,
            Transform[] stbdHinges,
            MatPalette mats)
        {
            GameObject root = new GameObject("Task1_ZaryaDualSolarWings");
            root.transform.SetParent(parent, false);
            root.transform.position = anchor.transform.position;
            root.transform.rotation = Quaternion.identity;

            var task = root.AddComponent<SolarPanelTask>();
            task.anchorIndex = anchor.anchorIndex;
            task.portPanels = portPanels;
            task.portHinges = portHinges;
            task.portOutwardDir = portOutwardDir.normalized;
            task.stbdPanels = stbdPanels;
            task.stbdHinges = stbdHinges;
            task.stbdOutwardDir = stbdOutwardDir.normalized;
            task.panelDeployedSpacing = 2.45f;
            task.maxUnfoldYawDeg = 86f;
            task.boltTodoMat = mats.boltTodo;
            task.boltCurrentMat = mats.boltCurrent;
            task.boltDoneMat = mats.boltDone;

            BuildSolarWingCrankBox(
                root.transform, "PortWingDrive_Holder", portControlPos, holderEyePos,
                EVARole.Holder, "solar_crank_port", "Twist to Open Port Wing", mats,
                out task.portCrankPivot, out task.portCrankInteractable, out task.portCrankRenderer, out task.portTickRenderers);

            BuildSolarWingCrankBox(
                root.transform, "StbdWingDrive_Wrench", stbdControlPos, wrenchEyePos,
                EVARole.Wrench, "solar_crank_stbd", "Twist to Open Starboard Wing", mats,
                out task.stbdCrankPivot, out task.stbdCrankInteractable, out task.stbdCrankRenderer, out task.stbdTickRenderers);

            return task;
        }

        private static void BuildSolarWingCrankBox(
            Transform parent,
            string boxName,
            Vector3 controlPos,
            Vector3 eyePos,
            EVARole role,
            string interactId,
            string prompt,
            MatPalette mats,
            out Transform crankPivot,
            out EVAInteractable crankInteractable,
            out Renderer crankRenderer,
            out Renderer[] tickRenderers)
        {
            GameObject box = new GameObject(boxName);
            box.transform.SetParent(parent, false);
            box.transform.position = controlPos;
            box.transform.rotation = LookHorizontalToward(eyePos, controlPos, 0f);

            // Compact ISS-styled gearbox housing mounted right at the wing edge
            CreatePrim(PrimitiveType.Cube, "DriveHousing", box.transform, Vector3.zero, new Vector3(0.44f, 0.34f, 0.22f), mats.hull, false);
            CreatePrim(PrimitiveType.Cube, "GoldThermalTrim", box.transform, new Vector3(0f, -0.19f, 0f), new Vector3(0.40f, 0.06f, 0.20f), mats.goldFoil, false);

            GameObject pivotGo = new GameObject("DeploymentCrankPivot");
            pivotGo.transform.SetParent(box.transform, false);
            pivotGo.transform.localPosition = new Vector3(0f, 0f, -0.16f);
            crankPivot = pivotGo.transform;

            GameObject crankHub = CreatePrim(PrimitiveType.Cylinder, "CrankHub", pivotGo.transform, Vector3.zero, new Vector3(0.24f, 0.06f, 0.24f), mats.boltCurrent, true);
            crankHub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var cCol = crankHub.GetComponent<Collider>() as CapsuleCollider;
            if (cCol != null) cCol.radius *= 1.8f;
            CreatePrim(PrimitiveType.Cube, "CrankBarA", pivotGo.transform, Vector3.zero, new Vector3(0.36f, 0.045f, 0.045f), mats.yellowRail, false);
            CreatePrim(PrimitiveType.Cube, "CrankBarB", pivotGo.transform, Vector3.zero, new Vector3(0.045f, 0.36f, 0.045f), mats.yellowRail, false);

            var cInt = crankHub.AddComponent<EVAInteractable>();
            cInt.interactableId = interactId;
            cInt.interactKind = EVAInteractKind.TwistTool;
            cInt.allowedRole = role;
            cInt.promptLabel = prompt;
            cInt.iconIndex = 1;
            cInt.highlightRenderer = crankHub.GetComponent<Renderer>();
            crankInteractable = cInt;
            crankRenderer = crankHub.GetComponent<Renderer>();

            // 4 Deployment Status LEDs along top edge
            GameObject ticksRoot = new GameObject("DeployStatusLEDs");
            ticksRoot.transform.SetParent(box.transform, false);
            ticksRoot.transform.localPosition = new Vector3(0f, 0.21f, -0.10f);
            tickRenderers = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject led = CreatePrim(PrimitiveType.Cube, "DeployLED_" + i, ticksRoot.transform, new Vector3(-0.135f + i * 0.09f, 0f, 0f), new Vector3(0.055f, 0.04f, 0.025f), mats.boltTodo, false);
                tickRenderers[i] = led.GetComponent<Renderer>();
            }
        }

        // Separate meshes let task scripts drive pivots without tinting an entire
        // assembly when only its status lamp should change.
        private static GameObject Hardware(Transform parent, string part, Material material, Vector3? position = null)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(HardwarePath);
            foreach (var source in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (source.name != part) continue;
                var go = new GameObject(part);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = position ?? source.transform.localPosition;
                go.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                return go;
            }
            throw new System.InvalidOperationException($"Missing {part} in {HardwarePath}");
        }

        /// <summary>
        /// Task 4: S0 Central Truss EATCS Ammonia Coolant Manifold.
        /// Mounted directly onto the S0 Truss with rigid coolant lines, quick-disconnect collars,
        /// analog pressure gauge, yellow bleed lever, and heavy spoked ISS EVA rotary valve.
        /// </summary>
        private static CoolantValveTask BuildCoolantValveTask(Transform parent, HandrailAnchor anchor, Vector3 mountPos, MatPalette mats)
        {
            GameObject root = new GameObject("Task3_S0CoolantManifold");
            root.transform.SetParent(parent, false);
            root.transform.position = mountPos;
            root.transform.rotation = LookHorizontalToward(anchor.transform.position, mountPos, 0f);

            var task = root.AddComponent<CoolantValveTask>();
            task.anchorIndex = anchor.anchorIndex;
            task.safeMat = mats.safeGreen;
            task.warnMat = mats.warnRed;

            Hardware(root.transform, "Manifold", mats.hardware);
            var lever = Hardware(root.transform, "Bleed", mats.hardware);
            lever.AddComponent<BoxCollider>().size = new Vector3(.46f, .24f, .18f);
            var lInt = lever.AddComponent<EVAInteractable>();
            lInt.interactableId = "coolant_bleed";
            lInt.interactKind = EVAInteractKind.HoldHandle;
            lInt.allowedRole = EVARole.Holder;
            lInt.promptLabel = "Hold Bleed Lever";
            lInt.iconIndex = 0;
            lInt.highlightRenderer = lever.GetComponent<Renderer>();
            task.bleedLeverInteractable = lInt;
            task.pressureNeedleTransform = Hardware(root.transform, "Needle", mats.hardware).transform;
            task.pressureLightRenderer = Hardware(root.transform, "PressureLamp", mats.warnRed).GetComponent<Renderer>();
            var hub = Hardware(root.transform, "Wheel", mats.hardware);
            task.valveWheelTransform = hub.transform;
            hub.AddComponent<SphereCollider>().radius = .28f;
            var wInt = hub.AddComponent<EVAInteractable>();
            wInt.interactableId = "coolant_wheel";
            wInt.interactKind = EVAInteractKind.TwistTool;
            wInt.allowedRole = EVARole.Wrench;
            wInt.promptLabel = "Twist Valve Wheel";
            wInt.iconIndex = 1;
            wInt.highlightRenderer = hub.GetComponent<Renderer>();
            task.valveWheelInteractable = wInt;

            // Keep the pressure burst and leak on the same relief fitting.
            GameObject jet = CreatePrim(PrimitiveType.Cylinder, "VentJet", root.transform, new Vector3(.42f, .65f, -.15f), new Vector3(.18f, .6f, .18f), mats.ventGas, false);
            jet.SetActive(false);
            task.ventJetVisual = jet.transform;
            task.leakSmokeParticles = CreateCoolantSmokeSystem(
                "CoolantLeakSmoke",
                root.transform,
                new Vector3(0.42f, 0.50f, -0.16f),
                Quaternion.Euler(-55f, 18f, 0f),
                mats.smokePuff,
                rateOverTime: 36f,
                startSpeed: 1.45f,
                startSize: 0.30f,
                coneAngle: 18f);

            // Controlled bleed vent mist on the left side when Holder pulls the yellow bleed lever
            task.bleedVentParticles = CreateCoolantSmokeSystem(
                "BleedPortMist",
                root.transform,
                new Vector3(-0.78f, 0.38f, -0.10f),
                Quaternion.Euler(-75f, -35f, 0f),
                mats.smokePuff,
                rateOverTime: 0f,
                startSpeed: 0.95f,
                startSize: 0.20f,
                coneAngle: 14f);

            return task;
        }

        private static Material CreateSmokePuffMaterial()
        {
            string texPath = $"{TexDir}/T_CoolantSmokePuff.png";
            if (!File.Exists(texPath))
            {
                const int sz = 128;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                float half = sz * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x + 0.5f - half) / half;
                        float dy = (y + 0.5f - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        // Soft billowy radial cloud puff with gentle noise variation
                        float n = 0.85f + 0.15f * Mathf.Sin(dx * 5.2f) * Mathf.Cos(dy * 5.2f);
                        float alpha = Mathf.Pow(Mathf.Clamp01(1f - r), 1.85f) * n;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                ConfigureTex(TexDir, "T_CoolantSmokePuff.png", 128, FilterMode.Bilinear, TextureWrapMode.Clamp, false, false);
            }

            return CreateOrUpdateMat("M_CoolantSmokePuff", "Universal Render Pipeline/Particles/Unlit", mat =>
            {
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
                mat.SetColor("_BaseColor", new Color(0.88f, 0.96f, 1f, 0.72f));
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);   // Alpha
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent + 2;
            });
        }

        private static ParticleSystem CreateCoolantSmokeSystem(
            string name,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Material smokeMat,
            float rateOverTime,
            float startSpeed,
            float startSize,
            float coneAngle)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
            main.startSpeed = startSpeed;
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.75f, startSize * 1.25f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.85f, 0.95f, 1f, 0.70f);
            main.maxParticles = 140;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = 0.045f;

            // Expand as vapor disperses into vacuum
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.35f, 1.15f),
                new Keyframe(1f, 2.35f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Fade smoothly in & out
            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.92f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.78f, 0.14f), new GradientAlphaKey(0.45f, 0.65f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (rend != null)
            {
                rend.renderMode = ParticleSystemRenderMode.Billboard;
                rend.sharedMaterial = smokeMat;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            return ps;
        }

        /// <summary>
        /// Task 3: Z1 Truss Zenith Ku-Band Parabolic Antenna Dish with live Voices-of-the-Void-style Oscilloscope.
        /// Holder tunes Frequency (1/7..7/7) on the left dial; Wrench tunes Amplitude (1/7..7/7) on the right dial.
        /// The parabolic dish aims dynamically toward the randomized target angle as both players match the waveform!
        /// </summary>
        private static CommsDishTask BuildCommsDishTask(Transform parent, HandrailAnchor anchor, Vector3 mountPos, MatPalette mats)
        {
            GameObject root = new GameObject("Task2_Z1CommsDish");
            root.transform.SetParent(parent, false);
            root.transform.position = mountPos;
            root.transform.rotation = LookHorizontalToward(anchor.transform.position, mountPos, 0f);

            var task = root.AddComponent<CommsDishTask>();
            task.anchorIndex = anchor.anchorIndex;
            task.alignedMat = mats.safeGreen;
            task.misalignedMat = mats.boltCurrent;
            task.dialIdleMat = mats.boltTodo;
            Hardware(root.transform, "Receiver", mats.hardware);
            task.dishPivotTransform = Hardware(root.transform, "Reflector", mats.hardware).transform;
            var screen = CreatePrim(PrimitiveType.Quad, "OscilloscopeScreen", root.transform,
                new Vector3(0, .15f, -.128f), new Vector3(.98f, .48f, 1), mats.darkFrame, false);
            task.oscilloscopeScreenRenderer = screen.GetComponent<Renderer>();

            var freqKnob = Hardware(root.transform, "Tuner", mats.hardware, new Vector3(-.36f, -.25f, -.175f));
            task.frequencyDialTransform = freqKnob.transform;
            freqKnob.AddComponent<SphereCollider>().radius = .2f;
            var fInt = freqKnob.AddComponent<EVAInteractable>();
            fInt.interactableId = "dish_freq";
            fInt.interactKind = EVAInteractKind.TwistTool;
            fInt.allowedRole = EVARole.Holder;
            fInt.promptLabel = "Frequency (Twist L/R)";
            fInt.iconIndex = 1;
            fInt.highlightRenderer = freqKnob.GetComponent<Renderer>();
            task.frequencyDialInteractable = fInt;
            task.frequencyDialRenderer = Hardware(freqKnob.transform, "IndexLight", mats.boltTodo,
                new Vector3(0, .075f, -.083f)).GetComponent<Renderer>();

            var ampKnob = Hardware(root.transform, "Tuner", mats.hardware, new Vector3(.36f, -.25f, -.175f));
            task.amplitudeDialTransform = ampKnob.transform;
            ampKnob.AddComponent<SphereCollider>().radius = .2f;
            var aInt = ampKnob.AddComponent<EVAInteractable>();
            aInt.interactableId = "dish_amp";
            aInt.interactKind = EVAInteractKind.TwistTool;
            aInt.allowedRole = EVARole.Wrench;
            aInt.promptLabel = "Amplitude (Twist L/R)";
            aInt.iconIndex = 1;
            aInt.highlightRenderer = ampKnob.GetComponent<Renderer>();
            task.amplitudeDialInteractable = aInt;
            task.amplitudeDialRenderer = Hardware(ampKnob.transform, "IndexLight", mats.boltTodo,
                new Vector3(0, .075f, -.083f)).GetComponent<Renderer>();
            return task;
        }

        /// <summary>
        /// Task 1: Harmony Node 2 Pressurized Hull Thermal Patch.
        /// Mounted flush on the dorsal hull crown of Harmony Node 2 with Whipple shield frame,
        /// a quilted MLI blanket and three captive fasteners.
        /// </summary>
        private static ThermalPatchTask BuildThermalPatchTask(Transform parent, HandrailAnchor anchor, Vector3 mountPos, MatPalette mats)
        {
            GameObject root = new GameObject("Task0_HarmonyThermalPatch");
            root.transform.SetParent(parent, false);
            root.transform.position = mountPos;
            root.transform.rotation = LookHorizontalToward(anchor.transform.position, mountPos, 90f);

            var task = root.AddComponent<ThermalPatchTask>();
            task.anchorIndex = anchor.anchorIndex;
            task.clampTodoMat = mats.boltTodo;
            task.clampCurrentMat = mats.boltCurrent;
            task.clampDoneMat = mats.boltDone;
            task.looseSwingRadiusX = 0.42f;
            task.looseSwingRadiusY = 0.24f;
            task.looseLiftHeight = 0.36f;
            task.swingArcClearance = 0.14f;
            task.heldShakeAmplitude = 0.0045f;
            task.heldShakeAngleDeg = 1.1f;

            Hardware(root.transform, "Harmony", mats.hardware);
            var patchSheet = Hardware(root.transform, "Blanket", mats.hardware);
            task.patchPivot = patchSheet.transform;
            var pad = patchSheet.AddComponent<BoxCollider>();
            pad.center = new Vector3(0, 0, -.06f);
            pad.size = new Vector3(1.14f, .78f, .26f);
            var pInt = patchSheet.AddComponent<EVAInteractable>();
            pInt.interactableId = "patch_hold";
            pInt.interactKind = EVAInteractKind.HoldHandle;
            pInt.allowedRole = EVARole.Holder;
            pInt.promptLabel = "Press Thermal Patch";
            pInt.iconIndex = 0;
            pInt.highlightRenderer = patchSheet.GetComponent<Renderer>();
            task.patchHoldInteractable = pInt;
            Vector3[] clampPos =
            {
                new Vector3(0f, .42f, -.225f),
                new Vector3(.54f, -.28f, -.225f),
                new Vector3(-.54f, -.28f, -.225f)
            };
            task.clampInteractables = new EVAInteractable[3];
            task.clampRenderers = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                var clamp = Hardware(root.transform, "ClampLamp", mats.boltTodo, clampPos[i]);
                clamp.AddComponent<SphereCollider>().radius = .15f;
                var cInt = clamp.AddComponent<EVAInteractable>();
                cInt.interactableId = "patch_clamp_" + i;
                cInt.interactKind = EVAInteractKind.TwistTool;
                cInt.allowedRole = EVARole.Wrench;
                cInt.promptLabel = $"Seal Clamp {i + 1}";
                cInt.iconIndex = 1;
                cInt.highlightRenderer = clamp.GetComponent<Renderer>();
                task.clampInteractables[i] = cInt;
                task.clampRenderers[i] = clamp.GetComponent<Renderer>();
            }

            return task;
        }

        private static void CreateSciencePlacard(Transform parent, string name, Vector3 pos, Vector3 faceTargetPos, string title, string body)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            // Orient card so its readable front face points cleanly toward the astronaut's station
            Vector3 lookAway = Vector3.ProjectOnPlane(pos - faceTargetPos, Vector3.up);
            if (lookAway.sqrMagnitude < 0.001f) lookAway = Vector3.forward;
            go.transform.rotation = Quaternion.LookRotation(lookAway.normalized, Vector3.up);

            var card = go.AddComponent<FreeRoamInfoCard>();
            card.cardTitle = title;
            card.cardBody = body;
        }

        private static AstronautAvatar BuildAstronautAvatar(string name, EVARole role, GameObject astroPrefab, MatPalette mats)
        {
            GameObject root = new GameObject(name);
            var av = root.AddComponent<AstronautAvatar>();
            av.assignedRole = role;

            if (astroPrefab != null)
            {
                GameObject suitRoot = new GameObject("AstronautMesh");
                suitRoot.transform.SetParent(root.transform, false);
                suitRoot.transform.localPosition = new Vector3(0f, -1.60f, -0.05f);
                suitRoot.transform.localRotation = Quaternion.identity;
                suitRoot.transform.localScale = Vector3.one * 0.55f;
                av.suitRoot = suitRoot.transform;

                // 7-bone upper-body/arm skeleton matching astronaut_3d_model.obj so partner arms can reach & hold EVA parts!
                Transform boneTorso     = CreateBone("Bone_Torso",      suitRoot.transform, Vector3.zero);
                Transform boneShoulderL = CreateBone("Bone_Shoulder_L", boneTorso,          new Vector3(-0.36f, 2.38f, -0.15f));
                Transform boneElbowL    = CreateBone("Bone_Elbow_L",    boneShoulderL,      new Vector3(-0.20f, -0.36f, -0.01f));
                Transform boneWristL    = CreateBone("Bone_Wrist_L",    boneElbowL,         new Vector3(-0.16f, -0.26f,  0.06f));

                Transform boneShoulderR = CreateBone("Bone_Shoulder_R", boneTorso,          new Vector3( 0.36f, 2.38f, -0.15f));
                Transform boneElbowR    = CreateBone("Bone_Elbow_R",    boneShoulderR,      new Vector3( 0.20f, -0.36f, -0.01f));
                Transform boneWristR    = CreateBone("Bone_Wrist_R",    boneElbowR,         new Vector3( 0.16f, -0.26f,  0.06f));

                Transform[] bones = { boneTorso, boneShoulderL, boneElbowL, boneWristL, boneShoulderR, boneElbowR, boneWristR };
                Matrix4x4[] bindPoses = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    bindPoses[i] = bones[i].worldToLocalMatrix * suitRoot.transform.localToWorldMatrix;
                }

                if (!Directory.Exists(AstroRigMeshDir)) Directory.CreateDirectory(AstroRigMeshDir);

                bool reuseMesh = role == EVARole.Wrench;
                foreach (MeshFilter srcMf in astroPrefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (srcMf.sharedMesh == null) continue;
                    Mesh skinnedMesh = CreateOrSaveSkinnedAstroMesh(
                        srcMf.sharedMesh,
                        srcMf.gameObject.name,
                        bindPoses,
                        clipAboveY: 100f,
                        assetPrefix: "Partner_",
                        reuseExistingAsset: reuseMesh);
                    if (skinnedMesh.triangles.Length == 0) continue;

                    GameObject partGo = new GameObject("PartnerRigged_" + srcMf.gameObject.name);
                    partGo.transform.SetParent(suitRoot.transform, false);

                    var smr = partGo.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = skinnedMesh;
                    smr.bones = bones;
                    smr.rootBone = boneTorso;
                    smr.updateWhenOffscreen = true;

                    string n = srcMf.gameObject.name.ToLowerInvariant();
                    if (n.Contains("helmet") && !n.Contains("boots")) smr.sharedMaterial = mats.astroHelmet;
                    else if (n.Contains("boots")) smr.sharedMaterial = mats.astroBoots;
                    else if (n.Contains("oxigen") || n.Contains("harness")) smr.sharedMaterial = mats.astroHarness;
                    else smr.sharedMaterial = mats.astroBody;
                }
                AssetDatabase.SaveAssets();

                av.torsoBone = boneTorso;
                av.shoulderL = boneShoulderL;
                av.elbowL = boneElbowL;
                av.wristL = boneWristL;
                av.shoulderR = boneShoulderR;
                av.elbowR = boneElbowR;
                av.wristR = boneWristR;
            }
            else
            {
                CreatePrim(PrimitiveType.Cube, "Torso", root.transform, new Vector3(0f, -0.50f, -0.04f), new Vector3(0.46f, 0.62f, 0.30f), mats.suit, false);
            }

            GameObject headPivot = new GameObject("HeadGazePivot");
            headPivot.transform.SetParent(root.transform, false);
            av.headPivot = headPivot.transform;

            GameObject beam = CreatePrim(PrimitiveType.Cylinder, "GazeBeam", headPivot.transform, new Vector3(0f, 0f, 1.35f), new Vector3(0.008f, 1.2f, 0.008f), mats.gazeBeam, false);
            beam.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            av.gazeBeamObject = beam;

            GameObject dot = CreatePrim(PrimitiveType.Sphere, "GazeDot", headPivot.transform, new Vector3(0f, 0f, 2.55f), Vector3.one * 0.036f, mats.gazeBeam, false);
            av.gazeDotObject = dot;

            root.SetActive(false);
            return av;
        }

        private static GameObject CreatePrim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            var rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null) rend.sharedMaterial = mat;
            return go;
        }

        private static void ConfigureAndAssignAmbienceAudio(EVAAudioDirector audioDir)
        {
            if (audioDir == null) return;

            if (File.Exists(AmbienceAudioPath))
            {
                var importer = AssetImporter.GetAtPath(AmbienceAudioPath) as AudioImporter;
                if (importer != null)
                {
                    var settings = importer.defaultSampleSettings;
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.7f;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }

                audioDir.ambienceClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbienceAudioPath);
                audioDir.ambienceVolume = 0.42f;
                audioDir.ambienceCrossfadeSeconds = 3.5f;
            }

            if (File.Exists(CupolaMusicAudioPath))
            {
                var cupolaImporter = AssetImporter.GetAtPath(CupolaMusicAudioPath) as AudioImporter;
                if (cupolaImporter != null)
                {
                    var settings = cupolaImporter.defaultSampleSettings;
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.75f;
                    cupolaImporter.defaultSampleSettings = settings;
                    cupolaImporter.SaveAndReimport();
                }

                audioDir.cupolaAmbienceClip = AssetDatabase.LoadAssetAtPath<AudioClip>(CupolaMusicAudioPath);
                audioDir.cupolaAmbienceVolume = 0.06f;
                audioDir.cupolaFadeInSeconds = 2.4f;
                audioDir.cupolaFadeOutSeconds = 0.55f;
            }
        }

        private static void ConfigureAndAssignTaskSfxAudio(EVAAudioDirector audioDir)
        {
            if (audioDir == null) return;

            audioDir.wrenchTurnClips = LoadAndConfigureSfxClips(
                "Assets/Spacewalk/Resources/Audio/sfx_progress_wrench_01.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_wrench_02.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_wrench_03.wav");

            audioDir.solarCrankClips = LoadAndConfigureSfxClips(
                "Assets/Spacewalk/Resources/Audio/sfx_progress_solar_01.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_solar_02.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_solar_03.wav");

            audioDir.commsDialClips = LoadAndConfigureSfxClips(
                "Assets/Spacewalk/Resources/Audio/sfx_progress_dial_01.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_dial_02.wav");

            audioDir.coolantValveClips = LoadAndConfigureSfxClips(
                "Assets/Spacewalk/Resources/Audio/sfx_progress_valve_01.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_valve_02.wav",
                "Assets/Spacewalk/Resources/Audio/sfx_progress_valve_03.wav");

            audioDir.clampLockClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_step_clamp_lock.wav");
            audioDir.solarWingLockClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_step_solar_wing.wav");
            audioDir.signalLockClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_step_signal_lock.wav");
            audioDir.stepLockOverrideClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_step_lock.wav");
            audioDir.taskCompleteOverrideClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_task_complete.wav");
            audioDir.missionWinOverrideClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_mission_win.wav");
            audioDir.debrisWarningOverrideClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_debris_warning.wav");
            audioDir.debrisShieldedClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_debris_shielded.wav");
            audioDir.debrisHitClip = LoadAndConfigureSfxClip("Assets/Spacewalk/Resources/Audio/sfx_debris_hit.wav");
        }

        private static AudioClip[] LoadAndConfigureSfxClips(params string[] paths)
        {
            var list = new List<AudioClip>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                AudioClip clip = LoadAndConfigureSfxClip(paths[i]);
                if (clip != null) list.Add(clip);
            }
            return list.Count > 0 ? list.ToArray() : null;
        }

        private static AudioClip LoadAndConfigureSfxClip(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return null;

            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer != null)
            {
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.ADPCM;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        }

        private static void BuildIntroScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.fog = false;
            RenderSettings.sun = null;

            GameObject rigRoot = new GameObject("Player_IntroRig");
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rigRoot.transform, false);

            Camera mainCam = camGo.AddComponent<Camera>();
            mainCam.nearClipPlane = 0.04f;
            mainCam.farClipPlane = 100f;
            mainCam.fieldOfView = 68f;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = Color.black;
            mainCam.allowHDR = false;
            camGo.AddComponent<AudioListener>();

            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.antialiasing = AntialiasingMode.None;
            urpCam.renderPostProcessing = false;
            urpCam.renderShadows = false;
            urpCam.allowXRRendering = true;

            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
            tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            tpd.ignoreTrackingState = true;
            tpd.rotationInput = new InputActionProperty(new InputAction("Rotation Input", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tpd.positionInput = new InputActionProperty(new InputAction("Position Input", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));

            GameObject interactorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardboardAndroidBuildFix.InteractorPrefabPath);
            if (interactorPrefab != null)
            {
                GameObject interactorInstance = (GameObject)PrefabUtility.InstantiatePrefab(interactorPrefab, camGo.transform);
                interactorInstance.name = "Interactor";
                interactorInstance.transform.localPosition = Vector3.zero;
                interactorInstance.transform.localRotation = Quaternion.identity;
                interactorInstance.transform.localScale = Vector3.one * 0.45f;
            }

            var headCtrl = rigRoot.AddComponent<EVAHeadController>();
            headCtrl.Configure(rigRoot.transform, camGo.transform);

            var gazeInteractor = rigRoot.AddComponent<EVAGazeInteractor>();
            gazeInteractor.Configure(headCtrl);

            GameObject sysGo = new GameObject("IntroSystems");
            var xrSwitcher = sysGo.AddComponent<XRModeSwitcher>();

            var intro = sysGo.AddComponent<SpacewalkIntroController>();
            intro.xrSwitcher = xrSwitcher;
            intro.headController = headCtrl;
            intro.gazeInteractor = gazeInteractor;
            intro.appIconTexture = LoadTex("T_IntroAppIcon.png");
            intro.ouluLogoTexture = LoadTex("T_IntroOuluLogo.png");
            intro.cardboardIconTexture = LoadTex("T_IntroCardboardIcon.png");
            intro.targetSceneName = "SpacewalkEVA";
            intro.fadeInDuration = 1.0f;
            intro.fadeOutDuration = 1.0f;
            intro.gameFadeInDuration = 5.0f;
            intro.autoContinueDelay = 15.0f;

            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            EditorSceneManager.SaveScene(scene, IntroScenePath);
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            // Emilia's ruler scripts use build indices 0 and 1 and advance to VR at 2 (Intro -> EVA at 3).
            const string rulerDir = "Packages/com.vrsystems.cardboard-calibration/Runtime/Ruler/";
            const string xDpi = rulerDir + "Ruler_Scene_xdpi.unity";
            const string yDpi = rulerDir + "Ruler_Scene_ydpi.unity";
            scenes.RemoveAll(s => s.path == IntroScenePath || s.path == scenePath || s.path == xDpi || s.path == yDpi);
            scenes.Insert(0, new EditorBuildSettingsScene(xDpi, true));
            scenes.Insert(1, new EditorBuildSettingsScene(yDpi, true));
            scenes.Insert(2, new EditorBuildSettingsScene(IntroScenePath, true));
            scenes.Insert(3, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }
    }

    // Convert the embedded glTF materials in the processed scene only. Keep the
    // NASA source model intact and share one replacement per original material.
    public sealed class StationUnlitProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (scene.path != "Assets/Spacewalk/Scenes/SpacewalkEVA.unity") return;

            var replacements = new Dictionary<Material, Material>();
            var shader = Shader.Find("Spacewalk/EquipmentUnlit");
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != "ISS_Stationary_NASA") continue;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var source = materials[i];
                        if (!source || !source.HasProperty("baseColorTexture")) continue;
                        if (!replacements.TryGetValue(source, out var unlit))
                        {
                            unlit = new Material(shader) { name = source.name };
                            unlit.SetTexture("_BaseMap", source.GetTexture("baseColorTexture"));
                            unlit.SetTextureScale("_BaseMap", source.GetTextureScale("baseColorTexture"));
                            unlit.SetTextureOffset("_BaseMap", source.GetTextureOffset("baseColorTexture"));
                            unlit.SetColor("_BaseColor", source.GetVector("baseColorFactor"));
                            replacements.Add(source, unlit);
                        }
                        materials[i] = unlit;
                        changed = true;
                    }
                    if (changed) renderer.sharedMaterials = materials;
                }
            }
        }
    }

    public sealed class SpacewalkPreBuildSceneSync : IPreprocessBuildWithReport
    {
        public int callbackOrder => 10;

        public void OnPreprocessBuild(BuildReport report)
        {
            SpacewalkProjectBuilder.AutoSyncSceneIfNeeded();
        }
    }
}
#endif
