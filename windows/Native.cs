using System;
using System.Runtime.InteropServices;

namespace EdgeSlide
{
    /// <summary>Win32 Raw Input + HID parser P/Invokes used to read Windows Precision Touchpad contacts.</summary>
    internal static class Native
    {
        public const int WM_INPUT = 0x00FF;
        public const int WM_INPUT_DEVICE_CHANGE = 0x00FE;

        public const uint RID_INPUT = 0x10000003;
        public const uint RIDI_PREPARSEDDATA = 0x20000005;
        public const uint RIDI_DEVICEINFO = 0x2000000B;
        public const uint RIM_TYPEHID = 2;

        public const uint RIDEV_REMOVE = 0x00000001;
        public const uint RIDEV_INPUTSINK = 0x00000100;
        public const uint RIDEV_DEVNOTIFY = 0x00002000;

        public const int HIDP_STATUS_SUCCESS = 0x00110000;
        public const int HidP_Input = 0;

        public const ushort PAGE_GENERIC_DESKTOP = 0x01;
        public const ushort PAGE_DIGITIZER = 0x0D;
        public const ushort USAGE_TOUCHPAD = 0x05;
        public const ushort USAGE_X = 0x30;
        public const ushort USAGE_Y = 0x31;
        public const ushort USAGE_TIP_SWITCH = 0x42;
        public const ushort USAGE_CONTACT_ID = 0x51;

        // ---------------- Raw Input ----------------

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE
        {
            public ushort UsagePage;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        public static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, IntPtr data, ref uint size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[] list, ref uint count, uint size);

        // ---------------- HID parser (hid.dll) ----------------

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        // 72 bytes, matches the native HIDP_VALUE_CAPS layout.
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;
            public byte IsAlias;
            public ushort BitField;
            public ushort LinkCollection;
            public ushort LinkUsage;
            public ushort LinkUsagePage;
            public byte IsRange;
            public byte IsStringRange;
            public byte IsDesignatorRange;
            public byte IsAbsolute;
            public byte HasNull;
            public byte Reserved;
            public ushort BitSize;
            public ushort ReportCount;
            public ushort Reserved2a, Reserved2b, Reserved2c, Reserved2d, Reserved2e;
            public uint UnitsExp;
            public uint Units;
            public int LogicalMin;
            public int LogicalMax;
            public int PhysicalMin;
            public int PhysicalMax;
            // union: NotRange.Usage / Range.UsageMin  (+ the rest of the 16-byte union)
            public ushort Usage;
            public ushort UsageMaxOrReserved;
            public ushort U2, U3, U4, U5, U6, U7;
        }

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS caps);

        [DllImport("hid.dll")]
        public static extern int HidP_GetValueCaps(int reportType, [Out] HIDP_VALUE_CAPS[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage,
            out uint usageValue, IntPtr preparsedData, IntPtr report, uint reportLength);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection,
            [Out] ushort[] usageList, ref uint usageLength, IntPtr preparsedData, IntPtr report, uint reportLength);

        // ---------------- misc user32 / gdi32 ----------------

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;

        public static bool AltDown() { return (GetAsyncKeyState(0x12) & 0x8000) != 0; }  // VK_MENU

        /// <summary>Number of Windows Precision Touchpads (HID digitizer / touchpad) currently connected.</summary>
        public static int CountTouchpads()
        {
            try
            {
                uint count = 0;
                uint sz = (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>();
                if (GetRawInputDeviceList(null, ref count, sz) != 0 || count == 0) return 0;
                var list = new RAWINPUTDEVICELIST[count];
                uint got = GetRawInputDeviceList(list, ref count, sz);
                if (got == uint.MaxValue) return 0;

                int n = 0;
                for (int i = 0; i < got; i++)
                {
                    if (list[i].dwType != RIM_TYPEHID) continue;
                    IntPtr buf = Marshal.AllocHGlobal(32);
                    try
                    {
                        uint bsz = 32;
                        Marshal.WriteInt32(buf, 0, 32);  // cbSize
                        if (GetRawInputDeviceInfo(list[i].hDevice, RIDI_DEVICEINFO, buf, ref bsz) == uint.MaxValue) continue;
                        ushort page = (ushort)Marshal.ReadInt16(buf, 20);   // RID_DEVICE_INFO_HID.usUsagePage
                        ushort usage = (ushort)Marshal.ReadInt16(buf, 22);  // RID_DEVICE_INFO_HID.usUsage
                        if (page == PAGE_DIGITIZER && usage == USAGE_TOUCHPAD) n++;
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
                return n;
            }
            catch (Exception ex)
            {
                Log.Write("CountTouchpads error: " + ex.Message);
                return 0;
            }
        }
    }
}
