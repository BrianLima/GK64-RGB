using System;
using System.Collections.Generic;
using System.Linq;

namespace Gk64Rgb
{
    public enum ControllerKind { Other, Gamepad, Guitar, Drums }
    /// What a controller button does to its keys. Saved as numbers: only ever add to the end.
    public enum ButtonAction { Color, Brightness }

    /// What a connected controller is and how far each of its inputs is pressed, 0..1.
    public sealed class ControllerState
    {
        public string Id, Name;
        public ControllerKind Kind;
        public Dictionary<string, double> Inputs = new Dictionary<string, double>();
    }

    /// The keys one controller button lights, and how.
    public sealed class ButtonLight
    {
        public string Input { get; set; }
        public List<string> Keys { get; set; }
        public ButtonAction Action { get; set; }
        public string Color { get; set; }
        /// Brightness of the keys while pressed and while not, for ButtonAction.Brightness.
        public int Pressed { get; set; }
        public int Released { get; set; }
        /// How long the brightness takes from one to the other, both ways.
        public int TransitionMs { get; set; }
        public const int MaxTransitionMs = 2000;
        public ButtonLight() { Keys = new List<string>(); Color = "#00B4FF"; Pressed = 100; Released = 25; TransitionMs = 150; }
    }

    /// The buttons set up for one controller, kept under its id so they come back whenever it is connected.
    public sealed class ControllerMap
    {
        public string Name { get; set; }
        public ControllerKind Kind { get; set; }
        public List<ButtonLight> Buttons { get; set; }
        public ControllerMap() { Name = "Controller"; Buttons = new List<ButtonLight>(); }

        public ControllerMap Clone()
        {
            return new ControllerMap { Name = Name, Kind = Kind, Buttons = Buttons.Select(b => new ButtonLight { Input = b.Input, Keys = b.Keys.ToList(), Action = b.Action, Color = b.Color, Pressed = b.Pressed, Released = b.Released, TransitionMs = b.TransitionMs }).ToList() };
        }

        /// What a controller starts with: its colored buttons side by side across the keyboard, or nothing if its buttons are unknown.
        public static ControllerMap For(ControllerState s)
        {
            ControllerMap m = new ControllerMap { Name = s.Name ?? "Controller", Kind = s.Kind };
            string[] inputs = s.Kind == ControllerKind.Guitar ? new[] { "A", "B", "Y", "X", "LB" } : s.Kind == ControllerKind.Drums ? new[] { "B", "Y", "X", "RB", "A" } : s.Kind == ControllerKind.Gamepad ? new[] { "X", "A", "Y", "B" } : new string[0];
            for (int i = 0; i < inputs.Length; i++)
                m.Buttons.Add(new ButtonLight { Input = inputs[i], Color = ControllerNames.ColourOf(inputs[i]), Keys = Layout.Keys.Where(k => (int)(k.CentreX / Layout.Width * inputs.Length) == i).Select(k => k.Id).ToList() });
            return m;
        }

        internal void Repair()
        {
            ButtonLight fresh = new ButtonLight();
            Rgb c;
            if (string.IsNullOrWhiteSpace(Name)) Name = "Controller";
            if (!Enum.IsDefined(typeof(ControllerKind), Kind)) Kind = ControllerKind.Other;
            Buttons = (Buttons ?? new List<ButtonLight>()).Where(b => b != null && !string.IsNullOrEmpty(b.Input)).ToList();
            foreach (ButtonLight b in Buttons)
            {
                if (!Enum.IsDefined(typeof(ButtonAction), b.Action)) b.Action = ButtonAction.Color;
                if (!Colour.TryParse(b.Color, out c)) b.Color = fresh.Color;
                b.Pressed = Math.Max(0, Math.Min(100, b.Pressed)); b.Released = Math.Max(0, Math.Min(100, b.Released));
                b.TransitionMs = Math.Max(0, Math.Min(ButtonLight.MaxTransitionMs, b.TransitionMs));
                b.Keys = (b.Keys ?? fresh.Keys).Where(k => k != null && Layout.ById(k) != null).Distinct().ToList();
            }
        }
    }

