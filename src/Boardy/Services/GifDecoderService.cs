using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Boardy.Services;

public sealed class GifFrameInfo
{
    public required BitmapSource Image { get; init; }
    public required TimeSpan Delay { get; init; }
}

public sealed class AnimatedGifData
{
    public required List<GifFrameInfo> Frames { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
}

/// <summary>
/// Full animated GIF decoder using WPF GifBitmapDecoder with accurate canvas composition,
/// frame offsets, disposal methods, and per-frame timing delays.
/// </summary>
public static class GifDecoderService
{
    public static AnimatedGifData? Load(Stream stream)
    {
        try
        {
            var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            int canvasW = decoder.Frames[0].PixelWidth;
            int canvasH = decoder.Frames[0].PixelHeight;

            if (decoder.Metadata is BitmapMetadata globalMeta)
            {
                if (TryGetUShort(globalMeta, "/logscrdesc/Width", out var lw) && lw > 0) canvasW = lw;
                if (TryGetUShort(globalMeta, "/logscrdesc/Height", out var lh) && lh > 0) canvasH = lh;
            }

            var frames = new List<GifFrameInfo>(decoder.Frames.Count);
            RenderTargetBitmap? previous = null;

            foreach (var rawFrame in decoder.Frames)
            {
                int left = 0, top = 0, delayMs = 100, disposal = 0;
                if (rawFrame.Metadata is BitmapMetadata meta)
                {
                    if (TryGetUShort(meta, "/imgdesc/Left", out var l)) left = l;
                    if (TryGetUShort(meta, "/imgdesc/Top", out var t)) top = t;
                    if (TryGetUShort(meta, "/grctlext/Delay", out var d)) delayMs = Math.Max(20, d * 10);
                    if (meta.ContainsQuery("/grctlext/Disposal") && meta.GetQuery("/grctlext/Disposal") is byte disp)
                        disposal = disp;
                }

                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    if (previous != null)
                        dc.DrawImage(previous, new Rect(0, 0, canvasW, canvasH));
                    dc.DrawImage(rawFrame, new Rect(left, top, rawFrame.PixelWidth, rawFrame.PixelHeight));
                }

                var rtb = new RenderTargetBitmap(canvasW, canvasH, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);
                rtb.Freeze();

                frames.Add(new GifFrameInfo { Image = rtb, Delay = TimeSpan.FromMilliseconds(delayMs) });

                if (disposal == 2)
                    previous = null;
                else if (disposal == 3)
                {
                    // keep previous untouched
                }
                else
                    previous = rtb;
            }

            return new AnimatedGifData { Frames = frames, PixelWidth = canvasW, PixelHeight = canvasH };
        }
        catch
        {
            return null;
        }
    }

    private static bool TryGetUShort(BitmapMetadata meta, string query, out ushort value)
    {
        value = 0;
        try
        {
            if (meta.ContainsQuery(query))
            {
                var raw = meta.GetQuery(query);
                if (raw is ushort u) { value = u; return true; }
                if (raw is byte b) { value = b; return true; }
                if (raw is int i) { value = (ushort)i; return true; }
            }
        }
        catch { }
        return false;
    }
}
