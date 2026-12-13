using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DockClock
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct OVERLAPPED
    {
        public IntPtr Internal;
        public IntPtr InternalHigh;
        public int Offset;
        public int OffsetHigh;
        public IntPtr hEvent;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    internal static class Native
    {
        internal const int DIGCF_PRESENT = 0x02;
        internal const int DIGCF_DEVICEINTERFACE = 0x10;
        internal const int FILE_SHARE_READ = 1;
        internal const int FILE_SHARE_WRITE = 2;
        internal const int OPEN_EXISTING = 3;
        internal const int FILE_FLAG_OVERLAPPED = 0x40000000;
        internal const int GENERIC_READ = unchecked((int)0x80000000);
        internal const int GENERIC_WRITE = 0x40000000;
        internal const int ERROR_IO_PENDING = 997;

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int detailSize, out int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_SetNumInputBuffers(IntPtr hidDeviceObject, int numberBuffers);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        internal static extern int HidP_GetCaps(IntPtr preparsedData, ref HIDP_CAPS capabilities);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateFile(string fileName, int desiredAccess, int shareMode, IntPtr securityAttributes, int creationDisposition, int flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CancelIo(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern IntPtr CreateEvent(IntPtr eventAttributes, bool manualReset, bool initialState, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern int WaitForSingleObject(IntPtr handle, int milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetOverlappedResult(IntPtr file, ref OVERLAPPED overlapped, out int bytesTransferred, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool WriteFile(IntPtr file, byte[] buffer, int bytesToWrite, out int bytesWritten, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool ReadFile(IntPtr file, byte[] buffer, int bytesToRead, out int bytesRead, ref OVERLAPPED overlapped);
    }

    public class DockReply
    {
        public int Cmd;
        public byte[] Data;
        public DateTime At;
    }

    /// <summary>Flydigi CD2 charging dock (USB HID 37D7:6001) lighting transport.</summary>
    public class HidDock : IDisposable
    {
        public const short DockVendorId = 0x37D7;
        public const short DockProductId = 0x6001;

        public const int CmdHeartbeat = 1;
        public const int CmdUid = 4;
        public const int CmdReadLed = 20;
        public const int CmdLedStart = 97;
        public const int CmdLedPack = 98;

        static readonly Guid HidClassGuid = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        static readonly IntPtr InvalidHandle = new IntPtr(-1);

        readonly List<DockReply> _replies = new List<DockReply>();
        readonly object _lock = new object();
        readonly object _writeLock = new object();
        IntPtr _readHandle = InvalidHandle;
        IntPtr _writeHandle = InvalidHandle;
        Thread _reader;
        volatile bool _closing;

        public int LastWriteError;
        public int LastReadError;
        public int ReadErrors;
        public int InLength = 65;
        public int OutLength = 65;
        public int UsagePage;
        public int Usage;
        public readonly List<byte[]> RawReports = new List<byte[]>();
        public string Path { get; private set; }

        public HidDock(string path)
        {
            Path = path;

            // Reads are asynchronous (a blocking read on the same handle would stall writes),
            // writes use a separate synchronous handle on the same shared interface.
            _readHandle = Native.CreateFile(path, Native.GENERIC_READ,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_readHandle == InvalidHandle)
                throw new IOException("无法打开底座读取接口，Win32 错误码 " + Marshal.GetLastWin32Error());

            _writeHandle = Native.CreateFile(path, Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (_writeHandle == InvalidHandle)
                throw new IOException("无法打开底座写入接口，Win32 错误码 " + Marshal.GetLastWin32Error());

            IntPtr pp = IntPtr.Zero;
            if (Native.HidD_GetPreparsedData(_readHandle, out pp) && pp != IntPtr.Zero)
            {
                HIDP_CAPS caps = new HIDP_CAPS();
                if (Native.HidP_GetCaps(pp, ref caps) == 0x00110000)
                {
                    InLength = caps.InputReportByteLength;
                    OutLength = caps.OutputReportByteLength;
                    UsagePage = caps.UsagePage;
                    Usage = caps.Usage;
                }
                Native.HidD_FreePreparsedData(pp);
            }
            if (InLength < 4) InLength = 65;
            if (OutLength < 8) OutLength = 65;

            Native.HidD_SetNumInputBuffers(_readHandle, 32);
            _reader = new Thread(ReaderLoop);
            _reader.IsBackground = true;
            _reader.Start();
        }

        public static void VisitHid(Action<string> visit)
        {
            Guid guid = HidClassGuid;
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == InvalidHandle) return;
            try
            {
                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                for (int idx = 0; idx < 256; idx++)
                {
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, idx, ref did)) break;

                    int needed = 0;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 0) continue;

                    IntPtr buf = Marshal.AllocHGlobal(needed);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        int got = needed;
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref did, buf, needed, out got, IntPtr.Zero)) continue;

                        // The device path follows the DWORD cbSize inside the detail buffer.
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        if (visit != null) visit(path);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
        }

        static bool IsDockPath(string path)
        {
            return path.ToLowerInvariant().Contains("vid_37d7&pid_6001");
        }

        public static string FindPath()
        {
            string found = null;
            VisitHid(delegate (string path)
            {
                if (found == null && IsDockPath(path)) found = path;
            });
            return found;
        }

        public static bool IsPresent()
        {
            return FindPath() != null;
        }

        void ReaderLoop()
        {
            byte[] buf = new byte[InLength];
            while (!_closing)
            {
                IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
                OVERLAPPED ov = new OVERLAPPED();
                ov.hEvent = ev;
                int n = 0;
                bool ok = Native.ReadFile(_readHandle, buf, buf.Length, out n, ref ov);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == Native.ERROR_IO_PENDING)
                    {
                        if (Native.WaitForSingleObject(ev, 1000) == 0)
                            ok = Native.GetOverlappedResult(_readHandle, ref ov, out n, false);
                        else
                        {
                            Native.CancelIo(_readHandle);
                            ok = false;
                            n = 0;
                        }
                    }
                    else
                    {
                        LastReadError = err;
                    }
                }
                if (ev != IntPtr.Zero) Native.CloseHandle(ev);
                if (_closing) break;
                if (!ok)
                {
                    ReadErrors++;
                    Thread.Sleep(10);
                    continue;
                }
                if (n <= 0) continue;

                // Replies may or may not carry the leading report-id byte (0x00).
                int baseIndex = 0;
                if (buf[0] == 0x00 && n >= 5 && buf[1] == 0x5A && buf[2] == 0xA5) baseIndex = 1;
                else if (!(n >= 4 && buf[0] == 0x5A && buf[1] == 0xA5))
                {
                    byte[] raw = new byte[n];
                    Array.Copy(buf, raw, n);
                    lock (_lock)
                    {
                        RawReports.Add(raw);
                        if (RawReports.Count > 8) RawReports.RemoveAt(0);
                    }
                    continue;
                }

                DockReply r = new DockReply();
                r.Cmd = buf[baseIndex + 2];
                r.At = DateTime.Now;
                r.Data = new byte[n - baseIndex];
                Array.Copy(buf, baseIndex, r.Data, 0, n - baseIndex);
                lock (_lock)
                {
                    _replies.Add(r);
                    if (_replies.Count > 256) _replies.RemoveRange(0, 128);
                    Monitor.PulseAll(_lock);
                }
            }
        }

        bool WriteReport(byte[] report)
        {
            lock (_writeLock)
            {
                int written = 0;
                bool ok = Native.WriteFile(_writeHandle, report, report.Length, out written, IntPtr.Zero);
                if (!ok)
                {
                    LastWriteError = Marshal.GetLastWin32Error();
                    return false;
                }
                LastWriteError = 0;
                return true;
            }
        }

        public bool SendPacket(int cmd, byte[] payload)
        {
            if (payload == null) payload = new byte[0];
            int len = 2 + payload.Length;
            if (len > 60) throw new ArgumentException("payload too long");

            byte[] p = new byte[OutLength];
            p[0] = 0x00;
            p[1] = 0x5A;
            p[2] = 0xA5;
            p[3] = (byte)cmd;
            p[4] = (byte)len;
            Array.Copy(payload, 0, p, 5, payload.Length);
            int sum = 0;
            for (int i = 3; i < 3 + len; i++) sum += p[i];
            p[3 + len] = (byte)(sum & 0xFF);
            return WriteReport(p);
        }

        public bool WaitReply(int cmd, int timeoutMs, out byte[] data)
        {
            return WaitReply(cmd, timeoutMs, out data, CancellationToken.None);
        }

        bool WaitReply(int cmd, int timeoutMs, out byte[] data, CancellationToken token)
        {
            data = null;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            lock (_lock)
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    for (int i = 0; i < _replies.Count; i++)
                    {
                        if (_replies[i].Cmd != cmd) continue;
                        data = _replies[i].Data;
                        _replies.RemoveAt(i);
                        return true;
                    }
                    int remaining = timeoutMs - (int)timer.ElapsedMilliseconds;
                    if (remaining <= 0) return false;
                    Monitor.Wait(_lock, token.CanBeCanceled ? Math.Min(remaining, 50) : remaining);
                }
            }
        }

        public DockReply TakeAny(int timeoutMs)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            lock (_lock)
            {
                while (_replies.Count == 0)
                {
                    int remaining = timeoutMs - (int)timer.ElapsedMilliseconds;
                    if (remaining <= 0) return null;
                    Monitor.Wait(_lock, remaining);
                }
                DockReply r = _replies[0];
                _replies.RemoveAt(0);
                return r;
            }
        }

        public byte[] Query(int cmd, int timeoutMs)
        {
            return Query(cmd, timeoutMs, CancellationToken.None);
        }

        public byte[] Query(int cmd, int timeoutMs, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!SendPacket(cmd, new byte[0])) return null;
            byte[] data;
            return WaitReply(cmd, timeoutMs, out data, token) ? data : null;
        }

        /// <summary>Uploads a frame blob (header + N*486 bytes) through commands 97/98.</summary>
        public bool UploadFrames(byte[] blob, out string error, Action<int, int> progress)
        {
            return UploadFrames(blob, out error, progress, CancellationToken.None);
        }

        public bool UploadFrames(byte[] blob, out string error, Action<int, int> progress, CancellationToken token)
        {
            error = null;
            int packs = (blob.Length + 49) / 50;

            token.ThrowIfCancellationRequested();
            byte[] start = new byte[] { 0x0A, 0x00, 0x00, (byte)(packs >> 8), (byte)(packs & 0xFF) };
            byte[] ack;
            if (!SendPacket(CmdLedStart, start) || !WaitReply(CmdLedStart, 1000, out ack, token))
            {
                error = "准备命令(97)无应答";
                return false;
            }

            for (int i = 0; i < packs; i++)
            {
                int off = i * 50;
                int size = Math.Min(50, blob.Length - off);
                byte[] pl = new byte[5 + size];
                pl[0] = (byte)(packs >> 8);
                pl[1] = (byte)(packs & 0xFF);
                pl[2] = (byte)(i >> 8);
                pl[3] = (byte)(i & 0xFF);
                pl[4] = (byte)size;
                Array.Copy(blob, off, pl, 5, size);

                bool ok = false;
                for (int t = 0; t < 3 && !ok; t++)
                {
                    token.ThrowIfCancellationRequested();
                    ok = SendPacket(CmdLedPack, pl) && WaitReply(CmdLedPack, 800, out ack, token);
                }
                if (!ok)
                {
                    error = "数据包 " + (i + 1) + "/" + packs + " 无应答（底座可能已断开）";
                    return false;
                }
                if (progress != null && (i % 50 == 0 || i == packs - 1)) progress(i + 1, packs);
            }
            return true;
        }

        public void Dispose()
        {
            _closing = true;
            if (_readHandle != InvalidHandle)
            {
                Native.CancelIo(_readHandle);
                Native.CloseHandle(_readHandle);
                _readHandle = InvalidHandle;
            }
            if (_writeHandle != InvalidHandle)
            {
                Native.CloseHandle(_writeHandle);
                _writeHandle = InvalidHandle;
            }
            if (_reader != null) _reader.Join(1500);
        }
    }
}
