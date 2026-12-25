using System;
using System.Globalization;

namespace Gk64Rgb
{
    public static class Colour
    {
        public static string ToHex(Rgb c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static bool TryParse(string s, out Rgb c)
        {
            c = new Rgb();
            int n;
            s = (s ?? "").Trim().TrimStart('#');
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return false;
            c = new Rgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
            return true;
        }

        public static Rgb Parse(string s) { Rgb c; TryParse(s, out c); return c; }

        /// Hue, saturation and value are all 0..1.
        public static Rgb FromHsv(double h, double s, double v)
        {
            h = (h - Math.Floor(h)) * 6;
            return new Rgb(Channel(h, 5, s, v), Channel(h, 3, s, v), Channel(h, 1, s, v));
        }

        static byte Channel(double h, int n, double s, double v)
        {
            double k = (n + h) % 6;
            return ToByte(255 * (v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k)))));
        }

        public static void ToHsv(Rgb c, out double h, out double s, out double v)
        {
            double max = Math.Max(c.R, Math.Max(c.G, c.B)), d = max - Math.Min(c.R, Math.Min(c.G, c.B));
            v = max / 255;
            s = max == 0 ? 0 : d / max;
            if (d == 0) h = 0;
            else if (max == c.R) h = (c.G - c.B) / d;
            else if (max == c.G) h = 2 + (c.B - c.R) / d;
            else h = 4 + (c.R - c.G) / d;
            h = (h < 0 ? h + 6 : h) / 6;
        }

        public static Rgb Mix(Rgb a, Rgb b, double t)
        {
            return new Rgb(ToByte(a.R + (b.R - a.R) * t), ToByte(a.G + (b.G - a.G) * t), ToByte(a.B + (b.B - a.B) * t));
        }

        static byte ToByte(double x) { return (byte)Math.Max(0, Math.Min(255, Math.Round(x, MidpointRounding.AwayFromZero))); }
    }
}
