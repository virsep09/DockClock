using System;

namespace DockClock
{
    /// <summary>
    /// LED rows are staggered: every row is centred and neighbouring rows sit half a pitch
    /// apart, so digits are written straight into each row's own LED coordinates.
    /// </summary>
    public static class Wedge
    {
        public static readonly int[] Rows = { 14, 15, 16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3 };
        public const int GridHeight = 16;
        public const int LedCount = 162;
        public const int BytesPerFrame = LedCount * 3;
        public const int WindowMinutes = 15;
        public const int FramesPerMinute = 12;
        public const int PeriodTicks = 250; // 12 frames * 250 * 20 ms = 60 seconds.

        // Hours sit in the wide top band, whose odd-width rows put the vertical strokes
        // half a cell to the right of the bars. Nudging those rows left makes the top
        // band read the same way as the minute band.
        static readonly int[] HourAdjust = { 0, -1, 0, -1, 0 };

        static readonly string[][] Digits =
        {
            new[] { "###.", "#..#", "#...#", "#..#", "###." },
            new[] { "...#", "...#", "...#", "...#", ".###" },
            new[] { "###.", "...#", "###.", "#...", "###." },
            new[] { "###.", "...#", "###.", "...#", "###." },
            new[] { "#..#", "#..#", "###.", "..#.", ".#.." },
            new[] { "###.", "#...", "###.", "...#", "###." },
            new[] { "###.", "#...", "###.", "#..#", "###." },
            new[] { "###.", "...#", "..#.", "..#.", ".#.." },
            new[] { "###.", "#..#", "###.", "#..#", "###." },
            new[] { "###.", "#..#", "###.", "...#", "###." }
        };

        public static byte[] BuildFrame(int hour, int minute)
        {
            byte[] frame = new byte[BytesPerFrame];
            int[] value = { ((hour % 24) + 24) % 24, ((minute % 60) + 60) % 60 };
            int offset = 0;

            for (int row = 0; row < Rows.Length; row++)
            {
                int width = Rows[row];
                if (row < 10)
                {
                    int valueBand = row / 5;
                    int glyphRow = row % 5;

                    int left = (width - 9) / 2 + (valueBand == 0 ? HourAdjust[glyphRow] : 0);
                    if (left < 0) left = 0;
                    if (left > width - 9) left = width - 9;
                    int number = value[valueBand];
                    string tens = Digits[number / 10][glyphRow];
                    string units = Digits[number % 10][glyphRow];
                    int tensStart = left + (tens.Length >= 5 ? -1 : 0);
                    int unitsStart = left + 5 + (units.Length >= 5 ? -1 : 0);
                    if (tensStart < 0) tensStart = 0;
                    if (unitsStart < 0) unitsStart = 0;
                    if (tensStart + tens.Length > width) tensStart = width - tens.Length;
                    if (unitsStart + units.Length > width) unitsStart = width - units.Length;
                    Draw(frame, offset, width, tensStart, tens, valueBand == 0);
                    Draw(frame, offset, width, unitsStart, units, valueBand == 0);
                }
                offset += width;
            }
            return frame;
        }

        /// <summary>Diagnostic helper: one digit only, in the first slot of the hour or minute band.</summary>
        internal static byte[] BuildDigitOnly(int digit, bool hourBand)
        {
            byte[] frame = new byte[BytesPerFrame];
            int offset = 0;
            for (int row = 0; row < Rows.Length; row++)
            {
                int width = Rows[row];
                bool inBand = hourBand ? row < 5 : row >= 5 && row < 10;
                if (inBand)
                {
                    int glyphRow = row % 5;
                    string pixels = Digits[((digit % 10) + 10) % 10][glyphRow];
                    int left = (width - 9) / 2;
                    int start = left + (pixels.Length >= 5 ? -1 : 0);
                    if (start < 0) start = 0;
                    if (start + pixels.Length > width) start = width - pixels.Length;
                    Draw(frame, offset, width, start, pixels, hourBand);
                }
                offset += width;
            }
            return frame;
        }

        static void Draw(byte[] frame, int offset, int width, int start, string pixels, bool hour)
        {
            for (int x = 0; x < pixels.Length; x++)
            {
                if (pixels[x] != '#') continue;
                int led = start + x;
                if (led < 0 || led >= width) throw new InvalidOperationException("Digit exceeds LED row");
                int index = (offset + led) * 3;
                if (hour)
                {
                    frame[index] = 64;
                    frame[index + 1] = 218;
                    frame[index + 2] = 255;
                }
                else
                {
                    frame[index] = 255;
                    frame[index + 1] = 170;
                    frame[index + 2] = 70;
                }
            }
        }

        public static byte[] BuildStill(DateTime time, int brightness)
        {
            byte[] frame = BuildFrame(time.Hour, time.Minute);
            byte[] blob = new byte[6 + BytesPerFrame];
            WriteHeader(blob, 1, 1, brightness);
            Array.Copy(frame, 0, blob, 6, frame.Length);
            return blob;
        }

        public static byte[] BuildBlob(DateTime start, int brightness)
        {
            int count = WindowMinutes * FramesPerMinute;
            byte[] blob = new byte[6 + count * BytesPerFrame];
            WriteHeader(blob, count, PeriodTicks, brightness);
            for (int minute = 0; minute < WindowMinutes; minute++)
            {
                DateTime time = start.AddMinutes(minute);
                byte[] frame = BuildFrame(time.Hour, time.Minute);
                for (int repeat = 0; repeat < FramesPerMinute; repeat++)
                {
                    int index = minute * FramesPerMinute + repeat;
                    Array.Copy(frame, 0, blob, 6 + index * BytesPerFrame, BytesPerFrame);
                }
            }
            return blob;
        }

        static void WriteHeader(byte[] blob, int frameCount, int period, int brightness)
        {
            if (brightness < 1 || brightness > 100) throw new ArgumentOutOfRangeException("brightness");
            blob[0] = (byte)frameCount;
            blob[1] = (byte)period;
            blob[2] = (byte)brightness;
            blob[3] = 3; // Custom mode
            blob[4] = 0;
            blob[5] = 0;
        }
    }
}
