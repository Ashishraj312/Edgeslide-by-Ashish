using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace EdgeSlide
{
    internal static class Program
    {
        private static TrayContext tray;

        [STAThread]
        private static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, @"Local\EdgeSlide-Windows-SingleInstance", out created))
            {
                if (!created) return;  // already running

                Log.Verbose = Array.IndexOf(args, "--debug") >= 0;
                ApplicationConfiguration.Initialize();
                Application.ThreadException += (s, e) => Log.Write("unhandled UI error: " + e.Exception);
                tray = new TrayContext();
                Application.Run(tray);
            }
        }

        public static void Notify(string message)
        {
            if (tray != null) tray.Balloon(message);
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private readonly NotifyIcon icon;
        private readonly ToolStripMenuItem enabledItem;
        private readonly TouchEngine engine = new TouchEngine();
        private readonly Control marshal = new Control();
        private readonly System.Windows.Forms.Timer resumeTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        private readonly Icon trayIcon;
        private SettingsForm settingsForm;
        private DateTime lastBalloon = DateTime.MinValue;

        public TrayContext()
        {
            var _ = marshal.Handle;  // create the handle so we can marshal events back to the UI thread

            trayIcon = MakeIcon();
            var menu = new ContextMenuStrip();
            enabledItem = new ToolStripMenuItem("Enabled") { Checked = Settings.Current.Enabled };
            enabledItem.Click += (s, e) => { Settings.Current.Enabled = !Settings.Current.Enabled; Settings.Current.Save(); };
            menu.Items.Add(enabledItem);
            menu.Items.Add("Settings…", null, (s, e) => OpenSettings());
            menu.Items.Add("Restart Touchpad Engine", null, (s, e) => RestartEngine(true));
            menu.Items.Add("Open log file", null, (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Log.FilePath) { UseShellExecute = true }); }
                catch (Exception ex) { Log.Write("open log failed: " + ex.Message); }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit EdgeSlide", null, (s, e) => ExitThread());

            icon = new NotifyIcon
            {
                Icon = trayIcon,
                Text = "EdgeSlide",
                ContextMenuStrip = menu,
                Visible = true
            };
            icon.DoubleClick += (s, e) => OpenSettings();

            Settings.Changed += () => marshal.BeginInvoke(new Action(() => enabledItem.Checked = Settings.Current.Enabled));

            // After sleep / wake / unlock the raw-input registration can go stale: register again.
            resumeTimer.Tick += (s, e) => { resumeTimer.Stop(); RestartEngine(false); };
            SystemEvents.PowerModeChanged += (s, e) =>
            {
                if (e.Mode == PowerModes.Resume) marshal.BeginInvoke(new Action(() => { resumeTimer.Stop(); resumeTimer.Start(); }));
            };
            SystemEvents.SessionSwitch += (s, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect)
                    marshal.BeginInvoke(new Action(() => { resumeTimer.Stop(); resumeTimer.Start(); }));
            };

            if (!engine.Start())
                Balloon("No Windows Precision Touchpad found. EdgeSlide needs a laptop touchpad that uses the standard Windows Precision driver.");
        }

        public void Balloon(string message)
        {
            // don't spam: at most one balloon every 20 seconds
            if ((DateTime.Now - lastBalloon).TotalSeconds < 20) return;
            lastBalloon = DateTime.Now;
            Log.Write("notify: " + message);
            icon.ShowBalloonTip(5000, "EdgeSlide", message, ToolTipIcon.Info);
        }

        private void RestartEngine(bool announce)
        {
            bool ok = engine.Restart();
            if (announce) Balloon(ok ? "Touchpad engine restarted." : "No Windows Precision Touchpad found.");
        }

        private void OpenSettings()
        {
            if (settingsForm == null || settingsForm.IsDisposed) settingsForm = new SettingsForm();
            settingsForm.Show();
            settingsForm.WindowState = FormWindowState.Normal;
            settingsForm.Activate();
        }

        // A small drawn tray icon: a touchpad outline with its right edge highlighted.
        private static Icon MakeIcon()
        {
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float m = size * 0.1f;
                var body = new RectangleF(m, m * 1.5f, size - 2 * m, size - 3 * m);
                using (var fill = new SolidBrush(Color.FromArgb(70, 90, 100, 120)))
                using (var edge = new SolidBrush(Color.FromArgb(255, 45, 140, 255)))
                using (var pen = new Pen(Color.FromArgb(255, 235, 235, 240), Math.Max(1f, size / 12f)))
                {
                    g.FillRectangle(fill, body);
                    g.FillRectangle(edge, body.Right - size * 0.2f, body.Top, size * 0.2f, body.Height);
                    g.DrawRectangle(pen, body.X, body.Y, body.Width, body.Height);
                }
                IntPtr h = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); }
                finally { Native.DestroyIcon(h); }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                icon.Visible = false;
                icon.Dispose();
                engine.Dispose();
                resumeTimer.Dispose();
                marshal.Dispose();
                trayIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
