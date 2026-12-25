using System;
using System.Linq;
using Gk64Rgb;

public static class SoundTests
{
    const int Rate = 48000;

    static SoundLevels Play(SoundAnalyzer a, double hz, double amplitude, double seconds)
    {
        SoundLevels last = null;
        int n = 0;
        for (double t = 0; t < seconds; t += 0.04)
        {
            float[] block = new float[Rate / 25];
            for (int i = 0; i < block.Length; i++, n++) block[i] = (float)(amplitude * Math.Sin(2 * Math.PI * hz * n / Rate));
            a.Add(block, block.Length, Rate);
            last = a.Read(0.04);
        }
        return last;
    }
    static int Loudest(SoundLevels l) { return Array.IndexOf(l.Bands, l.Bands.Max()); }

    public static void SilenceGivesNothing()
    {
        SoundLevels l = Play(new SoundAnalyzer(), 440, 0, 0.5);
        Check.Equal(0.0, l.Bands.Max()); Check.Equal(0.0, l.Bass);
    }
    public static void HigherNotesLightBandsFurtherRight()
    {
        int low = Loudest(Play(new SoundAnalyzer(), 60, 0.5, 0.5)), mid = Loudest(Play(new SoundAnalyzer(), 1000, 0.5, 0.5)), high = Loudest(Play(new SoundAnalyzer(), 9000, 0.5, 0.5));
        Check.True(low < 3 && low < mid && mid < high && high > 10, low + "," + mid + "," + high);
    }
    public static void BassRespondsToLowNotesOnly()
    {
        Check.True(Play(new SoundAnalyzer(), 60, 0.5, 0.5).Bass > 0.8, "low note");
        Check.True(Play(new SoundAnalyzer(), 3000, 0.5, 0.5).Bass < 0.1, "high note");
    }
    public static void QuietMusicStillFillsTheBars()
    {
        Check.True(Play(new SoundAnalyzer(), 1000, 0.02, 0.5).Bands.Max() > 0.8, "quiet level");
    }
    public static void BarsFallAwayWhenTheSoundStops()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        double during = Play(a, 1000, 0.5, 0.5).Bands.Max(), after = 1;
        // Windows sends no audio at all when nothing is playing, so nothing is added here.
        for (int i = 0; i < 50; i++) after = a.Read(0.04).Bands.Max();
        Check.True(during > 0.8 && after < 0.01, during + " then " + after);
    }
    public static void AskingMoreOftenThanSoundArrivesDoesNotMakeTheBarsDip()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        double lowest = 1;
        int n = 0;
        for (int i = 0; i < 400; i++)
        {
            if (i % 3 == 0) // a packet every 30 ms, a picture every 10
            {
                float[] block = new float[Rate * 3 / 100];
                for (int j = 0; j < block.Length; j++, n++) block[j] = (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * n / Rate));
                a.Add(block, block.Length, Rate);
            }
            SoundLevels l = a.Read(0.01);
            if (i > 50) { lowest = Math.Min(lowest, l.Bands.Max()); Check.True(l.Playing, "still playing"); }
        }
        Check.True(lowest > 0.95, "lowest " + lowest);
    }
    public static void OneInvalidSampleDoesNotDarkenTheBars()
    {
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue })
        {
            SoundAnalyzer a = new SoundAnalyzer();
            Play(a, 1000, 0.5, 0.2);
            a.Add(new[] { bad }, 1, Rate); a.Read(0.04);
            SoundLevels l = Play(a, 1000, 0.5, 5);
            Check.True(l.Bands.All(b => b >= 0 && b <= 1) && l.Bands.Max() > 0.8, bad + ": " + l.Bands.Max());
        }
    }
    /// Height of every bar for a chord of low, middle and high notes.
    static double[] Chord(int rate)
    {
        SoundAnalyzer a = new SoundAnalyzer();
        SoundLevels l = null;
        int n = 0;
        for (int i = 0; i < 25; i++)
        {
            float[] block = new float[rate / 25];
            for (int j = 0; j < block.Length; j++, n++) foreach (double hz in new double[] { 50, 1000, 8000 }) block[j] += (float)(0.2 * Math.Sin(2 * Math.PI * hz * n / rate));
            a.Add(block, block.Length, rate);
            l = a.Read(0.04);
        }
        return l.Bands;
    }
    public static void HighSampleRatesHearTheSameAsNormalOnes()
    {
        foreach (int rate in new[] { 88200, 96000, 176400, 192000, 384000 })
        {
            SoundAnalyzer a;
            double[] here = Chord(rate), usual = Chord(rate % 44100 == 0 ? 44100 : 48000);
            for (int b = 0; b < usual.Length; b++) Check.True(Math.Abs(here[b] - usual[b]) < 0.2, rate + " Hz, bar " + b + ": " + here[b].ToString("0.00") + " instead of " + usual[b].ToString("0.00"));
            // A click 30 ms before the picture is drawn must still be seen.
            a = new SoundAnalyzer();
            float[] click = new float[rate / 25];
            for (int j = 0; j < rate / 200; j++) click[rate / 200 + j] = (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * j / rate));
            a.Add(click, click.Length, rate);
            Check.True(a.Read(0.04).Bands.Max() > 0.3, rate + " Hz: a click was missed");
        }
    }
}

