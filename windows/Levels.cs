using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace EdgeSlide
{
    internal static class Levels
    {
        public static double Get(EdgeAction a)
        {
            switch (a)
            {
                case EdgeAction.Volume: return VolumeControl.Get();
                case EdgeAction.Brightness: return BrightnessControl.Get();
                default: return 0;
            }
        }

        public static void Set(EdgeAction a, double v)
        {
            switch (a)
            {
                case EdgeAction.Volume: VolumeControl.Set(v); break;
                case EdgeAction.Brightness: BrightnessControl.Set(v); break;
            }
        }
    }

    // ------------------------------------------------------------------
    // Volume: Windows Core Audio (IAudioEndpointVolume) on the default speaker
    // ------------------------------------------------------------------

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
        [PreserveSig] int VolumeStepUp(ref Guid eventContext);
        [PreserveSig] int VolumeStepDown(ref Guid eventContext);
        [PreserveSig] int QueryHardwareSupport(out uint hardwareSupportMask);
        [PreserveSig] int GetVolumeRange(out float min, out float max, out float increment);
    }

    internal static class VolumeControl
    {
        private static IAudioEndpointVolume endpoint;
        private static Guid context = Guid.Empty;

        private static bool Ensure()
        {
            if (endpoint != null) return true;
            try
            {
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                IMMDevice device;
                // eRender = 0, eMultimedia = 1
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return false;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object o;
                // CLSCTX_ALL = 23
                if (device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return false;
                endpoint = (IAudioEndpointVolume)o;
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("volume init error: " + ex.Message);
                endpoint = null;
                return false;
            }
        }

        public static double Get()
        {
            endpoint = null;  // re-pick the default speaker at the start of every gesture
            if (!Ensure()) return 0;
            float v;
            return endpoint.GetMasterVolumeLevelScalar(out v) == 0 ? v : 0;
        }

        public static void Set(double value)
        {
            if (!Ensure()) return;
            float v = (float)Math.Max(0, Math.Min(1, value));
            if (endpoint.SetMasterVolumeLevelScalar(v, ref context) != 0) { endpoint = null; return; }
            if (v > 0) endpoint.SetMute(false, ref context);  // unmute when raising
        }
    }

    // ------------------------------------------------------------------
    // Brightness: WMI (built-in laptop display only)
    // ------------------------------------------------------------------

    internal static class BrightnessControl
    {
        private static readonly AutoResetEvent Signal = new AutoResetEvent(false);
        private static Thread worker;
        private static int target = -1;
        private static ManagementObject methods;

        /// <summary>null = not checked yet, true/false after the first read.</summary>
        public static bool? Supported { get; private set; }

        public static double Get()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                {
                    foreach (ManagementBaseObject o in s.Get())
                    {
                        Supported = true;
                        return Convert.ToInt32(o["CurrentBrightness"]) / 100.0;
                    }
                }
            }
            catch (Exception ex) { Log.Write("brightness read error: " + ex.Message); }
            Supported = false;
            return 0;
        }

        public static void Set(double value)
        {
            if (Supported == false) return;
            int pct = (int)Math.Round(Math.Max(0, Math.Min(1, value)) * 100);
            Interlocked.Exchange(ref target, Math.Max(1, pct));  // never go fully to 0
            if (worker == null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "EdgeSlide brightness" };
                worker.Start();
            }
            Signal.Set();
        }

        // WMI is slow (tens of ms per call), so it runs on its own thread and only ever applies the newest value.
        private static void Run()
        {
            int applied = -1;
            while (true)
            {
                Signal.WaitOne();
                int t = Volatile.Read(ref target);
                if (t < 0 || t == applied) continue;
                try
                {
                    if (methods == null)
                    {
                        using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                            foreach (ManagementObject o in s.Get()) { methods = o; break; }
                    }
                    if (methods != null)
                    {
                        methods.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)t });
                        applied = t;
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("brightness set error: " + ex.Message);
                    methods = null;
                }
            }
        }
    }
}
