using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gk64Rgb;

public static class ControllerTests
{
    static readonly ControllerState Guitar = new ControllerState { Id = "VID_1430&PID_2883", Name = "Guitar", Kind = ControllerKind.Guitar };
    static Profile Make(EffectKind? behind = null) { return new Profile { Effect = EffectKind.Controller, BehindButtons = behind, Speed = 100, Brightness = 100, Color = "#FFFFFF" }; }
    static Dictionary<string, double> Press(params object[] v)
    {
        Dictionary<string, double> d = new Dictionary<string, double>();
        for (int i = 0; i < v.Length; i += 2) d[(string)v[i]] = Convert.ToDouble(v[i + 1]);
        return d;
    }
    static ControllerMap Map(params ButtonLight[] b) { return new ControllerMap { Buttons = b.ToList() }; }
    static string At(Rgb[] f, string key) { return Colour.ToHex(f[Layout.ById(key).Led]); }

    public static void ButtonLightsItsOwnKeysOnly()
    {
        ControllerMap m = Map(new ButtonLight { Input = "A", Keys = { "Q", "W" }, Color = "#00FF00" });
        Rgb[] f = new ControllerLayer().Apply(Make(), m, Press("A", 1), 0.01);
        Check.Equal("#00FF00 #00FF00 #000000", At(f, "Q") + " " + At(f, "W") + " " + At(f, "E"));
        Check.Equal("#000000", At(new ControllerLayer().Apply(Make(), m, Press("A", 0), 0.01), "Q"), "released");
    }

    public static void ReleasedButtonsFadeOutQuickly()
    {
        ControllerMap m = Map(new ButtonLight { Input = "A", Keys = { "Q" }, Color = "#00FF00" });
        ControllerLayer l = new ControllerLayer();
        l.Apply(Make(), m, Press("A", 1), 0.01);
        int g = l.Apply(Make(), m, Press(), 0.05)[Layout.ById("Q").Led].G;
        Check.True(g > 0 && g < 255, "fading " + g);
        Check.Equal("#000000", At(l.Apply(Make(), m, Press(), 0.2), "Q"), "gone");
    }

    public static void HalfPressedMeansHalfTheEffect()
    {
        Rgb c = new ControllerLayer().Apply(Make(), Map(new ButtonLight { Input = "RT", Keys = { "Q" }, Color = "#FF0000" }), Press("RT", 0.5), 0.01)[Layout.ById("Q").Led];
        Check.True(Math.Abs(c.R - 128) < 3, "red " + c.R);
        ControllerMap m = Map(new ButtonLight { Input = "RT", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 0, Pressed = 100, Released = 0 });
        c = new ControllerLayer().Apply(Make(EffectKind.Solid), m, Press("RT", 0.5), 0.01)[Layout.ById("Q").Led];
        Check.True(Math.Abs(c.R - 128) < 3, "brightness " + c.R);
    }

    public static void BrightnessButtonsScaleWhatIsBehind()
    {
        ControllerMap m = Map(new ButtonLight { Input = "Up", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 0, Pressed = 100, Released = 20 });
        Check.Equal("#333333 #FFFFFF", At(new ControllerLayer().Apply(Make(EffectKind.Solid), m, Press(), 0.01), "Q") + " " + At(new ControllerLayer().Apply(Make(EffectKind.Solid), m, Press(), 0.01), "W"));
        Check.Equal("#FFFFFF", At(new ControllerLayer().Apply(Make(EffectKind.Solid), m, Press("Up", 1), 0.01), "Q"));
    }

    static int Q(ControllerLayer l, ControllerMap m, double seconds, params object[] press) { return l.Apply(Make(EffectKind.Solid), m, Press(press), seconds)[Layout.ById("Q").Led].R; }

