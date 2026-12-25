using System.Collections.Generic;
using System.Linq;
using Gk64Rgb;

/// Windows only: the sister project for Mac and Linux does not read controllers yet.
public static class HidPadTests
{
    public static void HatSwitchesBecomeFourDirections()
    {
        // Eight positions clockwise from up; anything outside the range means released. Some controllers count from 1.
        Check.Equal("Up|Up Right|Right|Right Down|Down|Down Left|Left|Up Left|", string.Join("|", Enumerable.Range(0, 9).Select(v => Hat(v, 0, 7))));
        Check.Equal("|Up|Down|Up Left|", string.Join("|", new[] { 0, 1, 5, 8, 9 }.Select(v => Hat(v, 1, 8))));
        Check.Equal("Up|Right|Down|Left|", string.Join("|", Enumerable.Range(0, 5).Select(v => Hat(v, 0, 3))), "four positions");
        Check.Equal("", Hat(0, 0, 0), "no range given");
    }
    static string Hat(int value, int min, int max)
    {
        Dictionary<string, double> d = new Dictionary<string, double>();
        HidPad.SetHat(d, value, min, max);
        return string.Join(" ", new[] { "Up", "Right", "Down", "Left" }.Where(k => d[k] > 0));
    }
}
