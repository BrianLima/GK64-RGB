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

    public static void NewlyPressedKeysAreMarkedAsUrgentOnce()
    {
        ControllerMap m = Map(new ButtonLight { Input = "A", Keys = { "Q", "W" } }, new ButtonLight { Input = "Up", Keys = { "Space" }, Action = ButtonAction.Brightness }, new ButtonLight { Input = "B", Keys = { "Z" } });
        ControllerLayer l = new ControllerLayer();
        Func<Dictionary<string, double>, string> urgent = inputs => { l.Apply(Make(EffectKind.Cycle), m, inputs, 0.01); return l.Urgent == null ? "none" : string.Join(" ", Layout.Keys.Where(k => l.Urgent[k.Led]).Select(k => k.Id)); };
        Check.Equal("none", urgent(Press("A", 0, "B", 0, "Up", 0)));
        Check.Equal("Q W", urgent(Press("A", 1, "B", 0, "Up", 0)));
        Check.Equal("none", urgent(Press("A", 1, "B", 0, "Up", 0)), "held");
        Check.Equal("Space", urgent(Press("A", 0, "B", 0, "Up", 1)), "a brightness button, while A is let go");
    }

    public static void AButtonThatStaysOnDoesNotLockOutOtherControllers()
    {
        PadUse guitar = new PadUse(), throttle = new PadUse();
        PadUse[] all = { throttle, guitar };
        throttle.Update(Press("1", 1), 0); guitar.Update(Press("A", 0), 0);
        Check.True(PadUse.Choose(all, null, 0) == throttle, "the first one to begin with");
        guitar.Update(Press("A", 1), 100); throttle.Update(Press("1", 1), 100);
        Check.True(PadUse.Choose(all, throttle, 100) == guitar, "a switch that was on all along is not being used");
        guitar.Update(Press("A", 1), 500); throttle.Update(Press("1", 0), 500);
        Check.True(PadUse.Choose(all, guitar, 500) == guitar, "letting go is not using");
        guitar.Update(Press("A", 1), 600); throttle.Update(Press("1", 1), 600);
        Check.True(PadUse.Choose(all, guitar, 600) == guitar, "another one does not take over while a button is held");
        guitar.Update(Press("A", 0), 700); throttle.Update(Press("1", 1), 700);
        Check.True(PadUse.Choose(all, guitar, 700) == guitar, "nor by just staying on");
        Check.True(PadUse.Choose(new[] { throttle }, guitar, 800) == throttle && PadUse.Choose(new PadUse[0], guitar, 800) == null, "unplugged");
        PadUse tilted = new PadUse(); tilted.Update(Press("Tilt", 0), 0); tilted.Update(Press("Tilt", 1), 100);
        Check.True(PadUse.Choose(new[] { throttle, tilted }, throttle, 5000) == throttle, "tilting is not playing");
    }

    public static void ControllersWithoutAProductNumberGetTheirOwnId()
    {
        string[] listed = { "VID_1430&PID_2883", "VID_1430&PID_2806", "VID_045E&PID_0B13" }, none = new string[0];
        Check.Equal("VID_045E&PID_028E", ControllerNames.IdFor(0x045E, 0x028E, 1, none, none, false), "the usual case");
        Check.Equal("VID_1430&PID_2883", ControllerNames.IdFor(0x1430, 0, 7, listed, none, false));
        Check.Equal("VID_1430&PID_2806", ControllerNames.IdFor(0x1430, 0, 8, listed, new[] { "VID_1430&PID_2883" }, false), "not one that is taken");
        Check.Equal(null, ControllerNames.IdFor(0x1430, 0, 7, none, none, false), "Windows has not listed it yet: wait");
        Check.Equal("XINPUT_7", ControllerNames.IdFor(0x1430, 0, 7, none, none, true), "it never was listed");
        Check.Equal("XINPUT_7", ControllerNames.IdFor(0, 0, 7, listed, none, false), "nothing to wait for");
    }

    public static void HeldButtonsStayHeldBetweenReadings()
    {
        PressMemory m = new PressMemory();
        m.Add(Press("A", 1, "B", 0));
        Check.Equal("1 1 1", m.Take()["A"] + " " + m.Take()["A"] + " " + m.Take()["A"], "asked faster than the controller is read");
        m.Add(Press("A", 0, "B", 1)); m.Add(Press("A", 0, "B", 0));
        Dictionary<string, double> t = m.Take();
        Check.Equal("0 1 0", t["A"] + " " + t["B"] + " " + m.Take()["B"], "a tap between two calls is seen once");
        m.Add(Press("A", 1)); m.Clear();
        Check.Equal(0, m.Take().Count, "another controller");
    }

    public static void AHeldBrightnessButtonDoesNotFlicker()
    {
        ControllerMap map = Map(new ButtonLight { Input = "A", Keys = { "Q" }, Action = ButtonAction.Brightness, TransitionMs = 50, Pressed = 25, Released = 100 });
        ControllerLayer l = new ControllerLayer(); PressMemory m = new PressMemory();
        HashSet<int> seen = new HashSet<int>();
        for (int i = 0; i < 100; i++)
        {
            if (i % 3 == 0) m.Add(Press("A", 1));
            int now = l.Apply(Make(EffectKind.Solid), map, m.Take(), 0.01)[Layout.ById("Q").Led].R;
            if (i > 20) seen.Add(now);
        }
        Check.Equal(1, seen.Count, "steady while held");
    }

    public static void ConnectedControllersAreListedFirstAndTheUsedOneMarked()
    {
        ControllerState pad = new ControllerState { Id = "VID_045E&PID_0B13", Name = "Xbox controller", Kind = ControllerKind.Gamepad }, pad2 = new ControllerState { Id = "VID_045E&PID_028E", Name = "Xbox controller", Kind = ControllerKind.Gamepad };
        Dictionary<string, ControllerMap> saved = new Dictionary<string, ControllerMap> { { "VID_1&PID_2", new ControllerMap { Name = "Old pad" } }, { Guitar.Id, ControllerMap.For(Guitar) } };
        Check.Equal("Guitar: Connected|Xbox controller: In use|Old pad: Not connected", List(new[] { Guitar, pad }, pad, saved));
        Check.Equal("Guitar (2): In use|Old pad: Not connected", List(new[] { Guitar, Guitar }, Guitar, saved), "two of one model share their buttons");
        Check.Equal("Xbox controller 045E:0B13: In use|Xbox controller 045E:028E: Connected|Guitar: Not connected|Old pad: Not connected", List(new[] { pad, pad2 }, pad, saved), "same name, different models");
        Check.Equal("", List(new ControllerState[0], null, new Dictionary<string, ControllerMap>()));
    }
    static string List(ControllerState[] connected, ControllerState used, Dictionary<string, ControllerMap> saved)
    {
        return string.Join("|", ControllerEntry.List(connected, used, saved).Select(e => e.Name + ": " + e.Status));
    }

    public static void TheEffectBehindTheButtonsHasItsOwnSpeed()
    {
        Profile p = Make(EffectKind.Wave); p.Speed = 80;
        Check.Equal("35 80", p.SpeedOf(EffectKind.Wave) + " " + p.SpeedOf(EffectKind.Controller), "not set yet");
        Profile copy = p.Clone();
        p.SetSpeedOf(EffectKind.Wave, 70);
        Profile second = p.Clone();
        p.SetSpeedOf(EffectKind.Wave, 90);
        Check.Equal("90 80 100", p.SpeedOf(EffectKind.Wave) + " " + p.Speed + " " + p.Brightness);
        Check.Equal(90, p.Showing(EffectKind.Wave).Speed, "what is drawn");
        Check.Equal("35 70", copy.SpeedOf(EffectKind.Wave) + " " + second.SpeedOf(EffectKind.Wave), "copies keep theirs");
        p.SwitchEffect(EffectKind.Wave);
        Check.Equal("90 100", p.Speed + " " + p.Brightness, "same as selecting the effect");
        p.SetSpeedOf(EffectKind.Wave, 500);
        Check.Equal(100, p.Speed, "current effect, within range");
    }

    public static void SoundEffectsCanPlayBehindTheButtons()
    {
        Check.True(ControllerLayer.Choices.Contains(EffectKind.SoundBars) && ControllerLayer.Choices.Contains(EffectKind.SoundPulse), "offered");
        Profile p = Make(EffectKind.SoundBars); p.Speed = 50; // background at half brightness
        p.BarsColours = null; p.Color = p.Peak = "#FFFFFF";
        p.ChangeLevels(EffectKind.SoundBars, l => l.Speed = 100);
        Profile sound = ControllerLayer.Background(p);
        Check.Equal("SoundBars 100 50", sound.Effect + " " + sound.Speed + " " + sound.Brightness);
        SoundLevels loud = new SoundLevels { Playing = true, Bass = 1, Bands = Enumerable.Repeat(1.0, SoundAnalyzer.BandCount).ToArray() };
        Rgb[] bars = Effects.Render(sound, 0, new Press[0], loud);
        Check.True(bars[Layout.ById("E").Led].R > 100 && bars[Layout.ById("E").Led].R < 150, "bars at the background's brightness");
        ControllerMap m = Map(new ButtonLight { Input = "A", Keys = { "Q" }, Color = "#00FF00" });
        Rgb[] f = new ControllerLayer().Apply(p, m, Press("A", 1), 0.01, bars);
        Check.Equal("#00FF00 " + At(bars, "E"), At(f, "Q") + " " + At(f, "E"), "button on top of the sound");
        Check.Equal(null, ControllerLayer.Background(Make()), "nothing behind");
        Check.Equal(null, ControllerLayer.Background(new Profile { Effect = EffectKind.Solid, BehindButtons = EffectKind.SoundBars }), "another effect");
    }

    public static void SoundSettingsCanBeChangedWhileTheControllerIsSelected()
    {
        Profile p = Make(EffectKind.SoundBars); p.Speed = 20;
        p.ChangeLevels(EffectKind.SoundBars, l => { l.Speed = 66; l.AutoSensitivity = true; l.AverageSeconds = 33; });
        Check.Equal("66 66", p.BarSensitivity(0) + " " + p.BarSensitivity(2), "bars start from their own sensitivity, not the background's brightness");
        p.SetColoursOf(EffectKind.SoundBars, EffectKind.Fire); p.SetColoursOf(EffectKind.SoundPulse, EffectKind.Rain);
        p.SetQuietOf(EffectKind.SoundBars, EffectKind.Solid); p.SetQuietOf(EffectKind.SoundPulse, null);
        p.SwitchEffect(EffectKind.SoundBars);
        Check.Equal("66 True 33 Fire Solid", p.Speed + " " + p.AutoSensitivity + " " + p.AverageSeconds + " " + p.ColoursNow + " " + p.QuietNow);
        p.ChangeLevels(EffectKind.SoundBars, l => { l.AutoSensitivity = false; l.AverageSeconds = 9999; });
        Check.Equal("66 False " + Profile.MaxAverageSeconds, p.Speed + " " + p.AutoSensitivity + " " + p.AverageSeconds, "selected effect, within range");
        p.SwitchEffect(EffectKind.SoundPulse);
        Check.True(p.ColoursNow == EffectKind.Rain && p.QuietNow == null && p.ColoursOf(EffectKind.Solid) == null, "pulse has its own");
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

    const string Digits = "1 2 3 4 5 6 7 8 9 0 Minus Equals"; // twelve keys in a line
    static ButtonLight Light(string input, string color, string keys) { return new ButtonLight { Input = input, Color = color, Keys = keys.Split(' ').ToList() }; }
    static ControllerMap Chord(int groups, string keys) { ControllerMap m = Map(Light("A", "#FF0000", keys), Light("B", "#00FF00", keys), Light("C", "#0000FF", keys)); m.Groups = groups; return m; }
    /// One letter for each key.
    static string Letters(Rgb[] f, string keys) { return string.Concat(keys.Split(' ').Select(k => At(f, k)).Select(c => c == "#FF0000" ? "R" : c == "#00FF00" ? "G" : c == "#0000FF" ? "B" : c == "#000000" ? "." : "?")); }
    /// What the keys show after these buttons were held one after another.
    static string Held(int groups, string keys, params string[] steps)
    {
        ControllerLayer l = new ControllerLayer(); ControllerMap m = Chord(groups, keys); Rgb[] f = null;
        foreach (string s in steps) f = l.Apply(Make(), m, Press(s.SelectMany(c => new object[] { c.ToString(), 1 }).ToArray()), 0.004);
        return Letters(f, keys);
    }

    public static void ColorsHeldTogetherTakeTurnsInGroups()
    {
        Check.Equal("RRRRRRRRRRRR", Held(4, Digits, "A"), "one button");
        foreach (string[] order in new[] { new[] { "AB" }, new[] { "A", "AB" }, new[] { "B", "AB" } }) Check.Equal("RRRGGGRRRGGG", Held(4, Digits, order), "whoever was first");
        Check.Equal("RRGGRRGGRRGG RGRGRGRGRGRG", Held(6, Digits, "AB") + " " + Held(14, Digits, "AB"));
        Check.Equal("RRRRGGGGBBBB RRGGBBRRGGBB", Held(3, Digits, "ABC") + " " + Held(6, Digits, "ABC"), "three buttons");
        Check.Equal("GGGGGGBBBBBB BBBBBBBBBBBB", Held(2, Digits, "A", "AB", "ABC") + " " + Held(1, Digits, "A", "AB", "ABC"), "too few groups: the newest ones");
        Check.Equal("RGR RG G", Held(6, "Q W E", "AB") + " " + Held(6, "Up Down", "AB") + " " + Held(6, "Q", "A", "AB"), "few keys, also one above the other");
    }

    /// The most keys side by side in this row with one color.
    static int Runs(string letters, string all, IEnumerable<string> row)
    {
        List<string> ids = all.Split(' ').ToList(); int most = 0, run = 0; char last = ' ';
        foreach (string id in row) { char c = letters[ids.IndexOf(id)]; run = c == last ? run + 1 : 1; last = c; most = Math.Max(most, run); }
        return most;
    }

    public static void GroupsAreBandsAcrossTheKeyboard()
    {
        string all = string.Join(" ", Layout.Keys.OrderBy(k => k.CentreX).Select(k => k.Id));
        for (int groups = 2; groups < ControllerMap.EveryKey; groups++)
        {
            string f = Held(groups, all, "AB");
            Check.Equal(groups, 1 + Enumerable.Range(1, f.Length - 1).Count(i => f[i] != f[i - 1]), "bands from left to right");
            int widest = Layout.Keys.Where(k => k.Width <= 50).GroupBy(k => k.Y).Max(row => Runs(f, all, row.Select(k => k.Id))); // wide keys can span a whole band
            Check.True(widest <= (int)(Layout.Width / groups / 50) + 1, groups + " groups: " + widest + " keys side by side have the same color");
        }
        Check.Equal(string.Concat(Layout.Keys.OrderBy(k => k.CentreX).Select(k => k.CentreX < Layout.Width / 2 ? "R" : "G")), Held(2, all, "AB"));
    }

    public static void OnlySharedKeysAreDivided()
    {
        ControllerMap m = Map(Light("A", "#FF0000", "1 2 3 4 5 6 7 8"), Light("B", "#00FF00", "5 6 7 8 9 0 Minus Equals"));
        Func<int, string> held = groups => { m.Groups = groups; return Letters(new ControllerLayer().Apply(Make(), m, Press("A", 1, "B", 1), 0.004), Digits); };
        Check.Equal("RRRRRRGGGGGG RRRRRGRGGGGG", held(2) + " " + held(4));
    }

    public static void AReleasedColorMakesRoomForTheOthers()
    {
        ControllerMap m = Chord(2, "1 2 3 4"); m.Buttons.Add(new ButtonLight { Input = "Up", Keys = { "1", "2", "3", "4" }, Action = ButtonAction.Brightness, Pressed = 100, Released = 100 });
        ControllerLayer l = new ControllerLayer();
        l.Apply(Make(), m, Press("A", 1), 1);
        Check.Equal("RRGG", Letters(l.Apply(Make(), m, Press("A", 1, "B", 1), 0.004), "1 2 3 4"));
        Rgb[] f = l.Apply(Make(), m, Press("A", 1, "Up", 1), 0.06);
        Check.Equal("#FF0000 #808000", At(f, "2") + " " + At(f, "3"), "half way, and a strum meanwhile does not matter");
        Check.Equal("RRRR", Letters(l.Apply(Make(), m, Press("A", 1), 0.07), "1 2 3 4"));
    }

    public static void NotesPlayedOneAfterAnotherAreNotMixed()
    {
        for (int gap = 0; gap < 3; gap++)
        {
            ControllerMap m = Chord(6, "1 2 3 4 5 6"); ControllerLayer l = new ControllerLayer();
            l.Apply(Make(), m, Press("A", 1), 0.004); for (int i = 0; i < gap; i++) l.Apply(Make(), m, Press(), 0.004);
            Check.Equal("GGGGGG", Letters(l.Apply(Make(), m, Press("B", 1), 0.004), "1 2 3 4 5 6"));
            for (int i = 0; i < 10; i++)
            {
                Rgb[] f = l.Apply(Make(), m, Press(), 0.004); Rgb c = f[Layout.ById("1").Led];
                Check.True("2 3 4 5 6".Split(' ').All(k => At(f, k) == At(f, "1")) && c.G > c.R, "the older one does not come back");
            }
            Check.Equal("RGRGRG", Letters(l.Apply(Make(), m, Press("A", 1, "B", 1), 0.004), "1 2 3 4 5 6"));
        }
    }

    public static void AHalfPressedTriggerTintsItsGroups()
    {
        Rgb[] f = new ControllerLayer().Apply(Make(), Chord(2, "1 2 3 4"), Press("A", 0.5, "B", 1), 0.004);
        Check.Equal("#808000 #808000 #00FF00 #00FF00", string.Join(" ", "1 2 3 4".Split(' ').Select(k => At(f, k))));
    }

    public static void ButtonsSharingKeysCanAlternateKeyByKey()
    {
        List<string> all = Layout.Keys.Select(k => k.Id).ToList();
        ControllerMap m = Map(new ButtonLight { Input = "A", Keys = all, Color = "#00FF00" }, new ButtonLight { Input = "B", Keys = all, Color = "#FF0000" }); m.Groups = ControllerMap.EveryKey;
        Rgb[] f = new ControllerLayer().Apply(Make(), m, Press("A", 1, "B", 1), 0.01);
        Check.Equal("#00FF00 #FF0000", string.Join(" ", Layout.Keys.Select(k => Colour.ToHex(f[k.Led])).Distinct().OrderBy(x => x)));
        Check.True(At(f, "G") != At(f, "H") && At(f, "G") != At(f, "B"), "neighbours differ, also the row below");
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
            s.Controllers[Guitar.Id].Groups = 9;
            s.Current.BehindButtons = EffectKind.Fire;
            s.Save(f);
            ControllerMap m = AppSettings.Load(f).Controllers[Guitar.Id];
            Check.True(m.Kind == ControllerKind.Guitar && m.Buttons.Count == 6 && m.Buttons[5].TransitionMs == 700 && m.Buttons[5].Pressed == 10 && m.Buttons[5].Released == 90 && m.Buttons[5].Keys.Single() == "Space" && m.Groups == 9, "comes back");
            Check.Equal(EffectKind.Fire, AppSettings.Load(f).Current.BehindButtons);
            File.WriteAllText(f, "{\"Profiles\":[{\"BehindButtons\":17,\"BarsLow\":900}],\"Controllers\":{\"x\":{\"Buttons\":[null,{\"Input\":\"A\",\"Color\":\"nope\",\"Pressed\":999,\"TransitionMs\":-5,\"Keys\":[\"Q\",\"Zzz\",\"Q\"]},{\"Color\":\"#FFFFFF\"}]},\"y\":null,\"few\":{\"Groups\":-3},\"many\":{\"Groups\":999}}}");
            s = AppSettings.Load(f);
            ButtonLight b = s.Controllers["x"].Buttons.Single();
            Check.True(!s.Controllers.ContainsKey("y") && b.Color == "#00B4FF" && b.Pressed == 100 && b.TransitionMs == 0 && b.Keys.Single() == "Q", "damage removed");
            Check.Equal("6 1 " + ControllerMap.EveryKey, s.Controllers["x"].Groups + " " + s.Controllers["few"].Groups + " " + s.Controllers["many"].Groups, "groups: from before there were any, too few, too many");
            Check.True(s.Current.BehindButtons == null && s.Current.BarsLow == 100, "profile repaired");
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":1}]}");
            Check.Equal(0, AppSettings.Load(f).Controllers.Count, "older settings");
        }
        finally { File.Delete(f); }
    }

    public static void ACopyDoesNotShareAnything()
    {
        ControllerMap m = ControllerMap.For(Guitar);
        m.Buttons[4].TransitionMs = 900; m.Groups = 3;
        ControllerMap c = m.Clone();
        Check.True(c.Groups == 3 && c.Buttons.Count == 5 && c.Buttons[4].TransitionMs == 900, "copied"); c.Buttons[0].Keys.Clear(); c.Buttons[1].Color = "#123456"; c.Buttons.RemoveAt(4);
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
