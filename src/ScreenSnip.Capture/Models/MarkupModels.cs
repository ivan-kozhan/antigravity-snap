using System.Drawing;
using WpfColor = System.Windows.Media.Color;

namespace ScreenSnip.Capture.Models;

public enum MarkupTool
{
    None,
    Arrow,
    Rect,
    Pen,
    Text,
    Mosaic
}

public enum StrokeSize
{
    Small,
    Medium,
    Large
}

public static class MarkupStyle
{
    public static readonly Color[] Palette =
    [
        Color.FromArgb(239, 68, 68),   // Red #EF4444 (default)
        Color.FromArgb(245, 158, 11),  // Amber #F59E0B
        Color.FromArgb(34, 197, 94),   // Green #22C55E
        Color.FromArgb(56, 189, 248),  // Sky Blue #38BDF8
        Color.FromArgb(255, 255, 255), // White #FFFFFF
        Color.FromArgb(15, 23, 42)     // Dark #0F172A
    ];

    public static readonly string[] PaletteNames =
    [
        "Red",
        "Amber",
        "Green",
        "Sky Blue",
        "White",
        "Dark"
    ];

    public static readonly Color DefaultColor = Palette[0];
    public const StrokeSize DefaultSize = StrokeSize.Medium;

    public static WpfColor ToWpfColor(Color c) => WpfColor.FromArgb(c.A, c.R, c.G, c.B);

    public static float GetStrokeWidth(StrokeSize size) => size switch
    {
        StrokeSize.Small => 2f,
        StrokeSize.Large => 7f,
        _ => 4f
    };

    public static float GetArrowHeadLength(StrokeSize size) => size switch
    {
        StrokeSize.Small => 12f,
        StrokeSize.Large => 26f,
        _ => 18f
    };

    public static float GetArrowHeadWidth(StrokeSize size) => size switch
    {
        StrokeSize.Small => 8f,
        StrokeSize.Large => 18f,
        _ => 12f
    };

    public static float GetTextFontPoints(StrokeSize size) => size switch
    {
        StrokeSize.Small => 14f,
        StrokeSize.Large => 28f,
        _ => 20f
    };

    public static float GetTextFontPixels(StrokeSize size, float dpiScale)
    {
        float pts = GetTextFontPoints(size);
        return pts * (96.0f / 72.0f) * Math.Max(1.0f, dpiScale);
    }

    public static int GetMosaicBlockSize(StrokeSize size) => size switch
    {
        StrokeSize.Small => 6,
        StrokeSize.Large => 20,
        _ => 12
    };

    public static bool IsDarkColor(Color c)
    {
        double luminance = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        return luminance < 80.0;
    }
}

public abstract class MarkupItem
{
    public Color Color { get; set; }
    public StrokeSize Size { get; set; }
}

public sealed class ArrowItem : MarkupItem
{
    public Point Start { get; set; }
    public Point End { get; set; }
}

public sealed class RectItem : MarkupItem
{
    public Rectangle Bounds { get; set; }
}

public sealed class PenItem : MarkupItem
{
    public List<Point> Points { get; set; } = [];
}

public sealed class TextItem : MarkupItem
{
    public Point Origin { get; set; }
    public string Text { get; set; } = string.Empty;
    public float FontPixels { get; set; }
}

public sealed class MosaicItem : MarkupItem
{
    public Rectangle Bounds { get; set; }
}

public sealed class MarkupHistory
{
    private readonly List<MarkupItem> _undoStack = [];
    private readonly List<MarkupItem> _redoStack = [];

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public IReadOnlyList<MarkupItem> Items => _undoStack.AsReadOnly();

    public void Push(MarkupItem? item)
    {
        if (item == null) return;
        _undoStack.Add(item);
        _redoStack.Clear();
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;
        int last = _undoStack.Count - 1;
        MarkupItem item = _undoStack[last];
        _undoStack.RemoveAt(last);
        _redoStack.Add(item);
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        int last = _redoStack.Count - 1;
        MarkupItem item = _redoStack[last];
        _redoStack.RemoveAt(last);
        _undoStack.Add(item);
        return true;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}

public sealed class SnapArea
{
    public Rectangle Bounds { get; set; }
    public string NoteTag { get; set; } = string.Empty;
    public string NoteText { get; set; } = string.Empty;
    public MarkupHistory History { get; } = new();
    public float DpiScale { get; set; } = 1.0f;

    public bool HasNote => !string.IsNullOrWhiteSpace(NoteText);
}
