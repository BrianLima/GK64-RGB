using System;
using System.IO;
using System.Linq;
using Gk64Rgb;

public static class AutoSensitivityTests
{
    const int Rate = 48000;

    /// Plays a low and a high tone together, averaging over the given time.
    static SoundLevels Play(SoundAnalyzer a, double low, double high, double seconds, double averageOver)
    {
        SoundLevels last = null;
        int n = 0;
        for (double t = 0; t < seconds; t += 0.04)
        {
            float[] block = new float[Rate / 25];
            for (int i = 0; i < block.Length; i++, n++) block[i] = (float)(low * Math.Sin(2 * Math.PI * 60 * n / Rate) + high * Math.Sin(2 * Math.PI * 1000 * n / Rate));
            a.Add(block, block.Length, Rate);
            last = a.Read(0.04, averageOver);
        }
        return last;
    }
    static double Top(SoundLevels l) { return l.Bands.Max(); }
    static bool Near(double a, double b) { return Math.Abs(a - b) < 0.05; }

    public static void AverageSoundSitsBelowTheTopAtAnyVolume()
    {
        double loud = Top(Play(new SoundAnalyzer(), 0, 0.5, 5, 10)), soft = Top(Play(new SoundAnalyzer(), 0, 0.02, 5, 10));
        Check.True(Near(loud, soft) && loud > 0.6 && loud < 0.85, loud + " and " + soft);
    }

    public static void LouderMomentsRiseAboveTheAverage()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        double usual = Top(Play(a, 0, 0.1, 8, 10)), louder = Top(Play(a, 0, 0.25, 0.3, 10));
        Check.True(louder > usual + 0.15, usual + " then " + louder);
    }

    public static void LongerTimesTakeLongerToGetUsedToAChange()
    {
        SoundAnalyzer quick = new SoundAnalyzer(), slow = new SoundAnalyzer();
        double usual = Top(Play(quick, 0, 0.5, 20, 2)); Play(slow, 0, 0.5, 20, 30);
        double a = Top(Play(quick, 0, 0.05, 3, 2)), b = Top(Play(slow, 0, 0.05, 3, 30));
        Check.True(Near(a, usual), "2 s has adjusted: " + usual + " then " + a);
        Check.True(b < 0.4 && b > 0, "30 s still shows it as quiet: " + b);
    }

    public static void PausesDoNotCountTowardsTheAverage()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        double before = Top(Play(a, 0, 0.5, 5, 10));
        for (int i = 0; i < 500; i++) a.Read(0.04, 10);
        Check.True(Near(before, Top(Play(a, 0, 0.5, 0.3, 10))), "same after a pause");
    }

    public static void BassHasItsOwnAverage()
    {
        double manual = Play(new SoundAnalyzer(), 0.01, 0.5, 5, 0).Bass, auto = Play(new SoundAnalyzer(), 0.01, 0.5, 5, 10).Bass;
        Check.True(auto > 0.6 && auto < 0.85 && manual < 0.5, manual + " and " + auto);
    }

    public static void SaysWhetherAnythingIsPlaying()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        Check.True(Play(a, 0, 0.02, 0.5, 30).Playing, "playing");
        Check.True(a.Read(0.04, 30).Playing, "one late packet is not a pause");
        Check.True(!a.Read(0.2, 30).Playing && !Play(a, 0, 0, 0.5, 30).Playing, "silent");
    }

    public static void AutomaticIgnoresTheSensitivitySlider()
    {
        Profile low = new Profile { Effect = EffectKind.SoundPulse, Speed = 1, AutoSensitivity = true }, high = low.Clone(); high.Speed = 100;
        SoundLevels s = new SoundLevels { Bands = new double[SoundAnalyzer.BandCount], Bass = 0.6 };
        Check.True(Effects.Render(low, 0, new Press[0], s).SequenceEqual(Effects.Render(high, 0, new Press[0], s)), "same");
    }

    public static void EachEffectKeepsItsOwnChoice()
    {
        Profile p = new Profile { Effect = EffectKind.SoundBars };
        Check.True(!p.AutoSensitivity && p.AverageSeconds == 10, "off with 10 s to start with");
        p.AutoSensitivity = true; p.AverageSeconds = 25; p.QuietNow = EffectKind.Fire;
        p.SwitchEffect(EffectKind.SoundPulse);
        Check.True(!p.AutoSensitivity && p.AverageSeconds == 10, "pulse is untouched");
        Check.Equal(EffectKind.Wave, p.QuietNow, "pulse fallback"); p.QuietNow = null;
        p.SwitchEffect(EffectKind.SoundBars);
        Check.True(p.AutoSensitivity && p.AverageSeconds == 25, "bars come back");
        Check.Equal(EffectKind.Fire, p.QuietNow, "bars fallback");
    }

    public static void OlderAndDamagedSettingsAreRepaired()
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":11,\"AverageSeconds\":999,\"PulseQuiet\":3,\"Levels\":{\"12\":{\"Speed\":80,\"Brightness\":70},\"0\":{\"Speed\":1,\"Brightness\":1,\"AutoSensitivity\":true,\"AverageSeconds\":-4}}}]}");
            Profile p = AppSettings.Load(f).Current;
            Check.Equal(60, p.AverageSeconds); Check.Equal(EffectKind.Wave, p.PulseQuiet, "ripple cannot be a fallback");
            Check.Equal(2, p.Levels["0"].AverageSeconds); Check.True(p.Levels["0"].AutoSensitivity, "kept");
            p.SwitchEffect(EffectKind.SoundPulse);
            Check.Equal(80, p.Speed); Check.Equal(10, p.AverageSeconds, "older levels");
        }
        finally { File.Delete(f); }
    }
}
