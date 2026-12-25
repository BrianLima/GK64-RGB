using System;
using System.Collections.Generic;

namespace Gk64Rgb
{
    public sealed class Press
    {
        public readonly Key Key;
        public readonly double At;
        public Press(Key key, double at) { Key = key; At = at; }
    }

    /// Pure functions from profile + phase to a frame. Phase counts effect cycles, so changing speed never makes an effect jump.
    public static class Effects
    {
        /// Phase for which a key press keeps affecting ripple and reactive.
        public const double RippleLife = 1;
        const double RippleReach = 850, RippleThickness = 60;
        const int RowCount = 5;

        public static double CyclesPerSecond(int speed) { return 0.05 + speed / 100.0; }

        public static bool UsesSound(EffectKind e) { return e == EffectKind.SoundBars || e == EffectKind.SoundPulse; }
        public static bool UsesKeyPresses(EffectKind e) { return e == EffectKind.Ripple || e == EffectKind.Reactive; }
        /// The keyboard's own number for an effect it draws by itself, or 0 for effects drawn by this app.
        public static byte BuiltIn(EffectKind e)
        {
            switch (e)
            {
                case EffectKind.KeyboardMic: return Protocol.EffectMic;
                case EffectKind.BuiltInSingleKey: return Protocol.EffectSingleKey;
                case EffectKind.BuiltInAurora: return Protocol.EffectAurora;
                case EffectKind.BuiltInRipple: return Protocol.EffectRipple;
                default: return 0;
            }
        }
        public static bool UsesColour(EffectKind e) { return e != EffectKind.Rainbow && e != EffectKind.Cycle && e != EffectKind.Fire && e != EffectKind.Controller && BuiltIn(e) == 0; }
        public static bool UsesSpeed(EffectKind e) { return e != EffectKind.Solid && e != EffectKind.PerKey && (BuiltIn(e) == 0 || e == EffectKind.KeyboardMic); }

        /// What the second color means for an effect, or null when it has only one.
        public static string SecondColour(EffectKind e)
        {
            switch (e)
            {
                case EffectKind.Ripple: case EffectKind.Reactive: case EffectKind.Wave: case EffectKind.Twinkle: case EffectKind.Rain: case EffectKind.SoundPulse: return "Background";
                case EffectKind.SoundBars: return "Peak";
                default: return null;
            }
        }

        public static Rgb[] Render(Profile p, double phase, IList<Press> presses, SoundLevels sound = null)
        {
            Rgb[] frame = new Rgb[Protocol.LedCount];
            Rgb colour = Colour.Parse(p.Color), second = Colour.Parse(p.Background), black = new Rgb();
            foreach (Key k in Layout.Keys)
            {
                double x = k.CentreX / Layout.Width;
                int row = (int)(k.Y / 56), column = (int)(x * SoundAnalyzer.BandCount);
                Rgb c;
                switch (p.Effect)
                {
                    case EffectKind.Breathing: c = Colour.Mix(black, colour, (1 - Math.Cos(phase * 2 * Math.PI)) / 2); break;
                    case EffectKind.Rainbow: c = Palettes.At(p.RainbowPalette, RainbowAt(k, p.RainbowDirection, phase)); break;
                    case EffectKind.Cycle: c = Colour.FromHsv(phase / 4, 1, 1); break;
                    case EffectKind.Wave: c = Colour.Mix(second, colour, (1 + Math.Cos((x - phase) * 2 * Math.PI)) / 2); break;
                    case EffectKind.Twinkle: c = Colour.Mix(second, colour, TwinkleAt(k.Led, phase)); break;
                    case EffectKind.Rain: c = Colour.Mix(second, colour, RainAt(column, row, phase)); break;
                    case EffectKind.Fire: c = FireAt(k.Led, row, phase); break;
                    case EffectKind.Ripple: c = Colour.Mix(second, colour, RippleAt(k, phase, presses)); break;
                    case EffectKind.Reactive: c = Colour.Mix(second, colour, ReactiveAt(k, phase, presses)); break;
                    case EffectKind.SoundBars: c = Colour.Mix(black, Colour.Mix(colour, Colour.Parse(p.Peak), RowFromBottom(k) / (RowCount - 1.0)), SoundBrightness(p, k, sound)); break;
                    case EffectKind.SoundPulse: c = Colour.Mix(second, colour, SoundBrightness(p, k, sound)); break;
                    case EffectKind.KeyboardMic: c = MicColumns[k.Led % MicColumns.Length]; break; // drawn by the keyboard; this only shows its colors
                    case EffectKind.BuiltInSingleKey: case EffectKind.BuiltInAurora: case EffectKind.BuiltInRipple: c = black; break; // only the keyboard knows
                    case EffectKind.Controller: c = black; break; // ControllerLayer draws it
                    case EffectKind.PerKey:
                        string hex;
                        c = p.Keys.TryGetValue(k.Id, out hex) ? Colour.Parse(hex) : black;
                        break;
                    default: c = colour; break;
                }
                frame[k.Led] = Colour.Mix(black, c, p.Brightness / 100.0);
            }
            return frame;
        }

