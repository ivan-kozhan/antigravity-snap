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
    private static readonly WpfBrush BadgeBgBrush;
    private static readonly WpfBrush WhiteBrush;
    private static readonly WpfPen HandleBorderPen;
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

        HandleBorderPen = new WpfPen(skyBlue, 1.5);
        HandleBorderPen.Freeze();

        BadgeBgBrush = new WpfSolidBrush(WpfColor.FromArgb(215, 15, 23, 42));
        BadgeBgBrush.Freeze();

        WhiteBrush = new WpfSolidBrush(Colors.White);
        WhiteBrush.Freeze();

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
    public Rectangle ActiveSelection { get; set; }
    public bool ShowResizeHandles { get; set; }
    public IReadOnlyList<MarkupItem>? Items { get; set; }
    public MarkupItem? ActiveDraft { get; set; }
    public string? NoteTag { get; set; }
    public float DpiScale { get; set; } = 1.0f;

    public OverlayRenderElement()
    {
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ScreenBitmap == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        double toDipX = ActualWidth / ScreenBitmap.Width;
        double toDipY = ActualHeight / ScreenBitmap.Height;
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var fullRect = new Rect(0, 0, ActualWidth, ActualHeight);
        bool hasSelection = (IsEditing || IsDraggingSelection) && ActiveSelection.Width > 0 && ActiveSelection.Height > 0;

        if (!hasSelection)
        {
            dc.DrawRectangle(DimBrush, null, fullRect);
            if (!IsEditing)
            {
                DrawInitialHint(dc, toDipX, toDipY, pixelsPerDip);
            }
            return;
        }

        var selDip = new Rect(
            ActiveSelection.X * toDipX,
            ActiveSelection.Y * toDipY,
            ActiveSelection.Width * toDipX,
            ActiveSelection.Height * toDipY);

        // Dim everything outside the selection
        var dimGeo = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(fullRect),
            new RectangleGeometry(selDip));
        dc.DrawGeometry(DimBrush, null, dimGeo);

        // Render markup annotations (and note tag badge, if any) clipped to the selection
        Rect noteTagRect = Rect.Empty;
        if (IsEditing)
        {
            dc.PushClip(new RectangleGeometry(selDip));
            MarkupRenderer.RenderWpf(dc, ScreenBitmap, toDipX, toDipY, pixelsPerDip, Items, ActiveDraft);
            if (!string.IsNullOrWhiteSpace(NoteTag))
            {
                noteTagRect = MarkupRenderer.RenderNoteTagWpf(dc, selDip, NoteTag, toDipX, toDipY, pixelsPerDip, DpiScale);
            }
            dc.Pop();
        }

        // Selection border + dimension badge
        dc.DrawRectangle(null, SelectionBorderPen, selDip);
        DrawSizeBadge(dc, selDip, ActiveSelection.Width, ActiveSelection.Height, pixelsPerDip, noteTagRect);

        // 8 resize handles in Selection mode
        if (IsEditing && ShowResizeHandles)
        {
            DrawResizeHandles(dc, selDip);
        }
    }

    private void DrawSizeBadge(DrawingContext dc, Rect selDip, int physW, int physH, double pixelsPerDip, Rect noteTagRect)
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
        double badgeW = Math.Ceiling(text.Width) + padX * 2;
        double badgeH = Math.Ceiling(text.Height) + padY * 2;
        double badgeX = selDip.Left;
        double badgeY = selDip.Top - badgeH - 6;

        if (badgeY < 4)
        {
            badgeY = selDip.Top + 6;
            if (!noteTagRect.IsEmpty)
            {
                var candidate = new Rect(badgeX, badgeY, badgeW, badgeH);
                if (candidate.IntersectsWith(noteTagRect))
                {
                    badgeX = noteTagRect.Right + 6;
                    badgeY = noteTagRect.Top + (noteTagRect.Height - badgeH) * 0.5;
                }
            }
        }
        if (badgeX + badgeW > ActualWidth - 4) badgeX = ActualWidth - badgeW - 4;

        dc.DrawRoundedRectangle(BadgeBgBrush, null, new Rect(badgeX, badgeY, badgeW, badgeH), 4, 4);
        dc.DrawText(text, new WpfPoint(badgeX + padX, badgeY + padY));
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
        const string hint = "Drag to select region  |  Click for full screen  |  Esc or right-click to cancel";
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
