using System;
using System.IO;
using System.Linq;
using Gk64Rgb;

public static class PaletteTests
{
    static readonly Palette[] All = (Palette[])Enum.GetValues(typeof(Palette));
    static int Step(Rgb a, Rgb b) { return Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))); }

    public static void VividIsTheFullRainbow()
    {
        Check.Equal("#FF0000", Colour.ToHex(Palettes.At(Palette.Vivid, 0))); Check.Equal("#00FFFF", Colour.ToHex(Palettes.At(Palette.Vivid, 0.5)));
    }

    public static void PastelRunsThroughEveryHueSoftly()
    {
        for (double x = 0; x < 1; x += 0.05)
        {
            double h, s, v;
            Colour.ToHsv(Palettes.At(Palette.Pastel, x), out h, out s, out v);
            double gap = Math.Abs(h - x);
            Check.True(Math.Min(gap, 1 - gap) < 0.02 && s > 0.3 && s < 0.6 && v > 0.95, "at " + x + ": " + h + "," + s + "," + v);
        }
    }

    public static void PalettesRepeatWithoutAJump()
    {
        foreach (Palette p in All)
        {
            for (double x = -1; x < 1; x += 0.01) Check.True(Step(Palettes.At(p, x), Palettes.At(p, x + 0.01)) < 40, p + " jumps at " + x);
            Check.True(Step(Palettes.At(p, 0.3), Palettes.At(p, 5.3)) <= 1 && Step(Palettes.At(p, 0.3), Palettes.At(p, -0.7)) <= 1, p + " repeats");
        }
    }

    public static void PalettesAllLookDifferent()
    {
        Check.Equal(All.Length, All.Select(p => string.Join(",", Enumerable.Range(0, 8).Select(i => Colour.ToHex(Palettes.At(p, i / 8.0))))).Distinct().Count());
    }

    public static void RainbowUsesTheChosenPaletteLiveAndWhenSaved()
    {
        Profile vivid = new Profile { Effect = EffectKind.Rainbow }, pastel = vivid.Clone();
        pastel.RainbowPalette = Palette.Pastel;
        int hold, led = Layout.ById("A").Led;
        foreach (Rgb c in new[] { Effects.Render(pastel, 0.3, new Press[0])[led], SavedLighting.Frames(pastel, out hold)[0][led] })
            Check.True(Math.Min(c.R, Math.Min(c.G, c.B)) > 100, "soft: " + Colour.ToHex(c));
        Rgb v = Effects.Render(vivid, 0.3, new Press[0])[led];
        Check.Equal(0, (int)Math.Min(v.R, Math.Min(v.G, v.B)));
    }

    public static void ChoiceIsSavedAndOlderSettingsStayVivid()
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":2},{\"Effect\":2,\"RainbowPalette\":3},{\"Effect\":2,\"RainbowPalette\":99}]}");
            AppSettings s = AppSettings.Load(f); s.Save(f); s = AppSettings.Load(f);
            Check.Equal("Vivid,Ocean,Vivid", string.Join(",", s.Profiles.Select(p => p.RainbowPalette)));
        }
        finally { File.Delete(f); }
    }
}
