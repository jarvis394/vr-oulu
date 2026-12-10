using System;
using UnityEngine;

namespace Spacewalk
{
    public enum SpacewalkLanguage
    {
        English = 0,
        Finnish = 1
    }

    /// <summary>
    /// Central runtime localization service for Spacewalk (English default, Finnish toggle).
    /// Fires OnLanguageChanged so all active VR panels, HUD gauges, and Free Roam cards refresh live.
    /// </summary>
    public static class SpacewalkLocalization
    {
        public static SpacewalkLanguage Current { get; private set; } = SpacewalkLanguage.English;
        public static bool IsFinnish => Current == SpacewalkLanguage.Finnish;

        public static event Action<SpacewalkLanguage> OnLanguageChanged;

        public static void SetLanguage(SpacewalkLanguage language)
        {
            if (Current == language) return;
            Current = language;
            OnLanguageChanged?.Invoke(Current);
        }

        public static void ToggleLanguage()
        {
            SetLanguage(IsFinnish ? SpacewalkLanguage.English : SpacewalkLanguage.Finnish);
        }

        public static string T(string english, string finnish) => IsFinnish ? finnish : english;

        public static string RoleName(EVARole role)
        {
            switch (role)
            {
                case EVARole.Holder: return T("Holder", "Pitäjä");
                case EVARole.Wrench: return T("Wrench", "Kiristäjä");
                default: return "";
            }
        }

        public static string StationShortTitle(int anchorIndex, string fallbackName)
        {
            switch (anchorIndex)
            {
                case 0: return T("Solar Array", "Aurinkopaneeli");
                case 1: return T("Coolant Valve", "Jäähdytysventtiili");
                case 2: return T("Comms Dish", "Antenni");
                case 3: return T("Thermal Patch", "Lämpöpaikka");
                case 4: return T("Cupola View", "Cupola-näkymä");
                case 5: return T("Port Overlook", "Paapuurin näkymä");
                default: return TranslateRuntimeText(fallbackName);
            }
        }

        /// <summary>
        /// Translates scene-serialized English strings (prompt labels, station names, Free Roam cards)
        /// into Finnish at runtime when Finnish is active.
        /// </summary>
        public static string TranslateRuntimeText(string text)
        {
            if (!IsFinnish || string.IsNullOrEmpty(text)) return text;

            // Exact matches for scene-baked prompts, station names, and Free Roam science cards
            switch (text)
            {
                case "Shield Cover": return "Suojakilpi";
                case "Shield Cover Active": return "Suojakilpi aktiivinen";
                case "Hold Bleed Lever": return "Pidä ilmausvipua";
                case "Twist Valve Wheel": return "Kierrä venttiilipyörää";
                case "Frequency (Twist L/R)": return "Taajuus (Kierrä V/O)";
                case "Amplitude (Twist L/R)": return "Amplitudi (Kierrä V/O)";
                case "Press Thermal Patch": return "Paina lämpöpaikkaa";
                case "Interact": return "Käytä";
                case "INTERACT": return "KÄYTÄ";
                case "Solar Wings Deploy": return "Aurinkosiipien avaus";
                case "Coolant Valve Bleed": return "Jäähdytysventtiilin ilmaus";
                case "Antenna Wave Tune": return "Antennin viritys";
                case "Hull Thermal Patch": return "Rungon lämpöpaikka";
                case "Why Astronauts Float": return "Miksi astronautit leijuvat";
                case "The ISS zooms around Earth at 27,600 km/h, so fast it keeps falling around the planet instead of hitting it!":
                    return "ISS kiitää Maan ympäri 27 600 km/h nopeudella – niin nopeasti, että se putoaa jatkuvasti planeetan ympäri osumatta siihen!";
                case "Push & Push Back": return "Voima ja vastavoima";
                case "In space, every push has an equal push back. Turning a wrench without holding on will spin you right around!":
                    return "Avaruudessa jokaisella työnnöllä on yhtä suuri vastavoima. Jakoavaimen kääntäminen ilman tukea pyöräyttää sinut ympäri!";
                case "Space Junk Shields": return "Avaruusromun suojakilvet";
                case "Even a tiny speck of paint in orbit flies faster than a jet. Layered metal shields stop it before it hits the station.":
                    return "Pienikin maalihiukkanen kiertoradalla lentää hävittäjää nopeammin. Kerrostetut metallikilvet pysäyttävät sen ennen asemaa.";
            }

            // Prefix/dynamic scene-baked patterns
            if (text.StartsWith("Seal Clamp "))
                return "Lukitse kiinnike " + text.Substring("Seal Clamp ".Length);
            if (text.StartsWith("Snap: "))
                return "Siirry: " + TranslateRuntimeText(text.Substring("Snap: ".Length));
            if (text.StartsWith("Frequency "))
                return "Taajuus " + text.Substring("Frequency ".Length);
            if (text.StartsWith("Amplitude "))
                return "Amplitudi " + text.Substring("Amplitude ".Length);
            if (text.Contains("Solar") && text.Contains("Crank"))
                return "Kierrä aurinkosiiven kampea";
            if (text.Contains("Port Wing"))
                return "Paapuurin aurinkosiipi";
            if (text.Contains("Starboard Wing"))
                return "Tyyrpuurin aurinkosiipi";

            return text;
        }
    }
}
