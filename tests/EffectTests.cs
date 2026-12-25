using System.Collections.Generic;
using System.Linq;
using Gk64Rgb;

public static class EffectTests
{
    static readonly Press[] None = new Press[0];

    static Profile Make(EffectKind kind)
    {
        Profile p = new Profile();
        p.Effect = kind; p.Color = "#FF8000"; p.Background = "#000020"; p.Brightness = 100;
        return p;
    }
    static int Led(string id) { return Layout.ById(id).Led; }
    static string Hex(Rgb c) { return Colour.ToHex(c); }

    public static void SolidLightsEveryKeyAndNothingElse()
    {
        Rgb[] f = Effects.Render(Make(EffectKind.Solid), 0, None);
        Check.True(Layout.Keys.All(k => Hex(f[k.Led]) == "#FF8000"), "all keys lit");
        Check.Equal(64, f.Count(c => Hex(c) != "#000000"), "lit count");
    }

    public static void BrightnessScalesColour()
    {
        Profile p = Make(EffectKind.Solid); p.Brightness = 50;
        Check.Equal("#804000", Hex(Effects.Render(p, 0, None)[Led("A")]));
    }

    public static void BreathingGoesFromDarkToFullAndBack()
    {
        Profile p = Make(EffectKind.Breathing);
        Check.Equal("#000000", Hex(Effects.Render(p, 0, None)[Led("A")]));
        Check.Equal("#FF8000", Hex(Effects.Render(p, 0.5, None)[Led("A")]));
        Check.Equal("#000000", Hex(Effects.Render(p, 1, None)[Led("A")]));
    }

    public static void RainbowVariesAcrossTheBoardAndRepeatsEachCycle()
    {
        Profile p = Make(EffectKind.Rainbow);
        Rgb[] a = Effects.Render(p, 0.2, None), b = Effects.Render(p, 1.2, None), c = Effects.Render(p, 0.4, None);
        Check.True(Hex(a[Led("Esc")]) != Hex(a[Led("7")]), "varies across keys");
        Check.Equal(Hex(a[Led("7")]), Hex(b[Led("7")]), "repeats");
        Check.True(Hex(a[Led("7")]) != Hex(c[Led("7")]), "moves over time");
    }

    static double HueOf(string key, Direction d, double phase)
    {
        Profile p = Make(EffectKind.Rainbow); p.RainbowDirection = d;
        double h, s, v;
        Colour.ToHsv(Effects.Render(p, phase, None)[Led(key)], out h, out s, out v);
        return h;
    }

    /// The color at one key must turn up further along, a little later.
    static void Moves(Direction d, string from, string to, double phase)
    {
        double gap = System.Math.Abs(HueOf(from, d, 0) - HueOf(to, d, phase));
        Check.True(System.Math.Min(gap, 1 - gap) < 0.01, d + " reaches " + to);
        Check.True(System.Math.Abs(HueOf(from, d, 0) - HueOf(to, d, 0)) > 0.05, d + " differs along the way");
    }

    public static void RainbowMovesInTheChosenDirection()
    {
        double three = 162 / Layout.Width, row = 56 / Layout.Height;
        Moves(Direction.Right, "3", "6", three); Moves(Direction.Left, "6", "3", three);
        Moves(Direction.Down, "Esc", "LCtrl", 4 * row); Moves(Direction.Up, "LCtrl", "Esc", 4 * row);
        Check.True(System.Math.Abs(HueOf("A", Direction.Down, 0) - HueOf("L", Direction.Down, 0)) < 0.01, "a row has one color when moving down");
    }

    public static void RippleShowsBackgroundUntilAKeyIsPressed()
    {
        Rgb[] f = Effects.Render(Make(EffectKind.Ripple), 5, None);
        Check.True(Layout.Keys.All(k => Hex(f[k.Led]) == "#000020"), "background");
    }

    public static void RippleStartsAtThePressedKeyAndTravelsOutward()
    {
        Profile p = Make(EffectKind.Ripple);
        Press[] g = { new Press(Layout.ById("G"), 5) };
        Rgb[] start = Effects.Render(p, 5, g);
        Check.Equal("#FF8000", Hex(start[Led("G")]), "pressed key");
        Check.Equal("#000020", Hex(start[Led("Enter")]), "far key at start");
        bool reached = false;
        for (double t = 5; t < 5 + Effects.RippleLife; t += 0.02)
            if (Effects.Render(p, t, g)[Led("K")].R > 60) reached = true;
        Check.True(reached, "ring passes a key three to the right");
        Check.Equal("#000020", Hex(Effects.Render(p, 5 + Effects.RippleLife, g)[Led("G")]), "finished");
    }

    public static void PerKeyUsesPaintedColoursAndLeavesOthersOff()
    {
        Profile p = Make(EffectKind.PerKey);
        p.Keys["W"] = "#00FF00";
        Rgb[] f = Effects.Render(p, 0, None);
        Check.Equal("#00FF00", Hex(f[Led("W")]));
        Check.Equal("#000000", Hex(f[Led("Q")]));
    }

    public static void HigherSpeedAdvancesFaster()
    {
        Check.True(Effects.CyclesPerSecond(100) > Effects.CyclesPerSecond(1) && Effects.CyclesPerSecond(1) > 0, "speed");
    }
}

public static class ColourTests
{
    public static void ParsesHexWithOrWithoutHash()
    {
        Rgb c;
        Check.True(Colour.TryParse("#0a141E", out c), "hash"); Check.Equal("#0A141E", Colour.ToHex(c));
        Check.True(Colour.TryParse("0A141E", out c), "no hash");
        Check.True(!Colour.TryParse("#12", out c) && !Colour.TryParse("zzzzzz", out c) && !Colour.TryParse(null, out c), "rejects junk");
    }

    public static void HsvRoundTrips()
    {
        double h, s, v;
        foreach (string hex in new[] { "#FF8000", "#123456", "#FFFFFF", "#000000", "#00FF7F" })
        {
            Rgb c; Colour.TryParse(hex, out c);
            Colour.ToHsv(c, out h, out s, out v);
            Check.Equal(hex, Colour.ToHex(Colour.FromHsv(h, s, v)));
        }
    }
}
