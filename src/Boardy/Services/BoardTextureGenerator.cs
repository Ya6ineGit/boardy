using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Services;

/// <summary>
/// Generates realistic procedural physical surface textures (enamel, matte ceramic,
/// slate blackboard, green chalkboard, frosted glass, corkboard, blueprint paper)
/// using fast byte-array WriteableBitmaps with zero external texture files required.
/// </summary>
public static class BoardTextureGenerator
{
    private static readonly Dictionary<string, ImageBrush> Cache = new();

    public static ImageBrush GetSurfaceTextureBrush(SurfaceTextureKind kind, double intensity, Color baseColor)
    {
        string key = $"{kind}_{(int)(intensity * 20)}_{baseColor.R}_{baseColor.G}_{baseColor.B}";
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var bmp = kind switch
        {
            SurfaceTextureKind.Cork => GenerateCork(256, 256, baseColor, intensity),
            SurfaceTextureKind.SlateBlackboard => GenerateChalkSlate(384, 384, baseColor, intensity, false),
            SurfaceTextureKind.ChalkboardGreen => GenerateChalkSlate(384, 384, baseColor, intensity, true),
            SurfaceTextureKind.BlueprintPaper => GenerateBlueprintPaper(256, 256, baseColor, intensity),
            SurfaceTextureKind.MatteCeramic => GenerateFineGrain(256, 256, baseColor, intensity * 0.55),
            SurfaceTextureKind.GlassFrosted => GenerateFineGrain(256, 256, baseColor, intensity * 0.25),
            SurfaceTextureKind.Transparent => GenerateFineGrain(128, 128, Color.FromArgb(40, baseColor.R, baseColor.G, baseColor.B), intensity * 0.12),
            _ => GenerateGlossyEnamel(256, 256, baseColor, intensity * 0.35)
        };

        var brush = new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill
        };
        brush.Freeze();
        if (Cache.Count > 40) Cache.Clear();
        Cache[key] = brush;
        return brush;
    }

    private static BitmapSource GenerateGlossyEnamel(int w, int h, Color baseColor, double strength)
    {
        var pixels = new byte[w * h * 4];
        var rng = new Random(1337);
        for (int i = 0; i < w * h; i++)
        {
            double n = (rng.NextDouble() - 0.5) * 14.0 * strength;
            SetPixel(pixels, i * 4, baseColor.R + n, baseColor.G + n, baseColor.B + n, 255);
        }
        return CreateFrozenBitmap(w, h, pixels);
    }

    private static BitmapSource GenerateFineGrain(int w, int h, Color baseColor, double strength)
    {
        var pixels = new byte[w * h * 4];
        var rng = new Random(4242);
        for (int y = 0; y < h; y++)
        {
            double rowShift = Math.Sin(y * 0.08) * 3.0 * strength;
            for (int x = 0; x < w; x++)
            {
                double n = (rng.NextDouble() - 0.5) * 24.0 * strength + rowShift;
                SetPixel(pixels, (y * w + x) * 4, baseColor.R + n, baseColor.G + n, baseColor.B + n, baseColor.A);
            }
        }
        return CreateFrozenBitmap(w, h, pixels);
    }

    private static BitmapSource GenerateChalkSlate(int w, int h, Color baseColor, double strength, bool green)
    {
        var pixels = new byte[w * h * 4];
        var rng = new Random(green ? 771 : 991);

        // Soft cloud buffer for erased chalk dust smudges
        var smudges = new double[w * h];
        int blobCount = 26;
        for (int b = 0; b < blobCount; b++)
        {
            double cx = rng.NextDouble() * w;
            double cy = rng.NextDouble() * h;
            double rx = 28 + rng.NextDouble() * 72;
            double ry = 18 + rng.NextDouble() * 52;
            double amp = (0.04 + rng.NextDouble() * 0.08) * strength;
            for (int y = 0; y < h; y++)
            {
                double dy = WrapDelta(y - cy, h) / ry;
                if (Math.Abs(dy) > 1.8) continue;
                for (int x = 0; x < w; x++)
                {
                    double dx = WrapDelta(x - cx, w) / rx;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < 3.2) smudges[y * w + x] += Math.Exp(-d2 * 1.4) * amp;
                }
            }
        }

        // Fine slate noise + horizontal wipe marks
        for (int y = 0; y < h; y++)
        {
            double wipe = Math.Sin(y * 0.21 + Math.Cos(y * 0.05)) * 2.5 * strength;
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                double grain = (rng.NextDouble() - 0.5) * 18.0 * strength;
                double dust = smudges[idx] * 210.0;
                double r = baseColor.R + grain + dust + wipe;
                double g = baseColor.G + grain + dust * 1.02 + wipe;
                double bl = baseColor.B + grain + dust * 1.05 + wipe;
                SetPixel(pixels, idx * 4, r, g, bl, 255);
            }
        }
        return CreateFrozenBitmap(w, h, pixels);
    }

    private static BitmapSource GenerateCork(int w, int h, Color baseColor, double strength)
    {
        var pixels = new byte[w * h * 4];
        var rng = new Random(5512);
        for (int i = 0; i < w * h; i++)
        {
            double n = (rng.NextDouble() - 0.5) * 30.0 * strength;
            SetPixel(pixels, i * 4, baseColor.R + n, baseColor.G + n * 0.85, baseColor.B + n * 0.65, 255);
        }

        // Layered organic cork granules
        int granules = 1600;
        for (int g = 0; g < granules; g++)
        {
            int cx = rng.Next(w);
            int cy = rng.Next(h);
            int rx = 1 + rng.Next(5);
            int ry = 1 + rng.Next(4);
            double shade = (rng.NextDouble() - 0.52) * 76.0 * strength;
            double cr = baseColor.R + shade;
            double cg = baseColor.G + shade * 0.8;
            double cb = baseColor.B + shade * 0.55;
            for (int dy = -ry; dy <= ry; dy++)
            {
                int py = (cy + dy + h) % h;
                for (int dx = -rx; dx <= rx; dx++)
                {
                    if ((dx * dx) / (double)(rx * rx + 0.5) + (dy * dy) / (double)(ry * ry + 0.5) > 1.0) continue;
                    int px = (cx + dx + w) % w;
                    int o = (py * w + px) * 4;
                    pixels[o] = (byte)Math.Clamp((pixels[o] * 0.35 + cb * 0.65), 0, 255);
                    pixels[o + 1] = (byte)Math.Clamp((pixels[o + 1] * 0.35 + cg * 0.65), 0, 255);
                    pixels[o + 2] = (byte)Math.Clamp((pixels[o + 2] * 0.35 + cr * 0.65), 0, 255);
                }
            }
        }
        return CreateFrozenBitmap(w, h, pixels);
    }

    private static BitmapSource GenerateBlueprintPaper(int w, int h, Color baseColor, double strength)
    {
        var pixels = new byte[w * h * 4];
        var rng = new Random(2049);
        for (int y = 0; y < h; y++)
        {
            double fiber = Math.Sin(y * 0.14) * 2.5 * strength;
            for (int x = 0; x < w; x++)
            {
                double n = (rng.NextDouble() - 0.5) * 18.0 * strength + fiber;
                double wave = Math.Cos(x * 0.05 + y * 0.03) * 5.0 * strength;
                SetPixel(pixels, (y * w + x) * 4, baseColor.R + n + wave * 0.6, baseColor.G + n + wave, baseColor.B + n + wave * 1.4, 255);
            }
        }
        return CreateFrozenBitmap(w, h, pixels);
    }

    private static double WrapDelta(double d, int period)
    {
        if (d > period / 2.0) d -= period;
        if (d < -period / 2.0) d += period;
        return d;
    }

    private static void SetPixel(byte[] pixels, int o, double r, double g, double b, double a)
    {
        pixels[o] = (byte)Math.Clamp(b, 0, 255);
        pixels[o + 1] = (byte)Math.Clamp(g, 0, 255);
        pixels[o + 2] = (byte)Math.Clamp(r, 0, 255);
        pixels[o + 3] = (byte)Math.Clamp(a, 0, 255);
    }

    private static BitmapSource CreateFrozenBitmap(int w, int h, byte[] pixels)
    {
        var wb = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        wb.Freeze();
        return wb;
    }
}
