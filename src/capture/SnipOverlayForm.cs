using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenSnip
{
    public class SnipOverlayForm : Form
    {
        private enum OverlayState
        {
            Selecting,
            Editing
        }

        private enum ResizeHandle
        {
            None,
            NW,
            N,
            NE,
            E,
            SE,
            S,
            SW,
            W
        }

        private const int MinSelectionSize = 16;

        private readonly Bitmap _screenBmp;
        private readonly Rectangle _virtualBounds;
        private readonly Rectangle _primaryRelative;
        private readonly MarkupHistory _history = new MarkupHistory();
        private readonly MarkupToolbar _toolbar = new MarkupToolbar();

        private OverlayState _state = OverlayState.Selecting;
        private bool _isDraggingSelection = false;
        private Point _selStart;
        private Point _selCurrent;

        private MarkupTool _activeTool = MarkupTool.None;
        private Color _activeColor = MarkupStyle.DefaultColor;
        private StrokeSize _activeSize = MarkupStyle.DefaultSize;

        private ResizeHandle _activeHandle = ResizeHandle.None;
        private bool _isMovingSelection = false;
        private Point _moveOrigin;
        private Rectangle _rectAtDragStart;

        private bool _isDrawing = false;
        private Point _drawStart;
        private MarkupItem _activeDraft = null;

        private TextBox _textBox = null;
        private Point _textOrigin = Point.Empty;
        private float _textFontPixels = 20f;
        private float _currentDpiScale = 1.0f;

        public Rectangle SelectedRect { get; private set; }
        public bool Captured { get; private set; }

        public SnipOverlayForm(Bitmap screenBmp, Rectangle virtualBounds)
        {
            SelectedRect = Rectangle.Empty;
            Captured = false;
            _screenBmp = screenBmp;
            _virtualBounds = virtualBounds;

            Rectangle primary = Screen.PrimaryScreen.Bounds;
            _primaryRelative = new Rectangle(
                primary.Left - virtualBounds.Left,
                primary.Top - virtualBounds.Top,
                primary.Width,
                primary.Height
            );

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = virtualBounds;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.Cursor = Cursors.Cross;
            this.BackColor = Color.Black;
        }

        public Bitmap CreateExportBitmap()
        {
            return MarkupRenderer.RenderExport(_screenBmp, SelectedRect, _history.Items);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            this.Activate();
            this.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Suppress form-level shortcuts while the inline TextBox has focus
            if (_textBox != null && _textBox.Focused)
            {
                base.OnKeyDown(e);
                return;
            }

            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                HandleCancelAction();
                return;
            }

            if (_state != OverlayState.Editing)
            {
                return;
            }

            bool ctrl = (e.Modifiers & Keys.Control) != 0;
            bool shift = (e.Modifiers & Keys.Shift) != 0;
            bool alt = (e.Modifiers & Keys.Alt) != 0;

            if (ctrl && !alt)
            {
                if (e.KeyCode == Keys.Z)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (shift) PerformRedo();
                    else PerformUndo();
                    return;
                }
                if (e.KeyCode == Keys.Y && !shift)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    PerformRedo();
                    return;
                }
                if (e.KeyCode == Keys.C && !shift)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    ConfirmCapture();
                    return;
                }
            }

            if (!ctrl && !alt)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    ConfirmCapture();
                    return;
                }

                switch (e.KeyCode)
                {
                    case Keys.A:
                    case Keys.D1:
                        ToggleTool(MarkupTool.Arrow);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.R:
                    case Keys.D2:
                        ToggleTool(MarkupTool.Rect);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.P:
                    case Keys.D3:
                        ToggleTool(MarkupTool.Pen);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.T:
                    case Keys.D4:
                        ToggleTool(MarkupTool.Text);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        break;
                    case Keys.B:
                    case Keys.D5:
                        ToggleTool(MarkupTool.Mosaic);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        break;
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Right)
            {
                HandleCancelAction();
                return;
            }

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (_state == OverlayState.Selecting)
            {
                _isDraggingSelection = true;
                _selStart = e.Location;
                _selCurrent = e.Location;
                this.Invalidate();
                return;
            }

            // Editing state: if an inline TextBox is open, clicking anywhere outside commits it first
            if (_textBox != null)
            {
                CommitTextBox();
            }

            // 1. Check toolbar hit first
            if (_toolbar.Contains(e.Location))
            {
                ToolbarHit hit = _toolbar.HitTest(e.Location, _history.CanUndo, _history.CanRedo);
                HandleToolbarHit(hit);
                return;
            }

            // 2. Selection mode (resize handles, move, double-click confirm)
            if (_activeTool == MarkupTool.None)
            {
                ResizeHandle handle = HitTestResizeHandle(e.Location);
                if (handle != ResizeHandle.None)
                {
                    _activeHandle = handle;
                    _moveOrigin = e.Location;
                    _rectAtDragStart = SelectedRect;
                    return;
                }

                if (SelectedRect.Contains(e.Location))
                {
                    if (e.Clicks >= 2)
                    {
                        ConfirmCapture();
                        return;
                    }
                    _isMovingSelection = true;
                    _moveOrigin = e.Location;
                    _rectAtDragStart = SelectedRect;
                    return;
                }
                return;
            }

            // 3. Drawing mode: start inside SelectedRect
            if (!SelectedRect.Contains(e.Location))
            {
                return;
            }

            if (_activeTool == MarkupTool.Text)
            {
                OpenTextBox(e.Location);
                return;
            }

            StartDrawing(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_state == OverlayState.Selecting)
            {
                if (_isDraggingSelection)
                {
                    _selCurrent = e.Location;
                    this.Invalidate();
                }
                return;
            }

            // Active selection resize
            if (_activeHandle != ResizeHandle.None)
            {
                SelectedRect = ComputeResizedRect(_rectAtDragStart, _activeHandle, e.Location.X - _moveOrigin.X, e.Location.Y - _moveOrigin.Y);
                UpdateToolbarLayout();
                this.Invalidate();
                return;
            }

            // Active selection move
            if (_isMovingSelection)
            {
                int dx = e.Location.X - _moveOrigin.X;
                int dy = e.Location.Y - _moveOrigin.Y;
                int nx = Math.Max(0, Math.Min(_rectAtDragStart.X + dx, _screenBmp.Width - _rectAtDragStart.Width));
                int ny = Math.Max(0, Math.Min(_rectAtDragStart.Y + dy, _screenBmp.Height - _rectAtDragStart.Height));
                SelectedRect = new Rectangle(nx, ny, _rectAtDragStart.Width, _rectAtDragStart.Height);
                UpdateToolbarLayout();
                this.Invalidate();
                return;
            }

            // Active drawing stroke
            if (_isDrawing)
            {
                UpdateDrawing(e.Location);
                this.Invalidate();
                return;
            }

            // Hover & cursor feedback
            bool hoverChanged = _toolbar.UpdateHover(e.Location, _history.CanUndo, _history.CanRedo);
            UpdateCursorForPoint(e.Location);
            if (hoverChanged)
            {
                this.Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (_state == OverlayState.Selecting && _isDraggingSelection)
            {
                _isDraggingSelection = false;
                _selCurrent = e.Location;
                Rectangle rect = GetSelectingRectangle();
                if (rect.Width >= 5 && rect.Height >= 5)
                {
                    SelectedRect = rect;
                    _state = OverlayState.Editing;
                    _activeTool = MarkupTool.None;
                    UpdateToolbarLayout();
                    UpdateCursorForPoint(e.Location);
                }
                this.Invalidate();
                return;
            }

            if (_activeHandle != ResizeHandle.None)
            {
                _activeHandle = ResizeHandle.None;
                UpdateToolbarLayout();
                UpdateCursorForPoint(e.Location);
                this.Invalidate();
                return;
            }

            if (_isMovingSelection)
            {
                _isMovingSelection = false;
                UpdateToolbarLayout();
                UpdateCursorForPoint(e.Location);
                this.Invalidate();
                return;
            }

            if (_isDrawing)
            {
                FinishDrawing(e.Location);
                UpdateToolbarLayout();
                this.Invalidate();
            }
        }

        private void HandleCancelAction()
        {
            if (_state == OverlayState.Selecting)
            {
                CancelCapture();
                return;
            }

            // 1. Inline TextBox open -> discard draft, stay in Text tool
            if (_textBox != null)
            {
                CancelTextBox();
                return;
            }

            // 2. Active drawing stroke -> cancel current stroke
            if (_isDrawing)
            {
                _isDrawing = false;
                _activeDraft = null;
                this.Invalidate();
                return;
            }

            // 3. Active drawing tool -> return to Selection mode
            if (_activeTool != MarkupTool.None)
            {
                _activeTool = MarkupTool.None;
                UpdateToolbarLayout();
                UpdateCursorForPoint(this.PointToClient(Cursor.Position));
                this.Invalidate();
                return;
            }

            // 4. Selection mode -> cancel capture
            CancelCapture();
        }

        private void CancelCapture()
        {
            CancelTextBox();
            Captured = false;
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void ConfirmCapture()
        {
            if (_textBox != null)
            {
                CommitTextBox();
            }
            if (SelectedRect.Width < 5 || SelectedRect.Height < 5)
            {
                CancelCapture();
                return;
            }
            Captured = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void ToggleTool(MarkupTool tool)
        {
            if (_isDrawing)
            {
                _isDrawing = false;
                _activeDraft = null;
            }
            if (_textBox != null)
            {
                CommitTextBox();
            }

            _activeTool = (_activeTool == tool) ? MarkupTool.None : tool;
            UpdateToolbarLayout();
            UpdateCursorForPoint(this.PointToClient(Cursor.Position));
            this.Invalidate();
        }

        private void PerformUndo()
        {
            if (_history.Undo())
            {
                UpdateToolbarLayout();
                this.Invalidate();
            }
        }

        private void PerformRedo()
        {
            if (_history.Redo())
            {
                UpdateToolbarLayout();
                this.Invalidate();
            }
        }

        private void HandleToolbarHit(ToolbarHit hit)
        {
            if (hit == null || hit.Kind == ToolbarHitKind.None) return;

            switch (hit.Kind)
            {
                case ToolbarHitKind.Tool:
                    ToggleTool(hit.Tool);
                    break;
                case ToolbarHitKind.Size:
                    _activeSize = hit.Size;
                    this.Invalidate();
                    break;
                case ToolbarHitKind.Color:
                    _activeColor = hit.Color;
                    this.Invalidate();
                    break;
                case ToolbarHitKind.Undo:
                    PerformUndo();
                    break;
                case ToolbarHitKind.Redo:
                    PerformRedo();
                    break;
                case ToolbarHitKind.Cancel:
                    CancelCapture();
                    break;
                case ToolbarHitKind.Confirm:
                    ConfirmCapture();
                    break;
            }
        }

        private void StartDrawing(Point pt)
        {
            _isDrawing = true;
            _drawStart = pt;

            switch (_activeTool)
            {
                case MarkupTool.Arrow:
                {
                    ArrowItem arrow = new ArrowItem();
                    arrow.Start = pt;
                    arrow.End = pt;
                    arrow.Color = _activeColor;
                    arrow.Size = _activeSize;
                    _activeDraft = arrow;
                    break;
                }
                case MarkupTool.Rect:
                {
                    RectItem rect = new RectItem();
                    rect.Bounds = new Rectangle(pt.X, pt.Y, 0, 0);
                    rect.Color = _activeColor;
                    rect.Size = _activeSize;
                    _activeDraft = rect;
                    break;
                }
                case MarkupTool.Pen:
                {
                    PenItem pen = new PenItem();
                    pen.Color = _activeColor;
                    pen.Size = _activeSize;
                    pen.Points.Add(pt);
                    _activeDraft = pen;
                    break;
                }
                case MarkupTool.Mosaic:
                {
                    MosaicItem mosaic = new MosaicItem();
                    mosaic.Bounds = new Rectangle(pt.X, pt.Y, 0, 0);
                    mosaic.Size = _activeSize;
                    _activeDraft = mosaic;
                    break;
                }
            }
            this.Invalidate();
        }

        private void UpdateDrawing(Point pt)
        {
            bool shift = (Control.ModifierKeys & Keys.Shift) != 0;

            ArrowItem arrow = _activeDraft as ArrowItem;
            if (arrow != null)
            {
                arrow.End = shift ? SnapAngle45(_drawStart, pt) : pt;
                return;
            }

            RectItem rect = _activeDraft as RectItem;
            if (rect != null)
            {
                rect.Bounds = MakeDragRect(_drawStart, pt, shift);
                return;
            }

            PenItem pen = _activeDraft as PenItem;
            if (pen != null)
            {
                if (pen.Points.Count == 0)
                {
                    pen.Points.Add(pt);
                }
                else
                {
                    Point last = pen.Points[pen.Points.Count - 1];
                    int dx = pt.X - last.X;
                    int dy = pt.Y - last.Y;
                    if (dx * dx + dy * dy >= 4)
                    {
                        pen.Points.Add(pt);
                    }
                }
                return;
            }

            MosaicItem mosaic = _activeDraft as MosaicItem;
            if (mosaic != null)
            {
                mosaic.Bounds = MakeDragRect(_drawStart, pt, false);
            }
        }

        private void FinishDrawing(Point pt)
        {
            UpdateDrawing(pt);
            _isDrawing = false;

            MarkupItem item = _activeDraft;
            _activeDraft = null;
            if (item == null) return;

            ArrowItem arrow = item as ArrowItem;
            if (arrow != null)
            {
                double dx = arrow.End.X - arrow.Start.X;
                double dy = arrow.End.Y - arrow.Start.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < 3.0) return;
                _history.Push(arrow);
                return;
            }

            RectItem rect = item as RectItem;
            if (rect != null)
            {
                if (rect.Bounds.Width < 3 || rect.Bounds.Height < 3) return;
                _history.Push(rect);
                return;
            }

            MosaicItem mosaic = item as MosaicItem;
            if (mosaic != null)
            {
                if (mosaic.Bounds.Width < 3 || mosaic.Bounds.Height < 3) return;
                _history.Push(mosaic);
                return;
            }

            PenItem pen = item as PenItem;
            if (pen != null && pen.Points.Count > 0)
            {
                _history.Push(pen);
            }
        }

        private void OpenTextBox(Point clickPt)
        {
            CancelTextBox();

            _textFontPixels = MarkupStyle.GetTextFontPixels(_activeSize, _currentDpiScale);
            int maxW = Math.Max(40, SelectedRect.Right - clickPt.X - 4);
            int maxH = Math.Max(24, SelectedRect.Bottom - clickPt.Y - 4);
            int initX = Math.Min(clickPt.X, SelectedRect.Right - Math.Min(maxW, 44));
            int initY = Math.Min(clickPt.Y, SelectedRect.Bottom - Math.Min(maxH, (int)Math.Ceiling(_textFontPixels * 1.4f)));
            if (initX < SelectedRect.Left + 2) initX = SelectedRect.Left + 2;
            if (initY < SelectedRect.Top + 2) initY = SelectedRect.Top + 2;

            _textOrigin = new Point(initX, initY);

            TextBox tb = new TextBox();
            tb.BorderStyle = BorderStyle.None;
            tb.Multiline = true;
            tb.AcceptsReturn = true;
            tb.WordWrap = false;
            tb.Font = new Font("Segoe UI", _textFontPixels, FontStyle.Bold, GraphicsUnit.Pixel);
            tb.ForeColor = _activeColor;
            tb.BackColor = MarkupStyle.IsDarkColor(_activeColor)
                ? Color.FromArgb(241, 245, 249)
                : Color.FromArgb(15, 23, 42);
            tb.ContextMenu = new ContextMenu(); // Suppress default WinForms context menu
            tb.Location = _textOrigin;

            int minW = Math.Min(Math.Max(60, (int)Math.Ceiling(_textFontPixels * 2.5f)), Math.Max(30, SelectedRect.Right - _textOrigin.X - 4));
            int minH = Math.Min(Math.Max(24, (int)Math.Ceiling(_textFontPixels * 1.4f)), Math.Max(20, SelectedRect.Bottom - _textOrigin.Y - 4));
            tb.Size = new Size(minW, minH);

            tb.TextChanged += delegate(object sender, EventArgs args)
            {
                ResizeTextBoxToFit();
                this.Invalidate();
            };

            tb.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Escape)
                {
                    args.Handled = true;
                    args.SuppressKeyPress = true;
                    CancelTextBox();
                }
                else if (args.KeyCode == Keys.Enter && (args.Modifiers & Keys.Shift) == 0)
                {
                    args.Handled = true;
                    args.SuppressKeyPress = true;
                    CommitTextBox();
                }
            };

            tb.MouseDown += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Right)
                {
                    CancelTextBox();
                }
            };

            _textBox = tb;
            this.Controls.Add(tb);
            tb.Focus();
            this.Invalidate();
        }

        private void ResizeTextBoxToFit()
        {
            if (_textBox == null) return;

            int maxW = Math.Max(40, SelectedRect.Right - _textOrigin.X - 4);
            int maxH = Math.Max(24, SelectedRect.Bottom - _textOrigin.Y - 4);
            int minW = Math.Min(Math.Max(60, (int)Math.Ceiling(_textFontPixels * 2.5f)), maxW);
            int minH = Math.Min(Math.Max(24, (int)Math.Ceiling(_textFontPixels * 1.4f)), maxH);

            string content = string.IsNullOrEmpty(_textBox.Text) ? "M" : _textBox.Text + " ";
            Size measured = TextRenderer.MeasureText(content, _textBox.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int targetW = Math.Max(minW, Math.Min(maxW, measured.Width + 16));
            int targetH = Math.Max(minH, Math.Min(maxH, measured.Height + 8));

            _textBox.Size = new Size(targetW, targetH);
        }

        private void CommitTextBox()
        {
            if (_textBox == null) return;

            string text = (_textBox.Text ?? "").Replace("\r\n", "\n");
            TextBox tb = _textBox;
            _textBox = null;

            this.Controls.Remove(tb);
            if (tb.Font != null) tb.Font.Dispose();
            tb.Dispose();
            this.Focus();

            if (!string.IsNullOrEmpty(text.Trim()))
            {
                TextItem item = new TextItem();
                item.Origin = _textOrigin;
                item.Text = text;
                item.Color = _activeColor;
                item.Size = _activeSize;
                item.FontPixels = _textFontPixels;
                _history.Push(item);
                UpdateToolbarLayout();
            }

            this.Invalidate();
        }

        private void CancelTextBox()
        {
            if (_textBox == null) return;

            TextBox tb = _textBox;
            _textBox = null;

            this.Controls.Remove(tb);
            if (tb.Font != null) tb.Font.Dispose();
            tb.Dispose();
            this.Focus();
            this.Invalidate();
        }

        private void UpdateToolbarLayout()
        {
            if (_state != OverlayState.Editing || SelectedRect.IsEmpty) return;

            // Convert bottom-right of SelectedRect from form-local to screen coordinates
            Point screenAnchor = new Point(
                SelectedRect.Right + _virtualBounds.Left,
                SelectedRect.Bottom + _virtualBounds.Top
            );
            Screen screen = Screen.FromPoint(screenAnchor);
            Rectangle monBounds = screen.Bounds;
            Rectangle monLocal = new Rectangle(
                monBounds.Left - _virtualBounds.Left,
                monBounds.Top - _virtualBounds.Top,
                monBounds.Width,
                monBounds.Height
            );

            _currentDpiScale = NativeMethods.GetDpiScaleForPoint(screenAnchor);
            _toolbar.UpdateLayout(SelectedRect, monLocal, _currentDpiScale, _activeTool, _history.CanUndo, _history.CanRedo);
        }

        private void UpdateCursorForPoint(Point pt)
        {
            if (_state == OverlayState.Selecting)
            {
                this.Cursor = Cursors.Cross;
                return;
            }

            if (_toolbar.Contains(pt))
            {
                this.Cursor = Cursors.Default;
                return;
            }

            if (_activeTool == MarkupTool.None)
            {
                ResizeHandle handle = HitTestResizeHandle(pt);
                switch (handle)
                {
                    case ResizeHandle.NW:
                    case ResizeHandle.SE:
                        this.Cursor = Cursors.SizeNWSE;
                        return;
                    case ResizeHandle.NE:
                    case ResizeHandle.SW:
                        this.Cursor = Cursors.SizeNESW;
                        return;
                    case ResizeHandle.N:
                    case ResizeHandle.S:
                        this.Cursor = Cursors.SizeNS;
                        return;
                    case ResizeHandle.E:
                    case ResizeHandle.W:
                        this.Cursor = Cursors.SizeWE;
                        return;
                }

                this.Cursor = SelectedRect.Contains(pt) ? Cursors.SizeAll : Cursors.Default;
                return;
            }

            if (SelectedRect.Contains(pt))
            {
                this.Cursor = (_activeTool == MarkupTool.Text) ? Cursors.IBeam : Cursors.Cross;
            }
            else
            {
                this.Cursor = Cursors.Default;
            }
        }

        private Rectangle GetSelectingRectangle()
        {
            return ClampToScreen(MakeDragRect(_selStart, _selCurrent, false));
        }

        private Rectangle ClampToScreen(Rectangle r)
        {
            int x = Math.Max(0, Math.Min(r.X, _screenBmp.Width - 1));
            int y = Math.Max(0, Math.Min(r.Y, _screenBmp.Height - 1));
            int w = Math.Min(r.Width, _screenBmp.Width - x);
            int h = Math.Min(r.Height, _screenBmp.Height - y);
            return new Rectangle(x, y, Math.Max(0, w), Math.Max(0, h));
        }

        private static Rectangle MakeDragRect(Point start, Point end, bool constrainSquare)
        {
            int dx = end.X - start.X;
            int dy = end.Y - start.Y;
            if (constrainSquare)
            {
                int side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                dx = (dx >= 0) ? side : -side;
                dy = (dy >= 0) ? side : -side;
            }
            int x = dx >= 0 ? start.X : start.X + dx;
            int y = dy >= 0 ? start.Y : start.Y + dy;
            return new Rectangle(x, y, Math.Abs(dx), Math.Abs(dy));
        }

        private static Point SnapAngle45(Point start, Point end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1.0) return end;

            double angle = Math.Atan2(dy, dx);
            double step = Math.PI / 4.0;
            double snapped = Math.Round(angle / step) * step;
            return new Point(
                start.X + (int)Math.Round(Math.Cos(snapped) * dist),
                start.Y + (int)Math.Round(Math.Sin(snapped) * dist)
            );
        }

        private Rectangle ComputeResizedRect(Rectangle orig, ResizeHandle handle, int dx, int dy)
        {
            int left = orig.Left;
            int top = orig.Top;
            int right = orig.Right;
            int bottom = orig.Bottom;

            if (handle == ResizeHandle.NW || handle == ResizeHandle.W || handle == ResizeHandle.SW)
            {
                left = Math.Max(0, Math.Min(orig.Left + dx, right - MinSelectionSize));
            }
            if (handle == ResizeHandle.NE || handle == ResizeHandle.E || handle == ResizeHandle.SE)
            {
                right = Math.Min(_screenBmp.Width, Math.Max(orig.Right + dx, left + MinSelectionSize));
            }
            if (handle == ResizeHandle.NW || handle == ResizeHandle.N || handle == ResizeHandle.NE)
            {
                top = Math.Max(0, Math.Min(orig.Top + dy, bottom - MinSelectionSize));
            }
            if (handle == ResizeHandle.SW || handle == ResizeHandle.S || handle == ResizeHandle.SE)
            {
                bottom = Math.Min(_screenBmp.Height, Math.Max(orig.Bottom + dy, top + MinSelectionSize));
            }

            return new Rectangle(left, top, right - left, bottom - top);
        }

        private Point GetHandleCenter(ResizeHandle handle)
        {
            Rectangle r = SelectedRect;
            int midX = r.Left + r.Width / 2;
            int midY = r.Top + r.Height / 2;
            switch (handle)
            {
                case ResizeHandle.NW: return new Point(r.Left, r.Top);
                case ResizeHandle.N: return new Point(midX, r.Top);
                case ResizeHandle.NE: return new Point(r.Right, r.Top);
                case ResizeHandle.E: return new Point(r.Right, midY);
                case ResizeHandle.SE: return new Point(r.Right, r.Bottom);
                case ResizeHandle.S: return new Point(midX, r.Bottom);
                case ResizeHandle.SW: return new Point(r.Left, r.Bottom);
                case ResizeHandle.W: return new Point(r.Left, midY);
                default: return Point.Empty;
            }
        }

        private ResizeHandle HitTestResizeHandle(Point pt)
        {
            int hitRadius = (int)Math.Round(7 * _currentDpiScale);
            ResizeHandle[] handles = new ResizeHandle[]
            {
                ResizeHandle.NW, ResizeHandle.NE, ResizeHandle.SE, ResizeHandle.SW,
                ResizeHandle.N, ResizeHandle.E, ResizeHandle.S, ResizeHandle.W
            };

            for (int i = 0; i < handles.Length; i++)
            {
                Point c = GetHandleCenter(handles[i]);
                if (Math.Abs(pt.X - c.X) <= hitRadius && Math.Abs(pt.Y - c.Y) <= hitRadius)
                {
                    return handles[i];
                }
            }
            return ResizeHandle.None;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1. Frozen desktop
            g.DrawImageUnscaled(_screenBmp, 0, 0);

            // 2. Dim overlay
            using (SolidBrush dimBrush = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            {
                g.FillRectangle(dimBrush, 0, 0, this.Width, this.Height);
            }

            if (_state == OverlayState.Selecting)
            {
                if (_isDraggingSelection)
                {
                    Rectangle sel = GetSelectingRectangle();
                    if (sel.Width > 0 && sel.Height > 0)
                    {
                        g.DrawImage(_screenBmp, sel, sel, GraphicsUnit.Pixel);
                        DrawSelectionBorderAndBadge(g, sel);
                    }
                }
                else
                {
                    DrawInitialHint(g);
                }
                return;
            }

            // Editing state
            Rectangle activeSel = SelectedRect;
            if (activeSel.Width > 0 && activeSel.Height > 0)
            {
                // Reveal un-dimmed region
                g.DrawImage(_screenBmp, activeSel, activeSel, GraphicsUnit.Pixel);

                // Render annotations clipped to SelectedRect
                GraphicsState saved = g.Save();
                g.SetClip(activeSel);
                MarkupRenderer.RenderItems(g, _screenBmp, _history.Items, _activeDraft);
                g.Restore(saved);

                // Selection border + size badge
                DrawSelectionBorderAndBadge(g, activeSel);

                // 8 resize handles in Selection mode
                if (_activeTool == MarkupTool.None)
                {
                    DrawResizeHandles(g);
                }
            }

            // Subtle border around active inline TextBox
            if (_textBox != null)
            {
                Rectangle tbRect = new Rectangle(
                    _textBox.Left - 1,
                    _textBox.Top - 1,
                    _textBox.Width + 2,
                    _textBox.Height + 2
                );
                using (Pen tbPen = new Pen(Color.FromArgb(220, 56, 189, 248), 1.5f))
                {
                    g.DrawRectangle(tbPen, tbRect);
                }
            }

            // Floating toolbar (never captured in export)
            _toolbar.Paint(g, _activeTool, _activeColor, _activeSize, _history.CanUndo, _history.CanRedo);
        }

        private void DrawSelectionBorderAndBadge(Graphics g, Rectangle sel)
        {
            using (Pen borderPen = new Pen(Color.FromArgb(56, 189, 248), 2f))
            {
                g.DrawRectangle(borderPen, sel);
            }

            string label = string.Format("{0} x {1}", sel.Width, sel.Height);
            using (Font font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            {
                SizeF textSize = g.MeasureString(label, font);
                int padX = 8;
                int padY = 4;
                int badgeW = (int)Math.Ceiling(textSize.Width) + padX * 2;
                int badgeH = (int)Math.Ceiling(textSize.Height) + padY * 2;
                int badgeX = sel.X;
                int badgeY = sel.Y - badgeH - 6;
                if (badgeY < 4)
                {
                    badgeY = sel.Y + 6;
                }
                if (badgeX + badgeW > this.Width - 4)
                {
                    badgeX = this.Width - badgeW - 4;
                }

                Rectangle badgeRect = new Rectangle(badgeX, badgeY, badgeW, badgeH);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 15, 23, 42)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillRectangle(bg, badgeRect);
                    g.DrawString(label, font, fg, badgeX + padX, badgeY + padY);
                }
            }
        }

        private void DrawResizeHandles(Graphics g)
        {
            int size = Math.Max(6, (int)Math.Round(8 * _currentDpiScale));
            int half = size / 2;
            ResizeHandle[] handles = new ResizeHandle[]
            {
                ResizeHandle.NW, ResizeHandle.N, ResizeHandle.NE, ResizeHandle.E,
                ResizeHandle.SE, ResizeHandle.S, ResizeHandle.SW, ResizeHandle.W
            };

            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen border = new Pen(Color.FromArgb(56, 189, 248), Math.Max(1.5f, 1.5f * _currentDpiScale)))
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    Point c = GetHandleCenter(handles[i]);
                    Rectangle hr = new Rectangle(c.X - half, c.Y - half, size, size);
                    g.FillRectangle(fill, hr);
                    g.DrawRectangle(border, hr);
                }
            }
        }

        private void DrawInitialHint(Graphics g)
        {
            string hint = "Drag to select region  |  Esc or right-click to cancel";
            using (Font font = new Font("Segoe UI", 11f, FontStyle.Regular))
            {
                SizeF textSize = g.MeasureString(hint, font);
                int padX = 18;
                int padY = 10;
                int boxW = (int)Math.Ceiling(textSize.Width) + padX * 2;
                int boxH = (int)Math.Ceiling(textSize.Height) + padY * 2;
                int boxX = _primaryRelative.Left + (_primaryRelative.Width - boxW) / 2;
                int boxY = _primaryRelative.Top + 28;

                Rectangle boxRect = new Rectangle(boxX, boxY, boxW, boxH);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42)))
                using (Pen border = new Pen(Color.FromArgb(140, 56, 189, 248), 1.5f))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillRectangle(bg, boxRect);
                    g.DrawRectangle(border, boxRect);
                    g.DrawString(hint, font, fg, boxX + padX, boxY + padY);
                }
            }
        }
    }
}
