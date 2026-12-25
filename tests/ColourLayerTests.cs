using System;
using System.IO;
using System.Linq;
using Gk64Rgb;

public static class ColourLayerTests
{
    static Profile Make(EffectKind kind, EffectKind? colours)
    {
        Profile p = new Profile { Effect = kind, Color = "#FF0000", Background = "#0000FF", Peak = "#FF0000", Speed = 50, AutoSensitivity = true };
        p.ColoursNow = colours;
        foreach (Key k in Layout.Keys) p.Keys[k.Id] = "#00FF00";
        return p;
    }
    static SoundLevels Sound(double bands, double bass) { return new SoundLevels { Bands = Enumerable.Repeat(bands, SoundAnalyzer.BandCount).ToArray(), Bass = bass, Playing = true }; }
    static string Show(Profile p, SoundLevels s, string key, double seconds = 0)
    {
        ColourLayer layer = new ColourLayer();
        Rgb[] f = null;
        for (double t = 0; t <= seconds + 0.001; t += 0.05) f = layer.Apply(p, Effects.Render(p, 0, new Press[0], s), s, t == 0 ? 0 : 0.05);
        return Colour.ToHex(f[Layout.ById(key).Led]);
    }

    public static void BarsTakeTheOtherEffectsColours()
    {
        Profile p = Make(EffectKind.SoundBars, EffectKind.PerKey);
        Check.Equal("#00FF00", Show(p, Sound(1, 0), "6"), "top row at full height");
        Check.Equal("#00FF00", Show(p, Sound(0.5, 0), "Space"), "bottom row at half height");
        Check.Equal("#000000", Show(p, Sound(0.5, 0), "6"), "top row at half height");
    }

    public static void PulseDimsTheOtherEffect()
    {
        Profile p = Make(EffectKind.SoundPulse, EffectKind.PerKey);
        Check.Equal("#00FF00", Show(p, Sound(0, 1), "G"), "full bass");
        Check.Equal("#000000", Show(p, Sound(1, 0), "G"), "no bass");
        Check.Equal("#004000", Show(p, Sound(1, 0.5), "G"), "some bass");
    }

    public static void OwnColoursStayAsTheyWere()
    {
        Profile p = Make(EffectKind.SoundBars, null);
        SoundLevels s = Sound(1, 1);
        Rgb[] frame = Effects.Render(p, 0, new Press[0], s);
        Check.True(ReferenceEquals(frame, new ColourLayer().Apply(p, frame, s, 0.1)), "bars");
        p = Make(EffectKind.SoundBars, EffectKind.PerKey); p.Effect = EffectKind.Solid;
        Check.True(ReferenceEquals(frame, new ColourLayer().Apply(p, frame, s, 0.1)), "not a sound effect");
    }

    public static void ColoursMoveAtTheirOwnSpeedAndBrightnessAppliesOnce()
    {
        Profile p = Make(EffectKind.SoundPulse, EffectKind.Breathing);
        p.Levels["1"] = new Levels { Speed = 45, Brightness = 10 }; // half a cycle a second
        Check.Equal("#FF0000", Show(p, Sound(1, 1), "G", 1), "half a cycle later");
        p.Brightness = 50;
        Check.Equal("#800000", Show(p, Sound(1, 1), "G", 1), "the pulse's brightness, once");
    }

    public static void EachSoundEffectKeepsItsOwnChoice()
    {
        Profile p = new Profile { Effect = EffectKind.SoundBars };
        Check.Equal(null, p.ColoursNow, "own colors to start with");
        p.ColoursNow = EffectKind.Rainbow; p.SwitchEffect(EffectKind.SoundPulse);
        Check.Equal(null, p.ColoursNow, "pulse"); p.ColoursNow = EffectKind.Fire;
        p.SwitchEffect(EffectKind.Solid); Check.Equal(null, p.ColoursNow, "solid has none");
        p.SwitchEffect(EffectKind.SoundBars); Check.Equal(EffectKind.Rainbow, p.ColoursNow, "bars");
    }

    public static void ChoiceIsSavedAndBadOnesFallBackToOwnColours()
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":11,\"BarsColours\":2,\"PulseColours\":12},{\"Effect\":11}]}");
            AppSettings s = AppSettings.Load(f); s.Save(f); s = AppSettings.Load(f);
            Check.Equal(EffectKind.Rainbow, s.Profiles[0].BarsColours); Check.Equal(null, s.Profiles[0].PulseColours, "itself");
            Check.Equal(null, s.Profiles[1].BarsColours, "older settings");
        }
        finally { File.Delete(f); }
    }
}
