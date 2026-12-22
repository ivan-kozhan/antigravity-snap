using System.Drawing;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ScreenSnip.Capture.Models;
using ScreenSnip.Capture.Rendering;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfSolidBrush = System.Windows.Media.SolidColorBrush;

namespace ScreenSnip.Capture.Controls;

public sealed class OverlayRenderElement : FrameworkElement
{
    private static readonly WpfBrush DimBrush;
    private static readonly WpfPen SelectionBorderPen;
    private static readonly WpfPen InactiveBorderPen;
    private static readonly WpfBrush BadgeBgBrush;
    private static readonly WpfBrush DeleteHoverBgBrush;
    private static readonly WpfBrush WhiteBrush;
    private static readonly WpfBrush NoteDotBrush;
    private static readonly WpfPen HandleBorderPen;
    private static readonly WpfPen DeleteCrossPen;
    private static readonly WpfBrush HintBgBrush;
    private static readonly WpfPen HintBorderPen;
    private static readonly WpfFontFamily UiFont = new("Segoe UI");

    static OverlayRenderElement()
    {
        DimBrush = new WpfSolidBrush(WpfColor.FromArgb(120, 0, 0, 0));
        DimBrush.Freeze();

        var skyBlue = new WpfSolidBrush(WpfColor.FromRgb(56, 189, 248));
        skyBlue.Freeze();

        SelectionBorderPen = new WpfPen(skyBlue, 2.0);
        SelectionBorderPen.Freeze();

        var slate = new WpfSolidBrush(WpfColor.FromArgb(200, 148, 163, 184));
        slate.Freeze();
        InactiveBorderPen = new WpfPen(slate, 1.5);
        InactiveBorderPen.Freeze();

        HandleBorderPen = new WpfPen(skyBlue, 1.5);
        HandleBorderPen.Freeze();

        BadgeBgBrush = new WpfSolidBrush(WpfColor.FromArgb(215, 15, 23, 42));
        BadgeBgBrush.Freeze();

        DeleteHoverBgBrush = new WpfSolidBrush(WpfColor.FromArgb(230, 239, 68, 68));
        DeleteHoverBgBrush.Freeze();

        WhiteBrush = new WpfSolidBrush(Colors.White);
        WhiteBrush.Freeze();

        NoteDotBrush = skyBlue;

        DeleteCrossPen = new WpfPen(WhiteBrush, 1.6)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        DeleteCrossPen.Freeze();

        HintBgBrush = new WpfSolidBrush(WpfColor.FromArgb(220, 15, 23, 42));
        HintBgBrush.Freeze();

        var hintBorderBrush = new WpfSolidBrush(WpfColor.FromArgb(140, 56, 189, 248));
        hintBorderBrush.Freeze();
        HintBorderPen = new WpfPen(hintBorderBrush, 1.5);
        HintBorderPen.Freeze();
    }

    public Bitmap? ScreenBitmap { get; set; }
    public Rectangle PrimaryRelative { get; set; }
    public bool IsEditing { get; set; }
    public bool IsDraggingSelection { get; set; }
    public Rectangle DraggingSelection { get; set; }
    public IReadOnlyList<SnapArea>? Areas { get; set; }
    public int ActiveAreaIndex { get; set; } = -1;
    public bool ShowResizeHandles { get; set; }
    public MarkupItem? ActiveDraft { get; set; }
    public bool HoverDeleteButton { get; set; }
    public Rect ActiveDeleteButtonRectDip { get; private set; } = Rect.Empty;

