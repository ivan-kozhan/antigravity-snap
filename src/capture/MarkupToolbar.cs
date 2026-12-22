using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ScreenSnip
{
    public enum ToolbarHitKind
    {
        None,
        Tool,
        Undo,
        Redo,
        Cancel,
        Confirm,
        Size,
        Color
    }

    public sealed class ToolbarHit
    {
        public static readonly ToolbarHit Empty = new ToolbarHit();

        public ToolbarHitKind Kind { get; set; }
        public MarkupTool Tool { get; set; }
        public StrokeSize Size { get; set; }
        public Color Color { get; set; }
        public string Tooltip { get; set; }
        public Rectangle Bounds { get; set; }
    }

    public sealed class MarkupToolbar
    {
        private sealed class ButtonSpec
        {
            public ToolbarHitKind Kind;
            public MarkupTool Tool;
            public StrokeSize Size;
            public Color Color;
            public string Tooltip;
            public Rectangle Bounds;
        }

        private readonly List<ButtonSpec> _mainButtons = new List<ButtonSpec>();
        private readonly List<ButtonSpec> _subButtons = new List<ButtonSpec>();
        private readonly List<int> _mainDividers = new List<int>();
        private int _subDividerX = -1;

        private Rectangle _mainBarBounds = Rectangle.Empty;
        private Rectangle _subBarBounds = Rectangle.Empty;
        private bool _subBarVisible = false;
        private bool _placedAbove = false;
        private float _dpiScale = 1.0f;
        private Rectangle _monitorRect = Rectangle.Empty;

        private ButtonSpec _hoveredButton = null;

        public Rectangle MainBarBounds
        {
            get { return _mainBarBounds; }
        }

        public Rectangle SubBarBounds
        {
            get { return _subBarBounds; }
        }

        public bool SubBarVisible
        {
            get { return _subBarVisible; }
        }

        public bool Contains(Point pt)
        {
            if (!_mainBarBounds.IsEmpty && _mainBarBounds.Contains(pt))
            {
                return true;
            }
            if (_subBarVisible && !_subBarBounds.IsEmpty && _subBarBounds.Contains(pt))
            {
                return true;
            }
            return false;
        }

        public void UpdateLayout(Rectangle selectionRect, Rectangle monitorRect, float dpiScale, MarkupTool activeTool, bool canUndo, bool canRedo)
        {
            _dpiScale = Math.Max(1.0f, dpiScale);
            _monitorRect = monitorRect;
            _mainButtons.Clear();
            _subButtons.Clear();
            _mainDividers.Clear();
            _subDividerX = -1;

            int btnSize = Scale(32);
            int btnGap = Scale(4);
            int padX = Scale(8);
            int padY = Scale(6);
            int divGap = Scale(10);
            int gap = Scale(8);
            int subGap = Scale(6);

            // Main bar total width:
            // [Arrow Rect Pen Text Mosaic] | [Undo Redo] | [Cancel Confirm]
            int mainW = padX * 2 + 9 * btnSize + 6 * btnGap + 2 * divGap;
            int mainH = btnSize + padY * 2;

            // Sub bar dimensions
            _subBarVisible = (activeTool != MarkupTool.None);
            bool showColors = (activeTool != MarkupTool.None && activeTool != MarkupTool.Mosaic);
            int sizeBtnW = Scale(26);
            int subBtnH = Scale(26);
            int subPadX = Scale(8);
            int subPadY = Scale(5);
            int swatchSize = Scale(22);
            int swatchGap = Scale(5);

            int subW = 0;
            int subH = 0;
            if (_subBarVisible)
            {
                subH = subBtnH + subPadY * 2;
                subW = subPadX * 2 + 3 * sizeBtnW + 2 * btnGap;
                if (showColors)
                {
                    subW += divGap + MarkupStyle.Palette.Length * swatchSize + (MarkupStyle.Palette.Length - 1) * swatchGap;
                }
            }

            int totalH = _subBarVisible ? (mainH + subGap + subH) : mainH;

            // Placement fallback chain:
            // 1. Below selectionRect, right-aligned to selectionRect.Right
            // 2. Above selectionRect, right-aligned to selectionRect.Right
            // 3. Docked inside bottom-right of selectionRect
            int mainX = selectionRect.Right - mainW;
            int mainY;
            _placedAbove = false;

            if (selectionRect.Bottom + gap + totalH <= monitorRect.Bottom - Scale(4))
            {
                mainY = selectionRect.Bottom + gap;
            }
            else if (selectionRect.Top - gap - totalH >= monitorRect.Top + Scale(4))
            {
                mainY = selectionRect.Top - gap - mainH;
                _placedAbove = true;
            }
            else
            {
                mainX = selectionRect.Right - mainW - gap;
                mainY = selectionRect.Bottom - totalH - gap;
            }

            // Clamp horizontally and vertically inside monitorRect
            int margin = Scale(4);
            if (mainX < monitorRect.Left + margin)
            {
                mainX = monitorRect.Left + margin;
            }
            if (mainX + mainW > monitorRect.Right - margin)
            {
                mainX = monitorRect.Right - mainW - margin;
            }

            if (_placedAbove && _subBarVisible)
            {
                if (mainY - subGap - subH < monitorRect.Top + margin)
                {
                    mainY = monitorRect.Top + margin + subGap + subH;
                }
            }
            else
            {
                if (mainY < monitorRect.Top + margin)
                {
                    mainY = monitorRect.Top + margin;
                }
                if (mainY + totalH > monitorRect.Bottom - margin)
                {
                    mainY = monitorRect.Bottom - totalH - margin;
                }
            }

            _mainBarBounds = new Rectangle(mainX, mainY, mainW, mainH);

            // Populate main bar buttons
            int x = mainX + padX;
            int y = mainY + padY;

            AddMainTool(MarkupTool.Arrow, "Arrow (A)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainTool(MarkupTool.Rect, "Rectangle (R)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainTool(MarkupTool.Pen, "Pen (P)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainTool(MarkupTool.Text, "Text (T)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainTool(MarkupTool.Mosaic, "Mosaic (B)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize;

            _mainDividers.Add(x + divGap / 2);
            x += divGap;

            AddMainAction(ToolbarHitKind.Undo, "Undo (Ctrl+Z)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainAction(ToolbarHitKind.Redo, "Redo (Ctrl+Y)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize;

            _mainDividers.Add(x + divGap / 2);
            x += divGap;

            AddMainAction(ToolbarHitKind.Cancel, "Cancel (Esc)", new Rectangle(x, y, btnSize, btnSize)); x += btnSize + btnGap;
            AddMainAction(ToolbarHitKind.Confirm, "Done (Enter)", new Rectangle(x, y, btnSize, btnSize));

            // Populate sub-bar
            if (_subBarVisible)
            {
                int subX = mainX;
                if (subX + subW > monitorRect.Right - margin)
                {
                    subX = monitorRect.Right - subW - margin;
                }
                int subY = _placedAbove ? (mainY - subGap - subH) : (mainY + mainH + subGap);
                _subBarBounds = new Rectangle(subX, subY, subW, subH);

                int sx = subX + subPadX;
                int sy = subY + subPadY;

                AddSubSize(StrokeSize.Small, "Small", new Rectangle(sx, sy, sizeBtnW, subBtnH)); sx += sizeBtnW + btnGap;
                AddSubSize(StrokeSize.Medium, "Medium", new Rectangle(sx, sy, sizeBtnW, subBtnH)); sx += sizeBtnW + btnGap;
                AddSubSize(StrokeSize.Large, "Large", new Rectangle(sx, sy, sizeBtnW, subBtnH)); sx += sizeBtnW;

                if (showColors)
                {
                    _subDividerX = sx + divGap / 2;
                    sx += divGap;
                    int swatchY = subY + (subH - swatchSize) / 2;
                    string[] colorNames = new string[] { "Red", "Amber", "Green", "Sky Blue", "White", "Dark" };
                    for (int i = 0; i < MarkupStyle.Palette.Length; i++)
                    {
                        string cname = i < colorNames.Length ? colorNames[i] : "Color";
                        ButtonSpec spec = new ButtonSpec();
                        spec.Kind = ToolbarHitKind.Color;
                        spec.Color = MarkupStyle.Palette[i];
                        spec.Tooltip = cname;
                        spec.Bounds = new Rectangle(sx, swatchY, swatchSize, swatchSize);
                        _subButtons.Add(spec);
                        sx += swatchSize + swatchGap;
                    }
                }
            }
            else
            {
                _subBarBounds = Rectangle.Empty;
            }
        }

        private void AddMainTool(MarkupTool tool, string tooltip, Rectangle bounds)
        {
            ButtonSpec spec = new ButtonSpec();
            spec.Kind = ToolbarHitKind.Tool;
            spec.Tool = tool;
            spec.Tooltip = tooltip;
            spec.Bounds = bounds;
            _mainButtons.Add(spec);
        }

        private void AddMainAction(ToolbarHitKind kind, string tooltip, Rectangle bounds)
        {
            ButtonSpec spec = new ButtonSpec();
            spec.Kind = kind;
            spec.Tooltip = tooltip;
            spec.Bounds = bounds;
            _mainButtons.Add(spec);
        }

        private void AddSubSize(StrokeSize size, string tooltip, Rectangle bounds)
        {
            ButtonSpec spec = new ButtonSpec();
            spec.Kind = ToolbarHitKind.Size;
            spec.Size = size;
            spec.Tooltip = tooltip;
            spec.Bounds = bounds;
            _subButtons.Add(spec);
        }

        public bool UpdateHover(Point pt, bool canUndo, bool canRedo)
        {
            ButtonSpec found = FindButtonAt(pt, canUndo, canRedo);
            if (!ReferenceEquals(found, _hoveredButton))
            {
                _hoveredButton = found;
                return true;
            }
            return false;
        }

        public void ClearHover()
        {
            _hoveredButton = null;
        }

        public ToolbarHit HitTest(Point pt, bool canUndo, bool canRedo)
        {
            ButtonSpec spec = FindButtonAt(pt, canUndo, canRedo);
            if (spec == null) return ToolbarHit.Empty;

            ToolbarHit hit = new ToolbarHit();
            hit.Kind = spec.Kind;
            hit.Tool = spec.Tool;
            hit.Size = spec.Size;
            hit.Color = spec.Color;
            hit.Tooltip = spec.Tooltip;
            hit.Bounds = spec.Bounds;
            return hit;
        }

        private ButtonSpec FindButtonAt(Point pt, bool canUndo, bool canRedo)
        {
            for (int i = 0; i < _mainButtons.Count; i++)
            {
                ButtonSpec b = _mainButtons[i];
                if (b.Bounds.Contains(pt))
                {
                    if (b.Kind == ToolbarHitKind.Undo && !canUndo) return null;
                    if (b.Kind == ToolbarHitKind.Redo && !canRedo) return null;
                    return b;
                }
            }
            if (_subBarVisible)
            {
                for (int i = 0; i < _subButtons.Count; i++)
                {
                    ButtonSpec b = _subButtons[i];
                    if (b.Bounds.Contains(pt))
                    {
                        return b;
                    }
                }
            }
            return null;
        }

        public void Paint(Graphics g, MarkupTool activeTool, Color activeColor, StrokeSize activeSize, bool canUndo, bool canRedo)
        {
            if (_mainBarBounds.IsEmpty) return;

            SmoothingMode prevSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int radius = Scale(6);

            // 1. Main bar background
            DrawPanel(g, _mainBarBounds, radius);

            // Dividers
            using (Pen divPen = new Pen(Color.FromArgb(140, 51, 65, 85), Math.Max(1f, _dpiScale)))
            {
                int dy1 = _mainBarBounds.Top + Scale(8);
                int dy2 = _mainBarBounds.Bottom - Scale(8);
                for (int i = 0; i < _mainDividers.Count; i++)
                {
                    g.DrawLine(divPen, _mainDividers[i], dy1, _mainDividers[i], dy2);
                }
            }

            // Main buttons
            for (int i = 0; i < _mainButtons.Count; i++)
            {
                ButtonSpec b = _mainButtons[i];
                bool isHovered = ReferenceEquals(b, _hoveredButton);
                bool isActive = (b.Kind == ToolbarHitKind.Tool && b.Tool == activeTool);
                bool isDisabled = (b.Kind == ToolbarHitKind.Undo && !canUndo) || (b.Kind == ToolbarHitKind.Redo && !canRedo);

                DrawMainButton(g, b, isActive, isHovered, isDisabled);
            }

            // 2. Sub bar
            if (_subBarVisible && !_subBarBounds.IsEmpty)
            {
                DrawPanel(g, _subBarBounds, radius);

                if (_subDividerX > 0)
                {
                    using (Pen divPen = new Pen(Color.FromArgb(140, 51, 65, 85), Math.Max(1f, _dpiScale)))
                    {
                        g.DrawLine(divPen, _subDividerX, _subBarBounds.Top + Scale(7), _subDividerX, _subBarBounds.Bottom - Scale(7));
                    }
                }

                for (int i = 0; i < _subButtons.Count; i++)
                {
                    ButtonSpec b = _subButtons[i];
                    bool isHovered = ReferenceEquals(b, _hoveredButton);
                    if (b.Kind == ToolbarHitKind.Size)
                    {
                        DrawSizeButton(g, b, b.Size == activeSize, isHovered);
                    }
                    else if (b.Kind == ToolbarHitKind.Color)
                    {
                        DrawColorSwatch(g, b, b.Color.ToArgb() == activeColor.ToArgb(), isHovered);
                    }
                }
            }

            // 3. Hover tooltip
            if (_hoveredButton != null && !string.IsNullOrEmpty(_hoveredButton.Tooltip))
            {
                DrawTooltip(g, _hoveredButton);
            }

            g.SmoothingMode = prevSmoothing;
        }

        private void DrawPanel(Graphics g, Rectangle rect, int radius)
        {
            using (GraphicsPath path = CreateRoundedRect(rect, radius))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 15, 23, 42)))
            using (Pen border = new Pen(Color.FromArgb(220, 51, 65, 85), Math.Max(1f, _dpiScale)))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
        }

        private void DrawMainButton(Graphics g, ButtonSpec b, bool isActive, bool isHovered, bool isDisabled)
        {
            int btnRadius = Scale(5);
            Color fgColor = Color.FromArgb(226, 232, 240); // Slate 200

            if (isDisabled)
            {
                fgColor = Color.FromArgb(90, 226, 232, 240);
            }
            else if (b.Kind == ToolbarHitKind.Confirm)
            {
                Color bgColor = isHovered ? Color.FromArgb(220, 34, 197, 94) : Color.FromArgb(55, 34, 197, 94);
                using (GraphicsPath p = CreateRoundedRect(b.Bounds, btnRadius))
                using (SolidBrush bg = new SolidBrush(bgColor))
                using (Pen border = new Pen(Color.FromArgb(180, 34, 197, 94), Math.Max(1f, _dpiScale)))
                {
                    g.FillPath(bg, p);
                    g.DrawPath(border, p);
                }
                fgColor = isHovered ? Color.White : Color.FromArgb(74, 222, 128);
            }
            else if (b.Kind == ToolbarHitKind.Cancel)
            {
                if (isHovered)
                {
                    using (GraphicsPath p = CreateRoundedRect(b.Bounds, btnRadius))
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 239, 68, 68)))
                    {
                        g.FillPath(bg, p);
                    }
                    fgColor = Color.White;
                }
                else
                {
                    fgColor = Color.FromArgb(203, 213, 225);
                }
            }
            else if (isActive)
            {
                using (GraphicsPath p = CreateRoundedRect(b.Bounds, btnRadius))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(64, 56, 189, 248)))
                using (Pen border = new Pen(Color.FromArgb(200, 56, 189, 248), Math.Max(1f, _dpiScale)))
                {
                    g.FillPath(bg, p);
                    g.DrawPath(border, p);
                }
                fgColor = Color.FromArgb(56, 189, 248);
            }
            else if (isHovered)
            {
                using (GraphicsPath p = CreateRoundedRect(b.Bounds, btnRadius))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
                {
                    g.FillPath(bg, p);
                }
                fgColor = Color.White;
            }

            DrawButtonIcon(g, b, fgColor);
        }

        private void DrawButtonIcon(Graphics g, ButtonSpec b, Color color)
        {
            Rectangle r = b.Bounds;
            float cx = r.Left + r.Width * 0.5f;
            float cy = r.Top + r.Height * 0.5f;
            float s = r.Width * 0.28f;
            float penW = Math.Max(1.6f, 1.8f * _dpiScale);

            using (Pen pen = new Pen(color, penW))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (b.Kind == ToolbarHitKind.Tool)
                {
                    switch (b.Tool)
                    {
                        case MarkupTool.Arrow:
                        {
                            float x1 = cx - s;
                            float y1 = cy + s;
                            float x2 = cx + s;
                            float y2 = cy - s;
                            g.DrawLine(pen, x1, y1, x2, y2);
                            g.DrawLine(pen, x2, y2, x2 - s * 0.9f, y2);
                            g.DrawLine(pen, x2, y2, x2, y2 + s * 0.9f);
                            break;
                        }
                        case MarkupTool.Rect:
                        {
                            g.DrawRectangle(pen, cx - s, cy - s * 0.8f, s * 2f, s * 1.6f);
                            break;
                        }
                        case MarkupTool.Pen:
                        {
                            // Smooth S-curve freehand stroke
                            PointF[] pts = new PointF[]
                            {
                                new PointF(cx - s, cy + s * 0.7f),
                                new PointF(cx - s * 0.35f, cy - s * 0.8f),
                                new PointF(cx + s * 0.35f, cy + s * 0.6f),
                                new PointF(cx + s, cy - s * 0.7f)
                            };
                            g.DrawCurve(pen, pts, 0.6f);
                            break;
                        }
                        case MarkupTool.Text:
                        {
                            using (Font font = new Font("Segoe UI", 12.5f * _dpiScale, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (StringFormat sf = new StringFormat())
                            {
                                sf.Alignment = StringAlignment.Center;
                                sf.LineAlignment = StringAlignment.Center;
                                g.DrawString("T", font, brush, new RectangleF(r.Left, r.Top + _dpiScale * 0.5f, r.Width, r.Height), sf);
                            }
                            break;
                        }
                        case MarkupTool.Mosaic:
                        {
                            float cell = (s * 2f) / 3f;
                            float startX = cx - s;
                            float startY = cy - s;
                            for (int row = 0; row < 3; row++)
                            {
                                for (int col = 0; col < 3; col++)
                                {
                                    if ((row + col) % 2 == 0)
                                    {
                                        g.FillRectangle(brush, startX + col * cell, startY + row * cell, cell - 0.5f, cell - 0.5f);
                                    }
                                    else
                                    {
                                        using (SolidBrush dim = new SolidBrush(Color.FromArgb(95, color)))
                                        {
                                            g.FillRectangle(dim, startX + col * cell, startY + row * cell, cell - 0.5f, cell - 0.5f);
                                        }
                                    }
                                }
                            }
                            break;
                        }
                    }
                }
                else if (b.Kind == ToolbarHitKind.Undo)
                {
                    // Curved arrow pointing left
                    float topY = cy - s * 0.45f;
                    float botY = cy + s * 0.65f;
                    float leftX = cx - s * 0.85f;
                    float rightX = cx + s * 0.75f;
                    g.DrawLine(pen, leftX, topY, cx + s * 0.2f, topY);
                    g.DrawArc(pen, cx - s * 0.25f, topY, s * 1.1f, botY - topY, -90, 180);
                    g.DrawLine(pen, leftX, topY, leftX + s * 0.55f, topY - s * 0.45f);
                    g.DrawLine(pen, leftX, topY, leftX + s * 0.55f, topY + s * 0.45f);
                }
                else if (b.Kind == ToolbarHitKind.Redo)
                {
                    // Curved arrow pointing right
                    float topY = cy - s * 0.45f;
                    float botY = cy + s * 0.65f;
                    float leftX = cx - s * 0.75f;
                    float rightX = cx + s * 0.85f;
                    g.DrawLine(pen, rightX, topY, cx - s * 0.2f, topY);
                    g.DrawArc(pen, cx - s * 0.85f, topY, s * 1.1f, botY - topY, 90, 180);
                    g.DrawLine(pen, rightX, topY, rightX - s * 0.55f, topY - s * 0.45f);
                    g.DrawLine(pen, rightX, topY, rightX - s * 0.55f, topY + s * 0.45f);
                }
                else if (b.Kind == ToolbarHitKind.Cancel)
                {
                    float d = s * 0.75f;
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                }
                else if (b.Kind == ToolbarHitKind.Confirm)
                {
                    PointF[] check = new PointF[]
                    {
                        new PointF(cx - s * 0.85f, cy + s * 0.05f),
                        new PointF(cx - s * 0.2f, cy + s * 0.7f),
                        new PointF(cx + s * 0.9f, cy - s * 0.65f)
                    };
                    g.DrawLines(pen, check);
                }
            }
        }

        private void DrawSizeButton(Graphics g, ButtonSpec b, bool isActive, bool isHovered)
        {
            int r = Scale(4);
            Color fg = Color.FromArgb(203, 213, 225);

            if (isActive)
            {
                using (GraphicsPath p = CreateRoundedRect(b.Bounds, r))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(64, 56, 189, 248)))
                using (Pen border = new Pen(Color.FromArgb(200, 56, 189, 248), Math.Max(1f, _dpiScale)))
                {
                    g.FillPath(bg, p);
                    g.DrawPath(border, p);
                }
                fg = Color.FromArgb(56, 189, 248);
            }
            else if (isHovered)
            {
                using (GraphicsPath p = CreateRoundedRect(b.Bounds, r))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
                {
                    g.FillPath(bg, p);
                }
                fg = Color.White;
            }

            string label = b.Size == StrokeSize.Small ? "S" : (b.Size == StrokeSize.Large ? "L" : "M");
            using (Font font = new Font("Segoe UI", 11f * _dpiScale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(fg))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(label, font, brush, b.Bounds, sf);
            }
        }

        private void DrawColorSwatch(Graphics g, ButtonSpec b, bool isActive, bool isHovered)
        {
            int inset = isActive ? Scale(3) : Scale(4);
            Rectangle dot = new Rectangle(
                b.Bounds.Left + inset,
                b.Bounds.Top + inset,
                Math.Max(6, b.Bounds.Width - inset * 2),
                Math.Max(6, b.Bounds.Height - inset * 2)
            );

            using (SolidBrush fill = new SolidBrush(b.Color))
            {
                g.FillEllipse(fill, dot);
            }

            // Subtle border for dark swatch so it remains visible against dark slate toolbar
            if (MarkupStyle.IsDarkColor(b.Color))
            {
                using (Pen edge = new Pen(Color.FromArgb(160, 148, 163, 184), Math.Max(1f, _dpiScale)))
                {
                    g.DrawEllipse(edge, dot);
                }
            }

            if (isActive)
            {
                Rectangle ring = new Rectangle(b.Bounds.Left + 1, b.Bounds.Top + 1, b.Bounds.Width - 2, b.Bounds.Height - 2);
                using (Pen ringPen = new Pen(Color.White, Math.Max(1.8f, 1.8f * _dpiScale)))
                {
                    g.DrawEllipse(ringPen, ring);
                }
            }
            else if (isHovered)
            {
                Rectangle ring = new Rectangle(b.Bounds.Left + 1, b.Bounds.Top + 1, b.Bounds.Width - 2, b.Bounds.Height - 2);
                using (Pen ringPen = new Pen(Color.FromArgb(160, 255, 255, 255), Math.Max(1.2f, 1.2f * _dpiScale)))
                {
                    g.DrawEllipse(ringPen, ring);
                }
            }
        }

        private void DrawTooltip(Graphics g, ButtonSpec b)
        {
            using (Font font = new Font("Segoe UI", 11f * _dpiScale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF textSize = g.MeasureString(b.Tooltip, font);
                int padX = Scale(7);
                int padY = Scale(4);
                int tipW = (int)Math.Ceiling(textSize.Width) + padX * 2;
                int tipH = (int)Math.Ceiling(textSize.Height) + padY * 2;
                int tipX = b.Bounds.Left + (b.Bounds.Width - tipW) / 2;

                // Place tooltip away from the sub-bar if possible
                int tipY;
                if (_placedAbove)
                {
                    tipY = _mainBarBounds.Bottom + Scale(6);
                }
                else
                {
                    tipY = _mainBarBounds.Top - tipH - Scale(6);
                    if (tipY < _monitorRect.Top + Scale(4))
                    {
                        tipY = (_subBarVisible ? _subBarBounds.Bottom : _mainBarBounds.Bottom) + Scale(6);
                    }
                }

                if (tipX < _monitorRect.Left + Scale(4)) tipX = _monitorRect.Left + Scale(4);
                if (tipX + tipW > _monitorRect.Right - Scale(4)) tipX = _monitorRect.Right - tipW - Scale(4);

                Rectangle tipRect = new Rectangle(tipX, tipY, tipW, tipH);
                using (GraphicsPath path = CreateRoundedRect(tipRect, Scale(4)))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(240, 15, 23, 42)))
                using (Pen border = new Pen(Color.FromArgb(200, 71, 85, 105), 1f))
                using (SolidBrush fg = new SolidBrush(Color.FromArgb(241, 245, 249)))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                    g.DrawString(b.Tooltip, font, fg, tipX + padX, tipY + padY);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;

            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private int Scale(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }
    }
}
