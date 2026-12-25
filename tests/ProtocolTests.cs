using System.Collections.Generic;
using System.Text;
using Gk64Rgb;

public static class ProtocolTests
{
    public static void CrcMatchesPublishedCcittFalseCheckValue()
    {
        Check.Equal((ushort)0x29B1, Protocol.Crc(Encoding.ASCII.GetBytes("123456789"), 0, 9));
    }

    public static void CommandPutsOpcodesAfterReportIdAndIsValid()
    {
        byte[] r = Protocol.Command(0x0B, 0x05);
        Check.Equal(65, r.Length);
        Check.Equal((byte)0, r[0]);
        Check.Equal((byte)0x0B, r[1]);
        Check.Equal((byte)0x05, r[2]);
        Check.True(Protocol.IsValid(r), "checksum should validate");
    }

    public static void CorruptedReportIsInvalid()
    {
        byte[] r = Protocol.Command(0x0B, 0x05);
        r[20] ^= 1;
        Check.True(!Protocol.IsValid(r), "corruption should be detected");
    }

    public static void FrameIsTenChunksThenCommit()
    {
        List<byte[]> f = Protocol.Frame(new Rgb[132]);
        Check.Equal(11, f.Count);
        Check.Equal((byte)2, f[10][2], "commit subcommand");
        for (int i = 0; i < 10; i++)
        {
            Check.Equal((byte)56, f[i][6], "chunk length");
            Check.True((f[i][3] | f[i][4] << 8) + 56 <= 132 * 4, "the keyboard refuses blocks that reach past its last light");
        }
        Check.Equal(132 * 4 - 56, f[9][3] | f[9][4] << 8, "last chunk offset");
        foreach (byte[] r in f) Check.True(Protocol.IsValid(r), "checksum");
    }

    public static void FramePlacesColourAtKeyLocation()
    {
        Rgb[] c = new Rgb[132];
        c[102] = new Rgb(10, 20, 30); // byte 408 = chunk 7, position 16
        byte[] r = Protocol.Frame(c)[7];
        Check.Equal((byte)10, r[9 + 16]);
        Check.Equal((byte)20, r[9 + 17]);
        Check.Equal((byte)30, r[9 + 18]);
    }
}

public static class ChangedFrameTests
{
    public static void NothingIsSentWhenNothingChanged()
    {
        Rgb[] c = new Rgb[132];
        Check.Equal(0, Protocol.ChangedFrame(c, new Rgb[132]).Count);
    }

    public static void OnlyTheChunkThatChangedIsSentPlusCommit()
    {
        Rgb[] c = new Rgb[132];
        c[102] = new Rgb(1, 0, 0);
        var f = Protocol.ChangedFrame(c, new Rgb[132]);
        Check.Equal(2, f.Count);
        Check.Equal(102 * 4, f[0][3] | f[0][4] << 8, "the block starts at the light that changed");
        Check.Equal((byte)1, f[0][9], "red");
        Check.Equal((byte)2, f[1][2], "commit");
    }

    static Rgb[] Lit(IEnumerable<Key> keys) { Rgb[] c = new Rgb[132]; foreach (Key k in keys) c[k.Led] = new Rgb(9, 9, 9); return c; }

    public static void AllKeysFitInSevenBlocks()
    {
        List<int> starts = Protocol.Blocks(Lit(Layout.Keys), new Rgb[132]);
        Check.Equal(7, starts.Count, string.Join(" ", starts));
        foreach (Key k in Layout.Keys) Check.True(starts.Exists(s => k.Led >= s && k.Led < s + 14), k.Id + " is left out");
    }
    public static void AThirdOfTheKeyboardNeedsOneBlockPerRow()
    {
        Check.Equal(5, Protocol.Blocks(Lit(Layout.Keys.FindAll(k => k.CentreX < 200)), new Rgb[132]).Count);
    }
    public static void OnlyTheAskedForLightsCountAndTheStartCanBeAnywhere()
    {
        Rgb[] all = Lit(Layout.Keys);
        bool[] only = new bool[132]; only[70] = true;
        Check.Equal("70", string.Join(" ", Protocol.Blocks(all, new Rgb[132], only)));
        List<int> later = Protocol.Blocks(all, new Rgb[132], null, 66);
        Check.Equal(66, later[0], "first block"); Check.Equal(7, later.Count, string.Join(" ", later));
    }

    public static void EverythingIsSentWithoutAPreviousFrame()
    {
        Check.Equal(11, Protocol.ChangedFrame(new Rgb[132], null).Count);
    }
}
