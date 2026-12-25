using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Gk64Rgb;

public static class KeyboardTests
{
    static Rgb[] Lit(params string[] keys) { Rgb[] f = new Rgb[Protocol.LedCount]; foreach (string k in keys) f[Layout.ById(k).Led] = new Rgb(255, 0, 0); return f; }

    public static void ALateReplyIsNotTakenForTheNextCommand()
    {
        FakeKeyboard fake = new FakeKeyboard();
        using (Keyboard k = new Keyboard(fake))
        {
            k.EnterLive();
            byte[] slow = null;
            // The first color block is answered only after it was sent again, and then both copies are.
            fake.OnWrite = r =>
            {
                if (r[1] != Protocol.OpLiveLight || r[2] != 1) return true;
                if (slow == null) { slow = r; return false; }
                if (fake.Owed == 0 && r.SequenceEqual(slow))
                {
                    fake.Owed = 1;
                    new Thread(() => { Thread.Sleep(30); fake.Owed = 0; fake.Answer(r); }).Start();
                }
                return true;
            };
            k.Show(Lit("Esc", "Backspace", "Tab", "A", "LShift", "Up", "Right"));
            Check.Equal(0, fake.Overlaps, "commands sent while an answer was still on its way");
        }
    }

    static Rgb[] White() { Rgb[] f = new Rgb[Protocol.LedCount]; foreach (Key k in Layout.Keys) f[k.Led] = new Rgb(255, 255, 255); return f; }
    static bool[] Only(params string[] keys) { bool[] f = new bool[Protocol.LedCount]; foreach (string k in keys) f[Layout.ById(k).Led] = true; return f; }

    public static void PressedKeysAreSentAndShownBeforeTheRest()
    {
        FakeKeyboard fake = new FakeKeyboard();
        using (Keyboard k = new Keyboard(fake))
        {
            k.EnterLive();
            int from = fake.Written.Count;
            k.Show(White(), Only("Space"));
            string[] sent = fake.Blocks(from).Split(' ');
            Check.Equal(Layout.ById("Space").Led + " show", sent[0] + " " + sent[1]);
            Check.Equal("show", sent.Last()); Check.True(sent.Length <= 10, string.Join(" ", sent));
            from = fake.Written.Count;
            k.Show(White());
            Check.Equal("", fake.Blocks(from), "everything had arrived");
        }
    }

    public static void ANewPressInterruptsTheRestWhichThenContinues()
    {
        FakeKeyboard fake = new FakeKeyboard();
        using (Keyboard k = new Keyboard(fake))
        {
            k.EnterLive();
            int from = fake.Written.Count;
            k.Show(White(), null, () => fake.Written.Count - from >= 3);
            Check.Equal("22 36 50", fake.Blocks(from), "stopped at once");
            from = fake.Written.Count;
            k.Show(White());
            Check.Equal("66 88 102 116 show", fake.Blocks(from), "the rest");
        }
    }

    public static void WhatWasSentBeforeAnInterruptionIsShownEvenIfNothingElseChanges()
    {
        FakeKeyboard fake = new FakeKeyboard();
        using (Keyboard k = new Keyboard(fake))
        {
            k.EnterLive();
            int from = fake.Written.Count;
            k.Show(Lit("Esc", "Right"), null, () => fake.Written.Count > from);
            k.Show(Lit("Esc"));
            Check.Equal("22 show", fake.Blocks(from));
        }
    }

    public static void ConstantInterruptionsStillReachEveryKey()
    {
        FakeKeyboard fake = new FakeKeyboard();
        using (Keyboard k = new Keyboard(fake))
        {
            k.EnterLive();
            int from = fake.Written.Count;
            for (int i = 0; i < 40; i++)
            {
                int start = fake.Written.Count;
                Rgb[] f = White(); foreach (Key key in Layout.Keys) f[key.Led].G = (byte)i; // a background that always moves
                // Every picture also has an urgent key, always the same one.
                k.Show(f, Only("Esc"), () => fake.Written.Count - start >= 4);
            }
            string[] sent = fake.Blocks(from).Split(' ');
            foreach (Key key in Layout.Keys) Check.True(sent.Any(s => s != "show" && key.Led >= int.Parse(s) && key.Led < int.Parse(s) + 14), key.Id + " never updated");
        }
    }