    public static class ControllerNames
    {
        static readonly Dictionary<string, string> Guitar = new Dictionary<string, string> { { "A", "Green" }, { "B", "Red" }, { "Y", "Yellow" }, { "X", "Blue" }, { "LB", "Orange" }, { "Up", "Strum up" }, { "Down", "Strum down" }, { "Back", "Star power" } };
        static readonly Dictionary<string, string> Drums = new Dictionary<string, string> { { "A", "Green" }, { "B", "Red" }, { "Y", "Yellow" }, { "X", "Blue" }, { "RB", "Orange" }, { "LB", "Kick pedal" } };
        static readonly Dictionary<string, string> Plain = new Dictionary<string, string> { { "Up", "D-pad up" }, { "Down", "D-pad down" }, { "Left", "D-pad left" }, { "Right", "D-pad right" }, { "LS", "Left stick press" }, { "RS", "Right stick press" }, { "LT", "Left trigger" }, { "RT", "Right trigger" },
            { "LX-", "Left stick left" }, { "LX+", "Left stick right" }, { "LY-", "Left stick down" }, { "LY+", "Left stick up" }, { "RX-", "Right stick left" }, { "RX+", "Right stick right" }, { "RY-", "Right stick down" }, { "RY+", "Right stick up" } };

        /// What people call an input: XInput letters become fret and pad colors, and the numbers of other controllers "Button n".
        public static string Of(ControllerKind kind, string input)
        {
            string name; int number;
            if (kind == ControllerKind.Guitar && Guitar.TryGetValue(input, out name) || kind == ControllerKind.Drums && Drums.TryGetValue(input, out name) || Plain.TryGetValue(input, out name)) return name;
            return int.TryParse(input, out number) ? "Button " + number : input;
        }

        /// The id an Xbox-style controller's buttons are saved under. Some report no product number (0), though Windows lists one.
        /// Null means it is not listed yet: ask again a little later, and the last time with settle.
        public static string IdFor(int vendor, int product, int kind, IEnumerable<string> listed, IEnumerable<string> taken, bool settle)
        {
            string prefix = "VID_" + vendor.ToString("X4") + "&PID_";
            if (product != 0) return prefix + product.ToString("X4");
            List<string> free = listed.Where(id => id.StartsWith(prefix)).ToList();
            foreach (string id in taken) free.Remove(id);
            return free.FirstOrDefault() ?? (settle || vendor == 0 ? "XINPUT_" + kind : null);
        }

        public static string ColourOf(string input)
        {
            switch (input) { case "A": return "#00FF20"; case "B": return "#FF0000"; case "Y": return "#FFC800"; case "X": return "#0050FF"; case "LB": case "RB": return "#FF5000"; default: return "#00B4FF"; }
        }
    }

    /// Whether a controller is being played, judged by presses rather than by what is on: some have switches that stay on.
    public class PadUse
    {
        const int StuckMs = 2000;
        Dictionary<string, double> before;
        int? lastPress;
        bool active;
        /// Something went from released to pressed in the latest reading.
        public bool Rose { get; private set; }

        static bool Counts(KeyValuePair<string, double> i) { return i.Value > 0.5 && i.Key != "Tilt"; } // a guitar standing upright is not being played

        /// Times are in milliseconds.
        public void Update(Dictionary<string, double> inputs, int now)
        {
            double was;
            active = inputs.Any(Counts);
            Rose = active && before != null && inputs.Any(i => Counts(i) && !(before.TryGetValue(i.Key, out was) && was > 0.5));
            if (Rose) lastPress = now;
            before = inputs;
        }

        /// The latest reading was the same as the one before.
        public void Unchanged() { Rose = false; }

        /// The controller to follow: the one in use until another is pressed while it is idle, or the first one if there is none.
        public static PadUse Choose(IEnumerable<PadUse> all, PadUse used, int now)
        {
            if (used != null && !all.Contains(used)) used = null;
            PadUse pressed = all.FirstOrDefault(p => p != used && p.Rose);
            if (used == null) return pressed ?? all.FirstOrDefault();
            bool busy = used.active && used.lastPress != null && now - used.lastPress.Value < StuckMs;
            return pressed != null && !busy ? pressed : used;
        }
    }