    public OverlayRenderElement()
    {
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        ActiveDeleteButtonRectDip = Rect.Empty;

        if (ScreenBitmap == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        double toDipX = ActualWidth / ScreenBitmap.Width;
        double toDipY = ActualHeight / ScreenBitmap.Height;
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var fullRect = new Rect(0, 0, ActualWidth, ActualHeight);
        bool hasAreas = Areas != null && Areas.Count > 0;
        bool hasDragging = IsDraggingSelection && DraggingSelection.Width > 0 && DraggingSelection.Height > 0;

        if (!hasAreas && !hasDragging)
        {
            dc.DrawRectangle(DimBrush, null, fullRect);
            if (!IsEditing)
            {
                DrawInitialHint(dc, toDipX, toDipY, pixelsPerDip);
            }
            return;
        }

        // Dim everything outside the union of all snap areas and any active new-area drag
        Geometry dimGeo = new RectangleGeometry(fullRect);
        if (hasAreas)
        {
            foreach (SnapArea area in Areas!)
            {
                if (area.Bounds.Width <= 0 || area.Bounds.Height <= 0) continue;
                dimGeo = new CombinedGeometry(
                    GeometryCombineMode.Exclude,
                    dimGeo,
                    new RectangleGeometry(ToDipRect(area.Bounds, toDipX, toDipY)));
            }
        }
        if (hasDragging)
        {
            dimGeo = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                dimGeo,
                new RectangleGeometry(ToDipRect(DraggingSelection, toDipX, toDipY)));
        }
        dc.DrawGeometry(DimBrush, null, dimGeo);

        // Render inactive areas first, then active area on top
        if (hasAreas)
        {
            for (int i = 0; i < Areas!.Count; i++)
            {
                if (i == ActiveAreaIndex) continue;
                RenderArea(dc, Areas[i], isActive: false, toDipX, toDipY, pixelsPerDip);
            }

            if (ActiveAreaIndex >= 0 && ActiveAreaIndex < Areas!.Count)
            {
                RenderArea(dc, Areas[ActiveAreaIndex], isActive: true, toDipX, toDipY, pixelsPerDip);
            }
        }

        // Render active new-area drag preview on top
        if (hasDragging)
        {
            Rect dragDip = ToDipRect(DraggingSelection, toDipX, toDipY);
            dc.DrawRectangle(null, SelectionBorderPen, dragDip);
            DrawSizeBadge(dc, dragDip, DraggingSelection.Width, DraggingSelection.Height, pixelsPerDip, Rect.Empty, showDeleteButton: false);
        }
    }

    private void RenderArea(
        DrawingContext dc,
        SnapArea area,
        bool isActive,
        double toDipX,
        double toDipY,
        double pixelsPerDip)
    {
        if (area.Bounds.Width <= 0 || area.Bounds.Height <= 0) return;

        Rect selDip = ToDipRect(area.Bounds, toDipX, toDipY);

        Rect noteTagRect = Rect.Empty;
        dc.PushClip(new RectangleGeometry(selDip));
        MarkupRenderer.RenderWpf(
            dc,
            ScreenBitmap!,
            toDipX,
            toDipY,
            pixelsPerDip,
            area.History.Items,
            isActive ? ActiveDraft : null);
        if (!string.IsNullOrWhiteSpace(area.NoteTag))
        {
            noteTagRect = MarkupRenderer.RenderNoteTagWpf(
                dc,
                selDip,
                area.NoteTag,
                toDipX,
                toDipY,
                pixelsPerDip,
                area.DpiScale);
        }
        dc.Pop();

        // Border
        dc.DrawRectangle(null, isActive ? SelectionBorderPen : InactiveBorderPen, selDip);

        if (isActive)
        {
            bool showDelete = IsEditing && !IsDraggingSelection;
            DrawSizeBadge(dc, selDip, area.Bounds.Width, area.Bounds.Height, pixelsPerDip, noteTagRect, showDelete);

            if (IsEditing && ShowResizeHandles)
            {
                DrawResizeHandles(dc, selDip);
            }
        }
        else if (area.HasNote && !noteTagRect.IsEmpty)
        {
            // Small sky-blue indicator dot beside the inactive area's tag badge when it carries a note
            double dotR = 3.5;
            double dotX = Math.Min(selDip.Right - dotR - 4, noteTagRect.Right + 6 + dotR);
            double dotY = noteTagRect.Top + noteTagRect.Height * 0.5;
            dc.DrawEllipse(NoteDotBrush, null, new WpfPoint(dotX, dotY), dotR, dotR);
        }
    }

    private static Rect ToDipRect(Rectangle r, double toDipX, double toDipY) =>
        new(r.X * toDipX, r.Y * toDipY, r.Width * toDipX, r.Height * toDipY);

