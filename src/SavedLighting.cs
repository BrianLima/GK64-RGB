using System;
using System.Collections.Generic;

namespace Gk64Rgb
{
    /// Turns a profile into the lighting data one of the keyboard's own layers holds: a loop of full-color frames.
    public static class SavedLighting
    {
        /// How long the keyboard shows a frame with a hold of 1, at its default speed setting.
        public const double FrameSeconds = 0.1;
        /// A layer has 128 KB for lighting, enough for 245 frames.
        public const int MaxFrames = 240;
        const int EffectSlots = 32, HeaderSize = EffectSlots * 16, FrameSize = Protocol.LedCount * 4;
        const int RandomLoop = 120, Blend = 10;

        /// Sound needs the PC, and the keyboard's own key-press lighting works differently.
        public static bool CanSave(EffectKind e) { return !Effects.UsesSound(e) && !Effects.UsesKeyPresses(e) && Effects.BuiltIn(e) == 0 && e != EffectKind.Controller; }

        /// Explains to the user why an effect cannot be saved, or null when it can.
        public static string WhyNot(EffectKind e)
        {
            if (CanSave(e)) return null;
            if (Effects.BuiltIn(e) != 0) return Mode.EffectNames[(int)e] + " can't be saved to a layer, but it is already built into the Standard layer: press Fn + \\ there until it appears.";
            return Mode.EffectNames[(int)e] + " can't be saved to the keyboard, because following " + (e == EffectKind.Controller ? "your controller" : Effects.UsesSound(e) ? "the sound on your PC" : "your key presses") + " needs this app running.";
        }

        /// hold is how many frame times each frame stays on, above 1 only for loops too long to store otherwise.
        public static List<Rgb[]> Frames(Profile p, out int hold)
        {
            if (!CanSave(p.Effect)) throw new ArgumentException("This effect cannot be saved to the keyboard");
            hold = 1;
            List<Rgb[]> frames = new List<Rgb[]>();
            Press[] none = new Press[0];
            double cycles = Effects.CyclesPerSecond(p.Speed) * FrameSeconds; // per frame
            if (!Effects.UsesSpeed(p.Effect)) frames.Add(Effects.Render(p, 0, none));
            else if (p.Effect == EffectKind.Twinkle || p.Effect == EffectKind.Rain || p.Effect == EffectKind.Fire)
            {
                // These never repeat by themselves, so the end is blended into what came just before the start.
                for (int i = 0; i < RandomLoop; i++)
                {
                    Rgb[] frame = Effects.Render(p, i * cycles, none);
                    int into = i - (RandomLoop - Blend) + 1;
                    if (into > 0)
                    {
                        Rgb[] before = Effects.Render(p, (i - RandomLoop) * cycles, none);
                        for (int led = 0; led < frame.Length; led++) frame[led] = Colour.Mix(frame[led], before[led], into / (double)Blend);
                    }
                    frames.Add(frame);
                }
            }
            else
            {
                double period = p.Effect == EffectKind.Cycle ? 4 : 1, length = period / cycles;
                hold = Math.Max(1, (int)Math.Ceiling(length / MaxFrames));
                int count = (int)Math.Round(length / hold);
                for (int i = 0; i < count; i++) frames.Add(Effects.Render(p, period * i / count, none));
            }
            return frames;
        }

        /// Layout: 32 slots of (frames offset, frame count, 0, 0), unused ones all FF; then each frame as type 0, hold, size, RGBA per light.
        public static byte[] Build(IList<Rgb[]> frames, int hold)
        {
            byte[] data = new byte[HeaderSize + frames.Count * (4 + FrameSize)];
            for (int i = 16; i < HeaderSize; i++) data[i] = 0xFF;
            BitConverter.GetBytes(HeaderSize).CopyTo(data, 0);
            BitConverter.GetBytes(frames.Count).CopyTo(data, 4);
            int at = HeaderSize;
            foreach (Rgb[] frame in frames)
            {
                data[at + 1] = (byte)hold;
                BitConverter.GetBytes((ushort)FrameSize).CopyTo(data, at + 2);
                at += 4;
                foreach (Rgb c in frame) { data[at++] = c.R; data[at++] = c.G; data[at++] = c.B; data[at++] = 255; }
            }
            return data;
        }
    }
}
