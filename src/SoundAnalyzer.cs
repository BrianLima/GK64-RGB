using System;

namespace Gk64Rgb
{
    /// Loudness per frequency band (low to high) and of the bass, all 0..1.
    public sealed class SoundLevels { public double[] Bands; public double Bass; public bool Playing; }

    /// Turns a stream of audio into smoothed band levels. Holds only the last few hundredths of a second of sound.
    public sealed class SoundAnalyzer
    {
        public const int BandCount = 15;
        const int Size = 2048;                    // about 43 ms at 48 kHz
        const int UsualRate = 48000;
        const double PauseSeconds = 0.1;          // sound arrives in packets, so a short wait for the next one is not silence
        const float Loudest = 4;                  // full scale is 1; mixes may go somewhat above
        const double LowHz = 40, HighHz = 14000;
        const double RangeDb = 30, QuietestPeakDb = -50, SilenceDb = -75, FallSeconds = 0.15;

        readonly object gate = new object();
        readonly float[] ring = new float[Size];
        readonly double[] window = new double[Size], re = new double[Size], im = new double[Size], levels = new double[BandCount], db = new double[BandCount];
        int at, sampleRate = UsualRate, given, together, joined;
        double part;
        bool fresh;
        double waited = PauseSeconds;             // time since sound last arrived
        double peakDb = QuietestPeakDb;           // automatic gain for the bass: loudest recent level, sinking slowly
        const double HeadroomDb = 8;              // automatic sensitivity: room above the average for louder moments
        const double MaxBoostDb = 30;             // how far below the loudest band a quiet one may be and still fill its bar
        readonly double[] bandPeakDb = new double[BandCount];
        readonly RollingAverage[] averages = new RollingAverage[BandCount];
        readonly RollingAverage bassAverage = new RollingAverage();
        double bass;

        public SoundAnalyzer()
        {
            for (int i = 0; i < Size; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size);
            for (int b = 0; b < BandCount; b++) { bandPeakDb[b] = SilenceDb; averages[b] = new RollingAverage(); }
        }

        public void Add(float[] mono, int count, int rate)
        {
            lock (gate)
            {
                // High rates are averaged down to about the usual one, or the window would cover too little time.
                if (rate != given) { given = rate; together = Math.Max(1, (int)Math.Round(rate / (double)UsualRate)); sampleRate = rate / together; joined = 0; part = 0; }
                for (int i = 0; i < count; i++)
                {
                    // An invalid sample would stay in every later level.
                    float s = float.IsNaN(mono[i]) ? 0 : Math.Max(-Loudest, Math.Min(Loudest, mono[i]));
                    part += s;
                    if (++joined < together) continue;
                    ring[at] = (float)(part / together); at = (at + 1) % Size;
                    joined = 0; part = 0;
                }
                if (count > 0) fresh = true;
            }
        }

        /// Call once per frame with the time since the previous call. averageOver is how many seconds of sound to measure
        /// loudness against, or 0 to use the loudest recent level. Every band is measured against its own, so none depends on the others.
        public SoundLevels Read(double seconds, double averageOver = 0)
        {
            int rate; bool playing, arrived;
            lock (gate)
            {
                arrived = fresh; fresh = false; rate = sampleRate;
                waited = arrived ? 0 : waited + seconds;
                playing = waited < PauseSeconds;
                if (!playing) Array.Clear(ring, 0, Size); // nothing arrives while nothing plays
                if (arrived) for (int i = 0; i < Size; i++) { re[i] = ring[(at + i) % Size] * window[i]; im[i] = 0; }
            }
            double loudest = SilenceDb;
            if (arrived) Fft();
            for (int b = 0; b < BandCount; b++)
            {
                if (arrived) db[b] = BandDb(b, rate); else if (!playing) db[b] = SilenceDb;
                loudest = Math.Max(loudest, db[b]);
            }
            peakDb = Math.Max(Math.Max(loudest, QuietestPeakDb), peakDb - 3 * seconds);

            bool audible = loudest > SilenceDb;
            double[] tops = new double[BandCount];
            double highestTop = QuietestPeakDb;
            for (int b = 0; b < BandCount; b++)
            {
                bandPeakDb[b] = Math.Max(db[b], bandPeakDb[b] - 3 * seconds);
                // Pauses are left out, or the first note after one would be blown up.
                if (averageOver <= 0) averages[b].Clear();
                else if (db[b] > SilenceDb) averages[b].Add(db[b], seconds, averageOver);
                tops[b] = averageOver <= 0 ? bandPeakDb[b] : averages[b].Seconds > 0 ? averages[b].Value + HeadroomDb : SilenceDb;
                highestTop = Math.Max(highestTop, tops[b]);
            }
            // A band with next to nothing in it must not have its hiss blown up.
            for (int b = 0; b < BandCount; b++) tops[b] = Math.Max(tops[b], highestTop - MaxBoostDb);

            double bassDb = Math.Max(db[0], Math.Max(db[1], db[2])), bassTop = peakDb; // bass is up to about 130 Hz
            if (averageOver > 0)
            {
                if (bassDb > SilenceDb) bassAverage.Add(bassDb, seconds, averageOver);
                bassTop = Math.Max(QuietestPeakDb, bassAverage.Value + HeadroomDb);
            }
            else bassAverage.Clear();

            double fall = Math.Exp(-seconds / FallSeconds);
            SoundLevels result = new SoundLevels { Bands = new double[BandCount], Playing = audible };
            for (int b = 0; b < BandCount; b++) result.Bands[b] = levels[b] = Math.Max(Level(db[b], tops[b]), levels[b] * fall);
            result.Bass = bass = Math.Max(Level(bassDb, bassTop), bass * fall);
            return result;
        }

        static double Level(double db, double top) { return db <= SilenceDb ? 0 : Math.Max(0, Math.Min(1, 1 + (db - top) / RangeDb)); }

        static double Edge(int band) { return LowHz * Math.Pow(HighHz / LowHz, band / (double)BandCount); }

        double BandDb(int band, int rate)
        {
            int first = Math.Max(1, (int)Math.Round(Edge(band) * Size / rate));
            int last = Math.Min(Size / 2 - 1, Math.Max(first, (int)Math.Round(Edge(band + 1) * Size / rate) - 1));
            double strongest = 0;
            for (int i = first; i <= last; i++) strongest = Math.Max(strongest, re[i] * re[i] + im[i] * im[i]);
            double amplitude = Math.Sqrt(strongest) * 4 / Size; // a full-scale tone gives 1
            // Music gets quieter towards the treble, so lift each octave a little to balance the bars.
            double tilt = 2 * Math.Log(Edge(band) / 1000, 2);
            return amplitude < 1e-6 ? SilenceDb : Math.Max(SilenceDb, 20 * Math.Log10(amplitude) + tilt);
        }

        void Fft()
        {
            for (int i = 1, j = 0; i < Size; i++)
            {
                int bit = Size >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; } // im is all zero here
            }
            for (int len = 2; len <= Size; len <<= 1)
            {
                double step = -2 * Math.PI / len;
                for (int k = 0; k < len / 2; k++)
                {
                    double c = Math.Cos(step * k), s = Math.Sin(step * k);
                    for (int a = k; a < Size; a += len)
                    {
                        int b = a + len / 2;
                        double x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c;
                        re[b] = re[a] - x; im[b] = im[a] - y; re[a] += x; im[a] += y;
                    }
                }
            }
        }
    }
}
