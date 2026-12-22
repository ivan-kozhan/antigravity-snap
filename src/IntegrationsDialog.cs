using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace ScreenSnipHotkey
{
    public class IntegrationsDialog : Form
    {
        private readonly string _appRoot;
        private readonly string _dataDir;
        private readonly List<IntegrationStatus> _statuses;
        private readonly Dictionary<string, CheckBox> _checkBoxes = new Dictionary<string, CheckBox>();

        public IntegrationsDialog(string appRoot, string dataDir)
        {
            _appRoot = appRoot;
            _dataDir = string.IsNullOrEmpty(dataDir) ? IntegrationsManager.GetDefaultDataDir() : dataDir;
            _statuses = IntegrationsManager.GetStatuses(_appRoot, _dataDir);

            Text = "Screen Snip — AI Integrations";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            ClientSize = new Size(460, 360);
            BackColor = SystemColors.Window;

            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null)
                {
                    Icon = exeIcon;
                }
            }
            catch { }

            BuildUi();
        }

        private void BuildUi()
        {
            int pad = 18;
            int y = 16;
            int contentWidth = ClientSize.Width - (pad * 2);

            Label header = new Label();
            header.Text = "Screen Snip works standalone anywhere via Alt + A.\nCheck the AI desktop apps below to configure MCP integration:";
            header.Location = new Point(pad, y);
            header.Size = new Size(contentWidth, 38);
            header.ForeColor = SystemColors.ControlText;
            Controls.Add(header);
            y += 46;

            NodeCheckResult node = IntegrationsManager.CheckNodeJs();
            if (node.MeetsMinimum)
            {
                Label nodeOk = new Label();
                nodeOk.Text = "Node.js " + node.Version + " detected (ready for MCP integrations).";
                nodeOk.Location = new Point(pad, y);
                nodeOk.Size = new Size(contentWidth, 22);
                nodeOk.ForeColor = Color.FromArgb(22, 128, 61);
                Controls.Add(nodeOk);
                y += 30;
            }
            else
            {
                Panel warnPanel = new Panel();
                warnPanel.Location = new Point(pad, y);
                warnPanel.Size = new Size(contentWidth, 44);
                warnPanel.BackColor = Color.FromArgb(255, 247, 237);
                warnPanel.BorderStyle = BorderStyle.FixedSingle;

                LinkLabel warnLink = new LinkLabel();
                warnLink.Location = new Point(8, 5);
                warnLink.Size = new Size(contentWidth - 18, 34);
                warnLink.LinkColor = Color.FromArgb(180, 83, 9);
                warnLink.ForeColor = Color.FromArgb(154, 52, 18);
                string msg = "Node.js 18+ not detected — required for MCP integrations (standalone capture still works). Download from nodejs.org";
                warnLink.Text = msg;
                int linkStart = msg.IndexOf("nodejs.org", StringComparison.Ordinal);
                if (linkStart >= 0)
                {
                    warnLink.Links.Add(linkStart, "nodejs.org".Length, "https://nodejs.org");
                }
                warnLink.LinkClicked += delegate(object s, LinkLabelLinkClickedEventArgs e)
                {
                    try
                    {
                        string url = e.Link.LinkData as string;
                        if (!string.IsNullOrEmpty(url))
                        {
                            Process.Start(url);
                        }
                    }
                    catch { }
                };
                warnPanel.Controls.Add(warnLink);
                Controls.Add(warnPanel);
                y += 52;
            }

            bool anyConfigured = false;
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (_statuses[i].Configured)
                {
                    anyConfigured = true;
                    break;
                }
            }

            GroupBox group = new GroupBox();
            group.Text = "Supported AI Hosts";
            group.Location = new Point(pad, y);
            group.Size = new Size(contentWidth, (_statuses.Count * 30) + 28);
            Controls.Add(group);

            int cbY = 22;
            for (int i = 0; i < _statuses.Count; i++)
            {
                IntegrationStatus st = _statuses[i];
                CheckBox cb = new CheckBox();
                string suffix = st.Configured
                    ? " (Configured)"
                    : (st.Detected ? " (Detected)" : " (Not detected)");
                cb.Text = st.DisplayName + suffix;
                cb.Location = new Point(14, cbY);
                cb.Size = new Size(contentWidth - 28, 24);
                cb.Checked = anyConfigured ? st.Configured : st.Detected;
                group.Controls.Add(cb);
                _checkBoxes[st.Id] = cb;
                cbY += 30;
            }

            y += group.Height + 16;

            Button applyBtn = new Button();
            applyBtn.Text = "Apply";
            applyBtn.Size = new Size(92, 30);
            applyBtn.Location = new Point(ClientSize.Width - pad - 92 - 10 - 92, y);
            applyBtn.Click += OnApplyClick;
            Controls.Add(applyBtn);

            Button closeBtn = new Button();
            closeBtn.Text = "Close";
            closeBtn.Size = new Size(92, 30);
            closeBtn.Location = new Point(ClientSize.Width - pad - 92, y);
            closeBtn.DialogResult = DialogResult.Cancel;
            Controls.Add(closeBtn);

            AcceptButton = applyBtn;
            CancelButton = closeBtn;
            ClientSize = new Size(ClientSize.Width, y + 46);
        }

        private void OnApplyClick(object sender, EventArgs e)
        {
            List<string> messages = new List<string>();
            List<string> errors = new List<string>();

            for (int i = 0; i < _statuses.Count; i++)
            {
                IntegrationStatus st = _statuses[i];
                CheckBox cb;
                if (!_checkBoxes.TryGetValue(st.Id, out cb)) continue;

                try
                {
                    if (cb.Checked)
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
                    errors.Add(st.DisplayName + ": " + ex.Message);
                }
            }

            StringBuilder summary = new StringBuilder();
            if (messages.Count > 0)
            {
                for (int i = 0; i < messages.Count; i++)
                {
                    summary.AppendLine("• " + messages[i]);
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
                for (int i = 0; i < errors.Count; i++)
                {
                    summary.AppendLine("• " + errors[i]);
                }
            }

            summary.AppendLine();
            summary.Append("Restart updated AI apps to apply changes.");

            MessageBox.Show(
                this,
                summary.ToString(),
                "Screen Snip — AI Integrations",
                MessageBoxButtons.OK,
                errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
