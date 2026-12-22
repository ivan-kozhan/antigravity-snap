using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ScreenSnip.Capture.Models;
using DrawingColor = System.Drawing.Color;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace ScreenSnip.Capture.Controls;

public partial class MarkupToolbarControl : WpfUserControl
{
    private readonly List<(DrawingColor Color, Border RingBorder, System.Windows.Controls.Button Button)> _swatches = [];

    public event Action<MarkupTool>? ToolToggled;
    public event Action<StrokeSize>? SizeSelected;
    public event Action<DrawingColor>? ColorSelected;
    public event Action? UndoClicked;
    public event Action? RedoClicked;
    public event Action? NoteToggled;
    public event Action? NoteConfirmRequested;
    public event Action? NoteEscapeRequested;
    public event Action? NoteTextChanged;
    public event Action? CancelClicked;
    public event Action? ConfirmClicked;

    public string NoteText => NoteTextBox.Text ?? string.Empty;
    public string NoteNumberText => NoteNumberBox.Text ?? string.Empty;
    public bool IsNoteFocused => NoteTextBox.IsKeyboardFocused || NoteNumberBox.IsKeyboardFocused;

    public void SetInitialNoteNumber(int number)
    {
        NoteNumberBox.Text = number > 0 ? number.ToString() : "1";
    }

    public void FocusNoteInput()
    {
        NoteTextBox.Focus();
        NoteTextBox.CaretIndex = NoteTextBox.Text?.Length ?? 0;
    }

    public MarkupToolbarControl()
    {
        InitializeComponent();
        BuildColorSwatches();

        // Prevent clicks on the toolbar from bubbling to the overlay canvas
        MouseDown += (_, e) => e.Handled = true;
        MouseUp += (_, e) => e.Handled = true;
    }

