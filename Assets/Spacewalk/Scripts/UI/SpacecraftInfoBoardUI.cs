using System;
using UnityEngine;
using UnityEngine.UI;

namespace Spacewalk
{
    /// <summary>
    /// Right-side World-Space Crew Console inside the cylindrical Spacecraft Lobby.
    /// Displays live ISS telemetry, educational physics cards for students, and persisted mission statistics,
    /// using the same Oculus glass UI aesthetic and gaze-dwell buttons as PixelLauncherUI.
    /// </summary>
    public class SpacecraftInfoBoardUI : MonoBehaviour
    {
        public Transform boardMount;

        private enum InfoTab
        {
            IssFacts = 0,
            MissionStats = 1,
            PhysicsGuide = 2
        }

        private const string PrefMissionsCompleted = "SW_Stat_MissionsCompleted";
        private const string PrefBestScore = "SW_Stat_BestScore";
        private const string PrefBestTimeSec = "SW_Stat_BestTimeSec";
        private const string PrefTasksRepaired = "SW_Stat_TasksRepaired";
        private const string PrefDebrisDodged = "SW_Stat_DebrisDodged";

        private const float PanelWidth = 1020f;
        private const float PanelHeight = 700f;
        private const float WorldScale = 0.00140f;

        private Canvas rootCanvas;
        private GameObject factsPanel;
        private GameObject statsPanel;
        private GameObject physicsPanel;

        private VRGazeButton tabFactsBtn;
        private VRGazeButton tabStatsBtn;
        private VRGazeButton tabPhysicsBtn;

        private PixelLabel statMissionsVal;
        private PixelLabel statBestScoreVal;
        private PixelLabel statBestTimeVal;
        private PixelLabel statTasksVal;
        private PixelLabel statDebrisVal;
        private PixelLabel statFooterLabel;

        private InfoTab currentTab = InfoTab.IssFacts;

        private void Awake()
        {
            BuildBoardCanvas();
            SwitchTab(InfoTab.IssFacts);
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
            InfoTab prevTab = currentTab;
            if (rootCanvas != null)
            {
                Destroy(rootCanvas.gameObject);
                rootCanvas = null;
            }
            BuildBoardCanvas();
            SwitchTab(prevTab);
            RefreshStatsLabels();
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(wasActive);
        }

        public void ShowBoard()
        {
            SyncMountTransform();
            RefreshStatsLabels();
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(true);
        }

        public void HideBoard()
        {
            if (rootCanvas != null) rootCanvas.gameObject.SetActive(false);
        }

        public void SyncMountTransform()
        {
            if (rootCanvas == null || boardMount == null) return;
            // Offset slightly inward & up from the curved cabin wall so the larger console never clips into equipment racks
            rootCanvas.transform.position = boardMount.position - boardMount.forward * 0.16f + boardMount.up * 0.08f;
            rootCanvas.transform.rotation = boardMount.rotation;
            rootCanvas.transform.localScale = Vector3.one * WorldScale;
        }

        /// <summary>
        /// Records completed or attempted mission stats into PlayerPrefs and refreshes the console.
        /// </summary>
        public void RecordMissionOutcome(in SpacewalkStatePacket state, bool won)
        {
            int completedTasks = CountBits(state.completedMask);
            int totalTasks = PlayerPrefs.GetInt(PrefTasksRepaired, 0) + completedTasks;
            PlayerPrefs.SetInt(PrefTasksRepaired, totalTasks);

            int bestScore = Mathf.Max(PlayerPrefs.GetInt(PrefBestScore, 0), state.score);
            PlayerPrefs.SetInt(PrefBestScore, bestScore);

            if (won)
            {
                int missions = PlayerPrefs.GetInt(PrefMissionsCompleted, 0) + 1;
                PlayerPrefs.SetInt(PrefMissionsCompleted, missions);

                float prevBestTime = PlayerPrefs.GetFloat(PrefBestTimeSec, 0f);
                if (prevBestTime <= 0.1f || state.missionTime < prevBestTime)
                {
                    PlayerPrefs.SetFloat(PrefBestTimeSec, state.missionTime);
                }
            }

            if (state.debrisWaveCount > 0)
            {
                int prevDodged = PlayerPrefs.GetInt(PrefDebrisDodged, 0);
                PlayerPrefs.SetInt(PrefDebrisDodged, prevDodged + state.debrisWaveCount);
            }

            PlayerPrefs.Save();
            RefreshStatsLabels();
        }

