using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Gk64Rgb;

/// Hardware check through the same code the app uses. No arguments: read-only info.
/// "live": cold-starts live mode repeatedly, times every effect, and always restores the saved lighting.
static class Probe
{
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "controller") return Controller(args.Length > 1 ? int.Parse(args[1]) : 5);
        var paths = HidPort.Find();
        Console.WriteLine("Control interfaces: " + paths.Count);
        if (paths.Count == 0) return 1;
        try
        {
            using (Keyboard k = new Keyboard(paths[0]))
                Console.WriteLine("Model " + k.ModelId + "  firmware 0x" + k.FirmwareId.ToString("X8") + " v" + k.FirmwareVersion);
            if (args.Length == 0) return 0;
            if (args[0] == "save") return Save(paths[0], int.Parse(args[1]), (EffectKind)Enum.Parse(typeof(EffectKind), args[2]), args.Length > 3 ? args[3] : "#00B4FF");
            if (args[0] == "mic") return Mic(paths[0], args.Length > 1 ? int.Parse(args[1]) : 8);
            for (int i = 0; i < 6; i++)
            {
                if (i % 2 == 1) Thread.Sleep(3000); // let the link lapse so this is a true cold start
                using (Keyboard k = new Keyboard(paths[0])) { k.EnterLive(); Console.WriteLine("Start " + (i + 1) + ": live after " + k.LiveAttempts + " attempt(s)"); }
            }
            using (Keyboard k = new Keyboard(paths[0]))
            {
                k.EnterLive();
                foreach (EffectKind e in Enum.GetValues(typeof(EffectKind)))
                {
                    Profile p = new Profile { Effect = e, Speed = 60 };
                    p.Keys["W"] = p.Keys["A"] = p.Keys["S"] = p.Keys["D"] = "#FF0000";
                    Press[] g = { new Press(Layout.ById("G"), 0) };
                    Stopwatch w = Stopwatch.StartNew();
                    int n = 0;
                    for (; w.ElapsedMilliseconds < 3000; n++) k.Show(Effects.Render(p, w.Elapsed.TotalSeconds * 0.65 % 1, g));
                    Console.WriteLine(e + ": " + (n / w.Elapsed.TotalSeconds).ToString("0") + " updates/s");
                }
            }
            Console.WriteLine("Saved lighting restored");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAILED: " + e); return 1; }
    }
    /// "controller [seconds]": shows what a connected game controller reports.
    /// Opens and closes every controller directly many times over, Xbox-style ones too, to show that neither upsets the app.
    static void Reopen(int times)
    {
        foreach (HidPad.Found f in HidPad.Find())
        {
            int opened = 0, read = 0;
            for (int i = 0; i < times; i++)
                using (HidPad p = HidPad.Open(f.Path)) { if (p == null) continue; opened++; Thread.Sleep(i % 5); if (p.Inputs != null) read++; }
            Console.WriteLine(f.Id + (f.XboxStyle ? " (Xbox-style)" : "") + ": opened " + opened + " of " + times + ", still readable " + read);
        }
        GC.Collect(); GC.WaitForPendingFinalizers();
    }

    static int Controller(int seconds)
    {
        Reopen(300);
        using (ControllerReader r = new ControllerReader())
        {
            string last = null;
            for (int t = 0; t < seconds * 1000; t += 20, Thread.Sleep(20))
            {
                ControllerState s = r.Current;
                string now = s == null ? "No controller" : s.Name + " (" + s.Kind + ", " + s.Id + "):";
                if (s != null) foreach (System.Collections.Generic.KeyValuePair<string, double> i in s.Inputs) if (i.Value > 0) now += " " + ControllerNames.Of(s.Kind, i.Key) + "=" + i.Value.ToString("0.0");
                if (now != last) Console.WriteLine(now);
                last = now;
            }
        }
        return 0;
    }
    /// "mic [seconds]": runs the keyboard's microphone effect, then checks that streamed colors still work.
    static int Mic(string path, int seconds)
    {
        using (Keyboard k = new Keyboard(path))
        {
            k.EnterLive();
            for (int step = 0; step <= Protocol.MicSensitivityMax; step++)
            {
                k.ShowBuiltIn(Protocol.EffectMic, 20, step);
                Console.WriteLine("Sensitivity " + (step + 1) + ": keyboard reports " + BitConverter.ToString(k.LastEffect));
                for (int t = 0; t < seconds * 1000 / 5; t += 40) { k.ShowBuiltIn(Protocol.EffectMic, 20, step); Thread.Sleep(40); }
            }
            foreach (byte own in new[] { Protocol.EffectSingleKey, Protocol.EffectAurora, Protocol.EffectRipple })
            {
                for (int t = 0; t < 2000; t += 40) { k.ShowBuiltIn(own, 20, 0); Thread.Sleep(40); }
                Console.WriteLine("Built-in effect " + own + ": keyboard reports " + BitConverter.ToString(k.LastEffect));
            }
            Rgb[] blue = Effects.Render(new Profile { Color = "#0050FF" }, 0, new Press[0]);
            for (int t = 0; t < 1500; t += 40) { k.Show(blue); Thread.Sleep(40); }
            Console.WriteLine("Back to streamed colors: keyboard reports " + BitConverter.ToString(k.LastEffect) + ", still live: " + (k.LayerChangedByUser == 0));
        }
        return 0;
    }
    /// "save <layer 1-3> <effect> [color]": permanently replaces that layer's lighting, then shows the layer.
    static int Save(string path, int number, EffectKind effect, string color)
    {
        using (Keyboard k = new Keyboard(path))
        {
            int hold;
            byte[] data = SavedLighting.Build(SavedLighting.Frames(new Profile { Effect = effect, Color = color }, out hold), hold);
            Stopwatch w = Stopwatch.StartNew();
            k.SaveLighting(number + 1, data, delegate { });
            Console.WriteLine("Saved " + effect + " to layer " + number + ": " + data.Length + " bytes in " + w.Elapsed.TotalSeconds.ToString("0.0") + " s, every block confirmed");
            k.ShowLayer(number + 1);
            Console.WriteLine("Keyboard reports layer " + (k.Layer - 1));
            return 0;
        }
    }
}
