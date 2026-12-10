#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Spacewalk.Editor
{
    /// <summary>
    /// Builds the 7-window ISS Cupola observation dome lobby crammed with authentic
    /// spacecraft devices, camera rigs, khaki stowage bags, Robotics Workstation (RWS),
    /// avionics payload racks, rugged laptops, cables/hoses, blue anodized handrails,
    /// and crew furniture.
    ///
    /// Also generates crisp 1024x1024 procedural PBR textures into Assets/Spacewalk/Textures/
    /// whenever those PNGs do not yet exist (so dropping in Nano Banana 3 textures with the
    /// same filenames seamlessly overrides them without touching code).
    /// </summary>
    public static class SpacewalkCupolaLobbyBuilder
    {
        private const string TexDir = "Assets/Spacewalk/Textures";
        private const string MatDir = "Assets/Spacewalk/Materials";
        private const string ModelDir = "Assets/Spacewalk/Models";

        public const string TexCupolaFrameAlbedo = "T_CupolaFrame_Albedo.png";
        public const string TexCupolaFrameNormal = "T_CupolaFrame_Normal.png";
        public const string TexCargoBagAlbedo = "T_CargoBag_Albedo.png";
        public const string TexCargoBagNormal = "T_CargoBag_Normal.png";
        public const string TexAvionicsAlbedo = "T_AvionicsPanel_Albedo.png";
        public const string TexTelemetryScreen = "T_TelemetryScreen_Albedo.png";
        public const string TexDeckGrateAlbedo = "T_CabinDeckGrate_Albedo.png";
        public const string TexDeckGrateNormal = "T_CabinDeckGrate_Normal.png";
        public const string TexAcousticWallAlbedo = "T_AcousticWall_Albedo.png";

        public struct CupolaMaterials
        {
            public Material cupolaFrame;
            public Material cupolaSleeve;
            public Material bronzeRing;
            public Material orangeSleeve;
            public Material silverMetal;
            public Material blueHandrail;
            public Material yellowRail;
            public Material cargoBag;
            public Material blackStrap;
            public Material avionicsRack;
            public Material telemetryScreen;
            public Material deckGrate;
            public Material acousticWall;
            public Material cameraBody;
            public Material whiteLens;
            public Material redAccent;
            public Material blueHose;
            public Material ledWhite;
            public Material ledGreen;
            public Material ledAmber;
            public Material ledCyan;
            public Material glassTint;
            public Material stationHull;
            public Material goldFoil;
            public Material solarCells;
        }

        public static void ForceRegenerateTextures()
        {
            EnsureCupolaTextures(forceOverwrite: true);
            AssetDatabase.Refresh();
            ConfigureCupolaTextures();
            Debug.Log("[Spacewalk] Regenerated all procedural ISS Cupola PBR textures in " + TexDir);
        }

        public static void EnsureCupolaTextures(bool forceOverwrite = false)
        {
            if (!Directory.Exists(TexDir)) Directory.CreateDirectory(TexDir);

            GenerateIfNeeded(TexCupolaFrameAlbedo, TexCupolaFrameNormal, forceOverwrite, GenerateCupolaFrameMaps);
            GenerateIfNeeded(TexCargoBagAlbedo, TexCargoBagNormal, forceOverwrite, GenerateCargoBagMaps);
            GenerateIfNeeded(TexAvionicsAlbedo, null, forceOverwrite, GenerateAvionicsPanelMap);
            GenerateIfNeeded(TexTelemetryScreen, null, forceOverwrite, GenerateTelemetryScreenMap);
            GenerateIfNeeded(TexDeckGrateAlbedo, TexDeckGrateNormal, forceOverwrite, GenerateDeckGrateMaps);
            GenerateIfNeeded(TexAcousticWallAlbedo, null, forceOverwrite, GenerateAcousticWallMap);
        }

        public static void ConfigureCupolaTextures()
        {
            ConfigureTex(TexCupolaFrameAlbedo, 1024, false);
            ConfigureTex(TexCupolaFrameNormal, 1024, true);
            ConfigureTex(TexCargoBagAlbedo, 1024, false);
            ConfigureTex(TexCargoBagNormal, 1024, true);
            ConfigureTex(TexAvionicsAlbedo, 1024, false);
            ConfigureTex(TexTelemetryScreen, 1024, false);
            ConfigureTex(TexDeckGrateAlbedo, 1024, false);
            ConfigureTex(TexDeckGrateNormal, 1024, true);
            ConfigureTex(TexAcousticWallAlbedo, 1024, false);
        }

        public static CupolaMaterials BuildCupolaMaterials(
            Material hullMat,
            Material goldFoilMat,
            Material solarMat,
            Material yellowRailMat,
            Material trussMat)
        {
            CupolaMaterials m = new CupolaMaterials
            {
                stationHull = hullMat,
                goldFoil = goldFoilMat,
                solarCells = solarMat,
                yellowRail = yellowRailMat,
                silverMetal = trussMat
            };

            m.cupolaFrame = CreateOrUpdateMat("M_CupolaFrame", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex(TexCupolaFrameAlbedo));
                mat.SetTextureScale("_BaseMap", new Vector2(1.5f, 1.5f));
                mat.SetColor("_BaseColor", new Color(0.76f, 0.79f, 0.84f));
                mat.SetFloat("_Metallic", 0.78f);
                mat.SetFloat("_Smoothness", 0.56f);
                Texture2D n = LoadTex(TexCupolaFrameNormal);
                if (n != null)
                {
                    mat.SetTexture("_BumpMap", n);
                    mat.SetFloat("_BumpScale", 0.90f);
                    mat.EnableKeyword("_NORMALMAP");
                }
            });

            m.cupolaSleeve = CreatePbr("M_CupolaSleeve", new Color(0.09f, 0.11f, 0.14f), 0.80f, 0.48f, Color.black);
            m.bronzeRing = CreatePbr("M_CupolaBronzeRing", new Color(0.78f, 0.52f, 0.24f), 0.86f, 0.64f, new Color(0.08f, 0.045f, 0.01f));
            m.orangeSleeve = CreatePbr("M_CupolaOrangeSleeve", new Color(0.92f, 0.44f, 0.06f), 0.18f, 0.42f, Color.black);
            m.blueHandrail = CreatePbr("M_CupolaBlueHandrail", new Color(0.11f, 0.44f, 0.78f), 0.68f, 0.56f, new Color(0.01f, 0.04f, 0.08f));

            m.cargoBag = CreateOrUpdateMat("M_CupolaCargoBag", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex(TexCargoBagAlbedo));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 0.02f);
                mat.SetFloat("_Smoothness", 0.18f);
                Texture2D n = LoadTex(TexCargoBagNormal);
                if (n != null)
                {
                    mat.SetTexture("_BumpMap", n);
                    mat.SetFloat("_BumpScale", 0.9f);
                    mat.EnableKeyword("_NORMALMAP");
                }
            });

            m.blackStrap = CreatePbr("M_CupolaBlackStrap", new Color(0.08f, 0.09f, 0.10f), 0.08f, 0.24f, Color.black);

            m.avionicsRack = CreateOrUpdateMat("M_CupolaAvionicsRack", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex(TexAvionicsAlbedo));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 0.48f);
                mat.SetFloat("_Smoothness", 0.40f);
            });

            m.telemetryScreen = CreateOrUpdateMat("M_CupolaTelemetryScreen", "Universal Render Pipeline/Lit", mat =>
            {
                Texture2D tex = LoadTex(TexTelemetryScreen);
                mat.SetTexture("_BaseMap", tex);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 0.05f);
                mat.SetFloat("_Smoothness", 0.82f);
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", tex);
                mat.SetColor("_EmissionColor", new Color(0.95f, 1.05f, 1.15f));
            });

            m.deckGrate = CreateOrUpdateMat("M_CupolaDeckGrate", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex(TexDeckGrateAlbedo));
                mat.SetTextureScale("_BaseMap", new Vector2(2f, 3f));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 0.62f);
                mat.SetFloat("_Smoothness", 0.36f);
                Texture2D n = LoadTex(TexDeckGrateNormal);
                if (n != null)
                {
                    mat.SetTexture("_BumpMap", n);
                    mat.SetFloat("_BumpScale", 0.9f);
                    mat.EnableKeyword("_NORMALMAP");
                }
            });

            m.acousticWall = CreateOrUpdateMat("M_CupolaAcousticWall", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", LoadTex(TexAcousticWallAlbedo));
                mat.SetTextureScale("_BaseMap", new Vector2(5f, 2.5f));
                mat.SetColor("_BaseColor", new Color(0.90f, 0.91f, 0.93f));
                mat.SetFloat("_Metallic", 0.08f);
                mat.SetFloat("_Smoothness", 0.24f);
            });

            m.cameraBody = CreatePbr("M_CupolaCameraBody", new Color(0.09f, 0.10f, 0.12f), 0.62f, 0.48f, Color.black);
            m.whiteLens = CreatePbr("M_CupolaWhiteLens", new Color(0.86f, 0.87f, 0.89f), 0.30f, 0.55f, Color.black);
            m.redAccent = CreatePbr("M_CupolaRedAccent", new Color(0.80f, 0.12f, 0.10f), 0.35f, 0.50f, new Color(0.18f, 0.02f, 0.01f));
            m.blueHose = CreatePbr("M_CupolaBlueHose", new Color(0.18f, 0.56f, 0.88f), 0.18f, 0.45f, Color.black);
            m.ledWhite = CreatePbr("M_CupolaLedWhite", new Color(0.90f, 0.96f, 1.0f), 0.05f, 0.85f, new Color(0.88f, 0.95f, 1.0f) * 1.4f);
            m.ledGreen = CreatePbr("M_CupolaLedGreen", new Color(0.16f, 0.92f, 0.38f), 0.05f, 0.85f, new Color(0.16f, 1.15f, 0.42f));
            m.ledAmber = CreatePbr("M_CupolaLedAmber", new Color(0.98f, 0.68f, 0.12f), 0.05f, 0.85f, new Color(1.15f, 0.72f, 0.10f));
            m.ledCyan = CreatePbr("M_CupolaLedCyan", new Color(0.18f, 0.84f, 1.0f), 0.05f, 0.85f, new Color(0.18f, 0.95f, 1.25f));

            m.glassTint = CreateOrUpdateMat("M_CupolaGlassTint", "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
                mat.SetColor("_BaseColor", new Color(0.75f, 0.88f, 1.0f, 0.06f));
                mat.SetFloat("_Metallic", 0.15f);
                mat.SetFloat("_Smoothness", 0.96f);
            });

            return m;
        }

        // =========================================================================
        // MAIN LOBBY BUILDER
        // =========================================================================
        public static void BuildCupolaLobby(
            Vector3 worldPos,
            CupolaMaterials m,
            out GameObject lobbyRoot,
            out Transform playerSlot,
            out Transform menuMount,
            out Transform infoBoardMount)
        {
            lobbyRoot = new GameObject("SpacecraftLobbyInterior");
            lobbyRoot.transform.position = worldPos;
            lobbyRoot.transform.rotation = Quaternion.identity;

            const float cabinRadius = 2.15f;
            const float rearZ = -2.60f;
            const float cupolaBaseZ = 1.50f;
            const float cupolaFrontZ = 2.82f;
            const float hexBaseR = 2.24f;
            const float hexFrontR = 1.46f;
            const float centralWindowR = 0.86f;

            // 1. Rear Pressurized Cylindrical Module (Z from -2.60 to +1.50)
            float cylLen = cupolaBaseZ - rearZ;
            Mesh cylMesh = CreateInwardCylinderMesh(cabinRadius, cylLen, 48, $"{ModelDir}/CupolaRearCabinShell.asset");
            GameObject cylGo = CreateMeshObj("CabinRearCylinderHull", lobbyRoot.transform, cylMesh, m.acousticWall);
            cylGo.transform.localPosition = new Vector3(0f, 0f, (rearZ + cupolaBaseZ) * 0.5f);

            // 2. Iconic 7-Window ISS Cupola Dome (6 trapezoidal side windows + 1 circular front window)
            GameObject cupolaGroup = new GameObject("ISS_CupolaDome");
            cupolaGroup.transform.SetParent(lobbyRoot.transform, false);

            Mesh adapterMesh = CreateCylinderToHexAdapterMesh(cabinRadius, hexBaseR, cupolaBaseZ, 48, $"{ModelDir}/CupolaAdapterRing.asset");
            CreateMeshObj("CupolaBaseAdapterRing", cupolaGroup.transform, adapterMesh, m.cupolaFrame);

            Mesh sideFrameMesh = CreateCupolaSideWindowsMesh(hexBaseR, cupolaBaseZ, hexFrontR, cupolaFrontZ, 0.19f, 0.17f, $"{ModelDir}/CupolaSideFrames.asset");
            CreateMeshObj("CupolaSideWindowFrames", cupolaGroup.transform, sideFrameMesh, m.cupolaFrame);

            Mesh sideSleevesMesh = CreateCupolaSideWindowSleevesMesh(hexBaseR, cupolaBaseZ, hexFrontR, cupolaFrontZ, 0.19f, 0.17f, 0.18f, $"{ModelDir}/CupolaSideSleeves.asset");
            CreateMeshObj("CupolaSideWindowSleeves", cupolaGroup.transform, sideSleevesMesh, m.cupolaSleeve);

            Mesh frontPlateMesh = CreateCupolaFrontHexPlateMesh(hexFrontR, centralWindowR, cupolaFrontZ, $"{ModelDir}/CupolaFrontHexPlate.asset");
            CreateMeshObj("CupolaFrontHexPlate", cupolaGroup.transform, frontPlateMesh, m.cupolaFrame);

            // Central circular viewport stepped metallic pressure ring + warm bronze inner seal + deep sleeve + 48 bolts + 6 shutter actuators
            Mesh centralSleeveMesh = CreateInwardCylinderMesh(centralWindowR, 0.24f, 48, $"{ModelDir}/CupolaCentralSleeve.asset");
            GameObject centralSleeveGo = CreateMeshObj("CentralViewportSleeve", cupolaGroup.transform, centralSleeveMesh, m.cupolaSleeve);
            centralSleeveGo.transform.localPosition = new Vector3(0f, 0f, cupolaFrontZ + 0.08f);

            // Warm bronze/gold inner pressure seal ring (signature highlight in render 4!)
            Mesh bronzeSealMesh = CreateInwardCylinderMesh(centralWindowR - 0.008f, 0.055f, 48, $"{ModelDir}/CupolaCentralBronzeSeal.asset");
            GameObject bronzeSealGo = CreateMeshObj("CentralViewportBronzeSeal", cupolaGroup.transform, bronzeSealMesh, m.bronzeRing);
            bronzeSealGo.transform.localPosition = new Vector3(0f, 0f, cupolaFrontZ + 0.02f);

            Mesh bezelRingMesh = CreateAnnularRingMesh(centralWindowR + 0.15f, centralWindowR - 0.01f, 48, $"{ModelDir}/CupolaCentralBezel.asset");
            GameObject bezelGo = CreateMeshObj("CentralViewportBezel", cupolaGroup.transform, bezelRingMesh, m.cupolaSleeve);
            bezelGo.transform.localPosition = new Vector3(0f, 0f, cupolaFrontZ - 0.022f);

            // 48 dense socket-head bolts around the central circular window (matching clay renders 1-4)
            for (int i = 0; i < 48; i++)
            {
                float ang = i * (360f / 48f) * Mathf.Deg2Rad;
                Vector3 bp = new Vector3(
                    Mathf.Cos(ang) * (centralWindowR + 0.08f),
                    Mathf.Sin(ang) * (centralWindowR + 0.08f),
                    cupolaFrontZ - 0.034f);
                GameObject bolt = Prim(PrimitiveType.Cylinder, $"CentralBolt_{i}", cupolaGroup.transform, bp, new Vector3(0.020f, 0.014f, 0.020f), m.silverMetal);
                bolt.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            // 6 radial cylindrical manual shutter-actuator barrels at hexagon vertices (30, 90, 150, 210, 270, 330 deg)
            for (int i = 0; i < 6; i++)
            {
                float deg = 30f + i * 60f;
                float rad = deg * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
                Vector3 kp = dir * (centralWindowR + 0.14f) + new Vector3(0f, 0f, cupolaFrontZ - 0.075f);
                GameObject act = new GameObject($"ShutterActuator_{i}");
                act.transform.SetParent(cupolaGroup.transform, false);
                act.transform.localPosition = kp;
                act.transform.localRotation = Quaternion.Euler(0f, 0f, deg - 90f);

                Prim(PrimitiveType.Cube, "MountBlock", act.transform, new Vector3(0f, 0.04f, 0.03f), new Vector3(0.09f, 0.09f, 0.06f), m.cupolaFrame);
                Prim(PrimitiveType.Cylinder, "ActuatorBarrel", act.transform, new Vector3(0f, -0.02f, -0.01f), new Vector3(0.052f, 0.075f, 0.052f), m.silverMetal);
                Prim(PrimitiveType.Cylinder, "EndCap", act.transform, new Vector3(0f, -0.095f, -0.01f), new Vector3(0.058f, 0.012f, 0.058f), m.cupolaSleeve);

                // Small white NASA stencil placard (CUP1_W1..W6)
                Vector3 tabPos = new Vector3(Mathf.Cos(rad + 0.30f) * (centralWindowR + 0.24f), Mathf.Sin(rad + 0.30f) * (centralWindowR + 0.24f), cupolaFrontZ - 0.022f);
                GameObject tab = Prim(PrimitiveType.Cube, $"CupolaStencil_{i}", cupolaGroup.transform, tabPos, new Vector3(0.11f, 0.030f, 0.008f), m.whiteLens);
                tab.transform.localRotation = Quaternion.Euler(0f, 0f, deg + 90f);
            }

            // Milled vertical structural ribbing inside all 6 recessed trapezoidal window sleeves (renders 1-4!)
            BuildTrapezoidalWindowRibs(cupolaGroup.transform, hexBaseR, cupolaBaseZ, hexFrontR, cupolaFrontZ, 0.19f, 0.17f, m);

            // 3. Blue Anodized IVA Handrails along all 6 Cupola diagonal mullions AND hexagonal base perimeter (fisheye photo!)
            for (int i = 0; i < 6; i++)
            {
                float ang = (30f + i * 60f) * Mathf.Deg2Rad;
                Vector3 pBase = new Vector3(Mathf.Cos(ang) * (hexBaseR - 0.14f), Mathf.Sin(ang) * (hexBaseR - 0.14f), cupolaBaseZ + 0.12f);
                Vector3 pFront = new Vector3(Mathf.Cos(ang) * (hexFrontR - 0.08f), Mathf.Sin(ang) * (hexFrontR - 0.08f), cupolaFrontZ - 0.10f);
                Vector3 mid = (pBase + pFront) * 0.5f;
                Vector3 dir = (pFront - pBase).normalized;
                float len = Vector3.Distance(pBase, pFront) * 0.72f;
                Vector3 inward = new Vector3(-Mathf.Cos(ang), -Mathf.Sin(ang), 0f).normalized;

                BuildBlueHandrail(cupolaGroup.transform, $"CupolaMullionRail_{i}", mid + inward * 0.055f, dir, inward, len, m);

                // Hexagonal base perimeter blue handrail segment (visible ringing the base in the fisheye photo!)
                Vector3 bA = HexVertex(i, hexBaseR - 0.12f, cupolaBaseZ + 0.04f);
                Vector3 bB = HexVertex(i + 1, hexBaseR - 0.12f, cupolaBaseZ + 0.04f);
                Vector3 bMid = (bA + bB) * 0.5f;
                Vector3 bInward = new Vector3(-bMid.x, -bMid.y, 0f).normalized;
                BuildBlueHandrail(cupolaGroup.transform, $"CupolaBaseRingRail_{i}", bMid + bInward * 0.06f, (bB - bA).normalized, bInward, Vector3.Distance(bA, bB) * 0.62f, m);
            }

            // 4. Two Sculpted Rounded-Rectangle Padded Khaki Cushions on lower-left arc (exact match to renders 1-4!)
            BuildCurvedCupolaStowageBag(cupolaGroup.transform, centralWindowR + 0.12f, cupolaFrontZ - 0.11f, m);

            // 5. Dual S-Curved Coolant/Pressure Pipes (upper-right ~45 deg & lower-right ~325 deg, exact match to renders 1-4!)
            BuildCentralWindowHoseAssembly(cupolaGroup.transform, centralWindowR + 0.14f, cupolaFrontZ - 0.08f, m);

            // 6. Articulated Cinema Camera on Manfrotto Arm (upper-right) + Giant Black 800mm Telephoto Lens (upper-left, fisheye!)
            BuildManfrottoCinemaCameraRig(cupolaGroup.transform, new Vector3(0.88f, 0.88f, 2.26f), m);
            BuildNasaTelephotoCameraRig(cupolaGroup.transform, new Vector3(-0.92f, 0.86f, 2.20f), m);
            BuildGiantFisheyeTelephotoLens(cupolaGroup.transform, new Vector3(-1.42f, 0.92f, 1.56f), m);
            BuildOverheadBraidedOrangeHose(cupolaGroup.transform, new Vector3(0.18f, 1.44f, 1.88f), m);

            // 8. External Docked Spacecraft & Solar Panel visible outside the lower-right Cupola window (reference photo!)
            BuildExternalDockedModuleProp(cupolaGroup.transform, new Vector3(2.85f, -1.75f, 5.10f), m);

            // 9. Floor Decking (Perforated Grating) + Structural Ribs + Blue/Yellow Foot Restraints
            GameObject deckGroup = new GameObject("DeckAndStructure");
            deckGroup.transform.SetParent(lobbyRoot.transform, false);

            Prim(PrimitiveType.Cube, "CabinFloorDeck", deckGroup.transform, new Vector3(0f, -1.36f, -0.45f), new Vector3(2.85f, 0.08f, 4.35f), m.deckGrate);
            // Starts cleanly at z = +1.726 (just past CabinFloorDeck's +1.725 edge) to prevent coplanar z-fighting.
            Prim(PrimitiveType.Cube, "CupolaFloorExtension", deckGroup.transform, new Vector3(0f, -1.36f, 2.058f), new Vector3(2.10f, 0.08f, 0.664f), m.deckGrate);
            Prim(PrimitiveType.Cube, "FloorRail_L", deckGroup.transform, new Vector3(-0.52f, -1.31f, -0.35f), new Vector3(0.06f, 0.025f, 4.20f), m.silverMetal);
            Prim(PrimitiveType.Cube, "FloorRail_R", deckGroup.transform, new Vector3(0.52f, -1.31f, -0.35f), new Vector3(0.06f, 0.025f, 4.20f), m.silverMetal);

            // Crew Foot Restraint Loops bolted to the deck
            BuildCrewFootRestraint(deckGroup.transform, "FootRestraint_FrontL", new Vector3(-0.34f, -1.30f, 0.65f), 14f, m);
            BuildCrewFootRestraint(deckGroup.transform, "FootRestraint_FrontR", new Vector3(0.34f, -1.30f, 0.65f), -14f, m);
            BuildCrewFootRestraint(deckGroup.transform, "FootRestraint_Mid", new Vector3(0.0f, -1.30f, -0.42f), 0f, m);

            // Overhead Structural Ribs, Air Ducts, LED Light Bars, and Ceiling Blue Handrails
            float[] ribZs = { -2.10f, -1.10f, -0.10f, 0.85f, 1.48f };
            for (int r = 0; r < ribZs.Length; r++)
            {
                float z = ribZs[r];
                Prim(PrimitiveType.Cube, $"CeilingRib_{r}", deckGroup.transform, new Vector3(0f, cabinRadius - 0.14f, z), new Vector3(1.85f, 0.11f, 0.14f), m.cupolaFrame);
                // Side cable-clamp brackets
                Prim(PrimitiveType.Cube, $"CableTray_L_{r}", deckGroup.transform, new Vector3(-1.68f, 1.05f, z), new Vector3(0.16f, 0.12f, 0.18f), m.silverMetal);
                Prim(PrimitiveType.Cube, $"CableTray_R_{r}", deckGroup.transform, new Vector3(1.68f, 1.05f, z), new Vector3(0.16f, 0.12f, 0.18f), m.silverMetal);
            }

            // Overhead LED strips + ceiling ventilation ducts + overhead blue grab rails
            Prim(PrimitiveType.Cube, "OverheadLED_L", deckGroup.transform, new Vector3(-0.62f, cabinRadius - 0.21f, -0.55f), new Vector3(0.08f, 0.03f, 3.60f), m.ledWhite);
            Prim(PrimitiveType.Cube, "OverheadLED_R", deckGroup.transform, new Vector3(0.62f, cabinRadius - 0.21f, -0.55f), new Vector3(0.08f, 0.03f, 3.60f), m.ledWhite);
            Prim(PrimitiveType.Cylinder, "CeilingAirDuct", deckGroup.transform, new Vector3(0f, cabinRadius - 0.26f, -0.65f), new Vector3(0.24f, 1.75f, 0.24f), m.silverMetal)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            BuildBlueHandrail(deckGroup.transform, "CeilingRail_L", new Vector3(-0.88f, 1.76f, -0.50f), Vector3.forward, Vector3.down, 2.80f, m);
            BuildBlueHandrail(deckGroup.transform, "CeilingRail_R", new Vector3(0.88f, 1.76f, -0.50f), Vector3.forward, Vector3.down, 2.80f, m);

            // Long longitudinal cable looms running along upper walls
            BuildCableBundle(deckGroup.transform, "UpperCableLoom_L", new Vector3(-1.72f, 1.02f, -2.35f), new Vector3(-1.72f, 1.02f, 1.40f), m);
            BuildCableBundle(deckGroup.transform, "UpperCableLoom_R", new Vector3(1.72f, 1.02f, -2.35f), new Vector3(1.72f, 1.02f, 1.40f), m);
            BuildCableBundle(deckGroup.transform, "LowerCableLoom_L", new Vector3(-1.46f, -1.24f, -2.35f), new Vector3(-1.26f, -1.24f, 1.55f), m);
            BuildCableBundle(deckGroup.transform, "LowerCableLoom_R", new Vector3(1.46f, -1.24f, -2.35f), new Vector3(1.26f, -1.24f, 1.55f), m);

            // 10. Cupola Robotics Workstation (RWS) Console tucked below the central window
            BuildRoboticsWorkstationConsole(lobbyRoot.transform, new Vector3(0f, -1.04f, 1.94f), m);

            // 11. Crammed Side Avionics Payload Racks (ISPRs), Fold-Out Desks, Laptops, and Cargo Bags
            GameObject clutterGroup = new GameObject("CrammedDevicesAndFurniture");
            clutterGroup.transform.SetParent(lobbyRoot.transform, false);

            // Left & Right ISPR Payload Racks (positioned behind Z = +0.55f so UI mounts at Z = +1.18f stay 100% clear!)
            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Left_Rear", new Vector3(-1.78f, -0.18f, -1.78f), 90f, m);
            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Left_Mid", new Vector3(-1.82f, -0.18f, -0.78f), 90f, m);
            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Left_FwdLow", new Vector3(-1.82f, -0.76f, 0.22f), 90f, m, halfHeight: true);

            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Right_Rear", new Vector3(1.78f, -0.18f, -1.78f), -90f, m);
            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Right_Mid", new Vector3(1.82f, -0.18f, -0.78f), -90f, m);
            BuildAvionicsPayloadRack(clutterGroup.transform, "ISPR_Right_FwdLow", new Vector3(1.82f, -0.76f, 0.22f), -90f, m, halfHeight: true);

            // 3 Articulated Ruggedized ISS Laptops on swing arms
            BuildMountedLaptop(clutterGroup.transform, "ISS_Laptop_LeftMid", new Vector3(-1.42f, -0.26f, -0.42f), new Vector3(0f, 68f, 0f), m);
            BuildMountedLaptop(clutterGroup.transform, "ISS_Laptop_RightMid", new Vector3(1.42f, -0.22f, -0.38f), new Vector3(0f, -68f, 0f), m);
            BuildMountedLaptop(clutterGroup.transform, "ISS_Laptop_RWS_Aux", new Vector3(-0.78f, -0.78f, 1.56f), new Vector3(0f, 34f, 0f), m);

            // Fold-Out Crew Workstation Desks with crammed tools, lens case, tablet, headset, and drink pouches
            BuildCrewWorkstationDesk(clutterGroup.transform, "WorkstationDesk_Left", new Vector3(-1.38f, -0.76f, -1.32f), 90f, m);
            BuildCrewWorkstationDesk(clutterGroup.transform, "WorkstationDesk_Right", new Vector3(1.38f, -0.76f, -1.32f), -90f, m);

            // Collapsible Zero-G Crew Perch / Restraint Seat in rear-left
            BuildZeroGCrewPerch(clutterGroup.transform, new Vector3(-1.05f, -0.88f, -1.98f), 32f, m);

            // Crammed Khaki Cargo Transfer Bags (CTBs) in lower wall bays, floor corners, and overhead stowage
            BuildCargoTransferBag(clutterGroup.transform, "CTB_FloorLeft_1", new Vector3(-1.26f, -1.14f, 0.48f), new Vector3(0f, 18f, 4f), new Vector3(0.46f, 0.34f, 0.36f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_FloorLeft_2", new Vector3(-1.28f, -0.82f, 0.50f), new Vector3(4f, 12f, -6f), new Vector3(0.42f, 0.28f, 0.32f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_FloorRight_1", new Vector3(1.26f, -1.14f, 0.46f), new Vector3(0f, -16f, -4f), new Vector3(0.46f, 0.34f, 0.36f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_FloorRight_2", new Vector3(1.28f, -1.14f, -0.25f), new Vector3(0f, -8f, 0f), new Vector3(0.44f, 0.32f, 0.38f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_Overhead_L1", new Vector3(-1.18f, 1.38f, -1.42f), new Vector3(0f, 8f, -28f), new Vector3(0.48f, 0.28f, 0.42f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_Overhead_L2", new Vector3(-1.18f, 1.38f, -0.58f), new Vector3(0f, -4f, -28f), new Vector3(0.48f, 0.28f, 0.42f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_Overhead_R1", new Vector3(1.18f, 1.38f, -1.42f), new Vector3(0f, -8f, 28f), new Vector3(0.48f, 0.28f, 0.42f), m);
            BuildCargoTransferBag(clutterGroup.transform, "CTB_Overhead_R2", new Vector3(1.18f, 1.38f, -0.58f), new Vector3(0f, 6f, 28f), new Vector3(0.48f, 0.28f, 0.42f), m);

            // Side Wall Blue IVA Handrails
            BuildBlueHandrail(clutterGroup.transform, "WallBlueRail_L", new Vector3(-1.62f, -0.56f, -0.10f), Vector3.forward, Vector3.right, 1.50f, m);
            BuildBlueHandrail(clutterGroup.transform, "WallBlueRail_R", new Vector3(1.62f, -0.56f, -0.10f), Vector3.forward, Vector3.left, 1.50f, m);

            // 12. Rear Airlock Bulkhead + Hatch + Fire Extinguisher + Medical Kit + ECLSS Manifold + Stowed Helmet
            BuildRearAirlockBulkhead(lobbyRoot.transform, cabinRadius, rearZ, m);

            // 12b. Free-Floating 0-G Props (drifting, tumbling, bouncing softly in microgravity!)
            BuildZeroGFloatingProps(lobbyRoot.transform, m);

            // 13. Balanced Interior Lighting (Overhead Cabin Key + Crisp Earthshine Fill from Cupola)
            GameObject keyLightGo = new GameObject("CabinCeilingLight");
            keyLightGo.transform.SetParent(lobbyRoot.transform, false);
            keyLightGo.transform.localPosition = new Vector3(0f, 1.55f, -0.35f);
            Light keyLight = keyLightGo.AddComponent<Light>();
            keyLight.type = LightType.Point;
            keyLight.range = 8.5f;
            keyLight.intensity = 1.45f;
            keyLight.color = new Color(0.95f, 0.97f, 1.0f);
            keyLight.shadows = LightShadows.None;

            GameObject cupolaEarthshineGo = new GameObject("CupolaEarthshineLight");
            cupolaEarthshineGo.transform.SetParent(lobbyRoot.transform, false);
            cupolaEarthshineGo.transform.localPosition = new Vector3(0f, -0.05f, 2.05f);
            Light earthshine = cupolaEarthshineGo.AddComponent<Light>();
            earthshine.type = LightType.Point;
            earthshine.range = 6.2f;
            earthshine.intensity = 1.20f;
            earthshine.color = new Color(0.48f, 0.78f, 1.0f);
            earthshine.shadows = LightShadows.None;

            GameObject rearFillGo = new GameObject("RearAirlockFillLight");
            rearFillGo.transform.SetParent(lobbyRoot.transform, false);
            rearFillGo.transform.localPosition = new Vector3(0f, 0.85f, -1.95f);
            Light rearFill = rearFillGo.AddComponent<Light>();
            rearFill.type = LightType.Point;
            rearFill.range = 5.0f;
            rearFill.intensity = 0.85f;
            rearFill.color = new Color(1.0f, 0.93f, 0.84f);
            rearFill.shadows = LightShadows.None;

            // Disable shadow casting & receiving across all lobby geometry to prevent shadow map flickering
            foreach (var r in lobbyRoot.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            // 14. Player Spawn Slot & Preserved Left/Right VR UI Mounts
            GameObject slotGo = new GameObject("LobbyPlayerSlot");
            slotGo.transform.SetParent(lobbyRoot.transform, false);
            slotGo.transform.localPosition = new Vector3(0f, 0f, -0.45f);
            slotGo.transform.localRotation = Quaternion.identity;
            playerSlot = slotGo.transform;

            GameObject leftMountGo = new GameObject("LobbyMenuMount_Left");
            leftMountGo.transform.SetParent(lobbyRoot.transform, false);
            leftMountGo.transform.localPosition = new Vector3(-1.32f, 0.02f, 1.18f);
            leftMountGo.transform.localRotation = Quaternion.Euler(0f, -44f, 0f);
            menuMount = leftMountGo.transform;

            GameObject rightMountGo = new GameObject("LobbyInfoBoardMount_Right");
            rightMountGo.transform.SetParent(lobbyRoot.transform, false);
            rightMountGo.transform.localPosition = new Vector3(1.32f, 0.02f, 1.18f);
            rightMountGo.transform.localRotation = Quaternion.Euler(0f, 44f, 0f);
            infoBoardMount = rightMountGo.transform;
        }

        // =========================================================================
        // PROP & FURNITURE ASSEMBLIES
        // =========================================================================
        private static void BuildBlueHandrail(Transform parent, string name, Vector3 center, Vector3 axisDir, Vector3 standoffDir, float length, CupolaMaterials m)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = center;
            Quaternion align = Quaternion.LookRotation(axisDir.normalized, standoffDir.normalized);
            root.transform.localRotation = align;

            // Main anodized blue grab bar along local Z
            GameObject bar = Prim(PrimitiveType.Cylinder, "BlueBar", root.transform, Vector3.zero, new Vector3(0.028f, length * 0.5f, 0.028f), m.blueHandrail);
            bar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Machined silver end standoffs & mounting flanges
            float endZ = length * 0.46f;
            for (int s = -1; s <= 1; s += 2)
            {
                Prim(PrimitiveType.Cylinder, s < 0 ? "Collar_A" : "Collar_B", root.transform, new Vector3(0f, 0f, s * endZ), new Vector3(0.036f, 0.03f, 0.036f), m.silverMetal)
                    .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Prim(PrimitiveType.Cube, s < 0 ? "Standoff_A" : "Standoff_B", root.transform, new Vector3(0f, -0.035f, s * endZ), new Vector3(0.032f, 0.07f, 0.045f), m.silverMetal);
            }
        }

        private static void BuildCurvedCupolaStowageBag(Transform parent, float ringRadius, float zPos, CupolaMaterials m)
        {
            GameObject bagGroup = new GameObject("CupolaCurvedStowageBag");
            bagGroup.transform.SetParent(parent, false);

            // Two sculpted plump rounded-rectangle padded cushions along lower-left arc (192° and 236°, matching renders 1-4!)
            float[] segAngles = { 192f, 236f };
            float[] segLengths = { 0.42f, 0.44f };
            for (int i = 0; i < segAngles.Length; i++)
            {
                float rad = segAngles[i] * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * ringRadius, Mathf.Sin(rad) * ringRadius, zPos);
                GameObject seg = new GameObject($"CupolaBolsterCushion_{i}");
                seg.transform.SetParent(bagGroup.transform, false);
                seg.transform.localPosition = pos;
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, segAngles[i] + 90f);

                // Plump rounded cushion body
                Prim(PrimitiveType.Cube, "CushionCore", seg.transform, Vector3.zero, new Vector3(segLengths[i] * 0.86f, 0.20f, 0.15f), m.cargoBag);
                Prim(PrimitiveType.Capsule, "CushionTopRoll", seg.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.11f, segLengths[i] * 0.46f, 0.14f), m.cargoBag)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Prim(PrimitiveType.Capsule, "CushionBotRoll", seg.transform, new Vector3(0f, -0.08f, 0f), new Vector3(0.11f, segLengths[i] * 0.46f, 0.14f), m.cargoBag)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                // Dark seam piping & Velcro mounting strap
                Prim(PrimitiveType.Cube, "Strap", seg.transform, new Vector3(0f, 0f, -0.01f), new Vector3(0.030f, 0.23f, 0.17f), m.blackStrap);
                Prim(PrimitiveType.Cube, "Buckle", seg.transform, new Vector3(0f, 0f, -0.092f), new Vector3(0.042f, 0.042f, 0.018f), m.silverMetal);
            }
        }

        private static void BuildCentralWindowHoseAssembly(Transform parent, float ringRadius, float zPos, CupolaMaterials m)
        {
            GameObject hoseGroup = new GameObject("CupolaDualPipeAssemblies");
            hoseGroup.transform.SetParent(parent, false);

            // Dual S-curved coolant/vent pipes emerging from bolted manifold blocks at upper-right (46°) & lower-right (326°), matching renders 1-4!
            BuildSingleSCurvedPipe(hoseGroup.transform, "UpperRightPipe", 46f, ringRadius, zPos, 1f, m);
            BuildSingleSCurvedPipe(hoseGroup.transform, "LowerRightPipe", 326f, ringRadius, zPos, -1f, m);
        }

        private static void BuildSingleSCurvedPipe(Transform parent, string name, float deg, float ringRadius, float zPos, float ySign, CupolaMaterials m)
        {
            float rad = deg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f) * ySign;
            Vector3 basePos = dir * ringRadius + new Vector3(0f, 0f, zPos);

            GameObject pipe = new GameObject(name);
            pipe.transform.SetParent(parent, false);

            // Bolted rectangular manifold block on the circular ring
            GameObject block = Prim(PrimitiveType.Cube, "ManifoldBlock", pipe.transform, basePos + new Vector3(0f, 0f, 0.03f), new Vector3(0.11f, 0.11f, 0.07f), m.cupolaFrame);
            block.transform.localRotation = Quaternion.Euler(0f, 0f, deg);
            Prim(PrimitiveType.Cylinder, "PortCollar", pipe.transform, basePos + new Vector3(0f, 0f, -0.02f), new Vector3(0.056f, 0.03f, 0.056f), m.silverMetal)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Smooth S-curve waypoints snaking outward to the mullion wall
            Vector3[] pts =
            {
                basePos + new Vector3(0f, 0f, -0.045f),
                basePos + dir * 0.16f + perp * 0.05f + new Vector3(0f, 0f, -0.07f),
                basePos + dir * 0.30f - perp * 0.04f + new Vector3(0f, 0f, -0.14f),
                basePos + dir * 0.48f + perp * 0.03f + new Vector3(0f, 0f, -0.26f),
                basePos + dir * 0.64f + new Vector3(0f, 0f, -0.40f)
            };
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i];
                Vector3 b = pts[i + 1];
                GameObject seg = Prim(PrimitiveType.Cylinder, $"PipeSeg_{i}", pipe.transform, (a + b) * 0.5f, new Vector3(0.032f, Vector3.Distance(a, b) * 0.54f, 0.032f), i < 2 ? m.silverMetal : m.blueHose);
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
                Prim(PrimitiveType.Sphere, $"PipeJoint_{i}", pipe.transform, b, Vector3.one * 0.036f, i < 2 ? m.silverMetal : m.blueHose);
            }
            Prim(PrimitiveType.Cube, "WallFeedthrough", pipe.transform, pts[pts.Length - 1], new Vector3(0.075f, 0.075f, 0.05f), m.cupolaSleeve);
        }

        private static void BuildGiantFisheyeTelephotoLens(Transform parent, Vector3 localPos, CupolaMaterials m)
        {
            // Signature massive matte-black Nikon 800mm telephoto lens strapped to the upper-left Cupola wall (fisheye photo!)
            GameObject lens = new GameObject("GiantTelephotoLens_UpperLeft");
            lens.transform.SetParent(parent, false);
            lens.transform.localPosition = localPos;
            lens.transform.localRotation = Quaternion.Euler(28f, 36f, -42f);

            Prim(PrimitiveType.Cylinder, "MainBarrel", lens.transform, Vector3.zero, new Vector3(0.19f, 0.28f, 0.19f), m.cameraBody);
            Prim(PrimitiveType.Cylinder, "FocusRing_1", lens.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.205f, 0.06f, 0.205f), m.cupolaSleeve);
            Prim(PrimitiveType.Cylinder, "FocusRing_2", lens.transform, new Vector3(0f, -0.09f, 0f), new Vector3(0.202f, 0.045f, 0.202f), m.cupolaSleeve);
            Prim(PrimitiveType.Cylinder, "SilverMountRing", lens.transform, new Vector3(0f, -0.26f, 0f), new Vector3(0.15f, 0.03f, 0.15f), m.silverMetal);
            Prim(PrimitiveType.Cylinder, "LensHood", lens.transform, new Vector3(0f, 0.30f, 0f), new Vector3(0.21f, 0.10f, 0.21f), m.cameraBody);
            Prim(PrimitiveType.Cube, "VelcroMountStrap", lens.transform, new Vector3(0f, 0f, 0.11f), new Vector3(0.24f, 0.045f, 0.04f), m.blackStrap);
        }

        private static void BuildOverheadBraidedOrangeHose(Transform parent, Vector3 localPos, CupolaMaterials m)
        {
            // Braided silver + bright orange-sleeved umbilical cable looping across the upper Cupola (fisheye photo!)
            GameObject hose = new GameObject("OverheadBraidedOrangeHose");
            hose.transform.SetParent(parent, false);
            hose.transform.localPosition = localPos;

            Vector3[] pts =
            {
                new Vector3(-0.34f, 0.12f, -0.06f),
                new Vector3(-0.14f, -0.05f, 0.04f),
                new Vector3(0.08f, -0.08f, 0.08f),
                new Vector3(0.32f, 0.04f, 0.02f),
                new Vector3(0.54f, 0.14f, -0.08f)
            };
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i];
                Vector3 b = pts[i + 1];
                Material segMat = (i == 2) ? m.orangeSleeve : m.silverMetal;
                GameObject seg = Prim(PrimitiveType.Cylinder, $"BraidSeg_{i}", hose.transform, (a + b) * 0.5f, new Vector3(0.036f, Vector3.Distance(a, b) * 0.53f, 0.036f), segMat);
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            }
        }

        private static void BuildTrapezoidalWindowRibs(Transform parent, float rBase, float zBase, float rFront, float zFront, float insetU, float insetV, CupolaMaterials m)
        {
            GameObject ribsRoot = new GameObject("TrapezoidalWindowMilledRibs");
            ribsRoot.transform.SetParent(parent, false);

            for (int f = 0; f < 6; f++)
            {
                Vector3 b0 = HexVertex(f, rBase, zBase);
                Vector3 b1 = HexVertex(f + 1, rBase, zBase);
                Vector3 t0 = HexVertex(f, rFront, zFront);
                Vector3 t1 = HexVertex(f + 1, rFront, zFront);

                Vector3 faceCenter = (b0 + b1 + t0 + t1) * 0.25f;
                Vector3 outward = (faceCenter - new Vector3(0f, 0f, (zBase + zFront) * 0.5f - 0.35f)).normalized;

                Vector3 wb0 = Vector3.Lerp(Vector3.Lerp(b0, b1, insetU), Vector3.Lerp(t0, t1, insetU), insetV);
                Vector3 wb1 = Vector3.Lerp(Vector3.Lerp(b0, b1, 1f - insetU), Vector3.Lerp(t0, t1, 1f - insetU), insetV);
                Vector3 wt0 = Vector3.Lerp(Vector3.Lerp(b0, b1, insetU), Vector3.Lerp(t0, t1, insetU), 1f - insetV);
                Vector3 wt1 = Vector3.Lerp(Vector3.Lerp(b0, b1, 1f - insetU), Vector3.Lerp(t0, t1, 1f - insetU), 1f - insetV);

                Vector3 edgeRight = (wb1 - wb0).normalized;
                Vector3 edgeUp = (wt0 - wb0).normalized;
                Quaternion faceRot = Quaternion.LookRotation(outward, edgeUp);

                // 9 milled vertical structural ribs along the outer-base edge of each window recess (renders 1-4!)
                for (int r = 1; r <= 9; r++)
                {
                    float t = Mathf.Lerp(0.14f, 0.86f, (r - 1f) / 8f);
                    Vector3 posBase = Vector3.Lerp(wb0, wb1, t) + outward * 0.085f + edgeUp * 0.018f;
                    GameObject rib = Prim(PrimitiveType.Cube, $"Win{f}_RibB_{r}", ribsRoot.transform, posBase, new Vector3(0.018f, 0.036f, 0.14f), m.cupolaSleeve);
                    rib.transform.localRotation = faceRot;

                    Vector3 posTop = Vector3.Lerp(wt0, wt1, t) + outward * 0.085f - edgeUp * 0.018f;
                    GameObject ribT = Prim(PrimitiveType.Cube, $"Win{f}_RibT_{r}", ribsRoot.transform, posTop, new Vector3(0.016f, 0.030f, 0.14f), m.cupolaSleeve);
                    ribT.transform.localRotation = faceRot;
                }
            }
        }

        private static void BuildManfrottoCinemaCameraRig(Transform parent, Vector3 mountPos, CupolaMaterials m)
        {
            GameObject rig = new GameObject("ManfrottoCinemaCameraRig");
            rig.transform.SetParent(parent, false);
            rig.transform.localPosition = mountPos;

            // Clamp + articulated Manfrotto magic arm with silver locking discs
            Prim(PrimitiveType.Cube, "MullionClamp", rig.transform, new Vector3(0.14f, 0.06f, -0.08f), new Vector3(0.07f, 0.09f, 0.09f), m.cameraBody);
            GameObject arm1 = Prim(PrimitiveType.Cylinder, "ManfrottoArm_1", rig.transform, new Vector3(0.05f, 0.08f, -0.14f), new Vector3(0.026f, 0.14f, 0.026f), m.cameraBody);
            arm1.transform.localRotation = Quaternion.Euler(22f, 0f, 75f);
            Prim(PrimitiveType.Cylinder, "ElbowLockDisc", rig.transform, new Vector3(-0.08f, 0.12f, -0.18f), new Vector3(0.068f, 0.024f, 0.068f), m.silverMetal);
            GameObject arm2 = Prim(PrimitiveType.Cylinder, "ManfrottoArm_2", rig.transform, new Vector3(-0.08f, 0.03f, -0.12f), new Vector3(0.024f, 0.11f, 0.024f), m.cameraBody);
            arm2.transform.localRotation = Quaternion.Euler(30f, 0f, 12f);

            // Cinema camera chassis (RED/Nikon-style) aimed slightly downward/outward through the right/central window
            GameObject cam = new GameObject("CinemaCameraBody");
            cam.transform.SetParent(rig.transform, false);
            cam.transform.localPosition = new Vector3(-0.06f, -0.08f, -0.02f);
            cam.transform.localRotation = Quaternion.Euler(14f, 22f, -12f);

            Prim(PrimitiveType.Cube, "BodyChassis", cam.transform, Vector3.zero, new Vector3(0.18f, 0.16f, 0.24f), m.cameraBody);
            Prim(PrimitiveType.Cube, "TopHandle", cam.transform, new Vector3(0f, 0.11f, -0.01f), new Vector3(0.045f, 0.032f, 0.19f), m.cameraBody);
            Prim(PrimitiveType.Cube, "SideMonitor", cam.transform, new Vector3(-0.105f, 0.01f, -0.02f), new Vector3(0.018f, 0.09f, 0.13f), m.telemetryScreen);
            Prim(PrimitiveType.Sphere, "RecordButton", cam.transform, new Vector3(-0.095f, 0.05f, 0.06f), Vector3.one * 0.024f, m.redAccent);
            // Cinema prime lens + matte box hood
            GameObject lens = Prim(PrimitiveType.Cylinder, "CinemaLens", cam.transform, new Vector3(0f, 0f, 0.18f), new Vector3(0.115f, 0.09f, 0.115f), m.cameraBody);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject lensRing = Prim(PrimitiveType.Cylinder, "FocusRingSilver", cam.transform, new Vector3(0f, 0f, 0.20f), new Vector3(0.122f, 0.015f, 0.122f), m.silverMetal);
            lensRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cube, "MatteBox", cam.transform, new Vector3(0f, 0f, 0.27f), new Vector3(0.16f, 0.12f, 0.055f), m.cameraBody);
        }

        private static void BuildNasaTelephotoCameraRig(Transform parent, Vector3 mountPos, CupolaMaterials m)
        {
            GameObject rig = new GameObject("NasaTelephotoCameraRig");
            rig.transform.SetParent(parent, false);
            rig.transform.localPosition = mountPos;

            // Clamp + short articulated arm
            Prim(PrimitiveType.Cube, "Clamp", rig.transform, new Vector3(-0.10f, 0.05f, -0.06f), new Vector3(0.06f, 0.08f, 0.08f), m.cameraBody);
            GameObject arm = Prim(PrimitiveType.Cylinder, "Arm", rig.transform, new Vector3(-0.02f, 0.02f, -0.08f), new Vector3(0.024f, 0.11f, 0.024f), m.silverMetal);
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, 65f);

            GameObject dslr = new GameObject("DSLR_Telephoto");
            dslr.transform.SetParent(rig.transform, false);
            dslr.transform.localPosition = new Vector3(0.06f, -0.04f, -0.02f);
            dslr.transform.localRotation = Quaternion.Euler(16f, -18f, 10f);

            Prim(PrimitiveType.Cube, "DSLRBody", dslr.transform, Vector3.zero, new Vector3(0.15f, 0.13f, 0.10f), m.cameraBody);
            Prim(PrimitiveType.Cube, "ViewfinderHump", dslr.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.065f, 0.04f, 0.08f), m.cameraBody);
            // Iconic white NASA 400mm telephoto barrel with red stripe
            GameObject barrel = Prim(PrimitiveType.Cylinder, "WhiteTelephotoBarrel", dslr.transform, new Vector3(0f, 0f, 0.21f), new Vector3(0.11f, 0.18f, 0.11f), m.whiteLens);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject redRing = Prim(PrimitiveType.Cylinder, "TelephotoRedRing", dslr.transform, new Vector3(0f, 0f, 0.34f), new Vector3(0.115f, 0.012f, 0.115f), m.redAccent);
            redRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject grip = Prim(PrimitiveType.Cylinder, "RubberGrip", dslr.transform, new Vector3(0f, 0f, 0.18f), new Vector3(0.116f, 0.055f, 0.116f), m.cameraBody);
            grip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private static void BuildExternalDockedModuleProp(Transform parent, Vector3 localPos, CupolaMaterials m)
        {
            GameObject ext = new GameObject("ExternalDockedSpacecraftView");
            ext.transform.SetParent(parent, false);
            ext.transform.localPosition = localPos;
            ext.transform.localRotation = Quaternion.Euler(18f, -38f, 24f);

            // Docked Soyuz/Progress-style cylindrical spacecraft body visible through the lower-right Cupola window
            GameObject body = Prim(PrimitiveType.Cylinder, "DockedModuleHull", ext.transform, Vector3.zero, new Vector3(0.95f, 1.35f, 0.95f), m.stationHull);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cylinder, "ThermalWrap", ext.transform, new Vector3(0f, 0f, 0.35f), new Vector3(0.98f, 0.55f, 0.98f), m.goldFoil)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cylinder, "DockingCollar", ext.transform, new Vector3(0f, 0f, -1.40f), new Vector3(0.68f, 0.16f, 0.68f), m.silverMetal)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            // Solar array wing extending to the side
            Prim(PrimitiveType.Cube, "SolarWingStrut", ext.transform, new Vector3(-1.35f, 0.15f, 0.10f), new Vector3(1.85f, 0.05f, 0.05f), m.silverMetal);
            Prim(PrimitiveType.Cube, "SolarWingPanel", ext.transform, new Vector3(-1.55f, 0.15f, 0.10f), new Vector3(1.65f, 0.025f, 0.72f), m.solarCells);
        }

        private static void BuildRoboticsWorkstationConsole(Transform parent, Vector3 localPos, CupolaMaterials m)
        {
            GameObject rws = new GameObject("CupolaRoboticsWorkstation_RWS");
            rws.transform.SetParent(parent, false);
            rws.transform.localPosition = localPos;

            // Main angled dark-anodized console chassis
            Prim(PrimitiveType.Cube, "RWS_BasePedestal", rws.transform, new Vector3(0f, -0.18f, 0.08f), new Vector3(0.86f, 0.30f, 0.36f), m.cupolaFrame);
            GameObject topDeck = Prim(PrimitiveType.Cube, "RWS_ControlDeck", rws.transform, new Vector3(0f, 0.01f, -0.02f), new Vector3(0.94f, 0.09f, 0.44f), m.avionicsRack);
            topDeck.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);

            // 3 Tilted Cupola Telemetry Monitors
            float[] monXs = { -0.28f, 0f, 0.28f };
            float[] monYaws = { 16f, 0f, -16f };
            for (int i = 0; i < 3; i++)
            {
                GameObject mon = new GameObject($"RWS_Monitor_{i}");
                mon.transform.SetParent(rws.transform, false);
                mon.transform.localPosition = new Vector3(monXs[i], 0.17f, 0.14f - Mathf.Abs(monXs[i]) * 0.15f);
                mon.transform.localRotation = Quaternion.Euler(-18f, monYaws[i], 0f);
                Prim(PrimitiveType.Cube, "Bezel", mon.transform, Vector3.zero, new Vector3(0.24f, 0.17f, 0.026f), m.cameraBody);
                Prim(PrimitiveType.Cube, "Screen", mon.transform, new Vector3(0f, 0f, -0.015f), new Vector3(0.215f, 0.145f, 0.004f), m.telemetryScreen);
            }

            // Left Translational T-Handle Hand Controller (Canadarm2)
            Prim(PrimitiveType.Cylinder, "THC_Base", rws.transform, new Vector3(-0.34f, 0.07f, -0.09f), new Vector3(0.085f, 0.03f, 0.085f), m.cameraBody);
            Prim(PrimitiveType.Cylinder, "THC_Stem", rws.transform, new Vector3(-0.34f, 0.14f, -0.09f), new Vector3(0.024f, 0.06f, 0.024f), m.silverMetal);
            Prim(PrimitiveType.Cube, "THC_Grip", rws.transform, new Vector3(-0.34f, 0.20f, -0.09f), new Vector3(0.11f, 0.032f, 0.032f), m.cameraBody);

            // Right Rotational Pistol-Grip Hand Controller (Canadarm2)
            Prim(PrimitiveType.Cylinder, "RHC_Base", rws.transform, new Vector3(0.34f, 0.07f, -0.09f), new Vector3(0.085f, 0.03f, 0.085f), m.cameraBody);
            GameObject grip = Prim(PrimitiveType.Cylinder, "RHC_Joystick", rws.transform, new Vector3(0.34f, 0.16f, -0.08f), new Vector3(0.034f, 0.085f, 0.034f), m.cameraBody);
            grip.transform.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            Prim(PrimitiveType.Sphere, "RHC_TriggerCap", rws.transform, new Vector3(0.34f, 0.24f, -0.095f), Vector3.one * 0.028f, m.redAccent);

            // Status LED strip across center console
            Prim(PrimitiveType.Cube, "LED_G1", rws.transform, new Vector3(-0.08f, 0.07f, -0.14f), new Vector3(0.028f, 0.012f, 0.012f), m.ledGreen);
            Prim(PrimitiveType.Cube, "LED_G2", rws.transform, new Vector3(-0.02f, 0.07f, -0.14f), new Vector3(0.028f, 0.012f, 0.012f), m.ledGreen);
            Prim(PrimitiveType.Cube, "LED_C1", rws.transform, new Vector3(0.04f, 0.07f, -0.14f), new Vector3(0.028f, 0.012f, 0.012f), m.ledCyan);
            Prim(PrimitiveType.Cube, "LED_A1", rws.transform, new Vector3(0.10f, 0.07f, -0.14f), new Vector3(0.028f, 0.012f, 0.012f), m.ledAmber);
        }

        private static void BuildAvionicsPayloadRack(Transform parent, string name, Vector3 localPos, float yRot, CupolaMaterials m, bool halfHeight = false)
        {
            GameObject rack = new GameObject(name);
            rack.transform.SetParent(parent, false);
            rack.transform.localPosition = localPos;
            rack.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            float h = halfHeight ? 0.92f : 1.78f;
            Prim(PrimitiveType.Cube, "RackChassis", rack.transform, Vector3.zero, new Vector3(0.92f, h, 0.26f), m.cupolaFrame);
            Prim(PrimitiveType.Cube, "AvionicsFace", rack.transform, new Vector3(0f, 0f, 0.132f), new Vector3(0.86f, h - 0.08f, 0.014f), m.avionicsRack);

            // Vertical aluminum rack rails + protruding drawer grab handles + status LEDs
            Prim(PrimitiveType.Cube, "Rail_L", rack.transform, new Vector3(-0.44f, 0f, 0.145f), new Vector3(0.036f, h, 0.032f), m.silverMetal);
            Prim(PrimitiveType.Cube, "Rail_R", rack.transform, new Vector3(0.44f, 0f, 0.145f), new Vector3(0.036f, h, 0.032f), m.silverMetal);

            int drawers = halfHeight ? 2 : 4;
            for (int d = 0; d < drawers; d++)
            {
                float y = -h * 0.36f + d * (h * 0.72f / Mathf.Max(1, drawers - 1));
                Prim(PrimitiveType.Cube, $"DrawerBar_{d}", rack.transform, new Vector3(0f, y, 0.165f), new Vector3(0.44f, 0.022f, 0.025f), m.silverMetal);
                Material ledMat = (d % 3 == 0) ? m.ledGreen : (d % 3 == 1 ? m.ledCyan : m.ledAmber);
                Prim(PrimitiveType.Cube, $"StatusLED_{d}", rack.transform, new Vector3(0.32f, y + 0.08f, 0.148f), new Vector3(0.045f, 0.016f, 0.012f), ledMat);
            }
        }

        private static void BuildMountedLaptop(Transform parent, string name, Vector3 localPos, Vector3 eulerRot, CupolaMaterials m)
        {
            GameObject laptop = new GameObject(name);
            laptop.transform.SetParent(parent, false);
            laptop.transform.localPosition = localPos;
            laptop.transform.localRotation = Quaternion.Euler(eulerRot);

            // Swing-out articulating arm back to wall
            Prim(PrimitiveType.Cylinder, "MountArm", laptop.transform, new Vector3(0f, -0.05f, -0.14f), new Vector3(0.024f, 0.14f, 0.024f), m.silverMetal)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Base keyboard deck (ThinkPad-style matte black)
            Prim(PrimitiveType.Cube, "KeyboardDeck", laptop.transform, Vector3.zero, new Vector3(0.34f, 0.022f, 0.24f), m.cameraBody);
            Prim(PrimitiveType.Cube, "KeyboardInset", laptop.transform, new Vector3(0f, 0.013f, -0.01f), new Vector3(0.29f, 0.005f, 0.14f), m.cupolaSleeve);
            Prim(PrimitiveType.Sphere, "TrackPoint", laptop.transform, new Vector3(0f, 0.018f, -0.01f), Vector3.one * 0.014f, m.redAccent);

            // Open hinged display lid
            GameObject lid = new GameObject("DisplayLid");
            lid.transform.SetParent(laptop.transform, false);
            lid.transform.localPosition = new Vector3(0f, 0.115f, -0.125f);
            lid.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
            Prim(PrimitiveType.Cube, "LidBack", lid.transform, Vector3.zero, new Vector3(0.34f, 0.22f, 0.016f), m.cameraBody);
            Prim(PrimitiveType.Cube, "ScreenFace", lid.transform, new Vector3(0f, 0f, 0.010f), new Vector3(0.31f, 0.19f, 0.004f), m.telemetryScreen);
        }

        private static void BuildCrewWorkstationDesk(Transform parent, string name, Vector3 localPos, float yRot, CupolaMaterials m)
        {
            GameObject desk = new GameObject(name);
            desk.transform.SetParent(parent, false);
            desk.transform.localPosition = localPos;
            desk.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            // Fold-out aluminum table top + diagonal support struts
            Prim(PrimitiveType.Cube, "TableTop", desk.transform, Vector3.zero, new Vector3(0.84f, 0.035f, 0.42f), m.silverMetal);
            Prim(PrimitiveType.Cube, "BungeeRail", desk.transform, new Vector3(0f, 0.028f, 0.18f), new Vector3(0.80f, 0.015f, 0.015f), m.blackStrap);
            GameObject strutL = Prim(PrimitiveType.Cylinder, "Strut_L", desk.transform, new Vector3(-0.34f, -0.22f, -0.04f), new Vector3(0.022f, 0.28f, 0.022f), m.silverMetal);
            strutL.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);
            GameObject strutR = Prim(PrimitiveType.Cylinder, "Strut_R", desk.transform, new Vector3(0.34f, -0.22f, -0.04f), new Vector3(0.022f, 0.28f, 0.022f), m.silverMetal);
            strutR.transform.localRotation = Quaternion.Euler(34f, 0f, 0f);

            // Clutter item 1: Rugged Tablet + Checklist Binder strapped down
            Prim(PrimitiveType.Cube, "CrewTablet", desk.transform, new Vector3(-0.24f, 0.028f, 0.02f), new Vector3(0.22f, 0.014f, 0.16f), m.cameraBody);
            Prim(PrimitiveType.Cube, "CrewTabletScreen", desk.transform, new Vector3(-0.24f, 0.036f, 0.02f), new Vector3(0.19f, 0.004f, 0.13f), m.telemetryScreen);

            // Clutter item 2: Foam-lined Camera Lens Case with 2 spare lenses
            Prim(PrimitiveType.Cube, "LensCase", desk.transform, new Vector3(0.06f, 0.065f, -0.03f), new Vector3(0.24f, 0.095f, 0.18f), m.cameraBody);
            Prim(PrimitiveType.Cylinder, "SpareLens_1", desk.transform, new Vector3(0.01f, 0.11f, -0.03f), new Vector3(0.065f, 0.05f, 0.065f), m.whiteLens);
            Prim(PrimitiveType.Cylinder, "SpareLens_2", desk.transform, new Vector3(0.11f, 0.105f, -0.03f), new Vector3(0.055f, 0.042f, 0.055f), m.cameraBody);

            // Clutter item 3: Crew Comms Headset + Foil Drink Pouch + Tool Wrench
            Prim(PrimitiveType.Cylinder, "HeadsetEar_L", desk.transform, new Vector3(0.29f, 0.05f, 0.05f), new Vector3(0.065f, 0.02f, 0.065f), m.cameraBody);
            Prim(PrimitiveType.Cylinder, "HeadsetEar_R", desk.transform, new Vector3(0.35f, 0.05f, -0.04f), new Vector3(0.065f, 0.02f, 0.065f), m.cameraBody);
            Prim(PrimitiveType.Cube, "DrinkPouch", desk.transform, new Vector3(-0.08f, 0.036f, 0.12f), new Vector3(0.08f, 0.028f, 0.11f), m.silverMetal);
            Prim(PrimitiveType.Cube, "VelcroWrench", desk.transform, new Vector3(0.24f, 0.026f, -0.13f), new Vector3(0.16f, 0.012f, 0.024f), m.yellowRail);
        }

        private static void BuildZeroGCrewPerch(Transform parent, Vector3 localPos, float yRot, CupolaMaterials m)
        {
            GameObject perch = new GameObject("ZeroG_CrewRestraintSeat");
            perch.transform.SetParent(parent, false);
            perch.transform.localPosition = localPos;
            perch.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            // Tubular aluminum frame bolted to deck
            Prim(PrimitiveType.Cylinder, "PedestalPost", perch.transform, new Vector3(0f, -0.22f, 0f), new Vector3(0.055f, 0.24f, 0.055f), m.silverMetal);
            Prim(PrimitiveType.Cube, "FloorFlange", perch.transform, new Vector3(0f, -0.45f, 0f), new Vector3(0.34f, 0.03f, 0.34f), m.cupolaFrame);
            // Padded seat cushion + backrest + lap restraint strap
            Prim(PrimitiveType.Cube, "SeatCushion", perch.transform, new Vector3(0f, 0.04f, 0.03f), new Vector3(0.46f, 0.075f, 0.42f), m.cargoBag);
            GameObject back = Prim(PrimitiveType.Cube, "Backrest", perch.transform, new Vector3(0f, 0.36f, -0.18f), new Vector3(0.44f, 0.52f, 0.07f), m.cargoBag);
            back.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            Prim(PrimitiveType.Cube, "LapBelt", perch.transform, new Vector3(0f, 0.09f, 0.06f), new Vector3(0.48f, 0.04f, 0.05f), m.blackStrap);
            Prim(PrimitiveType.Cube, "Armrest_L", perch.transform, new Vector3(-0.26f, 0.22f, 0.0f), new Vector3(0.05f, 0.04f, 0.36f), m.blueHandrail);
            Prim(PrimitiveType.Cube, "Armrest_R", perch.transform, new Vector3(0.26f, 0.22f, 0.0f), new Vector3(0.05f, 0.04f, 0.36f), m.blueHandrail);
        }

        private static void BuildCrewFootRestraint(Transform parent, string name, Vector3 localPos, float yRot, CupolaMaterials m)
        {
            GameObject fr = new GameObject(name);
            fr.transform.SetParent(parent, false);
            fr.transform.localPosition = localPos;
            fr.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            Prim(PrimitiveType.Cube, "BasePlate", fr.transform, Vector3.zero, new Vector3(0.24f, 0.02f, 0.16f), m.cupolaFrame);
            Prim(PrimitiveType.Cylinder, "LoopBar", fr.transform, new Vector3(0f, 0.065f, 0f), new Vector3(0.022f, 0.105f, 0.022f), m.blueHandrail)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Prim(PrimitiveType.Cube, "Post_L", fr.transform, new Vector3(-0.10f, 0.035f, 0f), new Vector3(0.022f, 0.07f, 0.022f), m.silverMetal);
            Prim(PrimitiveType.Cube, "Post_R", fr.transform, new Vector3(0.10f, 0.035f, 0f), new Vector3(0.022f, 0.07f, 0.022f), m.silverMetal);
        }

        private static void BuildCargoTransferBag(Transform parent, string name, Vector3 localPos, Vector3 eulerRot, Vector3 size, CupolaMaterials m)
        {
            GameObject bag = new GameObject(name);
            bag.transform.SetParent(parent, false);
            bag.transform.localPosition = localPos;
            bag.transform.localRotation = Quaternion.Euler(eulerRot);

            Prim(PrimitiveType.Cube, "BagBody", bag.transform, Vector3.zero, size, m.cargoBag);
            Prim(PrimitiveType.Cube, "StrapX", bag.transform, Vector3.zero, new Vector3(size.x + 0.012f, 0.034f, size.z + 0.012f), m.blackStrap);
            Prim(PrimitiveType.Cube, "StrapY", bag.transform, Vector3.zero, new Vector3(0.034f, size.y + 0.012f, size.z + 0.012f), m.blackStrap);
            Prim(PrimitiveType.Cube, "LabelPatch", bag.transform, new Vector3(0f, size.y * 0.15f, size.z * 0.508f), new Vector3(size.x * 0.34f, size.y * 0.22f, 0.008f), m.whiteLens);
        }

        private static void BuildCableBundle(Transform parent, string name, Vector3 start, Vector3 end, CupolaMaterials m)
        {
            GameObject loom = new GameObject(name);
            loom.transform.SetParent(parent, false);
            Vector3 mid = (start + end) * 0.5f;
            float len = Vector3.Distance(start, end);
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, (end - start).normalized);

            GameObject mainCable = Prim(PrimitiveType.Cylinder, "MainHarness", loom.transform, mid, new Vector3(0.048f, len * 0.5f, 0.048f), m.blackStrap);
            mainCable.transform.localRotation = rot;
            GameObject blueCable = Prim(PrimitiveType.Cylinder, "DataLine", loom.transform, mid + new Vector3(0f, 0.032f, 0f), new Vector3(0.024f, len * 0.5f, 0.024f), m.blueHose);
            blueCable.transform.localRotation = rot;
        }

        private static void BuildRearAirlockBulkhead(Transform parent, float cabinRadius, float rearZ, CupolaMaterials m)
        {
            GameObject rear = new GameObject("RearAirlockBulkhead");
            rear.transform.SetParent(parent, false);

            GameObject bh = Prim(PrimitiveType.Cylinder, "RearBulkheadWall", rear.transform, new Vector3(0f, 0f, rearZ), new Vector3(cabinRadius * 2.04f, 0.08f, cabinRadius * 2.04f), m.cupolaFrame);
            bh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Pressurized circular docking hatch + yellow cross handles + latch dogs
            GameObject hatch = Prim(PrimitiveType.Cylinder, "AirlockHatch", rear.transform, new Vector3(0f, 0.05f, rearZ + 0.06f), new Vector3(1.18f, 0.05f, 1.18f), m.silverMetal);
            hatch.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cube, "HatchHandleH", rear.transform, new Vector3(0f, 0.05f, rearZ + 0.11f), new Vector3(0.48f, 0.042f, 0.042f), m.yellowRail);
            Prim(PrimitiveType.Cube, "HatchHandleV", rear.transform, new Vector3(0f, 0.05f, rearZ + 0.11f), new Vector3(0.042f, 0.48f, 0.042f), m.yellowRail);

            // Red NASA CO2 Fire Extinguisher mounted left of hatch
            Prim(PrimitiveType.Cylinder, "FireExtinguisherTank", rear.transform, new Vector3(-0.92f, 0.12f, rearZ + 0.16f), new Vector3(0.16f, 0.28f, 0.16f), m.redAccent);
            Prim(PrimitiveType.Cylinder, "FireExtinguisherNozzle", rear.transform, new Vector3(-0.92f, 0.44f, rearZ + 0.16f), new Vector3(0.05f, 0.06f, 0.05f), m.silverMetal);
            Prim(PrimitiveType.Cube, "FireExtinguisherBracket", rear.transform, new Vector3(-0.92f, 0.12f, rearZ + 0.09f), new Vector3(0.20f, 0.36f, 0.06f), m.cameraBody);

            // Crew Medical Kit (CMK) hard case mounted right of hatch
            Prim(PrimitiveType.Cube, "MedicalKitCase", rear.transform, new Vector3(0.95f, 0.16f, rearZ + 0.15f), new Vector3(0.38f, 0.28f, 0.16f), m.whiteLens);
            Prim(PrimitiveType.Cube, "MedicalCrossH", rear.transform, new Vector3(0.95f, 0.16f, rearZ + 0.235f), new Vector3(0.12f, 0.035f, 0.008f), m.redAccent);
            Prim(PrimitiveType.Cube, "MedicalCrossV", rear.transform, new Vector3(0.95f, 0.16f, rearZ + 0.235f), new Vector3(0.035f, 0.12f, 0.008f), m.redAccent);

            // ECLSS Pressure Manifold + Valves below medical kit
            Prim(PrimitiveType.Cube, "ECLSS_ManifoldBox", rear.transform, new Vector3(0.95f, -0.45f, rearZ + 0.14f), new Vector3(0.46f, 0.42f, 0.16f), m.avionicsRack);
            Prim(PrimitiveType.Cylinder, "ECLSS_Valve1", rear.transform, new Vector3(0.84f, -0.42f, rearZ + 0.24f), new Vector3(0.08f, 0.025f, 0.08f), m.blueHandrail)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cylinder, "ECLSS_Valve2", rear.transform, new Vector3(1.06f, -0.42f, rearZ + 0.24f), new Vector3(0.08f, 0.025f, 0.08f), m.redAccent)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Stowed Spare EVA Helmet on upper-right rack
            Prim(PrimitiveType.Sphere, "StowedEVAHelmet", rear.transform, new Vector3(0.82f, 0.86f, rearZ + 0.24f), Vector3.one * 0.34f, m.whiteLens);
            Prim(PrimitiveType.Sphere, "StowedEVAVisor", rear.transform, new Vector3(0.82f, 0.86f, rearZ + 0.31f), new Vector3(0.26f, 0.20f, 0.24f), m.goldFoil);
            Prim(PrimitiveType.Cube, "HelmetShelf", rear.transform, new Vector3(0.82f, 0.67f, rearZ + 0.20f), new Vector3(0.42f, 0.03f, 0.34f), m.silverMetal);
        }

        private static void BuildZeroGFloatingProps(Transform lobbyRoot, CupolaMaterials m)
        {
            GameObject zeroGGroup = new GameObject("ZeroG_FloatingItems");
            zeroGGroup.transform.SetParent(lobbyRoot, false);

            // 6 calm, slow-drifting iconic ISS microgravity props (zero clutter!)
            // 1. Classic NASA Zero-G Indicator (mini Earth-blue plush drifting gently near the Cupola)
            GameObject indicator = CreateFloater(zeroGGroup.transform, "ZeroG_EarthIndicatorPlush", new Vector3(0.32f, 0.36f, 1.44f), 0.11f, 0.055f, 9f);
            Prim(PrimitiveType.Sphere, "PlushBody", indicator.transform, Vector3.zero, Vector3.one * 0.17f, m.blueHandrail);
            Prim(PrimitiveType.Sphere, "CloudSwirl", indicator.transform, new Vector3(0.03f, 0.02f, -0.05f), new Vector3(0.11f, 0.06f, 0.08f), m.whiteLens);
            Prim(PrimitiveType.Sphere, "TetherLoop", indicator.transform, new Vector3(0f, 0.095f, 0f), Vector3.one * 0.032f, m.yellowRail);

            // 2. Floating Silver Foil ISS Drink Pouch with Straw
            GameObject pouch = CreateFloater(zeroGGroup.transform, "ZeroG_DrinkPouch", new Vector3(-0.52f, 0.52f, 1.05f), 0.10f, 0.065f, 10f);
            Prim(PrimitiveType.Cube, "FoilBody", pouch.transform, Vector3.zero, new Vector3(0.11f, 0.16f, 0.036f), m.silverMetal);
            Prim(PrimitiveType.Cube, "LabelStripe", pouch.transform, new Vector3(0f, 0.01f, -0.020f), new Vector3(0.085f, 0.045f, 0.005f), m.blueHandrail);
            Prim(PrimitiveType.Cylinder, "DrinkStraw", pouch.transform, new Vector3(0.018f, 0.12f, 0f), new Vector3(0.010f, 0.055f, 0.010f), m.whiteLens)
                .transform.localRotation = Quaternion.Euler(0f, 0f, -18f);

            // 3. Floating Yellow EVA Wrench
            GameObject wrench = CreateFloater(zeroGGroup.transform, "ZeroG_EVAWrench", new Vector3(-0.66f, 0.12f, 1.42f), 0.14f, 0.060f, 11f);
            Prim(PrimitiveType.Cube, "Handle", wrench.transform, Vector3.zero, new Vector3(0.24f, 0.026f, 0.018f), m.yellowRail);
            Prim(PrimitiveType.Cube, "JawTop", wrench.transform, new Vector3(0.13f, 0.022f, 0f), new Vector3(0.055f, 0.018f, 0.020f), m.silverMetal);
            Prim(PrimitiveType.Cube, "JawBot", wrench.transform, new Vector3(0.13f, -0.022f, 0f), new Vector3(0.055f, 0.018f, 0.020f), m.silverMetal);

            // 4. Floating Rugged Crew Tablet (glowing cyan orbital telemetry)
            GameObject tablet = CreateFloater(zeroGGroup.transform, "ZeroG_CrewTablet", new Vector3(-0.38f, -0.34f, 1.18f), 0.16f, 0.045f, 6f);
            Prim(PrimitiveType.Cube, "Chassis", tablet.transform, Vector3.zero, new Vector3(0.26f, 0.19f, 0.018f), m.cameraBody);
            Prim(PrimitiveType.Cube, "Screen", tablet.transform, new Vector3(0f, 0f, -0.011f), new Vector3(0.23f, 0.16f, 0.004f), m.telemetryScreen);

            // 5. Floating Spare Compact DSLR Camera
            GameObject dslr = CreateFloater(zeroGGroup.transform, "ZeroG_FloatingDSLR", new Vector3(0.62f, 0.06f, 1.56f), 0.15f, 0.050f, 7f);
            Prim(PrimitiveType.Cube, "CamBody", dslr.transform, Vector3.zero, new Vector3(0.15f, 0.12f, 0.09f), m.cameraBody);
            Prim(PrimitiveType.Cylinder, "CamLens", dslr.transform, new Vector3(0f, 0f, 0.09f), new Vector3(0.085f, 0.065f, 0.085f), m.cameraBody)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cylinder, "LensAccent", dslr.transform, new Vector3(0f, 0f, 0.12f), new Vector3(0.088f, 0.010f, 0.088f), m.redAccent)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // 6. Floating Crew Comms Headset (rear-mid cabin)
            GameObject headset = CreateFloater(zeroGGroup.transform, "ZeroG_CommsHeadset", new Vector3(0.78f, 0.46f, -0.45f), 0.15f, 0.055f, 8f);
            Prim(PrimitiveType.Cylinder, "EarL", headset.transform, new Vector3(-0.085f, 0f, 0f), new Vector3(0.08f, 0.025f, 0.08f), m.cameraBody)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Prim(PrimitiveType.Cylinder, "EarR", headset.transform, new Vector3(0.085f, 0f, 0f), new Vector3(0.08f, 0.025f, 0.08f), m.cameraBody)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Prim(PrimitiveType.Cube, "Headband", headset.transform, new Vector3(0f, 0.095f, 0f), new Vector3(0.18f, 0.022f, 0.028f), m.silverMetal);
            Prim(PrimitiveType.Cylinder, "MicBoom", headset.transform, new Vector3(-0.07f, -0.04f, 0.06f), new Vector3(0.008f, 0.06f, 0.008f), m.blackStrap)
                .transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
        }

        private static GameObject CreateFloater(Transform parent, string name, Vector3 localPos, float radius, float driftSpeed, float tumbleDegPerSec)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var floater = go.AddComponent<ZeroGPropFloater>();
            floater.propRadius = radius;
            floater.minSpeed = driftSpeed * 0.55f;
            floater.maxSpeed = driftSpeed;
            floater.tumbleSpeed = tumbleDegPerSec;
            return go;
        }

        // =========================================================================
        // CUSTOM PROCEDURAL MESH GENERATORS (guaranteed inward-facing winding)
        // =========================================================================
        private static void AddOrientedQuad(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
            Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3,
            Vector3 desiredNormal)
        {
            Vector3 geoN = Vector3.Cross(p1 - p0, p2 - p0);
            if (geoN.sqrMagnitude < 1e-10f) return;
            Vector3 n = desiredNormal.normalized;
            int idx = verts.Count;
            verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            uvs.Add(uv0); uvs.Add(uv1); uvs.Add(uv2); uvs.Add(uv3);

            if (Vector3.Dot(geoN, n) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        private static Vector3 HexVertex(int idx, float radius, float z)
        {
            float ang = (30f + (idx % 6) * 60f) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius, z);
        }

        private static Mesh CreateCylinderToHexAdapterMesh(float cylR, float hexR, float z, int segs, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int perEdge = segs / 6;
            for (int e = 0; e < 6; e++)
            {
                Vector3 hA = HexVertex(e, hexR, z);
                Vector3 hB = HexVertex(e + 1, hexR, z);
                float a0 = (30f + e * 60f) * Mathf.Deg2Rad;
                float a1 = (30f + (e + 1) * 60f) * Mathf.Deg2Rad;

                for (int s = 0; s < perEdge; s++)
                {
                    float t0 = (float)s / perEdge;
                    float t1 = (float)(s + 1) / perEdge;
                    Vector3 hp0 = Vector3.Lerp(hA, hB, t0);
                    Vector3 hp1 = Vector3.Lerp(hA, hB, t1);
                    float ang0 = Mathf.Lerp(a0, a1, t0);
                    float ang1 = Mathf.Lerp(a0, a1, t1);
                    Vector3 cp0 = new Vector3(Mathf.Cos(ang0) * cylR, Mathf.Sin(ang0) * cylR, z - 0.02f);
                    Vector3 cp1 = new Vector3(Mathf.Cos(ang1) * cylR, Mathf.Sin(ang1) * cylR, z - 0.02f);

                    AddOrientedQuad(verts, norms, uvs, tris,
                        cp0, cp1, hp1, hp0,
                        new Vector2(t0, 0f), new Vector2(t1, 0f), new Vector2(t1, 0.25f), new Vector2(t0, 0.25f),
                        Vector3.back);
                }
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Vector2[] BuildRoundedRectUVLoop(float uMin, float uMax, float vMin, float vMax, float cornerR, int segsPerCorner)
        {
            var pts = new List<Vector2>(segsPerCorner * 4);
            Vector2[] centers =
            {
                new Vector2(uMax - cornerR, vMin + cornerR), // bottom-right
                new Vector2(uMax - cornerR, vMax - cornerR), // top-right
                new Vector2(uMin + cornerR, vMax - cornerR), // top-left
                new Vector2(uMin + cornerR, vMin + cornerR)  // bottom-left
            };
            float[] startAngles = { -90f, 0f, 90f, 180f };
            for (int c = 0; c < 4; c++)
            {
                for (int s = 0; s < segsPerCorner; s++)
                {
                    float a = (startAngles[c] + 90f * ((float)s / segsPerCorner)) * Mathf.Deg2Rad;
                    pts.Add(centers[c] + new Vector2(Mathf.Cos(a) * cornerR, Mathf.Sin(a) * cornerR));
                }
            }
            return pts.ToArray();
        }

        private static Vector2 ProjectToUnitSquareBorder(Vector2 uv)
        {
            Vector2 d = uv - new Vector2(0.5f, 0.5f);
            float m = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
            if (m < 1e-5f) return new Vector2(1f, 0.5f);
            return new Vector2(0.5f, 0.5f) + d * (0.5f / m);
        }

        private static Vector3 BilerpQuad(Vector3 b0, Vector3 b1, Vector3 t0, Vector3 t1, Vector2 uv)
        {
            Vector3 bot = Vector3.Lerp(b0, b1, uv.x);
            Vector3 top = Vector3.Lerp(t0, t1, uv.x);
            return Vector3.Lerp(bot, top, uv.y);
        }

        private static Mesh CreateCupolaSideWindowsMesh(float rBase, float zBase, float rFront, float zFront, float insetU, float insetV, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // Smooth 24-point rounded-corner trapezoidal window loop (matching renders 1-4!)
            Vector2[] innerLoop = BuildRoundedRectUVLoop(insetU, 1f - insetU, insetV, 1f - insetV, 0.11f, 6);
            int n = innerLoop.Length;

            for (int f = 0; f < 6; f++)
            {
                Vector3 b0 = HexVertex(f, rBase, zBase);
                Vector3 b1 = HexVertex(f + 1, rBase, zBase);
                Vector3 t0 = HexVertex(f, rFront, zFront);
                Vector3 t1 = HexVertex(f + 1, rFront, zFront);

                Vector3 faceCenter = (b0 + b1 + t0 + t1) * 0.25f;
                Vector3 desiredInward = (new Vector3(0f, 0f, (zBase + zFront) * 0.5f - 0.35f) - faceCenter).normalized;

                for (int i = 0; i < n; i++)
                {
                    int ni = (i + 1) % n;
                    Vector2 inUv0 = innerLoop[i];
                    Vector2 inUv1 = innerLoop[ni];
                    Vector2 outUv0 = ProjectToUnitSquareBorder(inUv0);
                    Vector2 outUv1 = ProjectToUnitSquareBorder(inUv1);

                    Vector3 pi0 = BilerpQuad(b0, b1, t0, t1, inUv0);
                    Vector3 pi1 = BilerpQuad(b0, b1, t0, t1, inUv1);
                    Vector3 po0 = BilerpQuad(b0, b1, t0, t1, outUv0);
                    Vector3 po1 = BilerpQuad(b0, b1, t0, t1, outUv1);

                    AddOrientedQuad(verts, norms, uvs, tris, pi0, pi1, po1, po0, inUv0, inUv1, outUv1, outUv0, desiredInward);
                }
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Mesh CreateCupolaSideWindowSleevesMesh(float rBase, float zBase, float rFront, float zFront, float insetU, float insetV, float depth, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            Vector2[] innerLoop = BuildRoundedRectUVLoop(insetU, 1f - insetU, insetV, 1f - insetV, 0.11f, 6);
            int n = innerLoop.Length;

            for (int f = 0; f < 6; f++)
            {
                Vector3 b0 = HexVertex(f, rBase, zBase);
                Vector3 b1 = HexVertex(f + 1, rBase, zBase);
                Vector3 t0 = HexVertex(f, rFront, zFront);
                Vector3 t1 = HexVertex(f + 1, rFront, zFront);

                Vector3 faceCenter = (b0 + b1 + t0 + t1) * 0.25f;
                Vector3 outward = (faceCenter - new Vector3(0f, 0f, (zBase + zFront) * 0.5f - 0.35f)).normalized;

                for (int i = 0; i < n; i++)
                {
                    int ni = (i + 1) % n;
                    Vector3 p0 = BilerpQuad(b0, b1, t0, t1, innerLoop[i]);
                    Vector3 p1 = BilerpQuad(b0, b1, t0, t1, innerLoop[ni]);
                    Vector3 q0 = p0 + outward * depth;
                    Vector3 q1 = p1 + outward * depth;

                    Vector3 edgeMid = (p0 + p1) * 0.5f;
                    Vector3 towardCenter = (faceCenter - edgeMid).normalized;
                    float u0 = (float)i / n;
                    float u1 = (float)(i + 1) / n;
                    AddOrientedQuad(verts, norms, uvs, tris, p0, p1, q1, q0,
                        new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 0.3f), new Vector2(u0, 0.3f), towardCenter);
                }
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Mesh CreateCupolaFrontHexPlateMesh(float hexR, float innerCircleR, float z, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            const int perEdge = 8;
            for (int e = 0; e < 6; e++)
            {
                Vector3 hA = HexVertex(e, hexR, z);
                Vector3 hB = HexVertex(e + 1, hexR, z);
                for (int s = 0; s < perEdge; s++)
                {
                    float t0 = (float)s / perEdge;
                    float t1 = (float)(s + 1) / perEdge;
                    Vector3 out0 = Vector3.Lerp(hA, hB, t0);
                    Vector3 out1 = Vector3.Lerp(hA, hB, t1);

                    Vector3 dir0 = new Vector3(out0.x, out0.y, 0f).normalized;
                    Vector3 dir1 = new Vector3(out1.x, out1.y, 0f).normalized;
                    Vector3 in0 = new Vector3(dir0.x * innerCircleR, dir0.y * innerCircleR, z);
                    Vector3 in1 = new Vector3(dir1.x * innerCircleR, dir1.y * innerCircleR, z);

                    Vector2 uvOut0 = new Vector2(0.5f + out0.x / (hexR * 2f), 0.5f + out0.y / (hexR * 2f));
                    Vector2 uvOut1 = new Vector2(0.5f + out1.x / (hexR * 2f), 0.5f + out1.y / (hexR * 2f));
                    Vector2 uvIn0 = new Vector2(0.5f + in0.x / (hexR * 2f), 0.5f + in0.y / (hexR * 2f));
                    Vector2 uvIn1 = new Vector2(0.5f + in1.x / (hexR * 2f), 0.5f + in1.y / (hexR * 2f));

                    AddOrientedQuad(verts, norms, uvs, tris, in0, in1, out1, out0, uvIn0, uvIn1, uvOut1, uvOut0, Vector3.back);
                }
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Mesh CreateInwardCylinderMesh(float radius, float length, int segs, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float halfLen = length * 0.5f;

            for (int i = 0; i < segs; i++)
            {
                float u0 = (float)i / segs;
                float u1 = (float)(i + 1) / segs;
                float a0 = u0 * Mathf.PI * 2f;
                float a1 = u1 * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, -halfLen);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, -halfLen);
                Vector3 p2 = new Vector3(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, halfLen);
                Vector3 p3 = new Vector3(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, halfLen);
                Vector3 midNorm = new Vector3(-Mathf.Cos((a0 + a1) * 0.5f), -Mathf.Sin((a0 + a1) * 0.5f), 0f);

                AddOrientedQuad(verts, norms, uvs, tris, p0, p1, p2, p3,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f), midNorm);
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Mesh CreateAnnularRingMesh(float outerR, float innerR, int segs, string assetPath)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int i = 0; i < segs; i++)
            {
                float a0 = (float)i / segs * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
                Vector3 in0 = new Vector3(Mathf.Cos(a0) * innerR, Mathf.Sin(a0) * innerR, 0f);
                Vector3 in1 = new Vector3(Mathf.Cos(a1) * innerR, Mathf.Sin(a1) * innerR, 0f);
                Vector3 out1 = new Vector3(Mathf.Cos(a1) * outerR, Mathf.Sin(a1) * outerR, 0f);
                Vector3 out0 = new Vector3(Mathf.Cos(a0) * outerR, Mathf.Sin(a0) * outerR, 0f);

                AddOrientedQuad(verts, norms, uvs, tris, in0, in1, out1, out0,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), Vector3.back);
            }
            return SaveMeshAsset(assetPath, verts, norms, uvs, tris);
        }

        private static Mesh SaveMeshAsset(string assetPath, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris)
        {
            Mesh mesh = new Mesh { name = Path.GetFileNameWithoutExtension(assetPath) };
            mesh.vertices = verts.ToArray();
            mesh.normals = norms.ToArray();
            mesh.uv = uvs.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(mesh, assetPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        // =========================================================================
        // PROCEDURAL 1024x1024 PBR TEXTURE GENERATORS
        // =========================================================================
        private static void GenerateIfNeeded(string albedoFile, string normalFile, bool force, System.Action<string, string> generator)
        {
            string aPath = Path.Combine(TexDir, albedoFile);
            string nPath = string.IsNullOrEmpty(normalFile) ? null : Path.Combine(TexDir, normalFile);
            if (!force && File.Exists(aPath))
            {
                if (nPath != null && !File.Exists(nPath))
                {
                    GenerateNormalFromAlbedoPng(aPath, nPath, 2.4f);
                }
                return;
            }
            generator(aPath, nPath);
        }

        private static void GenerateNormalFromAlbedoPng(string albedoPath, string normalPath, float strength)
        {
            byte[] bytes = File.ReadAllBytes(albedoPath);
            Texture2D src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!src.LoadImage(bytes))
            {
                Object.DestroyImmediate(src);
                return;
            }
            int w = src.width;
            int h = src.height;
            Color[] pix = src.GetPixels();
            Object.DestroyImmediate(src);

            var height = new float[w * h];
            for (int i = 0; i < pix.Length; i++)
            {
                height[i] = pix[i].r * 0.299f + pix[i].g * 0.587f + pix[i].b * 0.114f;
            }

            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                int ym = (y - 1 + h) % h;
                int yp = (y + 1) % h;
                for (int x = 0; x < w; x++)
                {
                    int xm = (x - 1 + w) % w;
                    int xp = (x + 1) % w;
                    float dx = (height[y * w + xp] - height[y * w + xm]) * strength;
                    float dy = (height[yp * w + x] - height[ym * w + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    cols[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            Texture2D outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outTex.SetPixels(cols);
            outTex.Apply();
            File.WriteAllBytes(normalPath, outTex.EncodeToPNG());
            Object.DestroyImmediate(outTex);
        }

        private static void GenerateCupolaFrameMaps(string albedoPath, string normalPath)
        {
            const int S = 1024;
            var cols = new Color[S * S];
            var h = new float[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float grain = (Mathf.PerlinNoise(x * 0.04f, y * 0.18f) - 0.5f) * 0.04f
                                + (Mathf.PerlinNoise(x * 0.15f, y * 0.15f) - 0.5f) * 0.025f;
                    float baseV = 0.125f + grain;
                    Color c = new Color(baseV * 0.94f, baseV * 0.98f, baseV * 1.08f, 1f);
                    float hv = 0.5f + grain * 0.4f;

                    // Panel seam grooves every 256px
                    int mx = x % 256;
                    int my = y % 256;
                    if (mx < 3 || my < 3)
                    {
                        c *= 0.42f;
                        hv = 0.15f;
                    }
                    else if (mx < 6 || my < 6)
                    {
                        c *= 1.25f;
                        hv = 0.62f;
                    }

                    // Dense machined silver rivets/bolts every 32px along panel edges
                    bool nearEdge = (mx >= 10 && mx <= 26) || (mx >= 230 && mx <= 246)
                                 || (my >= 10 && my <= 26) || (my >= 230 && my <= 246);
                    if (nearEdge)
                    {
                        float bx = (x % 32) - 16f;
                        float by = (y % 32) - 16f;
                        float r = Mathf.Sqrt(bx * bx + by * by);
                        if (r < 5.5f)
                        {
                            c = r < 2.2f ? new Color(0.18f, 0.20f, 0.22f, 1f) : new Color(0.68f, 0.72f, 0.76f, 1f);
                            hv = r < 2.2f ? 0.35f : 0.92f;
                        }
                    }

                    // Matte black Velcro patches
                    if ((mx > 64 && mx < 192 && my > 44 && my < 74) || (mx > 44 && mx < 74 && my > 110 && my < 210))
                    {
                        float vn = Mathf.PerlinNoise(x * 0.7f, y * 0.7f) * 0.04f;
                        c = new Color(0.05f + vn, 0.055f + vn, 0.06f + vn, 1f);
                        hv = 0.58f + vn * 2f;
                    }

                    // Crisp white NASA stencil label strip
                    if (mx > 90 && mx < 166 && my > 200 && my < 216)
                    {
                        bool bar = ((mx - 90) % 10) < 6;
                        c = bar ? new Color(0.86f, 0.88f, 0.90f, 1f) : new Color(0.10f, 0.11f, 0.13f, 1f);
                    }

                    int idx = y * S + x;
                    cols[idx] = c;
                    h[idx] = hv;
                }
            }

            SavePng(albedoPath, S, cols);
            if (normalPath != null) SaveNormalPng(normalPath, S, h, 3.2f);
        }

        private static void GenerateCargoBagMaps(string albedoPath, string normalPath)
        {
            const int S = 1024;
            var cols = new Color[S * S];
            var h = new float[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    // Woven khaki/tan Cordura fabric micro-weave
                    float weave = (((x / 2) + (y / 2)) % 2 == 0 ? 0.025f : -0.025f);
                    float crease = (Mathf.PerlinNoise(x * 0.012f, y * 0.012f) - 0.5f) * 0.14f;

                    // Quilted pillowing on 256px grid
                    float qx = Mathf.Sin((x % 256) / 256f * Mathf.PI);
                    float qy = Mathf.Sin((y % 256) / 256f * Mathf.PI);
                    float pillow = Mathf.Pow(qx * qy, 0.35f);

                    Color c = new Color(
                        Mathf.Clamp01(0.49f + crease + weave) * (0.78f + 0.26f * pillow),
                        Mathf.Clamp01(0.43f + crease + weave) * (0.78f + 0.26f * pillow),
                        Mathf.Clamp01(0.32f + crease + weave) * (0.78f + 0.26f * pillow),
                        1f);
                    float hv = 0.25f + pillow * 0.65f + weave * 0.4f;

                    // Heavy stitched seams at 256px borders
                    if ((x % 256) < 4 || (y % 256) < 4)
                    {
                        c *= 0.58f;
                        hv = 0.12f;
                    }

                    // Black nylon webbing straps crossing the bag
                    bool strapH = (y > 476 && y < 548);
                    bool strapV = (x > 476 && x < 548);
                    if (strapH || strapV)
                    {
                        float rib = (strapH ? (x % 6 < 3) : (y % 6 < 3)) ? 0.03f : 0f;
                        c = new Color(0.10f + rib, 0.11f + rib, 0.12f + rib, 1f);
                        hv = 0.88f + rib;
                    }

                    int idx = y * S + x;
                    cols[idx] = c;
                    h[idx] = hv;
                }
            }

            SavePng(albedoPath, S, cols);
            if (normalPath != null) SaveNormalPng(normalPath, S, h, 3.6f);
        }

        private static void GenerateAvionicsPanelMap(string albedoPath, string _)
        {
            const int S = 1024;
            var cols = new Color[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float n = (Mathf.PerlinNoise(x * 0.05f, y * 0.05f) - 0.5f) * 0.04f;
                    Color c = new Color(0.16f + n, 0.18f + n, 0.21f + n, 1f);

                    // Modular 256x128 sub-panel borders
                    int px = x % 256;
                    int py = y % 128;
                    if (px < 4 || py < 4) c = new Color(0.06f, 0.07f, 0.08f, 1f);
                    else if (px < 7 || py < 7) c = new Color(0.32f, 0.35f, 0.39f, 1f);

                    // Top row of each sub-panel: circuit breakers & toggle switches
                    if (py >= 18 && py <= 46 && px >= 20 && px <= 220)
                    {
                        int sx = (px - 20) % 24;
                        if (sx >= 4 && sx <= 16)
                        {
                            c = (py >= 28 && py <= 36) ? new Color(0.76f, 0.79f, 0.83f, 1f) : new Color(0.08f, 0.09f, 0.10f, 1f);
                        }
                    }

                    // Middle section: slotted ventilation louvers or status LEDs
                    if (py >= 60 && py <= 104 && px >= 20 && px <= 136)
                    {
                        c = ((py % 8) < 4) ? new Color(0.05f, 0.055f, 0.06f, 1f) : new Color(0.24f, 0.27f, 0.30f, 1f);
                    }
                    else if (py >= 66 && py <= 98 && px >= 152 && px <= 236)
                    {
                        int gx = (px - 152) % 28;
                        int gy = py - 66;
                        if (gx >= 6 && gx <= 18 && gy >= 8 && gy <= 20)
                        {
                            int kind = ((x / 256) + (y / 128) + (px / 28)) % 4;
                            c = kind == 0 ? new Color(0.14f, 0.88f, 0.36f, 1f)
                              : kind == 1 ? new Color(0.96f, 0.68f, 0.12f, 1f)
                              : kind == 2 ? new Color(0.18f, 0.78f, 0.98f, 1f)
                              : new Color(0.25f, 0.27f, 0.30f, 1f);
                        }
                    }

                    // Yellow/black caution stripe along bottom border of every 4th row
                    if ((y / 128) % 4 == 0 && py >= 112 && py <= 122 && px >= 10 && px <= 246)
                    {
                        bool stripe = ((x + y) / 10) % 2 == 0;
                        c = stripe ? new Color(0.88f, 0.72f, 0.12f, 1f) : new Color(0.08f, 0.08f, 0.09f, 1f);
                    }

                    cols[y * S + x] = c;
                }
            }
            SavePng(albedoPath, S, cols);
        }

        private static void GenerateTelemetryScreenMap(string albedoPath, string _)
        {
            const int S = 1024;
            var cols = new Color[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    Color c = new Color(0.025f, 0.06f, 0.11f, 1f);

                    // Subtle cyan aerospace grid
                    if (x % 64 == 0 || y % 64 == 0) c = new Color(0.06f, 0.16f, 0.24f, 1f);

                    // Outer UI frame border
                    if (x < 14 || x > S - 15 || y < 14 || y > S - 15) c = new Color(0.12f, 0.56f, 0.78f, 1f);

                    // Upper-half orbital ground track sine wave (ISS 51.6° inclination!)
                    if (y > 460 && y < 920 && x > 40 && x < 984)
                    {
                        float t = (x - 40f) / 944f * Mathf.PI * 2f;
                        float waveY1 = 690f + Mathf.Sin(t) * 165f;
                        float waveY2 = 690f + Mathf.Sin(t + 1.1f) * 165f;
                        if (Mathf.Abs(y - waveY1) < 5.5f) c = new Color(0.18f, 0.96f, 1.0f, 1f);
                        else if (Mathf.Abs(y - waveY2) < 3.5f) c = new Color(0.95f, 0.76f, 0.20f, 1f);

                        // ISS current position reticle
                        float dx = x - 520f;
                        float dy = y - (690f + Mathf.Sin((520f - 40f) / 944f * Mathf.PI * 2f) * 165f);
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d < 18f && d > 13f) c = new Color(0.24f, 1.0f, 0.45f, 1f);
                        else if (d < 6f) c = new Color(1.0f, 0.96f, 0.85f, 1f);
                    }

                    // Lower-left telemetry bar graphs (O2 / CO2 / PWR / COOLANT / SSRMS)
                    if (x > 48 && x < 500 && y > 60 && y < 410)
                    {
                        int row = (y - 60) / 58;
                        int ry = (y - 60) % 58;
                        if (ry >= 14 && ry <= 40)
                        {
                            float fill = 0.55f + 0.35f * Mathf.Sin(row * 1.7f + 0.5f);
                            float frac = (x - 48f) / 452f;
                            if (frac < fill)
                            {
                                c = row == 2 ? new Color(0.96f, 0.68f, 0.14f, 1f) : new Color(0.14f, 0.88f, 0.48f, 1f);
                            }
                            else
                            {
                                c = new Color(0.05f, 0.12f, 0.18f, 1f);
                            }
                        }
                    }

                    // Lower-right robotic arm schematic box & status tiles
                    if (x > 540 && x < 976 && y > 60 && y < 410)
                    {
                        if (x < 546 || x > 970 || y < 66 || y > 404) c = new Color(0.16f, 0.62f, 0.84f, 1f);
                        else
                        {
                            int tx = (x - 556) / 102;
                            int ty = (y - 76) / 78;
                            int lx = (x - 556) % 102;
                            int ly = (y - 76) % 78;
                            if (lx > 6 && lx < 94 && ly > 6 && ly < 68)
                            {
                                c = ((tx + ty) % 3 == 0) ? new Color(0.08f, 0.32f, 0.46f, 1f) : new Color(0.06f, 0.22f, 0.32f, 1f);
                                if (ly > 48 && ly < 58 && lx > 14 && lx < 78) c = new Color(0.22f, 0.92f, 0.98f, 1f);
                            }
                        }
                    }

                    cols[y * S + x] = c;
                }
            }
            SavePng(albedoPath, S, cols);
        }

        private static void GenerateDeckGrateMaps(string albedoPath, string normalPath)
        {
            const int S = 1024;
            var cols = new Color[S * S];
            var h = new float[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float noise = (Mathf.PerlinNoise(x * 0.06f, y * 0.06f) - 0.5f) * 0.06f;
                    Color c = new Color(0.24f + noise, 0.26f + noise, 0.29f + noise, 1f);
                    float hv = 0.65f + noise;

                    int px = x % 256;
                    int py = y % 256;
                    if (px < 4 || py < 4)
                    {
                        c *= 0.45f;
                        hv = 0.15f;
                    }
                    else if (px > 36 && px < 220 && py > 36 && py < 220)
                    {
                        // Perforated ventilation grate holes
                        float gx = (x % 24) - 12f;
                        float gy = (y % 24) - 12f;
                        if (gx * gx + gy * gy < 34f)
                        {
                            c = new Color(0.05f, 0.055f, 0.065f, 1f);
                            hv = 0.08f;
                        }
                    }

                    // Subtle yellow safety trim along outer rails
                    if (x < 28 || x > S - 29)
                    {
                        bool stripe = ((x + y) / 14) % 2 == 0;
                        c = stripe ? new Color(0.76f, 0.62f, 0.14f, 1f) : new Color(0.10f, 0.11f, 0.12f, 1f);
                    }

                    int idx = y * S + x;
                    cols[idx] = c;
                    h[idx] = hv;
                }
            }

            SavePng(albedoPath, S, cols);
            if (normalPath != null) SaveNormalPng(normalPath, S, h, 3.8f);
        }

        private static void GenerateAcousticWallMap(string albedoPath, string _)
        {
            const int S = 1024;
            var cols = new Color[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    int px = x % 256;
                    int py = y % 256;
                    float qx = Mathf.Sin(px / 256f * Mathf.PI);
                    float qy = Mathf.Sin(py / 256f * Mathf.PI);
                    float pad = 0.86f + 0.14f * Mathf.Pow(qx * qy, 0.32f);
                    float cloth = (Mathf.PerlinNoise(x * 0.09f, y * 0.09f) - 0.5f) * 0.035f;

                    Color c = new Color((0.76f + cloth) * pad, (0.78f + cloth) * pad, (0.81f + cloth) * pad, 1f);

                    // Brushed aluminum T-slot frame rails between padded acoustic cushions
                    if (px < 10 || px > 246 || py < 10 || py > 246)
                    {
                        c = new Color(0.56f + cloth, 0.59f + cloth, 0.63f + cloth, 1f);
                        if (px < 3 || py < 3) c *= 0.55f;
                    }
                    // Dark Velcro mounting strip on every panel
                    else if (px > 76 && px < 180 && py > 28 && py < 46)
                    {
                        c = new Color(0.14f, 0.15f, 0.17f, 1f);
                    }

                    cols[y * S + x] = c;
                }
            }
            SavePng(albedoPath, S, cols);
        }

        private static void SavePng(string path, int size, Color[] pixels)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void SaveNormalPng(string path, int size, float[] height, float strength)
        {
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (height[y * size + xp] - height[y * size + xm]) * strength;
                    float dy = (height[yp * size + x] - height[ym * size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    cols[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            SavePng(path, size, cols);
        }

        // =========================================================================
        // HELPERS
        // =========================================================================
        private static void ConfigureTex(string fileName, int maxSize, bool isNormalMap)
        {
            string path = Path.Combine(TexDir, fileName).Replace("\\", "/");
            if (!File.Exists(path)) return;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.maxTextureSize = maxSize;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        private static Texture2D LoadTex(string fileName) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(Path.Combine(TexDir, fileName).Replace("\\", "/"));

        private static Material CreateOrUpdateMat(string name, string shaderName, System.Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader shader = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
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

        private static Material CreatePbr(string name, Color baseCol, float metallic, float smoothness, Color emission)
        {
            return CreateOrUpdateMat(name, "Universal Render Pipeline/Lit", mat =>
            {
                mat.SetTexture("_BaseMap", null);
                mat.SetColor("_BaseColor", baseCol);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission != Color.black)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
            });
        }

        private static GameObject CreateMeshObj(string name, Transform parent, Mesh mesh, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            return go;
        }
    }
}
#endif
