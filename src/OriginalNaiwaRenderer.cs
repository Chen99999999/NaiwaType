using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaType
{
    internal sealed partial class CharacterRenderer
    {
        private static readonly Color CompactDeck = Color.FromArgb(199, 185, 159);
        private static readonly PointF CompactLeftRest = new PointF(196, 155);
        private static readonly PointF CompactRightRest = new PointF(276, 161);
        private static readonly Color HandLight = Color.FromArgb(241, 183, 50);
        private static readonly Color HandShadow = Color.FromArgb(181, 118, 34);
        private const float MouseSize = .88f;
        private static readonly PointF MousePivot = new PointF(50, 187);
        internal static readonly PointF MouseAxis = new PointF(0, -1);
        private const float BodyCenter = 241, BodySize = 290, ComfortReach = 55;
        private static readonly PointF FrontLeftRest = new PointF(208, 157);
        private static readonly PointF FrontRightRest = new PointF(267, 159);
        private float mouseLean;
        private float frontShiftX, frontShiftY, frontMouseGrip, frontMousePress;
        private readonly ArmTravel leftTravel = new ArmTravel();
        private readonly ArmTravel rightTravel = new ArmTravel();

        private sealed class ArmTravel
        {
            private PointF origin, position, goal;
            private double start, duration, previousPress;
            private float lift;
            private bool touching;
            private int key, button;

            public void Reset(PointF rest)
            {
                origin = position = goal = rest;
                touching = false;
                key = button = -1;
                previousPress = double.NegativeInfinity;
                start = double.NegativeInfinity;
                duration = .14;
                lift = 0;
            }

            public PointF Update(Motion.Contact contact, PointF rest, double now)
            {
                bool active = contact.Active;
                if (active != touching || contact.KeyIndex != key || contact.MouseButton != button)
                {
                    origin = position;
                    goal = active ? CompactContact(contact) : rest;
                    key = contact.KeyIndex;
                    button = contact.MouseButton;
                    touching = active;
                    start = active ? Math.Max(now - .016, contact.Since) : now;
                    float dx = goal.X - origin.X, dy = goal.Y - origin.Y;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                    bool rapid = active && contact.Since - previousPress < .072;
                    if (active)
                    {
                        previousPress = contact.Since;
                        if (button >= 0)
                        {
                            duration = .027 + Math.Min(.064, distance * .00048);
                            // On approach, lift clear of the mouse shell. A short change of button stays close to it.
                            lift = Math.Min(12, Math.Max(0, (distance - 15) * .093f));
                        }
                        else
                        {
                            duration = rapid ? .024 + Math.Min(.009, distance * .00007) : .026 + Math.Min(.023, distance * .00016);
                            lift = Math.Min(rapid ? 4f : 8f, Math.Max(0, (distance - 20) * .083f));
                        }
                    }
                    else
                    {
                        duration = .112 + Math.Min(.055, distance * .00038);
                        lift = Math.Min(6, distance * .065f);
                    }
                }
                else if (!active) goal = rest;
                float t = (float)Math.Max(0, Math.Min(1, (now - start) / duration));
                float progress = active ? t * t * (3 - 2 * t) : 1 - (1 - t) * (1 - t) * (1 - t);
                position = Mix(origin, goal, progress);
                position.Y -= lift * 4 * progress * (1 - progress);
                return position;
            }
        }

        private static Matrix CompactKeyboardMatrix()
        {
            var matrix = new Matrix(.72f, 0, 0, .76f, 87 - 29 * .72f, 151 - 181 * .76f);
            matrix.RotateAt(2.4f, new PointF(245, 191), MatrixOrder.Append);
            return matrix;
        }

        private static void TransformCompactKeyboard(Graphics g)
        {
            using (var matrix = CompactKeyboardMatrix()) g.MultiplyTransform(matrix);
        }

        private static Matrix CompactMouseMatrix()
        {
            var matrix = new Matrix();
            matrix.Translate(-MousePivot.X, -MousePivot.Y, MatrixOrder.Append);
            matrix.Scale(MouseSize, MouseSize, MatrixOrder.Append);
            // Keep the previous outer-shell center when mirroring its length.
            matrix.Translate(445, 177.24f, MatrixOrder.Append);
            return matrix;
        }

        internal static PointF CompactMousePoint(float x, float y)
        {
            var points = new[] { new PointF(x, y) };
            using (var transform = CompactMouseMatrix()) transform.TransformPoints(points);
            return points[0];
        }

        internal static PointF CompactContact(Motion.Contact contact)
        {
            if (contact.MouseButton >= 0)
            {
                return CompactMousePoint(MouseButtonX(contact.MouseButton), contact.MouseButton >= 2 ? 165 : 169.5f);
            }
            Key key = Layout.Keys[contact.KeyIndex];
            var point = new[] { new PointF(key.Bounds.X + key.Bounds.Width / 2, key.Bounds.Y + 7.5f) };
            using (var transform = CompactKeyboardMatrix()) transform.TransformPoints(point);
            return point[0];
        }

        private static float MouseButtonX(int button)
        {
            return button == 0 ? 37.5f : button == 1 ? 61.5f : 49.5f;
        }

        internal static float MousePalmOffset(int button)
        {
            return button < 0 ? 0 : (MouseButtonX(button) - MousePivot.X) * MouseSize;
        }

        internal static Bitmap ExtractPalm(Bitmap idle)
        {
            // Trace just the original near-side hand and a short length of the wrist.
            var bounds = new Rectangle(112, 131, 33, 35);
            var result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
            PointF[] edge = { new PointF(1, 15), new PointF(9, 10), new PointF(9, 6),
                new PointF(5, 2), new PointF(12, 1), new PointF(24, 7), new PointF(32, 9),
                new PointF(32, 23), new PointF(24, 27), new PointF(13, 34), new PointF(6, 33),
                new PointF(4, 29), new PointF(1, 25), new PointF(2, 21) };
            using (var g = Graphics.FromImage(result))
            using (var path = new GraphicsPath())
            using (var texture = new TextureBrush(idle))
            {
                path.AddClosedCurve(edge, .28f);
                texture.TranslateTransform(-bounds.X, -bounds.Y);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(texture, path);
            }
            return result;
        }

        private static void CompactMouse(Graphics g, Motion motion, double now, int landedButton = -1, float pressure = 0)
        {
            var state = g.Save();
            using (var transform = CompactMouseMatrix()) g.MultiplyTransform(transform);
            Color dark = Color.FromArgb(101, 85, 63);
            Box(g, 23, 151, 54, 76, 23, dark);
            Box(g, 24.5f, 147, 51, 75, 23, Color.FromArgb(234, 223, 204), dark, 1.8f);
            Box(g, 28, 152 + (landedButton == 0 ? 2f * pressure : 0), 19, 35, 9, motion.MouseDown(0, now) ? Color.FromArgb(255, 196, 72) : Ivory);
            Box(g, 52, 152 + (landedButton == 1 ? 2f * pressure : 0), 19, 35, 9, motion.MouseDown(1, now) ? Color.FromArgb(255, 196, 72) : Ivory);
            Box(g, 46, 157, 7, 16, 3, motion.MouseDown(2, now) || now < motion.WheelUntil ? Coral : dark);
            float scroll = now < motion.WheelUntil ? motion.WheelDirection * 3 : 0;
            Line(g, Ivory, 1f, 48, 165 + scroll, 51, 165 + scroll);
            g.Restore(state);
        }

        private void OriginalEye(Graphics g, RectangleF dest, bool blink, bool guard)
        {
            float scale = dest.Width / 320;
            var eye = new RectangleF(dest.X + 137.4f * scale, dest.Y + 27.3f * scale,
                11.1f * scale, 11.9f * scale);
            if (blink)
            {
                using (var fill = new LinearGradientBrush(eye, Color.FromArgb(245, 199, 76), Color.FromArgb(217, 151, 39), 45))
                    g.FillEllipse(fill, eye);
                Curve(g, Color.FromArgb(106, 82, 36), .75f,
                    new PointF(eye.Left + 2 * scale, eye.Top + 6 * scale),
                    new PointF(eye.Left + 4 * scale, eye.Top + 9 * scale),
                    new PointF(eye.Left + 7 * scale, eye.Top + 9 * scale),
                    new PointF(eye.Right - 2 * scale, eye.Top + 6 * scale));
                return;
            }
            if (guard || Skin.Backing == null || Skin.Pupil == null) return;
            var saved = g.Save();
            using (var shape = new GraphicsPath())
            {
                shape.AddEllipse(eye);
                g.SetClip(shape, CombineMode.Intersect);
                g.DrawImage(Skin.Backing, eye);
                g.DrawImage(Skin.Pupil, new RectangleF(dest.X + (138.4f + gazeX * .22f) * scale,
                    dest.Y + (29.6f + gazeY * .19f) * scale, 6.2f * scale, 8f * scale));
            }
            g.Restore(saved);
        }

        private void OriginalArm(Graphics g, PointF shoulder, PointF wrist, float strike, bool farther)
        {
            float dx = wrist.X - shoulder.X, dy = wrist.Y - shoulder.Y;
            float length = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
            float nx = -dy / length, ny = dx / length;
            float root = farther ? 7.8f : 11f;
            float tip = farther ? 4.5f : 5.7f;
            var elbow = new PointF(shoulder.X + dx * .43f, shoulder.Y + dy * .60f + 5);
            var guide = new PointF(wrist.X - dx * .18f, wrist.Y - dy * .12f);
            var a = new PointF(shoulder.X + nx * root, shoulder.Y + ny * root);
            var b = new PointF(wrist.X + nx * tip, wrist.Y + ny * tip);
            var c = new PointF(wrist.X - nx * tip, wrist.Y - ny * tip);
            var d = new PointF(shoulder.X - nx * root, shoulder.Y - ny * root);
            using (var outline = new GraphicsPath())
            using (var shade = new LinearGradientBrush(
                new PointF(elbow.X - nx * 11, elbow.Y - ny * 11),
                new PointF(elbow.X + nx * 11, elbow.Y + ny * 11),
                farther ? Color.FromArgb(216, 155, 38) : HandLight, HandShadow))
            {
                outline.AddBezier(a, new PointF(elbow.X + nx * root, elbow.Y + ny * root),
                    new PointF(guide.X + nx * tip, guide.Y + ny * tip), b);
                outline.AddLine(b, c);
                outline.AddBezier(c, new PointF(guide.X - nx * tip, guide.Y - ny * tip),
                    new PointF(elbow.X - nx * root, elbow.Y - ny * root), d);
                outline.CloseFigure();
                shade.WrapMode = WrapMode.TileFlipX;
                g.FillPath(shade, outline);
            }
            var saved = g.Save();
            g.TranslateTransform(wrist.X, wrist.Y);
            g.RotateTransform(farther ? -66 : -92);
            float size = farther ? 16 : 20;
            g.DrawImage(Skin.Palm, new RectangleF(-size * .58f, -size * .51f, size + strike * 1.5f, size));
            g.Restore(saved);
        }

        private static PointF Reach(PointF shoulder, PointF aim, float maxLength)
        {
            float dx = aim.X - shoulder.X, dy = aim.Y - shoulder.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            return length <= maxLength ? aim : new PointF(shoulder.X + dx * maxLength / length, shoulder.Y + dy * maxLength / length);
        }

        private void DrawOriginal(Graphics g, int width, int height, Motion motion, double now,
            float step, Pose pose, bool blink, float bounce, bool guard)
        {
            if (Skin.Front != null)
            {
                DrawFront(g, width, height, motion, now, step, pose, blink, bounce, guard);
                return;
            }
            if (Skin.Foot != null && !(pose == Pose.Laugh && Skin.FrameCount > 0))
            {
                DrawOriginalFootSkin(g, width, height, motion, now, pose, blink, bounce, guard);
                return;
            }
            if (Skin.Foot != null) Skin.Foot.Reset();
            bool laughing = pose == Pose.Laugh && Skin.FrameCount > 0;
            float mouse = laughing ? 0 : motion.MouseReach(now);
            mouseLean += (32 * mouse - mouseLean) * step;
            float scale = .99f + .006f * bounce;
            var dest = new RectangleF(91 - bounce + mouseLean, 21 - bounce + mouseLean * .12f, 320 * scale, 305 * scale);
            var clip = g.Save();
            g.SetClip(new Rectangle(0, 0, Layout.Width, 175), CombineMode.Intersect);
            if (laughing)
            {
                double age = now - motion.LaughAt;
                float blend = (float)Math.Min(1, age / .52);
                blend = blend * blend * (3 - 2 * blend);
                float laughScale = scale + (.54f - scale) * blend;
                var front = new RectangleF(91 + 68 * blend, 21 - 26 * blend, 320 * laughScale, 305 * laughScale);
                g.DrawImage(Skin.Frame(age), front);
            }
            else
            {
                g.DrawImage(Skin.Idle, dest);
                OriginalEye(g, dest, blink || pose == Pose.Sleep, guard);
            }
            g.Restore(clip);
            CompactMouse(g, motion, now);
            Keyboard(g, motion, now, width, height);

            if (!laughing)
            {
                PointF leftJoint = new PointF(dest.X + 116 * scale, dest.Y + 113 * scale);
                PointF rightJoint = new PointF(dest.X + 181 * scale, dest.Y + 110 * scale);
                var goals = new[] { motion.LeftTarget, motion.RightTarget };
                using (var matrix = CompactKeyboardMatrix()) matrix.TransformPoints(goals);
                float left = motion.Left(now), right = motion.Right(now);
                var a = Reach(leftJoint, new PointF(goals[0].X, goals[0].Y - 6), 115);
                var b = Reach(rightJoint, new PointF(goals[1].X, goals[1].Y - 6), 143);
                var mouseAim = CompactMousePoint(motion.MouseDown(1, now) ? 59 : motion.MouseDown(0, now) ? 39 : 49, 172);
                handLeft = Mix(handLeft, Mix(CompactLeftRest, a, Math.Min(1, left * 3)), step);
                handRight = Mix(handRight, Mix(Mix(CompactRightRest, b, Math.Min(1, right * 3)), mouseAim, mouse), step);
                OriginalArm(g, leftJoint, handLeft, left, true);
                OriginalArm(g, rightJoint, handRight, Math.Max(right, mouse), false);
            }
            if (guard) CompactGuard(g);
        }

        internal int TrialHandsLanded { get; private set; }

        private void DrawOriginalFootSkin(Graphics g, int width, int height, Motion motion, double now,
            Pose pose, bool blink, float bounce, bool guard)
        {
            var foot = Skin.Foot;
            if (guard) foot.Reset();
            else
            {
                int button = motion.ActiveMouseButton(now);
                foot.Advance(button, now, new PointF(274, 166),
                    button >= 0 ? CompactContact(new Motion.Contact(-1, button, now)) : PointF.Empty);
            }

            float scale = .99f + .006f * bounce;
            var dest = new RectangleF(91 - bounce + foot.ApproachOffset, 21 - bounce - foot.StepLift,
                320 * scale, 305 * scale);
            var joints = new[] { new PointF(dest.X + 119 * scale, dest.Y + 110 * scale),
                new PointF(dest.X + 183 * scale, dest.Y + 111 * scale),
                new PointF(dest.X + 177 * scale, dest.Y + 122 * scale) };
            using (var lean = FrontLean(dest, 0, foot.Amount * 6.5f))
            {
                lean.TransformPoints(joints);
                CompactMouse(g, motion, now, foot.LandedButton, foot.LandedButton >= 0 ? 1 : 0);
                foot.Draw(g, joints[2], 0);
                var state = g.Save();
                g.SetClip(new Rectangle(0, 0, Layout.Width, 175), CombineMode.Intersect);
                g.MultiplyTransform(lean);
                g.DrawImage(Skin.Idle, dest);
                OriginalEye(g, dest, blink || pose == Pose.Sleep, guard);
                g.Restore(state);
            }

            var left = guard ? new Motion.Contact(-1, -1, 0) : motion.ContactFor(true, now, false);
            var right = guard ? new Motion.Contact(-1, -1, 0) : motion.ContactFor(false, now, false);
            float relaxed = foot.ApproachOffset * .72f;
            PointF leftTip = leftTravel.Update(left, new PointF(CompactLeftRest.X + relaxed, CompactLeftRest.Y), now);
            PointF rightTip = rightTravel.Update(right, new PointF(CompactRightRest.X + relaxed, CompactRightRest.Y), now);
            bool leftLanded = left.Active && NearContact(leftTip, CompactContact(left));
            bool rightLanded = right.Active && NearContact(rightTip, CompactContact(right));
            TrialHandsLanded = (leftLanded ? 1 : 0) | (rightLanded ? 2 : 0);
            Keyboard(g, motion, now, width, height, leftLanded ? -1 : left.KeyIndex, rightLanded ? -1 : right.KeyIndex);
            OriginalArm(g, joints[0], leftTip, leftLanded ? .65f : 0, true);
            OriginalArm(g, joints[1], rightTip, rightLanded ? .65f : 0, false);
            if (guard) CompactGuard(g);
        }

        private void DrawFront(Graphics g, int width, int height, Motion motion, double now,
            float step, Pose pose, bool blink, float bounce, bool guard)
        {
            bool laugh = pose == Pose.Laugh && Skin.FrameCount > 0;
            if (laugh || motion.SideIdle(now))
            {
                leftTravel.Reset(FrontLeftRest);
                rightTravel.Reset(FrontRightRest);
                if (Skin.Foot != null) Skin.Foot.Reset();
                TrialHandsLanded = 0;
                frontShiftX = frontShiftY = frontMouseGrip = frontMousePress = 0;
                var side = laugh ? new RectangleF(149, -6, 184, 175) : new RectangleF(92, 21 - bounce, 305, 291);
                var trim = g.Save();
                g.SetClip(new Rectangle(0, 0, Layout.Width, 176), CombineMode.Intersect);
                g.DrawImage(laugh ? Skin.Frame(now - motion.LaughAt) : Skin.Idle, side);
                if (!laugh) OriginalEye(g, side, blink || pose == Pose.Sleep, guard);
                g.Restore(trim);
                CompactMouse(g, motion, now);
                Keyboard(g, motion, now, width, height);
                if (guard) CompactGuard(g);
                return;
            }
            var left = guard ? new Motion.Contact(-1, -1, 0) : motion.ContactFor(true, now);
            var foot = Skin.Foot;
            int footButton = guard || foot == null ? -1 : motion.ActiveMouseButton(now);
            if (foot != null)
            {
                if (guard) foot.Reset();
                else foot.Advance(footButton, now, new PointF(276, 166),
                    footButton >= 0 ? CompactContact(new Motion.Contact(-1, footButton, now)) : PointF.Empty);
            }
            var rightInput = guard ? new Motion.Contact(-1, -1, 0) : motion.ContactFor(false, now, foot == null);
            var right = rightInput;
            double restingSince = guard || foot != null ? double.NegativeInfinity : motion.MouseUseAt(now);
            if (!right.Active && !double.IsNegativeInfinity(restingSince))
                right = new Motion.Contact(-1, 0, restingSince);
            PointF leftContact = left.Active ? CompactContact(left) : FrontLeftRest;
            PointF rightContact = right.Active ? CompactContact(right) : FrontRightRest;
            PointF shift = ReachPosture(left.Active, leftContact, right.Active, rightContact, right.MouseButton >= 0);
            float weight = Math.Min(1, step * (left.Active || right.Active ? 1.16f : .62f));
            frontShiftX += (shift.X - frontShiftX) * weight;
            frontShiftY += (shift.Y - frontShiftY) * weight;
            frontMouseGrip += ((right.MouseButton >= 0 ? 1 : 0) - frontMouseGrip) * Math.Min(1, 1.13f * step);
            float approach = foot == null ? 0 : foot.ApproachOffset;
            float stepLift = foot == null ? 0 : foot.StepLift;
            var dest = FrontBody(new PointF(frontShiftX + approach, frontShiftY - bounce * 1.5f - stepLift));
            // The free hands follow the weight shift. Active fingers retain the desk-space key target.
            float relaxedTravel = approach * .72f;
            float handLift = stepLift * .48f;
            PointF leftTip = leftTravel.Update(left,
                new PointF(FrontLeftRest.X + frontShiftX * .8f + relaxedTravel, FrontLeftRest.Y - handLift), now);
            PointF rightTip = rightTravel.Update(right,
                new PointF(FrontRightRest.X + frontShiftX * .8f + relaxedTravel, FrontRightRest.Y - handLift), now);
            var shoulders = new[] { FrontPose.Shoulder(dest, true), FrontPose.Shoulder(dest, false) };
            float footLean = foot == null ? 0 : foot.Amount * 6.5f;
            var hip = new[] { new PointF(dest.X + dest.Width * .613f, dest.Y + 131) };
            using (var lean = FrontLean(dest, frontShiftX, footLean))
            {
                lean.TransformPoints(shoulders);
                lean.TransformPoints(hip);
                if (foot != null)
                {
                    CompactMouse(g, motion, now, foot.LandedButton, foot.LandedButton >= 0 ? 1 : 0);
                    foot.Draw(g, hip[0], Skin.Front.HipTone);
                }
                var clipped = g.Save();
                g.SetClip(new Rectangle(0, 0, Layout.Width, 176), CombineMode.Intersect);
                g.MultiplyTransform(lean);
                Skin.Front.DrawBody(g, dest);
                FrontEyes(g, dest, blink, guard);
                g.Restore(clipped);
            }
            bool leftLanded = left.Active && NearContact(leftTip, leftContact);
            bool rightLanded = right.Active && NearContact(rightTip, rightContact);
            TrialHandsLanded = (leftLanded ? 1 : 0) | (rightLanded && rightInput.KeyIndex >= 0 ? 2 : 0);
            bool mousePressed = rightLanded && rightInput.MouseButton >= 0;
            frontMousePress += ((mousePressed ? 1 : 0) - frontMousePress) * Math.Min(1, step * (mousePressed ? 1.85f : 1.08f));
            if (foot == null) CompactMouse(g, motion, now, mousePressed ? rightInput.MouseButton : -1, frontMousePress);
            Keyboard(g, motion, now, width, height, leftLanded ? -1 : left.KeyIndex, rightLanded ? -1 : right.KeyIndex);
            if (leftLanded) PalmShadow(g, leftTip);
            if (rightLanded) PalmShadow(g, rightTip);
            Skin.Front.DrawHands(g, shoulders[0], shoulders[1], leftTip, rightTip,
                frontMouseGrip, MouseAxis, MousePalmOffset(right.MouseButton), frontMousePress);
            if (guard) CompactGuard(g);
        }

        internal static RectangleF FrontBody(PointF shift)
        {
            return new RectangleF(BodyCenter - BodySize / 2 + shift.X, 3 + shift.Y, BodySize, BodySize);
        }

        internal static Matrix FrontLean(RectangleF sprite, float side, float footLean = 0)
        {
            var matrix = new Matrix();
            matrix.RotateAt(side * .10f - footLean, new PointF(sprite.X + sprite.Width * .50f, sprite.Y + 142));
            return matrix;
        }

        internal static PointF ReachPosture(bool left, PointF leftContact, bool right, PointF rightContact, bool usingMouse = false)
        {
            // Keep the body still for keys within reach. If both hands are stretched, balance the two reaches.
            var body = FrontBody(PointF.Empty);
            float leftToCenter = BodyCenter - FrontPose.Shoulder(body, true).X;
            float rightToCenter = BodyCenter - FrontPose.Shoulder(body, false).X;
            float low = BodyCenter - 180, high = BodyCenter + 180;
            if (left)
            {
                float ideal = leftContact.X + leftToCenter;
                low = Math.Max(low, ideal - ComfortReach);
                high = Math.Min(high, ideal + ComfortReach);
            }
            if (right)
            {
                float ideal = rightContact.X + rightToCenter;
                low = Math.Max(low, ideal - ComfortReach);
                high = Math.Min(high, ideal + ComfortReach);
            }
            float center = low <= high ? Math.Max(low, Math.Min(high, BodyCenter)) : (low + high) / 2;
            float farY = Math.Max(left ? leftContact.Y : 0, right ? rightContact.Y : 0);
            return new PointF(Math.Max(-56, Math.Min(usingMouse && !left ? 72 : 56, center - BodyCenter)),
                Math.Max(0, Math.Min(15, (farY - 186) * .39f)));
        }

        private static bool NearContact(PointF tip, PointF contact)
        {
            return Math.Abs(tip.X - contact.X) + Math.Abs(tip.Y - contact.Y) <= 3.4f;
        }

        private static void PalmShadow(Graphics g, PointF tip)
        {
            Oval(g, tip.X - 10, tip.Y - 2, 22, 7, Color.FromArgb(45, 72, 48, 25));
            Oval(g, tip.X - 6, tip.Y - 1, 15, 4, Color.FromArgb(52, 67, 44, 23));
        }

        private void FrontEyes(Graphics g, RectangleF dest, bool blink, bool guard)
        {
            if (guard) return;
            foreach (float x in new[] { .435f, .561f })
            {
                float px = dest.X + dest.Width * x, py = dest.Y + dest.Height * .098f;
                if (blink)
                {
                    Oval(g, px - 6.4f, py - 7.2f, 12.8f, 14.4f, Color.FromArgb(234, 188, 72));
                    Curve(g, Color.FromArgb(137, 100, 41), .9f, new PointF(px - 5, py),
                        new PointF(px - 2, py + 3), new PointF(px + 2, py + 3), new PointF(px + 5, py));
                }
                else Skin.Front.DrawEye(g, dest, x, .098f, gazeX * .15f, gazeY * .13f);
            }
        }

        private static void CompactGuard(Graphics g)
        {
            Box(g, 372, 56, 26, 19, 5, Color.FromArgb(91, 76, 53));
            Line(g, Ivory, 2f, 382, 62, 382, 69);
            Line(g, Ivory, 2f, 388, 62, 388, 69);
        }
    }
}
