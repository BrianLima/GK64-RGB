using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gk64Rgb;

/// Renders the window for each effect to PNG files, without touching the keyboard or real settings.
static class Shot
{
    static void Save(MainWindow w, string path, double scale)
    {
        w.UpdateLayout();
        FrameworkElement c = (FrameworkElement)w.Content;
        RenderTargetBitmap b = new RenderTargetBitmap((int)(c.ActualWidth * scale), (int)(c.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        b.Render(c);
        PngBitmapEncoder p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b));
        using (FileStream f = File.Create(path)) p.Save(f);
    }

    /// The README's pictures. Sound bars are drawn from made-up levels, so nothing has to be playing.
    static void Readme(string folder, string temp)
    {
        AppSettings s = AppSettings.Load(temp);
        Profile keys = new Profile { Name = "Gaming", Effect = EffectKind.PerKey, Color = "#FF0050" };
        foreach (Key k in Layout.Keys) keys.Keys[k.Id] = "#1430A0";
        foreach (string id in "W A S D".Split(' ')) keys.Keys[id] = "#FF0050";
        foreach (string id in "1 2 3 4 5".Split(' ')) keys.Keys[id] = "#FFB000";
        foreach (string id in "Q E R F".Split(' ')) keys.Keys[id] = "#00E5FF";
        s.Profiles.Add(keys);
        s.Profiles.Add(new Profile { Name = "Music", Effect = EffectKind.SoundBars, Color = "#00FF40", Peak = "#FF0040" });
        SoundLevels levels = new SoundLevels { Bass = 0.9, Playing = true, Bands = new[] { 0.95, 1, 0.8, 0.62, 0.78, 0.9, 0.7, 0.5, 0.42, 0.6, 0.72, 0.5, 0.36, 0.25, 0.15 } };
        s.Profiles.Add(new Profile { Name = "Guitar", Effect = EffectKind.Controller });
        s.Controllers["sample"] = ControllerMap.For(new ControllerState { Name = "Guitar", Kind = ControllerKind.Guitar });
        string[] names = { "rainbow", "hotkeys", null, "per-key", "sound-bars", "controller" };
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i] == null) continue;
            s.Active = i == 1 ? 0 : i;
            using (Engine e = new Engine(s.Current, true, 1, false))
            {
                MainWindow w = new MainWindow(s, temp, e, true, false) { Left = -5000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
                w.Show();
                w.ShowState(EngineState.Running, i == 4 ? "Speakers" : "");
                if (i == 1) w.ShowPage("GuidePage");
                if (i == 5) { w.SetUpButtons(); w.DrawFrame(); }
                else w.DrawFrame(Effects.Render(s.Current, 0.1, new Press[0], levels));
                Save(w, Path.Combine(folder, names[i] + ".png"), 1.5);
                w.Exiting = true; w.Close();
            }
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        string temp = Path.Combine(Path.GetTempPath(), "gk64-shot-" + Guid.NewGuid().ToString("N"), "s.json");
        if (Array.IndexOf(args, "readme") > 0)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Readme(args[0], temp);
            if (Directory.Exists(Path.GetDirectoryName(temp))) Directory.Delete(Path.GetDirectoryName(temp), true);
            return;
        }
        AppSettings s = AppSettings.Load(temp);
        s.Profiles.Add(new Profile { Name = "Gaming", Effect = EffectKind.PerKey, Color = "#FF0050" });
        foreach (string k in "W A S D".Split(' ')) s.Profiles[3].Keys[k] = "#FF0050";
        s.Profiles.Add(new Profile { Name = "Rain", Effect = EffectKind.Rain, Color = "#00FF66", Background = "#000A04", Speed = 50 });
        s.Profiles.Add(new Profile { Name = "Fire", Effect = EffectKind.Fire });
        s.Profiles.Add(new Profile { Name = "Music", Effect = EffectKind.SoundBars, Color = "#00FF40", Peak = "#FF0040" });
        s.Profiles.Add(new Profile { Name = "Pulse", Effect = EffectKind.SoundPulse, AutoSensitivity = true, AverageSeconds = 20 });
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        for (int i = 0; i < s.Profiles.Count; i++)
        {
            s.Active = i;
            using (Engine e = new Engine(s.Current, true, 1, false))
            {
                MainWindow w = new MainWindow(s, temp, e, Array.IndexOf(args, "light") < 0, false) { Left = -5000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
                if (Array.IndexOf(args, "min") > 0) { w.Width = w.MinWidth; w.Height = w.MinHeight; }
                e.Start();
                w.Show();
                w.ShowState(i == 3 ? EngineState.LayerSwitched : EngineState.Running, i == 6 ? "Speakers" : "");
                System.Threading.Thread.Sleep(i >= 6 ? 1500 : 700);
                if (i == 1) { e.KeyPressed(Layout.ById("G")); System.Threading.Thread.Sleep(350); }
                if (i == 2) w.ShowPage("SettingsPage");
                if (i == 3) w.ShowPage("GuidePage");
                if (i == 4) { s.RememberSaved(4, s.Profiles[5]); w.ShowPage("KeyboardPage"); }
                if (i == 6 && Array.IndexOf(args, "dialog") > 0) { w.ShowPage("KeyboardPage"); w.Ask("Replace the lighting on layer 3?", "Your keyboard's layer 3 will be replaced.", "Replace", delegate { }); }
                w.DrawFrame();
                Save(w, Path.Combine(args[0], "shot" + i + ".png"), 1);
                w.Exiting = true; w.Close();
            }
        }
        if (Directory.Exists(Path.GetDirectoryName(temp))) Directory.Delete(Path.GetDirectoryName(temp), true);
    }
}
