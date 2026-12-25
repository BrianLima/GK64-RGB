using System;
using System.Linq;

namespace Gk64Rgb
{
    /// Color ranges a rainbow can run through. Saved as numbers in settings.json: only ever add to the end.
    public enum Palette { Vivid, Pastel, Sunset, Ocean, Aurora, Candy }

    public static class Palettes
    {
        /// Evenly spaced colors that blend into each other, the last one back into the first. Vivid and Pastel are computed instead.
        static readonly Rgb[][] Stops =
        {
            null, null,
            Parse("#FF2A00 #FF8A00 #FF2E63 #8A1CFF #FF2E63"),
            Parse("#0018FF #0080FF #00F0D0 #0080FF"),
            Parse("#00FF60 #00E0C0 #5030FF #C020E0 #00A0FF"),
            Parse("#FF3FA4 #FFA0D8 #50D8FF #B070FF")
        };
        static Rgb[] Parse(string colours) { return colours.Split(' ').Select(Colour.Parse).ToArray(); }

        /// Color at a position; every palette repeats after 1.
        public static Rgb At(Palette p, double position)
        {
            Rgb[] stops = Stops[(int)p];
            if (stops == null) return Colour.FromHsv(position, p == Palette.Pastel ? 0.45 : 1, 1);
            double at = (position - Math.Floor(position)) * stops.Length;
            int from = (int)at % stops.Length;
            return Colour.Mix(stops[from], stops[(from + 1) % stops.Length], at - Math.Floor(at));
        }
    }
}
