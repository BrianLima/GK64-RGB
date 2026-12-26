using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WpfColor = System.Windows.Media.Color;

namespace Gk64Rgb
{
    public sealed class MainWindow : Window
    {
        static readonly string[] SwatchColours = { "#FF0000", "#FF6A00", "#FFD500", "#00FF40", "#00E5FF", "#0050FF", "#8A00FF", "#FF0090", "#FFFFFF" };

        readonly AppSettings settings;
        readonly string settingsPath;
        readonly Engine engine;
        readonly KeyWatcher watcher = new KeyWatcher();
        readonly FrameworkElement ui;
        readonly List<KeyView> keys = new List<KeyView>();
        readonly Dictionary<EffectKind, RadioButton> effects = new Dictionary<EffectKind, RadioButton>();
        readonly Dictionary<Direction, RadioButton> directions = new Dictionary<Direction, RadioButton>();
        readonly Dictionary<Palette, RadioButton> palettes = new Dictionary<Palette, RadioButton>();
        static readonly EffectKind[] EffectOrder =
        {
            EffectKind.Solid, EffectKind.Breathing, EffectKind.Cycle, EffectKind.Rainbow, EffectKind.Wave, EffectKind.Twinkle, EffectKind.Rain,
            EffectKind.Fire, EffectKind.Ripple, EffectKind.Reactive, EffectKind.SoundBars, EffectKind.SoundPulse, EffectKind.KeyboardMic, EffectKind.Controller, EffectKind.PerKey,
            EffectKind.BuiltInSingleKey, EffectKind.BuiltInAurora, EffectKind.BuiltInRipple // started from the guide page, listed only while in use
        };
        readonly DispatcherTimer preview = new DispatcherTimer(DispatcherPriority.Render), save = new DispatcherTimer();
        double hue, sat, val;
        bool syncing;
        readonly bool animate;
        string shownPage;

        public bool Exiting;
        public event Action HiddenToTray, ProfilesChanged, ModeChanged;

        sealed class KeyView { public Key Key; public Border Glow; public TextBlock Label; public Rgb? Last; }

        public MainWindow(AppSettings settings, string settingsPath, Engine engine, bool? dark = null, bool mica = true)
        {
            bool darkTheme = dark ?? Theme.Dark;
            animate = mica && SystemParameters.ClientAreaAnimation; // follows "Animation effects" in Windows settings
            this.settings = settings; this.settingsPath = settingsPath; this.engine = engine;
            Title = "GK64 RGB"; Width = 1040; Height = 810; MinWidth = 980; MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (StreamReader s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))) ui = (FrameworkElement)XamlReader.Parse(Theme.Apply(s.ReadToEnd(), darkTheme));
            Background = ((Panel)ui).Background;
            Content = ui;

            BuildBoard();
            BuildControls();
            BuildButtons();
            engine.SetControllers(settings.Controllers);
            RefreshProfiles();