    private void BuildColorSwatches()
    {
        ColorSwatchesPanel.Children.Clear();
        _swatches.Clear();

        for (int i = 0; i < MarkupStyle.Palette.Length; i++)
        {
            DrawingColor color = MarkupStyle.Palette[i];
            string name = i < MarkupStyle.PaletteNames.Length ? MarkupStyle.PaletteNames[i] : "Color";
            WpfColor wpfColor = MarkupStyle.ToWpfColor(color);

            var dot = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = new SolidColorBrush(wpfColor),
                Stroke = MarkupStyle.IsDarkColor(color)
                    ? new SolidColorBrush(WpfColor.FromArgb(170, 148, 163, 184))
                    : WpfBrushes.Transparent,
                StrokeThickness = MarkupStyle.IsDarkColor(color) ? 1.0 : 0.0,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };

            var ring = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1.8),
                BorderBrush = WpfBrushes.Transparent,
                Child = dot
            };

            var btn = new System.Windows.Controls.Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(2.5, 0, 2.5, 0),
                Padding = new Thickness(0),
                Background = WpfBrushes.Transparent,
                BorderThickness = new Thickness(0),
                Focusable = false,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = name,
                Content = ring,
                Tag = color
            };

            // Minimal template so default WPF button chrome never appears
            var template = new ControlTemplate(typeof(System.Windows.Controls.Button));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            template.VisualTree = presenter;
            btn.Template = template;

            btn.MouseEnter += (_, _) =>
            {
                if (ring.Tag is not true)
                {
                    ring.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(160, 255, 255, 255));
                }
            };
            btn.MouseLeave += (_, _) =>
            {
                if (ring.Tag is not true)
                {
                    ring.BorderBrush = WpfBrushes.Transparent;
                }
            };
            btn.Click += (_, _) => ColorSelected?.Invoke(color);

            ColorSwatchesPanel.Children.Add(btn);
            _swatches.Add((color, ring, btn));
        }
    }

    public void UpdateState(
        MarkupTool activeTool,
        DrawingColor activeColor,
        StrokeSize activeSize,
        bool canUndo,
        bool canRedo,
        bool noteOpen,
        bool placedAbove)
    {
        BtnArrow.IsChecked = activeTool == MarkupTool.Arrow;
        BtnRect.IsChecked = activeTool == MarkupTool.Rect;
        BtnPen.IsChecked = activeTool == MarkupTool.Pen;
        BtnText.IsChecked = activeTool == MarkupTool.Text;
        BtnMosaic.IsChecked = activeTool == MarkupTool.Mosaic;

        BtnUndo.IsEnabled = canUndo;
        BtnRedo.IsEnabled = canRedo;

        bool hasNoteText = !string.IsNullOrWhiteSpace(NoteTextBox.Text);
        BtnNote.IsChecked = noteOpen;
        NoteIndicatorDot.Visibility = hasNoteText && !noteOpen ? Visibility.Visible : Visibility.Collapsed;

        bool subVisible = activeTool != MarkupTool.None;
        bool showColors = activeTool != MarkupTool.None && activeTool != MarkupTool.Mosaic;

        SubBarBorder.Visibility = subVisible ? Visibility.Visible : Visibility.Collapsed;
        BarSpacer.Visibility = subVisible ? Visibility.Visible : Visibility.Collapsed;
        SubBarDivider.Visibility = showColors ? Visibility.Visible : Visibility.Collapsed;
        ColorSwatchesPanel.Visibility = showColors ? Visibility.Visible : Visibility.Collapsed;

        NoteBarBorder.Visibility = noteOpen ? Visibility.Visible : Visibility.Collapsed;
        NoteBarSpacer.Visibility = noteOpen ? Visibility.Visible : Visibility.Collapsed;

        // Stack sub-bar and note-bar above main bar when toolbar is placed above the selection
        if (placedAbove)
        {
            Grid.SetRow(NoteBarBorder, 0);
            Grid.SetRow(NoteBarSpacer, 1);
            Grid.SetRow(SubBarBorder, 2);
            Grid.SetRow(BarSpacer, 3);
            Grid.SetRow(MainBarBorder, 4);
        }
        else
        {
            Grid.SetRow(MainBarBorder, 0);
            Grid.SetRow(BarSpacer, 1);
            Grid.SetRow(SubBarBorder, 2);
            Grid.SetRow(NoteBarSpacer, 3);
            Grid.SetRow(NoteBarBorder, 4);
        }

        BtnSizeSmall.IsChecked = activeSize == StrokeSize.Small;
        BtnSizeMedium.IsChecked = activeSize == StrokeSize.Medium;
        BtnSizeLarge.IsChecked = activeSize == StrokeSize.Large;

        foreach (var (color, ring, _) in _swatches)
        {
            bool isActive = color.ToArgb() == activeColor.ToArgb();
            ring.Tag = isActive;
            ring.BorderBrush = isActive ? WpfBrushes.White : WpfBrushes.Transparent;
        }
    }

    private void OnToolClick(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton btn && btn.Tag is string tag && Enum.TryParse(tag, out MarkupTool tool))
        {
            ToolToggled?.Invoke(tool);
        }
    }

    private void OnSizeClick(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton btn && btn.Tag is string tag && Enum.TryParse(tag, out StrokeSize size))
        {
            SizeSelected?.Invoke(size);
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => UndoClicked?.Invoke();
    private void OnRedoClick(object sender, RoutedEventArgs e) => RedoClicked?.Invoke();
    private void OnNoteToggleClick(object sender, RoutedEventArgs e) => NoteToggled?.Invoke();
    private void OnCancelClick(object sender, RoutedEventArgs e) => CancelClicked?.Invoke();
    private void OnConfirmClick(object sender, RoutedEventArgs e) => ConfirmClicked?.Invoke();

    private void OnNoteNumberPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        // Allow digits only
        e.Handled = !e.Text.All(char.IsDigit);
    }

    private void OnNoteNumberPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            NoteEscapeRequested?.Invoke();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            NoteConfirmRequested?.Invoke();
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            int val = int.TryParse(NoteNumberBox.Text, out int n) ? n : 0;
            NoteNumberBox.Text = Math.Min(999, val + 1).ToString();
            NoteNumberBox.CaretIndex = NoteNumberBox.Text.Length;
        }
        else if (e.Key == Key.Down)
        {
            e.Handled = true;
            int val = int.TryParse(NoteNumberBox.Text, out int n) ? n : 2;
            NoteNumberBox.Text = Math.Max(1, val - 1).ToString();
            NoteNumberBox.CaretIndex = NoteNumberBox.Text.Length;
        }
    }

    private void OnNoteTextBoxPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            NoteEscapeRequested?.Invoke();
        }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            NoteConfirmRequested?.Invoke();
        }
    }

    private void OnNoteTextBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        bool empty = string.IsNullOrEmpty(NoteTextBox.Text);
        NotePlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        NoteTextChanged?.Invoke();
    }
}
