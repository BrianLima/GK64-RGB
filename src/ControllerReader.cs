using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Gk64Rgb
{
    /// Watches every connected game controller on its own thread, also while other programs have the focus.
    /// Xbox-style ones are read through XInput, which knows guitars and drums; all others are read directly.
    /// Not through Windows' older joystick interface (winmm): it can bring down the whole app when a controller is unplugged.
    public sealed class ControllerReader : IDisposable
    {
        const int PollMs = 5, ScanMs = 2000, SoonMs = 300, Slots = 4;
        readonly object gate = new object();
        readonly PressMemory presses = new PressMemory();
        readonly Thread thread;
        volatile bool stopping;
        volatile ControllerState current;
        volatile ControllerState[] all = new ControllerState[0];

        sealed class Pad : PadUse { public ControllerState State; public int Slot; public HidPad Hid; public XState Last; public readonly Dictionary<string, Rest> Rests = new Dictionary<string, Rest>(); }
        sealed class Rest { public double Lowest; }

        public ControllerReader()
        {
            thread = new Thread(Loop) { IsBackground = true, Name = "Controllers" };
            thread.Start();
        }

        /// The controller used last, or the first one connected; null when there is none. Replaced as a whole on every reading.
        public ControllerState Current { get { return current; } }

        /// Every connected controller, with what is pressed on it.
        public ControllerState[] All { get { return all; } }

        /// The strongest each input has been since the last call, so that not even the shortest tap is missed.
        public Dictionary<string, double> Take()
        {
            lock (gate) return presses.Take();
        }

        /// Goes up with every new press on the controller in use, so others can tell cheaply whether there is one.
        public int Presses { get { return pressCount; } }
        volatile int pressCount;

        public void Dispose() { stopping = true; thread.Join(1000); }

        void Loop()
        {
            List<Pad> pads = new List<Pad>();
            Pad used = null;
            HashSet<int> unlisted = new HashSet<int>();
            int nextScan = Environment.TickCount;
            using (Pause pause = new Pause()) while (!stopping)
            {
                // Asking for controllers that are not there is slow, so that is done only now and then.
                if (Environment.TickCount - nextScan >= 0) { nextScan = Environment.TickCount + (Scan(pads, unlisted) ? SoonMs : ScanMs); }
                pads.RemoveAll(p => !(p.Hid == null ? ReadXInput(p) : ReadHid(p)));
                used = (Pad)PadUse.Choose(pads, used, Environment.TickCount);
                lock (gate)
                {
                    if (used == null || current == null || current.Id != used.State.Id) presses.Clear();
                    if (used != null) presses.Add(used.State.Inputs);
                    current = used == null ? null : used.State;
                }
                if (used != null && used.Rose) pressCount++;
                all = pads.Select(p => p.State).ToArray();
                pause.Wait(pads.Count > 0 ? PollMs : 100);
            }
            foreach (Pad p in pads) if (p.Hid != null) p.Hid.Dispose();
        }

        /// True when it should be repeated soon, because Windows has not listed a controller yet that XInput already knows.
        static bool Scan(List<Pad> pads, HashSet<int> unlisted)
        {
            bool soon = false;
            List<HidPad.Found> found = HidPad.Find();
            for (int i = 0; i < Slots; i++)
            {
                XState s;
                if (pads.Any(p => p.Hid == null && p.Slot == i) || XInputGetState(i, out s) != 0) continue;
                byte[] caps = new byte[64];
                int vendor = 0, product = 0;
                try { if (XInputGetCapabilitiesEx(1, i, 0, caps) == 0) { vendor = BitConverter.ToUInt16(caps, 20); product = BitConverter.ToUInt16(caps, 22); } }
                catch (EntryPointNotFoundException) { XInputGetCapabilities(i, 0, caps); }
                string id = ControllerNames.IdFor(vendor, product, caps[1], found.Where(x => x.XboxStyle).Select(x => x.Id), pads.Where(p => p.Hid == null).Select(p => p.State.Id), unlisted.Contains(i));
                if (id == null) { unlisted.Add(i); soon = true; continue; }
                unlisted.Remove(i);
                ControllerKind kind = caps[1] == 6 || caps[1] == 7 || caps[1] == 11 ? ControllerKind.Guitar : caps[1] == 8 ? ControllerKind.Drums : ControllerKind.Gamepad;
                string name = kind == ControllerKind.Guitar ? "Guitar" : kind == ControllerKind.Drums ? "Drum kit" : "Xbox controller";
                pads.Add(new Pad { Slot = i, State = new ControllerState { Id = id, Name = name, Kind = kind } });
            }
            foreach (HidPad.Found f in found.Where(x => !x.XboxStyle && !pads.Any(p => p.Hid != null && p.Hid.Path == x.Path)))
            {
                HidPad hid = HidPad.Open(f.Path);
                if (hid != null) pads.Add(new Pad { Hid = hid, State = new ControllerState { Id = f.Id, Name = OemName(f.Id) ?? "Game controller", Kind = ControllerKind.Other } });
            }
            return soon;
        }

        static readonly string[] XButtons = { "Up", "Down", "Left", "Right", "Start", "Back", "LS", "RS", "LB", "RB", null, null, "A", "B", "X", "Y" };

        static bool ReadXInput(Pad p)
        {
            XState s;
            if (XInputGetState(p.Slot, out s) != 0) return false;
            if (p.State.Inputs.Count > 0 && s.SameAs(p.Last)) { p.Unchanged(); return true; }
            p.Last = s;
            Dictionary<string, double> d = new Dictionary<string, double>();
            for (int i = 0; i < 16; i++) if (XButtons[i] != null) d[XButtons[i]] = (s.Buttons >> i) & 1;
            if (p.State.Kind == ControllerKind.Guitar)
            {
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

        static bool ReadHid(Pad p)
        {
            Dictionary<string, double> d = p.Hid.Inputs;
            if (d != null) { if (d == p.State.Inputs) p.Unchanged(); else Update(p, d); return true; }
            p.Hid.Dispose();
            return false;
        }

        static void Update(Pad p, Dictionary<string, double> inputs)
        {
            p.Update(inputs, Environment.TickCount);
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

        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY;
            public bool SameAs(XState o) { return Buttons == o.Buttons && LeftTrigger == o.LeftTrigger && RightTrigger == o.RightTrigger && LeftX == o.LeftX && LeftY == o.LeftY && RightX == o.RightX && RightY == o.RightY; } }
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out XState state);
        [DllImport("xinput1_4.dll")] static extern int XInputGetCapabilities(int slot, int flags, byte[] caps);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern int XInputGetCapabilitiesEx(int one, int slot, int flags, byte[] caps);
    }
}
