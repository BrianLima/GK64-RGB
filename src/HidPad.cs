using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Gk64Rgb
{
    /// One game controller read directly: numbered buttons and the direction pad. Being unplugged just ends the reading.
    public sealed class HidPad : IDisposable
    {
        const int Success = 0x00110000, ButtonPage = 9, DesktopPage = 1, HatUsage = 0x39, NamedButtons = 32;

        public sealed class Found { public string Path, Id; public bool XboxStyle; }

        readonly SafeFileHandle handle;
        readonly FileStream stream;
        readonly IntPtr layout; // freed only by the reading thread, once it has stopped using it
        readonly int reportSize, maxButtons, hatMin, hatMax;
        volatile Dictionary<string, double> inputs = Resting();

        public string Path { get; private set; }
        /// How far each input is pressed, or null once the controller is gone.
        public Dictionary<string, double> Inputs { get { return inputs; } }

        HidPad(string path, SafeFileHandle h, IntPtr prepared)
        {
            Path = path; handle = h; layout = prepared;
            byte[] caps = new byte[64];
            if (HidP_GetCaps(layout, caps) == Success) reportSize = BitConverter.ToUInt16(caps, 4);
            maxButtons = HidP_MaxUsageListLength(0, ButtonPage, layout);
            const int entry = 72;
            byte[] hats = new byte[entry * 4];
            ushort count = 4;
            if (HidP_GetSpecificValueCaps(0, DesktopPage, 0, HatUsage, hats, ref count, layout) == Success && count > 0) { hatMin = BitConverter.ToInt32(hats, 40); hatMax = BitConverter.ToInt32(hats, 44); }
            stream = new FileStream(h, FileAccess.Read, 1, true);
            new Thread(Loop) { IsBackground = true, Name = "Controller" }.Start();
        }

        /// Null when the controller cannot be opened, for example because it is just being unplugged.
        public static HidPad Open(string path)
        {
            SafeFileHandle h = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            IntPtr prepared;
            if (h.IsInvalid || !HidD_GetPreparsedData(h, out prepared)) { h.Dispose(); return null; }
            try { return new HidPad(path, h, prepared); }
            catch (Exception) { HidD_FreePreparsedData(prepared); h.Dispose(); return null; } // unplugged between the two
        }

        void Loop()
        {
            try
            {
                byte[] report = new byte[Math.Max(1, reportSize)];
                ushort[] pressed = new ushort[Math.Max(1, maxButtons)];
                while (true)
                {
                    int length = stream.EndRead(stream.BeginRead(report, 0, report.Length, null, null));
                    if (length <= 0) break;
                    int count = pressed.Length, hat;
                    // Controllers may send other kinds of reports in between; those say nothing about buttons.
                    if (HidP_GetUsages(0, ButtonPage, 0, pressed, ref count, layout, report, report.Length) != Success) continue;
                    Dictionary<string, double> d = Resting();
                    for (int i = 0; i < count; i++) d[pressed[i].ToString()] = 1;
                    if (HidP_GetUsageValue(0, DesktopPage, 0, HatUsage, out hat, layout, report, report.Length) == Success) SetHat(d, hat, hatMin, hatMax);
                    inputs = d;
                }
            }
            catch (IOException) { }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (UnauthorizedAccessException) { }
            finally { inputs = null; HidD_FreePreparsedData(layout); }
        }

        static Dictionary<string, double> Resting()
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            for (int i = 1; i <= NamedButtons; i++) d[i.ToString()] = 0;
            SetHat(d, 0, 0, 0);
            return d;
        }

        /// Hat switches count their positions clockwise from up; a value outside the range means released.
        public static void SetHat(Dictionary<string, double> d, int value, int min, int max)
        {
            bool held = max > min && value >= min && value <= max;
            double angle = held ? 2 * Math.PI * (value - min) / (max - min + 1) : 0;
            d["Up"] = held && Math.Cos(angle) > 0.5 ? 1 : 0; d["Down"] = held && Math.Cos(angle) < -0.5 ? 1 : 0;
            d["Right"] = held && Math.Sin(angle) > 0.5 ? 1 : 0; d["Left"] = held && Math.Sin(angle) < -0.5 ? 1 : 0;
        }

        public void Dispose()
        {
            try { if (!handle.IsClosed) CancelIoEx(handle, IntPtr.Zero); } catch (ObjectDisposedException) { }
            stream.Dispose();
        }

        /// Every connected game controller. Windows marks the ones XInput also handles with IG_ in their path.
        public static List<Found> Find()
        {
            List<Found> result = new List<Found>();
            int count = 0, size = Marshal.SizeOf(typeof(RawDevice));
            GetRawInputDeviceList(null, ref count, size);
            RawDevice[] list = new RawDevice[count];
            int got = count == 0 ? 0 : GetRawInputDeviceList(list, ref count, size); // -1 when one was added in between
            for (int i = 0; i < got; i++)
            {
                if (list[i].Type != 2) continue;
                byte[] info = new byte[32];
                BitConverter.GetBytes(info.Length).CopyTo(info, 0);
                int length = info.Length;
                if (GetRawInputDeviceInfo(list[i].Handle, 0x2000000B, info, ref length) <= 0) continue;
                int page = BitConverter.ToUInt16(info, 20), usage = BitConverter.ToUInt16(info, 22);
                if (page != DesktopPage || usage != 4 && usage != 5) continue; // joystick, gamepad
                StringBuilder path = new StringBuilder(512);
                length = path.Capacity;
                if (GetRawInputDeviceInfo(list[i].Handle, 0x20000007, path, ref length) <= 0) continue;
                string s = path.ToString();
                result.Add(new Found { Path = s, XboxStyle = s.IndexOf("IG_", StringComparison.OrdinalIgnoreCase) >= 0, Id = "VID_" + BitConverter.ToInt32(info, 8).ToString("X4") + "&PID_" + BitConverter.ToInt32(info, 12).ToString("X4") });
            }
            return result;
        }

        [StructLayout(LayoutKind.Sequential)] struct RawDevice { public IntPtr Handle; public int Type; }
        [DllImport("user32.dll")] static extern int GetRawInputDeviceList([Out] RawDevice[] list, ref int count, int size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode)] static extern int GetRawInputDeviceInfo(IntPtr h, int cmd, StringBuilder data, ref int size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern int GetRawInputDeviceInfo(IntPtr h, int cmd, byte[] data, ref int size);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, byte[] caps);
        [DllImport("hid.dll")] static extern int HidP_MaxUsageListLength(int type, ushort page, IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort link, ushort usage, byte[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages, ref int count, IntPtr data, byte[] report, int size);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out int value, IntPtr data, byte[] report, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string p, uint a, int s, IntPtr sec, int c, int f, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);
    }
}