        static double RainbowAt(Key k, Direction d, double phase)
        {
            double along = d == Direction.Right || d == Direction.Left ? k.CentreX / Layout.Width : k.CentreY / Layout.Height;
            return d == Direction.Right || d == Direction.Down ? along - phase : along + phase;
        }

        /// The fixed column colors of the keyboard's microphone effect, from its firmware.
        static readonly Rgb[] MicColumns = Array.ConvertAll(("FE0000 E01E00 C03E00 A05E00 807E00 5EA000 3EC000 1EE000 00FE00 00E01E 00C03E " +
            "00A05E 00807E 005EA0 003EC0 001EE0 0000FE 1E00E0 3E00C0 5E00A0 7E0080 A0005E").Split(' '), Colour.Parse);

        /// Sound effects reuse the speed setting as sensitivity. Automatic sensitivity is already part of the sound levels.
        static double Sensitivity(Profile p, int speed) { return p.AutoSensitivity ? 1 : 0.6 + speed / 100.0 * 1.2; }

        /// How strongly the sound lights a key, 0..1.
        public static double SoundBrightness(Profile p, Key k, SoundLevels sound)
        {
            if (sound == null) return 0;
            if (p.Effect == EffectKind.SoundPulse) return Math.Min(1, Math.Pow(sound.Bass, 2) * Sensitivity(p, p.Speed));
            int band = (int)(k.CentreX / Layout.Width * SoundAnalyzer.BandCount);
            double height = Math.Min(1, sound.Bands[band] * Sensitivity(p, p.BarSensitivity(band * 3 / SoundAnalyzer.BandCount))) * RowCount;
            return Math.Max(0, Math.Min(1, height - RowFromBottom(k)));
        }

        static int RowFromBottom(Key k) { return RowCount - 1 - (int)(k.Y / 56); }

        /// Repeatable pseudo-random number 0..1 for a pair of integers.
        static double Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0x1000000;
            }
        }

        static double TwinkleAt(int led, double phase)
        {
            double t = phase + Hash(led, -1);
            int turn = (int)Math.Floor(t);
            return Hash(led, turn) < 0.35 ? Math.Sin((t - turn) * Math.PI) : 0;
        }

        static double RainAt(int column, int row, double phase)
        {
            double t = phase * 1.5 + Hash(column, -2) * 10;
            int drop = (int)Math.Floor(t);
            if (Hash(column, drop) < 0.25) return 0;
            double behind = (t - drop) * (RowCount + 3) - row; // rows since the head of the drop passed
            return behind < 0 || behind > 3 ? 0 : 1 - behind / 3;
        }

        static Rgb FireAt(int led, int row, double phase)
        {
            double t = phase * 8 + Hash(led, -3), part = t - Math.Floor(t);
            int step = (int)Math.Floor(t);
            double flicker = Hash(led, step) * (1 - part) + Hash(led, step + 1) * part;
            double heat = (0.15 + 0.85 * row / (RowCount - 1)) * (0.45 + 0.55 * flicker);
            return Colour.Mix(new Rgb(), Colour.FromHsv(0.12 * heat, 1, 1), Math.Min(1, heat * 1.5));
        }

        static double ReactiveAt(Key k, double phase, IList<Press> presses)
        {
            double strongest = 0;
            foreach (Press p in presses)
            {
                double age = (phase - p.At) / RippleLife;
                if (p.Key == k && age >= 0 && age < 1) strongest = Math.Max(strongest, 1 - age);
            }
            return strongest;
        }

        static double RippleAt(Key k, double phase, IList<Press> presses)
        {
            double strongest = 0;
            foreach (Press p in presses)
            {
                double age = (phase - p.At) / RippleLife;
                if (age < 0 || age >= 1) continue;
                double dx = k.CentreX - p.Key.CentreX, dy = k.CentreY - p.Key.CentreY;
                double offRing = Math.Abs(Math.Sqrt(dx * dx + dy * dy) - age * RippleReach);
                strongest = Math.Max(strongest, Math.Max(0, 1 - offRing / RippleThickness) * (1 - age));
            }
            return strongest;
        }
    }
}
