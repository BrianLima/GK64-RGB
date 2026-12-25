using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Gk64Rgb
{
    /// What a keyboard is connected through: 65-byte reports both ways. Read blocks, and throws once the connection is gone.
    public interface IPort : IDisposable { void Write(byte[] report); byte[] Read(); }

    /// A connected keyboard. All exchanges are request/response; not thread-safe, so use from one thread.
    public sealed class Keyboard : IDisposable
    {
        readonly IPort port;
        readonly BlockingCollection<byte[]> replies = new BlockingCollection<byte[]>();
        volatile bool closed;
        readonly LayerWatch watch = new LayerWatch();

        public uint ModelId { get; private set; }
        public uint FirmwareId { get; private set; }
        public string FirmwareVersion { get; private set; }
        public bool Live { get; private set; }

        /// Layer the keyboard last reported being on (1 = standard, 2-4 = onboard layers 1-3, 5 = live), or 0 if not known yet.
        public int Layer { get { return layer; } }
        volatile int layer;

        /// Layer number the user switched to with the keyboard's own Fn shortcuts since live mode began, or 0.
        public int LayerChangedByUser { get { return watch.Left; } }

        /// True when the user went to the live layer with those shortcuts while the app was not lighting it.
        public bool LiveWanted { get { return watch.LiveWanted; } }

        public Keyboard(string path) : this(HidPort.Open(path)) { }
        public Keyboard(IPort port)
        {
            this.port = port;
            Thread reader = new Thread(ReadLoop);
            reader.IsBackground = true;
            reader.Start();
            try
            {
                Request(Protocol.Command(Protocol.OpInfo, Protocol.InfoBuffers));
                byte[] fw = Request(Protocol.Command(Protocol.OpInfo, Protocol.InfoFirmware));
                FirmwareId = BitConverter.ToUInt32(fw, 9);
                FirmwareVersion = fw[14] + "." + fw[13].ToString("X2");
                ModelId = BitConverter.ToUInt32(Request(Protocol.Command(Protocol.OpInfo, Protocol.InfoModel)), 9);
            }
            catch { Dispose(); throw; }
        }

        /// The first supported keyboard among several, since other models share the GK64's USB id. Null if there is none;
        /// other is then the model of one that is not supported, or 0.
        public static Keyboard FirstOf<T>(IEnumerable<T> all, Func<T, Keyboard> open, out uint other)
        {
            other = 0;
            Exception failed = null;
            foreach (T each in all)
            {
                Keyboard k;
                try { k = open(each); }
                catch (Exception e) { if (!IsLinkError(e)) throw; failed = e; continue; }
                if (k.ModelId == Layout.ModelId) return k;
                other = k.ModelId;
                k.Dispose();
            }
            if (failed != null) throw new IOException(failed.Message, failed);
            return null;
        }

        void ReadLoop()
        {
            try
            {
                while (!closed)
                {
                    byte[] r = port.Read();
                    if (r[1] == Protocol.OpSetLayer) layer = r[2];
                    if (waitingFor == r[1]) { waitingFor = -1; replies.Add(r); }
                    else if (r[1] == Protocol.OpSetLayer) watch.Reported(r[2], Live);
                }
            }
            catch { closed = true; }
        }
        volatile int waitingFor = -1;

        /// What talking to a keyboard throws when it is unplugged, which depends on what was going on at that moment.
        public static bool IsLinkError(Exception e) { return e is IOException || e is OperationCanceledException || e is ObjectDisposedException || e is UnauthorizedAccessException; }

        const int QuietMs = 100;

        byte[] Request(byte[] report, int timeout = 300)
        {
            if (closed) throw new IOException("Keyboard disconnected");
            byte[] reply;
            while (replies.TryTake(out reply)) { }
            // The keyboard drops commands that overlap with another one, so an unanswered command is worth repeating.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                waitingFor = report[1];
                port.Write(report);
                if (replies.TryTake(out reply, timeout)) { if (attempt > 0) AwaitQuiet(report[1]); return reply; }
                if (closed || (Live && watch.Left != 0)) break;
            }
            throw new IOException("Keyboard did not answer command " + report[1].ToString("X2"));
        }

        /// Replies do not say which command they answer. After a repeat a second one may still be on its way,
        /// and taking it for the next command's would put every later command out of step.
        void AwaitQuiet(byte op)
        {
            if (op == Protocol.OpSetLayer) return; // reports of layer switches look the same and must not be swallowed
            byte[] extra;
            do waitingFor = op; while (replies.TryTake(out extra, QuietMs));
            waitingFor = -1;
        }

        /// The keyboard sometimes ignores live mode right after waking up, so confirm that it accepts a colour and retry if not.
        public void EnterLive()
        {
            Live = true;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    Ping();
                    Request(Protocol.Command(Protocol.OpSetLayer, Protocol.LayerLive));
                    foreach (byte[] r in Protocol.Frame(new Rgb[Protocol.LedCount])) Request(r, 200);
                    shown = new Rgb[Protocol.LedCount];
                    unshown = false;
                    builtInShown = -1;
                    watch.Reset();
                    LiveAttempts = attempt;
                    return;
                }
                catch (IOException)
                {
                    if (closed || attempt == 8) throw;
                    Thread.Sleep(100);
                }
            }
        }

        /// How many tries the last EnterLive needed.
        public int LiveAttempts { get; private set; }

        /// Hands lighting back to the effects saved on the keyboard.
        public void LeaveLive()
        {
            if (!Live) return;
            Live = false;
            if (watch.Left != 0) return; // the user already picked a layer themselves
            Request(Protocol.Command(Protocol.OpPing, 0));
            Request(Protocol.Command(Protocol.OpSetLayer, (byte)ExitLayer));
        }

        /// Layer to return to: 1 = standard, 2-4 = onboard layers 1-3.
        public int ExitLayer = Protocol.LayerBase;

        public void Ping()
        {
            Request(Protocol.Command(Protocol.OpPing, 0));
            sincePing.Restart();
        }

        /// Keeps the link open while the keyboard runs its own lighting, so layer switches are still reported.
        public void Idle() { if (sincePing.ElapsedMilliseconds > 250) Ping(); }

        /// Live mode lapses after a couple of seconds without a ping, so call this continuously even when nothing changes.
        /// Urgent lights, if any, are sent and shown before the rest. As soon as newer says so the rest is left for the next call,
        /// because sending every key takes about 40 ms and something more important is waiting.
        public void Show(Rgb[] colours, bool[] urgent = null, Func<bool> newer = null)
        {
            if (builtInShown >= 0)
            {
                SetEffect(Protocol.StreamedEffect());
                shown = new Rgb[Protocol.LedCount]; // changing effect clears the lights
                unshown = false;
                builtInShown = -1;
            }
            int rest = next;
            if (urgent != null) Send(colours, Protocol.Blocks(colours, shown, urgent), null);
            next = rest; // urgent lights jump the queue without moving it
            Idle();
            Send(colours, Protocol.Blocks(colours, shown, null, next), newer);
        }

        void Send(Rgb[] colours, List<int> blocks, Func<bool> newer)
        {
            foreach (int start in blocks)
            {
                if (newer != null && newer()) return;
                Request(Protocol.Block(colours, start));
                Array.Copy(colours, start, shown, start, Protocol.BlockLights);
                unshown = true;
                next = (start + Protocol.BlockLights) % Protocol.LedCount;
            }
            if (!unshown) return;
            Request(Protocol.ShowBlocks());
            unshown = false;
        }

        /// Lets the keyboard run one of its own effects. Call continuously, like Show. Only the microphone effect has a sensitivity.
        public void ShowBuiltIn(byte effect, int brightness, int sensitivity)
        {
            Idle();
            bool mic = effect == Protocol.EffectMic;
            int wanted = effect << 16 | brightness << 8 | (mic ? sensitivity : 0);
            if (builtInShown == wanted) return;
            SetEffect(mic ? Protocol.MicEffect(brightness, sensitivity) : Protocol.BuiltInEffect(effect, brightness));
            builtInShown = wanted;
        }
        int builtInShown = -1;

        /// What the keyboard answered to the last change of effect: effect, mode, brightness, speed, colors.
        public byte[] LastEffect { get; private set; }

        void SetEffect(byte[] report)
        {
            byte[] reply = Request(report);
            LastEffect = new byte[8];
            Array.Copy(reply, 9, LastEffect, 0, 8);
            if (reply[9] != report[9]) throw new IOException("The keyboard did not switch lighting effect");
        }

        /// Permanently replaces the lighting of one onboard layer. The keyboard checks each block it stores and reports the result.
        public void SaveLighting(int layer, byte[] data, Action<double> progress)
        {
            Erased = false;
            byte[] reset = Protocol.ResetLighting(layer);
            List<byte[]> blocks = Protocol.StoreLighting(layer, data);
            LeaveLive();
            Ping();
            Erased = true; // without an answer it may have happened all the same
            byte result = Request(reset, 5000)[2];
            Erased = result == 0;
            if (result != 0) throw new IOException("The keyboard refused to clear the layer (code " + result.ToString("X2") + ")");
            for (int i = 0; i < blocks.Count; i++)
            {
                Idle();
                result = Request(blocks[i], 1000)[2];
                if (result != 1) throw new IOException("The keyboard could not store block " + (i + 1) + " of " + blocks.Count + " (code " + result.ToString("X2") + ")");
                progress((i + 1) / (double)blocks.Count);
            }
        }

        /// Whether the last SaveLighting got as far as erasing the layer.
        public bool Erased { get; private set; }

        /// Shows one of the keyboard's own layers.
        public void ShowLayer(int number) { Request(Protocol.Command(Protocol.OpSetLayer, (byte)number)); }

        readonly Stopwatch sincePing = Stopwatch.StartNew();
        Rgb[] shown;    // colors the keyboard has been sent
        bool unshown;   // some of them do not show yet
        int next;       // light after the last block sent, so that no part of the keyboard waits longer than the others

        public void Dispose()
        {
            if (!closed) { try { LeaveLive(); } catch (Exception e) { if (!IsLinkError(e)) throw; } }
            closed = true;
            port.Dispose();
        }
    }
}
