using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NaiwaType
{
    internal sealed class Preferences
    {
        public const string BundledSkin = "@bundled";
        public static readonly string BundledSkinPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "naiwa-assets");
        public static readonly bool HasBundledSkin = File.Exists(Path.Combine(BundledSkinPath, "naiwa-original.layout")) &&
            File.Exists(Path.Combine(BundledSkinPath, "idle.png"));
        public static readonly string Title = HasBundledSkin ? "NaiwaType 原版奶蛙" : "NaiwaType";
        public static readonly string PathName = Path.Combine(SettingsDirectory(), "settings.txt");
        public bool Top = true, Pass, Paused, Sound = HasBundledSkin, Guard = true;
        public int Scale = HasBundledSkin ? 58 : 100, X = int.MinValue, Y;
        public string Skin = HasBundledSkin ? BundledSkin : "";

        private static string SettingsDirectory()
        {
            string directory = Environment.GetEnvironmentVariable("NAIWATYPE_SETTINGS_DIR");
            return string.IsNullOrWhiteSpace(directory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    HasBundledSkin ? "NaiwaType-Original" : "NaiwaType")
                : Path.GetFullPath(directory);
        }

        public static Preferences Load()
        {
            var p = new Preferences();
            try
            {
                foreach (string line in File.ReadAllLines(PathName))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    string value = line.Substring(eq + 1);
                    int n;
                    switch (line.Substring(0, eq))
                    {
                        case "top": p.Top = value == "1"; break;
                        case "pass": p.Pass = value == "1"; break;
                        case "paused": p.Paused = value == "1"; break;
                        case "sound": p.Sound = value == "1"; break;
                        case "guard": p.Guard = value == "1"; break;
                        case "scale": if (int.TryParse(value, out n)) p.Scale = Math.Max(40, Math.Min(160, n)); break;
                        case "x": if (int.TryParse(value, out n)) p.X = n; break;
                        case "y": if (int.TryParse(value, out n)) p.Y = n; break;
                        case "skin": p.Skin = value; break;
                    }
                }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            return p;
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temp = PathName + ".tmp";
            File.WriteAllLines(temp, new[] { "top=" + Bit(Top), "pass=" + Bit(Pass), "paused=" + Bit(Paused),
                "sound=" + Bit(Sound), "guard=" + Bit(Guard), "scale=" + Scale, "x=" + X, "y=" + Y, "skin=" + Skin });
            if (File.Exists(PathName)) File.Replace(temp, PathName, null);
            else File.Move(temp, PathName);
        }

        private static int Bit(bool value) { return value ? 1 : 0; }

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private static readonly string RunName = HasBundledSkin ? "NaiwaTypeOriginal" : "NaiwaType";

        public static bool StartsAtLogin()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(RunName) != null;
        }

        public static void StartAtLogin(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                else key.DeleteValue(RunName, false);
            }
        }
    }

    internal sealed class PetWindow : Form
    {
        private readonly Preferences preferences;
        private readonly CharacterRenderer renderer = new CharacterRenderer();
        private readonly Motion motion = new Motion();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 10 };
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private NotifyIcon tray;
        private RawInput raw;
        private Surface surface;
        private bool locked, password, dragging, moved, cleaning, wts;
        private Point dragFrom, dragAt, cursor = new Point(-1, -1);
        private double renderedAt, next, lastClick = -10, lastPasswordCheck;
        private bool passHotkey, privacyHotkey;
#if PROBE
        private readonly string diagnosticFolder;
        private int frames, rawChanges;
        private bool mouseEvidence;
        private bool footStepSeen, footReturnSeen;
        private bool mouseReadyEvidence;
        private double metricStart, rawFirst = -1, benchmarkUntil;
        private TimeSpan cpuStart;
        private readonly System.Collections.Generic.List<double> latencies = new System.Collections.Generic.List<double>();
