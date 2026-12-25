using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Gk64Rgb
{
    /// Saved as numbers in settings.json: only ever add to the end.
    public enum EffectKind { Solid, Breathing, Rainbow, Ripple, PerKey, Cycle, Wave, Twinkle, Rain, Fire, Reactive, SoundBars, SoundPulse, KeyboardMic, BuiltInSingleKey, BuiltInAurora, BuiltInRipple, Controller }

    /// Which way a rainbow moves. Saved as numbers too.
    public enum Direction { Right, Left, Down, Up }

    /// Slider values of one effect. Replaced, never changed in place, so copies of a profile can share them.
    public sealed class Levels
    {
        public Levels() { AverageSeconds = 10; }
        public int Speed { get; set; }
        public int Brightness { get; set; }
        public bool AutoSensitivity { get; set; }
        public int AverageSeconds { get; set; }
    }

    public sealed class Profile
    {
        public const int MinAverageSeconds = 2, MaxAverageSeconds = 60;

        public string Name { get; set; }
        public EffectKind Effect { get; set; }
        /// Slider values of the current effect; the other effects' values wait in Levels.
        public int Speed { get; set; }
        public int Brightness { get; set; }
        /// Sound effects only: follow the average loudness of the last AverageSeconds instead of the sensitivity in Speed.
        public bool AutoSensitivity { get; set; }
        public int AverageSeconds { get; set; }
        /// Keyboard mic only: its five sensitivity steps (0-4), kept in Speed.
        [ScriptIgnore]
        public int MicSensitivity { get { return (ClampSpeed(Speed) - 1) / 20; } set { Speed = ClampSpeed(value * 20 + 20); } }
        /// Keyed by effect number, like Effect itself.
        public Dictionary<string, Levels> Levels { get; set; }
        /// Sound bars without automatic sensitivity: sliders for the low, middle and high third. Null until moved, meaning Speed.
        public int? BarsLow { get; set; }
        public int? BarsMid { get; set; }
        public int? BarsHigh { get; set; }
        /// Third 0, 1 or 2 of the bars.
        public int BarSensitivity(int third) { return (third == 0 ? BarsLow : third == 1 ? BarsMid : BarsHigh) ?? SpeedOf(EffectKind.SoundBars); }
        public void SetBarSensitivity(int third, int value) { value = ClampSpeed(value); if (third == 0) BarsLow = value; else if (third == 1) BarsMid = value; else BarsHigh = value; }
        /// Effect shown behind the controller's buttons, or null for dark. Speed holds its brightness.
        public EffectKind? BehindButtons { get; set; }
        public string Color { get; set; }
        public string Background { get; set; }
        /// Color of the tallest sound bars; separate because backgrounds are usually dark.
        public string Peak { get; set; }
        public Dictionary<string, string> Keys { get; set; }
        public Direction RainbowDirection { get; set; }
        public Palette RainbowPalette { get; set; }
        /// Effect that colors the sound bars, or null for their own colors.
        public EffectKind? BarsColours { get; set; }
        /// The same for sound pulse.
        public EffectKind? PulseColours { get; set; }
        /// Whichever of those belongs to the current effect.
        [ScriptIgnore]
        public EffectKind? ColoursNow
        {
            get { return ColoursOf(Effect); }
            set { SetColoursOf(Effect, value); }
        }
        /// What sound bars show while nothing plays, or null for no change.
        public EffectKind? Quiet { get; set; }
        /// The same for sound pulse.
        public EffectKind? PulseQuiet { get; set; }
        /// Whichever of those belongs to the current effect.
        [ScriptIgnore]
        public EffectKind? QuietNow
        {
            get { return QuietOf(Effect); }
            set { SetQuietOf(Effect, value); }
        }

        public Profile()
        {
            Name = "Profile"; Speed = 35; Brightness = 100; Color = "#00B4FF"; Background = "#080018"; Peak = "#FF0060"; Quiet = EffectKind.Wave; PulseQuiet = EffectKind.Wave; AverageSeconds = 10;
            Keys = new Dictionary<string, string>();
            Levels = new Dictionary<string, Levels>();
        }

        public Profile Clone()
        {
            Profile p = (Profile)MemberwiseClone();
            p.Keys = new Dictionary<string, string>(Keys);
            p.Levels = new Dictionary<string, Levels>(Levels);
            return p;
        }

        /// Changes effect, putting away the current slider values and bringing back the new effect's own.
        public void SwitchEffect(EffectKind effect)
        {
            Levels[((int)Effect).ToString()] = new Levels { Speed = Speed, Brightness = Brightness, AutoSensitivity = AutoSensitivity, AverageSeconds = AverageSeconds };
            Effect = effect;
            Levels own = Stored(effect);
            Speed = own.Speed; Brightness = own.Brightness; AutoSensitivity = own.AutoSensitivity; AverageSeconds = own.AverageSeconds;
        }

        /// Speed of any effect in this profile, selected or not.
        public int SpeedOf(EffectKind effect) { return effect == Effect ? Speed : Stored(effect).Speed; }
        public void SetSpeedOf(EffectKind effect, int value) { ChangeLevels(effect, l => l.Speed = value); }

        /// Slider values of any effect in this profile, selected or not. A copy: change them with ChangeLevels.
        public Levels LevelsOf(EffectKind effect)
        {
            if (effect == Effect) return new Levels { Speed = Speed, Brightness = Brightness, AutoSensitivity = AutoSensitivity, AverageSeconds = AverageSeconds };
            Levels own = Stored(effect);
            return new Levels { Speed = own.Speed, Brightness = own.Brightness, AutoSensitivity = own.AutoSensitivity, AverageSeconds = own.AverageSeconds };
        }

        public void ChangeLevels(EffectKind effect, Action<Levels> change)
        {
            Levels l = LevelsOf(effect); // replaced, not changed: copies of this profile share the stored ones
            change(l);
            l.Speed = ClampSpeed(l.Speed); l.Brightness = ClampBrightness(l.Brightness); l.AverageSeconds = ClampAverage(l.AverageSeconds);
            if (effect == Effect) { Speed = l.Speed; Brightness = l.Brightness; AutoSensitivity = l.AutoSensitivity; AverageSeconds = l.AverageSeconds; }
            else Levels[((int)effect).ToString()] = l;
        }

        /// Effect that colors a sound effect, or null for its own colors.
        public EffectKind? ColoursOf(EffectKind effect) { return effect == EffectKind.SoundBars ? BarsColours : effect == EffectKind.SoundPulse ? PulseColours : null; }
        public void SetColoursOf(EffectKind effect, EffectKind? value) { if (effect == EffectKind.SoundPulse) PulseColours = value; else BarsColours = value; }
        /// What a sound effect shows while nothing plays.
        public EffectKind? QuietOf(EffectKind effect) { return effect == EffectKind.SoundPulse ? PulseQuiet : Quiet; }
        public void SetQuietOf(EffectKind effect, EffectKind? value) { if (effect == EffectKind.SoundPulse) PulseQuiet = value; else Quiet = value; }

        /// Slider values put away for an effect, or the ones it starts with.
        Levels Stored(EffectKind effect)
        {
            Levels own;
            if (Levels.TryGetValue(((int)effect).ToString(), out own)) return own;
            Profile fresh = new Profile();
            return new Levels { Speed = effect == EffectKind.KeyboardMic ? 60 : fresh.Speed, Brightness = fresh.Brightness };
        }

        /// A copy that looks as if another effect were selected in this profile, but at the current effect's brightness.
        public Profile Showing(EffectKind other)
        {
            Profile p = Clone();
            p.SwitchEffect(other);
            p.Brightness = Brightness;
            return p;
        }

        static int ClampSpeed(int v) { return Math.Max(1, Math.Min(100, v)); }
        static int ClampBrightness(int v) { return Math.Max(0, Math.Min(100, v)); }
        static int ClampAverage(int v) { return Math.Max(MinAverageSeconds, Math.Min(MaxAverageSeconds, v)); }

        internal void Repair()
        {
            Profile fallback = new Profile();
            Rgb c;
            if (string.IsNullOrWhiteSpace(Name)) Name = fallback.Name;
            if (!Enum.IsDefined(typeof(EffectKind), Effect)) Effect = EffectKind.Solid;
            if (!Enum.IsDefined(typeof(Direction), RainbowDirection)) RainbowDirection = fallback.RainbowDirection;
            if (!Enum.IsDefined(typeof(Palette), RainbowPalette)) RainbowPalette = fallback.RainbowPalette;
            if (BarsColours != null && !ColourLayer.Choices.Contains(BarsColours.Value)) BarsColours = null;
            if (PulseColours != null && !ColourLayer.Choices.Contains(PulseColours.Value)) PulseColours = null;
            if (Quiet != null && !QuietFallback.Choices.Contains(Quiet.Value)) Quiet = fallback.Quiet;
            if (PulseQuiet != null && !QuietFallback.Choices.Contains(PulseQuiet.Value)) PulseQuiet = fallback.PulseQuiet;
            if (BehindButtons != null && !ControllerLayer.Choices.Contains(BehindButtons.Value)) BehindButtons = null;
            if (BarsLow != null) BarsLow = ClampSpeed(BarsLow.Value);
            if (BarsMid != null) BarsMid = ClampSpeed(BarsMid.Value);
            if (BarsHigh != null) BarsHigh = ClampSpeed(BarsHigh.Value);
            Speed = ClampSpeed(Speed);
            Brightness = ClampBrightness(Brightness);
            AverageSeconds = ClampAverage(AverageSeconds);
            Levels = (Levels ?? fallback.Levels).Where(l => l.Value != null).ToDictionary(l => l.Key, l => new Levels { Speed = ClampSpeed(l.Value.Speed), Brightness = ClampBrightness(l.Value.Brightness), AutoSensitivity = l.Value.AutoSensitivity, AverageSeconds = ClampAverage(l.Value.AverageSeconds) });
            if (!Colour.TryParse(Color, out c)) Color = fallback.Color;
            if (!Colour.TryParse(Background, out c)) Background = fallback.Background;
            if (!Colour.TryParse(Peak, out c)) Peak = fallback.Peak;
            Keys = (Keys ?? fallback.Keys).Where(k => Layout.ById(k.Key) != null && Colour.TryParse(k.Value, out c)).ToDictionary(k => k.Key, k => k.Value);
        }
    }

    public sealed class AppSettings
    {
        public List<Profile> Profiles { get; set; }
        public int Active { get; set; }
        public bool LightingOn { get; set; }
        public bool CloseToTray { get; set; }
        public bool TrayTipShown { get; set; }
        /// Keyboard layer to return to when live lighting stops: 1 = standard, 2-4 = onboard layers 1-3.
        public int ExitLayer { get; set; }

        public AppSettings()
        {
            Profiles = new List<Profile>();
            OnKeyboard = new Dictionary<string, Profile>();
            Controllers = new Dictionary<string, ControllerMap>();
            LightingOn = true; CloseToTray = true; ExitLayer = 1;
        }

        /// Our own copies of what was saved to the onboard layers, by layer number, since the keyboard cannot be read back.
        public Dictionary<string, Profile> OnKeyboard { get; set; }
        public Profile SavedOn(int layer) { Profile p; return OnKeyboard.TryGetValue(layer.ToString(), out p) ? p : null; }
        public void RememberSaved(int layer, Profile p) { OnKeyboard[layer.ToString()] = p.Clone(); }
        public void ForgetSaved(int layer) { OnKeyboard.Remove(layer.ToString()); }

        /// Button setups by controller id.
        public Dictionary<string, ControllerMap> Controllers { get; set; }

        [ScriptIgnore]
        public Profile Current { get { return Profiles[Active]; } }

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GK64-RGB", "settings.json"); }
        }

        public static AppSettings Load(string file)
        {
            AppSettings s = null;
            if (File.Exists(file))
            {
                try { s = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(file)); }
                catch (Exception e)
                {
                    if (!(e is ArgumentException || e is InvalidOperationException || e is FormatException)) throw;
                    File.Copy(file, file + ".bad", true);
                }
            }
            s = s ?? new AppSettings();
            s.Repair();
            return s;
        }

        void Repair()
        {
            Profiles = (Profiles ?? new List<Profile>()).Where(p => p != null).ToList();
            if (Profiles.Count == 0)
            {
                Profiles.Add(new Profile { Name = "Rainbow", Effect = EffectKind.Rainbow });
                Profiles.Add(new Profile { Name = "Ripple", Effect = EffectKind.Ripple, Speed = 60 });
                Profiles.Add(new Profile { Name = "Calm", Effect = EffectKind.Breathing, Speed = 15 });
            }
            OnKeyboard = (OnKeyboard ?? new Dictionary<string, Profile>()).Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value);
            Controllers = (Controllers ?? new Dictionary<string, ControllerMap>()).Where(c => c.Value != null).ToDictionary(c => c.Key, c => c.Value);
            foreach (ControllerMap c in Controllers.Values) c.Repair();
            foreach (Profile p in Profiles.Concat(OnKeyboard.Values)) p.Repair();
            if (Active < 0 || Active >= Profiles.Count) Active = 0;
            if (ExitLayer < 1 || ExitLayer > 4) ExitLayer = 1;
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
        }
    }
}
