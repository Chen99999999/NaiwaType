using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;

namespace NaiwaType
{
    internal sealed class LocalSkin : IDisposable
    {
        public readonly Bitmap Idle, Backing, Pupil, Palm;
        public readonly FrontPose Front;
        public readonly OriginalFootReach Foot;
        public readonly bool OriginalLayout;
        public readonly string Folder;
        public readonly int FrameCount;
        public readonly SoundPlayer Audio;
        private Bitmap frame;
        private int number;

        public LocalSkin(string folder)
        {
            Folder = folder;
            try
            {
                Idle = Read(Path.Combine(folder, "idle.png"));
                OriginalLayout = Idle.Size == new Size(320, 305) &&
                    File.Exists(Path.Combine(folder, "naiwa-original.layout"));
                if (OriginalLayout)
                {
                    string front = Path.Combine(folder, "typing-front.png");
                    string torso = Path.Combine(folder, "torso-front.png");
                    if (File.Exists(front)) Front = new FrontPose(front, File.Exists(torso) ? torso : null);
                    else Palm = CharacterRenderer.ExtractPalm(Idle);
                    string foot = Path.Combine(folder, "foot-source.png");
                    if (File.Exists(foot)) Foot = new OriginalFootReach(Read(foot));
                }
                string backing = Path.Combine(folder, "eye-backing.png");
                string pupil = Path.Combine(folder, "eye-pupil.png");
                if (File.Exists(backing) && File.Exists(pupil))
                {
                    Backing = Read(backing);
                    Pupil = Read(pupil);
                }
                string frames = Path.Combine(folder, "laugh");
                while (FrameCount < 600 && File.Exists(Path.Combine(frames, FrameName(FrameCount + 1)))) FrameCount++;
                string audio = Path.Combine(folder, "laugh.wav");
                if (File.Exists(audio) && new FileInfo(audio).Length <= 25 * 1024 * 1024)
                    Audio = new SoundPlayer(audio);
            }
            catch { Dispose(); throw; }
        }

        private static string FrameName(int i) { return i.ToString("D4") + ".png"; }

        private static Bitmap Read(string file)
        {
            if (new FileInfo(file).Length > 8 * 1024 * 1024) throw new InvalidDataException("皮肤图片超过 8 MB。");
            using (var source = new Bitmap(file))
            {
                if (source.Width > 1200 || source.Height > 1200) throw new InvalidDataException("皮肤图片超过 1200 × 1200。");
                return new Bitmap(source);
            }
        }

        public Bitmap Frame(double elapsed)
        {
            int target = Math.Max(1, Math.Min(FrameCount, (int)(elapsed * 30) + 1));
            if (FrameCount == 0 || target == number) return frame ?? Idle;
            if (frame != null) frame.Dispose();
            frame = null;
            number = target;
            try { frame = Read(Path.Combine(Folder, "laugh", FrameName(target))); }
            catch (Exception e)
            {
                if (!(e is IOException || e is ArgumentException || e is System.Runtime.InteropServices.ExternalException)) throw;
            }
            return frame ?? Idle;
        }

        public void Dispose()
        {
            if (Audio != null) { Audio.Stop(); Audio.Dispose(); }
            if (frame != null) frame.Dispose();
            if (Idle != null) Idle.Dispose();
            if (Backing != null) Backing.Dispose();
            if (Pupil != null) Pupil.Dispose();
            if (Palm != null) Palm.Dispose();
            if (Front != null) Front.Dispose();
            if (Foot != null) Foot.Dispose();
        }
    }

