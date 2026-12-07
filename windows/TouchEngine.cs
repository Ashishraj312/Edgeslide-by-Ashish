using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EdgeSlide
{
    /// <summary>
    /// Reads finger positions from a Windows Precision Touchpad through Raw Input (HID usage 0x0D/0x05)
    /// and turns edge slides into volume / brightness changes. Mirrors the macOS TouchEngine.
    /// All work happens on the UI thread (WM_INPUT arrives in this window's WndProc).
    /// </summary>
    internal sealed class TouchEngine : NativeWindow, IDisposable
    {
        public enum Zone { Left, Right, Bottom }

        private sealed class Finger
        {
            public ushort Link;
            public bool HasId;
            public int XMin, XMax, YMin, YMax;
        }

        private sealed class Device
        {
            public IntPtr Pre;
            public int ReportLength;
            public readonly List<Finger> Fingers = new List<Finger>();
            public readonly Dictionary<int, PointF> Contacts = new Dictionary<int, PointF>();
            public readonly ushort[] Usages = new ushort[32];
        }

        private readonly Dictionary<IntPtr, Device> devices = new Dictionary<IntPtr, Device>();
        private readonly Timer watchdog = new Timer { Interval = 500 };
        private IntPtr rawBuf = IntPtr.Zero;
        private int rawCap;
        private long lastReportTick;
        private bool anyDown;
        private bool registered;

        // gesture state (same as the macOS version)
        private bool blocked;
        private Zone? zone;
        private EdgeAction action = EdgeAction.Off;
        private bool engaged;
        private float armPos, startPos;
        private double startLevel;

        public TouchEngine()
        {
            watchdog.Tick += (s, e) =>
            {
                // Safety net: if a "finger up" report was ever missed, don't stay stuck mid-gesture.
                if (anyDown && Environment.TickCount64 - lastReportTick > 3000) ResetContacts();
            };
        }

        /// <summary>Start listening. Returns true if at least one Precision Touchpad is connected.</summary>
        public bool Start()
        {
            if (Handle == IntPtr.Zero) CreateHandle(new CreateParams { Caption = "EdgeSlide Input" });

            var rid = new[]
            {
                new Native.RAWINPUTDEVICE
                {
                    UsagePage = Native.PAGE_DIGITIZER,
                    Usage = Native.USAGE_TOUCHPAD,
                    Flags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY,
                    Target = Handle
                }
            };
            registered = Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
            if (!registered)
            {
                Log.Write("RegisterRawInputDevices failed, error " + Marshal.GetLastWin32Error());
                return false;
            }
            watchdog.Start();
            int n = Native.CountTouchpads();
            Log.Write("engine started, precision touchpads found: " + n);
            return n > 0;
        }

        public void Stop()
        {
            watchdog.Stop();
            if (registered)
            {
                var rid = new[]
                {
                    new Native.RAWINPUTDEVICE
                    {
                        UsagePage = Native.PAGE_DIGITIZER,
                        Usage = Native.USAGE_TOUCHPAD,
                        Flags = Native.RIDEV_REMOVE,
                        Target = IntPtr.Zero
                    }
                };
                Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
                registered = false;
            }
            ClearDevices();
            Finish();
            blocked = false;
        }

        public bool Restart()
        {
            Stop();
            return Start();
        }

        public void Dispose()
        {
            Stop();
            if (Handle != IntPtr.Zero) DestroyHandle();
            if (rawBuf != IntPtr.Zero) { Marshal.FreeHGlobal(rawBuf); rawBuf = IntPtr.Zero; }
            watchdog.Dispose();
        }

        // ------------------------------------------------------------------
        // Raw Input plumbing
        // ------------------------------------------------------------------

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT)
            {
                try { HandleInput(m.LParam); }
                catch (Exception ex) { Log.Write("input error: " + ex.Message); }
            }
            else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE)
            {
                Log.Write("input device change");
                ClearDevices();
            }
            base.WndProc(ref m);
        }

        private void ClearDevices()
        {
            foreach (var d in devices.Values)
                if (d != null && d.Pre != IntPtr.Zero) Marshal.FreeHGlobal(d.Pre);
            devices.Clear();
            ResetContacts();
        }

        private void ResetContacts()
        {
            foreach (var d in devices.Values) if (d != null) d.Contacts.Clear();
            anyDown = false;
            Process(new List<PointF>());
        }

        private Device GetDevice(IntPtr hDevice)
        {
            Device d;
            if (devices.TryGetValue(hDevice, out d)) return d;
            d = BuildDevice(hDevice);
            devices[hDevice] = d;  // may be null = "not usable", so we don't retry every report
            return d;
        }

        private Device BuildDevice(IntPtr hDevice)
        {
            uint size = 0;
            Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
            if (size == 0) return null;

            IntPtr pre = Marshal.AllocHGlobal((int)size);
            if (Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, pre, ref size) == uint.MaxValue)
            {
                Marshal.FreeHGlobal(pre);
                return null;
            }

            Native.HIDP_CAPS caps;
            if (Native.HidP_GetCaps(pre, out caps) != Native.HIDP_STATUS_SUCCESS
                || caps.UsagePage != Native.PAGE_DIGITIZER || caps.Usage != Native.USAGE_TOUCHPAD)
            {
                Marshal.FreeHGlobal(pre);
                return null;
            }

            ushort n = caps.NumberInputValueCaps;
            var vc = new Native.HIDP_VALUE_CAPS[n];
            if (Native.HidP_GetValueCaps(Native.HidP_Input, vc, ref n, pre) != Native.HIDP_STATUS_SUCCESS)
            {
                Marshal.FreeHGlobal(pre);
                return null;
            }

            // Each finger slot is its own HID link collection holding X, Y, Contact ID (+ Tip Switch button).
            var byLink = new Dictionary<ushort, Finger>();
            var haveX = new HashSet<ushort>();
            var haveY = new HashSet<ushort>();
            for (int i = 0; i < n; i++)
            {
                var c = vc[i];
                if (c.IsRange != 0) continue;
                Finger f;
                if (!byLink.TryGetValue(c.LinkCollection, out f))
                {
                    f = new Finger { Link = c.LinkCollection };
                    byLink[c.LinkCollection] = f;
                }
                if (c.UsagePage == Native.PAGE_GENERIC_DESKTOP && c.Usage == Native.USAGE_X)
                {
                    f.XMin = c.LogicalMin; f.XMax = c.LogicalMax; haveX.Add(c.LinkCollection);
                }
                else if (c.UsagePage == Native.PAGE_GENERIC_DESKTOP && c.Usage == Native.USAGE_Y)
                {
                    f.YMin = c.LogicalMin; f.YMax = c.LogicalMax; haveY.Add(c.LinkCollection);
                }
                else if (c.UsagePage == Native.PAGE_DIGITIZER && c.Usage == Native.USAGE_CONTACT_ID)
                {
                    f.HasId = true;
                }
            }

            var dev = new Device { Pre = pre, ReportLength = caps.InputReportByteLength };
            foreach (var kv in byLink)
            {
                var f = kv.Value;
                if (haveX.Contains(kv.Key) && haveY.Contains(kv.Key) && f.XMax > f.XMin && f.YMax > f.YMin)
                    dev.Fingers.Add(f);
            }
            dev.Fingers.Sort((a, b) => a.Link.CompareTo(b.Link));

            Log.Write("touchpad ready: report length " + caps.InputReportByteLength + ", finger slots " + dev.Fingers.Count
                      + (dev.Fingers.Count > 0 ? ", X " + dev.Fingers[0].XMin + ".." + dev.Fingers[0].XMax
                                                + ", Y " + dev.Fingers[0].YMin + ".." + dev.Fingers[0].YMax : ""));
            if (dev.Fingers.Count == 0)
            {
                Marshal.FreeHGlobal(pre);
                return null;
            }
            return dev;
        }

        private void HandleInput(IntPtr hRawInput)
        {
            uint hdr = (uint)Marshal.SizeOf<Native.RAWINPUTHEADER>();
            uint size = 0;
            Native.GetRawInputData(hRawInput, Native.RID_INPUT, IntPtr.Zero, ref size, hdr);
            if (size == 0) return;
            if (rawBuf == IntPtr.Zero || rawCap < (int)size)
            {
                if (rawBuf != IntPtr.Zero) Marshal.FreeHGlobal(rawBuf);
                rawCap = (int)size * 2;
                rawBuf = Marshal.AllocHGlobal(rawCap);
            }
            if (Native.GetRawInputData(hRawInput, Native.RID_INPUT, rawBuf, ref size, hdr) != size) return;

            uint type = (uint)Marshal.ReadInt32(rawBuf, 0);
            if (type != Native.RIM_TYPEHID) return;
            IntPtr hDevice = Marshal.ReadIntPtr(rawBuf, 8);

            Device dev = GetDevice(hDevice);
            if (dev == null) return;

            uint sizeHid = (uint)Marshal.ReadInt32(rawBuf, (int)hdr);
            uint count = (uint)Marshal.ReadInt32(rawBuf, (int)hdr + 4);
            if (sizeHid == 0 || count == 0) return;

            IntPtr data = IntPtr.Add(rawBuf, (int)hdr + 8);
            for (uint i = 0; i < count; i++)
                ParseReport(dev, IntPtr.Add(data, (int)(i * sizeHid)), sizeHid);

            lastReportTick = Environment.TickCount64;
            anyDown = dev.Contacts.Count > 0;
            Process(new List<PointF>(dev.Contacts.Values));
        }

        private void ParseReport(Device dev, IntPtr report, uint len)
        {
            foreach (var f in dev.Fingers)
            {
                uint x, y, id = 0;
                if (Native.HidP_GetUsageValue(Native.HidP_Input, Native.PAGE_GENERIC_DESKTOP, f.Link, Native.USAGE_X, out x, dev.Pre, report, len) != Native.HIDP_STATUS_SUCCESS) continue;
                if (Native.HidP_GetUsageValue(Native.HidP_Input, Native.PAGE_GENERIC_DESKTOP, f.Link, Native.USAGE_Y, out y, dev.Pre, report, len) != Native.HIDP_STATUS_SUCCESS) continue;
                if (f.HasId)
                    Native.HidP_GetUsageValue(Native.HidP_Input, Native.PAGE_DIGITIZER, f.Link, Native.USAGE_CONTACT_ID, out id, dev.Pre, report, len);

                bool tip = false;
                uint ul = (uint)dev.Usages.Length;
                if (Native.HidP_GetUsages(Native.HidP_Input, Native.PAGE_DIGITIZER, f.Link, dev.Usages, ref ul, dev.Pre, report, len) == Native.HIDP_STATUS_SUCCESS)
                {
                    for (int i = 0; i < ul; i++)
                        if (dev.Usages[i] == Native.USAGE_TIP_SWITCH) { tip = true; break; }
                }

                int key = f.HasId ? (int)id : f.Link;
                if (tip)
                {
                    // Normalise like the Mac version: x 0 = left, 1 = right; y 0 = bottom, 1 = top.
                    float nx = (x - f.XMin) / (float)(f.XMax - f.XMin);
                    float ny = 1f - (y - f.YMin) / (float)(f.YMax - f.YMin);
                    dev.Contacts[key] = new PointF(nx, ny);
                }
                else if (x != 0 || y != 0)
                {
                    dev.Contacts.Remove(key);  // finger lifted
                }
                // tip off and x == y == 0: an unused slot in this report, ignore it
            }
        }

        // ------------------------------------------------------------------
        // Gesture logic (port of the macOS TouchEngine)
        // ------------------------------------------------------------------

        private void Finish()
        {
            if (engaged) Hud.ScheduleHide();
            engaged = false;
            zone = null;
        }

        private void Process(List<PointF> f)
        {
            var s = Settings.Current;
            if (f.Count == 0) { Finish(); blocked = false; return; }
            if (!s.Enabled) return;
            if (f.Count > 1) { Finish(); blocked = true; return; }  // multi-finger = normal gesture
            if (blocked) return;
            float x = f[0].X, y = f[0].Y;

            if (zone == null)  // first frame of a new touch: decide the zone once
            {
                float e = (float)(s.EdgePercent / 100);
                Zone? z = null;
                if (x <= e) z = Zone.Left;
                else if (x >= 1 - e) z = Zone.Right;
                else if (y <= e) z = Zone.Bottom;
                if (z == null) { blocked = true; return; }

                EdgeAction a = s.ActionFor(z.Value);
                if (a == EdgeAction.Off) { blocked = true; return; }
                zone = z;
                action = a;
                armPos = (z.Value == Zone.Bottom) ? x : y;
                return;
            }

            float pos = (zone.Value == Zone.Bottom) ? x : y;
            if (!engaged)
            {
                if (Math.Abs(pos - armPos) < 0.02f) return;  // wait for a real slide
                if (s.RequireAlt && !Native.AltDown()) { blocked = true; zone = null; return; }

                if (action == EdgeAction.Brightness)
                {
                    startLevel = BrightnessControl.Get();
                    if (BrightnessControl.Supported == false)
                    {
                        Program.Notify("Brightness can't be changed on this display. EdgeSlide only supports the built-in laptop screen, not external monitors.");
                        blocked = true; zone = null; return;
                    }
                }
                else
                {
                    startLevel = Levels.Get(action);
                }
                engaged = true;
                startPos = pos;
            }

            float travel = (float)(0.7 / Math.Max(0.1, s.Sensitivity));
            double lvl = Math.Max(0, Math.Min(1, startLevel + (pos - startPos) / travel));
            Levels.Set(action, lvl);
            Hud.Show(action, lvl);
        }
    }
}
