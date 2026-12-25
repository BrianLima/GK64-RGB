using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Gk64Rgb
{
    public static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "GK64-RGB";
        static string Command { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"; } }

        public static bool Enabled
        {
            get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && (k.GetValue(Name) as string) == Command; }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue(Name, Command); else k.DeleteValue(Name, false);
            }
        }
    }

    public static class Program
    {
        static AppSettings settings;
        static MainWindow window;
        static Forms.NotifyIcon tray;

        [STAThread]
        public static void Main(string[] args)
        {
            bool first;
            using (Mutex mutex = new Mutex(true, "GK64-RGB-running", out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "GK64-RGB-show"))
            {
                if (!first) { show.Set(); return; } // already running: bring that window forward instead
                string path = AppSettings.DefaultPath;
                settings = AppSettings.Load(path);
                Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using (Engine engine = new Engine(settings.Current, settings.LightingOn, settings.ExitLayer))
                {
                    window = new MainWindow(settings, path, engine);
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) window.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                        tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize), Text = "GK64 RGB", Visible = true };
                    tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowWindow(); };
                    BuildMenu();
                    window.ProfilesChanged += BuildMenu;
                    window.ModeChanged += delegate { tray.Text = "GK64 RGB - " + window.ModeText; };
                    window.HiddenToTray += delegate
                    {
                        if (settings.TrayTipShown) return;
                        settings.TrayTipShown = true; window.SaveNow();
                        tray.ShowBalloonTip(5000, "GK64 RGB is still running", "Your lighting stays on. To stop it, right-click this icon and choose Exit.", Forms.ToolTipIcon.Info);
                    };
                    window.Closed += delegate { app.Shutdown(); };
                    app.SessionEnding += (s, e) =>
                    {
                        if (engine.Saving) { e.Cancel = true; return; } // stopping halfway would leave a layer incomplete
                        window.Exiting = true; window.SaveNow(); engine.Dispose();
                    };
                    ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(new Action(ShowWindow)); }, null, -1, false);

                    new WindowInteropHelper(window).EnsureHandle(); // key presses reach the ripple effect even while hidden
                    engine.Start();
                    if (Array.IndexOf(args, "--tray") < 0) window.Show();
                    try { app.Run(); }
                    finally { window.SaveNow(); tray.Visible = false; tray.Dispose(); }
                }
                GC.KeepAlive(mutex);
            }
        }

        static void ShowWindow()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        static void BuildMenu()
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open", null, delegate { ShowWindow(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            for (int i = 0; i < settings.Profiles.Count; i++)
            {
                int index = i;
                Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(settings.Profiles[i].Name.Replace("&", "&&"), null, delegate { window.SelectProfile(index); });
                item.Checked = i == settings.Active;
                menu.Items.Add(item);
            }
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Turn live lighting on or off", null, delegate { window.ToggleLighting(); });
            menu.Items.Add("Exit", null, delegate { window.Exiting = true; window.Close(); });
            tray.ContextMenuStrip = menu;
        }
    }
}