public static class MoreEffectTests
{
    static readonly Press[] None = new Press[0];
    static Profile Make(EffectKind kind)
    {
        return new Profile { Effect = kind, Color = "#FF0000", Background = "#0000FF", Brightness = 100, Speed = 50 };
    }
    static Rgb At(Profile p, double t, string key, params Press[] g) { return Effects.Render(p, t, g)[Layout.ById(key).Led]; }
    static SoundLevels Sound(double all, double bass)
    {
        return new SoundLevels { Bands = Enumerable.Repeat(all, SoundAnalyzer.BandCount).ToArray(), Bass = bass };
    }
    static bool Dark(Rgb c) { return c.R + c.G + c.B == 0; }

    public static void EveryAnimatedEffectChangesOverTime()
    {
        foreach (EffectKind k in new[] { EffectKind.Cycle, EffectKind.Wave, EffectKind.Twinkle, EffectKind.Rain, EffectKind.Fire })
            Check.True(!Effects.Render(Make(k), 1, None).SequenceEqual(Effects.Render(Make(k), 1.3, None)), k + " is frozen");
    }
    public static void CycleKeepsTheWholeBoardOneColour()
    {
        Rgb[] f = Effects.Render(Make(EffectKind.Cycle), 0.7, None);
        Check.Equal(1, Layout.Keys.Select(k => f[k.Led]).Distinct().Count());
    }
    public static void FireIsHotterAtTheBottom()
    {
        double top = 0, bottom = 0;
        for (int i = 0; i < 40; i++) { Rgb a = At(Make(EffectKind.Fire), i * 0.1, "7"), b = At(Make(EffectKind.Fire), i * 0.1, "Space"); top += a.R + a.G; bottom += b.R + b.G; }
        Check.True(bottom > top * 1.5, bottom + " vs " + top);
    }
    public static void ReactiveLightsOnlyThePressedKeyThenFades()
    {
        Profile p = Make(EffectKind.Reactive);
        Press g = new Press(Layout.ById("G"), 2);
        Check.Equal("#FF0000", Colour.ToHex(At(p, 2, "G", g)));
        Check.Equal("#0000FF", Colour.ToHex(At(p, 2, "H", g)));
        Rgb half = At(p, 2.5, "G", g);
        Check.True(half.R > 0 && half.R < 255, "fading");
        Check.Equal("#0000FF", Colour.ToHex(At(p, 3, "G", g)));
    }
    public static void SoundBarsRiseFromTheBottom()
    {
        Rgb[] f = Effects.Render(Make(EffectKind.SoundBars), 0, None, Sound(0.5, 0));
        Check.True(!Dark(f[Layout.ById("Space").Led]) && !Dark(f[Layout.ById("B").Led]) && Dark(f[Layout.ById("6").Led]), "half height");
    }
    public static void SoundBarsHaveAVisiblePeakColourByDefault()
    {
        Rgb top = Effects.Render(new Profile { Effect = EffectKind.SoundBars }, 0, None, Sound(1, 0))[Layout.ById("6").Led];
        Check.True(top.R + top.G + top.B > 200, "top row is " + Colour.ToHex(top));
    }
    public static void SoundBarsAreDarkInSilence()
    {
        Check.True(Effects.Render(Make(EffectKind.SoundBars), 0, None, Sound(0, 0)).All(Dark), "silent");
        Check.True(Effects.Render(Make(EffectKind.SoundBars), 0, None, null).All(Dark), "no audio device");
    }
    public static void SoundPulseGoesFromBackgroundToColourWithBass()
    {
        int led = Layout.ById("G").Led;
        Check.Equal("#0000FF", Colour.ToHex(Effects.Render(Make(EffectKind.SoundPulse), 0, None, Sound(1, 0))[led]));
        Check.Equal("#FF0000", Colour.ToHex(Effects.Render(Make(EffectKind.SoundPulse), 0, None, Sound(1, 1))[led]));
    }
    public static void SensitivityRaisesTheBars()
    {
        Profile low = Make(EffectKind.SoundBars), high = Make(EffectKind.SoundBars);
        low.Speed = 1; high.Speed = 100;
        int lowLit = Effects.Render(low, 0, None, Sound(0.5, 0)).Count(c => !Dark(c)), highLit = Effects.Render(high, 0, None, Sound(0.5, 0)).Count(c => !Dark(c));
        Check.True(highLit > lowLit, lowLit + " vs " + highLit);
    }
    public static void EveryEffectHasAName()
    {
        Check.Equal(Enum.GetValues(typeof(EffectKind)).Length, Mode.EffectNames.Distinct().Count());
    }
}
