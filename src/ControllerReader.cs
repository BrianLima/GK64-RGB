using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Gk64Rgb
{
    /// Watches every connected game controller on its own thread, also while other programs have the focus.
    /// Xbox-style ones are read through XInput, which knows guitars and drums; all others through the older joystick interface.
    public sealed class ControllerReader : IDisposable
    {
        const int PollMs = 5, ScanMs = 2000, Slots = 4, Joysticks = 16;
        readonly object gate = new object();
        readonly Dictionary<string, double> strongest = new Dictionary<string, double>();
        readonly Thread thread;
        volatile bool stopping;
        volatile ControllerState current;

        sealed class Pad { public ControllerState State; public int Slot; public bool XInput, Active; public readonly Dictionary<string, Rest> Rests = new Dictionary<string, Rest>(); }
        sealed class Rest { public double Lowest; }

        public ControllerReader()
        {
            thread = new Thread(Loop) { IsBackground = true, Name = "Controllers" };
            thread.Start();
        }

        /// The controller used last, or the first one connected; null when there is none. Replaced as a whole on every reading.
        public ControllerState Current { get { return current; } }

        /// The strongest each input has been since the last call, so that not even the shortest tap is missed.
        public Dictionary<string, double> Take()
        {
            lock (gate)
            {
                Dictionary<string, double> result = new Dictionary<string, double>(strongest);
                strongest.Clear();
                return result;
            }
        }

        public void Dispose() { stopping = true; thread.Join(1000); }

        void Loop()
        {
            List<Pad> pads = new List<Pad>();
            Pad used = null;
            int nextScan = Environment.TickCount;
            while (!stopping)
            {
                // Asking for controllers that are not there is slow, so that is done only now and then.
                if (Environment.TickCount - nextScan >= 0) { Scan(pads); nextScan = Environment.TickCount + ScanMs; }
                pads.RemoveAll(p => !(p.XInput ? ReadXInput(p) : ReadJoystick(p)));
                Pad pressed = pads.FirstOrDefault(p => p.Active);
                if (pressed != null && (used == null || !used.Active)) used = pressed;
                if (used == null || !pads.Contains(used)) used = pads.FirstOrDefault();
                lock (gate)
                {
                    if (used == null || current == null || current.Id != used.State.Id) strongest.Clear();
                    if (used != null)
                        foreach (KeyValuePair<string, double> i in used.State.Inputs) { double before; strongest.TryGetValue(i.Key, out before); strongest[i.Key] = Math.Max(before, i.Value); }
                    current = used == null ? null : used.State;
                }
                Thread.Sleep(pads.Count > 0 ? PollMs : 100);
            }
        }

        static void Scan(List<Pad> pads)
        {
            List<string> xboxStyle = XInputIds();
            for (int i = 0; i < Slots; i++)
            {
                XState s;
                if (pads.Any(p => p.XInput && p.Slot == i) || XInputGetState(i, out s) != 0) continue;
                byte[] caps = new byte[64];
                int vendor = 0, product = 0;
                try { if (XInputGetCapabilitiesEx(1, i, 0, caps) == 0) { vendor = BitConverter.ToUInt16(caps, 20); product = BitConverter.ToUInt16(caps, 22); } }
                catch (EntryPointNotFoundException) { XInputGetCapabilities(i, 0, caps); }
                string prefix = "VID_" + vendor.ToString("X4") + "&PID_";
                // Some report no product number here, though Windows lists one.
                string id = product != 0 ? prefix + product.ToString("X4") : xboxStyle.FirstOrDefault(x => x.StartsWith(prefix)) ?? "XINPUT_" + caps[1];
                ControllerKind kind = caps[1] == 6 || caps[1] == 7 || caps[1] == 11 ? ControllerKind.Guitar : caps[1] == 8 ? ControllerKind.Drums : ControllerKind.Gamepad;
                string name = kind == ControllerKind.Guitar ? "Guitar" : kind == ControllerKind.Drums ? "Drum kit" : "Xbox controller";
                pads.Add(new Pad { XInput = true, Slot = i, State = new ControllerState { Id = id, Name = name, Kind = kind } });
            }
            for (int i = 0; i < Joysticks; i++)
            {
                byte[] caps = new byte[728];
                if (pads.Any(p => !p.XInput && p.Slot == i) || joyGetDevCaps(new IntPtr(i), caps, caps.Length) != 0) continue;
                string id = "VID_" + BitConverter.ToUInt16(caps, 0).ToString("X4") + "&PID_" + BitConverter.ToUInt16(caps, 2).ToString("X4");
                JoyInfo j = JoyInfo.New();
                if (xboxStyle.Contains(id) || joyGetPosEx(i, ref j) != 0) continue; // Xbox-style ones show up here a second time
                pads.Add(new Pad { Slot = i, State = new ControllerState { Id = id, Name = OemName(id) ?? "Game controller", Kind = ControllerKind.Other } });
            }
        }

        static readonly string[] XButtons = { "Up", "Down", "Left", "Right", "Start", "Back", "LS", "RS", "LB", "RB", null, null, "A", "B", "X", "Y" };

        static bool ReadXInput(Pad p)
        {
            XState s;
            if (XInputGetState(p.Slot, out s) != 0) return false;
            Dictionary<string, double> d = new Dictionary<string, double>();
            for (int i = 0; i < 16; i++) if (XButtons[i] != null) d[XButtons[i]] = (s.Buttons >> i) & 1;
            if (p.State.Kind == ControllerKind.Guitar)
            {
                d["Strum"] = Math.Max(d["Up"], d["Down"]);
                d["Whammy"] = FromRest(p, "Whammy", s.RightX / 32767.0);
                d["Tilt"] = FromRest(p, "Tilt", s.RightY / 32767.0);
            }
            else if (p.State.Kind == ControllerKind.Gamepad)
            {
                d["LT"] = s.LeftTrigger / 255.0; d["RT"] = s.RightTrigger / 255.0;
                Stick(d, "LX", s.LeftX / 32767.0); Stick(d, "LY", s.LeftY / 32767.0); Stick(d, "RX", s.RightX / 32767.0); Stick(d, "RY", s.RightY / 32767.0);
            }
            Update(p, d);
            return true;
        }

        static bool ReadJoystick(Pad p)
        {
            JoyInfo j = JoyInfo.New();
            if (joyGetPosEx(p.Slot, ref j) != 0) return false;
            Dictionary<string, double> d = new Dictionary<string, double>();
            for (int i = 0; i < 32; i++) d[(i + 1).ToString()] = (j.Buttons >> i) & 1;
            bool hat = j.Pov < 36000;
            double angle = j.Pov / 100.0 * Math.PI / 180;
            d["Up"] = hat && Math.Cos(angle) > 0.5 ? 1 : 0; d["Down"] = hat && Math.Cos(angle) < -0.5 ? 1 : 0;
            d["Right"] = hat && Math.Sin(angle) > 0.5 ? 1 : 0; d["Left"] = hat && Math.Sin(angle) < -0.5 ? 1 : 0;
            Update(p, d);
            return true;
        }

        static void Update(Pad p, Dictionary<string, double> inputs)
        {
            p.Active = inputs.Any(i => i.Value > 0.5);
            p.State = new ControllerState { Id = p.State.Id, Name = p.State.Name, Kind = p.State.Kind, Inputs = inputs };
        }

        static double DeadZone(double v) { return Math.Max(0, Math.Min(1, (v - 0.2) / 0.8)); }
        static void Stick(Dictionary<string, double> d, string axis, double v) { d[axis + "+"] = DeadZone(v); d[axis + "-"] = DeadZone(-v); }

        /// Whammy bars and tilt sensors rest at different values on different guitars, so the lowest value seen counts as rest.
        static double FromRest(Pad p, string axis, double v)
        {
            Rest r;
            if (!p.Rests.TryGetValue(axis, out r)) p.Rests[axis] = r = new Rest { Lowest = v };
            r.Lowest = Math.Min(r.Lowest, v);
            return r.Lowest > 0.9 ? 0 : DeadZone((v - r.Lowest) / (1 - r.Lowest));
        }

        /// Ids of the connected controllers that XInput also handles; Windows marks those with IG_ in their path.
        static List<string> XInputIds()
        {
            int count = 0, size = Marshal.SizeOf(typeof(RawDevice));
            GetRawInputDeviceList(null, ref count, size);
            RawDevice[] list = new RawDevice[count];
            List<string> ids = new List<string>();
            if (count == 0 || GetRawInputDeviceList(list, ref count, size) < 0) return ids;
            foreach (RawDevice d in list.Where(x => x.Type == 2))
            {
                StringBuilder path = new StringBuilder(512);
                int length = path.Capacity;
                if (GetRawInputDeviceInfo(d.Handle, 0x20000007, path, ref length) <= 0) continue;
                string s = path.ToString().ToUpperInvariant();
                int at = s.IndexOf("VID_");
                if (at >= 0 && s.Length >= at + 17 && s.Contains("IG_")) ids.Add(s.Substring(at, 17));
            }
            return ids;
        }

        static string OemName(string id)
        {
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                using (RegistryKey k = root.OpenSubKey(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\" + id))
                {
                    string name = k == null ? null : k.GetValue("OEMName") as string;
                    if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
                }
            return null;
        }

        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }
        [StructLayout(LayoutKind.Sequential)] struct RawDevice { public IntPtr Handle; public int Type; }
        [StructLayout(LayoutKind.Sequential)]
        struct JoyInfo
        {
            public int Size, Flags; public uint X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
            public static JoyInfo New() { return new JoyInfo { Size = Marshal.SizeOf(typeof(JoyInfo)), Flags = 0xFF }; }
        }
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out XState state);
        [DllImport("xinput1_4.dll")] static extern int XInputGetCapabilities(int slot, int flags, byte[] caps);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern int XInputGetCapabilitiesEx(int one, int slot, int flags, byte[] caps);
        [DllImport("winmm.dll", EntryPoint = "joyGetDevCapsW")] static extern int joyGetDevCaps(IntPtr id, byte[] caps, int size);
        [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JoyInfo info);
        [DllImport("user32.dll")] static extern int GetRawInputDeviceList([Out] RawDevice[] list, ref int count, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetRawInputDeviceInfo(IntPtr h, int cmd, StringBuilder data, ref int size);
    }
}
