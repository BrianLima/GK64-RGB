using System;
using Gk64Rgb;

/// Every sound bar is measured against its own loudness, with and without automatic sensitivity.
public static class BandBalanceTests
{
    const int Rate = 48000;
    static readonly double[] Hz = { 60, 1000, 9000 };

    static int Band(double hz) { return (int)(Math.Log(hz / 40) / Math.Log(14000.0 / 40) * SoundAnalyzer.BandCount); }

    /// Plays low, middle and high tones together and returns the height of their three bars.
    static double[] Play(SoundAnalyzer a, double averageOver, double seconds, params double[] amplitudes)
    {
        SoundLevels last = null;
        int n = 0;
        for (double t = 0; t < seconds; t += 0.04)
        {
            float[] block = new float[Rate / 25];
            for (int i = 0; i < block.Length; i++, n++)
                for (int k = 0; k < 3; k++) block[i] += (float)(amplitudes[k] * Math.Sin(2 * Math.PI * Hz[k] * n / Rate));
            a.Add(block, block.Length, Rate);
            last = a.Read(0.04, averageOver);
        }
        return Array.ConvertAll(Hz, h => last.Bands[Band(h)]);
    }
    static string Show(double[] v) { return string.Join(" ", Array.ConvertAll(v, x => x.ToString("0.00"))); }

    public static void QuieterRangesReachAsHighAsTheLoudest()
    {
        foreach (double over in new double[] { 0, 10 })
        {
            double[] bars = Play(new SoundAnalyzer(), over, 5, 0.05, 0.4, 0.03);
            Check.True(Math.Abs(bars[0] - bars[1]) < 0.1 && Math.Abs(bars[2] - bars[1]) < 0.1, "averaging " + over + " s: " + Show(bars));
        }
    }

    public static void ALouderRangeDoesNotPushTheOthersDown()
    {
        foreach (double over in new double[] { 0, 10 })
        {
            SoundAnalyzer a = new SoundAnalyzer();
            double[] before = Play(a, over, 5, 0.1, 0.1, 0.1), after = Play(a, over, 0.4, 0.1, 0.5, 0.1);
            Check.True(after[0] > before[0] - 0.05 && after[2] > before[2] - 0.05, "averaging " + over + " s: " + Show(before) + " then " + Show(after));
        }
    }

    public static void EachRangeStillShowsItsOwnBeats()
    {
        SoundAnalyzer a = new SoundAnalyzer();
        double[] usual = Play(a, 10, 8, 0.02, 0.2, 0.02), beat = Play(a, 10, 0.3, 0.05, 0.2, 0.02);
        Check.True(beat[0] > usual[0] + 0.15 && Math.Abs(beat[1] - usual[1]) < 0.05, Show(usual) + " then " + Show(beat));
    }

    public static void FaintHissIsNotBlownUp()
    {
        foreach (double over in new double[] { 0, 10 })
        {
            double[] bars = Play(new SoundAnalyzer(), over, 5, 0.4, 0.4, 0.0005);
            Check.True(bars[2] < 0.4, "averaging " + over + " s: " + Show(bars));
        }
    }
}
