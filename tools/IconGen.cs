using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace DockClock
{
    /// <summary>Builds the multi-size ICO used by the exe and shortcuts.</summary>
    internal static class IconGen
    {
        static readonly int[] Sizes = { 16, 24, 32, 48, 64, 128, 256 };

        static int Main(string[] args)
        {
            string output = args.Length > 0 ? args[0] : "app.ico";
            List<byte[]> images = new List<byte[]>();
            List<int> widths = new List<int>();

            foreach (int size in Sizes)
            {
                byte[] data = size >= 256 ? RenderPng(size) : RenderDib(size);
                images.Add(data);
                widths.Add(size);
            }

            using (FileStream file = File.Create(output))
            {
                file.Write(new byte[] { 0, 0, 1, 0, (byte)images.Count, 0 }, 0, 6);
                int offset = 6 + 16 * images.Count;
                for (int i = 0; i < images.Count; i++)
                {
                    byte w = widths[i] >= 256 ? (byte)0 : (byte)widths[i];
                    file.Write(new[] { w, w, (byte)0, (byte)0 }, 0, 4);
                    file.Write(BitConverter.GetBytes((ushort)1), 0, 2);
                    file.Write(BitConverter.GetBytes((ushort)32), 0, 2);
                    file.Write(BitConverter.GetBytes(images[i].Length), 0, 4);
                    file.Write(BitConverter.GetBytes(offset), 0, 4);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images) file.Write(image, 0, image.Length);
            }
            Console.WriteLine(output);
            return 0;
        }

        static Bitmap Draw(int size)
        {
            Bitmap bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float pad = size * 0.06f;
                using (Brush plate = new SolidBrush(Color.FromArgb(16, 22, 26)))
                    g.FillEllipse(plate, pad, pad, size - pad * 2, size - pad * 2);
                using (Pen ring = new Pen(Color.FromArgb(69, 217, 230), Math.Max(1f, size * 0.055f)))
                    g.DrawEllipse(ring, size * 0.13f, size * 0.13f, size * 0.74f, size * 0.74f);
                using (Pen hour = new Pen(Color.FromArgb(64, 218, 255), Math.Max(1f, size * 0.06f)))
                {
                    hour.EndCap = LineCap.Round;
                    g.DrawLine(hour, size * 0.5f, size * 0.5f, size * 0.5f, size * 0.22f);
                }
                using (Pen minute = new Pen(Color.FromArgb(255, 170, 70), Math.Max(1f, size * 0.06f)))
                {
                    minute.EndCap = LineCap.Round;
                    g.DrawLine(minute, size * 0.5f, size * 0.5f, size * 0.72f, size * 0.62f);
                }
                using (Brush hub = new SolidBrush(Color.FromArgb(233, 242, 243)))
                    g.FillEllipse(hub, size * 0.46f, size * 0.46f, Math.Max(1f, size * 0.08f), Math.Max(1f, size * 0.08f));
            }
            return bitmap;
        }

        static byte[] RenderPng(int size)
        {
            using (Bitmap bitmap = Draw(size))
            using (MemoryStream stream = new MemoryStream())
            {
                bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                return stream.ToArray();
            }
        }

        // 32-bit bottom-up DIB with a zero AND mask; Vista and later honour the alpha channel.
        static byte[] RenderDib(int size)
        {
            using (Bitmap bitmap = Draw(size))
            {
                int rowBytes = size * 4;
                int dibSize = 40 + rowBytes * size + ((size + 31) / 32) * 4 * size;
                byte[] data = new byte[dibSize];
                data[0] = 40;
                BitConverter.GetBytes(size).CopyTo(data, 4);
                BitConverter.GetBytes(size * 2).CopyTo(data, 8);
                BitConverter.GetBytes((ushort)1).CopyTo(data, 12);
                BitConverter.GetBytes((ushort)32).CopyTo(data, 14);

                int pixelBase = 40;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        Color c = bitmap.GetPixel(x, size - 1 - y);
                        int index = pixelBase + y * rowBytes + x * 4;
                        data[index] = c.B;
                        data[index + 1] = c.G;
                        data[index + 2] = c.R;
                        data[index + 3] = c.A;
                    }
                }
                return data;
            }
        }
    }
}
