using System;
using System.Drawing;
using System.Windows.Forms;

namespace EdgeSlide
{
    internal sealed class SettingsForm : Form
    {
        private readonly Settings s = Settings.Current;
        private readonly TableLayoutPanel table;
        private readonly Label edgeLabel = new Label { AutoSize = true };
        private readonly Label sensLabel = new Label { AutoSize = true };
        private bool loading = true;

        public SettingsForm()
        {
            Text = "EdgeSlide Settings";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(430, 430);
            Font = new Font("Segoe UI", 9.5f);

            table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16),
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(table);

            var enabled = Check("Enable EdgeSlide", s.Enabled, v => s.Enabled = v);
            var login = Check("Launch at login", s.LaunchAtLogin, v => s.LaunchAtLogin = v);
            AddFull(enabled);
            AddFull(login);

            AddRow("Left edge", Combo(s.LeftAction, v => s.LeftAction = v));
            AddRow("Right edge", Combo(s.RightAction, v => s.RightAction = v));
            AddRow("Bottom edge (left-right slide)", Combo(s.BottomAction, v => s.BottomAction = v));

            AddFull(edgeLabel);
            var edge = new TrackBar { Minimum = 2, Maximum = 30, TickFrequency = 4, Dock = DockStyle.Fill, Value = (int)Math.Round(s.EdgePercent) };
            edge.ValueChanged += (a, b) =>
            {
                edgeLabel.Text = "Edge area: " + edge.Value + "% of touchpad";
                if (!loading) { s.EdgePercent = edge.Value; s.Save(); }
            };
            edgeLabel.Text = "Edge area: " + edge.Value + "% of touchpad";
            AddFull(edge);

            AddFull(sensLabel);
            var sens = new TrackBar { Minimum = 5, Maximum = 25, TickFrequency = 5, Dock = DockStyle.Fill, Value = (int)Math.Round(s.Sensitivity * 10) };
            sens.ValueChanged += (a, b) =>
            {
                sensLabel.Text = "Sensitivity: " + (sens.Value / 10.0).ToString("0.0") + "×";
                if (!loading) { s.Sensitivity = sens.Value / 10.0; s.Save(); }
            };
            sensLabel.Text = "Sensitivity: " + (sens.Value / 10.0).ToString("0.0") + "×";
            AddFull(sens);

            AddFull(Check("Require Alt key to slide", s.RequireAlt, v => s.RequireAlt = v));
            AddFull(Check("Show on-screen level bar (HUD)", s.ShowHud, v => s.ShowHud = v));

            // keep the "Enabled" box in sync when it is toggled from the tray menu
            Settings.Changed += () => { if (!IsDisposed && enabled.Checked != s.Enabled) enabled.Checked = s.Enabled; };

            loading = false;
        }

        private CheckBox Check(string text, bool value, Action<bool> set)
        {
            var c = new CheckBox { Text = text, AutoSize = true, Checked = value, Margin = new Padding(3, 6, 3, 6) };
            c.CheckedChanged += (a, b) => { if (!loading) { set(c.Checked); s.Save(); } };
            return c;
        }

        private ComboBox Combo(EdgeAction value, Action<EdgeAction> set)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 4) };
            foreach (EdgeAction a in Enum.GetValues(typeof(EdgeAction))) c.Items.Add(a);
            c.SelectedItem = value;
            c.SelectedIndexChanged += (a, b) => { if (!loading && c.SelectedItem != null) { set((EdgeAction)c.SelectedItem); s.Save(); } };
            return c;
        }

        private void AddFull(Control c)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(c, 0, row);
            table.SetColumnSpan(c, 2);
        }

        private void AddRow(string label, Control c)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) }, 0, row);
            table.Controls.Add(c, 1, row);
        }
    }
}
