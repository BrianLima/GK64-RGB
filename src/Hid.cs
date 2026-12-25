using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Gk64Rgb
{
    /// Thin wrapper over the Windows HID API: find the control interface, open it, exchange reports.
    public sealed class HidPort : IDisposable
    {
        readonly SafeFileHandle handle;
        readonly FileStream stream;

        HidPort(SafeFileHandle h)
        {
            handle = h;
            // Buffer size 1 disables FileStream buffering, which would otherwise hold each report until the next write.
            stream = new FileStream(h, FileAccess.ReadWrite, 1, true);
        }

        /// Paths of GK6X control interfaces (the one with 65-byte reports both ways).
        public static List<string> Find()
        {
            List<string> found = new List<string>();
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12); // present | interface
            if (set == new IntPtr(-1)) return found;
            try
            {
                InterfaceData d = new InterfaceData();
                d.Size = Marshal.SizeOf(typeof(InterfaceData));
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref d); i++)
                {
                    int size;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out size, IntPtr.Zero);
                    IntPtr buf = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, size, out size, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (path.IndexOf("vid_1ea7&pid_0907", StringComparison.OrdinalIgnoreCase) >= 0 && IsControl(path))
                            found.Add(path);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return found;
        }

        static bool IsControl(string path)
        {
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                IntPtr prep;
                if (h.IsInvalid || !HidD_GetPreparsedData(h, out prep)) return false;
                byte[] caps = new byte[64];
                HidP_GetCaps(prep, caps);
                HidD_FreePreparsedData(prep);
                return BitConverter.ToUInt16(caps, 4) == Protocol.ReportSize && BitConverter.ToUInt16(caps, 6) == Protocol.ReportSize;
            }
        }

        public static HidPort Open(string path)
        {
            SafeFileHandle h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h.IsInvalid) throw new IOException("Could not open the keyboard (error " + Marshal.GetLastWin32Error() + ")");
            return new HidPort(h);
        }

        public void Write(byte[] report)
        {
            IAsyncResult a = stream.BeginWrite(report, 0, report.Length, null, null);
            if (!a.AsyncWaitHandle.WaitOne(1000)) { CancelIoEx(handle, IntPtr.Zero); throw new IOException("Keyboard write timed out"); }
            stream.EndWrite(a);
        }

        /// Blocks until a report arrives; throws once the port is closed or unplugged.
        public byte[] Read()
        {
            byte[] r = new byte[Protocol.ReportSize];
            stream.EndRead(stream.BeginRead(r, 0, r.Length, null, null));
            return r;
        }

        public void Dispose()
        {
            if (!handle.IsClosed) CancelIoEx(handle, IntPtr.Zero);
            stream.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, byte[] caps);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr i, ref Guid g, int n, ref InterfaceData d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref InterfaceData d, IntPtr b, int size, out int need, IntPtr i);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string p, uint a, int s, IntPtr sec, int c, int f, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);
    }
}
