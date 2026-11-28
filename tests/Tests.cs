using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NaiwaType
{
    internal static class Tests
    {
        private static int checks;

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
            checks++;
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                TestMotion();
                TestRender();
                if (args.Length >= 3 && args[0] == "--desktop") Desktop(args[1], args[2], args.Length == 4 ? args[3] : null);
                if (args.Length == 3 && args[0] == "--release") ReleaseSmoke(args[1], args[2]);
                if (args.Length >= 2 && args[0] == "--local") TestLocal(args[1], args.Length == 3 ? args[2] : null);
                Console.WriteLine("PASS ({0} assertions)", checks);
            }
            catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; }
        }

        private static void TestLocal(string folder, string evidence)
        {
            using (var skin = new LocalSkin(folder))
            {
                Check(skin.Idle.Size == new Size(320, 305), "Local idle frame honors upstream canvas");
                Check(skin.Backing != null && skin.Pupil != null && skin.Audio != null, "Local eye layers and WAV are available");
                Check(skin.FrameCount == 432, "All 432 local frame entries are recognized");
                for (int frame = 0; frame < skin.FrameCount; frame++)
                    Check(!ReferenceEquals(skin.Frame((frame + .1) / 30), skin.Idle), "Frame " + (frame + 1) + " decoded");
                skin.Audio.Load();
            }
            if (!File.Exists(Path.Combine(folder, "naiwa-original.layout"))) return;
            using (var renderer = new CharacterRenderer())
            using (var bitmap = new Bitmap(500, 295, PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                renderer.SetSkin(new LocalSkin(folder));
                Check(renderer.Skin.OriginalLayout && (renderer.Skin.Palm != null || renderer.Skin.Front != null),
                    "Original sprite and hands activated");
                var motion = new Motion();
                renderer.Draw(graphics, 500, 295, motion, 1, .016, new Point(255, 53), false);
                Color head = bitmap.GetPixel(263, 58);
                Check(head.A >= 240 && head.R > head.G && head.G > head.B, "Original golden sprite visible");
                PointF mouseShell = CharacterRenderer.CompactMousePoint(50, 209);
                PointF leftClick = CharacterRenderer.CompactContact(new Motion.Contact(-1, 0, 0));
                PointF rightClick = CharacterRenderer.CompactContact(new Motion.Contact(-1, 1, 0));
                Check(mouseShell.X > 410 && bitmap.GetPixel((int)mouseShell.X, (int)mouseShell.Y).A == 255 &&
                    bitmap.GetPixel(65, 180).A == 0 && CharacterRenderer.MouseAxis.Y < 0 &&
                    leftClick.X < rightClick.X && leftClick.Y < mouseShell.Y && rightClick.Y < mouseShell.Y,
                    "Reversed mouse buttons retain screen left and right");
                if (renderer.Skin.Front != null)
                {
                    AssertTorsoSilhouette(renderer.Skin.Front);
                    AssertConnectedArms(renderer.Skin.Front, new PointF(208, 157), new PointF(267, 159), false);
                    AssertConnectedArms(renderer.Skin.Front,
                        CharacterRenderer.CompactContact(new Motion.Contact(Layout.Index[0x01], -1, 0)),
                        CharacterRenderer.CompactContact(new Motion.Contact(-1, 0, 0)), true);
                    for (int i = 0; i < Layout.Keys.Count; i++)
                    {
                        Key key = Layout.Keys[i];
                        motion.Reset(5);
                        motion.Keyboard(key.Scan, true, 5.01);
                        var contact = motion.ContactFor(key.Left, 5.051);
                        Check(contact.KeyIndex == i, "Physical input maps to " + key.Label);
                        AssertFinger(renderer, bitmap, graphics, motion, contact, key.Label);
                    }
                    for (int button = 0; button < 4; button++)
                    {
                        motion.Reset(5);
                        if (button == 3) motion.Wheel(1, 5.01);
                        else motion.Mouse(button, true, 5.01);
                        var contact = motion.ContactFor(false, 5.051);
                        Check(contact.MouseButton == button && !motion.ContactFor(true, 5.051).Active,
                            "Right hand selects mouse button " + button);
                        AssertFinger(renderer, bitmap, graphics, motion, contact, "mouse " + button);
                    }
                    motion.Reset(10);
                    motion.Moved(54);
                    renderer.Draw(graphics, 500, 295, motion, 56, .016, Point.Empty, false);
                    Check(bitmap.GetPixel(241, 22).A < 20 && bitmap.GetPixel(232, 56).A > 200,
                        "Long idle changes the front image to the source side image");
                    motion.Keyboard(0x1e, true, 56.03);
                    renderer.Draw(graphics, 500, 295, motion, 56.05, .016, Point.Empty, false);
                    Check(bitmap.GetPixel(239, 19).A > 200, "Typing returns the frontal sprite");
                }
                motion.LaughDuration = renderer.Skin.FrameCount / 30.0;
                motion.Laugh(1);
                renderer.Draw(graphics, 500, 295, motion, 3, .016, Point.Empty, false);
                Check(bitmap.GetPixel(277, 66) != head, "Original laugh replaces idle pose");
                if (renderer.Skin.Front != null && evidence != null) ReviewPoses(renderer, bitmap, graphics, evidence);
            }
        }

        private static void AssertTorsoSilhouette(FrontPose front)
        {
            using (var bitmap = new Bitmap(Layout.Width, Layout.Height, PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var body = CharacterRenderer.FrontBody(PointF.Empty);
                front.DrawBody(graphics, body);
                int previousLeft = bitmap.Width, previousRight = 0;
                for (int row = 0; row < 39; row++)
                {
                    int y = (int)(body.Y + body.Height * (.242f + row * .009f));
                    int left = bitmap.Width, right = 0, spans = 0;
                    bool occupied = false;
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        bool visible = bitmap.GetPixel(x, y).A >= 160;
                        if (visible && !occupied) { spans++; left = Math.Min(left, x); }
                        if (visible) right = x;
                        occupied = visible;
                    }
                    Check(spans == 1 && left <= previousLeft + 1 && right >= previousRight - 1,
                        "Torso has one smoothly widening silhouette at row " + y);
                    previousLeft = left;
                    previousRight = right;
                }
            }
        }

        private static void AssertConnectedArms(FrontPose front, PointF left, PointF right, bool reaching)
        {
            using (var bitmap = new Bitmap(Layout.Width, Layout.Height, PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                PointF shift = CharacterRenderer.ReachPosture(reaching, left, reaching, right);
                var body = CharacterRenderer.FrontBody(shift);
                var shoulders = new[] { FrontPose.Shoulder(body, true), FrontPose.Shoulder(body, false) };
                using (var lean = CharacterRenderer.FrontLean(body, shift.X))
                {
                    graphics.Transform = lean;
                    lean.TransformPoints(shoulders);
                    front.DrawBody(graphics, body);
                    graphics.ResetTransform();
                }
                front.DrawHands(graphics, shoulders[0], shoulders[1], left, right, reaching ? 1 : 0, CharacterRenderer.MouseAxis,
                    reaching ? CharacterRenderer.MousePalmOffset(0) : 0, reaching ? 1 : 0);
                // With no keyboard or mouse in the image, each fingertip must be connected to the torso by the artwork itself.
                int width = bitmap.Width, height = bitmap.Height;
                var visited = new bool[width * height];
                var pending = new Queue<Point>();
                pending.Enqueue(new Point((int)(body.X + body.Width / 2), (int)body.Y + 40));
                int[] dx = { -1, 1, 0, 0 }, dy = { 0, 0, -1, 1 };
                while (pending.Count != 0)
                {
                    var point = pending.Dequeue();
                    int index = point.Y * width + point.X;
                    if (visited[index] || bitmap.GetPixel(point.X, point.Y).A < 100) continue;
                    visited[index] = true;
                    for (int i = 0; i < dx.Length; i++)
                    {
                        int x = point.X + dx[i], y = point.Y + dy[i];
                        if (x >= 0 && x < width && y >= 0 && y < height && !visited[y * width + x])
                            pending.Enqueue(new Point(x, y));
                    }
                }
                Check(visited[(int)left.Y * width + (int)left.X], "Left arm remains attached through the shoulder at " + left);
                Check(visited[(int)right.Y * width + (int)right.X], "Right arm remains attached through the shoulder at " + right);
            }
        }

        private static void ReviewPoses(CharacterRenderer renderer, Bitmap bitmap, Graphics graphics, string directory)
        {
            var cases = new[] { "rest", "home", "keys", "mouse", "mouse-left-key", "mouse-after-move" };
            for (int i = 0; i < cases.Length; i++)
            {
                double start = 5.2 + 5 * i;
                var motion = new Motion();
                motion.Reset(start);
                for (int f = 0; f < 32; f++)
                    renderer.Draw(graphics, 500, 295, motion, start + f * .016, .016, new Point(250, 55), false);
                double inputAt = start + .52;
                if (i == 5)
                {
                    motion.PointerMoved(18, 5, inputAt);
                    for (int f = 0; f < 11; f++)
                        renderer.Draw(graphics, 500, 295, motion, inputAt + f * .016, .016, new Point(250, 55), false);
                    bitmap.Save(Path.Combine(directory, "review-mouse-ready.png"));
                    inputAt += .18;
                }
                if (i == 1) { motion.Keyboard(0x21, true, inputAt); motion.Keyboard(0x24, true, inputAt); }
                if (i == 2) { motion.Keyboard(0x1e, true, inputAt); motion.Keyboard(0x53, true, inputAt); }
                if (i >= 3) motion.Mouse(0, true, inputAt);
                if (i == 4) motion.Keyboard(0x1e, true, inputAt);
                for (int f = 0; f < 15; f++)
                {
                    renderer.Draw(graphics, 500, 295, motion, inputAt + (f + 1) * .016, .016, new Point(250, 55), false);
                    if (i == 2 && f == 0) bitmap.Save(Path.Combine(directory, "review-key-start.png"));
                    if (i == 3 && f == 0) bitmap.Save(Path.Combine(directory, "review-mouse-lift.png"));
                    if (i == 3 && f == 3) bitmap.Save(Path.Combine(directory, "review-mouse-start.png"));
                }
                bitmap.Save(Path.Combine(directory, "review-" + cases[i] + ".png"));
                if (i == 1 || i == 3 || i == 4)
                {
                    SaveAgainstBackground(bitmap, Path.Combine(directory, "review-" + cases[i] + "-light.png"),
                        Color.FromArgb(250, 249, 246));
                    SaveAgainstBackground(bitmap, Path.Combine(directory, "review-" + cases[i] + "-dark.png"),
                        Color.FromArgb(32, 34, 38));
                }
                if (i == 3)
                {
                    double releaseAt = inputAt + .25;
                    motion.Mouse(0, false, releaseAt);
                    for (int f = 0; f < 38; f++)
                    {
                        renderer.Draw(graphics, 500, 295, motion, releaseAt + (f + 1) * .016, .016, new Point(250, 55), false);
                        if (f == 2) bitmap.Save(Path.Combine(directory, "review-mouse-release.png"));
                        if (f == 29) bitmap.Save(Path.Combine(directory, "review-mouse-return.png"));
                    }
                }
            }
        }

        private static void SaveAgainstBackground(Bitmap bitmap, string path, Color background)
        {
            using (var view = new Bitmap(bitmap.Width * 2, bitmap.Height * 2))
            using (var graphics = Graphics.FromImage(view))
            {
                graphics.Clear(background);
                graphics.DrawImage(bitmap, 0, 0, view.Width, view.Height);
                view.Save(path, ImageFormat.Png);
            }
        }

        private static void AssertFinger(CharacterRenderer renderer, Bitmap bitmap, Graphics graphics,
            Motion motion, Motion.Contact contact, string label)
        {
            renderer.Draw(graphics, 500, 295, motion, 5.015, .016, Point.Empty, false);
            renderer.Draw(graphics, 500, 295, motion, contact.MouseButton >= 0 ? 5.121 : 5.068, .053, Point.Empty, false);
            PointF tip = CharacterRenderer.CompactContact(contact);
            Color pixel = bitmap.GetPixel((int)tip.X, (int)tip.Y);
            Check(pixel.A > 220 && pixel.R < 210 && pixel.G < 177,
                "Fingertip overlays " + label + " at " + tip + ", actual " + pixel);
        }

        private static bool Key(Motion m, int scan, double t) { return m.KeyDown(Layout.Index[scan], t); }

        private static void TestMotion()
        {
            var m = new Motion();
            PointF top = CharacterRenderer.CompactMousePoint(50, 147);
            PointF bottom = CharacterRenderer.CompactMousePoint(50, 227);
            Check(Math.Abs(top.Y - 142.04f) < .02f && Math.Abs(bottom.Y - 212.44f) < .02f &&
                Math.Abs(top.X - 445) < .02f && Math.Abs(bottom.X - 445) < .02f, "Reversal preserves the original mouse bounds");
            Check(Layout.Keys.Count >= 100 && Layout.Keys.Count == Layout.Index.Count, "Unique scan codes on a full deck");
            Check(!m.Keyboard(0x3ff, true, .9), "Unknown scans do not change the model");
            Check(m.Current(.5) == Pose.Idle, "Idle at startup");
            m.PointerMoved(3, 2, .52);
            Check(double.IsNegativeInfinity(m.MouseUseAt(.52)), "Minor cursor motion does not reach for the mouse");
            m.PointerMoved(9, 3, .58);
            Check(m.MouseUseAt(.58) == .58 && !m.ContactFor(false, .58).Active, "Pointer movement prepares a grip without clicking");
            var pointing = new Motion();
            pointing.PointerMoved(20, 0, .58);
            pointing.Keyboard(0x24, true, .62);
            Check(double.IsNegativeInfinity(pointing.MouseUseAt(.62)), "A recent right key returns control from the mouse to the keyboard");
            m.Moved(44);
            Check(!m.SideIdle(44.99) && m.SideIdle(45), "Side idle uses action time, not cursor motion");
            m.Keyboard(0x1e, true, 1);
            Check(!m.SideIdle(46) && m.ContactFor(true, 46).Active, "A held key keeps its contact beyond the idle timer");
            Check(m.Current(1.01) == Pose.TypingLeft && m.Left(1.01) > 0, "A moves left hand");
            m.Keyboard(0x24, true, 1.04);
            Check(m.Current(1.05) == Pose.TypingRight && m.Right(1.05) > 0 && m.Left(1.05) > 0, "J moves right hand independently");
            m.Keyboard(0x1e, false, 1.05);
            Check(Key(m, 0x1e, 1.06) && !Key(m, 0x1e, 1.11) && Key(m, 0x24, 1.4), "Release restores one cap after minimum visible dwell");
            m.Keyboard(0x11d, true, 2);
            Check(Key(m, 0x11d, 2.1) && !Key(m, 0x1d, 2.1), "Right Ctrl stays distinct");
            m.Keyboard(0x245, true, 2);
            Check(!Key(m, 0x245, 2.2), "Pause expires without a break code");
            m.Reset(2.3);
            Check(!Key(m, 0x11d, 2.3) && !Key(m, 0x24, 2.3), "Reset clears held keys");
            for (int i = 0; i < 2000; i++)
            {
                double t = 3 + i * .006;
                int scan = i % 2 == 0 ? 0x1e : 0x24;
                m.Keyboard(scan, true, t);
                m.Keyboard(scan, false, t + .003);
            }
            Check(m.Current(15) == Pose.TypingFast, "Fast input activates fast pose");
            m.Presented(15.7);
            Check(m.Left(15.7) == 0 && m.Right(15.7) == 0 && m.Current(15.7) == Pose.Idle, "No queued poses after 2,000 taps");
            m.Mouse(0, true, 16);
            m.Mouse(1, true, 16);
            Check(m.Current(16.04) == Pose.MouseClick && m.MouseDown(0, 16.04) && m.MouseDown(1, 16.04), "Mouse chord");
            m.Mouse(0, false, 16.07);
            m.Wheel(-1, 16.2);
            Check(!m.MouseDown(0, 16.21) && m.MouseDown(1, 16.21) && m.WheelDirection == -1, "Mouse release and wheel");
            m.Touch(17);
            Check(m.Current(17.1) == Pose.Touch && m.Poke(17.1) != 0, "Damped touch response");
            m.Laugh(18);
            Check(m.Current(18.2) == Pose.Laugh && m.Current(20) == Pose.Idle, "Laugh duration");
            Check(m.Current(100) == Pose.Sleep, "Sleep timeout");
            m.Moved(100.1);
            Check(m.Current(100.2) == Pose.Idle, "Pointer wakes widget");
        }

        private static void TestRender()
        {
            using (var renderer = new CharacterRenderer())
            using (var bitmap = new Bitmap(500, 295, PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var m = new Motion();
                renderer.Draw(graphics, 500, 295, m, 1.0, .016, new Point(380, 80), false);
                var a = Layout.Keys[Layout.Index[0x1e]].Bounds;
                Color baseColor = bitmap.GetPixel((int)a.X + 2, (int)a.Y + 7);
                Check(bitmap.GetPixel(0, 0).A == 0 && bitmap.GetPixel(215, 120).A == 255, "Transparent exterior with opaque skin import prompt");
                m.Keyboard(0x1e, true, 1.02);
                renderer.Draw(graphics, 500, 295, m, 1.03, .016, new Point(380, 80), false);
                var active = bitmap.GetPixel((int)a.X + 2, (int)a.Y + 7);
                Check(active != baseColor && active.G > active.R, "Pressed key renders the mint highlight");
                m.Reset(2);
                renderer.Draw(graphics, 500, 295, m, 2, .016, new Point(380, 80), true);
                Check(bitmap.GetPixel((int)a.X + 2, (int)a.Y + 7) == baseColor, "Pause restores key pixels");
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Packet
        {
            public uint Type;
            public Slots Fields;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct Slots
        {
            [FieldOffset(0)] public MousePacket Mouse;
            [FieldOffset(0)] public KeyPacket Key;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MousePacket
        {
            public int X, Y, Data;
            public uint Flags, Time;
            public IntPtr Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyPacket
        {
            public ushort VirtualKey, Scan;
            public uint Flags, Time;
            public IntPtr Extra;
        }
        [DllImport("user32", SetLastError = true)] private static extern uint SendInput(uint count, Packet[] inputs, int size);
        [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32")] private static extern IntPtr WindowFromPoint(Windows.XY point);
        [DllImport("user32")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32")] private static extern bool GetWindowRect(IntPtr window, out RectangleEdges rect);
        [DllImport("user32")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wp, IntPtr lp);
        [StructLayout(LayoutKind.Sequential)]
        private struct RectangleEdges { public int Left, Top, Right, Bottom; }

        private static Packet KeyEvent(ushort scan, bool up)
        {
            return new Packet { Type = 1, Fields = new Slots { Key = new KeyPacket { Scan = scan, Flags = up ? 10u : 8u } } };
        }

        private static Packet MouseEvent(uint flags, int data = 0)
        {
            return new Packet { Fields = new Slots { Mouse = new MousePacket { Flags = flags, Data = data } } };
        }

        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint thread, uint target, bool attach);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
        private static void FocusTestWindow(IntPtr window)
        {
            uint ignored;
            uint previous = GetWindowThreadProcessId(GetForegroundWindow(), out ignored);
            uint current = GetCurrentThreadId();
            bool joined = previous != 0 && previous != current && AttachThreadInput(current, previous, true);
            try
            {
                BringWindowToTop(window);
                SetForegroundWindow(window);
            }
            finally { if (joined) AttachThreadInput(current, previous, false); }
        }
        private static void Desktop(string executable, string folder, string skin)
        {
            Windows.SetProcessDpiAwarenessContext(new IntPtr(-4));
            var area = Screen.PrimaryScreen.WorkingArea;
            using (var sink = new Form { Text = "NaiwaType 测试输入窗口", Bounds = area,
                StartPosition = FormStartPosition.Manual, BackColor = Color.FromArgb(239, 234, 221) })
            {
                sink.Show();
                sink.Activate();
                Application.DoEvents();
                string arguments = "--probe \"" + folder + "\"" + (skin == null ? "" : " \"" + skin + "\"");
                using (var pet = Process.Start(executable, arguments))
                {
                    var watch = Stopwatch.StartNew();
                    while (!File.Exists(Path.Combine(folder, "run-idle.png")) && !pet.HasExited && watch.ElapsedMilliseconds < 5000)
                    {
                        Application.DoEvents();
                        Thread.Sleep(20);
                    }
                    IntPtr petWindow = FindWindow(null, "NaiwaType");
                    uint owner;
                    GetWindowThreadProcessId(petWindow, out owner);
                    Check(!pet.HasExited && petWindow != IntPtr.Zero && owner == pet.Id, "Normal desktop window launched");
                    RectangleEdges rect;
                    Check(GetWindowRect(petWindow, out rect), "Pet window bounds");
                    var center = new Windows.XY(rect.Left + (rect.Right - rect.Left) * (skin == null ? 43 : 54) / 100,
                        rect.Top + (rect.Bottom - rect.Top) / 3);
                    var transparent = new Windows.XY(rect.Left + 3, rect.Top + 3);
                    IntPtr onCharacter = GetAncestor(WindowFromPoint(center), 2);
                    IntPtr onCorner = GetAncestor(WindowFromPoint(transparent), 2);
                    Console.WriteLine("Desktop hit test: character={0}, corner={1}, pet={2}, sink={3}", onCharacter, onCorner, petWindow, sink.Handle);
                    Check(onCharacter == petWindow && onCorner == sink.Handle, "Only opaque pixels hit the widget");
                    SendMessage(petWindow, 0x0312, new IntPtr(1), IntPtr.Zero);
                    Check(GetAncestor(WindowFromPoint(center), 2) == sink.Handle, "Click-through exposes underlying window");
                    SendMessage(petWindow, 0x0312, new IntPtr(1), IntPtr.Zero);
                    Check(GetAncestor(WindowFromPoint(center), 2) == petWindow, "Click-through shortcut restores hit test");
                    var at = Cursor.Position;
                    int batches = 0;
                    bool mouseTrial = false;
                    bool pointerTrial = false, movedClick = false, rightTrial = false, wheelTrial = false; 
                    int simultaneous = 0;
                    ushort[] leftKeys = { 0x1e, 0x21, 0x10, 0x2c };
                    ushort[] rightKeys = { 0x24, 0x18, 0x32, 0x53 };
                    try
                    {
                        sink.Activate();
                        FocusTestWindow(sink.Handle);
                        Cursor.Position = new Point(area.Left + 95, area.Top + 130);
                        watch.Restart();
                        while (watch.ElapsedMilliseconds < 8200 && !pet.HasExited)
                        {
                            Application.DoEvents();
                            if (GetForegroundWindow() != sink.Handle) { Thread.Sleep(25); continue; }
                            Packet[] input;
                            if (skin != null && watch.ElapsedMilliseconds >= 650 && watch.ElapsedMilliseconds < 900)
                            {
                                if (mouseTrial) { Thread.Sleep(16); continue; }
                                mouseTrial = true;
                                input = new[] { MouseEvent(2), MouseEvent(4) };
                            }
                            else if (skin != null && watch.ElapsedMilliseconds >= 1780 && watch.ElapsedMilliseconds < 2180)
                            {
                                if (!pointerTrial)
                                {
                                    Cursor.Position = new Point(area.Left + 170, area.Top + 164);
                                    pointerTrial = true;
                                }
                                if (watch.ElapsedMilliseconds < 1985 || movedClick) { Thread.Sleep(16); continue; }
                                movedClick = true;
                                input = new[] { MouseEvent(2), MouseEvent(4) };
                            }
                            else if (skin != null && watch.ElapsedMilliseconds >= 2700 && watch.ElapsedMilliseconds < 2950)
                            {
                                if (rightTrial) { Thread.Sleep(16); continue; }
                                rightTrial = true;
                                input = new[] { MouseEvent(8), MouseEvent(16) };
                            }
                            else if (skin != null && watch.ElapsedMilliseconds >= 3400 && watch.ElapsedMilliseconds < 3650)
                            {
                                if (wheelTrial) { Thread.Sleep(16); continue; }
                                wheelTrial = true;
                                input = new[] { MouseEvent(0x800, 120) };
                            }
                            else if (skin != null && watch.ElapsedMilliseconds >= 4120 && watch.ElapsedMilliseconds < 4540)
                            {
                                if (simultaneous == 0)
                                {
                                    simultaneous = 1;
                                    input = new[] { KeyEvent(0x1e, false), KeyEvent(0x24, false), MouseEvent(2) };
                                }
                                else if (simultaneous == 1 && watch.ElapsedMilliseconds >= 4440)
                                {
                                    simultaneous = 2;
                                    input = new[] { KeyEvent(0x1e, true), KeyEvent(0x24, true), MouseEvent(4) };
                                }
                                else { Thread.Sleep(16); continue; }
                            }
                            else
                            {
                                int cursor = watch.ElapsedMilliseconds > 950 ? (batches / 2) % leftKeys.Length : 0;
                                ushort left = leftKeys[cursor], right = rightKeys[cursor];
                                input = new[] { KeyEvent(left, false), KeyEvent(right, false), KeyEvent(left, true), KeyEvent(right, true) };
                                if (watch.ElapsedMilliseconds > 950 && watch.ElapsedMilliseconds % 900 < 30)
                                    input = input.Concat(new[] { MouseEvent(2), MouseEvent(4), MouseEvent(8), MouseEvent(16), MouseEvent(0x800, 120) }).ToArray();
                            }
                            Check(SendInput((uint)input.Length, input, Marshal.SizeOf(typeof(Packet))) == (uint)input.Length, "SendInput delivered to test sink");
                            batches++;
                            Thread.Sleep(19);
                        }
                    }
                    finally { Cursor.Position = at; }
                    Check(pet.WaitForExit(15000) && pet.ExitCode == 0, "Probe exited cleanly");
                    string stats = File.ReadAllText(Path.Combine(folder, "metrics.txt"));
                    Console.WriteLine(stats);
                    Check(batches > 0, "Test sink acquired foreground for SendInput");
                    Check(File.Exists(Path.Combine(folder, "run-input.png")), "OS-generated input reached the Raw Input window");
                    using (var typing = new Bitmap(Path.Combine(folder, "run-input.png")))
                        SaveAgainstBackground(typing, Path.Combine(folder, "run-input-light.png"), Color.FromArgb(250, 249, 246));
                    if (skin != null && File.Exists(Path.Combine(skin, "foot-source.png")))
                    {
                        Check(File.Exists(Path.Combine(folder, "foot-return.png")), "Stepped toward the mouse and returned to the original anchor");
                        Check(File.Exists(Path.Combine(folder, "both-hands.png")), "Both hands reached their selected physical keys");
                        Check(File.Exists(Path.Combine(folder, "typing-and-foot.png")), "Both hands and the foot landed in the same frame");
                        foreach (int button in new[] { 0, 1, 3 })
                            Check(File.Exists(Path.Combine(folder, "foot-press-" + button + ".png")), "Foot reached physical mouse button " + button);
                    }
                    if (skin != null && File.Exists(Path.Combine(skin, "typing-front.png")) && !File.Exists(Path.Combine(skin, "foot-source.png")))
                    {
                        Check(File.Exists(Path.Combine(folder, "run-mouse.png")), "OS mouse input produced a sustained mouse contact");
                        Check(File.Exists(Path.Combine(folder, "run-mouse-ready.png")), "Pointer movement settled the hand on the mouse before a click");
                    }
                }
            }
        }

        private static void ReleaseSmoke(string executable, string folder)
        {
            string config = Path.Combine(folder, "settings.txt");
            bool bundled = File.Exists(Path.Combine(Path.GetDirectoryName(executable), "naiwa-assets", "naiwa-original.layout"));
            string title = bundled ? "NaiwaType 原版奶蛙" : "NaiwaType";
            File.WriteAllText(config, "x=80\ny=95\nscale=60\npaused=1\npass=1\n");
            RectangleEdges first = new RectangleEdges();
            for (int pass = 0; pass < 2; pass++)
            {
                var start = new ProcessStartInfo(executable) { UseShellExecute = false };
                start.EnvironmentVariables["NAIWATYPE_SETTINGS_DIR"] = folder;
                using (var pet = Process.Start(start))
                {
                    IntPtr window = IntPtr.Zero;
                    var clock = Stopwatch.StartNew();
                    while (clock.ElapsedMilliseconds < 6000 && !pet.HasExited)
                    {
                        window = FindWindow(null, title);
                        uint owner;
                        GetWindowThreadProcessId(window, out owner);
                        if (owner == pet.Id && window != IntPtr.Zero) break;
                        window = IntPtr.Zero;
                        Thread.Sleep(40);
                    }
                    Check(window != IntPtr.Zero, "Release started with own preferences");
                    RectangleEdges bounds;
                    Check(GetWindowRect(window, out bounds) && bounds.Right > bounds.Left, "Release window has bounds");
                    Check((Windows.GetStyle(window, Windows.ExtendedStyle) & Windows.Transparent) != 0, "Release restored click-through");
                    if (pass == 0) first = bounds;
                    else Check(bounds.Left == first.Left && bounds.Top == first.Top && bounds.Right == first.Right && bounds.Bottom == first.Bottom, "Release restored bounds on restart");
                    SendMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
                    Check(pet.WaitForExit(5000) && pet.ExitCode == 0, "Release closes normally");
                    var saved = File.ReadAllLines(config);
                    Check(saved.Contains("scale=60") && saved.Contains("paused=1") && saved.Contains("pass=1"), "Release saved tested preferences");
                    if (bundled) Check(saved.Contains("skin=@bundled"), "Release activates its own relative original skin");
                }
            }
        }
    }
}

