using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gk64Rgb;

/// Renders the window for each effect to PNG files, without touching the keyboard or real settings.
static class Shot
{
    [STAThread]
    static void Main(string[] args)
    {
        string temp = Path.Combine(Path.GetTempPath(), "gk64-shot-" + Guid.NewGuid().ToString("N"), "s.json");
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
                w.DrawFrame(); w.UpdateLayout();
                FrameworkElement c = (FrameworkElement)w.Content;
                RenderTargetBitmap b = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                b.Render(c);
                PngBitmapEncoder p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b));
                using (FileStream f = File.Create(Path.Combine(args[0], "shot" + i + ".png"))) p.Save(f);
                w.Exiting = true; w.Close();
            }
        }
        if (Directory.Exists(Path.GetDirectoryName(temp))) Directory.Delete(Path.GetDirectoryName(temp), true);
    }
}