    /// Collects readings of a controller until the lights ask for them.
    public sealed class PressMemory
    {
        readonly Dictionary<string, double> strongest = new Dictionary<string, double>();
        Dictionary<string, double> latest = new Dictionary<string, double>();

        public void Add(Dictionary<string, double> inputs)
        {
            latest = inputs;
            foreach (KeyValuePair<string, double> i in inputs) { double before; strongest.TryGetValue(i.Key, out before); strongest[i.Key] = Math.Max(before, i.Value); }
        }

        public void Clear() { strongest.Clear(); latest = new Dictionary<string, double>(); }

        /// The strongest each input has been since the last call, so that not even the shortest tap is missed.
        /// Without a new reading in between, what was held then is still held.
        public Dictionary<string, double> Take()
        {
            Dictionary<string, double> result = new Dictionary<string, double>(strongest.Count > 0 ? strongest : latest);
            strongest.Clear();
            return result;
        }
    }

    /// One line in the list of controllers.
    public sealed class ControllerEntry
    {
        public string Id, Name;
        public bool Connected, InUse;
        public string Status { get { return InUse ? "In use" : Connected ? "Connected" : "Not connected"; } }

        /// Connected controllers first, then the remembered ones that are not connected.
        public static List<ControllerEntry> List(IList<ControllerState> connected, ControllerState used, IDictionary<string, ControllerMap> saved)
        {
            List<ControllerEntry> all = new List<ControllerEntry>();
            foreach (IGrouping<string, ControllerState> same in connected.GroupBy(c => c.Id))
                all.Add(new ControllerEntry { Id = same.Key, Name = same.First().Name + (same.Count() > 1 ? " (" + same.Count() + ")" : ""), Connected = true, InUse = used != null && used.Id == same.Key });
            foreach (KeyValuePair<string, ControllerMap> m in saved.OrderBy(m => m.Value.Name, StringComparer.OrdinalIgnoreCase))
                if (!all.Any(e => e.Id == m.Key)) all.Add(new ControllerEntry { Id = m.Key, Name = m.Value.Name });
            foreach (IGrouping<string, ControllerEntry> clash in all.GroupBy(e => e.Name).Where(g => g.Count() > 1).ToList())
                foreach (ControllerEntry e in clash) e.Name += " " + e.Id.Replace("VID_", "").Replace("&PID_", ":");
            return all;
        }
    }

    /// Draws the controller effect: the chosen background with the keys of pressed buttons on top.
    public sealed class ControllerLayer
    {
        const double FadeSeconds = 0.12; // short enough for fast notes, long enough to see a brief tap
        static readonly Press[] None = new Press[0];
        readonly Dictionary<string, double> levels = new Dictionary<string, double>();
        /// Brightness buttons: how far each has moved towards pressed, and how far it still has to go before it may return.
        sealed class Slide { public double Level, Goal; }
        readonly Dictionary<string, Slide> slides = new Dictionary<string, Slide>();
        double phase;
        readonly Dictionary<string, double> held = new Dictionary<string, double>();
        const double Press = 0.3; // how much further than a moment ago counts as a new press

        /// Lights of the buttons pressed since the previous call, which should not have to wait for the background. Null for none.
        public bool[] Urgent { get; private set; }

        /// Place of each key in its row, shifted by one from row to row.
        static readonly Dictionary<Key, int> Turns = Layout.Keys.GroupBy(k => k.Y).SelectMany(row => row.OrderBy(k => k.X).Select((k, i) => new { Key = k, Turn = i + (int)(row.Key / 56) })).ToDictionary(x => x.Key, x => x.Turn);

        public static readonly EffectKind[] Choices = { EffectKind.Rainbow, EffectKind.Wave, EffectKind.Cycle, EffectKind.Breathing, EffectKind.Twinkle, EffectKind.Rain, EffectKind.Fire, EffectKind.Solid, EffectKind.PerKey, EffectKind.SoundBars, EffectKind.SoundPulse };

