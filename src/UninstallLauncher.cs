using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DockClock
{
    /// <summary>
    /// Small uninstall launcher installed outside the program folder. It gives Inno's
    /// uninstaller a writable TEMP directory (important on locked-down / low-integrity
    /// systems) and keeps itself outside the folder Inno removes.
    /// </summary>
    internal static class UninstallLauncher
    {
        const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        const string AppIdName = "{5C3E9A17-7B4D-4A62-9F31-8E2C5D7A1B04}_is1";
        const string AppExe = "DockClock.exe";
        const string AppTitle = "飞智底座时钟";

        [STAThread]
        static int Main(string[] args)
        {
            bool silent = Has(args, "/SILENT") || Has(args, "/VERYSILENT");
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string installDir = FindInstallDir();
                if (installDir == null || !File.Exists(Path.Combine(installDir, AppExe)))
                {
                    Fail("找不到飞智底座时钟的安装目录，卸载无法继续。\n\n请重新运行安装程序修复后再卸载。", silent);
                    return 1;
                }

                if (Has(args, "--check"))
                {
                    CheckEnvironment(installDir);
                    return 0;
                }

                if (!StopRunningApp(installDir, silent)) return 1;

                string uninstaller = Path.Combine(installDir, "unins000.exe");
                if (!File.Exists(uninstaller))
                {
                    string alternate = Path.Combine(installDir, @"uninstall\unins000.exe");
                    if (File.Exists(alternate)) uninstaller = alternate;
                }
                if (!File.Exists(uninstaller))
                {
                    Fail("找不到卸载引擎 unins000.exe。\n\n请重新运行安装程序修复后再卸载。", silent);
                    return 1;
                }

                string temp = PrepareTemp(installDir, silent);
                if (temp == null) return 1;

                int exitCode;
                string error;
                if (!RunUninstaller(uninstaller, installDir, temp, args, out exitCode, out error))
                {
                    Fail("无法启动卸载程序：" + error, silent);
                    return 1;
                }

                if (exitCode == 0)
                {
                    // Inno leaves the uninstaller folder's runtime files behind because
                    // the launcher lives there and is still running. Remove the whole
                    // install folder after this process exits.
                    ScheduleCleanup(installDir);
                }
                return exitCode;
            }
            catch (Exception ex)
            {
                Fail("卸载失败：" + ex.Message, silent);
                return 1;
            }
        }

        static string FindInstallDir()
        {
            string[] paths =
            {
                @"HKEY_CURRENT_USER\" + UninstallRoot + "\\" + AppIdName,
                @"HKEY_LOCAL_MACHINE\" + UninstallRoot + "\\" + AppIdName,
                @"HKEY_LOCAL_MACHINE\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\" + AppIdName
            };
            foreach (string path in paths)
            {
                try
                {
                    object value = Registry.GetValue(path, "InstallLocation", null);
                    string directory = value as string;
                    if (string.IsNullOrEmpty(directory)) continue;
                    directory = directory.Trim().TrimEnd('\\');
                    if (Directory.Exists(directory)) return directory;
                }
                catch { }
            }
            return null;
        }

        static void CheckEnvironment(string installDir)
        {
            StringBuilder report = new StringBuilder();
            report.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            report.AppendLine("install=" + installDir);
            report.AppendLine("app=" + File.Exists(Path.Combine(installDir, AppExe)));
            string uninstaller = Path.Combine(installDir, "unins000.exe");
            if (!File.Exists(uninstaller)) uninstaller = Path.Combine(installDir, @"uninstall\unins000.exe");
            report.AppendLine("uninstaller=" + uninstaller);
            report.AppendLine("uninstallerExists=" + File.Exists(uninstaller));
            report.AppendLine("temp=" + (PrepareTemp(installDir, true) ?? "<none>"));
            report.AppendLine("running=" + (Process.GetProcessesByName("DockClock").Length > 0));
            string text = report.ToString();
            try
            {
                File.WriteAllText(Path.Combine(installDir, "uninstall-check.txt"), text, new UTF8Encoding(false));
                return;
            }
            catch { }
            try
            {
                string directory = Path.Combine(LocalAppData, "DockClock");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "uninstall-check.txt"), text, new UTF8Encoding(false));
            }
            catch { }
        }

        static bool StopRunningApp(string installDir, bool silent)
        {
            List<Process> targets = new List<Process>();
            foreach (Process process in Process.GetProcessesByName("DockClock"))
            {
                bool ours = false;
                try
                {
                    ours = SamePath(Path.GetDirectoryName(process.MainModule.FileName), installDir);
                }
                catch { }
                if (ours) targets.Add(process);
                else process.Dispose();
            }
            if (targets.Count == 0) return true;

            if (!silent)
            {
                DialogResult answer = MessageBox.Show(
                    AppTitle + " 正在运行。\n\n是否立即关闭程序并继续卸载？",
                    "卸载" + AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    foreach (Process process in targets) process.Dispose();
                    return false;
                }
            }

            foreach (Process process in targets)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                    process.WaitForExit(4000);
                }
                catch { }
            }
            Thread.Sleep(500);
            bool running = false;
            foreach (Process process in targets)
            {
                try { if (!process.HasExited) running = true; }
                catch { }
                process.Dispose();
            }
            if (running)
            {
                Fail("程序仍在运行，无法继续卸载。\n\n请先在任务管理器中结束 DockClock.exe 后重试。", silent);
                return false;
            }
            return true;
        }

        static string PrepareTemp(string installDir, bool silent)
        {
            string local = Path.Combine(LocalAppData, "DockClock");
            string[] candidates =
            {
                // The install folder is guaranteed to be writable: the app is there.
                // Inno has no [UninstallDelete] rule for this runtime temp folder, so
                // the launcher can remove it after the uninstaller exits.
                Path.Combine(installDir, "UninstallTemp"),
                Path.Combine(local, "UninstallTemp"),
                Path.Combine(Path.GetTempPath(), "DockClockUninstall")
            };
            foreach (string candidate in candidates)
            {
                try
                {
                    Directory.CreateDirectory(candidate);
                    string probe = Path.Combine(candidate, ".write-test");
                    File.WriteAllText(probe, "x");
                    File.Delete(probe);
                    return candidate;
                }
                catch { }
            }
            Fail("无法创建卸载临时目录。\n\n请检查安装目录或 " + local + " 是否可写，或联系系统管理员。", silent);
            return null;
        }

        static bool RunUninstaller(string path, string installDir, string temp, string[] args,
            out int exitCode, out string error)
        {
            exitCode = -1;
            error = null;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(path);
                start.UseShellExecute = false;
                start.WorkingDirectory = installDir;
                start.Arguments = BuildArguments(args);
                start.EnvironmentVariables["TEMP"] = temp;
                start.EnvironmentVariables["TMP"] = temp;
                using (Process process = Process.Start(start))
                {
                    if (process == null)
                    {
                        error = "无法创建卸载进程。";
                        return false;
                    }
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        static void ScheduleCleanup(string installDir)
        {
            try
            {
                installDir = installDir.TrimEnd('\\');
                string launcher = Path.Combine(installDir, "DockClockUninstall.exe");
                if (!File.Exists(launcher)) return;
                string root = Path.GetPathRoot(installDir);
                if (string.IsNullOrEmpty(root) ||
                    string.Equals(installDir, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;

                string command = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                string local = Path.Combine(LocalAppData, "DockClock").TrimEnd('\\');
                if (!SamePath(local, installDir) &&
                    local.StartsWith(LocalAppData.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    command += " & rmdir /s /q \"" + local + "\"";
                }

                ProcessStartInfo start = new ProcessStartInfo("cmd.exe", command);
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.WindowStyle = ProcessWindowStyle.Hidden;
                start.WorkingDirectory = Environment.SystemDirectory;
                Process.Start(start);
            }
            catch { }
        }

        static string BuildArguments(string[] args)
        {
            StringBuilder text = new StringBuilder();
            foreach (string arg in args)
            {
                if (text.Length > 0) text.Append(' ');
                if (arg.IndexOf(' ') >= 0)
                {
                    text.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
                }
                else text.Append(arg);
            }
            return text.ToString();
        }

        static bool Has(string[] args, string flag)
        {
            foreach (string arg in args)
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool SamePath(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            return string.Equals(left.TrimEnd('\\'), right.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static string LocalAppData
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        }

        static void Fail(string message, bool silent)
        {
            TryLog("ERROR " + message);
            if (!silent)
                MessageBox.Show(message, "卸载" + AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        static void TryLog(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message.Replace("\n", " ") + Environment.NewLine;
            string[] candidates =
            {
                Path.Combine(LocalAppData, "DockClock"),
                AppDomain.CurrentDomain.BaseDirectory
            };
            foreach (string directory in candidates)
            {
                try
                {
                    Directory.CreateDirectory(directory);
                    File.AppendAllText(Path.Combine(directory, "DockClockUninstall.log"), line);
                    return;
                }
                catch { }
            }
        }
    }
}
