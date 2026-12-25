using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Gk64Rgb;

/// Stands in for a keyboard: answers every command at once, unless a test wants something else.
public sealed class FakeKeyboard : IPort
{
    readonly BlockingCollection<byte[]> toApp = new BlockingCollection<byte[]>();
    public readonly List<byte[]> Written = new List<byte[]>();
    public uint Model = Layout.ModelId;
    /// Called for each command before it is answered. Return false to leave it unanswered.
    public Func<byte[], bool> OnWrite = r => true;
    /// Commands that arrived while an answer was still owed. A real keyboard drops these.
    public int Overlaps;
    public int Owed;

    public void Write(byte[] report)
    {
        lock (Written) { Written.Add(report); if (Owed > 0) Overlaps++; }
        if (OnWrite(report)) Answer(report);
    }

    public void Answer(byte[] report)
    {
        byte[] r = new byte[Protocol.ReportSize];
        r[1] = report[1]; r[2] = report[2];
        if (report[1] == Protocol.OpInfo && report[2] == Protocol.InfoModel) BitConverter.GetBytes(Model).CopyTo(r, 9);
        if (report[1] == Protocol.OpResetLayer) r[2] = 0;
        if (report[1] == Protocol.OpStoreLighting) r[2] = 1;
        if (report[1] == Protocol.OpLiveEffect) Array.Copy(report, 9, r, 9, 8);
        try { toApp.Add(r); } catch (InvalidOperationException) { } // closed in the meantime
    }

    public byte[] Read()
    {
        try { return toApp.Take(); }
        catch (InvalidOperationException) { throw new IOException("closed"); }
    }

    public void Dispose() { toApp.CompleteAdding(); }

    /// The color blocks written since position from, as the first light of each; "show" for the command that shows them.
    public string Blocks(int from)
    {
        List<string> all = new List<string>();
        lock (Written)
            for (int i = from; i < Written.Count; i++)
                if (Written[i][1] == Protocol.OpLiveLight) all.Add(Written[i][2] == 2 ? "show" : ((Written[i][3] | Written[i][4] << 8) / 4).ToString());
        return string.Join(" ", all);
    }
}