        private static int CountBits(int mask)
        {
            int c = 0;
            while (mask != 0)
            {
                c += mask & 1;
                mask >>= 1;
            }
            return c;
        }

        private void RefreshStatsLabels()
        {
            int missions = PlayerPrefs.GetInt(PrefMissionsCompleted, 0);
            int bestScore = PlayerPrefs.GetInt(PrefBestScore, 0);
            float bestTime = PlayerPrefs.GetFloat(PrefBestTimeSec, 0f);
            int tasks = PlayerPrefs.GetInt(PrefTasksRepaired, 0);
            int debris = PlayerPrefs.GetInt(PrefDebrisDodged, 0);

            statMissionsVal?.SetText(missions.ToString());
            statBestScoreVal?.SetText(bestScore.ToString());
            if (statBestTimeVal != null)
            {
                if (bestTime > 0.1f)
                {
                    int m = Mathf.FloorToInt(bestTime / 60f);
                    int s = Mathf.FloorToInt(bestTime % 60f);
                    statBestTimeVal.SetText($"{m}:{s:00}");
                }
                else
                {
                    statBestTimeVal.SetText("--:--");
                }
            }
            statTasksVal?.SetText(tasks.ToString());
            statDebrisVal?.SetText(debris.ToString());

            if (statFooterLabel != null)
            {
                statFooterLabel.SetText(missions > 0
                    ? SpacewalkLocalization.T(
                        "Great EVA teamwork! Try switching roles (Holder / Wrench) to master both sides.",
                        "Mahtavaa tiimityötä! Kokeile roolin vaihtoa (Pitäjä / Kiristäjä) oppiaksesi molemmat.")
                    : SpacewalkLocalization.T(
                        "Complete your first ISS Spacewalk mission from the left console to record stats.",
                        "Suorita ensimmäinen avaruuskävelytehtävä vasemmasta paneelista tallentaaksesi tilastot."));
            }
        }

        private void SwitchTab(InfoTab tab)
        {
            currentTab = tab;
            if (factsPanel != null) factsPanel.SetActive(tab == InfoTab.IssFacts);
            if (statsPanel != null) statsPanel.SetActive(tab == InfoTab.MissionStats);
            if (physicsPanel != null) physicsPanel.SetActive(tab == InfoTab.PhysicsGuide);

            tabFactsBtn?.SetSelected(tab == InfoTab.IssFacts);
            tabStatsBtn?.SetSelected(tab == InfoTab.MissionStats);
            tabPhysicsBtn?.SetSelected(tab == InfoTab.PhysicsGuide);

            if (tab == InfoTab.MissionStats) RefreshStatsLabels();
        }

        private void BuildBoardCanvas()
        {
            GameObject canvasGo = new GameObject("SpacecraftInfoBoardCanvas");
            canvasGo.transform.SetParent(transform, false);

            rootCanvas = canvasGo.AddComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.WorldSpace;
            rootCanvas.sortingOrder = 20;

            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            GameObject windowGo = CreateRoundedPanel(canvasGo.transform, "InfoWindow", Vector2.zero, new Vector2(PanelWidth, PanelHeight), PixelFontFactory.LobbyPanelBg);

            // Header bar
            CreateLabel(windowGo.transform, "HeaderTitle", SpacewalkLocalization.T("ISS Crew Console", "ISS-miehistökonsoli"),
                new Vector2(36f, -26f), new Vector2(440f, 54f), 38, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleLeft, true);

            // Gaze-selectable tabs on top right
            tabFactsBtn = CreateTabButton(windowGo.transform, "Tab_ISS", SpacewalkLocalization.T("ISS Info", "ISS-tietoa"),
                new Vector2(496f, -24f), new Vector2(154f, 56f), () => SwitchTab(InfoTab.IssFacts));
            tabStatsBtn = CreateTabButton(windowGo.transform, "Tab_Stats", SpacewalkLocalization.T("Stats", "Tilastot"),
                new Vector2(662f, -24f), new Vector2(146f, 56f), () => SwitchTab(InfoTab.MissionStats));
            tabPhysicsBtn = CreateTabButton(windowGo.transform, "Tab_Physics", SpacewalkLocalization.T("Physics", "Fysiikka"),
                new Vector2(820f, -24f), new Vector2(164f, 56f), () => SwitchTab(InfoTab.PhysicsGuide));

            BuildIssFactsPanel(windowGo.transform);
            BuildStatsPanel(windowGo.transform);
            BuildPhysicsGuidePanel(windowGo.transform);

            SyncMountTransform();
        }

