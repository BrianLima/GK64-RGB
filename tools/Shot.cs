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
                if (i == 5)
                {
                    const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    ControllerState guitar = new ControllerState { Id = "sample", Name = "Guitar", Kind = ControllerKind.Guitar, Inputs = new System.Collections.Generic.Dictionary<string, double>() };
                    typeof(Engine).GetField("controller", hidden).SetValue(e, guitar); typeof(Engine).GetField("connected", hidden).SetValue(e, new[] { guitar });
                    w.SetUpButtons(); typeof(MainWindow).GetMethod("WatchController", hidden).Invoke(w, null); w.DrawFrame();
                }
                else w.DrawFrame(Effects.Render(s.Current, 0.1, new Press[0], levels));
                Save(w, Path.Combine(folder, names[i] + ".png"), 1.5);
                w.Exiting = true; w.Close();
            }
        }
    }

    /// Swaps and unplugs made-up controllers while their buttons are being set up, in every order, with "Add button" waiting or not.
    static void Swap(string folder, string temp)
    {
        AppSettings s = AppSettings.Load(temp);
        s.Current.Effect = EffectKind.Controller;
        ControllerState xbox = new ControllerState { Id = "xbox", Name = "Xbox controller", Kind = ControllerKind.Gamepad }, guitar = new ControllerState { Id = "guitar", Name = "Guitar", Kind = ControllerKind.Guitar }, other = new ControllerState { Id = "other", Name = "Game controller", Kind = ControllerKind.Other };
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        System.Reflection.FieldInfo connected = typeof(Engine).GetField("controller", hidden), every = typeof(Engine).GetField("connected", hidden);
        System.Reflection.MethodInfo watch = typeof(MainWindow).GetMethod("WatchController", hidden), paint = typeof(MainWindow).GetMethod("Paint", hidden);
        using (Engine e = new Engine(s.Current, true, 1, false))
        {
            MainWindow w = new MainWindow(s, temp, e, true, false) { Left = -5000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
            w.Show();
            w.SetUpButtons();
            foreach (ControllerState c in new[] { xbox, guitar, other }) c.Inputs = new System.Collections.Generic.Dictionary<string, double>();
            connected.SetValue(e, guitar); every.SetValue(e, new[] { xbox, guitar });
            s.Controllers["old"] = new ControllerMap { Name = "Drum kit", Kind = ControllerKind.Drums };
            w.SetUpButtons(); watch.Invoke(w, null); w.DrawFrame(); Save(w, Path.Combine(folder, "pads-setup.png"), 1);
            w.SetUpButtons("old"); watch.Invoke(w, null); w.DrawFrame(); Save(w, Path.Combine(folder, "pads-offline.png"), 1);
            w.ShowPage(null); w.Width = w.MinWidth; w.Height = w.MinHeight; w.UpdateLayout(); watch.Invoke(w, null); w.DrawFrame(); Save(w, Path.Combine(folder, "pads-main.png"), 1);
            w.SetUpButtons(); watch.Invoke(w, null); w.DrawFrame(); Save(w, Path.Combine(folder, "pads-min.png"), 1);
            w.ShowPage(null);
            System.Windows.Controls.ComboBox behind = (System.Windows.Controls.ComboBox)((FrameworkElement)w.Content).FindName("BehindChoices");
            foreach (EffectKind k in new[] { EffectKind.Rainbow, EffectKind.Twinkle, EffectKind.PerKey, EffectKind.SoundPulse, EffectKind.SoundBars })
            {
                foreach (System.Windows.Controls.ComboBoxItem i in behind.Items) if ((EffectKind?)i.Tag == k) behind.SelectedItem = i;
                watch.Invoke(w, null); w.DrawFrame(); Save(w, Path.Combine(folder, "behind-" + k + ".png"), 1);
            }
            s.Controllers.Remove("old");
            Random r = new Random(1);
            ControllerState[] all = { null, xbox, guitar, other, null };
            System.Windows.Controls.Button add = (System.Windows.Controls.Button)((FrameworkElement)w.Content).FindName("AddButton");
            System.Windows.Controls.ComboBox choices = (System.Windows.Controls.ComboBox)((FrameworkElement)w.Content).FindName("ControllerChoices");
            System.Windows.Controls.Slider groups = (System.Windows.Controls.Slider)((FrameworkElement)w.Content).FindName("Groups");
            for (int i = 0; i < 2000; i++)
            {
                ControllerState c = all[r.Next(all.Length)];
                if (c != null) { c = new ControllerState { Id = c.Id, Name = c.Name, Kind = c.Kind }; c.Inputs = new System.Collections.Generic.Dictionary<string, double>(); foreach (string k in "A B Up Down 1 2".Split(' ')) c.Inputs[k] = r.Next(2); }
                connected.SetValue(e, c);
                every.SetValue(e, c == null ? new ControllerState[0] : r.Next(2) == 0 ? new[] { c } : new[] { xbox, c, guitar });
                if (r.Next(6) == 0 && choices.Items.Count > 0) choices.SelectedIndex = r.Next(choices.Items.Count);
                if (r.Next(3) == 0 && add.IsEnabled) add.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (r.Next(4) == 0 && w.IsVisible && groups.IsVisible) { groups.Value = r.Next(1, 16); if (!System.Linq.Enumerable.Any(s.Controllers.Values, m => m.Groups == (int)groups.Value)) throw new Exception("the number of groups was not kept"); }
                if (r.Next(10) == 0) { w.ShowPage(null); w.SetUpButtons(); }
                watch.Invoke(w, null); w.DrawFrame();
                // The mouse may still be dragging across the keys while the controller changes.
                if (typeof(MainWindow).GetProperty("Editing", hidden).GetValue(w, null).Equals(true)) paint.Invoke(w, new object[] { new Point(r.Next(800), r.Next(270)), r.Next(2) == 0 });
                if (i % 20 == 0) w.UpdateLayout();
            }
            w.Exiting = true; w.Close();
        }
        Console.WriteLine("2000 controller changes on the setup page, no errors");
        RenameThenClick(temp);
    }

    /// Types a new profile name and then clicks another profile, which must both work.
    static void RenameThenClick(string temp)
    {
        AppSettings s = AppSettings.Load(temp);
        s.Active = 0; s.Profiles[0].Name = "Before";
        using (Engine e = new Engine(s.Current, true, 1, false))
        {
            MainWindow w = new MainWindow(s, temp, e, true, false) { Left = -5000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false };
            w.Show(); w.Activate();
            FrameworkElement ui = (FrameworkElement)w.Content;
            System.Windows.Controls.TextBox name = (System.Windows.Controls.TextBox)ui.FindName("ProfileName");
            System.Windows.Controls.ListBox list = (System.Windows.Controls.ListBox)ui.FindName("ProfileList");
            System.Windows.Input.Keyboard.Focus(name); name.Text = "After"; w.UpdateLayout();
            ((UIElement)list.Items[2]).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            string shown = ((System.Windows.Controls.TextBlock)((System.Windows.Controls.ListBoxItem)list.Items[0]).Content).Text;
            if (s.Profiles[0].Name != "After" || shown != "After" || s.Active != 2 || name.Text != s.Profiles[2].Name) throw new Exception("rename then click: name " + s.Profiles[0].Name + ", listed as " + shown + ", selected " + s.Active + ", name box " + name.Text);
            Console.WriteLine("Renaming a profile and then clicking another one works");
            w.Exiting = true; w.Close();
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        string temp = Path.Combine(Path.GetTempPath(), "gk64-shot-" + Guid.NewGuid().ToString("N"), "s.json");
        if (Array.IndexOf(args, "readme") > 0 || Array.IndexOf(args, "swap") > 0)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (Array.IndexOf(args, "swap") > 0) Swap(args[0], temp); else Readme(args[0], temp);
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
