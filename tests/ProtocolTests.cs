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
        Check.Equal((byte)56, f[0][6], "full chunk length");
        Check.Equal((byte)24, f[9][6], "last chunk length");
        Check.Equal(504, f[9][3] | f[9][4] << 8, "last chunk offset");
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
        Check.Equal(7 * 56, f[0][3] | f[0][4] << 8, "offset");
        Check.Equal((byte)2, f[1][2], "commit");
    }

    public static void EverythingIsSentWithoutAPreviousFrame()
    {
        Check.Equal(11, Protocol.ChangedFrame(new Rgb[132], null).Count);
    }
}
