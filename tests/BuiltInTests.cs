using System;
using System.Collections.Generic;
using System.Linq;
using Gk64Rgb;

public static class BuiltInTests
{
    static bool Refused(byte effect, int brightness)
    {
        try { Protocol.BuiltInEffect(effect, brightness); return false; }
        catch (ArgumentOutOfRangeException) { return true; }
    }

    public static void MessageChangesOnlyEffectAndBrightness()
    {
        byte[] r = Protocol.BuiltInEffect(8, 20);
        Check.Equal((byte)8, r[9]); Check.Equal((byte)20, r[11]); Check.Equal((byte)0, r[12]); Check.Equal((byte)(1 | 4), r[17], "speed is left alone");
        Check.True(Protocol.IsValid(r), "checksum");
    }

    public static void OnlyKnownEffectsAndBrightnessAreAccepted()
    {
        Check.True(Refused(0, 10) && Refused(1, 10) && Refused(0xF1, 10) && Refused(8, 21) && Refused(8, -1), "refused");
        Check.True(!Refused(5, 0) && !Refused(7, 20) && !Refused(8, 10), "accepted");
    }

    public static void EachBuiltInEffectHasItsKeyboardNumber()
    {
        Check.Equal("14 7 8 5", string.Join(" ", new[] { EffectKind.KeyboardMic, EffectKind.BuiltInSingleKey, EffectKind.BuiltInAurora, EffectKind.BuiltInRipple }.Select(Effects.BuiltIn)));
        Check.Equal(4, Enum.GetValues(typeof(EffectKind)).Cast<EffectKind>().Count(e => Effects.BuiltIn(e) != 0), "no others");
    }

    public static void BuiltInEffectsHaveNoColoursOrSpeedToSetAndNoPicture()
    {
        foreach (EffectKind e in new[] { EffectKind.BuiltInSingleKey, EffectKind.BuiltInAurora, EffectKind.BuiltInRipple })
        {
            Check.True(!Effects.UsesColour(e) && !Effects.UsesSpeed(e) && !Effects.UsesKeyPresses(e), e.ToString());
            Check.True(Effects.Render(new Profile { Effect = e }, 0.3, new Press[0]).All(c => Colour.ToHex(c) == "#000000"), e + " picture");
        }
    }

    public static void GuideListsEveryShortcutOnce()
    {
        List<string> keys = KeyboardGuide.Groups.SelectMany(g => g.Shortcuts).Select(s => s.Keys).ToList();
        foreach (string k in "Q,W,E,R,],\\,Backspace,P,[,;,',Esc,U,I,O,J,K,L,Left Win".Split(',').Concat(new[] { ",", "." }))
            Check.Equal(1, keys.Count(x => x == "Fn + " + k), "Fn + " + k);
        Check.Equal(keys.Count, keys.Distinct().Count(), "no duplicates");
        Check.True(KeyboardGuide.Groups.All(g => g.Title != null && g.Shortcuts.All(s => !string.IsNullOrEmpty(s.Does))), "all explained");
    }
}
