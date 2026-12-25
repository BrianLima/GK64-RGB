using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Gk64Rgb
{
    /// Short waits that end on time. Windows rounds Thread.Sleep up to 15 ms steps, which is too coarse for controllers.
    /// Use each one from a single thread.
    public sealed class Pause : IDisposable
    {
        sealed class Timer : WaitHandle { public Timer(IntPtr h) { SafeWaitHandle = new SafeWaitHandle(h, true); } }
        readonly Timer timer;

        public Pause()
        {
            IntPtr h = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x100002); // high resolution; may be set and waited for
            if (h != IntPtr.Zero) timer = new Timer(h); // null before Windows 10 1803
        }

        public void Wait(int ms)
        {
            long due = -10000L * ms; // negative: from now, in steps of 100 ns
            if (timer == null || !SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) Thread.Sleep(ms);
            else timer.WaitOne();
        }

        public void Dispose() { if (timer != null) timer.Dispose(); }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWaitableTimerExW")] static extern IntPtr CreateWaitableTimerEx(IntPtr security, string name, int flags, int access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(SafeWaitHandle h, ref long due, int period, IntPtr done, IntPtr argument, bool wake);
    }
}
