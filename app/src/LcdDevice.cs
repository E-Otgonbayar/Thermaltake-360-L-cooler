using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace La360sLcd
{
    /// <summary>
    /// WinUSB driver for the TURZX "WCH-family" 240x320 pump-head screen (USB VID 43A8, PID 0E5E).
    /// Protocol recovered from TURZX's own application; see README.md.
    /// </summary>
    public class LcdDevice : IDisposable
    {
        public const int Width = 240;
        public const int Height = 320;
        public const string VidPid = "VID_43A8&PID_0E5E";

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Initialize(SafeFileHandle h, out IntPtr ih);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Free(IntPtr ih);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_WritePipe(IntPtr ih, byte pipe, byte[] buf, uint len, out uint transferred, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ReadPipe(IntPtr ih, byte pipe, byte[] buf, uint len, out uint transferred, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_SetPipePolicy(IntPtr ih, byte pipe, uint policy, uint len, ref uint value);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ResetPipe(IntPtr ih, byte pipe);

        static readonly byte[] Key = { 65, 95, 217, 250, 19, 66, 88, 183 };
        const byte PipeOut = 0x02;
        const byte PipeIn = 0x82;

        SafeFileHandle handle;
        IntPtr usb = IntPtr.Zero;
        public string LastError = "";

        public bool IsOpen { get { return usb != IntPtr.Zero; } }

        /// <summary>Builds the WinUSB device path from the registry (works for any unit, whatever its serial number).</summary>
        public static string FindDevicePath()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB\" + VidPid))
                {
                    if (key == null) return null;
                    foreach (string serial in key.GetSubKeyNames())
                    {
                        string guid = null;
                        using (RegistryKey p = key.OpenSubKey(serial + @"\Device Parameters"))
                        {
                            if (p != null)
                            {
                                object v = p.GetValue("DeviceInterfaceGUIDs");
                                string[] arr = v as string[];
                                if (arr != null && arr.Length > 0) guid = arr[0];
                                else if (v != null) guid = v.ToString();
                            }
                        }
                        if (string.IsNullOrEmpty(guid)) guid = "{12345678-1234-1344-1234-123456789abc}";
                        return @"\\?\USB#" + VidPid + "#" + serial.ToLowerInvariant() + "#" + guid.ToLowerInvariant();
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        static byte[] Des(byte[] block8, bool encrypt)
        {
            using (DESCryptoServiceProvider des = new DESCryptoServiceProvider())
            {
                des.Mode = CipherMode.ECB;
                des.Padding = PaddingMode.None;
                des.Key = Key;
                ICryptoTransform t = encrypt ? des.CreateEncryptor() : des.CreateDecryptor();
                return t.TransformFinalBlock(block8, 0, 8);
            }
        }

        void SetTimeout(byte pipe, uint ms) { WinUsb_SetPipePolicy(usb, pipe, 0x03, 4, ref ms); }

        public bool Open(string path)
        {
            Close();
            handle = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int e = Marshal.GetLastWin32Error();
                LastError = (e == 32 || e == 5) ? "screen is in use by another program" : "cannot open screen (error " + e + ")";
                handle = null;
                return false;
            }
            IntPtr ih;
            if (!WinUsb_Initialize(handle, out ih))
            {
                LastError = "WinUSB init failed (error " + Marshal.GetLastWin32Error() + ")";
                handle.Close();
                handle = null;
                return false;
            }
            usb = ih;
            uint one = 1;
            WinUsb_SetPipePolicy(usb, PipeIn, 0x02, 1, ref one);   // AUTO_CLEAR_STALL
            WinUsb_SetPipePolicy(usb, PipeOut, 0x02, 1, ref one);
            WinUsb_SetPipePolicy(usb, PipeIn, 0x05, 1, ref one);   // ALLOW_PARTIAL_READS
            SetTimeout(PipeOut, 3000);
            SetTimeout(PipeIn, 500);
            LastError = "";
            return true;
        }

        public void Close()
        {
            if (usb != IntPtr.Zero) { WinUsb_Free(usb); usb = IntPtr.Zero; }
            if (handle != null) { handle.Close(); handle = null; }
        }

        public void Dispose() { Close(); }

        bool Write(byte[] data, int offset, int length)
        {
            byte[] tmp = data;
            if (offset != 0 || length != data.Length) { tmp = new byte[length]; Array.Copy(data, offset, tmp, 0, length); }
            uint written;
            if (!WinUsb_WritePipe(usb, PipeOut, tmp, (uint)length, out written, IntPtr.Zero))
            {
                LastError = "USB write failed (error " + Marshal.GetLastWin32Error() + ")";
                WinUsb_ResetPipe(usb, PipeOut);
                return false;
            }
            return written == length;
        }

        /// <summary>Reads one 32-byte reply and decrypts bytes 2..9. Returns null on timeout.</summary>
        public byte[] ReadStatus(uint timeoutMs)
        {
            SetTimeout(PipeIn, timeoutMs);
            byte[] buf = new byte[512];
            uint got;
            if (!WinUsb_ReadPipe(usb, PipeIn, buf, 512, out got, IntPtr.Zero))
            {
                int e = Marshal.GetLastWin32Error();
                if (e != 121) WinUsb_ResetPipe(usb, PipeIn);
                return null;
            }
            byte[] o = new byte[got];
            Array.Copy(buf, o, got);
            if (got >= 10)
            {
                byte[] c = new byte[8];
                Array.Copy(o, 2, c, 0, 8);
                byte[] d = Des(c, false);
                Array.Copy(d, 0, o, 2, 8);
            }
            return o;
        }

        /// <summary>Sends a 32-byte command packet. Returns true if the write succeeded; reply may be null.</summary>
        public bool Command(byte cmd, byte arg, out byte[] reply)
        {
            reply = null;
            if (!IsOpen) { LastError = "screen not open"; return false; }
            byte[] p = new byte[32];
            p[0] = 0xAA; p[1] = 0x55;
            byte[] d = new byte[8];
            d[0] = cmd; d[1] = arg;
            Array.Copy(Des(d, true), 0, p, 2, 8);
            p[10] = 1;
            p[31] = 0xBB;
            if (!Write(p, 0, 32)) return false;
            Thread.Sleep(1);
            reply = ReadStatus(500);
            return true;
        }

        public bool SetBrightness(int percent)
        {
            byte[] reply;
            int v = Math.Max(0, Math.Min(100, percent));
            return Command(84, (byte)v, out reply);
        }

        public bool Start()
        {
            byte[] reply;
            return Command(112, 0, out reply);
        }

        /// <summary>
        /// Puts the panel into a clean idle state: stop video, reset image memory, settle.
        /// Needed both after opening (the panel may have been left dirty by a crash) and
        /// before the PC restarts — a warm reboot never cuts the USB header's 5 V, and
        /// firmware caught mid-stream keeps showing its boot logo while still acking
        /// frames, recoverable only by cutting power at the PSU.
        /// </summary>
        public void ResetPanel()
        {
            if (!IsOpen) return;
            byte[] reply;
            Command(56, 0, out reply);
            Command(88, 0, out reply);
            Thread.Sleep(300);
        }

        /// <summary>
        /// Pushes a full 240x320 image given as raw 24-bit BGR rows (stride 720, 230400 bytes).
        /// A frame transfers in about 25 ms; the panel acknowledges each one with a status packet.
        /// The vendor app only resets the panel's image memory (command 88) when a transfer fails,
        /// so that is treated purely as error recovery here.
        /// </summary>
        public bool SendImage(byte[] bgr)
        {
            if (!IsOpen) { LastError = "screen not open"; return false; }
            int frames = (bgr.Length + 479) / 480;
            byte[] buf = new byte[frames * 512];
            for (int i = 0; i < frames; i++)
            {
                int o = i * 512;
                buf[o] = 0xAA; buf[o + 1] = 0x55;
                buf[o + 10] = 2;
                buf[o + 11] = (byte)((i + 1) >> 8);
                buf[o + 12] = (byte)((i + 1) & 0xFF);
                buf[o + 31] = 0xBB;
                int len = Math.Min(480, bgr.Length - i * 480);
                Array.Copy(bgr, i * 480, buf, o + 32, len);
            }
            if (WriteFrames(buf)) { ReadStatus(50); return true; }
            byte[] reply;
            Command(88, 0, out reply);   // recovery: reset image memory, then retry once
            Thread.Sleep(300);
            if (!WriteFrames(buf)) return false;
            ReadStatus(50);
            return true;
        }

        bool WriteFrames(byte[] buf)
        {
            int off = 0;
            while (off < buf.Length)
            {
                int sz = Math.Min(16384, buf.Length - off);
                if (!Write(buf, off, sz)) return false;
                off += sz;
            }
            return true;
        }
    }
}
