using System;
using UnityEngine;

namespace ApartmentSim.World
{
    /// <summary>
    /// Procedural Texture2D generator mirroring js/textures.js without external image assets.
    /// </summary>
    public static class TextureFactory
    {
        private static Color32 Hex(string hex, byte a = 255)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                return new Color32(
                    (byte)Mathf.RoundToInt(c.r * 255f),
                    (byte)Mathf.RoundToInt(c.g * 255f),
                    (byte)Mathf.RoundToInt(c.b * 255f),
                    a);
            }
            return new Color32(255, 255, 255, a);
        }

        private static Texture2D CreateTex(int w, int h, Color32 fill, bool repeat = true)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
            tex.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = fill;
            tex.SetPixels32(pixels);
            return tex;
        }

        private static void FillRect(Color32[] pixels, int w, int h, int rx, int ry, int rw, int rh, Color32 col)
        {
            int x0 = Mathf.Clamp(rx, 0, w);
            int y0 = Mathf.Clamp(ry, 0, h);
            int x1 = Mathf.Clamp(rx + rw, 0, w);
            int y1 = Mathf.Clamp(ry + rh, 0, h);
            for (int y = y0; y < y1; y++)
            {
                int row = (h - 1 - y) * w; // Top-down canvas coords to Unity bottom-up
                for (int x = x0; x < x1; x++)
                {
                    pixels[row + x] = col;
                }
            }
        }

        private static void BlendPixel(Color32[] pixels, int w, int h, int x, int y, Color col, float alpha)
        {
            if (x < 0 || x >= w || y < 0 || y >= h || alpha <= 0f) return;
            int idx = (h - 1 - y) * w + x;
            Color32 dst = pixels[idx];
            float inv = 1f - alpha;
            pixels[idx] = new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.r * inv + col.r * 255f * alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.g * inv + col.g * 255f * alpha), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(dst.b * inv + col.b * 255f * alpha), 0, 255),
                255);
        }

        private static void StrokeRect(Color32[] pixels, int w, int h, int rx, int ry, int rw, int rh, int lineW, Color32 col)
        {
            FillRect(pixels, w, h, rx, ry, rw, lineW, col);
            FillRect(pixels, w, h, rx, ry + rh - lineW, rw, lineW, col);
            FillRect(pixels, w, h, rx, ry, lineW, rh, col);
            FillRect(pixels, w, h, rx + rw - lineW, ry, lineW, rh, col);
        }

        public static Texture2D WoodFloor()
        {
            const int W = 512, H = 512, planks = 8;
            var tex = CreateTex(W, H, Hex("#5c4330"), true);
            var pixels = tex.GetPixels32();
            int pw = W / planks;
            Color grainColor = new Color(30f / 255f, 18f / 255f, 10f / 255f, 1f);
            Color jointColor = new Color(20f / 255f, 12f / 255f, 6f / 255f, 1f);

            for (int i = 0; i < planks; i++)
            {
                int shade = (i % 3) * 7 - 7;
                var plankCol = new Color32((byte)(92 + shade), (byte)(66 + shade), (byte)(46 + shade), 255);
                FillRect(pixels, W, H, i * pw, 0, pw - 2, H, plankCol);

                for (int g = 0; g < 14; g++)
                {
                    float gx0 = i * pw + 4 + ((g * 19 + i * 7) % (pw - 8));
                    float gx1 = gx0 + Mathf.Sin(g) * 2f;
                    for (int y = 0; y < H; y++)
                    {
                        float t = y / (float)H;
                        int px = Mathf.RoundToInt(Mathf.Lerp(gx0, gx1, t));
                        BlendPixel(pixels, W, H, px, y, grainColor, 0.18f);
                    }
                }

                int jointY = ((i * 173) % 420) + 40;
                for (int y = jointY; y < jointY + 2 && y < H; y++)
                {
                    for (int x = i * pw; x < (i + 1) * pw; x++)
                    {
                        BlendPixel(pixels, W, H, x, y, jointColor, 0.55f);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D KitchenTiles()
        {
            return BuildCheckerTiles(256, 64, Hex("#8c897f"), Hex("#737067"), Hex("#47453f"));
        }

        public static Texture2D BathTiles()
        {
            return BuildCheckerTiles(256, 64, Hex("#799099"), Hex("#6f858f"), Hex("#47575e"));
        }

        public static Texture2D ToiletTiles()
        {
            return BuildCheckerTiles(256, 64, Hex("#8c8a81"), Hex("#807e75"), Hex("#53524c"));
        }

        private static Texture2D BuildCheckerTiles(int size, int tile, Color32 a, Color32 b, Color32 grout)
        {
            var tex = CreateTex(size, size, a, true);
            var pixels = tex.GetPixels32();
            int count = size / tile;
            for (int y = 0; y < count; y++)
            {
                for (int x = 0; x < count; x++)
                {
                    FillRect(pixels, size, size, x * tile, y * tile, tile, tile, (x + y) % 2 == 0 ? a : b);
                    StrokeRect(pixels, size, size, x * tile, y * tile, tile, tile, 2, grout);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D Wallpaper(string baseHex = "#7c7668", string stripeHex = "#6c6659")
        {
            const int S = 256;
            var tex = CreateTex(S, S, Hex(baseHex), true);
            var pixels = tex.GetPixels32();
            Color32 stripe = Hex(stripeHex);

            for (int x = 0; x < S; x += 32)
            {
                FillRect(pixels, S, S, x, 0, 12, S, stripe);
            }

            var rng = new System.Random(104729);
            for (int i = 0; i < 650; i++)
            {
                int x = rng.Next(S);
                int y = rng.Next(S);
                Color speck = i % 2 == 0 ? Color.black : Color.white;
                float alpha = i % 2 == 0 ? 0.04f : 0.03f;
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                        BlendPixel(pixels, S, S, x + dx, y + dy, speck, alpha);
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D StairwellWall()
        {
            const int S = 256;
            var tex = CreateTex(S, S, Hex("#8b8a7e"), true);
            var pixels = tex.GetPixels32();
            FillRect(pixels, S, S, 0, 120, S, 136, Hex("#384a45"));
            FillRect(pixels, S, S, 0, 118, S, 5, Hex("#24302c"));

            var rng = new System.Random(224737);
            for (int i = 0; i < 400; i++)
            {
                int x = rng.Next(S);
                int y = rng.Next(S);
                for (int dy = 0; dy < 3; dy++)
                    for (int dx = 0; dx < 3; dx++)
                        BlendPixel(pixels, S, S, x + dx, y + dy, Color.black, 0.06f);
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D Rug()
        {
            const int W = 256, H = 384;
            var tex = CreateTex(W, H, Hex("#5e2b27"), false);
            var pixels = tex.GetPixels32();

            StrokeRect(pixels, W, H, 13, 13, 230, 358, 10, Hex("#9c7847"));
            StrokeRect(pixels, W, H, 34, 34, 188, 316, 4, Hex("#2d3b42"));

            // Center diamond
            Color32 diamond = Hex("#7c4c34");
            for (int y = 108; y <= 276; y++)
            {
                float t = Mathf.Abs(y - 192) / 84f;
                int halfW = Mathf.RoundToInt((1f - t) * 58f);
                FillRect(pixels, W, H, 128 - halfW, y, halfW * 2, 1, diamond);
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D WaterSurface()
        {
            const int S = 256;
            var tex = CreateTex(S, S, Hex("#5da4cc"), true);
            var pixels = tex.GetPixels32();
            Color highlight = new Color(220f / 255f, 244f / 255f, 1f, 1f);

            for (int i = 0; i < 42; i++)
            {
                int cx = (i * 61) % S;
                int cy = (i * 97) % S;
                int r = 14 + (i % 4) * 8;
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        if (dist > r) continue;
                        float t = Mathf.Clamp01((dist - 2f) / Mathf.Max(1f, r - 2f));
                        float alpha = (1f - t) * 0.28f;
                        int px = (cx + dx + S) % S;
                        int py = (cy + dy + S) % S;
                        BlendPixel(pixels, S, S, px, py, highlight, alpha);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D ButtonFace(string bgHex, string borderHex)
        {
            const int W = 128, H = 64;
            var tex = CreateTex(W, H, Hex(bgHex), false);
            var pixels = tex.GetPixels32();
            StrokeRect(pixels, W, H, 0, 0, W, H, 6, Hex(borderHex));
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D BreakerWarning()
        {
            const int S = 128;
            var tex = CreateTex(S, S, new Color32(0, 0, 0, 0), false);
            var pixels = tex.GetPixels32();
            Color32 yellow = Hex("#eab308");
            Color32 dark = Hex("#111827");

            // Triangle from (64,14) to (12,110) .. (116,110)
            for (int y = 12; y <= 112; y++)
            {
                float t = Mathf.Clamp01((y - 14f) / 96f);
                float half = t * 52f;
                for (int x = Mathf.FloorToInt(64 - half - 4); x <= Mathf.CeilToInt(64 + half + 4); x++)
                {
                    if (x < 0 || x >= S || y < 0 || y >= S) continue;
                    int idx = (S - 1 - y) * S + x;
                    bool inOuter = y >= 14 && y <= 114 && Mathf.Abs(x - 64) <= half + 3.5f;
                    bool inInner = y >= 21 && y <= 107 && Mathf.Abs(x - 64) <= Mathf.Max(0f, ((y - 21f) / 86f) * 44f);
                    if (inInner) pixels[idx] = yellow;
                    else if (inOuter) pixels[idx] = dark;
                }
            }

            // Lightning bolt inside triangle
            Vector2[] poly =
            {
                new Vector2(68, 38),
                new Vector2(48, 72),
                new Vector2(64, 72),
                new Vector2(56, 102),
                new Vector2(82, 64),
                new Vector2(65, 64)
            };
            FillPolygon(pixels, S, S, poly, dark);

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D PeepholeOverlay()
        {
            const int S = 512;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[S * S];
            float half = S * 0.5f;

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    // Pure optical peephole aperture darkening (0 at center -> smooth curved falloff -> deep black barrel, no pale white circle or banded glare)
                    float alpha;
                    if (r < 0.56f) alpha = 0f;
                    else if (r < 0.72f) alpha = Mathf.Pow((r - 0.56f) / 0.16f, 1.85f) * 0.62f;
                    else if (r < 0.78f) alpha = Mathf.Lerp(0.62f, 0.99f, (r - 0.72f) / 0.06f);
                    else alpha = 1.0f;

                    pixels[y * S + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D SoftRadialGlow()
        {
            const int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[S * S];
            float half = S * 0.5f;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - r, 2.2f);
                    pixels[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        public static Texture2D SoftConeGlow()
        {
            const int W = 64, H = 256;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1); // 0 = bottom, 1 = top (apex)
                float a = Mathf.Pow(v, 1.35f) * Mathf.SmoothStep(1f, 0.72f, v);
                byte ab = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
                for (int x = 0; x < W; x++)
                {
                    pixels[y * W + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static void FillPolygon(Color32[] pixels, int w, int h, Vector2[] pts, Color32 col)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool inside = false;
                    for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                    {
                        if (((pts[i].y > y) != (pts[j].y > y)) &&
                            (x < (pts[j].x - pts[i].x) * (y - pts[i].y) / (pts[j].y - pts[i].y + 0.0001f) + pts[i].x))
                        {
                            inside = !inside;
                        }
                    }
                    if (inside)
                    {
                        pixels[(h - 1 - y) * w + x] = col;
                    }
                }
            }
        }
    }
}
