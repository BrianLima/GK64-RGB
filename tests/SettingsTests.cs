using System.IO;
using Gk64Rgb;

public static class SettingsTests
{
    static string TempFile() { return Path.Combine(Path.GetTempPath(), "gk64-test-" + System.Guid.NewGuid().ToString("N"), "settings.json"); }
    static void Clean(string f) { if (Directory.Exists(Path.GetDirectoryName(f))) Directory.Delete(Path.GetDirectoryName(f), true); }

    public static void SavedProfilesComeBack()
    {
        string f = TempFile();
        try
        {
            AppSettings s = AppSettings.Load(f);
            Profile p = s.Current.Clone();
            p.Name = "Caf\u00e9"; p.Effect = EffectKind.PerKey; p.Speed = 12; p.Keys["W"] = "#00FF00";
            s.Profiles.Add(p); s.Active = s.Profiles.Count - 1;
            s.Save(f); s.Save(f);
            Profile q = AppSettings.Load(f).Current;
            Check.Equal("Caf\u00e9", q.Name); Check.Equal(EffectKind.PerKey, q.Effect); Check.Equal(12, q.Speed); Check.Equal("#00FF00", q.Keys["W"]);
        }
        finally { Clean(f); }
    }

    public static void MissingFileGivesUsableDefaults()
    {
        AppSettings s = AppSettings.Load(TempFile());
        Check.True(s.Profiles.Count > 0 && s.Current != null && s.LightingOn, "defaults");
    }

    public static void AWrongKindOfNumberCountsAsDamagedToo()
    {
        foreach (string speed in new[] { "35.5", "\"fast\"", "99999999999" })
        {
            string f = TempFile();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, "{\"Profiles\":[{\"Name\":\"Mine\",\"Speed\":" + speed + "}]}");
                Check.Equal("Rainbow", AppSettings.Load(f).Current.Name, speed);
                Check.True(File.Exists(f + ".bad"), speed + " kept aside");
            }
            finally { Clean(f); }
        }
    }

    public static void DamagedFileIsKeptAsideAndDefaultsUsed()
    {
        string f = TempFile();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, "{ nope");
            Check.True(AppSettings.Load(f).Profiles.Count > 0, "defaults");
            Check.Equal("{ nope", File.ReadAllText(f + ".bad"));
        }
        finally { Clean(f); }
    }

    public static void OutOfRangeValuesAreRepaired()
    {
        string f = TempFile();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, "{\"Active\":9,\"ExitLayer\":77,\"Profiles\":[{\"Name\":null,\"Effect\":42,\"Speed\":999,\"Brightness\":-5,\"Color\":\"x\",\"Keys\":{\"W\":\"bad\",\"Nope\":\"#FFFFFF\"}}]}");
            AppSettings s = AppSettings.Load(f);
            Profile p = s.Current;
            Check.Equal(0, s.Active); Check.Equal(1, s.ExitLayer); Check.Equal(100, p.Speed); Check.Equal(0, p.Brightness);
            Check.Equal(EffectKind.Solid, p.Effect); Check.Equal(0, p.Keys.Count);
            Rgb c; Check.True(p.Name != null && Colour.TryParse(p.Color, out c), "repaired name and colour");
        }
        finally { Clean(f); }
    }

    public static void CloneDoesNotSharePaintedKeys()
    {
        Profile a = new Profile(); Profile b = a.Clone();
        b.Keys["A"] = "#FFFFFF";
        Check.Equal(0, a.Keys.Count);
    }

    public static void EachEffectKeepsItsOwnSpeedAndBrightness()
    {
        Profile p = new Profile { Effect = EffectKind.Ripple, Speed = 9, Brightness = 40 };
        p.SwitchEffect(EffectKind.SoundBars);
        p.Speed = 90; p.Brightness = 70;
        p.SwitchEffect(EffectKind.Ripple);
        Check.Equal(9, p.Speed); Check.Equal(40, p.Brightness);
        p.SwitchEffect(EffectKind.SoundBars);
        Check.Equal(90, p.Speed); Check.Equal(70, p.Brightness);
    }

    public static void AnEffectNotAdjustedYetStartsAtTheDefaults()
    {
        Profile p = new Profile { Effect = EffectKind.Ripple, Speed = 9, Brightness = 40 };
        p.SwitchEffect(EffectKind.Fire);
        Check.Equal(35, p.Speed); Check.Equal(100, p.Brightness);
    }

    public static void EachEffectsValuesSurviveSaving()
    {
        string f = TempFile();
        try
        {
            AppSettings s = AppSettings.Load(f);
            s.Current.SwitchEffect(EffectKind.Rain); s.Current.Speed = 77; s.Current.Brightness = 55;
            s.Current.SwitchEffect(EffectKind.Fire); s.Current.Speed = 5;
            s.Save(f);
            Profile p = AppSettings.Load(f).Current;
            Check.Equal(5, p.Speed);
            p.SwitchEffect(EffectKind.Rain);
            Check.Equal(77, p.Speed); Check.Equal(55, p.Brightness);
        }
        finally { Clean(f); }
    }

    public static void CloneDoesNotShareEffectValues()
    {
        Profile a = new Profile { Effect = EffectKind.Rain, Speed = 20 };
        a.SwitchEffect(EffectKind.Fire);
        Profile b = a.Clone();
        b.SwitchEffect(EffectKind.Rain); b.Speed = 80; b.SwitchEffect(EffectKind.Fire);
        a.SwitchEffect(EffectKind.Rain);
        Check.Equal(20, a.Speed);
    }

    public static void DamagedEffectValuesAreRepaired()
    {
        string f = TempFile();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, "{\"Profiles\":[{\"Effect\":0,\"Speed\":35,\"Brightness\":100,\"Levels\":{\"8\":{\"Speed\":999,\"Brightness\":-5},\"9\":null}}]}");
            Profile p = AppSettings.Load(f).Current;
            p.SwitchEffect(EffectKind.Rain);
            Check.Equal(100, p.Speed); Check.Equal(0, p.Brightness);
            p.SwitchEffect(EffectKind.Fire);
            Check.Equal(35, p.Speed); Check.Equal(100, p.Brightness);
        }
        finally { Clean(f); }
    }
}
