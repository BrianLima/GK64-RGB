using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Gk64Rgb
{
    /// Listens to whatever the default output device is playing (WASAPI loopback) and follows changes of default device.
    /// Audio goes straight to the analyzer and is never stored.
    public sealed class SoundCapture : IDisposable
    {
        public readonly SoundAnalyzer Analyzer = new SoundAnalyzer();
        readonly Thread thread;
        volatile bool stopping;
        volatile string device;

        /// Name of the output being listened to, or null while there is none.
        public string Device { get { return device; } }

        public SoundCapture()
        {
            thread = new Thread(Loop) { IsBackground = true, Name = "Sound" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Dispose() { stopping = true; thread.Join(1000); }

        void Loop()
        {
            while (!stopping)
            {
                try { Listen(); }
                catch (Exception) { } // device unplugged, disabled or none present, which .NET reports in many ways: try again shortly
                device = null;
                for (int i = 0; i < 10 && !stopping; i++) Thread.Sleep(50);
            }
        }

        void Listen()
        {
            IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice output;
            devices.GetDefaultAudioEndpoint(0, 1, out output);
            string id = IdOf(output);
            object o;
            Guid iid = typeof(IAudioClient).GUID;
            output.Activate(ref iid, 23, IntPtr.Zero, out o);
            IAudioClient client = (IAudioClient)o;
            IAudioCaptureClient capture = null;
            try
            {
                IntPtr format;
                client.GetMixFormat(out format);
                int channels = Marshal.ReadInt16(format, 2), rate = Marshal.ReadInt32(format, 4), bits = Marshal.ReadInt16(format, 14);
                try { client.Initialize(0, 0x00020000, 2000000, 0, format, IntPtr.Zero); } // shared, loopback, 200 ms buffer
                finally { Marshal.FreeCoTaskMem(format); }
                iid = typeof(IAudioCaptureClient).GUID;
                client.GetService(ref iid, out o);
                capture = (IAudioCaptureClient)o;
                client.Start();
                device = NameOf(output);
                for (int tick = 1; !stopping; tick++)
                {
                    int frames;
                    for (capture.GetNextPacketSize(out frames); frames > 0; capture.GetNextPacketSize(out frames))
                    {
                        IntPtr data; int flags; long a, b;
                        capture.GetBuffer(out data, out frames, out flags, out a, out b);
                        float[] mono = (flags & 2) != 0 ? new float[frames] : ToMono(data, frames, channels, bits);
                        capture.ReleaseBuffer(frames);
                        Analyzer.Add(mono, frames, rate);
                    }
                    if (tick % 100 == 0)
                    {
                        IMMDevice current;
                        devices.GetDefaultAudioEndpoint(0, 1, out current);
                        if (IdOf(current) != id) return;
                    }
                    Thread.Sleep(10);
                }
            }
            finally { try { client.Stop(); } catch (Exception) { } if (capture != null) Marshal.ReleaseComObject(capture); Marshal.ReleaseComObject(client); }
        }

        static float[] ToMono(IntPtr data, int frames, int channels, int bits)
        {
            float[] mono = new float[frames];
            int n = frames * channels;
            if (bits == 32) // Windows mixes shared audio as 32-bit float
            {
                float[] all = new float[n];
                Marshal.Copy(data, all, 0, n);
                for (int i = 0; i < n; i++) mono[i / channels] += all[i] / channels;
            }
            else if (bits == 16)
            {
                short[] all = new short[n];
                Marshal.Copy(data, all, 0, n);
                for (int i = 0; i < n; i++) mono[i / channels] += all[i] / 32768f / channels;
            }
            return mono;
        }

        static string IdOf(IMMDevice d) { string id; d.GetId(out id); return id; }

        static string NameOf(IMMDevice d)
        {
            IPropertyStore store;
            d.OpenPropertyStore(0, out store);
            PropertyKey key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
            PropVariant v;
            store.GetValue(ref key, out v);
            string name = v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null;
            PropVariantClear(ref v);
            return name ?? "default output";
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropertyKey { public Guid Format; public int Id; }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, A, B, C; public IntPtr Pointer, Pointer2; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate(ref Guid iid, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            void OpenPropertyStore(int access, out IPropertyStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out int n);
            void GetAt(int i, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            void Initialize(int share, int flags, long duration, long period, IntPtr format, IntPtr session);
            void GetBufferSize(out int frames);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out int frames);
            void IsFormatSupported(int share, IntPtr format, out IntPtr closest);
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(out long normal, out long minimum);
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle(IntPtr h);
            void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            void GetBuffer(out IntPtr data, out int frames, out int flags, out long position, out long time);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }
    }
}
