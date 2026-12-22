using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ScreenSnip.Capture.Models;
using ScreenSnip.Capture.Rendering;
using ScreenSnip.Core;
using DrawingColor = System.Drawing.Color;
using DrawingPoint = System.Drawing.Point;
using Screen = System.Windows.Forms.Screen;
using WpfColor = System.Windows.Media.Color;
using WpfCursors = System.Windows.Input.Cursors;
using WpfKey = System.Windows.Input.Key;
using WpfPoint = System.Windows.Point;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace ScreenSnip.Capture.Windows;

public partial class SnipOverlayWindow : Window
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
    private const int MaxSnapAreas = 10;

    private readonly Bitmap _screenBmp;
    private readonly Rectangle _virtualBounds;
    private readonly Rectangle _primaryRelative;
    private readonly List<SnapArea> _areas = [];

    private OverlayState _state = OverlayState.Selecting;
    private int _activeAreaIndex = -1;
    private bool _isDraggingSelection;
    private bool _selectionDragged;
    private DrawingPoint _selStart;
    private DrawingPoint _selCurrent;

    private MarkupTool _activeTool = MarkupTool.None;
    private DrawingColor _activeColor = MarkupStyle.DefaultColor;
    private StrokeSize _activeSize = MarkupStyle.DefaultSize;

    private ResizeHandle _activeHandle = ResizeHandle.None;
    private bool _isMovingSelection;
    private DrawingPoint _moveOrigin;
    private Rectangle _rectAtDragStart;

    private bool _isDrawing;
    private DrawingPoint _drawStart;
    private MarkupItem? _activeDraft;

    private WpfTextBox? _textBox;
    private DrawingPoint _textOrigin;
    private float _textFontPixels = 20f;
    private bool _isNoteOpen;
    private bool _hoverDeleteButton;

    private SnapArea? ActiveArea => _activeAreaIndex >= 0 && _activeAreaIndex < _areas.Count ? _areas[_activeAreaIndex] : null;

    public IReadOnlyList<SnapArea> CapturedAreas => _areas.AsReadOnly();
    public bool Captured { get; private set; }

    public SnipOverlayWindow(Bitmap screenBmp, Rectangle virtualBounds)
    {
        InitializeComponent();

        _screenBmp = screenBmp;
        _virtualBounds = virtualBounds;

        Rectangle primary = Screen.PrimaryScreen?.Bounds ?? virtualBounds;
        _primaryRelative = new Rectangle(
            primary.Left - virtualBounds.Left,
            primary.Top - virtualBounds.Top,
            primary.Width,
            primary.Height);

        FrozenScreenImage.Source = MarkupRenderer.CreateBitmapSource(_screenBmp);

        OverlayRenderer.ScreenBitmap = _screenBmp;
        OverlayRenderer.PrimaryRelative = _primaryRelative;

        Toolbar.ToolToggled += ToggleTool;
        Toolbar.SizeSelected += size =>
        {
            _activeSize = size;
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        };
        Toolbar.ColorSelected += color =>
        {
            _activeColor = color;
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        };
        Toolbar.UndoClicked += PerformUndo;
        Toolbar.RedoClicked += PerformRedo;
        Toolbar.NoteToggled += ToggleNoteBar;
        Toolbar.NoteConfirmRequested += ConfirmCapture;
        Toolbar.NoteEscapeRequested += CollapseNoteBar;
        Toolbar.NoteTextChanged += () =>
        {
            if (ActiveArea != null)
            {
                ActiveArea.NoteText = Toolbar.NoteText;
            }
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        };
        Toolbar.CancelClicked += CancelCapture;
        Toolbar.ConfirmClicked += ConfirmCapture;

        Loaded += (_, _) =>
        {
            Activate();
            Focus();
            RedrawOverlay();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Position directly in physical pixels so mixed-DPI multi-monitor setups align 1:1
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                hwnd,
                NativeMethods.HWND_TOPMOST,
                _virtualBounds.Left,
                _virtualBounds.Top,
                _virtualBounds.Width,
                _virtualBounds.Height,
                NativeMethods.SWP_SHOWWINDOW);
        }
    }

    public Bitmap CreateExportBitmap(SnapArea area)
    {
        return MarkupRenderer.RenderExport(_screenBmp, area.Bounds, area.History.Items, area.NoteTag, area.DpiScale);
    }

    private double ToDipX => RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth / _screenBmp.Width : 1.0;
    private double ToDipY => RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight / _screenBmp.Height : 1.0;

    private DrawingPoint ToPhysical(WpfPoint dipPt)
    {
        double sx = RootGrid.ActualWidth > 0 ? _screenBmp.Width / RootGrid.ActualWidth : 1.0;
        double sy = RootGrid.ActualHeight > 0 ? _screenBmp.Height / RootGrid.ActualHeight : 1.0;
        int x = Math.Clamp((int)Math.Round(dipPt.X * sx), 0, _screenBmp.Width - 1);
        int y = Math.Clamp((int)Math.Round(dipPt.Y * sy), 0, _screenBmp.Height - 1);
        return new DrawingPoint(x, y);
    }

    private float ComputeDpiScaleForRect(Rectangle rect)
    {
        var anchor = new DrawingPoint(
            Math.Max(rect.Left, rect.Right - 1) + _virtualBounds.Left,
            Math.Max(rect.Top, rect.Bottom - 1) + _virtualBounds.Top);
        return NativeMethods.GetDpiScaleForPoint(anchor.X, anchor.Y);
    }

    private void RedrawOverlay()
    {
        OverlayRenderer.IsEditing = _state == OverlayState.Editing;
        OverlayRenderer.IsDraggingSelection = _isDraggingSelection;
        OverlayRenderer.DraggingSelection = _isDraggingSelection ? GetSelectingRectangle() : Rectangle.Empty;
        OverlayRenderer.Areas = _areas;
        OverlayRenderer.ActiveAreaIndex = _activeAreaIndex;
        OverlayRenderer.ShowResizeHandles = _activeTool == MarkupTool.None && !_isDraggingSelection;
        OverlayRenderer.ActiveDraft = _activeDraft;
        OverlayRenderer.HoverDeleteButton = _hoverDeleteButton;
        OverlayRenderer.InvalidateVisual();
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Let the inline TextBox or chat note TextBox handle its own keys
        if ((_textBox != null && _textBox.IsKeyboardFocused) || Toolbar.IsNoteFocused)
        {
            return;
        }

        if (e.Key == WpfKey.Escape)
        {
            e.Handled = true;
            HandleCancelAction();
            return;
        }

        if (_state != OverlayState.Editing || ActiveArea == null) return;

        ModifierKeys mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0;
        bool shift = (mods & ModifierKeys.Shift) != 0;
        bool alt = (mods & ModifierKeys.Alt) != 0;

        if (ctrl && !alt)
        {
            if (e.Key == WpfKey.Z)
            {
                e.Handled = true;
                if (shift) PerformRedo();
                else PerformUndo();
                return;
            }
            if (e.Key == WpfKey.Y && !shift)
            {
                e.Handled = true;
                PerformRedo();
                return;
            }
            if (e.Key == WpfKey.C && !shift)
            {
                e.Handled = true;
                ConfirmCapture();
                return;
            }
        }

        if (!ctrl && !alt)
        {
            if (e.Key == WpfKey.Enter)
            {
                e.Handled = true;
                ConfirmCapture();
                return;
            }

            if (e.Key is WpfKey.Delete or WpfKey.Back)
            {
                e.Handled = true;
                DeleteActiveArea();
                return;
            }

            switch (e.Key)
            {
                case WpfKey.A:
                case WpfKey.D1:
                    ToggleTool(MarkupTool.Arrow);
                    e.Handled = true;
                    break;
                case WpfKey.R:
                case WpfKey.D2:
                    ToggleTool(MarkupTool.Rect);
                    e.Handled = true;
                    break;
                case WpfKey.P:
                case WpfKey.D3:
                    ToggleTool(MarkupTool.Pen);
                    e.Handled = true;
                    break;
                case WpfKey.T:
                case WpfKey.D4:
                    ToggleTool(MarkupTool.Text);
                    e.Handled = true;
                    break;
                case WpfKey.B:
                case WpfKey.D5:
                    ToggleTool(MarkupTool.Mosaic);
                    e.Handled = true;
                    break;
                case WpfKey.N:
                    ToggleNoteBar();
                    e.Handled = true;
                    break;
            }
        }
    }

    private void OnCanvasMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        HandleCancelAction();
    }

    private void OnCanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        WpfPoint dipPt = e.GetPosition(RootGrid);
        DrawingPoint pt = ToPhysical(dipPt);

        if (_state == OverlayState.Selecting)
        {
            _isDraggingSelection = true;
            _selectionDragged = false;
            _selStart = pt;
            _selCurrent = pt;
            RootGrid.CaptureMouse();
            RedrawOverlay();
            return;
        }

        // Editing state: if an inline TextBox is open, clicking anywhere outside commits it first
        if (_textBox != null)
        {
            CommitTextBox();
        }

        // Unfocus the chat note input when clicking on the canvas so tool shortcuts resume
        if (Toolbar.IsNoteFocused)
        {
            Keyboard.ClearFocus();
            Focus();
        }

        // Check active area's inline delete button first
        if (!OverlayRenderer.ActiveDeleteButtonRectDip.IsEmpty &&
            OverlayRenderer.ActiveDeleteButtonRectDip.Contains(dipPt))
        {
            DeleteActiveArea();
            return;
        }

        // Selection mode (resize handles, move/select, double-click confirm for single area, drag empty space for new area)
        if (_activeTool == MarkupTool.None)
        {
            if (ActiveArea != null)
            {
                ResizeHandle handle = HitTestResizeHandle(pt, ActiveArea);
                if (handle != ResizeHandle.None)
                {
                    _activeHandle = handle;
                    _moveOrigin = pt;
                    _rectAtDragStart = ActiveArea.Bounds;
                    RootGrid.CaptureMouse();
                    return;
                }
            }

            int hitIndex = HitTestAreaIndex(pt);
            if (hitIndex >= 0)
            {
                bool wasAlreadyActive = hitIndex == _activeAreaIndex;
                if (!wasAlreadyActive)
                {
                    SelectArea(hitIndex);
                }

                if (wasAlreadyActive && e.ClickCount >= 2 && _areas.Count == 1)
                {
                    ConfirmCapture();
                    return;
                }

                _isMovingSelection = true;
                _moveOrigin = pt;
                _rectAtDragStart = ActiveArea!.Bounds;
                RootGrid.CaptureMouse();
                return;
            }

            // Dragging on dimmed empty space creates a new snap area (up to MaxSnapAreas)
            if (_areas.Count < MaxSnapAreas)
            {
                _isDraggingSelection = true;
                _selectionDragged = false;
                _selStart = pt;
                _selCurrent = pt;
                RootGrid.CaptureMouse();
                RedrawOverlay();
            }
            return;
        }

        // Drawing mode: allow starting inside any area (auto-activates that area)
        int drawAreaIndex = HitTestAreaIndex(pt);
        if (drawAreaIndex < 0) return;

        if (drawAreaIndex != _activeAreaIndex)
        {
            SelectArea(drawAreaIndex);
        }

        if (_activeTool == MarkupTool.Text)
        {
            OpenTextBox(pt);
            return;
        }

        StartDrawing(pt);
        RootGrid.CaptureMouse();
    }

    private void OnCanvasMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        WpfPoint dipPt = e.GetPosition(RootGrid);
        DrawingPoint pt = ToPhysical(dipPt);

        if (_isDraggingSelection)
        {
            _selCurrent = pt;
            if (Math.Abs(pt.X - _selStart.X) >= 5 || Math.Abs(pt.Y - _selStart.Y) >= 5)
            {
                _selectionDragged = true;
            }
            RedrawOverlay();
            return;
        }

        if (_state == OverlayState.Selecting)
        {
            return;
        }

        if (_activeHandle != ResizeHandle.None && ActiveArea != null)
        {
            ActiveArea.Bounds = ComputeResizedRect(_rectAtDragStart, _activeHandle, pt.X - _moveOrigin.X, pt.Y - _moveOrigin.Y);
            ActiveArea.DpiScale = ComputeDpiScaleForRect(ActiveArea.Bounds);
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
            return;
        }

        if (_isMovingSelection && ActiveArea != null)
        {
            int dx = pt.X - _moveOrigin.X;
            int dy = pt.Y - _moveOrigin.Y;
            int nx = Math.Clamp(_rectAtDragStart.X + dx, 0, _screenBmp.Width - _rectAtDragStart.Width);
            int ny = Math.Clamp(_rectAtDragStart.Y + dy, 0, _screenBmp.Height - _rectAtDragStart.Height);
            ActiveArea.Bounds = new Rectangle(nx, ny, _rectAtDragStart.Width, _rectAtDragStart.Height);
            ActiveArea.DpiScale = ComputeDpiScaleForRect(ActiveArea.Bounds);
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
            return;
        }

        if (_isDrawing)
        {
            UpdateDrawing(pt);
            RedrawOverlay();
            return;
        }

        bool hoverDel = !OverlayRenderer.ActiveDeleteButtonRectDip.IsEmpty &&
                        OverlayRenderer.ActiveDeleteButtonRectDip.Contains(dipPt);
        if (hoverDel != _hoverDeleteButton)
        {
            _hoverDeleteButton = hoverDel;
            RedrawOverlay();
        }

        UpdateCursorForPoint(pt, dipPt);
    }

    private void OnCanvasMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (RootGrid.IsMouseCaptured)
        {
            RootGrid.ReleaseMouseCapture();
        }

        WpfPoint dipPt = e.GetPosition(RootGrid);
        DrawingPoint pt = ToPhysical(dipPt);

        if (_isDraggingSelection)
        {
            _isDraggingSelection = false;
            _selCurrent = pt;
            Rectangle rect = GetSelectingRectangle();

            // Click-for-fullscreen only applies when 0 areas exist
            if (_state == OverlayState.Selecting && !_selectionDragged && rect.Width < 5 && rect.Height < 5)
            {
                rect = GetScreenBoundsAt(pt);
            }

            bool validDrag = _state == OverlayState.Selecting
                ? rect.Width >= 5 && rect.Height >= 5
                : _selectionDragged && rect.Width >= 5 && rect.Height >= 5;

            if (validDrag && _areas.Count < MaxSnapAreas)
            {
                var area = new SnapArea
                {
                    Bounds = rect,
                    NoteTag = ChatPasteHelper.GenerateUniqueNoteTag(_areas.Select(a => a.NoteTag)),
                    DpiScale = ComputeDpiScaleForRect(rect)
                };
                _areas.Add(area);
                _activeAreaIndex = _areas.Count - 1;
                _state = OverlayState.Editing;
                _activeTool = MarkupTool.None;
                _isNoteOpen = false;
                Toolbar.SetNoteText(string.Empty);
                Toolbar.Visibility = Visibility.Visible;
                UpdateToolbarStateAndPosition();
                UpdateCursorForPoint(pt, dipPt);
            }
            RedrawOverlay();
            return;
        }

        if (_activeHandle != ResizeHandle.None)
        {
            _activeHandle = ResizeHandle.None;
            UpdateToolbarStateAndPosition();
            UpdateCursorForPoint(pt, dipPt);
            RedrawOverlay();
            return;
        }

        if (_isMovingSelection)
        {
            _isMovingSelection = false;
            UpdateToolbarStateAndPosition();
            UpdateCursorForPoint(pt, dipPt);
            RedrawOverlay();
            return;
        }

        if (_isDrawing)
        {
            FinishDrawing(pt);
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        }
    }

    private int HitTestAreaIndex(DrawingPoint pt)
    {
        if (_activeAreaIndex >= 0 && _activeAreaIndex < _areas.Count && _areas[_activeAreaIndex].Bounds.Contains(pt))
        {
            return _activeAreaIndex;
        }

        for (int i = _areas.Count - 1; i >= 0; i--)
        {
            if (i == _activeAreaIndex) continue;
            if (_areas[i].Bounds.Contains(pt))
            {
                return i;
            }
        }

        return -1;
    }

    private void SelectArea(int index)
    {
        if (index < 0 || index >= _areas.Count) return;

        if (_textBox != null)
        {
            CommitTextBox();
        }

        _activeAreaIndex = index;
        _hoverDeleteButton = false;
        Toolbar.SetNoteText(ActiveArea?.NoteText ?? string.Empty);
        UpdateToolbarStateAndPosition();
        RedrawOverlay();
    }

    private void DeleteActiveArea()
    {
        if (ActiveArea == null) return;

        CancelTextBox();
        if (_isDrawing)
        {
            _isDrawing = false;
            _activeDraft = null;
            if (RootGrid.IsMouseCaptured) RootGrid.ReleaseMouseCapture();
        }

        _areas.RemoveAt(_activeAreaIndex);
        _hoverDeleteButton = false;

        if (_areas.Count == 0)
        {
            _activeAreaIndex = -1;
            _state = OverlayState.Selecting;
            _activeTool = MarkupTool.None;
            _isNoteOpen = false;
            Toolbar.SetNoteText(string.Empty);
            Toolbar.Visibility = Visibility.Collapsed;
            Cursor = WpfCursors.Cross;
        }
        else
        {
            _activeAreaIndex = Math.Min(_activeAreaIndex, _areas.Count - 1);
            Toolbar.SetNoteText(ActiveArea?.NoteText ?? string.Empty);
            UpdateToolbarStateAndPosition();
        }

        RedrawOverlay();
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

        // 2. Chat note bar open -> collapse bar (preserving text) and return focus
        if (_isNoteOpen)
        {
            CollapseNoteBar();
            return;
        }

        // 3. Active drawing stroke or new-area drag -> cancel current stroke/drag
        if (_isDrawing || _isDraggingSelection)
        {
            _isDrawing = false;
            _isDraggingSelection = false;
            _activeDraft = null;
            if (RootGrid.IsMouseCaptured) RootGrid.ReleaseMouseCapture();
            RedrawOverlay();
            return;
        }

        // 4. Active drawing tool -> return to Selection mode
        if (_activeTool != MarkupTool.None)
        {
            _activeTool = MarkupTool.None;
            UpdateToolbarStateAndPosition();
            WpfPoint dipPt = Mouse.GetPosition(RootGrid);
            UpdateCursorForPoint(ToPhysical(dipPt), dipPt);
            RedrawOverlay();
            return;
        }

        // 5. Selection mode -> cancel capture
        CancelCapture();
    }

    private void CancelCapture()
    {
        CancelTextBox();
        Captured = false;
        DialogResult = false;
        Close();
    }

    private void ConfirmCapture()
    {
        if (_textBox != null)
        {
            CommitTextBox();
        }
        if (ActiveArea != null)
        {
            ActiveArea.NoteText = Toolbar.NoteText;
        }
        _areas.RemoveAll(a => a.Bounds.Width < 5 || a.Bounds.Height < 5);
        if (_areas.Count == 0)
        {
            CancelCapture();
            return;
        }
        Captured = true;
        DialogResult = true;
        Close();
    }

    private void ToggleTool(MarkupTool tool)
    {
        if (_isDrawing)
        {
            _isDrawing = false;
            _activeDraft = null;
            if (RootGrid.IsMouseCaptured) RootGrid.ReleaseMouseCapture();
        }
        if (_textBox != null)
        {
            CommitTextBox();
        }

        _activeTool = _activeTool == tool ? MarkupTool.None : tool;
        UpdateToolbarStateAndPosition();
        WpfPoint dipPt = Mouse.GetPosition(RootGrid);
        UpdateCursorForPoint(ToPhysical(dipPt), dipPt);
        RedrawOverlay();
    }

    private void ToggleNoteBar()
    {
        if (_textBox != null)
        {
            CommitTextBox();
        }

        _isNoteOpen = !_isNoteOpen;
        UpdateToolbarStateAndPosition();
        if (_isNoteOpen)
        {
            Dispatcher.BeginInvoke(() => Toolbar.FocusNoteInput());
        }
        else
        {
            Keyboard.ClearFocus();
            Focus();
        }
    }

    private void CollapseNoteBar()
    {
        if (!_isNoteOpen) return;
        _isNoteOpen = false;
        UpdateToolbarStateAndPosition();
        Keyboard.ClearFocus();
        Focus();
    }

    private void PerformUndo()
    {
        if (ActiveArea != null && ActiveArea.History.Undo())
        {
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        }
    }

    private void PerformRedo()
    {
        if (ActiveArea != null && ActiveArea.History.Redo())
        {
            UpdateToolbarStateAndPosition();
            RedrawOverlay();
        }
    }

    private void StartDrawing(DrawingPoint pt)
    {
        _isDrawing = true;
        _drawStart = pt;

        _activeDraft = _activeTool switch
        {
            MarkupTool.Arrow => new ArrowItem { Start = pt, End = pt, Color = _activeColor, Size = _activeSize },
            MarkupTool.Rect => new RectItem { Bounds = new Rectangle(pt.X, pt.Y, 0, 0), Color = _activeColor, Size = _activeSize },
            MarkupTool.Pen => new PenItem { Color = _activeColor, Size = _activeSize, Points = [pt] },
            MarkupTool.Mosaic => new MosaicItem { Bounds = new Rectangle(pt.X, pt.Y, 0, 0), Size = _activeSize },
            _ => null
        };
        RedrawOverlay();
    }

    private void UpdateDrawing(DrawingPoint pt)
    {
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        switch (_activeDraft)
        {
            case ArrowItem arrow:
                arrow.End = shift ? SnapAngle45(_drawStart, pt) : pt;
                break;
            case RectItem rect:
                rect.Bounds = MakeDragRect(_drawStart, pt, shift);
                break;
            case PenItem pen:
                if (pen.Points.Count == 0)
                {
                    pen.Points.Add(pt);
                }
                else
                {
                    DrawingPoint last = pen.Points[^1];
                    int dx = pt.X - last.X;
                    int dy = pt.Y - last.Y;
                    if (dx * dx + dy * dy >= 4)
                    {
                        pen.Points.Add(pt);
                    }
                }
                break;
            case MosaicItem mosaic:
                mosaic.Bounds = MakeDragRect(_drawStart, pt, false);
                break;
        }
    }

    private void FinishDrawing(DrawingPoint pt)
    {
        UpdateDrawing(pt);
        _isDrawing = false;

        MarkupItem? item = _activeDraft;
        _activeDraft = null;
        if (item == null || ActiveArea == null) return;

        switch (item)
        {
            case ArrowItem arrow:
                double dx = arrow.End.X - arrow.Start.X;
                double dy = arrow.End.Y - arrow.Start.Y;
                if (Math.Sqrt(dx * dx + dy * dy) >= 3.0) ActiveArea.History.Push(arrow);
                break;
            case RectItem rect:
                if (rect.Bounds.Width >= 3 && rect.Bounds.Height >= 3) ActiveArea.History.Push(rect);
                break;
            case MosaicItem mosaic:
                if (mosaic.Bounds.Width >= 3 && mosaic.Bounds.Height >= 3) ActiveArea.History.Push(mosaic);
                break;
            case PenItem pen when pen.Points.Count > 0:
                ActiveArea.History.Push(pen);
                break;
        }
    }

    private void OpenTextBox(DrawingPoint clickPt)
    {
        CancelTextBox();
        if (ActiveArea == null) return;

        Rectangle bounds = ActiveArea.Bounds;
        _textFontPixels = MarkupStyle.GetTextFontPixels(_activeSize, ActiveArea.DpiScale);
        int maxW = Math.Max(40, bounds.Right - clickPt.X - 4);
        int maxH = Math.Max(24, bounds.Bottom - clickPt.Y - 4);
        int initX = Math.Min(clickPt.X, bounds.Right - Math.Min(maxW, 44));
        int initY = Math.Min(clickPt.Y, bounds.Bottom - Math.Min(maxH, (int)Math.Ceiling(_textFontPixels * 1.4f)));
        initX = Math.Max(initX, bounds.Left + 2);
        initY = Math.Max(initY, bounds.Top + 2);

        _textOrigin = new DrawingPoint(initX, initY);

        double avgDipScale = (ToDipX + ToDipY) * 0.5;
        double dipFontSize = Math.Max(10.0, _textFontPixels * avgDipScale);

        var tb = new WpfTextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = dipFontSize,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(MarkupStyle.ToWpfColor(_activeColor)),
            CaretBrush = new SolidColorBrush(MarkupStyle.ToWpfColor(_activeColor)),
            Background = new SolidColorBrush(MarkupStyle.IsDarkColor(_activeColor)
                ? WpfColor.FromRgb(241, 245, 249)
                : WpfColor.FromRgb(15, 23, 42)),
            BorderBrush = new SolidColorBrush(WpfColor.FromArgb(220, 56, 189, 248)),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(4, 2, 4, 2),
            MinWidth = Math.Min(Math.Max(60, dipFontSize * 2.5), Math.Max(30, maxW * ToDipX)),
            MinHeight = Math.Min(Math.Max(24, dipFontSize * 1.4), Math.Max(20, maxH * ToDipY)),
            MaxWidth = Math.Max(40, maxW * ToDipX),
            MaxHeight = Math.Max(24, maxH * ToDipY),
            ContextMenu = null
        };

        tb.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == WpfKey.Escape)
            {
                args.Handled = true;
                CancelTextBox();
            }
            else if (args.Key == WpfKey.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                args.Handled = true;
                CommitTextBox();
            }
        };

        tb.PreviewMouseRightButtonDown += (_, args) =>
        {
            args.Handled = true;
            CancelTextBox();
        };

        // Prevent clicks inside TextBox from bubbling to the overlay canvas
        tb.MouseLeftButtonDown += (_, args) => args.Handled = true;

        Canvas.SetLeft(tb, _textOrigin.X * ToDipX);
        Canvas.SetTop(tb, _textOrigin.Y * ToDipY);

        _textBox = tb;
        OverlayCanvas.Children.Add(tb);
        tb.Focus();
    }

    private void CommitTextBox()
    {
        if (_textBox == null) return;

        string text = (_textBox.Text ?? string.Empty).Replace("\r\n", "\n");
        WpfTextBox tb = _textBox;
        _textBox = null;

        OverlayCanvas.Children.Remove(tb);
        Focus();

        if (!string.IsNullOrWhiteSpace(text) && ActiveArea != null)
        {
            ActiveArea.History.Push(new TextItem
            {
                Origin = _textOrigin,
                Text = text,
                Color = _activeColor,
                Size = _activeSize,
                FontPixels = _textFontPixels
            });
            UpdateToolbarStateAndPosition();
        }

        RedrawOverlay();
    }

    private void CancelTextBox()
    {
        if (_textBox == null) return;

        WpfTextBox tb = _textBox;
        _textBox = null;

        OverlayCanvas.Children.Remove(tb);
        Focus();
        RedrawOverlay();
    }

    private void UpdateToolbarStateAndPosition()
    {
        if (_state != OverlayState.Editing || ActiveArea == null || ActiveArea.Bounds.IsEmpty) return;

        Rectangle selRect = ActiveArea.Bounds;
        var screenAnchor = new DrawingPoint(
            Math.Max(selRect.Left, selRect.Right - 1) + _virtualBounds.Left,
            Math.Max(selRect.Top, selRect.Bottom - 1) + _virtualBounds.Top);
        Screen screen = Screen.FromPoint(screenAnchor);
        Rectangle monBounds = screen.Bounds;

        double monLeft = (monBounds.Left - _virtualBounds.Left) * ToDipX;
        double monTop = (monBounds.Top - _virtualBounds.Top) * ToDipY;
        double monRight = (monBounds.Right - _virtualBounds.Left) * ToDipX;
        double monBottom = (monBounds.Bottom - _virtualBounds.Top) * ToDipY;

        ActiveArea.DpiScale = NativeMethods.GetDpiScaleForPoint(screenAnchor.X, screenAnchor.Y);

        // First update state with placedAbove=false to measure exact desired size
        Toolbar.UpdateState(
            _activeTool,
            _activeColor,
            _activeSize,
            ActiveArea.History.CanUndo,
            ActiveArea.History.CanRedo,
            _isNoteOpen,
            placedAbove: false,
            areaCount: _areas.Count);
        Toolbar.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double totalW = Toolbar.DesiredSize.Width;
        double totalH = Toolbar.DesiredSize.Height;

        double selTop = selRect.Top * ToDipY;
        double selRight = selRect.Right * ToDipX;
        double selBottom = selRect.Bottom * ToDipY;

        const double gap = 8.0;
        const double margin = 4.0;

        double left = selRight - totalW;
        double top;
        bool placedAbove = false;

        if (selBottom + gap + totalH <= monBottom - margin)
        {
            top = selBottom + gap;
        }
        else if (selTop - gap - totalH >= monTop + margin)
        {
            top = selTop - gap - totalH;
            placedAbove = true;
        }
        else
        {
            left = selRight - totalW - gap;
            top = selBottom - totalH - gap;
        }

        if (placedAbove)
        {
            Toolbar.UpdateState(
                _activeTool,
                _activeColor,
                _activeSize,
                ActiveArea.History.CanUndo,
                ActiveArea.History.CanRedo,
                _isNoteOpen,
                placedAbove: true,
                areaCount: _areas.Count);
        }

        left = Math.Clamp(left, monLeft + margin, Math.Max(monLeft + margin, monRight - totalW - margin));
        top = Math.Clamp(top, monTop + margin, Math.Max(monTop + margin, monBottom - totalH - margin));

        Canvas.SetLeft(Toolbar, left);
        Canvas.SetTop(Toolbar, top);
    }

    private void UpdateCursorForPoint(DrawingPoint pt, WpfPoint dipPt)
    {
        if (_state == OverlayState.Selecting)
        {
            Cursor = WpfCursors.Cross;
            return;
        }

        if (!OverlayRenderer.ActiveDeleteButtonRectDip.IsEmpty &&
            OverlayRenderer.ActiveDeleteButtonRectDip.Contains(dipPt))
        {
            Cursor = WpfCursors.Hand;
            return;
        }

        if (_activeTool == MarkupTool.None)
        {
            if (ActiveArea != null)
            {
                ResizeHandle handle = HitTestResizeHandle(pt, ActiveArea);
                if (handle != ResizeHandle.None)
                {
                    Cursor = handle switch
                    {
                        ResizeHandle.NW or ResizeHandle.SE => WpfCursors.SizeNWSE,
                        ResizeHandle.NE or ResizeHandle.SW => WpfCursors.SizeNESW,
                        ResizeHandle.N or ResizeHandle.S => WpfCursors.SizeNS,
                        ResizeHandle.E or ResizeHandle.W => WpfCursors.SizeWE,
                        _ => WpfCursors.Arrow
                    };
                    return;
                }
            }

            if (HitTestAreaIndex(pt) >= 0)
            {
                Cursor = WpfCursors.SizeAll;
                return;
            }

            Cursor = _areas.Count < MaxSnapAreas ? WpfCursors.Cross : WpfCursors.Arrow;
            return;
        }

        if (HitTestAreaIndex(pt) >= 0)
        {
            Cursor = _activeTool == MarkupTool.Text ? WpfCursors.IBeam : WpfCursors.Cross;
        }
        else
        {
            Cursor = WpfCursors.Arrow;
        }
    }

    private Rectangle GetSelectingRectangle()
    {
        return ClampToScreen(MakeDragRect(_selStart, _selCurrent, false));
    }

    private Rectangle GetScreenBoundsAt(DrawingPoint physicalPoint)
    {
        var virtualPoint = new DrawingPoint(
            physicalPoint.X + _virtualBounds.Left,
            physicalPoint.Y + _virtualBounds.Top);
        Rectangle monBounds = Screen.FromPoint(virtualPoint).Bounds;
        var relative = new Rectangle(
            monBounds.Left - _virtualBounds.Left,
            monBounds.Top - _virtualBounds.Top,
            monBounds.Width,
            monBounds.Height);
        return ClampToScreen(relative);
    }

    private Rectangle ClampToScreen(Rectangle r)
    {
        int x = Math.Clamp(r.X, 0, _screenBmp.Width - 1);
        int y = Math.Clamp(r.Y, 0, _screenBmp.Height - 1);
        int w = Math.Min(r.Width, _screenBmp.Width - x);
        int h = Math.Min(r.Height, _screenBmp.Height - y);
        return new Rectangle(x, y, Math.Max(0, w), Math.Max(0, h));
    }

    private static Rectangle MakeDragRect(DrawingPoint start, DrawingPoint end, bool constrainSquare)
    {
        int dx = end.X - start.X;
        int dy = end.Y - start.Y;
        if (constrainSquare)
        {
            int side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            dx = dx >= 0 ? side : -side;
            dy = dy >= 0 ? side : -side;
        }
        int x = dx >= 0 ? start.X : start.X + dx;
        int y = dy >= 0 ? start.Y : start.Y + dy;
        return new Rectangle(x, y, Math.Abs(dx), Math.Abs(dy));
    }

    private static DrawingPoint SnapAngle45(DrawingPoint start, DrawingPoint end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 1.0) return end;

        double angle = Math.Atan2(dy, dx);
        double step = Math.PI / 4.0;
        double snapped = Math.Round(angle / step) * step;
        return new DrawingPoint(
            start.X + (int)Math.Round(Math.Cos(snapped) * dist),
            start.Y + (int)Math.Round(Math.Sin(snapped) * dist));
    }

    private Rectangle ComputeResizedRect(Rectangle orig, ResizeHandle handle, int dx, int dy)
    {
        int left = orig.Left;
        int top = orig.Top;
        int right = orig.Right;
        int bottom = orig.Bottom;

        if (handle is ResizeHandle.NW or ResizeHandle.W or ResizeHandle.SW)
            left = Math.Clamp(orig.Left + dx, 0, right - MinSelectionSize);
        if (handle is ResizeHandle.NE or ResizeHandle.E or ResizeHandle.SE)
            right = Math.Clamp(orig.Right + dx, left + MinSelectionSize, _screenBmp.Width);
        if (handle is ResizeHandle.NW or ResizeHandle.N or ResizeHandle.NE)
            top = Math.Clamp(orig.Top + dy, 0, bottom - MinSelectionSize);
        if (handle is ResizeHandle.SW or ResizeHandle.S or ResizeHandle.SE)
            bottom = Math.Clamp(orig.Bottom + dy, top + MinSelectionSize, _screenBmp.Height);

        return new Rectangle(left, top, right - left, bottom - top);
    }

    private static DrawingPoint GetHandleCenter(Rectangle r, ResizeHandle handle)
    {
        int midX = r.Left + r.Width / 2;
        int midY = r.Top + r.Height / 2;
        return handle switch
        {
            ResizeHandle.NW => new DrawingPoint(r.Left, r.Top),
            ResizeHandle.N => new DrawingPoint(midX, r.Top),
            ResizeHandle.NE => new DrawingPoint(r.Right, r.Top),
            ResizeHandle.E => new DrawingPoint(r.Right, midY),
            ResizeHandle.SE => new DrawingPoint(r.Right, r.Bottom),
            ResizeHandle.S => new DrawingPoint(midX, r.Bottom),
            ResizeHandle.SW => new DrawingPoint(r.Left, r.Bottom),
            ResizeHandle.W => new DrawingPoint(r.Left, midY),
            _ => DrawingPoint.Empty
        };
    }

    private static ResizeHandle HitTestResizeHandle(DrawingPoint pt, SnapArea area)
    {
        int hitRadius = (int)Math.Round(7 * area.DpiScale);
        ResizeHandle[] handles =
        [
            ResizeHandle.NW, ResizeHandle.NE, ResizeHandle.SE, ResizeHandle.SW,
            ResizeHandle.N, ResizeHandle.E, ResizeHandle.S, ResizeHandle.W
        ];

        foreach (ResizeHandle handle in handles)
        {
            DrawingPoint c = GetHandleCenter(area.Bounds, handle);
            if (Math.Abs(pt.X - c.X) <= hitRadius && Math.Abs(pt.Y - c.Y) <= hitRadius)
            {
                return handle;
            }
        }
        return ResizeHandle.None;
    }
}
