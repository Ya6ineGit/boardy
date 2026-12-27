using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Services;

/// <summary>
/// Exports boards to PNG, JPG, standalone valid PDF (pure C# writer with embedded high-res JPEG),
/// and clean vector SVG.
/// </summary>
public static class ExportService
{
    public static void ExportPng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    public static void ExportJpg(BitmapSource bitmap, string path, int quality = 92)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 40, 100) };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    /// <summary>
    /// Pure C# PDF 1.4 writer embedding a high-resolution JPEG raster centered on an exact aspect-matched page.
    /// Zero third-party libraries required.
    /// </summary>
    public static void ExportPdf(BitmapSource bitmap, string path)
    {
        var jpegEnc = new JpegBitmapEncoder { QualityLevel = 92 };
        jpegEnc.Frames.Add(BitmapFrame.Create(bitmap));
        using var jpgStream = new MemoryStream();
        jpegEnc.Save(jpgStream);
        var jpegBytes = jpgStream.ToArray();

        int imgW = bitmap.PixelWidth;
        int imgH = bitmap.PixelHeight;
        // Map pixel dimensions to PDF points (72 pt/in) fitting nicely in landscape letter/A4 proportion
        double pageW = 842.0; // A4 landscape pt
        double pageH = Math.Round(pageW * imgH / Math.Max(1.0, imgW), 2);
        if (pageH > 1200) { pageH = 1200; pageW = Math.Round(pageH * imgW / Math.Max(1.0, imgH), 2); }

        using var fs = File.Create(path);
        var offsets = new List<long> { 0 };
        void WriteAscii(string s)
        {
            var b = Encoding.ASCII.GetBytes(s);
            fs.Write(b, 0, b.Length);
        }

        WriteAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

        offsets.Add(fs.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets.Add(fs.Position);
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        string pw = pageW.ToString("0.##", CultureInfo.InvariantCulture);
        string ph = pageH.ToString("0.##", CultureInfo.InvariantCulture);
        offsets.Add(fs.Position);
        WriteAscii($"3 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << /XObject << /Im0 4 0 R >> >> /MediaBox [0 0 {pw} {ph}] /Contents 5 0 R >>\nendobj\n");

        offsets.Add(fs.Position);
        WriteAscii($"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {imgW} /Height {imgH} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpegBytes.Length} >>\nstream\n");
        fs.Write(jpegBytes, 0, jpegBytes.Length);
        WriteAscii("\nendstream\nendobj\n");

        string content = $"q\n{pw} 0 0 {ph} 0 0 cm\n/Im0 Do\nQ\n";
        offsets.Add(fs.Position);
        WriteAscii($"5 0 obj\n<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");

        long xrefPos = fs.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n");
        WriteAscii("0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
            WriteAscii($"{offsets[i]:0000000000} 00000 n \n");

        WriteAscii($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
    }

    public static void ExportSvg(BoardPage page, Rect bounds, ProjectFileService projectService, string path)
    {
        var sb = new StringBuilder();
        double ox = bounds.X, oy = bounds.Y;
        string w = bounds.Width.ToString("0.##", CultureInfo.InvariantCulture);
        string h = bounds.Height.ToString("0.##", CultureInfo.InvariantCulture);
        var bg = GeometryHelpers.ParseColor(page.Appearance.BackgroundColorHex);

        sb.AppendLine($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\">");
        sb.AppendLine($"  <rect width=\"100%\" height=\"100%\" fill=\"{GeometryHelpers.ToHex(bg, false)}\" />");

        foreach (var el in page.Elements.Where(e => e.IsVisible).OrderBy(e => e.ZIndex))
        {
            switch (el)
            {
                case StrokeElement st when st.Points.Count > 0 && !st.IsEraser:
                    var d = new StringBuilder();
                    d.Append($"M {Fmt(st.Points[0].X - ox)} {Fmt(st.Points[0].Y - oy)}");
                    for (int i = 1; i < st.Points.Count; i++)
                        d.Append($" L {Fmt(st.Points[i].X - ox)} {Fmt(st.Points[i].Y - oy)}");
                    var sc = GeometryHelpers.ParseColor(st.ColorHex);
                    sb.AppendLine($"  <path d=\"{d}\" fill=\"none\" stroke=\"{GeometryHelpers.ToHex(sc, false)}\" stroke-opacity=\"{Fmt(st.Opacity * (sc.A / 255.0))}\" stroke-width=\"{Fmt(st.Thickness)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\" />");
                    break;

                case ShapeElement sh:
                    var stC = GeometryHelpers.ParseColor(sh.StrokeColorHex);
                    var flC = GeometryHelpers.ParseColor(sh.FillColorHex);
                    string fillStr = flC.A == 0 ? "none" : GeometryHelpers.ToHex(flC, false);
                    string strokeStr = stC.A == 0 ? "none" : GeometryHelpers.ToHex(stC, false);
                    double sx = sh.X - ox, sy = sh.Y - oy;
                    if (sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
                    {
                        sb.AppendLine($"  <line x1=\"{Fmt(sx)}\" y1=\"{Fmt(sy)}\" x2=\"{Fmt(sh.EndX - ox)}\" y2=\"{Fmt(sh.EndY - oy)}\" stroke=\"{strokeStr}\" stroke-width=\"{Fmt(sh.StrokeThickness)}\" stroke-linecap=\"round\" />");
                    }
                    else if (sh.ShapeKind is ShapeKind.Circle or ShapeKind.Ellipse)
                    {
                        sb.AppendLine($"  <ellipse cx=\"{Fmt(sx + sh.Width / 2)}\" cy=\"{Fmt(sy + sh.Height / 2)}\" rx=\"{Fmt(sh.Width / 2)}\" ry=\"{Fmt(sh.Height / 2)}\" fill=\"{fillStr}\" stroke=\"{strokeStr}\" stroke-width=\"{Fmt(sh.StrokeThickness)}\" />");
                    }
                    else
                    {
                        sb.AppendLine($"  <rect x=\"{Fmt(sx)}\" y=\"{Fmt(sy)}\" width=\"{Fmt(sh.Width)}\" height=\"{Fmt(sh.Height)}\" rx=\"{Fmt(sh.ShapeKind == ShapeKind.RoundedRectangle ? sh.CornerRadius : 0)}\" fill=\"{fillStr}\" stroke=\"{strokeStr}\" stroke-width=\"{Fmt(sh.StrokeThickness)}\" />");
                    }
                    break;

                case TextElement tx:
                    var tc = GeometryHelpers.ParseColor(tx.ColorHex);
                    string esc = System.Security.SecurityElement.Escape(tx.Text) ?? "";
                    sb.AppendLine($"  <text x=\"{Fmt(tx.X - ox + 6)}\" y=\"{Fmt(tx.Y - oy + tx.FontSize + 4)}\" font-family=\"{tx.FontFamily}\" font-size=\"{Fmt(tx.FontSize)}\" fill=\"{GeometryHelpers.ToHex(tc, false)}\">{esc}</text>");
                    break;

                case StickyNoteElement note:
                    var nc = GeometryHelpers.ParseColor(note.NoteColorHex);
                    var ntc = GeometryHelpers.ParseColor(note.TextColorHex);
                    string nesc = System.Security.SecurityElement.Escape(note.Text) ?? "";
                    sb.AppendLine($"  <rect x=\"{Fmt(note.X - ox)}\" y=\"{Fmt(note.Y - oy)}\" width=\"{Fmt(note.Width)}\" height=\"{Fmt(note.Height)}\" rx=\"6\" fill=\"{GeometryHelpers.ToHex(nc, false)}\" />");
                    sb.AppendLine($"  <text x=\"{Fmt(note.X - ox + 12)}\" y=\"{Fmt(note.Y - oy + 32)}\" font-family=\"{note.FontFamily}\" font-size=\"{Fmt(note.FontSize)}\" fill=\"{GeometryHelpers.ToHex(ntc, false)}\">{nesc}</text>");
                    break;

                case ImageElement img:
                    var bytes = projectService.GetAssetBytes(img.AssetId);
                    if (bytes != null && !img.IsSvg)
                    {
                        string b64 = Convert.ToBase64String(bytes);
                        sb.AppendLine($"  <image x=\"{Fmt(img.X - ox)}\" y=\"{Fmt(img.Y - oy)}\" width=\"{Fmt(img.Width)}\" height=\"{Fmt(img.Height)}\" href=\"data:image/png;base64,{b64}\" />");
                    }
                    break;
            }
        }
        sb.AppendLine("</svg>");
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    private static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
