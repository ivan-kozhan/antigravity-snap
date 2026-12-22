using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenSnip.Capture.Models;
using ScreenSnip.Core;
using DrawingColor = System.Drawing.Color;
using DrawingFontFamily = System.Drawing.FontFamily;
using DrawingPen = System.Drawing.Pen;
using DrawingPoint = System.Drawing.Point;
using DrawingSolidBrush = System.Drawing.SolidBrush;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfSolidBrush = System.Windows.Media.SolidColorBrush;

namespace ScreenSnip.Capture.Rendering;

public static class MarkupRenderer
{
    private const float TagMarginBase = 8f;
    private const float TagFontSizeBase = 13f;
    private const float TagPadXBase = 8f;
    private const float TagPadYBase = 4f;
    private const float TagRadiusBase = 5f;
    private const float TagBorderBase = 1.5f;

    private static readonly WpfFontFamily UiFontFamily = new("Segoe UI");
    private static readonly WpfBrush TagBgBrush;
    private static readonly WpfBrush TagTextBrush;
    private static readonly WpfBrush TagBorderBrush;

    static MarkupRenderer()
    {
        TagBgBrush = new WpfSolidBrush(WpfColor.FromArgb(220, 15, 23, 42));
        TagBgBrush.Freeze();

        TagTextBrush = new WpfSolidBrush(WpfColor.FromRgb(248, 250, 252));
        TagTextBrush.Freeze();

        TagBorderBrush = new WpfSolidBrush(WpfColor.FromArgb(210, 56, 189, 248));
        TagBorderBrush.Freeze();
    }

    public static BitmapSource CreateBitmapSource(Bitmap bitmap)
    {
        IntPtr hBitmap = bitmap.GetHbitmap();
        try
        {
            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            NativeMethods.DeleteObject(hBitmap);
        }
    }

    #region Export (GDI+ 1:1 physical pixels)

    public static void RenderItems(Graphics g, Bitmap screenBmp, IEnumerable<MarkupItem>? items, MarkupItem? activeDraft)
    {
        if (items != null)
        {
            foreach (MarkupItem item in items)
            {
                RenderItemGdi(g, screenBmp, item);
            }
        }

        if (activeDraft != null)
        {
            RenderItemGdi(g, screenBmp, activeDraft);
        }
    }

