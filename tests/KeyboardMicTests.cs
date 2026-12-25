using System;
using System.Linq;
using Gk64Rgb;

public static class KeyboardMicTests
{
    static bool Refused(int brightness, int sensitivity)
    {
        try { Protocol.MicEffect(brightness, sensitivity); return false; }
        catch (ArgumentOutOfRangeException) { return true; }
    }

    public static void MessageSelectsTheEffectWithBrightnessAndSensitivity()
    {
        byte[] r = Protocol.MicEffect(20, 4);
        Check.Equal("17 01", r[1].ToString("X2") + " " + r[2].ToString("X2"));
        Check.Equal((byte)0x0E, r[9], "effect"); Check.Equal((byte)20, r[11], "brightness"); Check.Equal((byte)4, r[12], "sensitivity");
        Check.Equal((byte)(1 | 4 | 8), r[17], "only these three are changed");
        Check.True(Protocol.IsValid(r), "checksum");
    }

    public static void ValuesTheFirmwareCannotHandleAreRefused()
    {
        // The sixth sensitivity step is a zero the keyboard would divide by.
        Check.True(Refused(10, 5) && Refused(10, -1) && Refused(21, 2) && Refused(-1, 2), "out of range");
        Check.True(!Refused(0, 0) && !Refused(20, 4), "in range");
    }

    public static void GoingBackSelectsStreamedColoursOnly()
    {
        byte[] r = Protocol.StreamedEffect();
        Check.Equal((byte)0xF0, r[9]); Check.Equal((byte)1, r[17], "nothing else is changed");
        Check.True(Protocol.IsValid(r), "checksum");
    }

    public static void SliderHasFiveStepsAndStaysInRange()
    {
        Profile p = new Profile { Effect = EffectKind.Solid };
        p.SwitchEffect(EffectKind.KeyboardMic);
        Check.Equal(2, p.MicSensitivity, "the keyboard's own default");
        for (int v = 1; v <= 100; v++) { p.Speed = v; Check.True(p.MicSensitivity >= 0 && p.MicSensitivity <= 4, "speed " + v); }
        for (int step = 0; step < 5; step++) { p.MicSensitivity = step; Check.Equal(step, p.MicSensitivity); Check.True(p.Speed >= 1 && p.Speed <= 100, "storable"); }
    }

    public static void PictureShowsTheKeyboardsOwnColoursByColumn()
    {
        Rgb[] f = Effects.Render(new Profile { Effect = EffectKind.KeyboardMic }, 0, new Press[0]);
        Rgb left = f[Layout.ById("Esc").Led], right = f[Layout.ById("Backspace").Led];
        Check.Equal("#FE0000", Colour.ToHex(left)); Check.True(right.B > right.R && right.B > right.G, "blue end: " + Colour.ToHex(right));
        Check.Equal(Colour.ToHex(f[Layout.ById("1").Led]), Colour.ToHex(f[Layout.ById("Q").Led]), "same column");
        Check.True(!Effects.UsesColour(EffectKind.KeyboardMic) && !Effects.UsesSound(EffectKind.KeyboardMic), "own colors, no PC sound");
    }
}
