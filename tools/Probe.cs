using System;
using System.Text;

namespace DockClock
{
    internal static class Probe
    {
        static string Hex(byte[] d, int max)
        {
            if (d == null) return "<无应答>";
            StringBuilder sb = new StringBuilder();
            int n = Math.Min(d.Length, max);
            for (int i = 0; i < n; i++) sb.Append(d[i].ToString("X2")).Append(' ');
            if (d.Length > max) sb.Append("...");
            return sb.ToString();
        }

        static int Main(string[] args)
        {
            try
            {
                return Run(args);
            }
            catch (Exception ex)
            {
                Console.WriteLine("异常: " + ex.GetType().FullName);
                Console.WriteLine("消息: " + ex.Message);
                Console.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        static int Run(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            if (args.Length > 0 && args[0] == "--regtest")
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (k == null) { Console.WriteLine("Run key open failed"); return 3; }
                        k.SetValue("FlydigiDockClockProbe", "\"x\" --tray");
                        Console.WriteLine("registry write OK");
                        k.DeleteValue("FlydigiDockClockProbe", false);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("registry write FAIL: " + ex.GetType().Name + " " + ex.Message);
                    return 4;
                }
                return 0;
            }

            if (args.Length > 0 && args[0] == "--list")
            {
                Console.WriteLine("本机 HID 设备：");
                HidDock.VisitHid(delegate (string devPath)
                {
                    Console.WriteLine("  " + devPath);
                });
                return 0;
            }

            string path = HidDock.FindPath();
            if (path == null)
            {
                Console.WriteLine("未找到 Flydigi CD2 底座 (VID 37D7 / PID 6001)。请确认 USB 已连接。");
                return 2;
            }
            Console.WriteLine("设备路径: " + path);

            using (HidDock d = new HidDock(path))
            {
                Console.WriteLine(string.Format("HID caps: usagePage=0x{0:X4} usage=0x{1:X4} in={2} out={3}",
                    d.UsagePage, d.Usage, d.InLength, d.OutLength));
                Console.WriteLine("发送心跳: " + d.SendPacket(HidDock.CmdHeartbeat, new byte[0]));
                DockReply any = d.TakeAny(1500);
                Console.WriteLine("任意应答: " + (any == null ? "<无>" : ("cmd=" + any.Cmd + " " + Hex(any.Data, 20))));
                Console.WriteLine("写错误=" + d.LastWriteError + "  读错误=" + d.LastReadError + "×" + d.ReadErrors);

                lock (d.RawReports)
                {
                    if (d.RawReports.Count > 0)
                    {
                        Console.WriteLine("原始收包 " + d.RawReports.Count + " 条：");
                        foreach (byte[] raw in d.RawReports) Console.WriteLine("  " + Hex(raw, 24));
                    }
                    else
                    {
                        Console.WriteLine("原始收包：无（设备没有回传任何字节）");
                    }
                }

                byte[] hb = d.Query(HidDock.CmdHeartbeat, 800);
                Console.WriteLine("心跳(1)   : " + Hex(hb, 24));

                byte[] uid = d.Query(HidDock.CmdUid, 800);
                Console.WriteLine("UID(4)    : " + Hex(uid, 24));

                byte[] cfg = d.Query(HidDock.CmdReadLed, 800);
                Console.WriteLine("灯效配置(20): " + Hex(cfg, 24));
                if (cfg != null && cfg.Length >= 9)
                {
                    Console.WriteLine("   mode=" + cfg[4] + "  brightness=" + cfg[5] + "  period=" + cfg[6] +
                                      "  direction=" + cfg[7] + "  useColorCount=" + cfg[8]);
                }

                if (args.Length > 0 && args[0] == "--upload-test")
                {
                    byte[] frame = Wedge.BuildFrame(DateTime.Now.Hour, DateTime.Now.Minute);
                    byte[] blob = new byte[6 + Wedge.BytesPerFrame];
                    blob[0] = 1;
                    blob[1] = 1;
                    blob[2] = 60;
                    blob[3] = 3;
                    Array.Copy(frame, 0, blob, 6, Wedge.BytesPerFrame);

                    string err;
                    DateTime t0 = DateTime.Now;
                    bool ok = d.UploadFrames(blob, out err, null);
                    Console.WriteLine("单帧测试: " + (ok ? "成功" : "失败-" + err) +
                                      "  耗时 " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + " 秒");
                    System.Threading.Thread.Sleep(500);
                    byte[] cfg2 = d.Query(HidDock.CmdReadLed, 800);
                    Console.WriteLine("回读配置  : " + Hex(cfg2, 24));
                    if (cfg2 != null && cfg2.Length >= 9)
                        Console.WriteLine("   mode=" + cfg2[4] + "  brightness=" + cfg2[5] + "  period=" + cfg2[6] +
                                          "  direction=" + cfg2[7] + "  useColorCount=" + cfg2[8]);
                }

                if (args.Length > 0 && args[0] == "--upload-window")
                {
                    byte[] blob = Wedge.BuildBlob(DateTime.Now, 70);
                    string err;
                    DateTime t0 = DateTime.Now;
                    bool ok = d.UploadFrames(blob, out err, null);
                    Console.WriteLine("15 分钟窗口上传: " + (ok ? "成功" : "失败-" + err) +
                                      "  耗时 " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + " 秒");
                    System.Threading.Thread.Sleep(500);
                    byte[] cfg2 = d.Query(HidDock.CmdReadLed, 800);
                    if (cfg2 != null && cfg2.Length >= 9)
                        Console.WriteLine("    mode=" + cfg2[4] + "  brightness=" + cfg2[5] + "  period=" + cfg2[6]);
                }
            }
            return 0;
        }
    }
}
