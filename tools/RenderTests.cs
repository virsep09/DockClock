using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DockClock
{
    internal static class RenderTests
    {
        static int Main(string[] args)
        {
            try
            {
                int leds = 0;
                foreach (int width in Wedge.Rows) leds += width;
                Assert(leds == Wedge.LedCount, "LED count");

                for (int hour = 0; hour < 24; hour++)
                    for (int minute = 0; minute < 60; minute++)
                    {
                        byte[] frame = Wedge.BuildFrame(hour, minute);
                        Assert(frame.Length == Wedge.BytesPerFrame, "frame length");
                        int lit = 0;
                        for (int i = 0; i < frame.Length; i += 3)
                            if (frame[i] != 0 || frame[i + 1] != 0 || frame[i + 2] != 0) lit++;
                        Assert(lit > 12 && lit < 110, "lit LEDs " + hour + ":" + minute);
                    }

                DateTime t = new DateTime(2026, 12, 9, 23, 45, 0);
                byte[] blob = Wedge.BuildBlob(t, 70);
                Assert(blob.Length == 6 + 180 * Wedge.BytesPerFrame && blob[0] == 180 && blob[1] == 250, "window header");
                Assert(SameFrame(blob, 0, Wedge.BuildFrame(23, 45)), "first frame");
                Assert(SameFrame(blob, 12, Wedge.BuildFrame(23, 46)), "next minute");

                if (args.Length >= 2 && args[0] == "--preview")
                {
                    DateTime shown = DateTime.ParseExact(args[1], "HH:mm", null);
                    string output = args.Length >= 3 ? args[2] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "clock-preview.png");
                    Preview(shown, output);
                    Console.WriteLine(output);
                }

                if (args.Length >= 3 && args[0] == "--digit")
                {
                    int digit = int.Parse(args[1]);
                    byte[] frame = Wedge.BuildDigitOnly(digit, true);
                    PreviewFrame(frame, args[2], 320, 290);
                    Console.WriteLine(args[2]);
                }
                CheckSchedule();
                Console.WriteLine("PASS: 1440 times; playback boundaries; manual sync and clock jumps");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex);
                return 1;
            }
        }

        static void CheckSchedule()
        {
            var schedule = new SyncSchedule(25);
            DateTime now = new DateTime(2026, 12, 10, 23, 59, 0);
            DateTime frame;
            Assert(!schedule.Observe(now, 0), "initial clock reading");
            schedule.Reset(now);
            Assert(schedule.TryTake(now, 0, out frame) && frame == DateTime.MinValue, "startup still");
            Assert(schedule.Boundary == now.AddMinutes(1), "midnight boundary");
            Assert(schedule.TryTake(now.AddSeconds(35), 35, out frame) && frame == now.AddMinutes(1), "normal scheduled window");
            schedule.CompleteWindow(frame, 25);
            Assert(schedule.HasCoverage(frame.AddMinutes(1)), "normal active window");

            DateTime ahead = new DateTime(2026, 12, 11, 11, 44, 28);
            Assert(schedule.Observe(ahead, 36), "forward clock jump");
            schedule.Reset(ahead);
            Assert(schedule.TryTake(ahead, 36, out frame) && frame == DateTime.MinValue, "forward jump uses current still");
            Assert(schedule.Boundary == ahead.Date.AddHours(11).AddMinutes(45), "next boundary calculated directly");
            Assert(!schedule.TryTake(ahead.AddSeconds(1), 37, out frame), "no stale window backlog");

            DateTime back = ahead.Date.AddHours(6).AddMinutes(40).AddSeconds(42);
            Assert(schedule.Observe(back, 38), "backward clock jump");
            schedule.Retry(back, 38);
            Assert(!schedule.TryTake(back.AddHours(5), 39, out frame), "retry depends on elapsed time not wall clock");
            schedule.Reset(back); // manual request bypasses backoff
            Assert(schedule.TryTake(back, 39, out frame) && frame == DateTime.MinValue, "manual sync bypasses backoff immediately");
            Assert(schedule.Boundary == back.Date.AddHours(6).AddMinutes(45), "backward jump rebased schedule");
            Assert(schedule.TryTake(back.AddMinutes(30), 1839, out frame) && frame == DateTime.MinValue, "late wake skips overdue window");
            Assert(schedule.Boundary > back.AddMinutes(30), "late wake uses a future window");
        }

        static bool SameFrame(byte[] blob, int index, byte[] expected)
        {
            int start = 6 + index * Wedge.BytesPerFrame;
            for (int i = 0; i < expected.Length; i++)
                if (blob[start + i] != expected[i]) return false;
            return true;
        }

        static void Assert(bool yes, string name)
        {
            if (!yes) throw new Exception(name);
        }

        static void Preview(DateTime time, string output)
        {
            PreviewFrame(Wedge.BuildFrame(time.Hour, time.Minute), output, 600, 520);
        }

        static void PreviewFrame(byte[] frame, string output, int width, int height)
        {
            float sx = width / 600f;
            float sy = height / 520f;
            float radius = 10f * Math.Min(sx, sy);
            using (Bitmap bitmap = new Bitmap(width, height))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.FromArgb(25, 29, 32));
                int offset = 0;
                for (int row = 0; row < Wedge.Rows.Length; row++)
                {
                    int n = Wedge.Rows[row];
                    for (int col = 0; col < n; col++)
                    {
                        int index = (offset + col) * 3;
                        float x = (300f + (col - (n - 1) / 2f) * 32f) * sx;
                        float y = (52f + row * 28f) * sy;
                        bool on = frame[index] != 0 || frame[index + 1] != 0 || frame[index + 2] != 0;
                        Color color = on ? Color.FromArgb(frame[index], frame[index + 1], frame[index + 2]) : Color.FromArgb(47, 55, 60);
                        using (Brush brush = new SolidBrush(color))
                            graphics.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
                    }
                    offset += n;
                }
                bitmap.Save(output, ImageFormat.Png);
            }
        }
    }
}