    public static void BrightnessMovesAtTheChosenSpeedBothWays()
    {
        ControllerMap m = Map(new ButtonLight { Input = "Up", Keys = { "Q" }, Action = ButtonAction.Brightness, Pressed = 100, Released = 0, TransitionMs = 1000 });
        ControllerLayer l = new ControllerLayer();
        int a = Q(l, m, 0.25, "Up", 1), b = Q(l, m, 0.75, "Up", 1), c = Q(l, m, 0.5), d = Q(l, m, 0.6);
        Check.Equal("64 255 128 0", a + " " + b + " " + c + " " + d);
    }

    public static void AShortPressStillReachesFullBrightness()
    {
        ControllerMap m = Map(new ButtonLight { Input = "Up", Keys = { "Q" }, Action = ButtonAction.Brightness, Pressed = 100, Released = 0, TransitionMs = 500 });
        ControllerLayer l = new ControllerLayer();
        int first = Q(l, m, 0.05, "Up", 1), highest = first, last = 0;
        for (int i = 0; i < 30; i++) { last = Q(l, m, 0.05); highest = Math.Max(highest, last); }
        Check.True(first < 60 && highest > 250 && last == 0, first + ", " + highest + ", " + last);
    }

    public static void OppositeButtonsKeepTheirOwnSettings()
    {
        ButtonLight up = new ButtonLight { Input = "Up", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 0, Pressed = 40, Released = 100 }, down = new ButtonLight { Input = "Down", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 1000, Pressed = 0, Released = 100 };
        Check.Equal("102 128", Q(new ControllerLayer(), Map(up, down), 0.5, "Up", 1) + " " + Q(new ControllerLayer(), Map(up, down), 0.5, "Down", 1));
    }

    public static void SeveralBrightnessButtonsDoNotDarkenEachOther()
    {
        ButtonLight up = new ButtonLight { Input = "Up", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 0, Pressed = 100, Released = 20 }, down = new ButtonLight { Input = "Down", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 0, Pressed = 100, Released = 20 };
        Check.Equal("51 255 255", Q(new ControllerLayer(), Map(up, down), 0.01) + " " + Q(new ControllerLayer(), Map(up, down), 0.01, "Up", 1) + " " + Q(new ControllerLayer(), Map(up, down), 0.01, "Down", 1));
    }

    public static void BackgroundHasItsOwnBrightness()
    {
        Profile p = Make(EffectKind.Solid); p.Speed = 20;
        Rgb[] f = new ControllerLayer().Apply(p, Map(new ButtonLight { Input = "A", Keys = { "Q" }, Color = "#00FF00" }), Press("A", 1), 0.01);
        Check.Equal("#00FF00 #333333", At(f, "Q") + " " + At(f, "W"));
        Check.Equal("#333333", At(new ControllerLayer().Apply(p, null, null, 0.01), "Q"), "no controller connected");
    }

    public static void ButtonsSharingKeysAlternate()
    {
        List<string> all = Layout.Keys.Select(k => k.Id).ToList();
        Rgb[] f = new ControllerLayer().Apply(Make(), Map(new ButtonLight { Input = "A", Keys = all, Color = "#00FF00" }, new ButtonLight { Input = "B", Keys = all, Color = "#FF0000" }), Press("A", 1, "B", 1), 0.01);
        Check.Equal("#00FF00 #FF0000", string.Join(" ", Layout.Keys.Select(k => Colour.ToHex(f[k.Led])).Distinct().OrderBy(x => x)));
        Check.True(At(f, "G") != At(f, "H"), "neighbours differ");
    }

    public static void GuitarsStartWithTheirFretsAcrossTheKeyboard()
    {
        ControllerMap m = ControllerMap.For(Guitar);
        Check.Equal("Green Red Yellow Blue Orange", string.Join(" ", m.Buttons.Select(b => ControllerNames.Of(m.Kind, b.Input))));
        Check.Equal(Layout.Keys.Count(), m.Buttons.Take(5).SelectMany(b => b.Keys).Distinct().Count(), "every key has a fret");
        Check.True(m.Buttons[0].Keys.Contains("Q") && m.Buttons[4].Keys.Contains("Enter"), "left to right");
        Check.Equal("Strum up|Whammy|A|Button 12", ControllerNames.Of(ControllerKind.Guitar, "Up") + "|" + ControllerNames.Of(ControllerKind.Guitar, "Whammy") + "|" + ControllerNames.Of(ControllerKind.Gamepad, "A") + "|" + ControllerNames.Of(ControllerKind.Other, "12"));
        Check.Equal(0, ControllerMap.For(new ControllerState { Kind = ControllerKind.Other }).Buttons.Count, "unknown controllers start empty");
    }