#endif

        public PetWindow(Preferences preferences
#if PROBE
            , string diagnosticFolder
#endif
        )
        {
            this.preferences = preferences;
#if PROBE
            this.diagnosticFolder = diagnosticFolder;
#endif
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            Text = Preferences.Title;
            TopMost = preferences.Top;
            AutoScaleMode = AutoScaleMode.None;
            bool firstRun = preferences.X == int.MinValue;
            var area = Screen.PrimaryScreen.WorkingArea;
            Point position = firstRun
                ? new Point(area.Right - 1, area.Bottom - 1)
                : new Point(preferences.X, preferences.Y);
            Place(position, true);
            if (firstRun) Place(new Point(Left - 18, Top - 18), true);
            if (!string.IsNullOrEmpty(preferences.Skin))
            {
                try { SetSkin(preferences.Skin); }
                catch (Exception e)
                {
#if PROBE
                    if (diagnosticFolder != null) throw;
#endif
                    MessageBox.Show("本地皮肤加载失败，请通过设置选择有效的本地皮肤。\n" + e.Message, Text);
                }
            }
            timer.Tick += Tick;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Windows.Layered | Windows.ToolWindow | Windows.NoActivate;
                if (preferences != null && preferences.Pass) p.ExStyle |= Windows.Transparent;
                return p;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            tray = new NotifyIcon { Icon = Program.AppIcon, Text = Text, Visible = true, ContextMenuStrip = menu };
            tray.MouseDoubleClick += delegate { SettingsDialog(); };
            menu.Opening += delegate { FillMenu(); };
            raw = new RawInput(Handle);
            passHotkey = Windows.RegisterHotKey(Handle, 1, 0x4003, 0x77);
            privacyHotkey = Windows.RegisterHotKey(Handle, 2, 0x4003, 0x78);
            wts = Windows.WTSRegisterSessionNotification(Handle, 0);
            SyncInput();
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            timer.Start();
#if PROBE
            if (diagnosticFolder != null)
            {
                metricStart = clock.Elapsed.TotalSeconds + .5;
                benchmarkUntil = metricStart + 10;
                Directory.CreateDirectory(diagnosticFolder);
            }
#endif
        }

        private void FillMenu()
        {
            while (menu.Items.Count != 0)
            {
                var old = menu.Items[0];
                menu.Items.RemoveAt(0);
                old.Dispose();
            }
            AddMenu(preferences.Paused ? "继续监听" : "暂停监听", delegate { TogglePause(); });
            AddMenu(preferences.Pass ? "关闭鼠标穿透" : "开启鼠标穿透", delegate { TogglePass(); });
            AddMenu("大笑", delegate { Laugh(); });
            AddMenu("设置…", delegate { SettingsDialog(); });
            AddMenu("退出", delegate { Close(); });
        }

        private void AddMenu(string name, Action act)
        {
            var item = new ToolStripMenuItem(name);
            item.Click += delegate { act(); };
            menu.Items.Add(item);
        }

        private void TogglePause()
        {
            preferences.Paused = !preferences.Paused;
            SyncInput();
            Save();
        }

        private void TogglePass()
        {
            preferences.Pass = !preferences.Pass;
            int style = Windows.GetStyle(Handle, Windows.ExtendedStyle);
            Windows.SetStyle(Handle, Windows.ExtendedStyle,
                preferences.Pass ? style | Windows.Transparent : style & ~Windows.Transparent);
            if (preferences.Pass) { dragging = false; Capture = false; }
            Save();
        }

        private bool Guard { get { return preferences.Paused || locked || password || (raw != null && !raw.Enabled); } }

        private void SyncInput()
        {
            if (raw == null) return;
            motion.Reset(clock.Elapsed.TotalSeconds);
#if PROBE
            rawFirst = -1;
#endif
            try { raw.SetEnabled(!preferences.Paused && !locked); }
            catch (System.ComponentModel.Win32Exception e)
            {
                tray.ShowBalloonTip(3500, "NaiwaType", "键鼠监听状态切换失败。Windows 错误 " + e.NativeErrorCode, ToolTipIcon.Warning);
                if (!raw.Enabled) preferences.Paused = true;
            }
            tray.Text = preferences.Paused ? Text + " · 已暂停监听" : Text;
            next = 0;
        }

        private void DisplayChanged(object sender, EventArgs e)
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { Place(Location, true); }));
        }

        private void Place(Point wanted, bool keepVisible)
        {
            var monitor = Windows.MonitorFromPoint(new Windows.XY(wanted.X, wanted.Y), 2);
            uint dx, dy;
            if (Windows.GetDpiForMonitor(monitor, 0, out dx, out dy) != 0) dx = 96;
            var area = Screen.FromPoint(wanted).WorkingArea;
            float scale = Math.Min((preferences.Scale / 100f) * dx / 96f,
                Math.Min(area.Width / (float)NaiwaType.Layout.Width, area.Height / (float)NaiwaType.Layout.Height));
            var size = new Size((int)(NaiwaType.Layout.Width * scale), (int)(NaiwaType.Layout.Height * scale));
            if (keepVisible)
                wanted = new Point(Math.Max(area.Left, Math.Min(wanted.X, area.Right - size.Width)),
                    Math.Max(area.Top, Math.Min(wanted.Y, area.Bottom - size.Height)));
            if (Bounds != new Rectangle(wanted, size)) SetBounds(wanted.X, wanted.Y, size.Width, size.Height);
            next = 0;
        }

        private void Tick(object sender, EventArgs e)
        {
            double t = clock.Elapsed.TotalSeconds;
            if (t >= lastPasswordCheck + .10)
            {
                lastPasswordCheck = t;
                bool current = preferences.Guard && !locked && Windows.IsPasswordField();
                if (password != current) { password = current; motion.Reset(t); next = 0; }
            }
            if (!Guard)
            {
                Point at = Cursor.Position;
                if (at != cursor)
                {
                    if (cursor.X != -1 || cursor.Y != -1) motion.PointerMoved(at.X - cursor.X, at.Y - cursor.Y, t);
                    cursor = at;
                }
            }
            if (t + .0005 < next) return;
            next = t + (motion.IsQuiet(t) ? .030 : .014);
            if (surface == null || surface.Bitmap.Size != Size)
            {
                if (surface != null) surface.Dispose();
                surface = new Surface(Width, Height);
            }
            var relative = new Point((int)((cursor.X - Left) * (float)NaiwaType.Layout.Width / Width),
                (int)((cursor.Y - Top) * (float)NaiwaType.Layout.Height / Height));
            renderer.Draw(surface.Graphics, Width, Height, motion, t, t - renderedAt, relative, Guard);
            if (surface.Present(Handle, Location))
            {
                renderedAt = t;
                motion.Presented(t);
            }
            else
            {
                timer.Stop();
                MessageBox.Show("透明桌宠窗口无法绘制。", Text);
                Close();
                return;
            }
#if PROBE
            if (diagnosticFolder != null) Observe(t);
#endif
        }

