using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Gk64Rgb
{
    public enum EngineState { Searching, Running, Off, LayerSwitched, Unsupported, Failed }

    /// Renders the active profile on a background thread and streams it to the keyboard, reconnecting as needed.
    public sealed class Engine : IDisposable
    {
        const int FrameMs = 40, ControllerFrameMs = 10; // buttons should light up without a noticeable wait
        readonly bool useKeyboard;
        readonly Func<Keyboard> connect;
        readonly Thread thread;
        readonly ConcurrentQueue<Key> pressed = new ConcurrentQueue<Key>();
        volatile bool stopping, on;
        volatile Profile profile;
        volatile Rgb[] frame = new Rgb[Protocol.LedCount];
        volatile int exitLayer;

        /// Raised on the engine thread.
        public event Action<EngineState, string> StateChanged;
        EngineState state = (EngineState)(-1);
        string detail;
        int reportedLayer;
        bool layerSwitched;
        volatile int layer;

        public Engine(Profile start, bool lightingOn, int exitLayer, bool useKeyboard = true, Func<Keyboard> connect = null)
        {
            this.connect = connect ?? Connect;
            profile = start.Clone(); on = lightingOn; this.exitLayer = exitLayer; this.useKeyboard = useKeyboard;
            thread = new Thread(Loop) { IsBackground = true, Name = "Lighting", Priority = ThreadPriority.AboveNormal };
        }

        public void Start() { thread.Start(); }
        /// Layer the keyboard last reported, or 0 if not known yet.
        public int Layer { get { return layer; } }
        public Rgb[] CurrentFrame { get { return frame; } }
        volatile Dictionary<string, ControllerMap> maps = new Dictionary<string, ControllerMap>();
        volatile ControllerState controller;
        /// The connected game controller while the controller effect is selected, or null.
        public ControllerState Controller { get { return controller; } }
        volatile ControllerState[] connected = new ControllerState[0];
        /// All connected game controllers while the controller effect is selected.
        public ControllerState[] Connected { get { return connected; } }
        public void SetControllers(Dictionary<string, ControllerMap> all)
        {
            Dictionary<string, ControllerMap> copy = new Dictionary<string, ControllerMap>();
            foreach (KeyValuePair<string, ControllerMap> m in all) copy[m.Key] = m.Value.Clone();
            maps = copy;
        }
        public void SetProfile(Profile p) { profile = p.Clone(); }
        public bool On { get { return on; } set { on = value; } }
        public int ExitLayer { set { exitLayer = value; } }
        public void KeyPressed(Key k) { if (pressed.Count < 50) pressed.Enqueue(k); }

        sealed class SaveJob { public int Layer; public Profile Profile; public Action<double> Progress; public Action<string, bool> Done; }
        volatile SaveJob job;

        /// True while a layer is being written; the app must not exit until it finishes.
        public bool Saving { get { return job != null; } }

        /// Permanently replaces the lighting of an onboard layer (2-4). done gets null or an error, and whether the layer was touched.
        /// Both callbacks run on the engine thread.
        public void SaveToLayer(int number, Profile p, Action<double> progress, Action<string, bool> done)
        {
            job = new SaveJob { Layer = number, Profile = p.Clone(), Progress = progress, Done = done };
        }

        void RunSave(Keyboard keyboard)
        {
            SaveJob j = job;
            if (j == null) return;
            string error = null;
            try
            {
                if (keyboard == null) { error = "The keyboard is not connected."; return; }
                int hold;
                byte[] data = SavedLighting.Build(SavedLighting.Frames(j.Profile, out hold), hold);
                keyboard.SaveLighting(j.Layer, data, j.Progress);
            }
            catch (Exception e) { error = e.Message; throw; }
            finally { job = null; j.Done(error, keyboard != null && keyboard.Erased); }
            if (!on) keyboard.ShowLayer(j.Layer); // the save itself is complete by now
        }

        void Report(EngineState s, string d = "")
        {
            if (s == state && d == detail && layer == reportedLayer) return;
            state = s; detail = d; reportedLayer = layer;
            Action<EngineState, string> h = StateChanged;
            if (h != null) h(s, d);
        }

        void Loop()
        {
            Keyboard keyboard = null;
            SoundCapture sound = null;
            QuietFallback quiet = null;
            ColourLayer colours = null;
            ControllerReader pads = null;
            ControllerLayer buttons = null;
            Stopwatch clock = Stopwatch.StartNew();
            double last = 0, phase = 0, nextTry = 0;
            int seen = 0;
            Pause pause = new Pause();
            List<Press> presses = new List<Press>();
            try
            {
                while (!stopping)
                {
                    double now = clock.Elapsed.TotalSeconds;
                    Profile p = profile;
                    double elapsed = Math.Min(0.25, now - last);
                    // Sound effects are drawn the same way whether selected or behind the controller's buttons.
                    Profile drawn = p.BehindButtons != null && Effects.UsesSound(p.BehindButtons.Value) ? ControllerLayer.Background(p) ?? p : p;
                    phase += elapsed * Effects.CyclesPerSecond(drawn.Speed);
                    last = now;
                    Key k;
                    while (pressed.TryDequeue(out k)) presses.Add(new Press(k, phase));
                    presses.RemoveAll(x => phase - x.At >= Effects.RippleLife);
                    if (Effects.UsesSound(drawn.Effect)) { if (sound == null) { sound = new SoundCapture(); quiet = new QuietFallback(); colours = new ColourLayer(); } }
                    else if (sound != null) { sound.Dispose(); sound = null; }
                    SoundLevels levels = sound == null ? null : sound.Analyzer.Read(elapsed, drawn.AutoSensitivity ? drawn.AverageSeconds : 0);
                    Rgb[] next = Effects.Render(drawn, phase, presses, levels);
                    if (sound != null) next = quiet.Apply(drawn, colours.Apply(drawn, next, levels, elapsed), levels, elapsed);
                    if (p.Effect == EffectKind.Controller)
                    {
                        if (pads == null) { pads = new ControllerReader(); buttons = new ControllerLayer(); }
                        ControllerState pad = pads.Current;
                        ControllerMap map = null;
                        if (pad != null && !maps.TryGetValue(pad.Id, out map)) map = ControllerMap.For(pad);
                        controller = pad; connected = pads.All;
                        seen = pads.Presses;
                        next = buttons.Apply(p, map, pads.Take(), elapsed, sound == null ? null : next);
                    }
                    else if (pads != null) { pads.Dispose(); pads = null; controller = null; connected = new ControllerState[0]; }
                    ControllerReader reader = pads;
                    int before = seen;
                    Func<bool> pressedSince = reader == null ? (Func<bool>)null : () => reader.Presses != before;
                    frame = next; // only once finished: the window may look at any moment

                    if (useKeyboard)
                    {
                        try
                        {
                            if (keyboard == null && now >= nextTry)
                            {
                                nextTry = now + 2;
                                keyboard = connect();
                            }
                            if (keyboard != null) keyboard.ExitLayer = exitLayer;
                            RunSave(keyboard);
                            if (keyboard != null)
                            {
                                if (on)
                                {
                                    layerSwitched = false;
                                    if (!keyboard.Live) keyboard.EnterLive();
                                    try
                                    {
                                        byte builtIn = Effects.BuiltIn(p.Effect);
                                        if (builtIn != 0) keyboard.ShowBuiltIn(builtIn, p.Brightness * Protocol.BuiltInBrightnessMax / 100, p.MicSensitivity);
                                        else keyboard.Show(next, reader == null ? null : buttons.Urgent, pressedSince);
                                    }
                                    catch (IOException)
                                    {
                                        // After an Fn layer switch the keyboard stops answering color updates; that is not a lost connection.
                                        if (keyboard.LayerChangedByUser == 0) throw;
                                    }
                                    layer = keyboard.Layer;
                                    if (keyboard.LayerChangedByUser != 0) { on = false; layerSwitched = true; }
                                    else Report(EngineState.Running, sound == null ? "" : sound.Device ?? "?");
                                }
                                if (!on)
                                {
                                    keyboard.LeaveLive();
                                    keyboard.Idle();
                                    layer = keyboard.Layer;
                                    if (keyboard.LiveWanted) on = true; // the next round starts live lighting
                                    else Report(layerSwitched ? EngineState.LayerSwitched : EngineState.Off);
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            if (!Keyboard.IsLinkError(e)) throw;
                            if (keyboard != null) { keyboard.Dispose(); keyboard = null; }
                            Report(EngineState.Failed, e.Message);
                        }
                    }
                    else RunSave(null);
                    int spare = (pads != null ? ControllerFrameMs : FrameMs) - (int)((clock.Elapsed.TotalSeconds - now) * 1000);
                    if (spare > 0 && (pressedSince == null || !pressedSince())) pause.Wait(spare);
                }
            }
            finally { pause.Dispose(); if (keyboard != null) keyboard.Dispose(); if (sound != null) sound.Dispose(); if (pads != null) pads.Dispose(); }
        }

        Keyboard Connect()
        {
            uint other;
            Keyboard k = Keyboard.FirstOf(HidPort.Find(), path => new Keyboard(path), out other);
            if (k == null && other != 0) Report(EngineState.Unsupported, "model " + other);
            else if (k == null) Report(EngineState.Searching);
            return k;
        }

        public void Dispose()
        {
            stopping = true;
            if (thread.IsAlive) thread.Join(4000);
        }
    }
}