    internal sealed partial class CharacterRenderer : IDisposable
    {
        private static readonly Color Ink = Color.FromArgb(35, 48, 64);
        private static readonly Color Mint = Color.FromArgb(143, 232, 202);
        private static readonly Color Coral = Color.FromArgb(255, 161, 135);
        private static readonly Color Ivory = Color.FromArgb(253, 243, 214);
        private static readonly Color Slate = Color.FromArgb(65, 86, 106);
        private readonly Font keyFont = new Font("Segoe UI", 6.3f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        private Bitmap deck;
        private int deckWidth, deckHeight;
        private float gazeX, gazeY;
        private PointF handLeft = new PointF(120, 208), handRight = new PointF(247, 208);

        public LocalSkin Skin { get; private set; }

        public void SetSkin(LocalSkin skin)
        {
            if (Skin != null) Skin.Dispose();
            Skin = skin;
            if (deck != null) { deck.Dispose(); deck = null; }
            if (skin != null && skin.OriginalLayout)
            {
                handLeft = CompactLeftRest;
                handRight = CompactRightRest;
                leftTravel.Reset(FrontLeftRest);
                rightTravel.Reset(FrontRightRest);
                frontShiftX = frontShiftY = frontMouseGrip = frontMousePress = 0;
            }
        }

        private static GraphicsPath Round(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void Box(Graphics g, float x, float y, float w, float h, float radius, Color fill, Color? stroke = null, float weight = 2f)
        {
            using (var path = Round(new RectangleF(x, y, w, h), radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (stroke.HasValue) using (var pen = new Pen(stroke.Value, weight)) g.DrawPath(pen, path);
            }
        }

        private static void Oval(Graphics g, float x, float y, float w, float h, Color fill, Color? stroke = null, float weight = 2)
        {
            using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, x, y, w, h);
            if (stroke.HasValue) using (var pen = new Pen(stroke.Value, weight)) g.DrawEllipse(pen, x, y, w, h);
        }

        private static void Line(Graphics g, Color color, float width, float x1, float y1, float x2, float y2)
        {
            using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, x1, y1, x2, y2);
        }

        private static void Curve(Graphics g, Color color, float width, PointF a, PointF b, PointF c, PointF d)
        {
            using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(pen, a, b, c, d);
        }

        private void Cap(Graphics g, Key key, bool highlighted, bool lowered, bool original)
        {
            var r = key.Bounds;
            bool accent = key.Label == "Esc" || key.Label == "Enter" || key.Label == "Space";
            Color top = original
                ? (highlighted ? Color.FromArgb(255, 195, 72) : accent ? Color.FromArgb(247, 219, 171) : Color.FromArgb(254, 251, 242))
                : (highlighted ? Mint : accent ? Coral : key.Left ? Ivory : Color.FromArgb(209, 223, 231));
            Box(g, r.X, r.Y + 2, r.Width, r.Height, 2.5f, original ? Color.FromArgb(147, 126, 95) : Color.FromArgb(32, 46, 59));
            float topY = r.Y + (lowered ? 2 : 0);
            Box(g, r.X, topY, r.Width, 11, 2.5f, top);
            using (var brush = new SolidBrush(Ink))
                g.DrawString(key.Label, keyFont, brush, new RectangleF(r.X, topY, r.Width, 11), centered);
        }

        private void Keyboard(Graphics g, Motion motion, double now, int width, int height, int waitingLeft = -1, int waitingRight = -1)
        {
            bool original = Skin != null && Skin.OriginalLayout;
            if (deck == null || deckWidth != width || deckHeight != height)
            {
                if (deck != null) deck.Dispose();
                deckWidth = width;
                deckHeight = height;
                deck = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                using (Graphics c = Graphics.FromImage(deck))
                {
                    c.ScaleTransform(width / (float)Layout.Width, height / (float)Layout.Height);
                    c.SmoothingMode = SmoothingMode.AntiAlias;
                    c.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    if (original)
                    {
                        TransformCompactKeyboard(c);
                        Box(c, 29, 183, 438, 110, 13, Color.FromArgb(84, 71, 57));
                        Box(c, 31, 181, 434, 102, 11, CompactDeck, Color.FromArgb(106, 91, 72), 2f);
                        Line(c, Color.FromArgb(235, 224, 203), 1.3f, 43, 186, 450, 186);
                    }
                    else
                    {
                        Box(c, 29, 182, 438, 110, 15, Ink);
                        Box(c, 31, 181, 434, 102, 13, Slate, Ink, 2.5f);
                        Line(c, Color.FromArgb(115, 145, 157), 1.2f, 46, 185, 449, 185);
                        Line(c, Slate, 2.2f, 78, 287, 419, 287);
                    }
                    foreach (var key in Layout.Keys) Cap(c, key, false, false, original);
                }
            }
            var transform = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(deck, 0, 0);
            g.Restore(transform);
            transform = g.Save();
            if (original) TransformCompactKeyboard(g);
            for (int i = 0; i < Layout.Keys.Count; i++)
                if (motion.KeyDown(i, now))
                {
                    var r = Layout.Keys[i].Bounds;
                    Box(g, r.X - .3f, r.Y - .3f, r.Width + .6f, r.Height + 2.6f, 2.5f, original ? CompactDeck : Slate);
                    Cap(g, Layout.Keys[i], true, i != waitingLeft && i != waitingRight, original);
                }
            g.Restore(transform);
        }

        private static void Mouse(Graphics g, Motion motion, double now)
        {
            Box(g, 421, 83, 61, 92, 25, Ink);
            Box(g, 422.5f, 79, 58, 90, 24, Slate, Ink, 2.5f);
            Box(g, 426, 84, 23, 42, 11, motion.MouseDown(0, now) ? Mint : Ivory);
            Box(g, 454, 84, 23, 42, 11, motion.MouseDown(1, now) ? Mint : Ivory);
            Box(g, 448, 96, 7, 19, 3, (now < motion.WheelUntil || motion.MouseDown(2, now)) ? Coral : Ink);
            float stripe = now < motion.WheelUntil ? motion.WheelDirection * 4 : 0;
            Line(g, Ivory, 1f, 450, 105 + stripe, 453, 105 + stripe);
            Line(g, Color.FromArgb(129, 224, 204), 2.3f, 446, 153, 458, 153);
        }

        private static void ShowSkinPrompt(Graphics g)
        {
            Box(g, 108, 91, 216, 43, 9, Ink);
            using (var font = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Ivory))
            using (var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("右键打开设置 · 导入本地皮肤", font, brush, new RectangleF(108, 91, 216, 43), align);
        }

        private void ImportedBody(Graphics g, Pose pose, Motion motion, double now, float bounce, bool guard)
        {
            var dest = new RectangleF(111 - bounce, 1 + bounce * 2, 206 + bounce * 2, 196 - bounce * 2);
            bool laughing = pose == Pose.Laugh && Skin.FrameCount > 0;
            g.DrawImage(laughing ? Skin.Frame(now - motion.LaughAt) : Skin.Idle, dest);
            if (laughing || Skin.Backing == null || Skin.Pupil == null) return;
            // The import tool preserves the upstream 320 x 305 reference canvas.
            float sx = dest.Width / 320, sy = dest.Height / 305;
            float x = dest.X + 137.4f * sx, y = dest.Y + 27.3f * sy;
            g.DrawImage(Skin.Backing, new RectangleF(x, y, 11.1f * sx, 11.9f * sy));
            g.DrawImage(Skin.Pupil, new RectangleF(
                dest.X + (138.4f + (guard ? 0 : gazeX * .30f)) * sx,
                dest.Y + (29.6f + (guard ? 0 : gazeY * .30f)) * sy, 6.2f * sx, 8f * sy));
        }

        private static void Arm(Graphics g, PointF joint, PointF palm, bool left, float strike)
        {
            var elbow = new PointF(joint.X + (left ? -23 : 23), joint.Y + 19);
            var wrist = new PointF(palm.X, palm.Y - 19);
            Color sleeve = Color.FromArgb(230, 169, 66);
            Color glove = Color.FromArgb(150, 103, 44);
            Curve(g, Ink, 22, joint, elbow, wrist, palm);
            Curve(g, sleeve, 17, joint, elbow, wrist, palm);
            Oval(g, palm.X - 15 - strike * 2, palm.Y - 9 + strike * 3,
                31 + strike * 4, 22 - strike * 4, glove, Ink, 2.6f);
            Line(g, sleeve, 1.7f, palm.X - 6, palm.Y + 2, palm.X + 4, palm.Y + 2);
        }

        private static PointF Mix(PointF a, PointF b, float f)
        {
            return new PointF(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }

        public void Draw(Graphics g, int width, int height, Motion motion, double now, double elapsed,
            Point cursor, bool guard)
        {
            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.ScaleTransform(width / (float)Layout.Width, height / (float)Layout.Height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Pose pose = motion.Current(now);
            float step = (float)(1 - Math.Exp(-Math.Min(.2, elapsed) * 24));
            gazeX += ((guard ? 0 : (float)Math.Tanh((cursor.X - 214) / 135.0) * 7) - gazeX) * step;
            gazeY += ((guard ? 0 : (float)Math.Tanh((cursor.Y - 96) / 125.0) * 6) - gazeY) * step;
            bool blink = now % 4.8 > 4.66;
            float pulse = pose == Pose.Laugh ? (float)Math.Sin((now - motion.LaughAt) * 20) * 1.2f : 0;
            float bounce = (float)Math.Sin(now * 2.8) * .52f + motion.Poke(now) * 2.7f + pulse;
            if (Skin != null && Skin.OriginalLayout)
            {
                DrawOriginal(g, width, height, motion, now, step, pose, blink, bounce, guard);
                return;
            }
            if (Skin == null) ShowSkinPrompt(g);
            else ImportedBody(g, pose, motion, now, bounce, guard);
            Mouse(g, motion, now);
            Keyboard(g, motion, now, width, height);
            if (Skin == null)
            {
                if (guard) CompactGuard(g);
                return;
            }
            float left = motion.Left(now), right = motion.Right(now), mouse = motion.MouseReach(now);
            handLeft = Mix(handLeft, Mix(new PointF(122, 200), motion.LeftTarget, left > .11f ? .93f : left * 5), step);
            var rightAim = Mix(new PointF(265, 200), motion.RightTarget, right > .11f ? .93f : right * 5);
            var mouseAim = new PointF(motion.MouseDown(1, now) ? 468 : motion.MouseDown(0, now) ? 440 : 451, 115);
            handRight = Mix(handRight, Mix(rightAim, mouseAim, mouse), step);
            if (!(pose == Pose.Laugh && Skin.FrameCount > 0))
            {
                Arm(g, new PointF(181, 104), handLeft, true, left);
                Arm(g, new PointF(238, 111), handRight, false, Math.Max(right, motion.MouseDown(0, now) || motion.MouseDown(1, now) ? mouse : 0));
            }
            if (pose == Pose.Sleep && !guard)
            {
                using (var font = new Font("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(Slate))
                    g.DrawString("z z", font, brush, 321, 36 - bounce * 4);
            }
            if (guard)
            {
                Box(g, 337, 39, 31, 24, 6, Ink);
                Oval(g, 345, 46, 5, 10, Coral);
                Oval(g, 355, 46, 5, 10, Coral);
            }
        }

        public void Dispose()
        {
            SetSkin(null);
            if (deck != null) deck.Dispose();
            keyFont.Dispose();
            centered.Dispose();
        }
    }
}
