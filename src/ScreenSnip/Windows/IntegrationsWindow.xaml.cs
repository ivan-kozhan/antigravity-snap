using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using ScreenSnip.Core;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfColor = System.Windows.Media.Color;
using WpfMessageBox = System.Windows.MessageBox;

namespace ScreenSnip.Windows;

public partial class IntegrationsWindow : Window
{
    private readonly string _appRoot;
    private readonly string _dataDir;
    private readonly List<IntegrationStatus> _statuses;
    private readonly Dictionary<string, WpfCheckBox> _checkBoxes = new();

    public IntegrationsWindow(string appRoot, string dataDir)
    {
        InitializeComponent();

        _appRoot = appRoot;
        _dataDir = string.IsNullOrEmpty(dataDir) ? IntegrationsManager.GetDefaultDataDir() : dataDir;
        _statuses = IntegrationsManager.GetStatuses(_appRoot, _dataDir);

        PopulateUi();
    }

    private void PopulateUi()
    {
        NodeCheckResult node = IntegrationsManager.CheckNodeJs();
        if (node.MeetsMinimum)
        {
            NodeOkText.Text = $"Node.js {node.Version} detected (ready for MCP integrations).";
            NodeOkBanner.Visibility = Visibility.Visible;
        }
        else
        {
            NodeWarnBanner.Visibility = Visibility.Visible;
        }

        bool anyConfigured = _statuses.Any(s => s.Configured);

        HostsPanel.Children.Clear();
        _checkBoxes.Clear();

        foreach (IntegrationStatus st in _statuses)
        {
            string suffix = st.Configured
                ? " (Configured)"
                : (st.Detected ? " (Detected)" : " (Not detected)");

            var cb = new WpfCheckBox
            {
                Content = st.DisplayName + suffix,
                IsChecked = anyConfigured ? st.Configured : st.Detected,
                Margin = new Thickness(0, 4, 0, 4),
                Foreground = new SolidColorBrush(WpfColor.FromRgb(15, 23, 42)),
                VerticalContentAlignment = VerticalAlignment.Center
            };

            HostsPanel.Children.Add(cb);
            _checkBoxes[st.Id] = cb;
        }
    }

    private void OnNodeLinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { }
        e.Handled = true;
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        var messages = new List<string>();
        var errors = new List<string>();

        foreach (IntegrationStatus st in _statuses)
        {
            if (!_checkBoxes.TryGetValue(st.Id, out WpfCheckBox? cb)) continue;

            try
            {
                if (cb.IsChecked == true)
                {
                    messages.Add(IntegrationsManager.ApplyIntegration(st.Id, _appRoot, _dataDir));
                }
                else if (st.Configured)
                {
                    messages.Add(IntegrationsManager.RemoveIntegration(st.Id));
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{st.DisplayName}: {ex.Message}");
            }
        }

        var summary = new StringBuilder();
        if (messages.Count > 0)
        {
            foreach (string msg in messages)
            {
                summary.AppendLine("• " + msg);
            }
        }
        else if (errors.Count == 0)
        {
            summary.AppendLine("No changes were needed.");
        }

        if (errors.Count > 0)
        {
            summary.AppendLine();
            summary.AppendLine("Errors:");
            foreach (string err in errors)
            {
                summary.AppendLine("• " + err);
            }
        }

        summary.AppendLine();
        summary.Append("Restart updated AI apps to apply changes.");

        WpfMessageBox.Show(
            this,
            summary.ToString(),
            "Screen Snip — AI Integrations",
            MessageBoxButton.OK,
            errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

        DialogResult = true;
        Close();
    }
}