    private void DrawSizeBadge(
        DrawingContext dc,
        Rect selDip,
        int physW,
        int physH,
        double pixelsPerDip,
        Rect noteTagRect,
        bool showDeleteButton)
    {
        string label = $"{physW} x {physH}";
        var text = new FormattedText(
            label,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(UiFont, System.Windows.FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            12.0,
            WhiteBrush,
            pixelsPerDip);

        const double padX = 8;
        const double padY = 4;
        const double deleteGap = 4;
        double badgeW = Math.Ceiling(text.Width) + padX * 2;
        double badgeH = Math.Ceiling(text.Height) + padY * 2;
        double totalW = showDeleteButton ? badgeW + deleteGap + badgeH : badgeW;

        double badgeX = selDip.Left;
        double badgeY = selDip.Top - badgeH - 6;

        if (badgeY < 4)
        {
            badgeY = selDip.Top + 6;
            if (!noteTagRect.IsEmpty)
            {
                var candidate = new Rect(badgeX, badgeY, totalW, badgeH);
                if (candidate.IntersectsWith(noteTagRect))
                {
                    badgeX = noteTagRect.Right + 6;
                    badgeY = noteTagRect.Top + (noteTagRect.Height - badgeH) * 0.5;
                }
            }
        }
        if (badgeX + totalW > ActualWidth - 4) badgeX = ActualWidth - totalW - 4;
        if (badgeX < 4) badgeX = 4;

        dc.DrawRoundedRectangle(BadgeBgBrush, null, new Rect(badgeX, badgeY, badgeW, badgeH), 4, 4);
        dc.DrawText(text, new WpfPoint(badgeX + padX, badgeY + padY));

        if (showDeleteButton)
        {
            var delRect = new Rect(badgeX + badgeW + deleteGap, badgeY, badgeH, badgeH);
            ActiveDeleteButtonRectDip = delRect;
            dc.DrawRoundedRectangle(HoverDeleteButton ? DeleteHoverBgBrush : BadgeBgBrush, null, delRect, 4, 4);

            double cx = delRect.Left + delRect.Width * 0.5;
            double cy = delRect.Top + delRect.Height * 0.5;
            double half = 4.0;
            dc.DrawLine(DeleteCrossPen, new WpfPoint(cx - half, cy - half), new WpfPoint(cx + half, cy + half));
            dc.DrawLine(DeleteCrossPen, new WpfPoint(cx + half, cy - half), new WpfPoint(cx - half, cy + half));
        }
    }

    private static void DrawResizeHandles(DrawingContext dc, Rect r)
    {
        const double size = 8.0;
        const double half = size * 0.5;
        double midX = r.Left + r.Width * 0.5;
        double midY = r.Top + r.Height * 0.5;

        WpfPoint[] centers =
        [
            new(r.Left, r.Top),
            new(midX, r.Top),
            new(r.Right, r.Top),
            new(r.Right, midY),
            new(r.Right, r.Bottom),
            new(midX, r.Bottom),
            new(r.Left, r.Bottom),
            new(r.Left, midY)
        ];

        foreach (WpfPoint c in centers)
        {
            dc.DrawRectangle(WhiteBrush, HandleBorderPen, new Rect(c.X - half, c.Y - half, size, size));
        }
    }

    private void DrawInitialHint(DrawingContext dc, double toDipX, double toDipY, double pixelsPerDip)
    {
        const string hint = "Drag to select region(s)  |  Click for full screen  |  Esc or right-click to cancel";
        var text = new FormattedText(
            hint,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(UiFont, System.Windows.FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            14.0,
            WhiteBrush,
            pixelsPerDip);

        const double padX = 18;
        const double padY = 10;
        double boxW = Math.Ceiling(text.Width) + padX * 2;
        double boxH = Math.Ceiling(text.Height) + padY * 2;

        double primaryLeft = PrimaryRelative.Left * toDipX;
        double primaryTop = PrimaryRelative.Top * toDipY;
        double primaryWidth = PrimaryRelative.Width * toDipX;

        double boxX = primaryLeft + (primaryWidth - boxW) * 0.5;
        double boxY = primaryTop + 28;

        dc.DrawRoundedRectangle(HintBgBrush, HintBorderPen, new Rect(boxX, boxY, boxW, boxH), 6, 6);
        dc.DrawText(text, new WpfPoint(boxX + padX, boxY + padY));
    }
}
