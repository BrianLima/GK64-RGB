using System;
using System.Collections.Generic;

namespace Gk64Rgb
{
    public struct Rgb
    {
        public byte R, G, B;
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
    }

    /// Builds the 65-byte HID reports the keyboard understands:
    /// [0] report id, [1] opcode, [2] sub-opcode, [3-5] offset, [6] length, [7-8] checksum, [9..] data.
    /// Only ResetLighting and StoreLighting change the keyboard's memory; everything else is live and temporary.
    public static class Protocol
    {
        public const int ReportSize = 65;
        public const int LedCount = 132;
        const int ChunkSize = 56;
        const byte LedAlpha = 127;

        public const byte OpInfo = 0x01, OpSetLayer = 0x0B, OpPing = 0x0C, OpLiveLight = 0x1A, OpLiveEffect = 0x17, OpResetLayer = 0x21, OpStoreLighting = 0x27;
        public const byte InfoFirmware = 0x01, InfoModel = 0x08, InfoBuffers = 0x09;
        public const byte LayerBase = 1, FirstOnboardLayer = 2, LastOnboardLayer = 4, LayerLive = 5;
        const byte LightingData = 6;

        /// CRC-16/CCITT-FALSE
        public static ushort Crc(byte[] data, int start, int count)
        {
            ushort crc = 0xFFFF;
            for (int i = start; i < start + count; i++)
            {
                crc ^= (ushort)(data[i] << 8);
                for (int b = 0; b < 8; b++)
                    crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
            return crc;
        }

        static void Seal(byte[] report)
        {
            ushort crc = Crc(report, 1, ReportSize - 1);
            report[7] = (byte)crc;
            report[8] = (byte)(crc >> 8);
        }

        public static byte[] Command(byte op, byte sub)
        {
            byte[] r = new byte[ReportSize];
            r[1] = op;
            r[2] = sub;
            Seal(r);
            return r;
        }

        /// Effects the live layer can run: colors streamed from here, or the keyboard's own microphone effect.
        public const byte EffectStreamed = 0xF0, EffectMic = 0x0E, EffectSingleKey = 7, EffectAurora = 8, EffectRipple = 5;
        public const int BuiltInBrightnessMax = 20, MicSensitivityMax = 4;

        /// Hands the live layer to the keyboard's microphone effect.
        public static byte[] MicEffect(int brightness, int sensitivity)
        {
            // Sensitivity picks from a list on the keyboard whose next entry is zero, and the keyboard divides by it.
            if (sensitivity < 0 || sensitivity > MicSensitivityMax) throw new ArgumentOutOfRangeException("sensitivity");
            return LiveEffect(EffectMic, 1 | 4 | 8, (byte)brightness, (byte)sensitivity);
        }

        /// Hands the live layer to another of the keyboard's own effects, leaving its speed and colors as they are.
        public static byte[] BuiltInEffect(byte effect, int brightness)
        {
            if (effect != EffectSingleKey && effect != EffectAurora && effect != EffectRipple) throw new ArgumentOutOfRangeException("effect");
            return LiveEffect(effect, 1 | 4, (byte)brightness, 0);
        }

        /// Hands the live layer back to colors streamed from here.
        public static byte[] StreamedEffect() { return LiveEffect(EffectStreamed, 1, 0, 0); }

        /// Data: effect, mode, brightness, speed or sensitivity, colors; then one bit for each of those to really change.
        static byte[] LiveEffect(byte effect, byte change, byte brightness, byte speed)
        {
            if (brightness > BuiltInBrightnessMax) throw new ArgumentOutOfRangeException("brightness"); // a negative one wraps above it
            byte[] r = new byte[ReportSize];
            r[1] = OpLiveEffect; r[2] = 1;
            r[9] = effect; r[11] = brightness; r[12] = speed; r[17] = change;
            Seal(r);
            return r;
        }

        /// Erases the lighting (data type 6) of one onboard layer. Keys and macros are separate types and stay as they are.
        public static byte[] ResetLighting(int layer)
        {
            CheckOnboard(layer);
            byte[] r = new byte[ReportSize];
            r[1] = OpResetLayer; r[2] = (byte)layer; r[3] = LightingData;
            Seal(r);
            return r;
        }

        /// Reports that store lighting data in an onboard layer, which must have been reset first.
        public static List<byte[]> StoreLighting(int layer, byte[] data)
        {
            CheckOnboard(layer);
            List<byte[]> reports = new List<byte[]>();
            for (int offset = 0; offset < data.Length; offset += ChunkSize) reports.Add(Chunk(OpStoreLighting, (byte)layer, data, offset));
            return reports;
        }

        static void CheckOnboard(int layer)
        {
            if (layer < FirstOnboardLayer || layer > LastOnboardLayer) throw new ArgumentOutOfRangeException("layer");
        }

        static byte[] Chunk(byte op, byte sub, byte[] data, int offset)
        {
            int length = Math.Min(ChunkSize, data.Length - offset);
            byte[] r = new byte[ReportSize];
            r[1] = op; r[2] = sub;
            r[3] = (byte)offset; r[4] = (byte)(offset >> 8); r[5] = (byte)(offset >> 16);
            r[6] = (byte)length;
            Buffer.BlockCopy(data, offset, r, 9, length);
            Seal(r);
            return r;
        }

        public static bool IsValid(byte[] report)
        {
            byte[] copy = (byte[])report.Clone();
            copy[7] = copy[8] = 0;
            return Crc(copy, 1, ReportSize - 1) == (report[7] | report[8] << 8);
        }

        public static List<byte[]> Frame(Rgb[] colours) { return ChangedFrame(colours, null); }

        /// Only the blocks that differ from the previous frame; empty when nothing changed.
        public static List<byte[]> ChangedFrame(Rgb[] colours, Rgb[] previous)
        {
            List<byte[]> reports = new List<byte[]>();
            foreach (int start in Blocks(colours, previous)) reports.Add(Block(colours, start));
            if (reports.Count > 0) reports.Add(ShowBlocks());
            return reports;
        }

        /// Lights in one block of colors.
        public const int BlockLights = ChunkSize / 4;

        /// The first light of each of the fewest blocks that cover every light that differs, looking only at the given lights if any,
        /// and starting the search at light from. The keyboard takes blocks from any light on, as long as they end within its lights.
        public static List<int> Blocks(Rgb[] colours, Rgb[] previous, bool[] only = null, int from = 0)
        {
            List<int> starts = new List<int>();
            bool[] covered = new bool[LedCount];
            for (int i = 0; i < LedCount; i++)
            {
                int led = (from + i) % LedCount;
                if (covered[led] || only != null && !only[led] || previous != null && Same(colours[led], previous[led])) continue;
                int start = Math.Min(led, LedCount - BlockLights);
                starts.Add(start);
                for (int j = start; j < start + BlockLights; j++) covered[j] = true;
            }
            return starts;
        }

        /// The colors of one block. They appear only with ShowBlocks.
        public static byte[] Block(Rgb[] colours, int start)
        {
            byte[] r = new byte[ReportSize];
            r[1] = OpLiveLight; r[2] = 1;
            r[3] = (byte)(start * 4); r[4] = (byte)(start * 4 >> 8);
            r[6] = ChunkSize;
            for (int i = 0; i < BlockLights; i++)
            {
                Rgb c = colours[start + i];
                r[9 + i * 4] = c.R; r[10 + i * 4] = c.G; r[11 + i * 4] = c.B; r[12 + i * 4] = LedAlpha;
            }
            Seal(r);
            return r;
        }
        public static byte[] ShowBlocks() { return Command(OpLiveLight, 2); }

        static bool Same(Rgb a, Rgb b) { return a.R == b.R && a.G == b.G && a.B == b.B; }
    }
}
