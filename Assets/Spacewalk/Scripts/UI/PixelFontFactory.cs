using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Spacewalk
{
    public enum OculusIconKind
    {
        None = 0,
        QrCode = 1,
        Exit = 2,
        Teleport = 3,
        DebrisAlert = 4,
        Solo = 5,
        Wifi = 6,
        FreeRoam = 7,
        Holder = 8,
        Wrench = 9,
        Back = 10,
        Check = 11,
        CreateLobby = 12
    }

    /// <summary>
    /// Provides Google Sans typography and Meta/Oculus Quest-inspired UI sprites & crisp procedural icons.
    /// </summary>
    public static class PixelFontFactory
    {
        private static Font cachedRegularFont;
        private static Font cachedBoldFont;
        private static Sprite cachedPanelSprite;
        private static Sprite cachedTileSprite;
        private static Sprite cachedPillSprite;
        private static readonly Dictionary<long, Sprite> capsuleSpriteCache = new Dictionary<long, Sprite>();
        private static Sprite cachedCircleSprite;
        private static Sprite cachedRingSprite;
        private static Sprite cachedFillSprite;
        private static Sprite cachedFlagEnSprite;
        private static Sprite cachedFlagFiSprite;
        private static readonly Dictionary<OculusIconKind, Sprite> iconCache = new Dictionary<OculusIconKind, Sprite>();

        // Oculus / Meta Quest Horizon OS palette
        public static readonly Color OculusPanelBg      = new Color(0.065f, 0.095f, 0.130f, 0.85f); // #111821 85% opaque dark slate glass
        public static readonly Color LobbyPanelBg = new Color(OculusPanelBg.r, OculusPanelBg.g, OculusPanelBg.b, 1f);
        public static readonly Color OculusTileIdle     = new Color(0.184f, 0.227f, 0.267f, 0.94f); // #2F3A44 soft slate tile
        public static readonly Color OculusTileHover    = new Color(0.325f, 0.376f, 0.424f, 0.97f); // #53606C frosted hover (like Quest Link)
        public static readonly Color OculusTileActive   = new Color(0.106f, 0.455f, 0.894f, 1.00f); // #1B74E4 crisp Oculus blue
        public static readonly Color OculusTileDisabled = new Color(0.125f, 0.157f, 0.192f, 0.65f);
        public static readonly Color OculusPillIdle     = new Color(0.204f, 0.247f, 0.290f, 0.94f);
        public static readonly Color OculusTextPrimary  = new Color(0.953f, 0.969f, 0.984f, 1.00f);
        public static readonly Color OculusTextSubtle   = new Color(0.651f, 0.706f, 0.761f, 1.00f);
        public static readonly Color OculusAlertRed     = new Color(0.840f, 0.200f, 0.235f, 0.96f);
        public static readonly Color OculusAlertAmber   = new Color(0.820f, 0.470f, 0.120f, 0.96f);
        public static readonly Color OculusSafeGreen    = new Color(0.145f, 0.560f, 0.365f, 0.95f);

        public static Font GetPixelFont() => GetBodyFont();

        public static Font GetBodyFont()
        {
            if (cachedRegularFont != null) return cachedRegularFont;
            cachedRegularFont = Resources.Load<Font>("GoogleSans-Medium");
            if (cachedRegularFont == null) cachedRegularFont = Resources.Load<Font>("GoogleSans-Bold");
            if (cachedRegularFont == null) cachedRegularFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return cachedRegularFont;
        }

        public static Font GetBoldFont()
        {
            if (cachedBoldFont != null) return cachedBoldFont;
            cachedBoldFont = Resources.Load<Font>("GoogleSans-Bold");
            if (cachedBoldFont == null) cachedBoldFont = GetBodyFont();
            return cachedBoldFont;
        }

        /// <summary>
        /// Large soft-rounded Oculus window panel sprite (9-sliced at 100 PPU for exact pixel corner radii).
        /// </summary>
        public static Sprite GetPixelBoxSprite()
        {
            if (cachedPanelSprite != null) return cachedPanelSprite;
            cachedPanelSprite = BuildRoundedRectSprite(64, 16f, 1.25f,
                new Color(1f, 1f, 1f, 0.14f),
                new Color(1f, 1f, 1f, 1f));
            return cachedPanelSprite;
        }

        /// <summary>
        /// Clean Oculus rounded tile / button sprite (9-sliced at 100 PPU).
        /// </summary>
        public static Sprite GetSolidButtonSprite()
        {
            if (cachedTileSprite != null) return cachedTileSprite;
            cachedTileSprite = BuildRoundedRectSprite(48, 12f, 1.0f,
                new Color(1f, 1f, 1f, 0.08f),
                new Color(1f, 1f, 1f, 1f));
            return cachedTileSprite;
        }

        /// <summary>
        /// Crisp slim pill sprite (5px corner radius at 100 PPU) so 10-12px progress bars have clean semicircular caps.
        /// </summary>
        public static Sprite GetPillSprite()
        {
            if (cachedPillSprite != null) return cachedPillSprite;
            cachedPillSprite = BuildRoundedRectSprite(24, 5f, 0f, Color.white, Color.white);
            return cachedPillSprite;
        }

        /// <summary>
        /// Exact-aspect 2x supersampled capsule/pill sprite (non-sliced) so both the pill button background
        /// and Image.Type.Filled horizontal dwell highlight share the exact same silhouette with zero corner overflow.
        /// </summary>
        public static Sprite GetCapsulePillSprite(int width = 248, int height = 72)
        {
            width = Mathf.Max(height, width);
            height = Mathf.Max(16, height);
            long key = ((long)width << 32) | (uint)height;
            if (capsuleSpriteCache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            int w = width * 2;
            int h = height * 2;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[w * h];
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float radius = halfH - 2f;
            float straightHalf = Mathf.Max(0f, halfW - radius - 2f);

            for (int y = 0; y < h; y++)
            {
                float dy = (y + 0.5f) - halfH;
                float dy2 = dy * dy;
                int rowOffset = y * w;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs((x + 0.5f) - halfW) - straightHalf);
                    float dist = Mathf.Sqrt(dx * dx + dy2) - radius;
                    float alpha = Mathf.Clamp01(0.75f - dist);
                    pixels[rowOffset + x] = alpha > 0.001f ? new Color(1f, 1f, 1f, alpha) : Color.clear;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 200f);
            capsuleSpriteCache[key] = sp;
            return sp;
        }

        /// <summary>
        /// Crisp anti-aliased circle sprite for player color dots & reticles.
        /// </summary>
        public static Sprite GetCircleSprite()
        {
            if (cachedCircleSprite != null) return cachedCircleSprite;
            const int sz = 48;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = sz * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dy = (y + 0.5f) - half;
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, false);
            cachedCircleSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), sz);
            return cachedCircleSprite;
        }

        /// <summary>
        /// Crisp anti-aliased circular ring sprite for Radial360 gaze dwell progress (fixed 12 o'clock origin).
        /// </summary>
        public static Sprite GetRingSprite()
        {
            if (cachedRingSprite != null) return cachedRingSprite;
            const int sz = 96;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = sz * 0.5f;
            float outerR = half - 2.0f;
            float innerR = outerR - 11.0f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dy = (y + 0.5f) - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerA = Mathf.Clamp01(outerR - dist + 0.5f);
                    float innerA = Mathf.Clamp01(dist - innerR + 0.5f);
                    float a = Mathf.Min(outerA, innerA);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, false);
            cachedRingSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), sz);
            return cachedRingSprite;
        }

        public static Sprite GetSolidPixelSprite()
        {
            if (cachedFillSprite != null) return cachedFillSprite;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    tex.SetPixel(x, y, Color.white);
            tex.Apply(false, false);
            cachedFillSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return cachedFillSprite;
        }

        public static Sprite GetOculusIcon(OculusIconKind kind)
        {
            if (kind == OculusIconKind.None) return null;
            if (iconCache.TryGetValue(kind, out Sprite cached) && cached != null) return cached;

            Sprite sp = BuildIconSprite(kind);
            iconCache[kind] = sp;
            return sp;
        }

        /// <summary>
        /// Crisp anti-aliased rounded-corner flag icon (UK Union Jack for English, Nordic Cross for Finnish).
        /// </summary>
        public static Sprite GetLanguageFlagSprite(bool finnish)
        {
            if (finnish)
            {
                if (cachedFlagFiSprite == null) cachedFlagFiSprite = BuildFlagSprite(true);
                return cachedFlagFiSprite;
            }
            if (cachedFlagEnSprite == null) cachedFlagEnSprite = BuildFlagSprite(false);
            return cachedFlagEnSprite;
        }

        private static Sprite BuildFlagSprite(bool finnish)
        {
            const int w = 96;
            const int h = 64;
            const float radius = 8f;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color white = new Color(0.97f, 0.98f, 0.99f, 1f);
            Color fiBlue = new Color(0.00f, 0.21f, 0.50f, 1f);
            Color ukBlue = new Color(0.01f, 0.13f, 0.41f, 1f);
            Color ukRed = new Color(0.78f, 0.06f, 0.18f, 1f);

            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float innerHalfW = halfW - radius - 0.5f;
            float innerHalfH = halfH - radius - 0.5f;
            float invDiagLen = 1f / Mathf.Sqrt(w * w + h * h);

            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f;
                float ny = py / h;

                for (int x = 0; x < w; x++)
                {
                    float px = x + 0.5f;
                    float nx = px / w;

                    float qx = Mathf.Abs(px - halfW) - innerHalfW;
                    float qy = Mathf.Abs(py - halfH) - innerHalfH;
                    float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                               + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float maskAlpha = Mathf.Clamp01(0.5f - dist);
                    if (maskAlpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color col;
                    if (finnish)
                    {
                        // Official Finnish flag proportions: vertical bar 5/18..8/18, horizontal bar 4/11..7/11
                        float dx = Mathf.Max(0f, Mathf.Max(0.278f - nx, nx - 0.444f)) * w;
                        float dy = Mathf.Max(0f, Mathf.Max(0.364f - ny, ny - 0.636f)) * h;
                        float crossAlpha = Mathf.Max(Mathf.Clamp01(0.75f - dx), Mathf.Clamp01(0.75f - dy));
                        col = Color.Lerp(white, fiBlue, crossAlpha);
                    }
                    else
                    {
                        col = ukBlue;

                        float d1 = ((px - halfW) * h - (py - halfH) * w) * invDiagLen;
                        float d2 = ((px - halfW) * h + (py - halfH) * w) * invDiagLen;

                        // White diagonal saltires
                        float whiteDiag = Mathf.Max(
                            Mathf.Clamp01(6.6f - Mathf.Abs(d1)),
                            Mathf.Clamp01(6.6f - Mathf.Abs(d2)));
                        col = Color.Lerp(col, white, whiteDiag);

                        // Counterchanged red diagonal stripes
                        float redD1 = px < halfW ? d1 + 1.8f : d1 - 1.8f;
                        float redD2 = px < halfW ? d2 - 1.8f : d2 + 1.8f;
                        float redDiag = Mathf.Max(
                            Mathf.Clamp01(2.2f - Mathf.Abs(redD1)),
                            Mathf.Clamp01(2.2f - Mathf.Abs(redD2)));
                        col = Color.Lerp(col, ukRed, redDiag);

                        // Central white cross (St George's fimbriation)
                        float cx = Mathf.Abs(px - halfW);
                        float cy = Mathf.Abs(py - halfH);
                        float whiteCross = Mathf.Max(Mathf.Clamp01(9.6f - cx), Mathf.Clamp01(9.6f - cy));
                        col = Color.Lerp(col, white, whiteCross);

                        // Central red cross
                        float redCross = Mathf.Max(Mathf.Clamp01(5.8f - cx), Mathf.Clamp01(5.8f - cy));
                        col = Color.Lerp(col, ukRed, redCross);
                    }

                    // Subtle crisp inner border so both flags read cleanly against dark glass
                    float border = Mathf.Clamp01(1.0f - Mathf.Abs(dist + 0.7f));
                    col = Color.Lerp(col, white, border * 0.22f);
                    col.a = maskAlpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildRoundedRectSprite(int size, float radius, float borderThickness, Color borderColor, Color fillColor)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            float half = size * 0.5f;
            float boxHalf = half - radius - 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half) - boxHalf;
                    float py = Mathf.Abs((y + 0.5f) - half) - boxHalf;
                    float dist = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    if (outerAlpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color col = fillColor;
                    if (borderThickness > 0.01f)
                    {
                        float innerMix = Mathf.Clamp01(0.5f - (dist + borderThickness));
                        col = Color.Lerp(borderColor, fillColor, innerMix);
                    }
                    col.a *= outerAlpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(false, false);
            int pad = Mathf.CeilToInt(radius + 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(pad, pad, pad, pad));
        }

        private static Sprite BuildIconSprite(OculusIconKind kind)
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[s * s];

            void Plot(int x, int y, float a = 1f)
            {
                if (x < 0 || x >= s || y < 0 || y >= s) return;
                int idx = y * s + x;
                px[idx] = new Color(1f, 1f, 1f, Mathf.Max(px[idx].a, Mathf.Clamp01(a)));
            }

            void FillRect(int x0, int y0, int w, int h)
            {
                for (int y = y0; y < y0 + h; y++)
                    for (int x = x0; x < x0 + w; x++)
                        Plot(x, y);
            }

            void StrokeRect(int x0, int y0, int w, int h, int t)
            {
                FillRect(x0, y0, w, t);
                FillRect(x0, y0 + h - t, w, t);
                FillRect(x0, y0, t, h);
                FillRect(x0 + w - t, y0, t, h);
            }

            void DrawCircle(float cx, float cy, float rad, float thickness)
            {
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                        float a = thickness <= 0f
                            ? Mathf.Clamp01(rad - d + 0.6f)
                            : Mathf.Clamp01(thickness * 0.5f - Mathf.Abs(d - rad) + 0.6f);
                        if (a > 0.01f) Plot(x, y, a);
                    }
                }
            }

            void DrawSegment(Vector2 a, Vector2 b, float r)
            {
                Vector2 ab = b - a;
                float lenSq = Mathf.Max(ab.sqrMagnitude, 0.0001f);
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                        float d = Vector2.Distance(p, a + ab * t);
                        float alpha = Mathf.Clamp01(r - d + 0.6f);
                        if (alpha > 0.01f) Plot(x, y, alpha);
                    }
                }
            }

            switch (kind)
            {
                case OculusIconKind.QrCode:
                    // Three classic QR finder squares + data modules
                    StrokeRect(8, 38, 18, 18, 4); FillRect(14, 44, 6, 6);
                    StrokeRect(38, 38, 18, 18, 4); FillRect(44, 44, 6, 6);
                    StrokeRect(8, 8, 18, 18, 4); FillRect(14, 14, 6, 6);
                    FillRect(30, 38, 4, 8); FillRect(30, 26, 8, 6);
                    FillRect(38, 22, 6, 6); FillRect(48, 24, 8, 6);
                    FillRect(34, 12, 6, 6); FillRect(46, 10, 10, 8);
                    FillRect(28, 8, 4, 8);
                    break;

                case OculusIconKind.Exit:
                    // Door frame + arrow pointing right
                    FillRect(12, 12, 5, 40);
                    FillRect(12, 47, 24, 5);
                    FillRect(12, 12, 24, 5);
                    DrawSegment(new Vector2(26, 32), new Vector2(52, 32), 2.8f);
                    DrawSegment(new Vector2(42, 42), new Vector2(52, 32), 2.8f);
                    DrawSegment(new Vector2(42, 22), new Vector2(52, 32), 2.8f);
                    break;

                case OculusIconKind.Teleport:
                    // Location/destination ring + upward teleport beam arc
                    DrawCircle(32, 36, 13, 4.5f);
                    DrawCircle(32, 36, 4.5f, 0f);
                    DrawSegment(new Vector2(32, 10), new Vector2(21, 29), 3.0f);
                    DrawSegment(new Vector2(32, 10), new Vector2(43, 29), 3.0f);
                    break;

                case OculusIconKind.DebrisAlert:
                    // Warning triangle + exclamation
                    DrawSegment(new Vector2(32, 54), new Vector2(10, 14), 3.0f);
                    DrawSegment(new Vector2(32, 54), new Vector2(54, 14), 3.0f);
                    DrawSegment(new Vector2(10, 14), new Vector2(54, 14), 3.0f);
                    DrawSegment(new Vector2(32, 41), new Vector2(32, 27), 2.8f);
                    DrawCircle(32, 20, 3.0f, 0f);
                    break;

                case OculusIconKind.Solo:
                    // Single astronaut silhouette (head + shoulders)
                    DrawCircle(32, 44, 10, 0f);
                    DrawSegment(new Vector2(16, 16), new Vector2(48, 16), 7.5f);
                    DrawSegment(new Vector2(20, 23), new Vector2(44, 23), 7.0f);
                    break;

                case OculusIconKind.Wifi:
                    // Classic 3-arc Wi-Fi icon
                    DrawCircle(32, 16, 4.5f, 0f);
                    for (int y = 16; y < s; y++)
                    {
                        for (int x = 0; x < s; x++)
                        {
                            float dx = (x + 0.5f) - 32f;
                            float dy = (y + 0.5f) - 16f;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            float ang = Mathf.Abs(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg);
                            if (ang <= 46f)
                            {
                                float a1 = Mathf.Clamp01(2.6f - Mathf.Abs(d - 16f));
                                float a2 = Mathf.Clamp01(2.6f - Mathf.Abs(d - 27f));
                                float a3 = Mathf.Clamp01(2.6f - Mathf.Abs(d - 38f));
                                float m = Mathf.Max(a1, Mathf.Max(a2, a3));
                                if (m > 0.01f) Plot(x, y, m);
                            }
                        }
                    }
                    break;

                case OculusIconKind.FreeRoam:
                    // Compass / orbital globe ring
                    DrawCircle(32, 32, 21, 4.2f);
                    DrawSegment(new Vector2(24, 24), new Vector2(42, 42), 3.2f);
                    DrawSegment(new Vector2(29, 35), new Vector2(42, 42), 2.8f);
                    DrawSegment(new Vector2(35, 29), new Vector2(42, 42), 2.8f);
                    break;

                case OculusIconKind.Holder:
                    // Anchor / grip palm + 4 fingers
                    FillRect(20, 14, 24, 20);
                    DrawSegment(new Vector2(22, 32), new Vector2(22, 49), 3.2f);
                    DrawSegment(new Vector2(29, 32), new Vector2(29, 53), 3.2f);
                    DrawSegment(new Vector2(36, 32), new Vector2(36, 52), 3.2f);
                    DrawSegment(new Vector2(43, 32), new Vector2(43, 47), 3.2f);
                    DrawSegment(new Vector2(18, 22), new Vector2(12, 34), 3.2f);
                    break;

                case OculusIconKind.Wrench:
                    // Diagonal wrench silhouette
                    DrawSegment(new Vector2(16, 16), new Vector2(44, 44), 4.8f);
                    DrawCircle(46, 46, 10, 4.2f);
                    DrawCircle(16, 16, 6, 0f);
                    break;

                case OculusIconKind.Back:
                    DrawSegment(new Vector2(46, 32), new Vector2(18, 32), 3.0f);
                    DrawSegment(new Vector2(30, 44), new Vector2(18, 32), 3.0f);
                    DrawSegment(new Vector2(30, 20), new Vector2(18, 32), 3.0f);
                    break;

                case OculusIconKind.Check:
                    DrawSegment(new Vector2(16, 32), new Vector2(28, 20), 3.6f);
                    DrawSegment(new Vector2(28, 20), new Vector2(50, 44), 3.6f);
                    break;

                case OculusIconKind.CreateLobby:
                    // Clean Oculus plus-in-circle icon for Create Lobby
                    DrawCircle(32, 32, 22, 3.6f);
                    DrawSegment(new Vector2(32, 20), new Vector2(32, 44), 3.6f);
                    DrawSegment(new Vector2(20, 32), new Vector2(44, 32), 3.6f);
                    break;
            }

            tex.SetPixels(px);
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
        }
    }

    /// <summary>
    /// Clean sans-serif UI text wrapper using Google Sans (Regular or Bold).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class PixelLabel : MonoBehaviour
    {
        private Text uiText;

        public void Configure(int fontSize, Color color, TextAnchor alignment = TextAnchor.UpperLeft, float lineSpacing = 1.15f, bool bold = false)
        {
            EnsureText();
            uiText.font = bold ? PixelFontFactory.GetBoldFont() : PixelFontFactory.GetBodyFont();
            uiText.fontSize = Mathf.Max(10, fontSize);
            uiText.color = color;
            uiText.alignment = alignment;
            uiText.lineSpacing = lineSpacing;
            uiText.horizontalOverflow = HorizontalWrapMode.Wrap;
            uiText.verticalOverflow = VerticalWrapMode.Overflow;
            uiText.raycastTarget = false;
        }

        public void SetText(string value)
        {
            EnsureText();
            uiText.text = value ?? "";
        }

        public void SetColor(Color color)
        {
            EnsureText();
            uiText.color = color;
        }

        private void EnsureText()
        {
            if (uiText != null) return;
            uiText = GetComponent<Text>();
            if (uiText == null) uiText = gameObject.AddComponent<Text>();
        }
    }
}