    public static Bitmap RenderExport(
        Bitmap screenBmp,
        Rectangle cropRect,
        IEnumerable<MarkupItem> items,
        string? noteTag = null,
        float dpiScale = 1.0f)
    {
        var result = new Bitmap(cropRect.Width, cropRect.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.DrawImage(
            screenBmp,
            new Rectangle(0, 0, cropRect.Width, cropRect.Height),
            cropRect,
            GraphicsUnit.Pixel);

        g.TranslateTransform(-cropRect.X, -cropRect.Y);
        RenderItems(g, screenBmp, items, null);

        if (!string.IsNullOrWhiteSpace(noteTag))
        {
            g.ResetTransform();
            RenderNoteTagGdi(g, noteTag.Trim(), dpiScale);
        }

        return result;
    }

    private static void RenderNoteTagGdi(Graphics g, string noteTag, float dpiScale)
    {
        float scale = Math.Max(1.0f, dpiScale);
        float margin = TagMarginBase * scale;
        float fontSize = TagFontSizeBase * scale;
        float padX = TagPadXBase * scale;
        float padY = TagPadYBase * scale;
        float radius = TagRadiusBase * scale;
        float borderWidth = Math.Max(1.0f, TagBorderBase * scale);

        SmoothingMode prevSmoothing = g.SmoothingMode;
        TextRenderingHint prevTextHint = g.TextRenderingHint;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        DrawingFontFamily family;
        bool disposeFamily = false;
        try
        {
            family = new DrawingFontFamily("Segoe UI");
            disposeFamily = true;
        }
        catch
        {
            family = DrawingFontFamily.GenericSansSerif;
        }

        try
        {
            using var font = new Font(family, fontSize, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat(StringFormat.GenericTypographic)
            {
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces
            };

            SizeF textSize = g.MeasureString(noteTag, font, PointF.Empty, format);
            float boxW = (float)Math.Ceiling(textSize.Width) + padX * 2f;
            float boxH = (float)Math.Ceiling(textSize.Height) + padY * 2f;
            var rect = new RectangleF(margin, margin, boxW, boxH);

            using GraphicsPath pill = CreateRoundedRectPath(rect, radius);
            using (var bgBrush = new DrawingSolidBrush(DrawingColor.FromArgb(220, 15, 23, 42)))
            {
                g.FillPath(bgBrush, pill);
            }
            using (var borderPen = new DrawingPen(DrawingColor.FromArgb(210, 56, 189, 248), borderWidth))
            {
                g.DrawPath(borderPen, pill);
            }
            using (var textBrush = new DrawingSolidBrush(DrawingColor.FromArgb(255, 248, 250, 252)))
            {
                g.DrawString(noteTag, font, textBrush, new PointF(rect.X + padX, rect.Y + padY), format);
            }
        }
        finally
        {
            if (disposeFamily) family.Dispose();
            g.SmoothingMode = prevSmoothing;
            g.TextRenderingHint = prevTextHint;
        }
    }

    private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
        var path = new GraphicsPath();
        if (d <= 0f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void RenderItemGdi(Graphics g, Bitmap screenBmp, MarkupItem? item)
    {
        switch (item)
        {
            case ArrowItem arrow:
                RenderArrowGdi(g, arrow);
                break;
            case RectItem rect:
                RenderRectGdi(g, rect);
                break;
            case PenItem pen:
                RenderPenGdi(g, pen);
                break;
            case TextItem text:
                RenderTextGdi(g, text);
                break;
            case MosaicItem mosaic:
                RenderMosaicGdi(g, screenBmp, mosaic);
                break;
        }
    }

    private static void RenderArrowGdi(Graphics g, ArrowItem item)
    {
        float dx = item.End.X - item.Start.X;
        float dy = item.End.Y - item.Start.Y;
        float len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return;

        float ux = dx / len;
        float uy = dy / len;
        float px = -uy;
        float py = ux;

        float strokeWidth = MarkupStyle.GetStrokeWidth(item.Size);
        float headLen = MarkupStyle.GetArrowHeadLength(item.Size);
        float headWidth = MarkupStyle.GetArrowHeadWidth(item.Size);

        if (len < headLen * 1.1f)
        {
            float scale = len / (headLen * 1.1f);
            headLen *= scale;
            headWidth *= scale;
        }

        float shaftEndDist = headLen * 0.75f;
        var shaftEnd = new PointF(item.End.X - ux * shaftEndDist, item.End.Y - uy * shaftEndDist);

        SmoothingMode prevSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (len > shaftEndDist)
        {
            using var pen = new DrawingPen(item.Color, strokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Flat
            };
            g.DrawLine(pen, new PointF(item.Start.X, item.Start.Y), shaftEnd);
        }

        float halfW = headWidth * 0.5f;
        PointF[] headPoly =
        [
            new PointF(item.End.X, item.End.Y),
            new PointF(item.End.X - ux * headLen + px * halfW, item.End.Y - uy * headLen + py * halfW),
            new PointF(item.End.X - ux * (headLen * 0.78f), item.End.Y - uy * (headLen * 0.78f)),
            new PointF(item.End.X - ux * headLen - px * halfW, item.End.Y - uy * headLen - py * halfW)
        ];

        using (var brush = new DrawingSolidBrush(item.Color))
        {
            g.FillPolygon(brush, headPoly);
        }

        g.SmoothingMode = prevSmoothing;
    }

    private static void RenderRectGdi(Graphics g, RectItem item)
    {
        if (item.Bounds.Width <= 0 || item.Bounds.Height <= 0) return;

        SmoothingMode prevSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var pen = new DrawingPen(item.Color, MarkupStyle.GetStrokeWidth(item.Size))
        {
            LineJoin = LineJoin.Miter
        };
        g.DrawRectangle(pen, item.Bounds);

        g.SmoothingMode = prevSmoothing;
    }

    private static void RenderPenGdi(Graphics g, PenItem item)
    {
        if (item.Points == null || item.Points.Count == 0) return;

        float width = MarkupStyle.GetStrokeWidth(item.Size);
        SmoothingMode prevSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (item.Points.Count == 1)
        {
            DrawingPoint p = item.Points[0];
            using var brush = new DrawingSolidBrush(item.Color);
            g.FillEllipse(brush, p.X - width * 0.5f, p.Y - width * 0.5f, width, width);
        }
        else
        {
            using var pen = new DrawingPen(item.Color, width)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, item.Points.ToArray());
        }

        g.SmoothingMode = prevSmoothing;
    }

    private static void RenderTextGdi(Graphics g, TextItem item)
    {
        if (string.IsNullOrEmpty(item.Text)) return;

        SmoothingMode prevSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        DrawingFontFamily family;
        bool disposeFamily = false;
        try
        {
            family = new DrawingFontFamily("Segoe UI");
            disposeFamily = true;
        }
        catch
        {
            family = DrawingFontFamily.GenericSansSerif;
        }

        try
        {
            using var path = new GraphicsPath();
            using var format = new StringFormat(StringFormat.GenericDefault);
            format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            float emSize = item.FontPixels > 4f ? item.FontPixels : 20f;
            path.AddString(
                item.Text,
                family,
                (int)System.Drawing.FontStyle.Bold,
                emSize,
                new PointF(item.Origin.X, item.Origin.Y),
                format);

            DrawingColor outlineColor = MarkupStyle.IsDarkColor(item.Color)
                ? DrawingColor.FromArgb(210, 255, 255, 255)
                : DrawingColor.FromArgb(200, 15, 23, 42);

            using (var outlinePen = new DrawingPen(outlineColor, 3f) { LineJoin = LineJoin.Round })
            {
                g.DrawPath(outlinePen, path);
            }

            using (var fillBrush = new DrawingSolidBrush(item.Color))
            {
                g.FillPath(fillBrush, path);
            }
        }
        finally
        {
            if (disposeFamily) family.Dispose();
            g.SmoothingMode = prevSmoothing;
        }
    }

    private static void RenderMosaicGdi(Graphics g, Bitmap screenBmp, MosaicItem item)
    {
        Rectangle bmpRect = new(0, 0, screenBmp.Width, screenBmp.Height);
        Rectangle rect = Rectangle.Intersect(item.Bounds, bmpRect);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        int blockSize = MarkupStyle.GetMosaicBlockSize(item.Size);
        int smallW = Math.Max(1, rect.Width / blockSize);
        int smallH = Math.Max(1, rect.Height / blockSize);

        using var small = new Bitmap(smallW, smallH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics sg = Graphics.FromImage(small))
        {
            sg.InterpolationMode = InterpolationMode.Bilinear;
            sg.PixelOffsetMode = PixelOffsetMode.Half;
            sg.DrawImage(screenBmp, new Rectangle(0, 0, smallW, smallH), rect, GraphicsUnit.Pixel);
        }

        InterpolationMode prevInterp = g.InterpolationMode;
        PixelOffsetMode prevOffset = g.PixelOffsetMode;
        SmoothingMode prevSmooth = g.SmoothingMode;

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;

        g.DrawImage(small, rect, new Rectangle(0, 0, smallW, smallH), GraphicsUnit.Pixel);

        g.InterpolationMode = prevInterp;
        g.PixelOffsetMode = prevOffset;
        g.SmoothingMode = prevSmooth;
    }

    #endregion

    #region Live WPF DrawingContext Rendering

    public static void RenderWpf(
        DrawingContext dc,
        Bitmap screenBmp,
        double toDipX,
        double toDipY,
        double pixelsPerDip,
        IEnumerable<MarkupItem>? items,
        MarkupItem? activeDraft)
    {
        if (items != null)
        {
            foreach (MarkupItem item in items)
            {
                RenderItemWpf(dc, screenBmp, toDipX, toDipY, pixelsPerDip, item);
            }
        }

        if (activeDraft != null)
        {
            RenderItemWpf(dc, screenBmp, toDipX, toDipY, pixelsPerDip, activeDraft);
        }
    }

    private static void RenderItemWpf(
        DrawingContext dc,
        Bitmap screenBmp,
        double toDipX,
        double toDipY,
        double pixelsPerDip,
        MarkupItem item)
    {
        switch (item)
        {
            case ArrowItem arrow:
                RenderArrowWpf(dc, arrow, toDipX, toDipY);
                break;
            case RectItem rect:
                RenderRectWpf(dc, rect, toDipX, toDipY);
                break;
            case PenItem pen:
                RenderPenWpf(dc, pen, toDipX, toDipY);
                break;
            case TextItem text:
                RenderTextWpf(dc, text, toDipX, toDipY, pixelsPerDip);
                break;
            case MosaicItem mosaic:
                RenderMosaicWpf(dc, screenBmp, mosaic, toDipX, toDipY);
                break;
        }
    }

    private static void RenderArrowWpf(DrawingContext dc, ArrowItem item, double toDipX, double toDipY)
    {
        double sx = item.Start.X * toDipX;
        double sy = item.Start.Y * toDipY;
        double ex = item.End.X * toDipX;
        double ey = item.End.Y * toDipY;

        double dx = ex - sx;
        double dy = ey - sy;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1.0) return;

        double avgScale = (toDipX + toDipY) * 0.5;
        double ux = dx / len;
        double uy = dy / len;
        double px = -uy;
        double py = ux;

        double strokeWidth = MarkupStyle.GetStrokeWidth(item.Size) * avgScale;
        double headLen = MarkupStyle.GetArrowHeadLength(item.Size) * avgScale;
        double headWidth = MarkupStyle.GetArrowHeadWidth(item.Size) * avgScale;

        if (len < headLen * 1.1)
        {
            double scale = len / (headLen * 1.1);
            headLen *= scale;
            headWidth *= scale;
        }

        double shaftEndDist = headLen * 0.75;
        var brush = new WpfSolidBrush(MarkupStyle.ToWpfColor(item.Color));
        brush.Freeze();

        if (len > shaftEndDist)
        {
            var pen = new WpfPen(brush, strokeWidth)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Flat
            };
            pen.Freeze();
            dc.DrawLine(pen, new WpfPoint(sx, sy), new WpfPoint(ex - ux * shaftEndDist, ey - uy * shaftEndDist));
        }

        double halfW = headWidth * 0.5;
        var geo = new StreamGeometry();
        using (StreamGeometryContext ctx = geo.Open())
        {
            ctx.BeginFigure(new WpfPoint(ex, ey), true, true);
            ctx.LineTo(new WpfPoint(ex - ux * headLen + px * halfW, ey - uy * headLen + py * halfW), true, false);
            ctx.LineTo(new WpfPoint(ex - ux * (headLen * 0.78), ey - uy * (headLen * 0.78)), true, false);
            ctx.LineTo(new WpfPoint(ex - ux * headLen - px * halfW, ey - uy * headLen - py * halfW), true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(brush, null, geo);
    }

    private static void RenderRectWpf(DrawingContext dc, RectItem item, double toDipX, double toDipY)
    {
        if (item.Bounds.Width <= 0 || item.Bounds.Height <= 0) return;

        double avgScale = (toDipX + toDipY) * 0.5;
        var brush = new WpfSolidBrush(MarkupStyle.ToWpfColor(item.Color));
        brush.Freeze();
        var pen = new WpfPen(brush, MarkupStyle.GetStrokeWidth(item.Size) * avgScale)
        {
            LineJoin = PenLineJoin.Miter
        };
        pen.Freeze();

        var rect = new Rect(
            item.Bounds.X * toDipX,
            item.Bounds.Y * toDipY,
            item.Bounds.Width * toDipX,
            item.Bounds.Height * toDipY);
        dc.DrawRectangle(null, pen, rect);
    }

    private static void RenderPenWpf(DrawingContext dc, PenItem item, double toDipX, double toDipY)
    {
        if (item.Points == null || item.Points.Count == 0) return;

        double avgScale = (toDipX + toDipY) * 0.5;
        double width = MarkupStyle.GetStrokeWidth(item.Size) * avgScale;
        var brush = new WpfSolidBrush(MarkupStyle.ToWpfColor(item.Color));
        brush.Freeze();

        if (item.Points.Count == 1)
        {
            DrawingPoint p = item.Points[0];
            dc.DrawEllipse(brush, null, new WpfPoint(p.X * toDipX, p.Y * toDipY), width * 0.5, width * 0.5);
            return;
        }

        var geo = new StreamGeometry();
        using (StreamGeometryContext ctx = geo.Open())
        {
            ctx.BeginFigure(new WpfPoint(item.Points[0].X * toDipX, item.Points[0].Y * toDipY), false, false);
            for (int i = 1; i < item.Points.Count; i++)
            {
                ctx.LineTo(new WpfPoint(item.Points[i].X * toDipX, item.Points[i].Y * toDipY), true, true);
            }
        }
        geo.Freeze();

        var pen = new WpfPen(brush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static void RenderTextWpf(
        DrawingContext dc,
        TextItem item,
        double toDipX,
        double toDipY,
        double pixelsPerDip)
    {
        if (string.IsNullOrEmpty(item.Text)) return;

        double avgScale = (toDipX + toDipY) * 0.5;
        double emSize = (item.FontPixels > 4f ? item.FontPixels : 20f) * avgScale;

        var fillBrush = new WpfSolidBrush(MarkupStyle.ToWpfColor(item.Color));
        fillBrush.Freeze();

        WpfColor outlineColor = MarkupStyle.IsDarkColor(item.Color)
            ? WpfColor.FromArgb(210, 255, 255, 255)
            : WpfColor.FromArgb(200, 15, 23, 42);
        var outlineBrush = new WpfSolidBrush(outlineColor);
        outlineBrush.Freeze();

        var outlinePen = new WpfPen(outlineBrush, Math.Max(1.5, 3.0 * avgScale))
        {
            LineJoin = PenLineJoin.Round
        };
        outlinePen.Freeze();

        var formatted = new FormattedText(
            item.Text,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(UiFontFamily, System.Windows.FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            emSize,
            fillBrush,
            pixelsPerDip);

        var origin = new WpfPoint(item.Origin.X * toDipX, item.Origin.Y * toDipY);
        Geometry textGeo = formatted.BuildGeometry(origin);
        dc.DrawGeometry(fillBrush, outlinePen, textGeo);
    }

    private static void RenderMosaicWpf(
        DrawingContext dc,
        Bitmap screenBmp,
        MosaicItem item,
        double toDipX,
        double toDipY)
    {
        Rectangle bmpRect = new(0, 0, screenBmp.Width, screenBmp.Height);
        Rectangle rect = Rectangle.Intersect(item.Bounds, bmpRect);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        int blockSize = MarkupStyle.GetMosaicBlockSize(item.Size);
        int smallW = Math.Max(1, rect.Width / blockSize);
        int smallH = Math.Max(1, rect.Height / blockSize);

        using var small = new Bitmap(smallW, smallH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics sg = Graphics.FromImage(small))
        {
            sg.InterpolationMode = InterpolationMode.Bilinear;
            sg.PixelOffsetMode = PixelOffsetMode.Half;
            sg.DrawImage(screenBmp, new Rectangle(0, 0, smallW, smallH), rect, GraphicsUnit.Pixel);
        }

        using var pixelated = new Bitmap(rect.Width, rect.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (Graphics pg = Graphics.FromImage(pixelated))
        {
            pg.InterpolationMode = InterpolationMode.NearestNeighbor;
            pg.PixelOffsetMode = PixelOffsetMode.Half;
            pg.SmoothingMode = SmoothingMode.None;
            pg.DrawImage(small, new Rectangle(0, 0, rect.Width, rect.Height), new Rectangle(0, 0, smallW, smallH), GraphicsUnit.Pixel);
        }

        BitmapSource src = CreateBitmapSource(pixelated);
        var dstRect = new Rect(
            rect.X * toDipX,
            rect.Y * toDipY,
            rect.Width * toDipX,
            rect.Height * toDipY);
        dc.DrawImage(src, dstRect);
    }

    public static Rect RenderNoteTagWpf(
        DrawingContext dc,
        Rect selDip,
        string noteTag,
        double toDipX,
        double toDipY,
        double pixelsPerDip,
        float dpiScale)
    {
        if (string.IsNullOrWhiteSpace(noteTag)) return Rect.Empty;

        double scale = Math.Max(1.0, dpiScale);
        double avgScale = (toDipX + toDipY) * 0.5;
        double emSize = TagFontSizeBase * scale * avgScale;
        double padX = TagPadXBase * scale * toDipX;
        double padY = TagPadYBase * scale * toDipY;
        double marginX = TagMarginBase * scale * toDipX;
        double marginY = TagMarginBase * scale * toDipY;
        double radius = TagRadiusBase * scale * avgScale;
        double borderThickness = Math.Max(1.0, TagBorderBase * scale * avgScale);

        var formatted = new FormattedText(
            noteTag.Trim(),
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(UiFontFamily, System.Windows.FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            emSize,
            TagTextBrush,
            pixelsPerDip);

        double boxW = Math.Ceiling(formatted.Width) + padX * 2.0;
        double boxH = Math.Ceiling(formatted.Height) + padY * 2.0;
        var pillRect = new Rect(selDip.Left + marginX, selDip.Top + marginY, boxW, boxH);

        var borderPen = new WpfPen(TagBorderBrush, borderThickness);
        borderPen.Freeze();

        dc.DrawRoundedRectangle(TagBgBrush, borderPen, pillRect, radius, radius);
        dc.DrawText(formatted, new WpfPoint(pillRect.X + padX, pillRect.Y + padY));
        return pillRect;
    }

    #endregion
}