#if PROBE
        private void Observe(double t)
        {
            if (t < metricStart) return;
            if (frames == 0)
            {
                using (var p = Process.GetCurrentProcess()) cpuStart = p.TotalProcessorTime;
                surface.Bitmap.Save(Path.Combine(diagnosticFolder, "run-idle.png"));
            }
            frames++;
            if (rawFirst >= 0)
            {
                latencies.Add((clock.Elapsed.TotalSeconds - rawFirst) * 1000);
                rawFirst = -1;
                if (latencies.Count == 5) surface.Bitmap.Save(Path.Combine(diagnosticFolder, "run-input.png"));
            }
            if (renderer.Skin != null && renderer.Skin.Foot != null)
            {
                int landed = renderer.Skin.Foot.LandedButton;
                if (landed >= 0 && renderer.Skin.Foot.ApproachOffset > 95) footStepSeen = true;
                if (footStepSeen && !footReturnSeen && renderer.Skin.Foot.ApproachOffset == 0)
                {
                    surface.Bitmap.Save(Path.Combine(diagnosticFolder, "foot-return.png"));
                    footReturnSeen = true;
                }
                if (landed >= 0)
                {
                    string click = Path.Combine(diagnosticFolder, "foot-press-" + landed + ".png");
                    if (!File.Exists(click)) surface.Bitmap.Save(click);
                    if (!motion.ContactFor(true, t, false).Active && !motion.ContactFor(false, t, false).Active)
                    {
                        string relaxed = Path.Combine(diagnosticFolder, "foot-relaxed.png");
                        if (!File.Exists(relaxed)) surface.Bitmap.Save(relaxed);
                    }
                }
                if (renderer.TrialHandsLanded == 3)
                {
                    string typing = Path.Combine(diagnosticFolder, landed < 0 ? "both-hands.png" : "typing-and-foot.png");
                    if (!File.Exists(typing)) surface.Bitmap.Save(typing);
                }
            }
            if (!mouseEvidence && renderer.Skin != null && renderer.Skin.Front != null && renderer.Skin.Foot == null)
            {
                var contact = motion.ContactFor(false, t);
                if (contact.MouseButton >= 0 && t - contact.Since >= .098)
                {
                    surface.Bitmap.Save(Path.Combine(diagnosticFolder, "run-mouse.png"));
                    mouseEvidence = true;
                }
            }
            if (!mouseReadyEvidence && renderer.Skin != null && renderer.Skin.Front != null && motion.PointerOnlyPose(t))
            {
                surface.Bitmap.Save(Path.Combine(diagnosticFolder, "run-mouse-ready.png"));
                mouseReadyEvidence = true;
            }
            if (t < benchmarkUntil) return;
            using (var p = Process.GetCurrentProcess())
            {
                latencies.Sort();
                double elapsed = t - metricStart;
                string summary = string.Format(CultureInfo.InvariantCulture,
                    "seconds={0:F3}\nframes={1}\nfps={2:F2}\ncpu_one_core_percent={3:F2}\nworking_set_MiB={4:F2}\nprivate_MiB={5:F2}\nchanged_raw_packets={6}\nsampled_frames_with_raw_input={7}\np95_receive_to_present_ms={8}\n",
                    elapsed, frames, frames / elapsed, 100 * (p.TotalProcessorTime - cpuStart).TotalSeconds / elapsed,
                    p.WorkingSet64 / 1048576.0, p.PrivateMemorySize64 / 1048576.0, rawChanges, latencies.Count,
                    latencies.Count == 0 ? "n/a" : latencies[(int)Math.Ceiling(latencies.Count * .95) - 1].ToString("F2", CultureInfo.InvariantCulture));
                File.WriteAllText(Path.Combine(diagnosticFolder, "metrics.txt"), summary);
            }
            Close();
        }
