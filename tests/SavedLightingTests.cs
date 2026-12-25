using System;
using System.Collections.Generic;
using System.IO;
using Gk64Rgb;

public static class SavedLightingTests
{
    public static void EffectsThatCannotBeSavedSayWhy()
    {
        foreach (EffectKind e in System.Enum.GetValues(typeof(EffectKind)))
        {
            string why = SavedLighting.WhyNot(e);
            Check.Equal(SavedLighting.CanSave(e), why == null, e.ToString());
            if (why != null) Check.True(why.StartsWith(Mode.EffectNames[(int)e]) && why.Contains(Effects.UsesSound(e) ? "sound" : Effects.BuiltIn(e) != 0 ? "Fn" : e == EffectKind.Controller ? "controller" : "key presses"), why);
        }
    }

    static Profile Make(EffectKind e, int speed = 35) { return new Profile { Effect = e, Speed = speed, Color = "#FF8000", Background = "#000020" }; }
    static List<Rgb[]> Frames(Profile p) { int hold; return SavedLighting.Frames(p, out hold); }
    static int Difference(Rgb[] a, Rgb[] b)
    {
        int worst = 0;
        for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Max(Math.Abs(a[i].R - b[i].R), Math.Max(Math.Abs(a[i].G - b[i].G), Math.Abs(a[i].B - b[i].B))));
        return worst;
    }

    public static void EffectsThatNeedThePcOrKeyPressesCannotBeSaved()
    {
        foreach (EffectKind e in Enum.GetValues(typeof(EffectKind)))
            Check.Equal(!Effects.UsesSound(e) && !Effects.UsesKeyPresses(e) && Effects.BuiltIn(e) == 0 && e != EffectKind.Controller, SavedLighting.CanSave(e), e.ToString());
    }

    public static void StillEffectsAreASingleFrameIncludingBrightness()
    {
        Profile p = Make(EffectKind.Solid); p.Brightness = 50;
        List<Rgb[]> f = Frames(p);
        Check.Equal(1, f.Count);
        Check.Equal("#804000", Colour.ToHex(f[0][Layout.ById("G").Led]));
        p = Make(EffectKind.PerKey); p.Keys["W"] = "#00FF00";
        f = Frames(p);
        Check.Equal(1, f.Count);
        Check.Equal("#00FF00", Colour.ToHex(f[0][Layout.ById("W").Led])); Check.Equal("#000000", Colour.ToHex(f[0][Layout.ById("A").Led]));
    }

    public static void AnimationsFitInTheKeyboardAtEverySpeed()
    {
        foreach (EffectKind e in Enum.GetValues(typeof(EffectKind)))
        {
            if (!SavedLighting.CanSave(e)) continue;
            foreach (int speed in new[] { 1, 35, 100 })
            {
                int hold;
                List<Rgb[]> f = SavedLighting.Frames(Make(e, speed), out hold);
                Check.True(f.Count >= 1 && f.Count <= SavedLighting.MaxFrames && hold >= 1 && hold <= 51, e + " at " + speed + ": " + f.Count + " x " + hold);
                Check.True(SavedLighting.Build(f, hold).Length <= 0x20000, e + " fits");
            }
        }
    }

    public static void ASavedLoopLastsAsLongAsTheLiveOne()
    {
        int hold;
        // Speed 35 is 0.4 cycles/s: breathing repeats every 2.5 s, and a color cycle takes four times that.
        Check.Equal(25, SavedLighting.Frames(Make(EffectKind.Breathing), out hold).Count * hold);
        Check.Equal(100, SavedLighting.Frames(Make(EffectKind.Cycle), out hold).Count * hold);
    }

    public static void LoopsRepeatWithoutAJump()
    {
        foreach (EffectKind e in new[] { EffectKind.Breathing, EffectKind.Rainbow, EffectKind.Cycle, EffectKind.Wave, EffectKind.Twinkle, EffectKind.Rain, EffectKind.Fire })
        {
            List<Rgb[]> f = Frames(Make(e));
            int biggest = 0;
            for (int i = 1; i < f.Count; i++) biggest = Math.Max(biggest, Difference(f[i - 1], f[i]));
            Check.True(biggest > 0, e + " moves");
            Check.True(Difference(f[f.Count - 1], f[0]) <= biggest + 2, e + " jumps when it repeats");
        }
    }

    public static void ImageDescribesOneEffectFollowedByItsFrames()
    {
        Rgb[] a = new Rgb[132], b = new Rgb[132];
        a[22] = new Rgb(1, 2, 3); b[22] = new Rgb(4, 5, 6);
        byte[] d = SavedLighting.Build(new[] { a, b }, 3);
        Check.Equal(512 + 2 * (4 + 528), d.Length);
        Check.Equal(512, BitConverter.ToInt32(d, 0), "frames start"); Check.Equal(2, BitConverter.ToInt32(d, 4), "frame count");
        Check.Equal(0, BitConverter.ToInt32(d, 8)); Check.Equal(0, BitConverter.ToInt32(d, 12));
        for (int i = 16; i < 512; i++) Check.Equal((byte)255, d[i], "unused effect slots");
        int second = 512 + 532;
        Check.Equal((byte)0, d[second], "full-color frame"); Check.Equal((byte)3, d[second + 1], "hold"); Check.Equal((ushort)528, BitConverter.ToUInt16(d, second + 2), "size");
        int led = second + 4 + 22 * 4;
        Check.Equal((byte)4, d[led]); Check.Equal((byte)5, d[led + 1]); Check.Equal((byte)6, d[led + 2]); Check.Equal((byte)255, d[led + 3]);
    }
}

