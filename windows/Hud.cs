using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace EdgeSlide
{
    /// <summary>The small level indicator shown while sliding. Click-through, never takes focus.</summary>
    internal sealed class Hud : Form
    {
        private const int BaseW = 280, BaseH = 56;
        private const double MaxOpacity = 0.95;

        private static Hud instance;

        private readonly Timer hideTimer = new Timer { Interval = 150 };
        private readonly Timer fadeTimer = new Timer { Interval = 16 };
        private EdgeAction action = EdgeAction.Volume;
        private double level;
        private string iconFont;

        public static void Show(EdgeAction a, double level)
        {
            if (!Settings.Current.ShowHud) return;
            if (instance == null || instance.IsDisposed) instance = new Hud();
            instance.Present(a, level);
        }

        public static void ScheduleHide()
        {
            if (instance != null && !instance.IsDisposed) instance.BeginHide();
        }

        private Hud()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(32, 32, 34);
            DoubleBuffered = true;
            Opacity = MaxOpacity;

            hideTimer.Tick += (s, e) => { hideTimer.Stop(); fadeTimer.Start(); };
            fadeTimer.Tick += (s, e) =>
            {
                double o = Opacity - MaxOpacity / 14.0;
                if (o <= 0.02) { fadeTimer.Stop(); Hide(); Opacity = MaxOpacity; }
                else Opacity = o;
            };

            iconFont = PickIconFont();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080;  // WS_EX_TOOLWINDOW (not in Alt-Tab)
                cp.ExStyle |= 0x08000000;  // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000020;  // WS_EX_TRANSPARENT (click-through)
                return cp;
            }
        }

        private static string PickIconFont()
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (var f in fonts.Families)
                    if (f.Name == "Segoe Fluent Icons") return f.Name;
                foreach (var f in fonts.Families)
                    if (f.Name == "Segoe MDL2 Assets") return f.Name;
            }
            return null;
        }

        private void Present(EdgeAction a, double lvl)
        {
            hideTimer.Stop();
            fadeTimer.Stop();
            Opacity = MaxOpacity;
            action = a;
            level = lvl;

            float scale = DeviceDpi / 96f;
            int w = (int)(BaseW * scale), h = (int)(BaseH * scale);
            if (Width != w || Height != h)
            {
                Size = new Size(w, h);
                Region = Region.FromHrgn(Native.CreateRoundRectRgn(0, 0, w + 1, h + 1, (int)(18 * scale), (int)(18 * scale)));
            }

            var wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Left + (wa.Width - w) / 2;
            int y = wa.Bottom - h - (int)(80 * scale);

            if (!Visible)
            {
                Location = new Point(x, y);
                Show();
            }
            else
            {
                Location = new Point(x, y);
            }
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Invalidate();
        }

        private void BeginHide()
        {
            if (!Visible) return;
            hideTimer.Stop();
            hideTimer.Start();
        }

        private string IconGlyph()
        {
            if (action == EdgeAction.Brightness) return "";
            if (level <= 0.001) return "";
            if (level < 0.34) return "";
            if (level < 0.67) return "";
            return "";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            float scale = DeviceDpi / 96f;
            float pad = 16 * scale;

            // icon
            using (var iconF = new Font(iconFont ?? "Segoe UI Symbol", 15f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.White))
            {
                var iconRect = new RectangleF(pad - 4 * scale, 0, 34 * scale, Height);
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(iconFont != null ? IconGlyph() : (action == EdgeAction.Brightness ? "☀" : "♪"), iconF, white, iconRect, sf);
            }

            // percent text
            string pct = ((int)Math.Round(level * 100)) + "%";
            float textW = 48 * scale;
            using (var f = new Font("Segoe UI", 14f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.White))
            {
                var r = new RectangleF(Width - pad - textW, 0, textW, Height);
                var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
                g.DrawString(pct, f, white, r, sf);
            }

            // bar
            float barX = pad + 34 * scale + 6 * scale;
            float barW = Width - barX - pad - textW - 6 * scale;
            float barH = 8 * scale;
            float barY = (Height - barH) / 2f;
            using (var track = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            using (var fill = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            {
                FillPill(g, track, barX, barY, barW, barH);
                float fw = Math.Max(barH, barW * (float)Math.Max(0, Math.Min(1, level)));
                FillPill(g, fill, barX, barY, fw, barH);
            }
        }

        private static void FillPill(Graphics g, Brush b, float x, float y, float w, float h)
        {
            using (var p = new GraphicsPath())
            {
                float d = h;
                p.AddArc(x, y, d, d, 90, 180);
                p.AddArc(x + w - d, y, d, d, 270, 180);
                p.CloseFigure();
                g.FillPath(b, p);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { hideTimer.Dispose(); fadeTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
