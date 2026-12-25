using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Gk64Rgb
{
    /// Reports key presses from the GK64 only, for the ripple effect. Presses are used for animation and never stored.
    public sealed class KeyWatcher
    {
        const int WmInput = 0x00FF, HeaderSize = 24;
        readonly Dictionary<IntPtr, bool> isOurs = new Dictionary<IntPtr, bool>();
        readonly HashSet<Key> held = new HashSet<Key>();
        public event Action<Key> Pressed;

        public void Attach(IntPtr window)
        {
            Device d = new Device { UsagePage = 1, Usage = 6, Flags = 0x100, Window = window }; // keyboards, also in background
            RegisterRawInputDevices(new[] { d }, 1, Marshal.SizeOf(typeof(Device)));
        }

        public void HandleMessage(int message, IntPtr lParam)
        {
            if (message != WmInput) return;
            byte[] data = new byte[64];
            int size = data.Length;
            if (GetRawInputData(lParam, 0x10000003, data, ref size, HeaderSize) <= 0 || BitConverter.ToInt32(data, 0) != 1) return;
            if (!IsOurs(new IntPtr(BitConverter.ToInt64(data, 8)))) return;
            int flags = BitConverter.ToUInt16(data, HeaderSize + 2);
            Key key = Layout.FromScanCode(BitConverter.ToUInt16(data, HeaderSize), (flags & 2) != 0);
            if (key == null) return;
            if ((flags & 1) != 0) held.Remove(key);
            else if (held.Add(key) && Pressed != null) Pressed(key);
        }

        bool IsOurs(IntPtr device)
        {
            bool ours;
            if (!isOurs.TryGetValue(device, out ours))
            {
                StringBuilder name = new StringBuilder(512);
                int size = name.Capacity;
                GetRawInputDeviceInfo(device, 0x20000007, name, ref size);
                isOurs[device] = ours = name.ToString().IndexOf("VID_1EA7&PID_0907", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return ours;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Device { public ushort UsagePage, Usage; public int Flags; public IntPtr Window; }
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] d, int n, int size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, int cmd, byte[] data, ref int size, int header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetRawInputDeviceInfo(IntPtr h, int cmd, StringBuilder data, ref int size);
    }
}
