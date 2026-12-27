using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Services;

/// <summary>
/// Fast scanline tolerance flood-fill engine producing a positioned transparent PNG overlay
/// (FloodFillElement) for enclosed regions on the whiteboard, plus Replace-Color mode.
/// </summary>
public static class FloodFillService
{
    public static (FloodFillElement Element, byte[] PngBytes)? Execute(
        BitmapSource sourceRaster,
        int seedX,
        int seedY,
        Rect worldBounds,
        Color fillColor,
        Color? gradientEndColor,
        FillMode fillMode,
        int tolerance,
        string layerId)
    {
        int w = sourceRaster.PixelWidth;
        int h = sourceRaster.PixelHeight;
        if (seedX < 0 || seedY < 0 || seedX >= w || seedY >= h) return null;

        int stride = w * 4;
        var src = new byte[h * stride];
        sourceRaster.CopyPixels(src, stride, 0);

        int seedOff = seedY * stride + seedX * 4;
        byte targetB = src[seedOff], targetG = src[seedOff + 1], targetR = src[seedOff + 2], targetA = src[seedOff + 3];

        var mask = new bool[w * h];
        int minX = w, maxX = 0, minY = h, maxY = 0;

        bool Matches(int x, int y)
        {
            int o = y * stride + x * 4;
            int db = Math.Abs(src[o] - targetB);
            int dg = Math.Abs(src[o + 1] - targetG);
            int dr = Math.Abs(src[o + 2] - targetR);
            int da = Math.Abs(src[o + 3] - targetA);
            return Math.Max(Math.Max(dr, dg), Math.Max(db, da)) <= tolerance;
        }

        if (fillMode == FillMode.ReplaceColor)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (Matches(x, y))
                    {
                        mask[y * w + x] = true;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }
            }
        }
        else
        {
            // Fast scanline flood fill
            var stack = new Stack<(int X, int Y)>();
            stack.Push((seedX, seedY));
            while (stack.Count > 0)
            {
                var (x, y) = stack.Pop();
                int idx = y * w + x;
                if (mask[idx] || !Matches(x, y)) continue;

                int left = x;
                while (left > 0 && !mask[y * w + left - 1] && Matches(left - 1, y)) left--;
                int right = x;
                while (right < w - 1 && !mask[y * w + right + 1] && Matches(right + 1, y)) right++;

                if (left < minX) minX = left;
                if (right > maxX) maxX = right;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;

                for (int cx = left; cx <= right; cx++)
                {
                    mask[y * w + cx] = true;
                    if (y > 0 && !mask[(y - 1) * w + cx] && Matches(cx, y - 1))
                        stack.Push((cx, y - 1));
                    if (y < h - 1 && !mask[(y + 1) * w + cx] && Matches(cx, y + 1))
                        stack.Push((cx, y + 1));
                }
            }
        }

        if (minX > maxX || minY > maxY) return null;

        int outW = maxX - minX + 1;
        int outH = maxY - minY + 1;
        var outPixels = new byte[outW * outH * 4];
        var endC = gradientEndColor ?? GeometryHelpers.AdjustBrightness(fillColor, 0.65);

        for (int y = 0; y < outH; y++)
        {
            int sy = minY + y;
            for (int x = 0; x < outW; x++)
            {
                int sx = minX + x;
                if (!mask[sy * w + sx]) continue;

                byte r = fillColor.R, g = fillColor.G, b = fillColor.B, a = fillColor.A;
                switch (fillMode)
                {
                    case FillMode.Transparent:
                        a = (byte)(a * 0.38);
                        break;
                    case FillMode.Gradient:
                        double t = (x / (double)Math.Max(1, outW) + y / (double)Math.Max(1, outH)) * 0.5;
                        r = (byte)(fillColor.R * (1 - t) + endC.R * t);
                        g = (byte)(fillColor.G * (1 - t) + endC.G * t);
                        b = (byte)(fillColor.B * (1 - t) + endC.B * t);
                        break;
                    case FillMode.PatternHatch:
                        if ((x + y) % 10 >= 3) a = (byte)(a * 0.16);
                        break;
                    case FillMode.PatternCross:
                        if ((x + y) % 12 >= 2 && Math.Abs(x - y) % 12 >= 2) a = (byte)(a * 0.14);
                        break;
                    case FillMode.PatternDots:
                        int dx = (x % 12) - 6, dy = (y % 12) - 6;
                        if (dx * dx + dy * dy > 9) a = (byte)(a * 0.14);
                        break;
                }

                int o = (y * outW + x) * 4;
                // BGRA premultiplied-safe order
                outPixels[o] = b;
                outPixels[o + 1] = g;
                outPixels[o + 2] = r;
                outPixels[o + 3] = a;
            }
        }

        var wb = BitmapSource.Create(outW, outH, 96, 96, PixelFormats.Bgra32, null, outPixels, outW * 4);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(wb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        var pngBytes = ms.ToArray();

        double scaleX = worldBounds.Width / w;
        double scaleY = worldBounds.Height / h;

        var element = new FloodFillElement
        {
            LayerId = layerId,
            Name = fillMode == FillMode.ReplaceColor ? "Color Replace" : "Flood Fill",
            AssetId = Guid.NewGuid().ToString("N"),
            ColorHex = GeometryHelpers.ToHex(fillColor),
            GradientEndColorHex = gradientEndColor.HasValue ? GeometryHelpers.ToHex(gradientEndColor.Value) : null,
            FillMode = fillMode,
            X = worldBounds.X + minX * scaleX,
            Y = worldBounds.Y + minY * scaleY,
            Width = outW * scaleX,
            Height = outH * scaleY
        };

        return (element, pngBytes);
    }
}