        /// The profile as the effect behind the buttons sees it, or null when there is none.
        public static Profile Background(Profile p)
        {
            if (p.Effect != EffectKind.Controller || p.BehindButtons == null) return null;
            Profile behind = p.Showing(p.BehindButtons.Value);
            behind.Brightness = p.Speed;
            return behind;
        }

        /// Call once per frame with the time since the previous call. map and inputs are null while no controller is connected.
        /// background is the finished picture behind the buttons if it needs more than a profile, as sound effects do.
        public Rgb[] Apply(Profile p, ControllerMap map, IDictionary<string, double> inputs, double elapsed, Rgb[] background = null)
        {
            Rgb[] frame = new Rgb[Protocol.LedCount];
            Rgb black = new Rgb();
            Urgent = null;
            Profile behind = background == null ? Background(p) : null;
            if (background != null) frame = (Rgb[])background.Clone();
            else if (behind != null)
            {
                phase += elapsed * Effects.CyclesPerSecond(behind.Speed);
                frame = Effects.Render(behind, phase, None);
            }
            if (map == null) return frame;

            foreach (ButtonLight b in map.Buttons)
            {
                double now, before;
                if (inputs == null || !inputs.TryGetValue(b.Input, out now)) now = 0;
                held.TryGetValue(b.Input, out before);
                if (now - before >= Press) MarkUrgent(b.Keys);
                levels.TryGetValue(b.Input, out before);
                if (b.Action == ButtonAction.Color) levels[b.Input] = Math.Max(now, before - elapsed / FadeSeconds);
                else
                {
                    Slide s;
                    if (!slides.TryGetValue(b.Input, out s)) slides[b.Input] = s = new Slide();
                    // A tap shorter than the transition still goes all the way before it returns.
                    s.Goal = s.Level >= s.Goal ? now : Math.Max(s.Goal, now);
                    double step = b.TransitionMs <= 0 ? 1 : elapsed * 1000 / b.TransitionMs;
                    s.Level += Math.Max(-step, Math.Min(step, s.Goal - s.Level));
                }
            }
            foreach (ButtonLight b in map.Buttons) { double now; held[b.Input] = inputs != null && inputs.TryGetValue(b.Input, out now) ? now : 0; }
            List<ButtonLight> lit = map.Buttons.Where(b => b.Action == ButtonAction.Color && levels[b.Input] > 0).ToList();
            List<ButtonLight> dimmers = map.Buttons.Where(b => b.Action == ButtonAction.Brightness).ToList();
            foreach (Key k in Layout.Keys)
            {
                List<ButtonLight> mine = lit.Where(b => b.Keys.Contains(k.Id)).ToList();
                if (mine.Count > 0)
                {
                    // Buttons that share keys take turns across them, so all of them stay visible.
                    ButtonLight b = mine[Turns[k] % mine.Count];
                    frame[k.Led] = Colour.Mix(frame[k.Led], Colour.Mix(black, Colour.Parse(b.Color), p.Brightness / 100.0), levels[b.Input]);
                }
                // Of several brightness buttons on a key the one pressed furthest decides, so resting ones do not darken it.
                ButtonLight dimmer = null;
                foreach (ButtonLight b in dimmers)
                    if (b.Keys.Contains(k.Id) && (dimmer == null || slides[b.Input].Level > slides[dimmer.Input].Level)) dimmer = b;
                if (dimmer != null) frame[k.Led] = Colour.Mix(black, frame[k.Led], (dimmer.Released + (dimmer.Pressed - dimmer.Released) * slides[dimmer.Input].Level) / 100.0);
            }
            return frame;
        }

        void MarkUrgent(List<string> keys)
        {
            Urgent = Urgent ?? new bool[Protocol.LedCount];
            foreach (string id in keys) { Key k = Layout.ById(id); if (k != null) Urgent[k.Led] = true; }
        }
    }
}
