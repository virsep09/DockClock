using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DockClock
{
    internal static class Program
    {
        internal const string Title = "飞智底座时钟 DockClock";
        internal static EventWaitHandle ShowEvent;

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { CrashLog(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
                {
                    CrashLog(e.ExceptionObject as Exception);
                };

                bool startInTray = args.Length > 0 && args[0] == "--tray";
                if (startInTray && !AutoStart.StartupRequested(Application.ExecutablePath)) return;
                bool created;
                using (Mutex single = new Mutex(true, "FlydigiDockClock_Single", out created))
                {
                    if (!created)
                    {
                        if (!startInTray)
                        {
                            foreach (Process instance in Process.GetProcessesByName("DockClock"))
                            {
                                if (instance.Id != Process.GetCurrentProcess().Id)
                                    AllowSetForegroundWindow(instance.Id);
                                instance.Dispose();
                            }
                            try
                            {
                                using (EventWaitHandle existing = EventWaitHandle.OpenExisting("Local\\FlydigiDockClock_Show"))
                                    existing.Set();
                            }
                            catch (WaitHandleCannotBeOpenedException) { }
                        }
                        return;
                    }
                    using (ShowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\FlydigiDockClock_Show"))
                        Application.Run(new MainForm(startInTray));
                    ShowEvent = null;
                }
            }
            catch (Exception ex) { CrashLog(ex); }
        }

        static void CrashLog(Exception ex)
        {
            try
            {
                string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "DockClock.crash.log");
                System.IO.File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " +
                    (ex == null ? "?" : ex.ToString()) + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }
}