public static class SaveCommandTests
{
    public static void ResetNamesTheLayerAndOnlyItsLighting()
    {
        byte[] r = Protocol.ResetLighting(4);
        Check.Equal((byte)0x21, r[1]); Check.Equal((byte)4, r[2]); Check.Equal((byte)6, r[3]);
        Check.True(Protocol.IsValid(r), "checksum");
    }

    public static void OnlyTheThreeOnboardLayersCanBeWritten()
    {
        foreach (int layer in new[] { 0, 1, 5 })
        {
            bool refused = false;
            try { Protocol.ResetLighting(layer); } catch (ArgumentOutOfRangeException) { refused = true; }
            Check.True(refused, "reset of layer " + layer);
            refused = false;
            try { Protocol.StoreLighting(layer, new byte[10]); } catch (ArgumentOutOfRangeException) { refused = true; }
            Check.True(refused, "store to layer " + layer);
        }
    }

    public static void DataIsSplitWithLongOffsets()
    {
        byte[] data = new byte[70000];
        data[69999] = 9;
        List<byte[]> r = Protocol.StoreLighting(3, data);
        Check.Equal(1250, r.Count);
        byte[] last = r[1249];
        Check.Equal((byte)0x27, last[1]); Check.Equal((byte)3, last[2]);
        Check.Equal(69944, last[3] | last[4] << 8 | last[5] << 16); Check.Equal((byte)56, last[6]); Check.Equal((byte)9, last[9 + 55]);
        foreach (byte[] x in r) Check.True(Protocol.IsValid(x), "checksum");
    }
}

public static class SavedCopyTests
{
    public static void TheCopyOfASavedLayerSurvivesAndIsIndependent()
    {
        string f = Path.Combine(Path.GetTempPath(), "gk64-test-" + Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            AppSettings s = AppSettings.Load(f);
            Check.True(s.SavedOn(4) == null, "nothing saved yet");
            Profile p = new Profile { Name = "Rainy", Effect = EffectKind.Rain, Speed = 44 };
            s.RememberSaved(4, p);
            p.Speed = 99;
            s.Save(f);
            s = AppSettings.Load(f);
            Check.Equal("Rainy", s.SavedOn(4).Name); Check.Equal(44, s.SavedOn(4).Speed); Check.True(s.SavedOn(3) == null, "other layer");
            s.ForgetSaved(4);
            Check.True(s.SavedOn(4) == null, "forgotten");
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(f))) Directory.Delete(Path.GetDirectoryName(f), true); }
    }
}