#endif

        protected override void WndProc(ref Message m)
        {
            if (clock == null) { base.WndProc(ref m); return; }
            double t = clock.Elapsed.TotalSeconds;
            switch (m.Msg)
            {
                case 0x00FF: // WM_INPUT. Always leave the native default cleanup path intact.
                    if (raw != null && !Guard)
                    {
                        if (preferences.Guard && Windows.IsPasswordField())
                        {
                            password = true;
                            motion.Reset(t);
                            next = 0;
                        }
                        else if (raw.Read(m.LParam, motion, t))
                        {
                            next = Math.Min(next, t + .005);
#if PROBE
                            if (diagnosticFolder != null && t >= metricStart)
                            {
                                rawChanges++;
                                if (rawFirst < 0) rawFirst = t;
                            }
#endif
                        }
                    }
                    break;
                case 0x00FE: // WM_INPUT_DEVICE_CHANGE. Clear any breaks lost on disconnect.
                    motion.Reset(t);
                    break;
                case 0x0312:
                    if (m.WParam.ToInt32() == 1) TogglePass();
                    if (m.WParam.ToInt32() == 2) TogglePause();
                    return;
                case 0x02B1:
                    int change = m.WParam.ToInt32();
                    if (change == 7 || change == 8 || change == 3 || change == 4)
                    {
                        locked = change == 7 || change == 4;
                        SyncInput();
                    }
                    break;
                case 0x02E0:
                    if (IsHandleCreated) BeginInvoke(new Action(delegate { Place(Location, !dragging); }));
                    break;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || preferences.Pass) return;
            dragging = true;
            moved = false;
            dragFrom = Cursor.Position;
            dragAt = Location;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            Point current = Cursor.Position;
            int dx = current.X - dragFrom.X, dy = current.Y - dragFrom.Y;
            if (!moved && Math.Abs(dx) + Math.Abs(dy) < 5) return;
            moved = true;
            Place(new Point(dragAt.X + dx, dragAt.Y + dy), false);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && !preferences.Pass) { FillMenu(); menu.Show(Cursor.Position); }
            if (e.Button != MouseButtons.Left || !dragging) return;
            dragging = false;
            Capture = false;
            if (moved)
            {
                Place(Location, true);
                Save();
                return;
            }
            bool original = renderer.Skin != null && renderer.Skin.OriginalLayout;
            if (e.Y * NaiwaType.Layout.Height / Height > (original ? 144 : 181)) return;
            double t = clock.Elapsed.TotalSeconds;
            if (t - lastClick <= .37) { lastClick = -10; Laugh(); }
            else { lastClick = t; motion.Touch(t); next = 0; }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging) { dragging = false; Place(Location, true); Save(); }
        }

        private void Laugh()
        {
            motion.Laugh(clock.Elapsed.TotalSeconds);
            next = 0;
            if (!preferences.Sound) return;
            try
            {
                if (renderer.Skin != null && renderer.Skin.Audio != null) renderer.Skin.Audio.Play();
                else System.Media.SystemSounds.Asterisk.Play();
            }
            catch (Exception e) { tray.ShowBalloonTip(2000, Text, "无法播放音效。" + e.Message, ToolTipIcon.Warning); }
        }

        private void SetSkin(string path)
        {
            var candidate = path.Length == 0 ? null :
                new LocalSkin(path == Preferences.BundledSkin ? Preferences.BundledSkinPath : path);
            renderer.SetSkin(candidate);
            preferences.Skin = path;
            motion.StopLaugh();
            motion.LaughDuration = candidate != null && candidate.FrameCount > 0 ? candidate.FrameCount / 30.0 : 1.9;
        }

        private void SettingsDialog()
        {
            using (var dialog = new Form { Text = "NaiwaType 设置", Width = 415, Height = 440, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, Font = SystemFonts.MessageBoxFont })
            using (var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(18) })
            {
                dialog.Controls.Add(panel);
                var top = Check(panel, "始终置顶", preferences.Top);
                var pass = Check(panel, "鼠标穿透" + (passHotkey ? "  ·  Ctrl+Alt+F8" : ""), preferences.Pass);
                var paused = Check(panel, "暂停键鼠监听" + (privacyHotkey ? "  ·  Ctrl+Alt+F9" : ""), preferences.Paused);
                var sound = Check(panel, "启用互动音效", preferences.Sound);
                var guard = Check(panel, "在可识别的 Win32 密码框中隐藏输入动画", preferences.Guard);
                var startup = Check(panel, "随 Windows 登录启动", Preferences.StartsAtLogin());
                panel.Controls.Add(new Label { Text = "桌宠大小（%）", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
                var scale = new NumericUpDown { Minimum = 40, Maximum = 160, Increment = 5, Value = preferences.Scale };
                panel.Controls.Add(scale);
                string skin = preferences.Skin;
                var status = new Label { Text = "当前皮肤 · " + SkinName(skin), AutoSize = true, MaximumSize = new Size(340, 0), Margin = new Padding(3, 12, 3, 3) };
                panel.Controls.Add(status);
                var buttons = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
                var choose = new Button { Text = "选择本地皮肤…", AutoSize = true };
                var reset = new Button { Text = Preferences.HasBundledSkin ? "使用本地自用皮肤" : "取消使用皮肤", AutoSize = true };
                choose.Click += delegate
                {
                    using (var picker = new FolderBrowserDialog { Description = "请选择包含 idle.png 的皮肤目录", ShowNewFolderButton = false })
                        if (picker.ShowDialog(dialog) == DialogResult.OK)
                        {
                            skin = picker.SelectedPath;
                            status.Text = "已选择 · " + Path.GetFileName(skin);
                        }
                };
                reset.Click += delegate
                {
                    skin = Preferences.HasBundledSkin ? Preferences.BundledSkin : "";
                    status.Text = "已选择 · " + SkinName(skin);
                };
                buttons.Controls.Add(choose);
                buttons.Controls.Add(reset);
                panel.Controls.Add(buttons);
                var save = new Button { Text = "应用并关闭", AutoSize = true, Margin = new Padding(3, 12, 3, 3) };
                save.Click += delegate
                {
                    try
                    {
                        if (skin != preferences.Skin) SetSkin(skin);
                        if (startup.Checked != Preferences.StartsAtLogin()) Preferences.StartAtLogin(startup.Checked);
                        if (pass.Checked != preferences.Pass) TogglePass();
                        if (paused.Checked != preferences.Paused) TogglePause();
                        TopMost = preferences.Top = top.Checked;
                        preferences.Sound = sound.Checked;
                        if (!preferences.Sound && renderer.Skin != null && renderer.Skin.Audio != null) renderer.Skin.Audio.Stop();
                        preferences.Guard = guard.Checked;
                        if (!preferences.Guard) password = false;
                        preferences.Scale = (int)scale.Value;
                        Place(Location, true);
                        Save();
                        dialog.Close();
                    }
                    catch (Exception e) { MessageBox.Show(dialog, e.Message, Text); }
                };
                panel.Controls.Add(save);
                dialog.AcceptButton = save;
                dialog.ShowDialog();
            }
        }

        private static string SkinName(string skin)
        {
            if (skin == Preferences.BundledSkin) return "原版奶蛙";
            return skin.Length == 0 ? "未导入皮肤" : Path.GetFileName(skin);
        }

        private static CheckBox Check(FlowLayoutPanel panel, string label, bool state)
        {
            var check = new CheckBox { Text = label, Checked = state, AutoSize = true };
            panel.Controls.Add(check);
            return check;
        }

        private void Save()
        {
#if PROBE
            if (diagnosticFolder != null) return;
#endif
            preferences.X = Left;
            preferences.Y = Top;
            try { preferences.Save(); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                if (tray != null) tray.ShowBalloonTip(2800, Text, "设置保存失败。" + e.Message, ToolTipIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || cleaning) return;
            cleaning = true;
            timer.Stop();
            Save();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            Windows.UnregisterHotKey(Handle, 1);
            Windows.UnregisterHotKey(Handle, 2);
            if (wts) Windows.WTSUnRegisterSessionNotification(Handle);
            if (raw != null)
            {
                try { raw.Dispose(); }
                catch (System.ComponentModel.Win32Exception) { } // The handle is being destroyed.
                raw = null;
            }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            menu.Dispose();
            timer.Dispose();
            if (surface != null) surface.Dispose();
            renderer.Dispose();
        }
    }

    internal static class Program
    {
        public static Icon AppIcon = SystemIcons.Application;

        [STAThread]
        public static void Main(string[] args)
        {
            try { Windows.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { Windows.SetProcessDPIAware(); }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Icon embedded = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (embedded != null) AppIcon = embedded;
            bool started;
            string instanceName = Preferences.HasBundledSkin ? @"Local\NaiwaType.OriginalPet" : @"Local\NaiwaType.DesktopPet";
            using (var instance = new Mutex(true, instanceName, out started))
            {
                if (!started) return;
                try
                {
#if PROBE
                    string probe = args.Length >= 2 && args[0] == "--probe" ? Path.GetFullPath(args[1]) : null;
                    var settings = probe == null ? Preferences.Load() : new Preferences();
                    if (probe != null && args.Length == 3) { settings.Skin = Path.GetFullPath(args[2]); settings.Scale = 58; }
                    Application.Run(new PetWindow(settings, probe));
#else
                    Application.Run(new PetWindow(Preferences.Load()));
#endif
                }
                catch (Exception e)
                {
#if PROBE
                    if (args.Length >= 2 && args[0] == "--probe")
                    {
                        Directory.CreateDirectory(args[1]);
                        File.WriteAllText(Path.Combine(args[1], "error.txt"), e.ToString());
                    }
                    else
#endif
                        MessageBox.Show("NaiwaType 无法启动。\n" + e.Message, "NaiwaType");
                    Environment.ExitCode = 1;
                }
                finally { if (embedded != null) embedded.Dispose(); }
            }
        }
    }
}
