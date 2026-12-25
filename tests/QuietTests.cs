using System.IO;
using System.Linq;
using Gk64Rgb;

public static class QuietTests
{
    static readonly Press[] None = new Press[0];
    static Profile Bars(EffectKind? quiet) { return new Profile { Effect = EffectKind.SoundBars, Color = "#FF8000", Quiet = quiet }; }
    static SoundLevels Sound(double level) { return new SoundLevels { Bands = Enumerable.Repeat(level, SoundAnalyzer.BandCount).ToArray(), Playing = level > 0 }; }
    static string A(Rgb[] f) { return Colour.ToHex(f[Layout.ById("A").Led]); }

    /// Runs for some seconds at one loudness and returns the last frame.
    static Rgb[] Run(QuietFallback q, Profile p, double level, double seconds)
    {
        Rgb[] shown = null;
        for (double t = 0; t < seconds - 0.001; t += 0.05) shown = q.Apply(p, Effects.Render(p, 0, None, Sound(level)), Sound(level), 0.05);
        return shown;
    }

    public static void SilenceFromTheStartFadesStraightToTheOtherEffect()
    {
        Check.Equal("#FF8000", A(Run(new QuietFallback(), Bars(EffectKind.Solid), 0, 1.5)));
    }

    public static void ShortGapsKeepTheBars()
    {
        QuietFallback q = new QuietFallback(); Profile p = Bars(EffectKind.Solid);
        Run(q, p, 1, 2);
        Check.Equal("#000000", A(Run(q, p, 0, 4)), "during a gap");
        Check.Equal("#FF8000", A(Run(q, p, 0, 3)), "after a long silence");
    }

    public static void SoundBringsTheBarsBackQuickly()
    {
        QuietFallback q = new QuietFallback(); Profile p = Bars(EffectKind.Solid);
        Run(q, p, 0, 3);
        Check.Equal(A(Effects.Render(p, 0, None, Sound(0.3))), A(Run(q, p, 0.3, 0.3)));
    }

    public static void NothingChosenStaysDark()
    {
        Check.Equal("#000000", A(Run(new QuietFallback(), Bars(null), 0, 20)));
    }

    public static void OtherEffectMovesAtItsOwnSpeedAndTheBarsBrightness()
    {
        Profile p = Bars(EffectKind.Solid); p.Brightness = 50;
        p.Levels["0"] = new Levels { Speed = 35, Brightness = 100 };
        Check.Equal("#804000", A(Run(new QuietFallback(), p, 0, 2)), "brightness");
        p = Bars(EffectKind.Breathing);
        p.Levels["1"] = new Levels { Speed = 45, Brightness = 100 }; // half a cycle a second
        Check.Equal("#FF8000", A(Run(new QuietFallback(), p, 0, 3)), "speed");
    }

    public static void OtherEffectsAreLeftAlone()
    {
        Profile p = Bars(EffectKind.Solid); p.Effect = EffectKind.Solid;
        Rgb[] frame = Effects.Render(p, 0, None, Sound(0));
        Check.True(ReferenceEquals(frame, new QuietFallback().Apply(p, frame, Sound(0), 0.2)), "solid unchanged");
    }

    public static void SoundPulseFallsBackToItsOwnChoice()
    {
        Profile p = new Profile { Effect = EffectKind.SoundPulse, Color = "#FF8000", Quiet = null, PulseQuiet = EffectKind.Solid };
        Check.Equal("#FF8000", A(Run(new QuietFallback(), p, 0, 1.5)));
    }

    static Profile Reload(string json)
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + System.Guid.NewGuid().ToString("N") + ".json");
        try { File.WriteAllText(f, json); AppSettings s = AppSettings.Load(f); s.Save(f); return AppSettings.Load(f).Current; }
        finally { File.Delete(f); }
    }

    public static void ChoicesAreSavedAndOlderSettingsGetDefaults()
    {
        Profile p = Reload("{\"Profiles\":[{\"Effect\":11}]}");
        Check.Equal(EffectKind.Wave, p.Quiet, "default"); Check.Equal(Direction.Right, p.RainbowDirection, "default direction");
        p = Reload("{\"Profiles\":[{\"Effect\":11,\"Quiet\":null,\"RainbowDirection\":3}]}");
        Check.Equal(null, p.Quiet, "nothing"); Check.Equal(Direction.Up, p.RainbowDirection, "up");
        Check.Equal(EffectKind.Fire, Reload("{\"Profiles\":[{\"Effect\":11,\"Quiet\":9}]}").Quiet, "fire");
        p = Reload("{\"Profiles\":[{\"Effect\":11,\"Quiet\":11,\"RainbowDirection\":9}]}");
        Check.Equal(EffectKind.Wave, p.Quiet, "bars cannot stand in for themselves"); Check.Equal(Direction.Right, p.RainbowDirection, "bad direction");
    }
}