            engine.StateChanged += (s, d) => Dispatcher.BeginInvoke(new Action(() => ShowState(s, d)));
            watcher.Pressed += k => { if (Effects.UsesKeyPresses(settings.Current.Effect)) engine.KeyPressed(k); };
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                int titleDark = darkTheme ? 1 : 0;
                DwmSetWindowAttribute(h, 20, ref titleDark, 4);
                if (mica) UseMica(h);
                watcher.Attach(h);
                HwndSource.FromHwnd(h).AddHook(Hook);
            };
            preview.Interval = TimeSpan.FromMilliseconds(40);
            preview.Tick += delegate { WatchController(); DrawFrame(); };
            IsVisibleChanged += delegate { preview.IsEnabled = IsVisible; };
            save.Interval = TimeSpan.FromMilliseconds(400);
            save.Tick += delegate { SaveNow(); };
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) { watcher.HandleMessage(msg, l); return IntPtr.Zero; }

        T Find<T>(string name) where T : class { return (T)ui.FindName(name); }

        // ---- keyboard preview -------------------------------------------------------------

        void BuildBoard()
        {
            Canvas board = Find<Canvas>("Board");
            foreach (Key k in Layout.Keys)
            {
                TextBlock label = new TextBlock { Text = k.Label, FontSize = k.Label.Length > 1 ? 11.5 : 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Border cap = new Border { Background = new SolidColorBrush(WpfColor.FromRgb(0x1A, 0x1C, 0x21)), CornerRadius = new CornerRadius(5), Margin = new Thickness(4, 3, 4, 6), Child = label };
                Border glow = new Border { Width = k.Width, Height = Layout.KeyHeight, CornerRadius = new CornerRadius(8), Child = cap };
                Canvas.SetLeft(glow, k.X); Canvas.SetTop(glow, k.Y);
                board.Children.Add(glow);
                keys.Add(new KeyView { Key = k, Glow = glow, Label = label });
            }
            MouseButtonEventHandler down = (s, e) => { if (settings.Current.Effect == EffectKind.PerKey || Editing && chosen != null) { board.CaptureMouse(); Paint(e.GetPosition(board), e.RightButton == MouseButtonState.Pressed); } };
            board.MouseLeftButtonDown += down;
            board.MouseRightButtonDown += down;
            board.MouseMove += (s, e) => { if (board.IsMouseCaptured) Paint(e.GetPosition(board), e.RightButton == MouseButtonState.Pressed); };
            board.MouseUp += delegate { board.ReleaseMouseCapture(); };
        }

        void Paint(Point p, bool erase)
        {
            foreach (KeyView v in keys)
            {
                if (p.X < v.Key.X || p.X > v.Key.X + v.Key.Width || p.Y < v.Key.Y || p.Y > v.Key.Y + Layout.KeyHeight) continue;
                if (Editing && chosen == null) return; // the controller changed while dragging, and the new one has no buttons yet
                if (Editing) { chosen.Keys.Remove(v.Key.Id); if (!erase) chosen.Keys.Add(v.Key.Id); ButtonsChanged(); return; }
                if (erase) settings.Current.Keys.Remove(v.Key.Id); else settings.Current.Keys[v.Key.Id] = settings.Current.Color;
                Changed();
                return;
            }
        }

        public void DrawFrame(Rgb[] frame = null)
        {
            frame = frame ?? (Editing ? ButtonsPicture() : null) ?? engine.CurrentFrame;
            foreach (KeyView v in keys)
            {
                Rgb c = frame[v.Key.Led];
                if (v.Last.HasValue && v.Last.Value.Equals(c)) continue;
                v.Last = c;
                // Unlit keys stay visible as dark grey; legends are lifted so they remain readable.
                v.Glow.Background = new SolidColorBrush(ToWpf(Lift(c, 0x2C)));
                v.Label.Foreground = new SolidColorBrush(ToWpf(Colour.Mix(Lift(c, 0x8C), new Rgb(255, 255, 255), 0.35)));
            }
        }

        static Rgb Lift(Rgb c, int floor)
        {
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            if (max >= floor) return c;
            byte add = (byte)(floor - max);
            return new Rgb((byte)(c.R + add), (byte)(c.G + add), (byte)(c.B + add));
        }

        static WpfColor ToWpf(Rgb c) { return WpfColor.FromRgb(c.R, c.G, c.B); }

        // ---- controls ---------------------------------------------------------------------

        void BuildControls()
        {
            foreach (EffectKind each in EffectOrder)
            {
                EffectKind kind = each;
                RadioButton b = new RadioButton { Content = Mode.EffectNames[(int)kind], GroupName = "effect", Margin = new Thickness(0, 0, 5, 5) };
                b.Checked += delegate { if (!syncing) { settings.Current.SwitchEffect(kind); Changed(); SyncControls(); } };
                effects.Add(kind, b);
                Find<Panel>("EffectButtons").Children.Add(b);
            }
            BuildGuide();
            foreach (Direction each in Enum.GetValues(typeof(Direction)))
            {
                Direction d = each;
                directions.Add(d, AddChoice("Directions", "Move ", d.ToString(), () => settings.Current.RainbowDirection = d));
            }
            foreach (Palette each in Enum.GetValues(typeof(Palette)))
            {
                Palette choice = each;
                RadioButton b = AddChoice("PaletteChoices", "Rainbow colors: ", choice.ToString(), () => settings.Current.RainbowPalette = choice);
                StackPanel look = new StackPanel { Width = 104 };
                look.Children.Add(new Border { Height = 28, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 0, 6), Background = PaletteBrush(choice) });
                look.Children.Add(new TextBlock { Text = choice.ToString(), HorizontalAlignment = HorizontalAlignment.Center });
                b.Content = look; b.Margin = new Thickness(0, 0, 8, 8);
                palettes.Add(choice, b);
            }
            FillCombo("QuietChoices", "Nothing", QuietFallback.Choices, v => settings.Current.QuietNow = v);
            FillCombo("BehindChoices", "Nothing", ControllerLayer.Choices, v => { settings.Current.BehindButtons = v; Find<RadioButton>(v == null ? "TabControllers" : Effects.UsesSound(v.Value) ? "TabSound" : "TabBehind").IsChecked = true; });
            FillCombo("ColourChoices", "Own colors", ColourLayer.Choices, v => settings.Current.ColoursNow = v);
            BuildRanges("RangePanel", "", ranges, rangeValues);
            BuildRanges("BehindRangePanel", "Background ", behindRanges, behindRangeValues);
            FillCombo("BehindColourChoices", "Own colors", ColourLayer.Choices, v => settings.Current.SetColoursOf(settings.Current.BehindButtons.Value, v));
            FillCombo("BehindQuietChoices", "Nothing", QuietFallback.Choices, v => settings.Current.SetQuietOf(settings.Current.BehindButtons.Value, v));
            OnSwitched(Find<CheckBox>("BehindAuto"), v => { settings.Current.ChangeLevels(settings.Current.BehindButtons.Value, l => l.AutoSensitivity = v); Changed(); SyncControls(); });
            Slider sense = Find<Slider>("BehindSense");
            sense.ValueChanged += delegate
            {
                if (syncing) return;
                int v = (int)Math.Round(sense.Value);
                settings.Current.ChangeLevels(settings.Current.BehindButtons.Value, l => { if (l.AutoSensitivity) l.AverageSeconds = v; else l.Speed = v; });
                Changed(); ShowValues();
            };
            Slider speed = Find<Slider>("Speed"), brightness = Find<Slider>("Brightness");
            speed.ValueChanged += delegate { if (!syncing) { int v = (int)Math.Round(speed.Value); if (Averaging) settings.Current.AverageSeconds = v; else if (KeyboardMic) settings.Current.MicSensitivity = v - 1; else settings.Current.Speed = v; Changed(); ShowValues(); } };
            brightness.ValueChanged += delegate { if (!syncing) { settings.Current.Brightness = (int)Math.Round(brightness.Value); Changed(); ShowValues(); } };
            OnSwitched(Find<CheckBox>("AutoSensitivity"), v => { settings.Current.AutoSensitivity = v; Changed(); SyncControls(); });
            Find<Button>("FillAll").Click += delegate { foreach (Key k in Layout.Keys) settings.Current.Keys[k.Id] = settings.Current.Color; Changed(); };
            Find<Button>("ClearAll").Click += delegate { settings.Current.Keys.Clear(); Changed(); };

            ListBox list = Find<ListBox>("ProfileList");
            list.SelectionChanged += delegate { if (!syncing && list.SelectedIndex >= 0) SelectProfile(list.SelectedIndex); };
            TextBox name = Find<TextBox>("ProfileName");
            name.LostKeyboardFocus += delegate { Rename(name.Text); };
            name.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Rename(name.Text); };
            Find<Button>("NewProfile").Click += delegate
            {
                Profile p = settings.Current.Clone();
                p.Name += " copy";
                settings.Profiles.Insert(settings.Active + 1, p);
                SelectProfile(settings.Active + 1);
                name.Focus(); name.SelectAll();
            };
            Find<Button>("DeleteProfile").Click += delegate
            {
                if (settings.Profiles.Count < 2) return;
                Ask("Delete profile?", "This deletes \u201C" + settings.Current.Name + "\u201D from the app.", "Delete", delegate
                {
                    settings.Profiles.RemoveAt(settings.Active);
                    SelectProfile(Math.Min(settings.Active, settings.Profiles.Count - 1));
                });
            };

            foreach (string tab in new[] { "TabControllers", "TabBehind", "TabSound" }) Find<RadioButton>(tab).Checked += delegate { if (!syncing) SyncControls(); };
            Slider behindSpeed = Find<Slider>("BehindSpeed");
            behindSpeed.ValueChanged += delegate { if (!syncing && settings.Current.BehindButtons != null) { settings.Current.SetSpeedOf(settings.Current.BehindButtons.Value, (int)Math.Round(behindSpeed.Value)); Changed(); ShowValues(); } };
            Find<RadioButton>("TargetMain").Checked += delegate { if (!syncing) SyncColour(); };
            Find<RadioButton>("TargetBack").Checked += delegate { if (!syncing) SyncColour(); };
            DragArea(Find<Grid>("Square"), (x, y) => { sat = x; val = 1 - y; PickedColour(); });
            DragArea(Find<Grid>("Hue"), (x, y) => { hue = Math.Min(y, 0.9999); PickedColour(); });
            Find<Grid>("Square").SizeChanged += delegate { ShowColour(); };
            TextBox hex = Find<TextBox>("Hex");
            hex.TextChanged += delegate { Rgb c; if (!syncing && Colour.TryParse(hex.Text, out c)) { Colour.ToHsv(c, out hue, out sat, out val); PickedColour(false); } };
            hex.LostKeyboardFocus += delegate { ShowColour(); };
            foreach (string s in SwatchColours)
            {
                string colour = s;
                Button b = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 0, 5, 0), Cursor = Cursors.Hand, ToolTip = s };
                b.Template = SwatchTemplate(Colour.Parse(s));
                b.Click += delegate { Colour.ToHsv(Colour.Parse(colour), out hue, out sat, out val); PickedColour(); };
                Find<Panel>("Swatches").Children.Add(b);
            }

            Find<Button>("OpenSettings").Click += delegate { ShowPage("SettingsPage"); };
            Find<Button>("OpenGuide").Click += delegate { ShowPage("GuidePage"); };
            Find<Button>("Back").Click += delegate { ShowPage(null); };
            Find<Button>("OpenKeyboard").Click += delegate { Find<TextBlock>("SaveStatus").Text = ""; ShowPage("KeyboardPage"); };
            BuildSaveRows();
            Find<Button>("DialogOk").Click += delegate { CloseDialog(true); };
            Find<Button>("DialogCancel").Click += delegate { CloseDialog(false); };
            PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape && dialogAction != null) { CloseDialog(false); e.Handled = true; } };

            CheckBox on = Find<CheckBox>("LightingOn"), tray = Find<CheckBox>("CloseToTray"), auto = Find<CheckBox>("AutoStart");
            on.IsChecked = settings.LightingOn; tray.IsChecked = settings.CloseToTray; auto.IsChecked = AutoStart.Enabled;
            // Checked/Unchecked rather than Click, so accessibility tools can operate these too.
            OnSwitched(on, v => { settings.LightingOn = engine.On = v; QueueSave(); if (ProfilesChanged != null) ProfilesChanged(); });
            OnSwitched(tray, v => { settings.CloseToTray = v; QueueSave(); });
            OnSwitched(auto, v => AutoStart.Enabled = v);
            string[] layers = { "Standard", "1", "2", "3" };
            for (int i = 0; i < layers.Length; i++)
            {
                int layer = i + 1;
                RadioButton b = new RadioButton { Content = layers[i], GroupName = "layer", IsChecked = settings.ExitLayer == layer, Margin = new Thickness(0, 0, i < 3 ? 4 : 0, 0), ToolTip = i == 0 ? "The keyboard's standard layer" : "Saved layer " + i };
                b.Checked += delegate { settings.ExitLayer = layer; engine.ExitLayer = layer; QueueSave(); };
                Find<Panel>("ExitLayers").Children.Add(b);
            }
        }

        static Brush PaletteBrush(Palette p)
        {
            LinearGradientBrush brush = new LinearGradientBrush { EndPoint = new Point(1, 0) };
            for (int i = 0; i <= 24; i++) brush.GradientStops.Add(new GradientStop(ToWpf(Palettes.At(p, i / 24.0)), i / 24.0));
            return brush;
        }

        /// A dropdown of effects, with an entry for none of them at the top.
        /// Low, Mid and High sliders for the sensitivity of the sound bars.
        void BuildRanges(string panel, string prefix, Slider[] sliders, TextBlock[] values)
        {
            string[] thirds = { "Low", "Mid", "High" };
            for (int i = 0; i < 3; i++)
            {
                int third = i;
                Slider s = sliders[i] = new Slider { Minimum = 1, Maximum = 100 };
                System.Windows.Automation.AutomationProperties.SetName(s, prefix + thirds[i] + " sensitivity");
                s.ValueChanged += delegate { if (!syncing) { settings.Current.SetBarSensitivity(third, (int)Math.Round(s.Value)); Changed(); ShowValues(); } };
                DockPanel top = new DockPanel();
                values[i] = new TextBlock { Foreground = (Brush)ui.FindResource("Muted") };
                DockPanel.SetDock(values[i], Dock.Right);
                top.Children.Add(values[i]); top.Children.Add(new TextBlock { Text = thirds[i] });
                StackPanel column = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
                column.Children.Add(top); column.Children.Add(s);
                Find<Panel>(panel).Children.Add(column);
            }
        }

        void FillCombo(string name, string none, EffectKind[] kinds, Action<EffectKind?> chosen)
        {
            ComboBox box = Find<ComboBox>(name);
            box.Items.Add(new ComboBoxItem { Content = none });
            foreach (EffectKind k in kinds) box.Items.Add(new ComboBoxItem { Content = Mode.EffectNames[(int)k], Tag = k });
            box.SelectionChanged += delegate
            {
                if (syncing || box.SelectedItem == null) return;
                chosen((EffectKind?)((ComboBoxItem)box.SelectedItem).Tag);
                Changed(); SyncControls();
            };
        }

        void SyncCombo(string name, EffectKind? value)
        {
            foreach (ComboBoxItem i in Find<ComboBox>(name).Items) if ((EffectKind?)i.Tag == value) Find<ComboBox>(name).SelectedItem = i;
        }

        RadioButton AddChoice(string panel, string spoken, string text, Action chosen)
        {
            RadioButton b = new RadioButton { Content = text, GroupName = panel, Margin = new Thickness(0, 0, 5, 5) };
            System.Windows.Automation.AutomationProperties.SetName(b, spoken + text);
            b.Checked += delegate { if (!syncing) { chosen(); Changed(); } };
            Find<Panel>(panel).Children.Add(b);
            return b;
        }

        void OnSwitched(CheckBox box, Action<bool> changed)
        {
            RoutedEventHandler h = delegate { if (!syncing) changed(box.IsChecked == true); };
            box.Checked += h; box.Unchecked += h;
        }

        static ControlTemplate SwatchTemplate(Rgb c)
        {
            FrameworkElementFactory f = new FrameworkElementFactory(typeof(Border));
            f.SetValue(Border.BackgroundProperty, new SolidColorBrush(ToWpf(c)));
            f.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            f.SetValue(Border.BorderBrushProperty, new SolidColorBrush(WpfColor.FromArgb(0x40, 0x80, 0x80, 0x80)));
            f.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            return new ControlTemplate(typeof(Button)) { VisualTree = f };
        }

        static void DragArea(FrameworkElement area, Action<double, double> moved)
        {
            Action<Point> report = p => moved(Clamp01(p.X / area.ActualWidth), Clamp01(p.Y / area.ActualHeight));
            area.MouseLeftButtonDown += (s, e) => { area.CaptureMouse(); report(e.GetPosition(area)); };
            area.MouseMove += (s, e) => { if (area.IsMouseCaptured) report(e.GetPosition(area)); };
            area.MouseLeftButtonUp += delegate { area.ReleaseMouseCapture(); };
        }
        static double Clamp01(double x) { return Math.Max(0, Math.Min(1, x)); }

        /// The effect whose colors the color card edits.
        /// Whether the color card shows the colors of the effect behind the controller's buttons, instead of the controllers.
        bool ShowsBehind { get { return settings.Current.Effect == EffectKind.Controller && settings.Current.BehindButtons != null && !Editing && Find<RadioButton>("TabBehind").IsChecked == true; } }

        /// Whether a sound effect plays behind the controller's buttons.
        bool SoundBehind { get { return settings.Current.Effect == EffectKind.Controller && settings.Current.BehindButtons != null && Effects.UsesSound(settings.Current.BehindButtons.Value); } }

        EffectKind ColourSource { get { return ShowsBehind ? settings.Current.ColoursOf(settings.Current.BehindButtons.Value) ?? settings.Current.BehindButtons.Value : settings.Current.ColoursNow ?? settings.Current.Effect; } }

        bool EditingSecond { get { return Effects.SecondColour(ColourSource) != null && Find<RadioButton>("TargetBack").IsChecked == true; } }

        void PickedColour(bool updateHex = true)
        {
            string hex = Colour.ToHex(Colour.FromHsv(hue, sat, val));
            if (Editing) { chosen.Color = hex; ShowColour(updateHex); ButtonsChanged(); ShowButtonColour(); return; }
            if (!EditingSecond) settings.Current.Color = hex;
            else if (ColourSource == EffectKind.SoundBars) settings.Current.Peak = hex;
            else settings.Current.Background = hex;
            ShowColour(updateHex);
            Changed();
        }

        void SyncColour()
        {
            Colour.ToHsv(Colour.Parse(Editing && chosen != null ? chosen.Color : !EditingSecond ? settings.Current.Color : ColourSource == EffectKind.SoundBars ? settings.Current.Peak : settings.Current.Background), out hue, out sat, out val);
            ShowColour();
        }

        void ShowColour(bool updateHex = true)
        {
            Rgb c = Colour.FromHsv(hue, sat, val);
            Grid square = Find<Grid>("Square"), strip = Find<Grid>("Hue");
            Find<Rectangle>("SquareHue").Fill = new SolidColorBrush(ToWpf(Colour.FromHsv(hue, 1, 1)));
            Canvas.SetLeft(Find<Ellipse>("SquareDot"), sat * square.ActualWidth - 7);
            Canvas.SetTop(Find<Ellipse>("SquareDot"), (1 - val) * square.ActualHeight - 7);
            Canvas.SetTop(Find<Rectangle>("HueMark"), hue * strip.ActualHeight - 2);
            Find<Border>("Current").Background = new SolidColorBrush(ToWpf(c));
            if (!updateHex) return;
            bool was = syncing; syncing = true;
            Find<TextBox>("Hex").Text = Colour.ToHex(c);
            syncing = was;
        }

        bool ByRange { get { return settings.Current.Effect == EffectKind.SoundBars && !settings.Current.AutoSensitivity; } }
        readonly Slider[] ranges = new Slider[3];
        readonly TextBlock[] rangeValues = new TextBlock[3];
        readonly Slider[] behindRanges = new Slider[3];
        readonly TextBlock[] behindRangeValues = new TextBlock[3];
        bool KeyboardMic { get { return settings.Current.Effect == EffectKind.KeyboardMic; } }

        /// With automatic sensitivity the second slider sets the averaging time instead.
        bool Averaging { get { return Effects.UsesSound(settings.Current.Effect) && settings.Current.AutoSensitivity; } }

        void ShowValues()
        {
            Find<TextBlock>("SpeedValue").Text = Averaging ? settings.Current.AverageSeconds + " s" : settings.Current.Effect == EffectKind.Controller ? settings.Current.Speed + "%" : KeyboardMic ? (settings.Current.MicSensitivity + 1).ToString() : settings.Current.Speed.ToString();
            for (int i = 0; i < 3; i++) rangeValues[i].Text = behindRangeValues[i].Text = settings.Current.BarSensitivity(i).ToString();
            if (SoundBehind) { Levels l = settings.Current.LevelsOf(settings.Current.BehindButtons.Value); Find<TextBlock>("BehindSenseValue").Text = l.AutoSensitivity ? l.AverageSeconds + " s" : l.Speed.ToString(); }
            if (settings.Current.BehindButtons != null) Find<TextBlock>("BehindSpeedValue").Text = settings.Current.SpeedOf(settings.Current.BehindButtons.Value).ToString();
            Find<TextBlock>("BrightnessValue").Text = settings.Current.Brightness + "%";
        }

        void SyncControls()
        {
            syncing = true;
            Profile p = settings.Current;
            effects[p.Effect].IsChecked = true;
            foreach (KeyValuePair<EffectKind, RadioButton> e in effects)
                e.Value.Visibility = Effects.BuiltIn(e.Key) == 0 || e.Key == EffectKind.KeyboardMic || e.Key == p.Effect ? Visibility.Visible : Visibility.Collapsed;
            Slider second = Find<Slider>("Speed");
            second.Minimum = Averaging ? Profile.MinAverageSeconds : 1;
            second.Maximum = Averaging ? Profile.MaxAverageSeconds : KeyboardMic ? Protocol.MicSensitivityMax + 1 : 100;
            second.Value = Averaging ? p.AverageSeconds : KeyboardMic ? p.MicSensitivity + 1 : p.Speed;
            string secondLabel = Averaging ? "Average over" : p.Effect == EffectKind.Controller ? "Background" : Effects.UsesSound(p.Effect) || KeyboardMic ? "Sensitivity" : "Speed";
            System.Windows.Automation.AutomationProperties.SetName(second, secondLabel);
            Find<CheckBox>("AutoSensitivity").IsChecked = p.AutoSensitivity;
            Find<Slider>("Brightness").Value = p.Brightness;
            Find<TextBox>("ProfileName").Text = p.Name;
            Find<Button>("DeleteProfile").IsEnabled = settings.Profiles.Count > 1;
            ShowIf("SpeedPanel", Effects.UsesSpeed(p.Effect) && !ByRange && (p.Effect != EffectKind.Controller || p.BehindButtons != null));
            ShowIf("RangePanel", ByRange);
            Find<ColumnDefinition>("SecondColumn").Width = new GridLength(ByRange ? 2.1 : 1, GridUnitType.Star);
            for (int i = 0; i < 3; i++) ranges[i].Value = behindRanges[i].Value = p.BarSensitivity(i);
            bool behind = p.Effect == EffectKind.Controller && p.BehindButtons != null, behindMoves = behind && !SoundBehind && Effects.UsesSpeed(p.BehindButtons.Value);
            if (Find<RadioButton>("TabSound").IsChecked == true && !SoundBehind) Find<RadioButton>(behind ? "TabBehind" : "TabControllers").IsChecked = true;
            Find<RadioButton>("TabBehind").Content = SoundBehind ? "Colors" : "Background colors"; // three tabs need shorter names
            ShowIf("TabSound", SoundBehind);
            bool showsSound = SoundBehind && !Editing && Find<RadioButton>("TabSound").IsChecked == true;
            ShowIf("BehindSoundPanel", showsSound);
            if (SoundBehind)
            {
                Levels l = p.LevelsOf(p.BehindButtons.Value);
                bool byRange = p.BehindButtons == EffectKind.SoundBars && !l.AutoSensitivity;
                Find<CheckBox>("BehindAuto").IsChecked = l.AutoSensitivity;
                ShowIf("BehindSensePanel", !byRange); ShowIf("BehindRangePanel", byRange);
                Slider sense = Find<Slider>("BehindSense");
                sense.Minimum = l.AutoSensitivity ? Profile.MinAverageSeconds : 1; sense.Maximum = l.AutoSensitivity ? Profile.MaxAverageSeconds : 100;
                sense.Value = l.AutoSensitivity ? l.AverageSeconds : l.Speed;
                string label = l.AutoSensitivity ? "Average over" : "Sensitivity";
                Find<TextBlock>("BehindSenseLabel").Text = label;
                System.Windows.Automation.AutomationProperties.SetName(sense, "Background " + label.ToLowerInvariant());
                SyncCombo("BehindColourChoices", p.ColoursOf(p.BehindButtons.Value)); SyncCombo("BehindQuietChoices", p.QuietOf(p.BehindButtons.Value));
            }
            ShowIf("BehindSpeedPanel", behindMoves);
            Find<ColumnDefinition>("ThirdGap").Width = new GridLength(behindMoves ? 20 : 0);
            Find<ColumnDefinition>("ThirdColumn").Width = new GridLength(behindMoves ? 1 : 0, GridUnitType.Star);
            if (behind) Find<Slider>("BehindSpeed").Value = p.SpeedOf(p.BehindButtons.Value);
            ShowIf("SideTabs", behind && !Editing); ShowIf("ControllersHeading", !behind); ShowIf("PaletteHeading", !behind);
            ShowIf("BehindPanel", p.Effect == EffectKind.Controller);
            SyncCombo("BehindChoices", p.BehindButtons);
            Find<TextBlock>("SpeedLabel").Text = secondLabel;
            ShowIf("DirectionPanel", p.Effect == EffectKind.Rainbow || behind && p.BehindButtons == EffectKind.Rainbow);
            ShowIf("SourcePanel", Effects.UsesSound(p.Effect));
            ShowIf("QuietPanel", Effects.UsesSound(p.Effect));
            ShowIf("AutoPanel", Effects.UsesSound(p.Effect));
            ShowIf("PalettePanel", ColourSource == EffectKind.Rainbow);
            palettes[p.RainbowPalette].IsChecked = true;
            directions[p.RainbowDirection].IsChecked = true;
            SyncCombo("QuietChoices", p.QuietNow); SyncCombo("ColourChoices", p.ColoursNow);
            string whyNot = SavedLighting.WhyNot(p.Effect);
            Button toKeyboard = Find<Button>("OpenKeyboard");
            toKeyboard.IsEnabled = whyNot == null;
            toKeyboard.ToolTip = whyNot;
            System.Windows.Automation.AutomationProperties.SetHelpText(toKeyboard, whyNot ?? "");
            ShowIf("PaintPanel", p.Effect == EffectKind.PerKey);
            ShowIf("PaintHint", p.Effect == EffectKind.PerKey);
            bool painted = p.ColoursNow == EffectKind.PerKey || ShowsBehind && ColourSource == EffectKind.PerKey, pick = Effects.UsesColour(ColourSource) && !painted;
            ShowIf("ColourPanel", pick);
            ShowIf("NoColour", !pick && ColourSource != EffectKind.Rainbow);
            Find<TextBlock>("NoColour").Text = painted ? "This uses the keys you painted. To change them, select the Per-key effect."
                : KeyboardMic ? "The keyboard listens with its own microphone, under the space bar, and lights itself: the louder the sound, the further the light reaches. The colors are fixed, and the picture shows only those.\n\nIt also works without this app: on the Standard layer, press Fn + \\ until it appears."
                : Effects.BuiltIn(p.Effect) != 0 ? "The keyboard draws this effect by itself, so the app can only set its brightness, and the picture above stays dark.\n\nIt also works without this app: on the Standard layer, press Fn + \\ until it appears." : Mode.EffectNames[(int)ColourSource] + " uses its own colors, so there is nothing to pick.";
            bool controllers = p.Effect == EffectKind.Controller && !ShowsBehind && !showsSound;
            ShowIf("ControllersPanel", controllers);
            if (controllers || showsSound) ShowIf("NoColour", false);
            string secondColour = Effects.SecondColour(ColourSource);
            ShowIf("TargetPanel", secondColour != null);
            Find<RadioButton>("TargetMain").Content = ColourSource == EffectKind.SoundBars ? "Base" : "Main";
            Find<RadioButton>("TargetBack").Content = secondColour;
            Find<Canvas>("Board").Cursor = p.Effect == EffectKind.PerKey || Editing ? Cursors.Pen : null;
            ShowValues();
            SyncColour();
            syncing = false;
            SyncButtons();
        }

        void ShowIf(string name, bool visible) { Find<UIElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed; }

        // ---- dialog -----------------------------------------------------------------------

        Action dialogAction;

        public void Ask(string title, string text, string ok, Action confirmed)
        {
            Find<TextBlock>("DialogTitle").Text = title;
            Find<TextBlock>("DialogText").Text = text;
            Find<Button>("DialogOk").Content = ok;
            dialogAction = confirmed;
            ShowIf("Dialog", true);
            if (animate)
            {
                Find<UIElement>("Dialog").BeginAnimation(OpacityProperty, Ease(0, 1, 200));
                ScaleTransform grow = new ScaleTransform();
                Find<UIElement>("DialogBox").RenderTransform = grow;
                grow.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(1.06, 1, 250));
                grow.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(1.06, 1, 250));
            }
            Find<Button>("DialogCancel").Focus();
        }

        void CloseDialog(bool confirmed)
        {
            Action a = dialogAction;
            dialogAction = null;
            ShowIf("Dialog", false);
            if (confirmed && a != null) a();
        }

        // ---- pages ------------------------------------------------------------------------

        /// Shows a page in place of the main controls, or the main controls again for null.
        public void ShowPage(string page)
        {
            bool main = page == null || page == "ButtonsPage"; // setting up buttons happens beside the picture of the keyboard
            ShowIf("BoardPage", main); ShowIf("ControlsPage", main);
            ShowIf("ProfilesCard", page == null); ShowIf("EffectCard", page == null);
            ShowIf("ButtonsCard", page == "ButtonsPage"); ShowIf("ButtonCard", page == "ButtonsPage");
            ShowIf("Back", page != null);
            ShowIf("SettingsPage", page == "SettingsPage"); ShowIf("KeyboardPage", page == "KeyboardPage"); ShowIf("GuidePage", page == "GuidePage");
            Find<Button>("OpenGuide").IsEnabled = page != "GuidePage" && !engine.Saving;
            Find<Button>("OpenSettings").IsEnabled = page != "SettingsPage" && !engine.Saving;
            if (page != shownPage)
            {
                bool within = main && (shownPage == null || shownPage == "ButtonsPage");
                shownPage = page;
                capturing = null;
                SyncControls();
                if (within) foreach (string card in page == null ? new[] { "ProfilesCard", "EffectCard" } : new[] { "ButtonsCard", "ButtonCard" }) Enter(card, page == null ? -24 : 48);
                else if (page == null) { Enter("BoardPage", -24); Enter("ControlsPage", -24); } else Enter(page, 48);
            }
            RefreshSaveRows();
        }

        // ---- controller buttons -----------------------------------------------------------

        ControllerMap map;          // buttons of the controller being set up
        string mapId;
        ButtonLight chosen;
        Dictionary<string, double> capturing; // what was already pressed when "Add button" was chosen, or null

        bool Editing { get { return shownPage == "ButtonsPage"; } }

        void BuildButtons()
        {
            Find<Button>("AddButton").Click += delegate
            {
                ControllerState s = Selected;
                capturing = capturing != null || s == null ? null : new Dictionary<string, double>(s.Inputs);
                SyncButtons();
            };
            Find<Button>("RemoveButton").Click += delegate { int at = map.Buttons.IndexOf(chosen); map.Buttons.Remove(chosen); chosen = map.Buttons.Count == 0 ? null : map.Buttons[Math.Min(at, map.Buttons.Count - 1)]; ButtonsChanged(); SyncControls(); };
            Find<Button>("AllKeys").Click += delegate { chosen.Keys = Layout.Keys.Select(k => k.Id).ToList(); ButtonsChanged(); };
            Find<Button>("NoKeys").Click += delegate { chosen.Keys.Clear(); ButtonsChanged(); };
            Find<RadioButton>("ActionColor").Checked += delegate { if (!syncing) { chosen.Action = ButtonAction.Color; ButtonsChanged(); SyncControls(); } };
            Find<RadioButton>("ActionBrightness").Checked += delegate { if (!syncing) { chosen.Action = ButtonAction.Brightness; ButtonsChanged(); SyncControls(); } };
            Slider pressed = Find<Slider>("HoldPressed"), released = Find<Slider>("HoldReleased");
            pressed.ValueChanged += delegate { if (!syncing) { chosen.Pressed = (int)Math.Round(pressed.Value); ButtonsChanged(); ShowHold(); } };
            released.ValueChanged += delegate { if (!syncing) { chosen.Released = (int)Math.Round(released.Value); ButtonsChanged(); ShowHold(); } };
            Slider time = Find<Slider>("HoldTime");
            time.ValueChanged += delegate { if (!syncing) { chosen.TransitionMs = (int)Math.Round(time.Value / 50) * 50; ButtonsChanged(); ShowHold(); } };
            Slider groups = Find<Slider>("Groups");
            groups.ValueChanged += delegate { if (!syncing) { map.Groups = (int)Math.Round(groups.Value); ButtonsChanged(); ShowGroups(); } };
            ComboBox box = Find<ComboBox>("ControllerChoices");
            box.SelectionChanged += delegate { if (!syncing && box.SelectedItem != null) { LoadButtons((string)((ComboBoxItem)box.SelectedItem).Tag); SyncControls(); } };
            ListBox list = Find<ListBox>("ButtonList");
            list.SelectionChanged += delegate { if (!syncing && list.SelectedIndex >= 0) { chosen = map.Buttons[list.SelectedIndex]; SyncControls(); } };
        }

        /// Opens the setup of the given controller, or of the one in use.
        public void SetUpButtons(string id = null)
        {
            ControllerState used = engine.Controller;
            LoadButtons(id ?? (used != null ? used.Id : mapId ?? settings.Controllers.Keys.FirstOrDefault()));
            if (Editing) SyncControls(); else ShowPage("ButtonsPage");
        }

        void LoadButtons(string id)
        {
            capturing = null;
            mapId = id;
            map = null;
            ControllerState s = Selected;
            if (id != null && !settings.Controllers.TryGetValue(id, out map) && s != null)
            {
                map = ControllerMap.For(s);
                settings.Controllers[id] = map;
                ButtonsChanged();
            }
            chosen = map == null ? null : map.Buttons.FirstOrDefault();
        }

        /// The controller being set up, or null while it is not connected.
        ControllerState Selected
        {
            get
            {
                ControllerState used = engine.Controller;
                return used != null && used.Id == mapId ? used : engine.Connected.FirstOrDefault(c => c.Id == mapId);
            }
        }

        static Brush StatusBrush(ControllerEntry e) { return new SolidColorBrush(e.InUse ? WpfColor.FromRgb(0x3D, 0xD6, 0x8C) : e.Connected ? WpfColor.FromRgb(0x4C, 0xC2, 0xFF) : WpfColor.FromRgb(0x80, 0x80, 0x80)); }

        /// Lists the controllers on the main page and in the setup's dropdown.
        void SyncControllers()
        {
            List<ControllerEntry> all = ControllerEntry.List(engine.Connected, engine.Controller, settings.Controllers);
            Panel rows = Find<Panel>("ControllerRows");
            rows.Children.Clear();
            foreach (ControllerEntry each in all)
            {
                ControllerEntry e = each;
                DockPanel row = new DockPanel { Width = 232 };
                Ellipse dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center, Fill = StatusBrush(e) };
                TextBlock status = new TextBlock { Text = e.Status, Foreground = (Brush)ui.FindResource("Muted"), Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(status, Dock.Right);
                row.Children.Add(dot); row.Children.Add(status); row.Children.Add(new TextBlock { Text = e.Name, TextTrimming = TextTrimming.CharacterEllipsis });
                Button b = new Button { Content = row, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = "Set up the buttons of " + e.Name };
                System.Windows.Automation.AutomationProperties.SetName(b, e.Name + ", " + e.Status);
                b.Click += delegate { SetUpButtons(e.Id); };
                rows.Children.Add(b);
            }
            if (all.Count == 0) rows.Children.Add(new TextBlock { Text = "None found yet. Connect a game controller and it appears here.", TextWrapping = TextWrapping.Wrap, Foreground = (Brush)ui.FindResource("Muted") });

            bool was = syncing;
            syncing = true;
            ComboBox box = Find<ComboBox>("ControllerChoices");
            box.Items.Clear();
            foreach (ControllerEntry e in all) box.Items.Add(new ComboBoxItem { Content = e.Name, Tag = e.Id });
            int at = all.FindIndex(e => e.Id == mapId);
            box.SelectedIndex = at;
            syncing = was;
            Find<TextBlock>("ChoiceStatus").Text = at < 0 ? "No controller" : all[at].Status;
            Find<Ellipse>("ChoiceDot").Fill = StatusBrush(at < 0 ? new ControllerEntry() : all[at]);
        }

        void ButtonsChanged() { engine.SetControllers(settings.Controllers); QueueSave(); }

        void SyncButtons()
        {
            if (!Editing) return;
            syncing = true;
            ListBox list = Find<ListBox>("ButtonList");
            list.Items.Clear();
            if (map != null)
                foreach (ButtonLight b in map.Buttons)
                {
                    string name = ControllerNames.Of(map.Kind, b.Input);
                    StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(new Ellipse { Width = 12, Height = 12, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center, Fill = b.Action == ButtonAction.Color ? new SolidColorBrush(ToWpf(Colour.Parse(b.Color))) : (Brush)new LinearGradientBrush(Colors.White, WpfColor.FromRgb(0x30, 0x30, 0x30), 0) });
                    row.Children.Add(new TextBlock { Text = name });
                    ListBoxItem item = new ListBoxItem { Content = row };
                    System.Windows.Automation.AutomationProperties.SetName(item, name);
                    list.Items.Add(item);
                }
            list.SelectedIndex = map == null ? -1 : map.Buttons.IndexOf(chosen);
            list.ScrollIntoView(list.SelectedItem);
            bool connected = Selected != null, asking = capturing != null;
            Button add = Find<Button>("AddButton");
            add.IsEnabled = connected; add.Content = asking ? "Cancel" : "Add";
            Find<Button>("RemoveButton").IsEnabled = chosen != null && !asking;
            Find<TextBlock>("ButtonName").Text = asking ? "Add button" : chosen != null ? ControllerNames.Of(map.Kind, chosen.Input) : map != null ? map.Name : "No controller";
            Find<TextBlock>("ButtonHelp").Text = asking ? "Press a button on the " + map.Name + " now." : chosen != null ? "" : connected ? "Choose Add, then press the button on the controller." : map != null ? "Connect this controller to add buttons." : "Connect a game controller to set up its buttons.";
            ShowIf("ButtonHelp", asking || chosen == null);
            ShowIf("ButtonOptions", !asking && chosen != null);
            ShowIf("GroupsCard", map != null);
            if (map != null) { Find<Slider>("Groups").Value = map.Groups; ShowGroups(); }
            bool colour = chosen != null && chosen.Action == ButtonAction.Color;
            if (chosen != null)
            {
                Find<RadioButton>("ActionColor").IsChecked = colour; Find<RadioButton>("ActionBrightness").IsChecked = !colour;
                Find<Slider>("HoldPressed").Value = chosen.Pressed; Find<Slider>("HoldReleased").Value = chosen.Released; Find<Slider>("HoldTime").Value = chosen.TransitionMs;
                ShowIf("HoldPanel", !colour);
                ShowHold();
            }
            ShowIf("ControllersPanel", false);
            ShowIf("ColourPanel", colour); ShowIf("TargetPanel", false); ShowIf("PalettePanel", false); ShowIf("NoColour", !colour);
            Find<TextBlock>("NoColour").Text = chosen == null ? "" : "This button sets how bright its keys are, whatever they are showing, so there is no color to pick.\n\nTriggers and whammy bars change it gradually.";
            syncing = false;
        }

        void ShowGroups() { Find<TextBlock>("GroupsValue").Text = map.Groups == 1 ? "Last one only" : map.Groups == ControllerMap.EveryKey ? "Every key" : map.Groups + " groups"; }

        void ShowHold()
        {
            Find<TextBlock>("HoldPressedValue").Text = chosen.Pressed + "%"; Find<TextBlock>("HoldReleasedValue").Text = chosen.Released + "%";
            Find<TextBlock>("HoldTimeValue").Text = chosen.TransitionMs == 0 ? "None" : (chosen.TransitionMs / 1000.0).ToString("0.0#") + " s";
        }

        void ShowButtonColour()
        {
            ListBoxItem item = Find<ListBox>("ButtonList").SelectedItem as ListBoxItem;
            if (item != null) ((Ellipse)((StackPanel)item.Content).Children[0]).Fill = new SolidColorBrush(ToWpf(Colour.Parse(chosen.Color)));
        }

        string shownControllers = "", usedId;
        bool usedPressed;

        /// Runs with the preview: notices controllers coming, going and being used, and the press that "Add" waits for.
        void WatchController()
        {
            if (settings.Current.Effect != EffectKind.Controller) { if (Editing) ShowPage(null); return; }
            ControllerState used = engine.Controller;
            string id = used == null ? null : used.Id;
            // Pressing something on another controller moves the setup to that one, except while "Add" waits for this one.
            bool pressed = used != null && used.Inputs.Any(i => i.Value > 0.5 && i.Key != "Tilt");
            bool switched = used != null && id != mapId && (id != usedId || pressed && !usedPressed) && (capturing == null || Selected == null);
            usedId = id; usedPressed = pressed;
            if (Editing && switched) { LoadButtons(id); SyncControls(); }

            string now = id + "|" + mapId + "|" + string.Join("|", engine.Connected.Select(c => c.Id)) + "|" + settings.Controllers.Count;
            if (now != shownControllers)
            {
                shownControllers = now;
                if (capturing != null && Selected == null) capturing = null;
                SyncControllers();
                SyncButtons();
            }
            ControllerState s = Selected;
            if (capturing == null || s == null) return;
            foreach (KeyValuePair<string, double> i in s.Inputs.OrderByDescending(x => x.Value))
            {
                double before;
                capturing.TryGetValue(i.Key, out before);
                if (i.Value < before) capturing[i.Key] = i.Value; // released, so it may be pressed again
                if (i.Value < 0.6 || i.Value - before < 0.5) continue;
                capturing = null;
                chosen = map.Buttons.FirstOrDefault(b => b.Input == i.Key);
                if (chosen == null) { chosen = new ButtonLight { Input = i.Key, Color = ControllerNames.ColourOf(i.Key) }; map.Buttons.Add(chosen); ButtonsChanged(); }
                SyncControls();
                return;
            }
        }

        /// While setting up: every button's keys, the chosen one's brightest. Pressing a button shows the real thing.
        Rgb[] ButtonsPicture()
        {
            ControllerState s = engine.Controller;
            if (map == null || capturing == null && s != null && s.Id == mapId && map.Buttons.Any(b => s.Inputs.ContainsKey(b.Input) && s.Inputs[b.Input] > 0.3)) return null;
            Rgb[] frame = new Rgb[Protocol.LedCount];
            foreach (ButtonLight b in map.Buttons.OrderBy(x => x == chosen))
                foreach (string k in b.Keys)
                    if (b == chosen || b.Action == ButtonAction.Color) frame[Layout.ById(k).Led] = Colour.Mix(new Rgb(), b.Action == ButtonAction.Color ? Colour.Parse(b.Color) : new Rgb(200, 200, 200), b == chosen ? 1 : 0.3);
            return frame;
        }

        static readonly EffectKind[] BuiltInOrder = { EffectKind.BuiltInSingleKey, EffectKind.BuiltInAurora, EffectKind.BuiltInRipple, EffectKind.KeyboardMic };

        void BuildGuide()
        {
            foreach (EffectKind each in BuiltInOrder)
            {
                EffectKind kind = each;
                Button start = new Button { Content = KeyboardGuide.NameOf(kind), Margin = new Thickness(0, 0, 6, 6) };
                System.Windows.Automation.AutomationProperties.SetName(start, "Start " + KeyboardGuide.NameOf(kind));
                start.Click += delegate
                {
                    settings.Current.SwitchEffect(kind); Changed(); SyncControls();
                    Find<CheckBox>("LightingOn").IsChecked = true;
                    ShowPage(null);
                };
                Find<Panel>("GuideEffects").Children.Add(start);
            }
            foreach (KeyboardGuide.Group g in KeyboardGuide.Groups)
            {
                StackPanel card = new StackPanel();
                card.Children.Add(new TextBlock { Text = g.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                if (g.Note != null) card.Children.Add(new TextBlock { Text = g.Note, Style = (Style)ui.FindResource("Note"), Margin = new Thickness(0, 0, 0, 8) });
                foreach (KeyboardGuide.Shortcut s in g.Shortcuts)
                {
                    DockPanel row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    row.Children.Add(new TextBlock { Text = s.Keys, Width = 150, FontWeight = FontWeights.SemiBold });
                    row.Children.Add(new TextBlock { Text = s.Does, TextWrapping = TextWrapping.Wrap });
                    card.Children.Add(row);
                }
                Find<Panel>("GuideCards").Children.Add(new Border { Style = (Style)ui.FindResource("SettingCard"), Child = card });
            }
        }

        /// Windows 11 page motion: fade in while gliding a short way into place, quick at first and settling gently.
        void Enter(string name, double fromBelow)
        {
            if (!animate) return;
            UIElement e = Find<UIElement>(name);
            TranslateTransform move = new TranslateTransform();
            e.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, Ease(fromBelow, 0, 350));
            e.BeginAnimation(OpacityProperty, Ease(0, 1, 250));
        }

        static DoubleAnimation Ease(double from, double to, int ms)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } };
        }

        sealed class SaveRow { public int Layer; public TextBlock Holds; public Button Save, Edit; }
        readonly List<SaveRow> saveRows = new List<SaveRow>();

        void BuildSaveRows()
        {
            for (int layer = Protocol.FirstOnboardLayer; layer <= Protocol.LastOnboardLayer; layer++)
            {
                SaveRow row = new SaveRow { Layer = layer };
                string name = "Layer " + (layer - 1);
                row.Save = new Button { Content = "Save here", Margin = new Thickness(8, 0, 0, 0) };
                row.Edit = new Button { Content = "Edit copy", Margin = new Thickness(8, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(row.Save, "Save to " + name);
                System.Windows.Automation.AutomationProperties.SetName(row.Edit, "Edit copy of " + name);
                row.Holds = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)ui.FindResource("Muted") };
                row.Save.Click += delegate { SaveTo(row.Layer); };
                row.Edit.Click += delegate { EditCopy(row.Layer); };
                DockPanel line = new DockPanel();
                DockPanel.SetDock(row.Save, Dock.Right); DockPanel.SetDock(row.Edit, Dock.Right);
                line.Children.Add(row.Save); line.Children.Add(row.Edit);
                line.Children.Add(new TextBlock { Text = name, Width = 70, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(row.Holds);
                Find<Panel>("SaveLayers").Children.Add(new Border { Style = (Style)ui.FindResource("SettingCard"), Child = line });
                saveRows.Add(row);
            }
        }

        void RefreshSaveRows()
        {
            Profile p = settings.Current;
            bool can = SavedLighting.CanSave(p.Effect), busy = engine.Saving;
            string effect = Mode.EffectNames[(int)p.Effect];
            Find<TextBlock>("SaveWhat").Text = "\u201C" + p.Name + "\u201D with the " + effect + " effect";
            Find<TextBlock>("SaveNote").Text = !can ? SavedLighting.WhyNot(p.Effect) + " Pick another effect to save this profile."
                : Effects.UsesSpeed(p.Effect) ? "Choose a layer. The keyboard plays animations at about 10 steps per second, so they look less smooth than live." : "Choose a layer.";
            foreach (SaveRow row in saveRows)
            {
                Profile saved = settings.SavedOn(row.Layer);
                row.Holds.Text = saved == null ? "Nothing saved from this app" : saved.Name + " (" + Mode.EffectNames[(int)saved.Effect] + ")";
                row.Save.IsEnabled = can && !busy;
                row.Edit.IsEnabled = saved != null && !busy;
            }
            Find<Button>("Back").IsEnabled = !busy;
        }

        void SaveTo(int layer)
        {
            Profile p = settings.Current.Clone();
            string name = "layer " + (layer - 1);
            Ask("Replace the lighting on " + name + "?", "Your keyboard's " + name + " will be replaced with \u201C" + p.Name + "\u201D. This is permanent: what is there now can't be recovered.\n\nYour key mappings and macros don't change.",
                "Replace", delegate { StartSave(layer, p, name); });
        }

        void StartSave(int layer, Profile p, string name)
        {
            ProgressBar bar = Find<ProgressBar>("SaveProgress");
            TextBlock status = Find<TextBlock>("SaveStatus");
            bar.Value = 0; bar.Visibility = Visibility.Visible;
            status.Text = "Saving to " + name + ". Keep the keyboard plugged in.";
            double shown = 0;
            engine.SaveToLayer(layer, p,
                x => { if (x - shown < 0.01 && x < 1) return; shown = x; Dispatcher.BeginInvoke(new Action(() => bar.Value = x)); },
                (error, touched) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    bar.Visibility = Visibility.Hidden;
                    if (error == null) settings.RememberSaved(layer, p); else if (touched) settings.ForgetSaved(layer);
                    SaveNow();
                    status.Text = error != null ? "Not saved. " + error + (touched ? " The lighting on " + name + " may be incomplete, so save to it again." : "")
                        : "Saved to " + name + "." + (engine.On ? " To see it, turn off Live lighting and switch the keyboard to that layer." : " The keyboard is showing it now.");
                    ShowPage(Find<UIElement>("KeyboardPage").Visibility == Visibility.Visible ? "KeyboardPage" : null);
                })));
            ShowPage("KeyboardPage");
        }

        void EditCopy(int layer)
        {
            Profile p = settings.SavedOn(layer).Clone();
            p.Name += " (layer " + (layer - 1) + ")";
            settings.Profiles.Insert(settings.Active + 1, p);
            SelectProfile(settings.Active + 1);
            ShowPage(null);
        }

        // ---- profiles ---------------------------------------------------------------------

        public void SelectProfile(int index)
        {
            CloseDialog(false);
            settings.Active = index;
            Changed();
            RefreshProfiles();
            RefreshSaveRows();
        }

        void Rename(string name)
        {
            name = name.Trim();
            if (name.Length == 0 || name == settings.Current.Name) { Find<TextBox>("ProfileName").Text = settings.Current.Name; return; }
            settings.Current.Name = name;
            QueueSave();
            // Not RefreshProfiles: this also runs when a click on another profile takes the focus, and that click needs its row to stay.
            ((TextBlock)((ListBoxItem)Find<ListBox>("ProfileList").Items[settings.Active]).Content).Text = name;
            Find<TextBox>("ProfileName").Text = name;
            if (ProfilesChanged != null) ProfilesChanged();
        }

        void RefreshProfiles()
        {
            syncing = true;
            ListBox list = Find<ListBox>("ProfileList");
            list.Items.Clear();
            foreach (Profile p in settings.Profiles) list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis } });
            list.SelectedIndex = settings.Active;
            list.ScrollIntoView(list.SelectedItem);
            syncing = false;
            SyncControls();
            if (ProfilesChanged != null) ProfilesChanged();
        }

        void Changed() { engine.SetProfile(settings.Current); QueueSave(); ShowMode(); }
        void QueueSave() { save.Stop(); save.Start(); }

        public void SaveNow()
        {
            save.Stop();
            try { settings.Save(settingsPath); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Find<TextBlock>("Status").Text = "Could not save your settings: " + e.Message;
            }
        }

        public void ToggleLighting() { Find<CheckBox>("LightingOn").IsChecked = !engine.On; }

        // ---- status and window ------------------------------------------------------------

        EngineState state = EngineState.Searching;

        public string ModeText { get { return Mode.Describe(state, engine.Layer, settings.Current.Effect); } }

        void ShowMode()
        {
            Find<TextBlock>("ModeText").Text = ModeText;
            if (ModeChanged != null) ModeChanged();
        }

        public void ShowState(EngineState s, string detail)
        {
            state = s;
            ShowMode();
            string text; string dot = "#E0A030";
            switch (s)
            {
                case EngineState.Running: text = detail == "" ? "GK64 connected" : detail == "?" ? "GK64 connected. No sound output found." : "GK64 connected, listening to " + detail; dot = "#3DD68C"; break;
                case EngineState.Off: text = "Live lighting is off. The keyboard is using its own saved lighting."; dot = "#A2A8B3"; break;
                case EngineState.LayerSwitched: text = "You switched layers on the keyboard, so live lighting stopped. Turn it on here or switch back to the live layer to resume."; break;
                case EngineState.Unsupported: text = "This keyboard is a different version (" + detail + ") that the app doesn't support."; break;
                case EngineState.Failed: text = "Reconnecting. If this continues, close other keyboard lighting apps. (" + detail + ")"; break;
                default: text = "Keyboard not found. Connect it with the USB cable."; break;
            }
            Find<TextBlock>("Status").Text = text;
            Find<TextBlock>("Status").ToolTip = text;
            Find<Ellipse>("StatusDot").Fill = new SolidColorBrush(ToWpf(Colour.Parse(dot)));
            // Layer shortcuts on the keyboard pause and resume live lighting for now only; the saved preference stays as it is.
            // The engine is asked rather than the state, which may be out of date if the switch was just clicked.
            if (s != EngineState.LayerSwitched && s != EngineState.Running) return;
            syncing = true; Find<CheckBox>("LightingOn").IsChecked = engine.On; syncing = false;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (engine.Saving) { Exiting = false; e.Cancel = true; return; } // stopping halfway would leave a layer incomplete
            if (!Exiting && settings.CloseToTray) { e.Cancel = true; Hide(); if (HiddenToTray != null) HiddenToTray(); }
            base.OnClosing(e);
        }

        /// The Windows 11 backdrop. Older versions of Windows refuse it and keep the plain background.
        void UseMica(IntPtr h)
        {
            int backdrop = 2;
            if (DwmSetWindowAttribute(h, 38, ref backdrop, 4) != 0) return;
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
            Margins all = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(h, ref all);
            Background = Brushes.Transparent;
            ((Panel)ui).Background = Brushes.Transparent;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
    }
}