    public static void UnpluggingNeverEscapesFromDispose()
    {
        foreach (Exception e in new Exception[] { new IOException(), new OperationCanceledException(), new ObjectDisposedException("port"), new UnauthorizedAccessException() })
        {
            Exception each = e;
            FakeKeyboard fake = new FakeKeyboard();
            Keyboard k = new Keyboard(fake);
            k.EnterLive();
            fake.OnWrite = r => { throw each; };
            try { k.Dispose(); } catch (Exception x) { Check.True(false, x.GetType().Name + " came out of Dispose"); }
        }
    }
}

public static class EngineTests
{
    static string Save(Func<byte[], bool> onWrite, bool on = true)
    {
        FakeKeyboard fake = new FakeKeyboard();
        string result = null;
        using (ManualResetEvent done = new ManualResetEvent(false))
        using (Engine e = new Engine(new Profile { Effect = EffectKind.Solid }, on, 1, true, () => new Keyboard(fake)))
        {
            bool saving = false;
            fake.OnWrite = r => !saving || onWrite(r);
            e.Start();
            Thread.Sleep(150);
            saving = true;
            e.SaveToLayer(2, new Profile { Effect = EffectKind.Solid }, delegate { }, (error, touched) => { result = (error == null ? "saved" : "failed") + (touched ? ", layer changed" : ", layer untouched"); done.Set(); });
            Check.True(done.WaitOne(8000), "the save never finished");
        }
        return result;
    }

    public static void ASaveThatFailsBeforeErasingLeavesTheLayerAsItWas()
    {
        Check.Equal("failed, layer untouched", Save(r => r[1] == Protocol.OpResetLayer || r[1] == Protocol.OpStoreLighting));
    }
    public static void ASaveThatFailsAfterErasingSaysTheLayerChanged()
    {
        Check.Equal("failed, layer changed", Save(r => r[1] != Protocol.OpStoreLighting));
    }
    public static void ACompleteSaveCountsEvenIfTheLayerCannotBeShown()
    {
        bool stored = false;
        Check.Equal("saved, layer changed", Save(r => { if (r[1] == Protocol.OpStoreLighting) stored = true; return !(stored && r[1] == Protocol.OpSetLayer); }, false));
    }

    static string Connect(params object[] models) // a number is a keyboard of that model, anything else fails to open
    {
        uint other;
        List<FakeKeyboard> closed = new List<FakeKeyboard>();
        try
        {
            using (Keyboard k = Keyboard.FirstOf(models, m => { if (!(m is uint)) throw new IOException("busy"); return new Keyboard(new FakeKeyboard { Model = (uint)m }); }, out other))
                return k == null ? "unsupported " + other : "found";
        }
        catch (IOException e) { return e.Message; }
    }
    public static void TheRightKeyboardIsFoundAmongSeveral()
    {
        Check.Equal("found", Connect(1u, Layout.ModelId));
        Check.Equal("found", Connect("cannot be opened", 1u, Layout.ModelId));
        Check.Equal("unsupported 1", Connect(1u));
        Check.Equal("busy", Connect("cannot be opened", 1u), "the one that could not be opened may be the right one");
        Check.Equal("unsupported 0", Connect());
    }

    public static void ThePreviewNeverShowsAnUnfinishedPicture()
    {
        using (Engine e = new Engine(new Profile { Effect = EffectKind.Controller, BehindButtons = EffectKind.Solid, Speed = 100, Color = "#FFFFFF" }, true, 1, false))
        {
            e.Start(); Thread.Sleep(300);
            int led = Layout.ById("G").Led; long dark = 0;
            DateTime end = DateTime.UtcNow.AddSeconds(1);
            while (DateTime.UtcNow < end) if (e.CurrentFrame[led].R == 0) dark++;
            Check.Equal(0L, dark, "looks that caught a dark picture");
        }
    }
}
