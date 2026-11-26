using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NaiwaType
{
    internal static class Windows
    {
        public const int Layered = 0x80000, Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
        public const int ExtendedStyle = -20;

        [StructLayout(LayoutKind.Sequential)]
        public struct XY { public int X, Y; public XY(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)]
        public struct Focus
        {
            public int Size, Flags;
            public IntPtr Active, Focused, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Window; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Dib
        {
            public uint Size; public int Width, Height; public ushort Planes, Bits;
            public uint Compression, ImageSize; public int X, Y; public uint Used, Important;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct Blend { public byte Op, Flags, Opacity, Alpha; }

        [DllImport("user32", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);
        [DllImport("user32", SetLastError = true)]
        public static extern uint GetRawInputData(IntPtr raw, uint command, IntPtr data, ref uint size, uint header);
        [DllImport("user32", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32")] public static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32")] public static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen,
            ref XY destination, ref XY size, IntPtr source, ref XY origin, int color, ref Blend blend, int flags);
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr handle);
        [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc,
            ref Dib info, uint usage, out IntPtr pixels, IntPtr section, uint offset);
        [DllImport("user32", EntryPoint = "GetWindowLongW")]
        public static extern int GetStyle(IntPtr window, int index);
        [DllImport("user32", EntryPoint = "SetWindowLongW")]
        public static extern int SetStyle(IntPtr window, int index, int value);
        [DllImport("user32")] public static extern bool GetGUIThreadInfo(uint thread, ref Focus info);
        [DllImport("user32", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);
        [DllImport("user32")] public static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
        [DllImport("user32")] public static extern IntPtr MonitorFromPoint(XY position, uint flags);
        [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32")] public static extern bool SetProcessDPIAware();
        [DllImport("wtsapi32")] public static extern bool WTSRegisterSessionNotification(IntPtr window, int flags);
        [DllImport("wtsapi32")] public static extern bool WTSUnRegisterSessionNotification(IntPtr window);

        public static bool IsPasswordField()
        {
            var state = new Focus { Size = Marshal.SizeOf(typeof(Focus)) };
            if (!GetGUIThreadInfo(0, ref state) || state.Focused == IntPtr.Zero) return false;
            if ((GetStyle(state.Focused, -16) & 0x20) == 0) return false;
            var name = new System.Text.StringBuilder(64);
            GetClassName(state.Focused, name, name.Capacity);
            return name.ToString().Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                name.ToString().StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                name.ToString().StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class RawInput : IDisposable
    {
        private readonly IntPtr window;
        private readonly IntPtr buffer = Marshal.AllocHGlobal(256);
        private readonly uint header = (uint)(8 + 2 * IntPtr.Size);
        public bool Enabled { get; private set; }
        public RawInput(IntPtr window) { this.window = window; }

        public void SetEnabled(bool enabled)
        {
            if (Enabled == enabled) return;
            var devices = new Windows.Device[2];
            for (int i = 0; i < 2; i++)
                devices[i] = new Windows.Device { Page = 1, Usage = (ushort)(i == 0 ? 6 : 2),
                    Flags = enabled ? 0x2100u : 1u, Window = enabled ? window : IntPtr.Zero };
            if (!Windows.RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(Windows.Device))))
                throw new Win32Exception();
            Enabled = enabled;
        }

        public bool Read(IntPtr packet, Motion motion, double now)
        {
            if (!Enabled) return false;
            uint length = 256;
            uint read = Windows.GetRawInputData(packet, 0x10000003, buffer, ref length, header);
            if (read == uint.MaxValue || read < header + 16) return false;
            int start = (int)header;
            int type = Marshal.ReadInt32(buffer);
            if (type == 1)
            {
                int scan = (ushort)Marshal.ReadInt16(buffer, start);
                int flags = (ushort)Marshal.ReadInt16(buffer, start + 2);
                int virtualKey = (ushort)Marshal.ReadInt16(buffer, start + 6);
                if (scan == 0 || virtualKey == 255) return false;
                if ((flags & 4) != 0 && virtualKey != 0x13) return false; // E1 prefix packet
                if ((flags & 2) != 0 && (scan == 0x2a || scan == 0x36)) return false; // PrintScreen fake shift
                scan = virtualKey == 0x13 ? 0x245 : scan | ((flags & 2) != 0 ? 0x100 : 0);
                return motion.Keyboard(scan, (flags & 1) == 0, now);
            }
            if (type != 0 || read < header + 24) return false;
            int buttons = (ushort)Marshal.ReadInt16(buffer, start + 4);
            for (int i = 0; i < 3; i++)
            {
                if ((buttons & (1 << (i * 2))) != 0) motion.Mouse(i, true, now);
                if ((buttons & (2 << (i * 2))) != 0) motion.Mouse(i, false, now);
            }
            if ((buttons & 0xC00) != 0)
                motion.Wheel(Math.Sign(Marshal.ReadInt16(buffer, start + 6)), now);
            motion.Moved(now);
            return buttons != 0;
        }

        public void Dispose()
        {
            try { SetEnabled(false); } finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    internal sealed class Surface : IDisposable
    {
        private readonly IntPtr dc, dib, previous;
        public readonly Bitmap Bitmap;
        public readonly Graphics Graphics;
        public Surface(int width, int height)
        {
            dc = Windows.CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new Win32Exception();
            try
            {
                var info = new Windows.Dib { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
                IntPtr pixels;
                dib = Windows.CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new Win32Exception();
                previous = Windows.SelectObject(dc, dib);
                Bitmap = new Bitmap(width, height, checked(width * 4), PixelFormat.Format32bppPArgb, pixels);
                Graphics = Graphics.FromImage(Bitmap);
            }
            catch { Dispose(); throw; }
        }

        public bool Present(IntPtr handle, Point at)
        {
            Graphics.Flush();
            var destination = new Windows.XY(at.X, at.Y);
            var size = new Windows.XY(Bitmap.Width, Bitmap.Height);
            var origin = new Windows.XY();
            var blend = new Windows.Blend { Opacity = 255, Alpha = 1 };
            return Windows.UpdateLayeredWindow(handle, IntPtr.Zero, ref destination, ref size, dc, ref origin, 0, ref blend, 2);
        }

        public void Dispose()
        {
            if (Graphics != null) Graphics.Dispose();
            if (Bitmap != null) Bitmap.Dispose();
            if (previous != IntPtr.Zero) Windows.SelectObject(dc, previous);
            if (dib != IntPtr.Zero) Windows.DeleteObject(dib);
            Windows.DeleteDC(dc);
        }
    }
}