        private void BuildIssFactsPanel(Transform parent)
        {
            factsPanel = CreateSubPanel(parent, "IssFactsPanel");

            CreateLabel(factsPanel.transform, "Subtitle",
                SpacewalkLocalization.T("Fun facts about the International Space Station", "Faktoja Kansainvälisestä avaruusasemasta"),
                new Vector2(36f, -98f), new Vector2(948f, 36f), 24, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            // 2x3 spacious, easy-to-read metric cards
            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Height", "Korkeus"), "408 km",
                SpacewalkLocalization.T("High above the clouds in space", "Korkealla pilvien yläpuolella avaruudessa"),
                new Vector2(36f, -150f), new Vector2(302f, 204f));
            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Speed", "Nopeus"), SpacewalkLocalization.T("27,600 km/h", "27 600 km/h"),
                SpacewalkLocalization.T("Circles Earth 16 times a day!", "Kiertää Maan 16 kertaa päivässä!"),
                new Vector2(359f, -150f), new Vector2(302f, 204f));
            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Solar Power", "Aurinkovoima"), "120 kW",
                SpacewalkLocalization.T("Enough to power about 40 homes at once", "Riittää sähköksi noin 40 kotiin yhtä aikaa"),
                new Vector2(682f, -150f), new Vector2(302f, 204f));

            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Length", "Pituus"), "109 m",
                SpacewalkLocalization.T("As long as a football field", "Jalkapallokentän pituinen"),
                new Vector2(36f, -376f), new Vector2(302f, 204f));
            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Weight", "Massa"), SpacewalkLocalization.T("420 tons", "420 tonnia"),
                SpacewalkLocalization.T("16 connected rooms in orbit", "16 yhdistettyä moduulia kiertoradalla"),
                new Vector2(359f, -376f), new Vector2(302f, 204f));
            CreateMetricCard(factsPanel.transform,
                SpacewalkLocalization.T("Floating", "Painottomuus"), SpacewalkLocalization.T("Freefall", "Vapaa pudotus"),
                SpacewalkLocalization.T("Falling around Earth makes you float", "Putoaminen Maan ympäri saa leijumaan"),
                new Vector2(682f, -376f), new Vector2(302f, 204f));

            CreateLabel(factsPanel.transform, "BottomNote",
                SpacewalkLocalization.T("Look out the round window in front of you to watch Earth spin below!", "Katso edessäsi olevasta ikkunasta ja näe Maan pyörivän alapuolella!"),
                new Vector2(36f, -608f), new Vector2(948f, 44f), 22, new Color(0.48f, 0.82f, 1f), TextAnchor.MiddleCenter, false);
        }

        private void BuildStatsPanel(Transform parent)
        {
            statsPanel = CreateSubPanel(parent, "MissionStatsPanel");

            CreateLabel(statsPanel.transform, "Subtitle",
                SpacewalkLocalization.T("Your spacewalk scoreboard and mission log", "Avaruuskävelyn tulostaulu ja tehtäväloki"),
                new Vector2(36f, -98f), new Vector2(948f, 36f), 24, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            statMissionsVal = CreateStatCard(statsPanel.transform, SpacewalkLocalization.T("Missions Won", "Suoritetut tehtävät"), "0", new Vector2(36f, -156f), new Vector2(302f, 186f));
            statBestScoreVal = CreateStatCard(statsPanel.transform, SpacewalkLocalization.T("Best Score", "Paras tulos"), "0", new Vector2(359f, -156f), new Vector2(302f, 186f));
            statBestTimeVal = CreateStatCard(statsPanel.transform, SpacewalkLocalization.T("Fastest Time", "Nopein aika"), "--:--", new Vector2(682f, -156f), new Vector2(302f, 186f));

            statTasksVal = CreateStatCard(statsPanel.transform, SpacewalkLocalization.T("Repairs Done", "Korjaukset"), "0", new Vector2(166f, -368f), new Vector2(332f, 182f));
            statDebrisVal = CreateStatCard(statsPanel.transform, SpacewalkLocalization.T("Debris Dodged", "Väistetty romu"), "0", new Vector2(522f, -368f), new Vector2(332f, 182f));

            statFooterLabel = CreateLabel(statsPanel.transform, "StatFooter", "",
                new Vector2(36f, -586f), new Vector2(948f, 56f), 22, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false);
        }

        private void BuildPhysicsGuidePanel(Transform parent)
        {
            physicsPanel = CreateSubPanel(parent, "PhysicsGuidePanel");

            CreateLabel(physicsPanel.transform, "Subtitle",
                SpacewalkLocalization.T("How space physics works at each repair station", "Miten avaruusfysiikka toimii kullakin korjausasemalla"),
                new Vector2(36f, -96f), new Vector2(948f, 34f), 23, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleLeft, false);

            CreateGuideRow(physicsPanel.transform, "1",
                SpacewalkLocalization.T("Hull patch", "Rungon paikkaus"),
                SpacewalkLocalization.T("Super fast space rocks", "Huippunopea avaruusromu"),
                SpacewalkLocalization.T(
                    "Tiny space rocks zoom faster than a jet!\nHold the gold patch flat while your partner locks it.",
                    "Pienikin avaruuskivi kiitää hävittäjää nopeammin!\nPidä kultaista paikkaa tasaisesti, kun parisi lukitsee sen."),
                new Vector2(36f, -142f));
            CreateGuideRow(physicsPanel.transform, "2",
                SpacewalkLocalization.T("Solar wings", "Aurinkosiivet"),
                SpacewalkLocalization.T("Balanced space power", "Tasapainoinen aurinkovoima"),
                SpacewalkLocalization.T(
                    "Both solar wings must open to keep the station balanced!\nEach astronaut deploys one side until both wings lock open.",
                    "Molemmat aurinkosiivet on avattava aseman tasapainon vuoksi!\nKumpikin astronautti avaa oman puolensa lukitukseen asti."),
                new Vector2(36f, -278f));
            CreateGuideRow(physicsPanel.transform, "3",
                SpacewalkLocalization.T("Space antenna", "Avaruusantenni"),
                SpacewalkLocalization.T("Matching radio waves", "Radioaaltojen viritys"),
                SpacewalkLocalization.T(
                    "Radio signals travel as invisible waves!\nMatch both wave frequency (speed) and amplitude (height) to lock on.",
                    "Radiosignaalit kulkevat näkymättöminä aaltoina!\nSäädä sekä taajuus (nopeus) että amplitudi (korkeus) kohdalleen."),
                new Vector2(36f, -414f));
            CreateGuideRow(physicsPanel.transform, "4",
                SpacewalkLocalization.T("Coolant valve", "Jäähdytysventtiili"),
                SpacewalkLocalization.T("Safe gas pressure", "Turvallinen kaasunpaine"),
                SpacewalkLocalization.T(
                    "Trapped gas shoots out like a rocket!\nHold the vent lever until green, then twist the valve shut.",
                    "Paineistettu kaasu syöksyy ulos kuin raketti!\nPidä ilmausvipua vihreään asti ja kierrä sitten venttiili kiinni."),
                new Vector2(36f, -550f));
        }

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

        private static void CreateMetricCard(Transform parent, string title, string bigValue, string desc, Vector2 pos, Vector2 size)
        {
            GameObject card = CreateTopLeftCard(parent, "Card_" + title, pos, size, PixelFontFactory.OculusTileIdle);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 16);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            CreateFlowLabel(card.transform, "Title", title, 21, PixelFontFactory.OculusTextSubtle, TextAnchor.UpperLeft, false, 1.02f);
            CreateFlowLabel(card.transform, "Value", bigValue, 36, new Color(0.45f, 0.84f, 1f), TextAnchor.UpperLeft, true, 0.92f);

            // Push description cleanly below value with a subtle extra top margin
            GameObject descSpacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            descSpacer.transform.SetParent(card.transform, false);
            descSpacer.GetComponent<LayoutElement>().minHeight = 2f;
            descSpacer.GetComponent<LayoutElement>().preferredHeight = 2f;

            CreateFlowLabel(card.transform, "Desc", desc, 20, PixelFontFactory.OculusTextPrimary, TextAnchor.UpperLeft, false, 1.02f);
        }

        private static PixelLabel CreateStatCard(Transform parent, string title, string initialVal, Vector2 pos, Vector2 size)
        {
            GameObject card = CreateTopLeftCard(parent, "Stat_" + title, pos, size, PixelFontFactory.OculusTileIdle);

            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(18, 18, 20, 18);
            vlg.spacing = 10f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            CreateFlowLabel(card.transform, "Title", title, 23, PixelFontFactory.OculusTextSubtle, TextAnchor.MiddleCenter, false, 1.02f);
            return CreateFlowLabel(card.transform, "Val", initialVal, 52, new Color(0.36f, 0.92f, 0.64f), TextAnchor.MiddleCenter, true, 0.95f);
        }

        private static void CreateGuideRow(Transform parent, string stepNumber, string title, string tag, string desc, Vector2 pos)
        {
            GameObject card = CreateTopLeftCard(parent, "Guide_" + title, pos, new Vector2(948f, 122f), PixelFontFactory.OculusTileIdle);

            // Large subtle watermark step number pinned on the right
            CreateLabel(card.transform, "StepNum", stepNumber,
                new Vector2(800f, -6f), new Vector2(124f, 110f), 92, new Color(0.55f, 0.85f, 1f, 0.16f), TextAnchor.MiddleRight, true);

            // Margin-driven vertical stack for title, tag, and description
            GameObject content = CreateSubPanel(card.transform, "Content");
            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(26, 152, 14, 14);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            CreateFlowLabel(content.transform, "Title", title, 24, new Color(0.45f, 0.84f, 1f), TextAnchor.UpperLeft, true, 1.00f);
            CreateFlowLabel(content.transform, "Tag", tag, 15, PixelFontFactory.OculusTextSubtle, TextAnchor.UpperLeft, false, 1.00f);
            CreateFlowLabel(content.transform, "Desc", desc, 18, PixelFontFactory.OculusTextPrimary, TextAnchor.UpperLeft, false, 1.04f);
        }

        private static GameObject CreateTopLeftCard(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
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
            return go;
        }

        private static VRGazeButton CreateTabButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Action onClick)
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

            CreateLabel(go.transform, "Label", label, Vector2.zero, size, 20, PixelFontFactory.OculusTextPrimary, TextAnchor.MiddleCenter, true);

            GameObject fillGo = new GameObject("DwellFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(go.transform, false);
            fillGo.transform.SetAsFirstSibling();
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = PixelFontFactory.GetSolidButtonSprite();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(0.18f, 0.58f, 1f, 0.55f);
            fillImg.raycastTarget = false;

            var gazeBtn = go.GetComponent<VRGazeButton>();
            gazeBtn.Configure(bg, fillImg, onClick, 0.85f, false, 6f);
            return gazeBtn;
        }

        private static PixelLabel CreateFlowLabel(Transform parent, string name, string text, int fontSize, Color color, TextAnchor align, bool bold, float lineSpacing)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var lbl = go.AddComponent<PixelLabel>();
            lbl.Configure(fontSize, color, align, lineSpacing, bold);
            lbl.SetText(text);
            return lbl;
        }

        private static PixelLabel CreateLabel(Transform parent, string name, string text, Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor align, bool bold, float lineSpacing = 1.04f)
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
            lbl.Configure(fontSize, color, align, lineSpacing, bold);
            lbl.SetText(text);
            return lbl;
        }
    }
}
