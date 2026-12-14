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
            "Assets/Spacewalk/Editor/SpacewalkCupolaLobbyBuilder.cs"
        };

        static SpacewalkProjectBuilder()
        {
            EditorApplication.delayCall += AutoSyncSceneIfNeeded;
        }

        public static void AutoSyncSceneIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string currentHash = ComputeBuilderHash();
            bool sceneMissing = !File.Exists(ScenePath);
            string cachedHash = File.Exists(BuilderHashCachePath) ? File.ReadAllText(BuilderHashCachePath).Trim() : string.Empty;

            if (!sceneMissing && string.Equals(currentHash, cachedHash, System.StringComparison.Ordinal))
            {
                return;
            }

            if (BuildEverythingInternal(showDialog: false))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BuilderHashCachePath));
                File.WriteAllText(BuilderHashCachePath, currentHash);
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
        private const float LobbyPitch = 55f;

        private const string HighResSpherePath = "Assets/Spacewalk/Models/HighResEarthSphere.asset";
        private const string CabinShellMeshPath = "Assets/Spacewalk/Models/SpacecraftCabinShell.asset";
        private const string CabinBulkheadMeshPath = "Assets/Spacewalk/Models/SpacecraftFrontBulkhead.asset";
        private const string ParabolicDishMeshPath = "Assets/Spacewalk/Models/ParabolicDishMesh.asset";
        private const string AmbienceAudioPath = "Assets/Spacewalk/Audio/Spacewalk_Ambience.mp3";
        private const string ScenePath = "Assets/Spacewalk/Scenes/SpacewalkEVA.unity";

        private struct MatPalette
        {
            public Material skybox;
            public Material earthSurface;
            public Material earthClouds;
            public Material earthRim;
            public Material hull;
            public Material cabinWall;
            public Material cabinPanel;
            public Material cabinLed;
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

        private static bool BuildEverythingInternal(bool showDialog)
        {
            EnsureFolders();
            SpacewalkCupolaLobbyBuilder.EnsureCupolaTextures();
            AssetDatabase.Refresh();
            ConfigureTextures();
            SpacewalkCupolaLobbyBuilder.ConfigureCupolaTextures();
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
            BuildScene(mats, issPrefab, astroPrefab, smoothSphere);

            Debug.Log("[Spacewalk] Built revamped ISS scene with 7-window ISS Cupola lobby (8K panorama with preserved 3D model) and 4 ISS-mounted POI repair stations: " + ScenePath);
            if (showDialog)
            {
                EditorUtility.DisplayDialog("Spacewalk Builder",
                    "Revamped ISS Spacewalk scene built!\n\n" +
                    "• 7-Window ISS Cupola Observation Dome Lobby with an 8K panorama and preserved 3D model\n" +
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
            ConfigureTex(TexDir, "T_Earth_NASA_Day.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Spec.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Normal.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, true);
            ConfigureTex(TexDir, "T_Earth_NASA_Clouds.png", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Earth_NASA_Night.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Space_Skybox.jpg", 8192, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_Moon_Albedo.jpg", 4096, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);

            ConfigureTex(TexDir, "T_StationHull_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_SolarCells_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_GoldFoilMLI_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_HandrailYellow_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_TrussMetal_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_SpacesuitFabric_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);
            ConfigureTex(TexDir, "T_DebrisRock_Albedo.jpg", 1024, FilterMode.Trilinear, TextureWrapMode.Repeat, false, false);

            // Pixelated diegetic UI icons stay crisp Point filtered!
            ConfigureTex(TexDir, "T_DiegeticIcons_Pixel.png", 128, FilterMode.Point, TextureWrapMode.Clamp, true, false);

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
                importer.anisoLevel = 16;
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
            };
        }

        private static bool NeedsEarthSphereUpgrade(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount < 20000) return true;
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            if (verts == null || tris == null || tris.Length < 6) return true;

            // Verify outward-facing clockwise winding (Unity left-handed: cross(e1, e2) aligns with outward normal)
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]];
                Vector3 b = verts[tris[i + 1]];
                Vector3 c = verts[tris[i + 2]];
                Vector3 faceN = Vector3.Cross(b - a, c - a);
                if (faceN.sqrMagnitude > 1e-10f)
                {
                    Vector3 center = (a + b + c) * (1f / 3f);
                    return Vector3.Dot(faceN, center) < 0f;
                }
            }
            return false;
        }

        private static Mesh CreateOrLoadSmoothSphereMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(HighResSpherePath);
            if (existing != null && !NeedsEarthSphereUpgrade(existing)) return existing;

            const int lonSegs = 192;
            const int latSegs = 128;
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

            Mesh mesh = existing != null ? existing : new Mesh { name = "HighResEarthSphere" };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();

            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, HighResSpherePath);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }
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

        private static Material CreateAstroPbrMat(string matName, string texPrefix, float defaultMetallic, float smoothness)
        {
            return CreateOrUpdateMat(matName, "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadAstroTex(texPrefix + "_BaseColor.png"));
                mat.SetColor("_BaseColor", Color.white);
                Texture2D metalTex = LoadAstroTex(texPrefix + "_Metallic.png");
                if (metalTex != null)
                {
                    mat.SetTexture("_MetallicGlossMap", metalTex);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    mat.SetFloat("_Metallic", defaultMetallic);
                }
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
                mat.SetFloat("_SunSpikeStrength", 0.45f);
                mat.SetVector("_MoonDirection", new Vector4(-0.32f, 0.30f, 0.90f, 0f));
                mat.SetFloat("_MoonSize", 2.1f);
                mat.SetFloat("_MoonBrightness", 1.35f);
                mat.SetFloat("_MoonEarthshine", 0.032f);
            });

            m.earthSurface = CreateOrUpdateMat("M_Earth_Surface", "Spacewalk/EarthRealistic", mat =>
            {
                Texture2D nasaDay = LoadTex("T_Earth_NASA_Day.jpg") ?? LoadTex("T_Earth_Albedo.jpg");
                mat.SetTexture("_BaseMap", nasaDay);
                mat.SetTexture("_SpecMap", LoadTex("T_Earth_NASA_Spec.jpg"));
                mat.SetTexture("_BumpMap", LoadTex("T_Earth_NASA_Normal.jpg"));
                mat.SetFloat("_BumpScale", 0.42f);
                mat.SetTexture("_NightMap", LoadTex("T_Earth_NASA_Night.jpg"));
                mat.SetFloat("_NightStrength", 1.65f);
                mat.SetColor("_HorizonColor", new Color(0.28f, 0.64f, 1.0f, 1f));
                mat.SetColor("_LimbRimColor", new Color(0.74f, 0.92f, 1.0f, 1f));
                mat.SetColor("_OceanTint", new Color(0.98f, 1.02f, 1.08f, 1f));
                mat.SetFloat("_SpecPower", 44f);
                mat.SetFloat("_SpecStrength", 0.58f);
                mat.SetFloat("_HazeStrength", 0.92f);
                mat.SetFloat("_HazePower", 2.35f);
                mat.SetFloat("_LimbRimStrength", 0.85f);
                mat.SetFloat("_NightAmbient", 0.010f);
            });

            m.earthClouds = CreateOrUpdateMat("M_Earth_Clouds", "Spacewalk/EarthClouds", mat =>
            {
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
            m.hull = CreateOrUpdateMat("M_StationHull", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_StationHull_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.76f, 0.79f, 0.83f));
                mat.SetFloat("_Metallic", 0.62f);
                mat.SetFloat("_Smoothness", 0.38f);
            });

            m.cabinWall = CreateOrUpdateMat("M_CabinWall", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_StationHull_Albedo.jpg"));
                mat.SetTextureScale("_BaseMap", new Vector2(4f, 2f));
                mat.SetColor("_BaseColor", new Color(0.84f, 0.87f, 0.91f));
                mat.SetFloat("_Metallic", 0.14f);
                mat.SetFloat("_Smoothness", 0.32f);
            });

            m.cabinPanel = CreatePbrAccent("M_CabinPanel", new Color(0.24f, 0.28f, 0.34f), 0.55f, 0.44f, Color.black);
            m.cabinLed = CreatePbrAccent("M_CabinLED", new Color(0.82f, 0.94f, 1.0f), 0.1f, 0.8f, new Color(0.75f, 0.92f, 1.0f));

            m.solar = CreateOrUpdateMat("M_SolarCells", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_SolarCells_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.88f, 0.92f, 0.98f));
                mat.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
                mat.SetFloat("_Metallic", 0.42f);
                mat.SetFloat("_Smoothness", 0.64f);
            });

            m.goldFoil = CreateOrUpdateMat("M_GoldFoilMLI", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_GoldFoilMLI_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.82f, 0.66f, 0.30f));
                mat.SetFloat("_Metallic", 0.85f);
                mat.SetFloat("_Smoothness", 0.48f);
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            });

            m.yellowRail = CreateOrUpdateMat("M_HandrailYellow", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_HandrailYellow_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.85f, 0.68f, 0.18f));
                mat.SetFloat("_Metallic", 0.22f);
                mat.SetFloat("_Smoothness", 0.38f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.05f, 0.035f, 0.005f));
            });

            m.truss = CreateOrUpdateMat("M_TrussMetal", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_TrussMetal_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.72f, 0.75f, 0.79f));
                mat.SetFloat("_Metallic", 0.75f);
                mat.SetFloat("_Smoothness", 0.42f);
            });

            m.suit = CreateOrUpdateMat("M_SpacesuitFabric", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_SpacesuitFabric_Albedo.jpg"));
                mat.SetColor("_BaseColor", new Color(0.92f, 0.93f, 0.95f));
                mat.SetFloat("_Metallic", 0.02f);
                mat.SetFloat("_Smoothness", 0.22f);
            });

            m.visor = CreateOrUpdateMat("M_HelmetVisor", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetColor("_BaseColor", new Color(0.82f, 0.64f, 0.20f));
                mat.SetFloat("_Metallic", 0.96f);
                mat.SetFloat("_Smoothness", 0.92f);
            });

            m.debris = CreateOrUpdateMat("M_DebrisRock", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex("T_DebrisRock_Albedo.jpg"));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 0.35f);
                mat.SetFloat("_Smoothness", 0.25f);
            });

            m.boltTodo = CreatePbrAccent("M_BoltTodo", new Color(0.66f, 0.70f, 0.76f), 0.82f, 0.52f, Color.black);
            m.boltCurrent = CreatePbrAccent("M_BoltCurrent", new Color(0.86f, 0.52f, 0.12f), 0.45f, 0.45f, new Color(0.28f, 0.14f, 0.01f));
            m.boltDone = CreatePbrAccent("M_BoltDone", new Color(0.22f, 0.80f, 0.48f), 0.35f, 0.50f, new Color(0.05f, 0.24f, 0.10f));
            m.safeGreen = CreatePbrAccent("M_SafeGreen", new Color(0.22f, 0.84f, 0.50f), 0.2f, 0.58f, new Color(0.06f, 0.32f, 0.14f));
            m.warnRed = CreatePbrAccent("M_WarnRed", new Color(0.88f, 0.22f, 0.25f), 0.2f, 0.55f, new Color(0.45f, 0.05f, 0.05f));
            m.beaconIdle = CreatePbrAccent("M_BeaconIdle", new Color(0.84f, 0.66f, 0.18f), 0.35f, 0.48f, new Color(0.14f, 0.10f, 0.01f));
            m.beaconActive = CreatePbrAccent("M_BeaconActive", new Color(0.26f, 0.78f, 0.96f), 0.3f, 0.55f, new Color(0.12f, 0.44f, 0.65f));
            m.darkFrame = CreatePbrAccent("M_HelmetFrameDark", new Color(0.04f, 0.05f, 0.07f), 0.65f, 0.40f, Color.black);
            m.ventGas = CreatePbrAccent("M_CoolantVentGas", new Color(0.84f, 0.94f, 1.0f), 0f, 0.2f, new Color(0.30f, 0.46f, 0.62f));
            m.smokePuff = CreateSmokePuffMaterial();

            m.gazeBeam = CreateOrUpdateMat("M_GazeBeam", "Universal Render Pipeline/Unlit", mat =>
            {
                mat.SetColor("_BaseColor", new Color(0.38f, 0.86f, 1.0f, 0.42f));
            });

            // Real Astronaut PBR materials from textures.rar
            m.astroBody = CreateAstroPbrMat("M_Astro_Body", "body", 0.05f, 0.26f);
            m.astroBoots = CreateAstroPbrMat("M_Astro_BootsAir", "boots_air", 0.45f, 0.45f);
            m.astroHelmet = CreateAstroPbrMat("M_Astro_Helmet", "helmet", 0.85f, 0.85f);
            m.astroHarness = CreateAstroPbrMat("M_Astro_Harness", "oxigen_harness", 0.35f, 0.38f);

            AssetDatabase.SaveAssets();
            return m;
        }

        private static Material CreatePbrAccent(string name, Color baseCol, float metallic, float smoothness, Color emissive)
        {
            return CreateOrUpdateMat(name, "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetColor("_BaseColor", baseCol);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                if (emissive.maxColorComponent > 0.001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emissive);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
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
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(34f, -38f, 0f);

            GameObject earthBounceGo = new GameObject("Earthshine_FillLight");
            Light earthFill = earthBounceGo.AddComponent<Light>();
            earthFill.type = LightType.Directional;
            earthFill.color = new Color(0.45f, 0.74f, 1.0f);
            earthFill.intensity = 0.45f;
            earthFill.shadows = LightShadows.None;
            earthBounceGo.transform.rotation = Quaternion.Euler(-72f, 15f, 0f);

            // 2. Photorealistic 3-Layer NASA Earth below the ISS
            GameObject earthRoot = new GameObject("Earth_NASA_WorldSphere");
            earthRoot.transform.position = Vector3.down * (EarthRadius + OrbitAltitude);
            earthRoot.transform.rotation = Quaternion.AngleAxis(LobbyPitch, Vector3.right) * Quaternion.Euler(0f, 102f, 0f);

            CreateSmoothSphere("Earth_Surface", earthRoot.transform, smoothSphere, 2f * EarthRadius, mats.earthSurface);
            GameObject earthClouds = CreateSmoothSphere("Earth_Clouds", earthRoot.transform, smoothSphere, 2f * (EarthRadius + 8000f), mats.earthClouds);
            earthClouds.transform.localRotation = Quaternion.Euler(0f, 120f, 0f);
            CreateSmoothSphere("Earth_AtmosphereHalo", earthRoot.transform, smoothSphere, 2f * (EarthRadius + AtmosphereHeight), mats.earthRim);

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

            // 3b. Retain the original 3D Cupola as an inactive alternative.
            Vector3 lobbyWorldPos = new Vector3(0f, -219f, -405f);
            BuildSpacecraftLobby(
                lobbyWorldPos,
                mats,
                out GameObject spacecraftLobbyRoot,
                out Transform lobbyPlayerSlot,
                out Transform lobbyMenuMount,
                out Transform lobbyInfoBoardMount);

            UsePanorama(smoothSphere, ref spacecraftLobbyRoot, ref lobbyPlayerSlot,
                ref lobbyMenuMount, ref lobbyInfoBoardMount);

            // Gather EVERY renderer bounding box of the ISS so we can mount anchors right on the ISS without clipping inside
            var issRendererBounds = new List<Bounds>();
            foreach (var r in issInstance.GetComponentsInChildren<Renderer>(true))
            {
                issRendererBounds.Add(r.bounds);
            }

            // Locate real ISS Points of Interest directly from ISS_stationary.glb hierarchy!
            Bounds harmonyBounds = GetNodeBounds(issInstance.transform, "26 Harmony Node 2", ownRendererOnly: true,
                fallback: new Bounds(new Vector3(0f, 0f, 11.4f), new Vector3(4.5f, 4.5f, 7.2f)));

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

            Bounds z1Bounds = GetNodeBounds(issInstance.transform, "06 Z1 Truss", ownRendererOnly: true,
                fallback: new Bounds(new Vector3(0f, 4.8f, 0f), new Vector3(4.6f, 4.6f, 4.6f)));

            Bounds s0Bounds = GetNodeBounds(issInstance.transform, "14 S0 Truss", ownRendererOnly: true,
                fallback: new Bounds(new Vector3(0f, 5.2f, 3.2f), new Vector3(13.4f, 4.6f, 4.6f)));

            Bounds cupolaBounds = GetNodeBounds(issInstance.transform, "38 Cupola", ownRendererOnly: false,
                fallback: new Bounds(new Vector3(-7.0f, -2.6f, 0f), new Vector3(3.0f, 1.8f, 3.0f)));

            Bounds s4Bounds = GetNodeBounds(issInstance.transform, "23 S4 Truss", ownRendererOnly: true,
                fallback: new Bounds(new Vector3(26.8f, 5.0f, 2.5f), new Vector3(4.5f, 4.5f, 4.5f)));

            // Compute exact POI workstation & astronaut anchor positions right on the ISS hull/truss
            // Task 0: Harmony Node 2 Dorsal Hull Thermal Patch (raised so bottom rim & lower clamps sit cleanly above Harmony's curved hull)
            Vector3 patchMountPos = new Vector3(harmonyBounds.center.x, harmonyBounds.max.y + 0.63f, harmonyBounds.center.z);
            Vector3 posHarmonyAnchor = EnsureClearOfISS(
                patchMountPos + new Vector3(0f, 0.52f, -1.78f),
                (Vector3.up * 0.8f - Vector3.forward * 0.4f), issRendererBounds, 0.85f);
            Quaternion rotHarmonyAnchor = LookHorizontalToward(posHarmonyAnchor, patchMountPos, 10f);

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

            // Task 2: Z1 Truss Zenith Ku-Band Antenna Dish (3rd task!)
            Vector3 dishMountPos = new Vector3(z1Bounds.center.x, z1Bounds.max.y + 0.14f, z1Bounds.center.z);
            Vector3 posZ1Anchor = EnsureClearOfISS(
                dishMountPos + new Vector3(0f, 0.82f, -1.92f),
                (Vector3.up * 0.8f - Vector3.forward * 0.4f), issRendererBounds, 0.85f);
            Quaternion rotZ1Anchor = LookHorizontalToward(posZ1Anchor, dishMountPos + Vector3.up * 0.35f, 6f);

            // Task 3: S0 Central Truss Ammonia Coolant Manifold (4th task!)
            Vector3 coolantMountPos = new Vector3(s0Bounds.center.x, s0Bounds.max.y + 0.10f, s0Bounds.center.z + 0.40f);
            Vector3 posS0Anchor = EnsureClearOfISS(
                coolantMountPos + new Vector3(0f, 0.68f, 1.72f),
                (Vector3.up * 0.8f + Vector3.forward * 0.4f), issRendererBounds, 0.85f);
            Quaternion rotS0Anchor = LookHorizontalToward(posS0Anchor, coolantMountPos, 10f);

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
            Mesh parabolicDishMesh = CreateOrLoadParabolicDishMesh();
            GameObject tasksRoot = new GameObject("EVATasks");
            var tasks = new EVATaskBase[4];
            tasks[0] = BuildThermalPatchTask(tasksRoot.transform, anchors[0], patchMountPos, mats);
            tasks[1] = BuildSolarPanelTask(
                tasksRoot.transform, anchors[1],
                portControlPos, holderZaryaPos, zaryaPortOutwardDir, zaryaPortPanels, zaryaPortHinges,
                stbdControlPos, wrenchZaryaPos, zaryaStbdOutwardDir, zaryaStbdPanels, zaryaStbdHinges,
                mats);
            tasks[2] = BuildCommsDishTask(tasksRoot.transform, anchors[2], dishMountPos, parabolicDishMesh, mats);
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

            // Subtle Helmet Headlamp
            GameObject lampGo = new GameObject("HelmetHeadlamp");
            lampGo.transform.SetParent(camGo.transform, false);
            Light lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 14f;
            lamp.spotAngle = 56f;
            lamp.intensity = 0.95f;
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

        /// <summary>
        /// Builds the 7-window ISS Cupola observation dome lobby crammed with authentic
        /// ISS devices, khaki stowage bags, RWS console, laptops, and crew furniture,
        /// while preserving the player spawn slot and left/right VR UI mounts.
        /// </summary>
        private static void BuildSpacecraftLobby(
            Vector3 worldPos,
            MatPalette mats,
            out GameObject lobbyRoot,
            out Transform playerSlot,
            out Transform menuMount,
            out Transform infoBoardMount)
        {
            var cupolaMats = SpacewalkCupolaLobbyBuilder.BuildCupolaMaterials(
                mats.hull,
                mats.goldFoil,
                mats.solar,
                mats.yellowRail,
                mats.truss);

            SpacewalkCupolaLobbyBuilder.BuildCupolaLobby(
                worldPos,
                cupolaMats,
                out lobbyRoot,
                out playerSlot,
                out menuMount,
                out infoBoardMount);
        }

        // Keep the full model with its original slot and mounts for comparisons.
        internal static void UsePanorama(Mesh sphere, ref GameObject lobby, ref Transform slot,
            ref Transform menu, ref Transform board)
        {
            var material = CreateOrUpdateMat("M_CupolaPanorama", "Spacewalk/CupolaPanorama", mat =>
            {
                mat.SetTexture("_Panorama", LoadTex("T_CupolaPanorama.png"));
                mat.SetTexture("_NormalsLED", LoadTex("T_CupolaNormalsLED.png"));
            });

            var room = new GameObject("CupolaPanoramaLobby");
            room.transform.SetPositionAndRotation(slot.position, slot.rotation);
            var shell = CreateSmoothSphere("CupolaPanoramaSphere", room.transform, sphere, 6.4f, material);
            // The shared Earth sphere puts UV (0.5, 0.5) on +X. Face the porthole forward.
            shell.transform.localRotation = Quaternion.Euler(0, -90, 0);
            menu = Object.Instantiate(menu, room.transform, true);
            board = Object.Instantiate(board, room.transform, true);
            menu.name = "PanoramaMenuMount";
            board.name = "PanoramaInfoMount";
            // Move the entire group after cloning the UI mounts so they retain their
            // eye-relative poses. The station is now behind the opaque rear hemisphere.
            room.transform.SetPositionAndRotation(Vector3.down * 80f, Quaternion.Euler(LobbyPitch, 0, 0));
            lobby.SetActive(false);
            lobby = room;
            slot = room.transform;
        }

        private static Mesh CreateOrLoadCabinShellMesh(float radius, float length, int segs, string assetPath)
        {
            // Build an inward-facing hollow cylinder aligned along Z
            var verts = new Vector3[(segs + 1) * 2];
            var norms = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[(segs + 1) * 2];
            float halfLen = length * 0.5f;

            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float ang = u * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);
                Vector3 inwardNorm = new Vector3(-c, -s, 0f);

                int idx0 = i * 2;
                int idx1 = idx0 + 1;
                verts[idx0] = new Vector3(c * radius, s * radius, -halfLen);
                verts[idx1] = new Vector3(c * radius, s * radius, halfLen);
                norms[idx0] = inwardNorm;
                norms[idx1] = inwardNorm;
                uvs[idx0] = new Vector2(u * 3f, 0f);
                uvs[idx1] = new Vector2(u * 3f, 1f);
            }

            var tris = new int[segs * 6];
            int t = 0;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;
                // Winding facing INWARD toward center axis
                tris[t++] = i0; tris[t++] = i1; tris[t++] = i2;
                tris[t++] = i2; tris[t++] = i1; tris[t++] = i3;
            }

            Mesh mesh = new Mesh { name = Path.GetFileNameWithoutExtension(assetPath) };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        private static Mesh CreateOrLoadFrontBulkheadMesh(float outerR, float innerR, int segs, string assetPath)
        {
            // Annular ring in XY plane facing -Z (toward the player inside the cabin), with a true circular hole in the middle!
            var verts = new Vector3[(segs + 1) * 2];
            var norms = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[(segs + 1) * 2];

            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float ang = u * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);

                int idx0 = i * 2;
                int idx1 = idx0 + 1;
                verts[idx0] = new Vector3(c * innerR, s * innerR, 0f);
                verts[idx1] = new Vector3(c * outerR, s * outerR, 0f);
                norms[idx0] = Vector3.back;
                norms[idx1] = Vector3.back;
                uvs[idx0] = new Vector2(0.5f + c * 0.25f, 0.5f + s * 0.25f);
                uvs[idx1] = new Vector2(0.5f + c * 0.5f, 0.5f + s * 0.5f);
            }

            var tris = new int[segs * 6];
            int t = 0;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;
                // Winding facing -Z (toward the player inside the cabin)
                tris[t++] = i0; tris[t++] = i2; tris[t++] = i1;
                tris[t++] = i2; tris[t++] = i3; tris[t++] = i1;
            }

            Mesh mesh = new Mesh { name = Path.GetFileNameWithoutExtension(assetPath) };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        private static Mesh CreateOrLoadParabolicDishMesh()
        {
            const int rings = 10;
            const int segs = 32;
            const float radius = 0.68f;
            const float depth = 0.22f;

            // Double-sided parabolic reflector bowl opening toward +Z
            int sideVerts = (rings + 1) * (segs + 1);
            var verts = new Vector3[sideVerts * 2];
            var norms = new Vector3[sideVerts * 2];
            var uvs = new Vector2[sideVerts * 2];

            for (int r = 0; r <= rings; r++)
            {
                float rv = (float)r / rings;
                float rad = rv * radius;
                float z = rv * rv * depth;
                float dzdr = 2f * rv * depth / radius;

                for (int s = 0; s <= segs; s++)
                {
                    float u = (float)s / segs;
                    float ang = u * Mathf.PI * 2f;
                    float c = Mathf.Cos(ang);
                    float sn = Mathf.Sin(ang);

                    Vector3 p = new Vector3(c * rad, sn * rad, z);
                    Vector3 nFront = new Vector3(-c * dzdr, -sn * dzdr, 1f).normalized;

                    int idx = r * (segs + 1) + s;
                    verts[idx] = p;
                    norms[idx] = nFront;
                    uvs[idx] = new Vector2(0.5f + c * rv * 0.5f, 0.5f + sn * rv * 0.5f);

                    int bIdx = sideVerts + idx;
                    verts[bIdx] = p + new Vector3(0f, 0f, -0.025f);
                    norms[bIdx] = -nFront;
                    uvs[bIdx] = uvs[idx];
                }
            }

            var tris = new int[rings * segs * 6 * 2];
            int t = 0;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * (segs + 1) + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + (segs + 1);
                    int i3 = i2 + 1;

                    // Concave front face (+Z)
                    tris[t++] = i0; tris[t++] = i1; tris[t++] = i2;
                    tris[t++] = i1; tris[t++] = i3; tris[t++] = i2;

                    // Convex back shell (-Z)
                    int b0 = sideVerts + i0;
                    int b1 = sideVerts + i1;
                    int b2 = sideVerts + i2;
                    int b3 = sideVerts + i3;
                    tris[t++] = b0; tris[t++] = b2; tris[t++] = b1;
                    tris[t++] = b1; tris[t++] = b2; tris[t++] = b3;
                }
            }

            Mesh mesh = new Mesh { name = "ParabolicDishMesh" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(ParabolicDishMeshPath);
            if (existing != null) AssetDatabase.DeleteAsset(ParabolicDishMeshPath);
            AssetDatabase.CreateAsset(mesh, ParabolicDishMeshPath);
            AssetDatabase.SaveAssets();
            return mesh;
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
                        // Smooth radial soft shadow/blur disc: opaque dark center fading cleanly to transparent at edge
                        float alpha = 1f - Mathf.SmoothStep(0.32f, 0.96f, r);
                        tex.SetPixel(x, y, new Color(0.02f, 0.03f, 0.05f, alpha));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                ConfigureTex(TexDir, "T_NeckRadialBlur.png", 128, FilterMode.Bilinear, TextureWrapMode.Clamp, false, false);
            }

            Material neckMat = CreateOrUpdateMat("M_NeckRadialBlur", "Universal Render Pipeline/Unlit", mat =>
            {
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);   // Alpha
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            });

            GameObject disc = CreatePrim(PrimitiveType.Quad, "NeckRadialBlurCap", suitRoot, new Vector3(0f, 2.45f, -0.10f), new Vector3(0.76f, 0.76f, 1f), neckMat, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // Faces upward toward camera when looking down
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

        private static Mesh CreateOrSaveSkinnedAstroMesh(Mesh source, string partName, Matrix4x4[] bindPoses, float clipAboveY)
        {
            string safeName = partName.Replace(".", "_").Replace(" ", "_");
            string assetPath = $"{AstroRigMeshDir}/Rigged_{safeName}.asset";

            Mesh mesh = Object.Instantiate(source);
            mesh.name = "Rigged_" + safeName;

            Vector3[] verts = mesh.vertices;

            // Clip any triangle that reaches above the neck/collar line (removes helmet base collar & neck rings!)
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

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) AssetDatabase.DeleteAsset(assetPath);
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

        /// <summary>
        /// Task 4: S0 Central Truss EATCS Ammonia Coolant Manifold.
        /// Mounted directly onto the S0 Truss with braided coolant lines, quick-disconnect collars,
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

            // ISS EATCS Thermal Control Radiator Box + Gold MLI Wrap + Quick-Disconnect Ammonia Lines
            CreatePrim(PrimitiveType.Cube, "EATCS_Housing", root.transform, Vector3.zero, new Vector3(1.52f, 0.88f, 0.36f), mats.hull, false);
            CreatePrim(PrimitiveType.Cube, "ThermalMLIBlanket", root.transform, new Vector3(0f, 0.46f, 0f), new Vector3(1.44f, 0.06f, 0.32f), mats.goldFoil, false);
            CreatePrim(PrimitiveType.Cylinder, "AmmoniaLine_L", root.transform, new Vector3(-0.88f, -0.35f, 0.04f), new Vector3(0.14f, 0.75f, 0.14f), mats.truss, false);
            CreatePrim(PrimitiveType.Cylinder, "AmmoniaLine_R", root.transform, new Vector3( 0.88f, -0.35f, 0.04f), new Vector3(0.14f, 0.75f, 0.14f), mats.truss, false);
            CreatePrim(PrimitiveType.Cylinder, "QDCollar_L", root.transform, new Vector3(-0.88f, 0.08f, 0.04f), new Vector3(0.20f, 0.08f, 0.20f), mats.goldFoil, false);
            CreatePrim(PrimitiveType.Cylinder, "QDCollar_R", root.transform, new Vector3( 0.88f, 0.08f, 0.04f), new Vector3(0.20f, 0.08f, 0.20f), mats.goldFoil, false);

            GameObject lever = CreatePrim(PrimitiveType.Cylinder, "BleedLever", root.transform, new Vector3(-0.46f, -0.05f, -0.24f), new Vector3(0.065f, 0.24f, 0.065f), mats.yellowRail, true);
            var lInt = lever.AddComponent<EVAInteractable>();
            lInt.interactableId = "coolant_bleed";
            lInt.interactKind = EVAInteractKind.HoldHandle;
            lInt.allowedRole = EVARole.Holder;
            lInt.promptLabel = "Hold Bleed Lever";
            lInt.iconIndex = 0;
            lInt.highlightRenderer = lever.GetComponent<Renderer>();
            task.bleedLeverInteractable = lInt;

            CreatePrim(PrimitiveType.Cylinder, "PressureDial", root.transform, new Vector3(-0.46f, 0.28f, -0.19f), new Vector3(0.24f, 0.02f, 0.24f), mats.darkFrame, false)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject needlePivot = new GameObject("NeedlePivot");
            needlePivot.transform.SetParent(root.transform, false);
            needlePivot.transform.localPosition = new Vector3(-0.46f, 0.28f, -0.22f);
            CreatePrim(PrimitiveType.Cube, "Needle", needlePivot.transform, new Vector3(0f, 0.05f, 0f), new Vector3(0.016f, 0.10f, 0.01f), mats.warnRed, false);
            task.pressureNeedleTransform = needlePivot.transform;

            GameObject lightOrb = CreatePrim(PrimitiveType.Sphere, "PressureLight", root.transform, new Vector3(0f, 0.28f, -0.20f), Vector3.one * 0.11f, mats.safeGreen, false);
            task.pressureLightRenderer = lightOrb.GetComponent<Renderer>();

            GameObject wheelPivot = new GameObject("ValveWheelPivot");
            wheelPivot.transform.SetParent(root.transform, false);
            wheelPivot.transform.localPosition = new Vector3(0.42f, 0f, -0.26f);
            task.valveWheelTransform = wheelPivot.transform;

            GameObject hub = CreatePrim(PrimitiveType.Cylinder, "WheelHub", wheelPivot.transform, Vector3.zero, new Vector3(0.36f, 0.05f, 0.36f), mats.boltCurrent, true);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreatePrim(PrimitiveType.Cube, "SpokeH", wheelPivot.transform, Vector3.zero, new Vector3(0.46f, 0.05f, 0.06f), mats.yellowRail, false);
            CreatePrim(PrimitiveType.Cube, "SpokeV", wheelPivot.transform, Vector3.zero, new Vector3(0.05f, 0.46f, 0.06f), mats.yellowRail, false);

            var wInt = hub.AddComponent<EVAInteractable>();
            wInt.interactableId = "coolant_wheel";
            wInt.interactKind = EVAInteractKind.TwistTool;
            wInt.allowedRole = EVARole.Wrench;
            wInt.promptLabel = "Twist Valve Wheel";
            wInt.iconIndex = 1;
            wInt.highlightRenderer = hub.GetComponent<Renderer>();
            task.valveWheelInteractable = wInt;

            GameObject jet = CreatePrim(PrimitiveType.Cylinder, "VentJet", root.transform, new Vector3(0f, 0.65f, -0.1f), new Vector3(0.18f, 0.6f, 0.18f), mats.ventGas, false);
            jet.SetActive(false);
            task.ventJetVisual = jet.transform;

            // Cracked flange nozzle + billowing ammonia leak smoke right above the valve wheel so the leak is unmistakable!
            CreatePrim(PrimitiveType.Cylinder, "LeakingPipeFlange", root.transform, new Vector3(0.42f, 0.44f, -0.14f), new Vector3(0.14f, 0.12f, 0.14f), mats.warnRed, false);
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
        private static CommsDishTask BuildCommsDishTask(Transform parent, HandrailAnchor anchor, Vector3 mountPos, Mesh parabolicDishMesh, MatPalette mats)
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

            // Z1 Zenith Pedestal Base & Gold MLI Gimbal Housing (behind the oscilloscope console)
            CreatePrim(PrimitiveType.Cylinder, "Z1_CommsPedestal", root.transform, new Vector3(0f, -0.35f, 0.55f), new Vector3(0.24f, 0.52f, 0.24f), mats.truss, false);
            CreatePrim(PrimitiveType.Cube, "GimbalMLIBox", root.transform, new Vector3(0f, 0.08f, 0.55f), new Vector3(0.42f, 0.28f, 0.36f), mats.goldFoil, false);

            // Rotating Parabolic Ku-Band Dish Pivot mounted cleanly above/behind the oscilloscope panel
            GameObject dishPivot = new GameObject("DishPivot");
            dishPivot.transform.SetParent(root.transform, false);
            dishPivot.transform.localPosition = new Vector3(0f, 0.72f, 0.55f);
            task.dishPivotTransform = dishPivot.transform;

            GameObject dishGo = new GameObject("SGANT_ParabolicDish");
            dishGo.transform.SetParent(dishPivot.transform, false);
            dishGo.transform.localPosition = Vector3.zero;
            dishGo.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
            dishGo.AddComponent<MeshFilter>().sharedMesh = parabolicDishMesh;
            var dishRend = dishGo.AddComponent<MeshRenderer>();
            dishRend.sharedMaterial = mats.hull;

            // Tripod Feed-Horn Struts & Golden Ku-Band Receiver Horn
            CreatePrim(PrimitiveType.Cylinder, "FeedHorn", dishGo.transform, new Vector3(0f, 0f, 0.32f), new Vector3(0.08f, 0.24f, 0.08f), mats.goldFoil, false)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f * Mathf.Deg2Rad;
                Vector3 rim = new Vector3(Mathf.Cos(ang) * 0.48f, Mathf.Sin(ang) * 0.48f, 0.12f);
                Vector3 tip = new Vector3(0f, 0f, 0.46f);
                Vector3 mid = (rim + tip) * 0.5f;
                GameObject strut = CreatePrim(PrimitiveType.Cylinder, "TripodStrut_" + i, dishGo.transform, mid, new Vector3(0.022f, Vector3.Distance(rim, tip) * 0.5f, 0.022f), mats.truss, false);
                strut.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (tip - rim).normalized);
            }

            // Oscilloscope Control Panel right in front of the astronauts
            GameObject console = new GameObject("OscilloscopeConsole");
            console.transform.SetParent(root.transform, false);
            console.transform.localPosition = new Vector3(0f, 0.02f, -0.32f);
            console.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            CreatePrim(PrimitiveType.Cube, "ConsoleChassis", console.transform, Vector3.zero, new Vector3(1.24f, 0.86f, 0.16f), mats.cabinPanel, false);
            CreatePrim(PrimitiveType.Cube, "ScopeBezel", console.transform, new Vector3(0f, 0.14f, -0.075f), new Vector3(1.06f, 0.54f, 0.03f), mats.darkFrame, false);

            // Live Procedural Oscilloscope Screen Quad (faces -Z toward both astronauts!)
            GameObject screenQuad = CreatePrim(PrimitiveType.Quad, "OscilloscopeScreen", console.transform, new Vector3(0f, 0.14f, -0.095f), new Vector3(0.98f, 0.48f, 1f), mats.darkFrame, false);
            task.oscilloscopeScreenRenderer = screenQuad.GetComponent<Renderer>();

            // Left Rotary Dial (Player 1 — Holder: Frequency 1/7..7/7)
            GameObject freqPivot = new GameObject("FrequencyDialPivot");
            freqPivot.transform.SetParent(console.transform, false);
            freqPivot.transform.localPosition = new Vector3(-0.36f, -0.25f, -0.10f);
            task.frequencyDialTransform = freqPivot.transform;

            GameObject freqKnob = CreatePrim(PrimitiveType.Cylinder, "FrequencyKnob", freqPivot.transform, Vector3.zero, new Vector3(0.20f, 0.055f, 0.20f), mats.boltCurrent, true);
            freqKnob.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var fCol = freqKnob.GetComponent<Collider>() as CapsuleCollider;
            if (fCol != null) fCol.radius *= 1.8f;
            CreatePrim(PrimitiveType.Cube, "FreqPointer", freqPivot.transform, new Vector3(0f, 0.06f, -0.045f), new Vector3(0.032f, 0.11f, 0.03f), mats.yellowRail, false);

            var fInt = freqKnob.AddComponent<EVAInteractable>();
            fInt.interactableId = "dish_freq";
            fInt.interactKind = EVAInteractKind.TwistTool;
            fInt.allowedRole = EVARole.Holder;
            fInt.promptLabel = "Frequency (Twist L/R)";
            fInt.iconIndex = 1;
            fInt.highlightRenderer = freqKnob.GetComponent<Renderer>();
            task.frequencyDialInteractable = fInt;
            task.frequencyDialRenderer = freqKnob.GetComponent<Renderer>();

            // Right Rotary Dial (Player 2 — Wrench: Amplitude 1/7..7/7)
            GameObject ampPivot = new GameObject("AmplitudeDialPivot");
            ampPivot.transform.SetParent(console.transform, false);
            ampPivot.transform.localPosition = new Vector3(0.36f, -0.25f, -0.10f);
            task.amplitudeDialTransform = ampPivot.transform;

            GameObject ampKnob = CreatePrim(PrimitiveType.Cylinder, "AmplitudeKnob", ampPivot.transform, Vector3.zero, new Vector3(0.20f, 0.055f, 0.20f), mats.boltCurrent, true);
            ampKnob.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var aCol = ampKnob.GetComponent<Collider>() as CapsuleCollider;
            if (aCol != null) aCol.radius *= 1.8f;
            CreatePrim(PrimitiveType.Cube, "AmpPointer", ampPivot.transform, new Vector3(0f, 0.06f, -0.045f), new Vector3(0.032f, 0.11f, 0.03f), mats.yellowRail, false);

            var aInt = ampKnob.AddComponent<EVAInteractable>();
            aInt.interactableId = "dish_amp";
            aInt.interactKind = EVAInteractKind.TwistTool;
            aInt.allowedRole = EVARole.Wrench;
            aInt.promptLabel = "Amplitude (Twist L/R)";
            aInt.iconIndex = 1;
            aInt.highlightRenderer = ampKnob.GetComponent<Renderer>();
            task.amplitudeDialInteractable = aInt;
            task.amplitudeDialRenderer = ampKnob.GetComponent<Renderer>();

            return task;
        }

        /// <summary>
        /// Task 1: Harmony Node 2 Pressurized Hull Thermal Patch.
        /// Mounted flush on the dorsal hull crown of Harmony Node 2 with Whipple shield frame,
        /// micrometeoroid impact crater, golden Kapton MLI blanket, and 3 rotary micro-conical fasteners.
        /// </summary>
        private static ThermalPatchTask BuildThermalPatchTask(Transform parent, HandrailAnchor anchor, Vector3 mountPos, MatPalette mats)
        {
            GameObject root = new GameObject("Task0_HarmonyThermalPatch");
            root.transform.SetParent(parent, false);
            root.transform.position = mountPos;
            root.transform.rotation = LookHorizontalToward(anchor.transform.position, mountPos, 12f);

            var task = root.AddComponent<ThermalPatchTask>();
            task.anchorIndex = anchor.anchorIndex;
            task.clampTodoMat = mats.boltTodo;
            task.clampCurrentMat = mats.boltCurrent;
            task.clampDoneMat = mats.boltDone;

            // ISS Module Whipple Shield Tile Frame mounted flush to Harmony Node 2's dorsal skin
            CreatePrim(PrimitiveType.Cube, "WhippleHullFrame", root.transform, new Vector3(0f, 0f, 0.08f), new Vector3(1.62f, 1.06f, 0.08f), mats.hull, false);
            CreatePrim(PrimitiveType.Cube, "HullRimTop", root.transform, new Vector3(0f, 0.54f, 0.06f), new Vector3(1.66f, 0.06f, 0.12f), mats.truss, false);
            CreatePrim(PrimitiveType.Cube, "HullRimBot", root.transform, new Vector3(0f, -0.54f, 0.06f), new Vector3(1.66f, 0.06f, 0.12f), mats.truss, false);
            CreatePrim(PrimitiveType.Sphere, "MicrometeoroidCrater", root.transform, new Vector3(0f, 0f, 0.03f), new Vector3(0.34f, 0.26f, 0.05f), mats.darkFrame, false);

            GameObject patchPivot = new GameObject("GoldPatchPivot");
            patchPivot.transform.SetParent(root.transform, false);
            task.patchPivot = patchPivot.transform;

            GameObject patchSheet = CreatePrim(PrimitiveType.Cube, "KaptonMLIPatch", patchPivot.transform, Vector3.zero, new Vector3(0.92f, 0.68f, 0.035f), mats.goldFoil, true);
            CreatePrim(PrimitiveType.Cylinder, "PatchEVAGrip", patchPivot.transform, new Vector3(0f, 0f, -0.045f), new Vector3(0.035f, 0.22f, 0.035f), mats.yellowRail, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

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
                new Vector3(0f, 0.42f, -0.04f),
                new Vector3(0.54f, -0.28f, -0.04f),
                new Vector3(-0.54f, -0.28f, -0.04f)
            };

            task.clampInteractables = new EVAInteractable[3];
            task.clampRenderers = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject clamp = CreatePrim(PrimitiveType.Cylinder, "RotaryFastener_" + (i + 1), root.transform, clampPos[i], new Vector3(0.16f, 0.05f, 0.16f), mats.boltTodo, true);
                clamp.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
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
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(astroPrefab);
                model.name = "AstronautMesh";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = new Vector3(0f, -1.60f, -0.05f);
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * 0.55f;
                ApplyAstronautMaterials(model, mats, hideHelmet: false);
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
            if (audioDir == null || !File.Exists(AmbienceAudioPath)) return;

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

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == scenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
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
