using System;
using UnityEngine;

namespace Spacewalk
{
    public enum EVARole
    {
        None = 0,
        Holder = 1,    // Anchor / Stabilizer / Spotter
        Wrench = 2     // Tool / Operator
    }

    public enum EVAGameMode
    {
        MissionSoloAI = 0,
        MissionLanHost = 1,
        MissionLanClient = 2,
        FreelookTour = 4
    }

    public enum EVAComfortMode
    {
        TetherGlide = 0,
        FadeSnap = 1
    }

    public enum EVAPhase
    {
        Launcher = 0,
        Countdown = 1,
        Playing = 2,
        Win = 3,
        Lose = 4,
        Freelook = 5
    }

    public enum EVATaskKind
    {
        SolarPanel = 0,
        CoolantValve = 1,
        CommsDish = 2,
        ThermalPatch = 3
    }

    public enum EVAInteractKind
    {
        None = 0,
        HoldHandle = 1,
        TwistTool = 2,
        HandrailAnchor = 3,
        WhippleShield = 4,
        SciencePlacard = 5
    }

    [Serializable]
    public struct PlayerPosePacket
    {
        public int role;          // EVARole
        public int anchorIndex;
        public float yaw;         // degrees
        public float pitch;       // degrees
        public float roll;        // degrees (+ clockwise)
        public int isHolding;     // 0 or 1
        public int isAimingTool;  // 0 or 1
        public int isCovered;     // 0 or 1
        public int twistSeq;      // monotonically increasing on each twist impulse
        public int twistDir;      // +1 clockwise, -1 counter-clockwise
        public string targetId;   // hovered interactable id
    }

    [Serializable]
    public struct SpacewalkStatePacket
    {
        public int phase;             // EVAPhase
        public int sessionSeed;
        public float missionTime;
        public float o2Seconds;
        public float suitIntegrity;
        public int score;

        public int activeTaskIndex;   // 0..3
        public int completedMask;     // bitmask of completed chores
        public float taskStability;   // 0..1 (holder steadiness / pressure / alignment)
        public int taskStep;          // current bolt / clamp / stage
        public int taskSubProgress;   // clicks on current bolt/valve
        public float taskAuxA;        // dish angle / valve pressure
        public float taskAuxB;        // dish angular velocity / vent recoil

        public float debrisNextTime;
        public int debrisWarning;     // 0 or 1
        public int debrisWaveCount;
        public int debrisHitMask;     // bit 0 = holder, bit 1 = wrench

        public int clickSeq;
        public int stepCompleteSeq;
        public int taskCompleteSeq;
        public int recoilSeq;
        public string endReason;      // "secured", "o2", "suit"

        // AI partner pose synced from authority
        public int aiRole;
        public int aiAnchorIndex;
        public float aiYaw;
        public float aiPitch;
        public float aiRoll;
        public int aiIsHolding;
        public int aiIsAimingTool;
        public int aiIsCovered;

        // Remote human pose & lobby info mirrored from host
        public int hostRole;
        public int hostAnchorIndex;
        public float hostYaw;
        public float hostPitch;
        public float hostRoll;
        public int hostIsHolding;
        public int hostIsAimingTool;
        public int hostIsCovered;
        public string hostName;
        public string hostColorHex;
        public int connectedPlayers;
        public float roomReadyElapsed;
    }

    [Serializable]
    public struct DiscoveredHostInfo
    {
        public string hostName;
        public string colorHex;
        public string ipAddress;
        public int port;
        public int playerCount;
        public float lastSeenRealtime;
    }

    /// <summary>
    /// Assigns each phone a memorable CS2-bot-style astronaut callsign and distinct color badge.
    /// </summary>
    public static class SpacewalkDeviceIdentity
    {
        private static readonly string[] BotNames =
        {
            "Cliffe", "Steel", "Vance", "Quade", "Reed", "Ringo",
            "Troy", "Wally", "Zane", "Yogi", "Boyd", "Cecil",
            "Derrick", "Elliot", "Finley", "Graham", "Hank", "Ivan",
            "Jett", "Kobe", "Leon", "Maverick", "Niles", "Otis",
            "Perry", "Quinn", "Riggs", "Vitaliy", "Bender", "Gabe"
        };

        private static readonly string[] BadgeHexColors =
        {
            "#2B86FF", // Oculus Blue
            "#22C58B", // Emerald
            "#F59E0B", // Amber
            "#EC4899", // Magenta
            "#8B5CF6", // Violet
            "#06B6D4", // Cyan
            "#EF4444", // Coral Red
            "#84CC16"  // Lime
        };

        private static string cachedName;
        private static string cachedColorHex;

        public static string DeviceName
        {
            get
            {
                EnsureInitialized();
                return cachedName;
            }
        }

        public static string DeviceColorHex
        {
            get
            {
                EnsureInitialized();
                return cachedColorHex;
            }
        }

        public static Color DeviceColor => ParseColor(DeviceColorHex);

        public static Color ParseColor(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c))
                return c;
            return new Color(0.168f, 0.525f, 1f, 1f);
        }

        private static void EnsureInitialized()
        {
            if (!string.IsNullOrEmpty(cachedName)) return;

            int hash = Math.Abs((SystemInfo.deviceUniqueIdentifier + SystemInfo.deviceName + Environment.MachineName).GetHashCode());
            int nameIdx = PlayerPrefs.GetInt("SW_BotNameIdx", -1);
            int colIdx = PlayerPrefs.GetInt("SW_BotColorIdx", -1);

            if (nameIdx < 0 || nameIdx >= BotNames.Length)
            {
                nameIdx = (hash + UnityEngine.Random.Range(0, BotNames.Length)) % BotNames.Length;
                PlayerPrefs.SetInt("SW_BotNameIdx", nameIdx);
            }
            if (colIdx < 0 || colIdx >= BadgeHexColors.Length)
            {
                colIdx = (hash / 7 + UnityEngine.Random.Range(0, BadgeHexColors.Length)) % BadgeHexColors.Length;
                PlayerPrefs.SetInt("SW_BotColorIdx", colIdx);
            }
            PlayerPrefs.Save();

            cachedName = BotNames[nameIdx];
            cachedColorHex = BadgeHexColors[colIdx];
        }
    }

    public static class SpacewalkConstants
    {
        public const float DefaultO2Seconds = 270f; // 4m 30s classroom round
        public const float DebrisWarnSeconds = 4.0f;
        public const float TwistTriggerDeg = 24f;
        public const float TwistResetDeg = 10f;
        public const float SteadyThreshold = 0.5f;
        public const float RoomStartDelaySeconds = 5.0f;
        public const int LanDiscoveryPort = 47777;
        public const int LanGamePort = 47778;
    }
}