    public static void SetupsAreSavedPerControllerAndRepaired()
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            AppSettings s = AppSettings.Load(f);
            s.Controllers[Guitar.Id] = ControllerMap.For(Guitar);
            s.Controllers[Guitar.Id].Buttons.Add(new ButtonLight { Input = "Whammy", Action = ButtonAction.Brightness, Pressed = 10, Released = 90, TransitionMs = 700, Keys = { "Space" } });
            s.Current.BehindButtons = EffectKind.Fire;
            s.Save(f);
            ControllerMap m = AppSettings.Load(f).Controllers[Guitar.Id];
            Check.True(m.Kind == ControllerKind.Guitar && m.Buttons.Count == 6 && m.Buttons[5].TransitionMs == 700 && m.Buttons[5].Pressed == 10 && m.Buttons[5].Released == 90 && m.Buttons[5].Keys.Single() == "Space", "comes back");
            Check.Equal(EffectKind.Fire, AppSettings.Load(f).Current.BehindButtons);
            File.WriteAllText(f, "{\"Profiles\":[{\"BehindButtons\":17,\"BarsLow\":900}],\"Controllers\":{\"x\":{\"Buttons\":[null,{\"Input\":\"A\",\"Color\":\"nope\",\"Pressed\":999,\"TransitionMs\":-5,\"Keys\":[\"Q\",\"Zzz\",\"Q\"]},{\"Color\":\"#FFFFFF\"}]},\"y\":null}}");
            s = AppSettings.Load(f);
            ButtonLight b = s.Controllers["x"].Buttons.Single();
            Check.True(!s.Controllers.ContainsKey("y") && b.Color == "#00B4FF" && b.Pressed == 100 && b.TransitionMs == 0 && b.Keys.Single() == "Q", "damage removed");
            Check.True(s.Current.BehindButtons == null && s.Current.BarsLow == 100, "profile repaired");
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":1}]}");
            Check.Equal(0, AppSettings.Load(f).Controllers.Count, "older settings");
        }
        finally { File.Delete(f); }
    }

    public static void ACopyDoesNotShareAnything()
    {
        ControllerMap m = ControllerMap.For(Guitar);
        m.Buttons[4].TransitionMs = 900;
        ControllerMap c = m.Clone();
        Check.True(c.Buttons.Count == 5 && c.Buttons[4].TransitionMs == 900, "copied"); c.Buttons[0].Keys.Clear(); c.Buttons[1].Color = "#123456"; c.Buttons.RemoveAt(4);
        Check.True(m.Buttons.Count == 5 && m.Buttons[0].Keys.Count > 0 && m.Buttons[1].Color != "#123456", "original untouched");
    }

    public static void LowMiddleAndHighBarsHaveTheirOwnSensitivity()
    {
        SoundLevels half = new SoundLevels { Bands = Enumerable.Repeat(0.5, SoundAnalyzer.BandCount).ToArray() };
        Profile p = new Profile { Effect = EffectKind.SoundBars, Speed = 1 };
        Func<string, double> h = key => Effects.SoundBrightness(p, Layout.ById(key), half);
        Check.True(h("A") == h("G") && h("G") == h("Enter"), "all follow the old slider until changed");
        p.SetBarSensitivity(0, 100);
        Check.True(h("A") > h("G") && h("G") == h("Enter"), "low only");
        p.SetBarSensitivity(2, 60);
        Check.Equal("100 1 60", p.BarSensitivity(0) + " " + p.BarSensitivity(1) + " " + p.BarSensitivity(2));
        p.AutoSensitivity = true;
        Check.True(h("A") == h("G") && h("G") == h("Enter"), "automatic ignores them");
    }
}
