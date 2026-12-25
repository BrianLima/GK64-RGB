using System.Collections.Generic;
using System.Diagnostics;
using Gk64Rgb;

public static class PauseTests
{
    public static void ShortWaitsEndOnTime()
    {
        using (Pause p = new Pause())
        {
            List<double> took = new List<double>();
            for (int i = 0; i < 41; i++) { Stopwatch s = Stopwatch.StartNew(); p.Wait(5); took.Add(s.Elapsed.TotalMilliseconds); }
            took.Sort();
            Check.True(took[0] > 4 && took[20] < 9, "5 ms took " + took[0].ToString("0.0") + " to usually " + took[20].ToString("0.0") + " ms");
        }
    }
}
