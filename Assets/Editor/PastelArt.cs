using System.IO;
using UnityEditor;
using UnityEngine;

namespace NeonRunner.Editor
{
    /// <summary>
    /// Generates every pastel texture/sprite procedurally at build time (no external art files needed).
    /// Saved as PNG assets under Assets/Textures/ with import settings applied.
    /// </summary>
    internal static class PastelArt
    {
        public static Texture2D SaveWorldTexture(Texture2D texture, string assetPath, bool repeat)
        {
            File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        public static Sprite SaveSprite(Texture2D texture, string assetPath, Vector4 border)
        {
            File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.spriteBorder = border;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Texture2D NewTexture(int width, int height, Color32 fill)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = fill;
            }
            texture.SetPixels32(pixels);
            return texture;
        }

        private static void Finish(Texture2D texture, Color32[] pixels)
        {
            texture.SetPixels32(pixels);
            texture.Apply();
        }

        private static void SetPx(Color32[] pixels, int width, int height, int x, int y, Color32 color, float alpha)
        {
            if (x < 0 || y < 0 || x >= width || y >= height)
            {
                return;
            }
            float a = Mathf.Clamp01(alpha) * (color.a / 255f);
            if (a <= 0.001f)
            {
                return;
            }
            int index = y * width + x;
            Color32 dst = pixels[index];
            float dstA = dst.a / 255f;
            float outA = a + dstA * (1f - a);
            float r = (color.r * a + dst.r * dstA * (1f - a)) / Mathf.Max(0.0001f, outA);
            float g = (color.g * a + dst.g * dstA * (1f - a)) / Mathf.Max(0.0001f, outA);
            float b = (color.b * a + dst.b * dstA * (1f - a)) / Mathf.Max(0.0001f, outA);
            pixels[index] = new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp(r, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(g, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(b, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(outA * 255f, 0f, 255f)));
        }

        private static float RoundedSdf(float px, float py, float cx, float cy, float halfW, float halfH, float radius)
        {
            float dx = Mathf.Abs(px - cx) - halfW + radius;
            float dy = Mathf.Abs(py - cy) - halfH + radius;
            float ax = Mathf.Max(dx, 0f);
            float ay = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
        }

        private static float Hash(int x, int y, int seed)
        {
            int n = x * 374761393 + y * 668265263 + seed * 1442695041;
            n = (n ^ (n >> 13)) * 1274126177;
            n = n ^ (n >> 16);
            return (n & 0xFFFF) / 65535f;
        }

        // ---------------------------------------------------------------- world textures

        public static Texture2D CreateSkyGradient()
        {
            const int w = 64;
            const int h = 256;
            Color32 top = new Color32(100, 198, 255, 255);
            Color32 mid = new Color32(170, 228, 255, 255);
            Color32 bottom = new Color32(228, 247, 255, 255);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                Color32 c = t < 0.5f
                    ? Color32.Lerp(bottom, mid, t / 0.5f)
                    : Color32.Lerp(mid, top, (t - 0.5f) / 0.5f);
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = c;
                }
            }
            Texture2D texture = NewTexture(w, h, bottom);
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateRoadTexture()
        {
            const int size = 512;
            // seq 640 #2: deeper pastel pink albedo so the white dashed lines and paw prints stay crisp
            // under the bright pastel lighting (the old near-white road washed them out).
            Color32 basePink = new Color32(238, 146, 176, 255);
            Color32 darkPink = new Color32(214, 116, 156, 255);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 pawPink = new Color32(184, 74, 122, 255);
            Color32[] px = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float n = Hash(x, y, 7);
                    int delta = Mathf.RoundToInt((n - 0.5f) * 8f);
                    float u = x / (float)(size - 1);
                    bool edge = u < 0.022f || u > 0.978f;
                    Color32 c = edge ? darkPink : basePink;
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(c.r + delta, 0, 255),
                        (byte)Mathf.Clamp(c.g + delta, 0, 255),
                        (byte)Mathf.Clamp(c.b + delta, 0, 255),
                        255);
                }
            }

            // White dashed lane lines at 3/8 and 5/8 of the road width (lanes are centred at -2.1 / 0 / +2.1 m).
            float[] laneCenters = new float[] { size * 0.375f, size * 0.625f };
            for (int line = 0; line < laneCenters.Length; line++)
            {
                float centerX = laneCenters[line];
                for (int y = 0; y < size; y++)
                {
                    float v = y / (float)size;
                    bool dash = Mathf.Repeat(v, 1f) < 0.44f;
                    if (!dash)
                    {
                        continue;
                    }
                    for (int x = (int)centerX - 11; x <= (int)centerX + 11; x++)
                    {
                        float d = Mathf.Abs(x - centerX);
                        float a = Mathf.Clamp01(9f - d);
                        SetPx(px, size, size, x, y, white, a);
                    }
                }
            }

            // Bold paw prints scattered on the pink road.
            float[,] paws = new float[,]
            {
                { 92f, 120f, 1.15f }, { 250f, 330f, 1.30f }, { 420f, 190f, 1.10f },
                { 130f, 420f, 1.20f }, { 395f, 420f, 1.15f }
            };
            for (int i = 0; i < paws.GetLength(0); i++)
            {
                DrawPaw(px, size, size, paws[i, 0], paws[i, 1], paws[i, 2], pawPink, 0.95f);
            }

            Texture2D texture = NewTexture(size, size, basePink);
            Finish(texture, px);
            return texture;
        }

        private static void DrawPaw(Color32[] px, int w, int h, float cx, float cy, float scale, Color32 color, float alpha)
        {
            DrawEllipse(px, w, h, cx, cy, 11f * scale, 9f * scale, color, alpha);
            float[] offsets = new float[] { -15f, -6f, 6f, 15f };
            for (int i = 0; i < offsets.Length; i++)
            {
                float ox = offsets[i] * scale;
                float oy = 13f * scale - Mathf.Abs(offsets[i]) * 0.25f * scale;
                DrawEllipse(px, w, h, cx + ox, cy + oy, 4.4f * scale, 5.2f * scale, color, alpha);
            }
        }

        private static void DrawEllipse(Color32[] px, int w, int h, float cx, float cy, float rx, float ry, Color32 color, float alpha)
        {
            int x0 = Mathf.FloorToInt(cx - rx - 1f);
            int x1 = Mathf.CeilToInt(cx + rx + 1f);
            int y0 = Mathf.FloorToInt(cy - ry - 1f);
            int y1 = Mathf.CeilToInt(cy + ry + 1f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float nx = (x - cx) / rx;
                    float ny = (y - cy) / ry;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01((1f - d) * Mathf.Min(rx, ry));
                    if (a > 0f)
                    {
                        SetPx(px, w, h, x, y, color, a * alpha);
                    }
                }
            }
        }

        public static Texture2D CreateCurbTexture()
        {
            const int w = 32;
            const int h = 64;
            Color32 pink = new Color32(255, 157, 195, 255);
            Color32 mint = new Color32(156, 239, 217, 255);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                Color32 c = y < 32 ? pink : mint;
                for (int x = 0; x < w; x++)
                {
                    if (y == 31 || y == 32)
                    {
                        c = white;
                    }
                    int delta = Mathf.RoundToInt((Hash(x, y, 3) - 0.5f) * 6f);
                    px[y * w + x] = new Color32(
                        (byte)Mathf.Clamp(c.r + delta, 0, 255),
                        (byte)Mathf.Clamp(c.g + delta, 0, 255),
                        (byte)Mathf.Clamp(c.b + delta, 0, 255),
                        255);
                }
            }
            Texture2D texture = NewTexture(w, h, pink);
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateCrateTexture()
        {
            const int size = 256;
            Color32 wood = new Color32(236, 189, 122, 255);
            Color32 grain = new Color32(218, 166, 100, 255);
            Color32 plankLine = new Color32(190, 136, 78, 255);
            Color32 border = new Color32(181, 124, 70, 255);
            Color32 frame = new Color32(214, 164, 100, 255);
            Color32 eye = new Color32(72, 48, 36, 255);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 blush = new Color32(255, 142, 170, 255);
            Color32[] px = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color32 c = wood;
                    if (x % 64 == 0 || x % 64 == 1)
                    {
                        c = plankLine;
                    }
                    else if (Hash(x / 3, y, 11) > 0.86f)
                    {
                        c = grain;
                    }
                    float sdf = RoundedSdf(x, y, size * 0.5f, size * 0.5f, size * 0.5f - 10f, size * 0.5f - 10f, 18f);
                    if (sdf > -12f)
                    {
                        c = border;
                    }
                    else if (sdf > -20f && sdf < -15f)
                    {
                        c = frame;
                    }
                    int delta = Mathf.RoundToInt((Hash(x, y, 5) - 0.5f) * 6f);
                    px[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(c.r + delta, 0, 255),
                        (byte)Mathf.Clamp(c.g + delta, 0, 255),
                        (byte)Mathf.Clamp(c.b + delta, 0, 255),
                        255);
                }
            }

            // Cute face: eyes, highlights, blush, smile.
            DrawEllipse(px, size, size, 92f, 162f, 11f, 15f, eye, 1f);
            DrawEllipse(px, size, size, 164f, 162f, 11f, 15f, eye, 1f);
            DrawEllipse(px, size, size, 88f, 168f, 4f, 4f, white, 0.95f);
            DrawEllipse(px, size, size, 160f, 168f, 4f, 4f, white, 0.95f);
            DrawEllipse(px, size, size, 62f, 128f, 16f, 8f, blush, 0.8f);
            DrawEllipse(px, size, size, 194f, 128f, 16f, 8f, blush, 0.8f);
            // Smile (U shaped arc under the eyes).
            for (int y = 108; y <= 146; y++)
            {
                for (int x = 104; x <= 152; x++)
                {
                    float dx = x - 128f;
                    float dy = y - 142f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (y <= 142 && dist > 15f && dist < 19f)
                    {
                        SetPx(px, size, size, x, y, eye, 1f);
                    }
                }
            }

            Texture2D texture = NewTexture(size, size, wood);
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateBarricadeTexture()
        {
            const int w = 256;
            const int h = 128;
            Color32 pink = new Color32(255, 137, 180, 255);
            Color32 white = new Color32(255, 247, 251, 255);
            Color32 border = new Color32(229, 98, 146, 255);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int stripe = ((x + y) / 26) % 2;
                    Color32 c = stripe == 0 ? pink : white;
                    if (x < 5 || x >= w - 5 || y < 5 || y >= h - 5)
                    {
                        c = border;
                    }
                    px[y * w + x] = c;
                }
            }
            Texture2D texture = NewTexture(w, h, pink);
            Finish(texture, px);
            return texture;
        }

        // ---------------------------------------------------------------- UI sprites

        public static Texture2D CreateCoinIcon()
        {
            const int size = 128;
            Color32[] px = new Color32[size * size];
            Color32 rim = new Color32(230, 160, 0, 255);
            Color32 hi = new Color32(255, 242, 170, 255);
            Color32 lo = new Color32(255, 181, 40, 255);
            Color32 starColor = new Color32(255, 247, 196, 255);
            Color32 glint = new Color32(255, 255, 255, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 63.5f;
                    float dy = y - 63.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(58f - r);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    Color32 c;
                    if (r > 50f)
                    {
                        c = rim;
                    }
                    else
                    {
                        float t = Mathf.Clamp01(((x * 0.5f) + (y * 0.5f)) / 127f);
                        c = Color32.Lerp(lo, hi, t);
                        if (r > 41f && r < 45f)
                        {
                            c = new Color32(255, 246, 200, 255);
                        }
                    }
                    SetPx(px, size, size, x, y, c, a);
                }
            }

            // 5-point star in the centre.
            Vector2[] star = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = -Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float radius = (i % 2 == 0) ? 23f : 10f;
                star[i] = new Vector2(63.5f + Mathf.Cos(angle) * radius, 63.5f + Mathf.Sin(angle) * radius);
            }
            for (int y = 32; y < 96; y++)
            {
                for (int x = 32; x < 96; x++)
                {
                    if (PointInPolygon(star, x + 0.5f, y + 0.5f))
                    {
                        SetPx(px, size, size, x, y, starColor, 1f);
                    }
                }
            }
            DrawEllipse(px, size, size, 40f, 90f, 10f, 7f, glint, 0.55f);

            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        private static bool PointInPolygon(Vector2[] polygon, float x, float y)
        {
            bool inside = false;
            int count = polygon.Length;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                Vector2 pi = polygon[i];
                Vector2 pj = polygon[j];
                if (((pi.y > y) != (pj.y > y)) &&
                    (x < (pj.x - pi.x) * (y - pi.y) / (pj.y - pi.y) + pi.x))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        public static Texture2D CreateHeartIcon()
        {
            const int size = 128;
            Color32[] px = new Color32[size * size];
            Color32 heart = new Color32(255, 107, 157, 255);
            Color32 light = new Color32(255, 150, 185, 255);
            Color32 white = new Color32(255, 255, 255, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - 63.5f) / 46f;
                    // v1.1.3: texture y grows upward (SetPixels32 row 0 = bottom), so the heart curve
                    // (two lobes up, point down) needs ny = +1 at the top. (y - 63.5) puts the lobes on top.
                    float ny = (y - 63.5f) / 44f;
                    float t = nx * nx + ny * ny - 1f;
                    float f = t * t * t - nx * nx * ny * ny * ny;
                    if (f <= 0f)
                    {
                        float shade = Mathf.Clamp01((ny + 1f) * 0.5f);
                        Color32 c = Color32.Lerp(heart, light, shade * 0.45f);
                        // Slightly darker edge for definition.
                        float e = nx * nx + ny * ny;
                        if (e > 1.05f)
                        {
                            c = new Color32(232, 82, 134, 255);
                        }
                        px[y * size + x] = c;
                    }
                }
            }
            DrawEllipse(px, size, size, 46f, 88f, 9f, 6f, white, 0.55f);

            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateRoundedGradientButton()
        {
            const int size = 192;
            Color32[] px = new Color32[size * size];
            Color32 yellow = new Color32(255, 226, 108, 255);
            Color32 middle = new Color32(255, 186, 140, 255);
            Color32 pink = new Color32(255, 141, 198, 255);
            Color32 white = new Color32(255, 255, 255, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, size * 0.5f, size * 0.5f, size * 0.5f - 4f, size * 0.5f - 4f, 56f);
                    float a = Mathf.Clamp01(0.5f - sdf);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    float t = y / (float)(size - 1);
                    Color32 c = t < 0.5f
                        ? Color32.Lerp(pink, middle, t / 0.5f)
                        : Color32.Lerp(middle, yellow, (t - 0.5f) / 0.5f);
                    if (t > 0.78f)
                    {
                        SetPx(px, size, size, x, y, white, a * 0.16f * ((t - 0.78f) / 0.22f));
                    }
                    if (sdf > -6f)
                    {
                        c = new Color32(232, 120, 170, 255);
                    }
                    if (sdf < -8f && sdf > -11f)
                    {
                        SetPx(px, size, size, x, y, white, a * 0.35f);
                        continue;
                    }
                    SetPx(px, size, size, x, y, c, a);
                }
            }

            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateRibbonPill()
        {
            const int w = 192;
            const int h = 96;
            Color32[] px = new Color32[w * h];
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 top = new Color32(255, 156, 194, 255);
            Color32 bottom = new Color32(247, 118, 168, 255);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, w * 0.5f, h * 0.5f, w * 0.5f - 4f, h * 0.5f - 4f, 42f);
                    float a = Mathf.Clamp01(0.5f - sdf);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    Color32 c = sdf > -5f ? white : Color32.Lerp(bottom, top, y / (float)(h - 1));
                    SetPx(px, w, h, x, y, c, a);
                }
            }
            Texture2D texture = NewTexture(w, h, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreateCircleButton()
        {
            const int size = 128;
            Color32[] px = new Color32[size * size];
            Color32 pink = new Color32(255, 143, 184, 255);
            Color32 white = new Color32(255, 250, 253, 255);
            Color32 shade = new Color32(244, 228, 238, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 63.5f;
                    float dy = y - 63.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(60f - r);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    Color32 c = r > 51f ? pink : Color32.Lerp(shade, white, y / 127f);
                    SetPx(px, size, size, x, y, c, a);
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        public static Texture2D CreatePlayTriangle()
        {
            const int size = 96;
            Color32[] px = new Color32[size * size];
            Color32 white = new Color32(255, 255, 255, 255);
            Vector2 a = new Vector2(28f, 14f);
            Vector2 b = new Vector2(28f, 82f);
            Vector2 c = new Vector2(82f, 48f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (PointInTriangle(x + 0.5f, y + 0.5f, a, b, c))
                    {
                        SetPx(px, size, size, x, y, white, 1f);
                    }
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        private static bool PointInTriangle(float px, float py, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Sign(px, py, a, b);
            float d2 = Sign(px, py, b, c);
            float d3 = Sign(px, py, c, a);
            bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(hasNeg && hasPos);
        }

        private static float Sign(float px, float py, Vector2 p1, Vector2 p2)
        {
            return (px - p2.x) * (p1.y - p2.y) - (p1.x - p2.x) * (py - p2.y);
        }

        public static Texture2D CreateSparkleTexture()
        {
            const int size = 64;
            Color32[] px = new Color32[size * size];
            Color32 warm = new Color32(255, 248, 205, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 31.5f;
                    float dy = y - 31.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 31f;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                    if (a > 0f)
                    {
                        SetPx(px, size, size, x, y, warm, a);
                    }
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        // ---------------------------------------------------------------- v1.1.1 UI sprites (seq 645 / 841)

        /// <summary>White rounded card with a soft pink border (sliced 9-slice, 56px border).</summary>
        public static Texture2D CreateWhiteCard()
        {
            const int size = 192;
            Color32[] px = new Color32[size * size];
            Color32 fill = new Color32(255, 255, 255, 255);
            Color32 border = new Color32(255, 178, 210, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, size * 0.5f, size * 0.5f, size * 0.5f - 4f, size * 0.5f - 4f, 46f);
                    float a = Mathf.Clamp01(0.5f - sdf);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    Color32 c = sdf > -7f ? border : fill;
                    SetPx(px, size, size, x, y, c, a);
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        /// <summary>Plain white rounded rectangle (tintable via Image.color, sliced 9-slice).</summary>
        public static Texture2D CreateWhiteRoundRect()
        {
            const int size = 192;
            Color32[] px = new Color32[size * size];
            Color32 white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, size * 0.5f, size * 0.5f, size * 0.5f - 4f, size * 0.5f - 4f, 46f);
                    float a = Mathf.Clamp01(0.5f - sdf);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    SetPx(px, size, size, x, y, white, a);
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        /// <summary>v1.1.3 character board backdrop: soft vertical pastel gradient, pink (255,242,249) top → sky (235,245,255) bottom.</summary>
        public static Texture2D CreateCharacterPanelBackground()
        {
            const int w = 16;
            const int h = 256;
            Color32 top = new Color32(255, 242, 249, 255);
            Color32 bottom = new Color32(235, 245, 255, 255);
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1); // y = 0 is the bottom row of the texture
                Color32 c = Color32.Lerp(bottom, top, t);
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = c;
                }
            }
            Texture2D texture = NewTexture(w, h, top);
            Finish(texture, px);
            return texture;
        }

        /// <summary>Horizontal 6-colour rainbow bar used as the fever gauge fill (Image.Filled).</summary>
        public static Texture2D CreateRainbowBar()
        {
            const int w = 256;
            const int h = 32;
            Color32[] px = new Color32[w * h];
            Color32[] stops = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            for (int x = 0; x < w; x++)
            {
                float t = (x / (float)(w - 1)) * (stops.Length - 1);
                int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, stops.Length - 2);
                float f = Mathf.Clamp01(t - i);
                Color32 c = Color32.Lerp(stops[i], stops[i + 1], f);
                for (int y = 0; y < h; y++)
                {
                    px[y * w + x] = c;
                }
            }
            Texture2D texture = NewTexture(w, h, stops[0]);
            Finish(texture, px);
            return texture;
        }

        /// <summary>Plain white antialiased disc (tintable) for medals, switch knobs and slider handles.</summary>
        public static Texture2D CreateSolidCircle()
        {
            const int size = 128;
            Color32[] px = new Color32[size * size];
            Color32 white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 63.5f;
                    float dy = y - 63.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(60f - r);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    SetPx(px, size, size, x, y, white, a);
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        private static Color32 RainbowHue(float t)
        {
            Color32[] stops = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            float u = Mathf.Repeat(t, 1f) * stops.Length;
            int i = Mathf.FloorToInt(u) % stops.Length;
            float f = u - Mathf.FloorToInt(u);
            return Color32.Lerp(stops[i], stops[(i + 1) % stops.Length], f);
        }

        /// <summary>Translucent rainbow ring used for the aura behind Kiki while the fever gauge fills (seq 645 / 841).</summary>
        public static Texture2D CreateRainbowAura()
        {
            const int size = 256;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 127.5f;
                    float dy = y - 127.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 127.5f;
                    float inner = 0.30f;
                    float outer = 0.98f;
                    if (r <= inner || r >= outer)
                    {
                        continue;
                    }
                    float a = Mathf.Sin(Mathf.InverseLerp(inner, outer, r) * Mathf.PI) * 0.95f;
                    if (a <= 0.002f)
                    {
                        continue;
                    }
                    float angle = Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f;
                    Color32 c = RainbowHue(angle);
                    SetPx(px, size, size, x, y, c, a);
                }
            }
            Texture2D texture = NewTexture(size, size, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        // ---------------------------------------------------------------- v1.1.2 help illustrations (#8)

        private static void FillRect(Color32[] px, int w, int h, float x0, float y0, float x1, float y1, Color32 color, float alpha)
        {
            int ix0 = Mathf.FloorToInt(x0);
            int ix1 = Mathf.CeilToInt(x1);
            int iy0 = Mathf.FloorToInt(y0);
            int iy1 = Mathf.CeilToInt(y1);
            for (int y = iy0; y <= iy1; y++)
            {
                for (int x = ix0; x <= ix1; x++)
                {
                    if (x + 0.5f < x0 || x + 0.5f > x1 || y + 0.5f < y0 || y + 0.5f > y1)
                    {
                        continue;
                    }
                    SetPx(px, w, h, x, y, color, alpha);
                }
            }
        }

        private static void FillRounded(Color32[] px, int w, int h, float cx, float cy, float halfW, float halfH, float radius, Color32 color, float alpha)
        {
            int x0 = Mathf.FloorToInt(cx - halfW - 2f);
            int x1 = Mathf.CeilToInt(cx + halfW + 2f);
            int y0 = Mathf.FloorToInt(cy - halfH - 2f);
            int y1 = Mathf.CeilToInt(cy + halfH + 2f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, cx, cy, halfW, halfH, radius);
                    float a = Mathf.Clamp01(0.5f - sdf);
                    if (a > 0f)
                    {
                        SetPx(px, w, h, x, y, color, a * alpha);
                    }
                }
            }
        }

        private static void FillTriangle(Color32[] px, int w, int h, Vector2 a, Vector2 b, Vector2 c, Color32 color, float alpha)
        {
            float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
            float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
            float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
            for (int y = Mathf.FloorToInt(minY); y <= Mathf.CeilToInt(maxY); y++)
            {
                for (int x = Mathf.FloorToInt(minX); x <= Mathf.CeilToInt(maxX); x++)
                {
                    if (PointInTriangle(x + 0.5f, y + 0.5f, a, b, c))
                    {
                        SetPx(px, w, h, x, y, color, alpha);
                    }
                }
            }
        }

        private static void FillRing(Color32[] px, int w, int h, float cx, float cy, float rx, float ry, float thick, Color32 color, float alpha)
        {
            int x0 = Mathf.FloorToInt(cx - rx - thick - 2f);
            int x1 = Mathf.CeilToInt(cx + rx + thick + 2f);
            int y0 = Mathf.FloorToInt(cy - ry - thick - 2f);
            int y1 = Mathf.CeilToInt(cy + ry + thick + 2f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float nx = (x + 0.5f - cx) / rx;
                    float ny = (y + 0.5f - cy) / ry;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float distPx = Mathf.Abs(d - 1f) * Mathf.Min(rx, ry);
                    float a = Mathf.Clamp01(thick * 0.5f - distPx + 0.5f);
                    if (a > 0f)
                    {
                        SetPx(px, w, h, x, y, color, a * alpha);
                    }
                }
            }
        }

        private static void FillStar(Color32[] px, int w, int h, float cx, float cy, float outer, float inner, Color32 color, float alpha)
        {
            Vector2[] star = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = -Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float radius = (i % 2 == 0) ? outer : inner;
                star[i] = new Vector2(cx + Mathf.Cos(angle) * radius, cy + Mathf.Sin(angle) * radius);
            }
            int x0 = Mathf.FloorToInt(cx - outer - 2f);
            int x1 = Mathf.CeilToInt(cx + outer + 2f);
            int y0 = Mathf.FloorToInt(cy - outer - 2f);
            int y1 = Mathf.CeilToInt(cy + outer + 2f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (PointInPolygon(star, x + 0.5f, y + 0.5f))
                    {
                        SetPx(px, w, h, x, y, color, alpha);
                    }
                }
            }
        }

        private static void FillHeart(Color32[] px, int w, int h, float cx, float cy, float scale, Color32 color, float alpha)
        {
            float sx = 44f * scale;
            float sy = 42f * scale;
            int x0 = Mathf.FloorToInt(cx - sx - 2f);
            int x1 = Mathf.CeilToInt(cx + sx + 2f);
            int y0 = Mathf.FloorToInt(cy - sy - 2f);
            int y1 = Mathf.CeilToInt(cy + sy + 2f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float nx = (x + 0.5f - cx) / sx;
                    float ny = ((y + 0.5f) - cy) / sy;
                    float t = nx * nx + ny * ny - 1f;
                    float f = t * t * t - nx * nx * ny * ny * ny;
                    if (f <= 0f)
                    {
                        SetPx(px, w, h, x, y, color, alpha);
                    }
                }
            }
        }

        /// <summary>620x360 help illustration 1: rabbit face + pink left/right arrows + orange up arrow.</summary>
        public static Texture2D CreateHelpIllustration1()
        {
            const int w = 620;
            const int h = 360;
            Color32[] px = new Color32[w * h];
            Color32 arrowPink = new Color32(255, 116, 168, 255);
            Color32 arrowOrange = new Color32(255, 164, 64, 255);
            Color32 outline = new Color32(255, 150, 186, 255);
            Color32 fur = new Color32(255, 250, 252, 255);
            Color32 earIn = new Color32(255, 186, 208, 255);
            Color32 dark = new Color32(76, 52, 68, 255);
            Color32 blush = new Color32(255, 172, 198, 255);
            Color32 white = new Color32(255, 255, 255, 255);

            // Left arrow (pointing left)
            FillTriangle(px, w, h, new Vector2(40f, 186f), new Vector2(116f, 136f), new Vector2(116f, 236f), arrowPink, 1f);
            FillRounded(px, w, h, 128f, 186f, 34f, 19f, 8f, arrowPink, 1f);
            // Right arrow (pointing right)
            FillTriangle(px, w, h, new Vector2(580f, 186f), new Vector2(504f, 136f), new Vector2(504f, 236f), arrowPink, 1f);
            FillRounded(px, w, h, 492f, 186f, 34f, 19f, 8f, arrowPink, 1f);
            // Up arrow (orange) — apex at the top (texture y grows upward)
            FillTriangle(px, w, h, new Vector2(470f, 140f), new Vector2(432f, 76f), new Vector2(508f, 76f), arrowOrange, 1f);
            FillRounded(px, w, h, 470f, 52f, 19f, 34f, 8f, arrowOrange, 1f);

            // Rabbit ears
            FillRounded(px, w, h, 258f, 242f, 20f, 58f, 20f, outline, 1f);
            FillRounded(px, w, h, 322f, 242f, 20f, 58f, 20f, outline, 1f);
            FillRounded(px, w, h, 258f, 242f, 16f, 54f, 16f, fur, 1f);
            FillRounded(px, w, h, 322f, 242f, 16f, 54f, 16f, fur, 1f);
            DrawEllipse(px, w, h, 258f, 242f, 8f, 34f, earIn, 1f);
            DrawEllipse(px, w, h, 322f, 242f, 8f, 34f, earIn, 1f);
            // Head
            DrawEllipse(px, w, h, 290f, 148f, 88f, 78f, outline, 1f);
            DrawEllipse(px, w, h, 290f, 148f, 82f, 72f, fur, 1f);
            // Eyes (v1.1.3: y-flipped — texture y grows upward, so the face elements sit BELOW the head center 148)
            DrawEllipse(px, w, h, 258f, 142f, 9f, 12f, dark, 1f);
            DrawEllipse(px, w, h, 322f, 142f, 9f, 12f, dark, 1f);
            DrawEllipse(px, w, h, 255f, 146f, 3.4f, 4f, white, 0.95f);
            DrawEllipse(px, w, h, 319f, 146f, 3.4f, 4f, white, 0.95f);
            // Blush + nose + smiling ω mouth (dots 112, fur notch 109 below them → corners up)
            DrawEllipse(px, w, h, 234f, 116f, 15f, 9f, blush, 0.85f);
            DrawEllipse(px, w, h, 346f, 116f, 15f, 9f, blush, 0.85f);
            DrawEllipse(px, w, h, 290f, 124f, 7f, 5f, new Color32(255, 120, 160, 255), 1f);
            DrawEllipse(px, w, h, 281f, 112f, 8f, 5f, dark, 0.75f);
            DrawEllipse(px, w, h, 299f, 112f, 8f, 5f, dark, 0.75f);
            DrawEllipse(px, w, h, 290f, 109f, 10f, 5f, fur, 1f);

            Texture2D texture = NewTexture(w, h, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        /// <summary>620x360 help illustration 2: coin + 3 hearts above crate / blue cone / pink barricade.</summary>
        public static Texture2D CreateHelpIllustration2()
        {
            const int w = 620;
            const int h = 360;
            Color32[] px = new Color32[w * h];

            // Coin
            Color32 rim = new Color32(230, 160, 0, 255);
            Color32 hi = new Color32(255, 242, 170, 255);
            Color32 lo = new Color32(255, 181, 40, 255);
            DrawEllipse(px, w, h, 120f, 292f, 48f, 48f, rim, 1f);
            DrawEllipse(px, w, h, 120f, 292f, 42f, 42f, lo, 1f);
            DrawEllipse(px, w, h, 120f, 292f, 34f, 34f, hi, 1f);
            FillStar(px, w, h, 120f, 292f, 26f, 11f, new Color32(255, 196, 48, 255), 1f);
            // 3 hearts
            Color32 heartPink = new Color32(255, 107, 157, 255);
            FillHeart(px, w, h, 250f, 292f, 0.82f, heartPink, 1f);
            FillHeart(px, w, h, 360f, 292f, 0.82f, heartPink, 1f);
            FillHeart(px, w, h, 470f, 292f, 0.82f, heartPink, 1f);

            // Crate (bottom-left)
            Color32 crateBorder = new Color32(181, 124, 70, 255);
            Color32 crateWood = new Color32(236, 189, 122, 255);
            Color32 plank = new Color32(205, 152, 92, 255);
            Color32 dark = new Color32(72, 48, 36, 255);
            FillRounded(px, w, h, 148f, 104f, 66f, 66f, 16f, crateBorder, 1f);
            FillRounded(px, w, h, 148f, 104f, 59f, 59f, 12f, crateWood, 1f);
            FillRect(px, w, h, 143f, 46f, 153f, 162f, plank, 1f);
            DrawEllipse(px, w, h, 122f, 114f, 8f, 11f, dark, 1f);
            DrawEllipse(px, w, h, 174f, 114f, 8f, 11f, dark, 1f);
            DrawEllipse(px, w, h, 148f, 90f, 8f, 5f, dark, 0.8f);
            DrawEllipse(px, w, h, 148f, 93f, 9f, 5f, crateWood, 1f);
            DrawEllipse(px, w, h, 108f, 98f, 12f, 7f, new Color32(255, 142, 170, 255), 0.8f);
            DrawEllipse(px, w, h, 188f, 98f, 12f, 7f, new Color32(255, 142, 170, 255), 0.8f);

            // Blue cone (bottom-center)
            Color32 coneBlue = new Color32(86, 164, 255, 255);
            Color32 coneDark = new Color32(52, 120, 214, 255);
            Color32 white = new Color32(255, 255, 255, 255);
            FillRounded(px, w, h, 310f, 44f, 54f, 12f, 8f, coneDark, 1f);
            Vector2 top = new Vector2(310f, 168f);
            Vector2 bl = new Vector2(270f, 52f);
            Vector2 br = new Vector2(350f, 52f);
            FillTriangle(px, w, h, top, bl, br, coneBlue, 1f);
            for (int y = 84; y <= 104; y++)
            {
                for (int x = 262; x <= 358; x++)
                {
                    if (PointInTriangle(x + 0.5f, y + 0.5f, top, bl, br))
                    {
                        SetPx(px, w, h, x, y, white, 0.95f);
                    }
                }
            }

            // Pink barricade (bottom-right)
            Color32 barPink = new Color32(255, 137, 180, 255);
            Color32 barWhite = new Color32(255, 247, 251, 255);
            Color32 barBorder = new Color32(229, 98, 146, 255);
            Color32 leg = new Color32(96, 122, 168, 255);
            FillRounded(px, w, h, 400f, 58f, 12f, 26f, 6f, leg, 1f);
            FillRounded(px, w, h, 522f, 58f, 12f, 26f, 6f, leg, 1f);
            FillRounded(px, w, h, 461f, 108f, 92f, 32f, 12f, barBorder, 1f);
            for (int y = 76; y <= 140; y++)
            {
                for (int x = 369; x <= 553; x++)
                {
                    float sdf = RoundedSdf(x + 0.5f, y + 0.5f, 461f, 108f, 88f, 28f, 9f);
                    if (sdf <= 0f)
                    {
                        int stripe = ((x + y) / 26) % 2;
                        SetPx(px, w, h, x, y, stripe == 0 ? barPink : barWhite, 1f);
                    }
                }
            }

            Texture2D texture = NewTexture(w, h, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        /// <summary>620x360 help illustration 3: 6-segment rainbow fever ring with a yellow star in the middle.</summary>
        public static Texture2D CreateHelpIllustration3()
        {
            const int w = 620;
            const int h = 360;
            Color32[] px = new Color32[w * h];
            Color32[] segs = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            float cx = 310f;
            float cy = 180f;
            float outer = 132f;
            float inner = 68f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > outer + 1f || r < inner - 1f)
                    {
                        continue;
                    }
                    float a = Mathf.Clamp01(outer - r) * Mathf.Clamp01(r - inner);
                    if (a <= 0f)
                    {
                        continue;
                    }
                    float angle = Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f;
                    int seg = Mathf.Clamp(Mathf.FloorToInt(angle * 6f), 0, 5);
                    SetPx(px, w, h, x, y, segs[seg], a);
                }
            }
            DrawEllipse(px, w, h, cx, cy, 58f, 58f, new Color32(255, 255, 255, 255), 1f);
            FillStar(px, w, h, cx, cy, 38f, 16f, new Color32(255, 206, 64, 255), 1f);

            Texture2D texture = NewTexture(w, h, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }

        /// <summary>620x360 help illustration 4: gold trophy above a 2ND / 1ST / 3RD podium.</summary>
        public static Texture2D CreateHelpIllustration4()
        {
            const int w = 620;
            const int h = 360;
            Color32[] px = new Color32[w * h];
            Color32 gold = new Color32(255, 208, 86, 255);
            Color32 goldDark = new Color32(230, 168, 44, 255);
            Color32 silver = new Color32(198, 210, 228, 255);
            Color32 bronze = new Color32(232, 168, 116, 255);

            // Podium boxes
            FillRounded(px, w, h, 162f, 78f, 54f, 48f, 10f, silver, 1f);
            FillRounded(px, w, h, 280f, 104f, 58f, 74f, 10f, gold, 1f);
            FillRounded(px, w, h, 398f, 66f, 54f, 36f, 10f, bronze, 1f);
            FillRounded(px, w, h, 280f, 176f, 58f, 6f, 4f, goldDark, 0.55f);

            // Trophy cup + handles + stem + base
            FillRing(px, w, h, 228f, 266f, 22f, 26f, 8f, gold, 1f);
            FillRing(px, w, h, 332f, 266f, 22f, 26f, 8f, gold, 1f);
            FillRounded(px, w, h, 280f, 262f, 54f, 42f, 24f, gold, 1f);
            FillRounded(px, w, h, 280f, 288f, 44f, 8f, 5f, goldDark, 0.6f);
            FillRounded(px, w, h, 280f, 224f, 10f, 16f, 6f, goldDark, 1f);
            FillRounded(px, w, h, 280f, 208f, 34f, 9f, 6f, gold, 1f);
            FillRounded(px, w, h, 280f, 196f, 44f, 8f, 6f, goldDark, 1f);
            FillStar(px, w, h, 280f, 264f, 20f, 9f, new Color32(255, 248, 210, 255), 0.95f);

            Texture2D texture = NewTexture(w, h, new Color32(0, 0, 0, 0));
            Finish(texture, px);
            return texture;
        }
    }
}
