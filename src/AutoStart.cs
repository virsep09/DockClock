using System;
using System.IO;
using Microsoft.Win32;

namespace DockClock
{
    internal static class AutoStart
    {
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string Name = "FlydigiDockClock";

        public static bool StartupRequested(string executable)
        {
            string ini = Path.Combine(Path.GetDirectoryName(executable), "DockClock.ini");
            try
            {
                if (!File.Exists(ini)) return true;
                foreach (string line in File.ReadAllLines(ini))
                    if (line.Trim().Equals("autostart=0", StringComparison.OrdinalIgnoreCase)) return false;
            }
            catch { }
            return true;
        }

        public static bool IsEnabled(string executable, out string status)
        {
            string value = null;
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunPath))
                if (run != null) value = run.GetValue(Name) as string;

            if (string.IsNullOrEmpty(value))
            {
                status = "未启用";
                return false;
            }

            string expected = Command(executable);
            if (!string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            {
                status = "指向其他位置，重新勾选以修复";
                return false;
            }

            using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedPath))
            {
                byte[] state = approved == null ? null : approved.GetValue(Name) as byte[];
                if (state != null && state.Length > 0 && (state[0] == 3 || state[0] == 7))
                {
                    status = "被 Windows 禁用";
                    return false;
                }
            }
            status = "已配置登录启动 · 下次登录验证";
            return true;
        }

        public static bool TrySet(bool enabled, string executable, out string error)
        {
            error = null;
            try
            {
                if (enabled)
                {
                    if (!File.Exists(executable)) throw new FileNotFoundException("找不到程序", executable);
                    using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunPath))
                    {
                        if (run == null) throw new InvalidOperationException("无法打开登录启动项");
                        run.SetValue(Name, Command(executable), RegistryValueKind.String);
                    }
                    using (RegistryKey approved = Registry.CurrentUser.CreateSubKey(ApprovedPath))
                    {
                        if (approved == null) throw new InvalidOperationException("无法打开 Windows 启动状态");
                        byte[] state = approved.GetValue(Name) as byte[];
                        if (state != null && state.Length > 0 && (state[0] == 3 || state[0] == 7))
                        {
                            state[0] = 2;
                            approved.SetValue(Name, state, RegistryValueKind.Binary);
                        }
                    }
                }
                else
                {
                    using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunPath, true))
                        if (run != null) run.DeleteValue(Name, false);
                }

                string status;
                bool actual = IsEnabled(executable, out status);
                if (actual != enabled)
                {
                    error = "设置后核验失败：" + status;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        static string Command(string executable)
        {
            return "\"" + Path.GetFullPath(executable) + "\" --tray";
        }
    }
}
