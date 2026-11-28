using System;
using System.Drawing;
using System.Collections.Generic;

namespace NaiwaType
{
    internal enum Pose { Idle, TypingLeft, TypingRight, TypingFast, MouseClick, Laugh, Sleep, Touch }

    internal sealed class Key
    {
        public readonly int Scan;
        public readonly string Label;
        public readonly RectangleF Bounds;
        public readonly bool Left;

        public Key(int scan, string label, float x, float y, float width, bool left)
        {
            Scan = scan; Label = label; Bounds = new RectangleF(x, y, width, 13); Left = left;
        }
    }

    internal static class Layout
    {
        public const int Width = 500, Height = 295;
        public static readonly List<Key> Keys = new List<Key>();
        public static readonly Dictionary<int, int> Index = new Dictionary<int, int>();

        static Layout()
        {
            Row(43, 191, "01 Esc|3B F1|3C F2|3D F3|3E F4|3F F5|40 F6|41 F7|42 F8|43 F9|44 F10|57 F11|58 F12");
            Row(43, 208, "29 ~|02 1|03 2|04 3|05 4|06 5|07 6|08 7|09 8|0A 9|0B 0|0C -|0D =|0E Bk:31");
            Row(43, 224, "0F Tab:23|10 Q|11 W|12 E|13 R|14 T|15 Y|16 U|17 I|18 O|19 P|1A [|1B ]|2B \\:23");
            Row(43, 240, "3A Caps:27|1E A|1F S|20 D|21 F|22 G|23 H|24 J|25 K|26 L|27 ;|28 '|1C Enter:34");
            Row(43, 256, "2A Shift:29|56 ISO:12|2C Z|2D X|2E C|2F V|30 B|31 N|32 M|33 ,|34 .|35 /|36 Shift:37");
            Row(43, 272, "1D Ctrl:24|15B Win:21|38 Alt:23|39 Space:130|138 Alt:23|15C Win:21|15D Menu:21|11D Ctrl:24");
            Row(343, 191, "137 Prt|46 Scr|245 Pse");
            Row(343, 208, "152 Ins|147 Hm|149 Pg↑");
            Row(343, 224, "153 Del|14F End|151 Pg↓");
            Row(361, 256, "148 ↑");
            Row(343, 272, "14B ←|150 ↓|14D →");
            Row(399, 191, "45 Num|135 /|37 *|4A -", 13);
            Row(399, 208, "47 7|48 8|49 9|4E +", 13);
            Row(399, 224, "4B 4|4C 5|4D 6", 13);
            Row(399, 240, "4F 1|50 2|51 3|11C ↵", 13);
            Row(399, 256, "52 0:27|53 .", 13);
        }

        private static void Row(float x, float y, string spec, int standard = 16)
        {
            foreach (string part in spec.Split('|'))
            {
                int separator = part.IndexOf(' ');
                int scan = Convert.ToInt32(part.Substring(0, separator), 16);
                string[] label = part.Substring(separator + 1).Split(':');
                float width = label.Length == 2 ? int.Parse(label[1]) : standard;
                Index.Add(scan, Keys.Count);
                Keys.Add(new Key(scan, label[0], x, y, width, x + width / 2 < 153));
                x += width + 2;
            }
        }
    }

    internal sealed class Motion
    {
        public struct Contact
        {
            public readonly int KeyIndex, MouseButton;
            public readonly double Since;
            public Contact(int keyIndex, int mouseButton, double since)
            { KeyIndex = keyIndex; MouseButton = mouseButton; Since = since; }
            public bool Active { get { return KeyIndex >= 0 || MouseButton >= 0; } }
        }

        public const double TurnAfter = 45;
        private readonly bool[] down = new bool[Layout.Keys.Count];
        private readonly double[] expires = new double[Layout.Keys.Count];
        private readonly double[] strikeTimes = new double[Layout.Keys.Count];
        private readonly bool[] mouseDown = new bool[3];
        private readonly double[] mouseExpires = new double[3];
        private readonly double[] mousePressTimes = new double[3];
        private double leftAt = -10, rightAt = -10, mouseAt = -10, touchAt = -10, laughAt = -20;
        private double rateAt = -10, rate, userAt, lastAction, wheelAt;
        private double pointingAt = -100, pointerSampleAt = -100;
        private int pointerTravel;
        private bool leftFlash, rightFlash, mouseFlash;
        public double LaughDuration = 1.9;
        public PointF LeftTarget = new PointF(120, 206), RightTarget = new PointF(247, 206);
        public double WheelUntil { get; private set; }
        public int WheelDirection { get; private set; }
        public double LaughAt { get { return laughAt; } }
        public bool IsQuiet(double t) { return Current(t) == Pose.Idle || Current(t) == Pose.Sleep; }

        public bool Keyboard(int scan, bool pressed, double t)
        {
            int i;
            if (!Layout.Index.TryGetValue(scan, out i)) return false;
            userAt = t;
            if (!pressed)
            {
                down[i] = false;
                return true;
            }
            lastAction = t;
            bool first = !down[i];
            down[i] = scan != 0x245; // Pause has no break packet.
            expires[i] = t + .075;
            if (first) strikeTimes[i] = t;
            if (first || t - (Layout.Keys[i].Left ? leftAt : rightAt) > .092)
            {
                Key key = Layout.Keys[i];
                PointF target = new PointF(key.Bounds.X + key.Bounds.Width / 2, key.Bounds.Y + 6);
                rate = Math.Min(12, rate * Math.Exp(-(t - rateAt) / .30) + 1);
                rateAt = t;
                if (key.Left) { LeftTarget = target; leftAt = t; leftFlash = true; }
                else { RightTarget = target; rightAt = t; rightFlash = true; }
            }
            return true;
        }

        public void Mouse(int button, bool pressed, double t)
        {
            userAt = t;
            mouseDown[button] = pressed;
            if (!pressed) return;
            mousePressTimes[button] = t;
            lastAction = t;
            mouseExpires[button] = t + .145;
            mouseAt = t;
            mouseFlash = true;
        }

        public void Wheel(int direction, double t)
        {
            WheelUntil = t + .16;
            WheelDirection = direction;
            wheelAt = t;
            lastAction = t;
            mouseAt = userAt = t;
            mouseFlash = true;
        }

        public void Moved(double t) { userAt = t; }

        public void PointerMoved(int dx, int dy, double t)
        {
            Moved(t);
            if (t - pointerSampleAt > .105) pointerTravel = 0;
            pointerSampleAt = t;
            pointerTravel += Math.Abs(dx) + Math.Abs(dy);
            if (pointerTravel < 12) return;
            pointingAt = t;
            pointerTravel = 0;
        }

        public double MouseUseAt(double t)
        {
            double use = Math.Max(pointingAt, mouseAt);
            return use > rightAt && t - use < .66 ? use : double.NegativeInfinity;
        }
#if PROBE
        public bool PointerOnlyPose(double t)
        {
            return pointingAt > mouseAt && t - pointingAt >= .122 &&
                !double.IsNegativeInfinity(MouseUseAt(t)) && !ContactFor(false, t).Active;
        }
#endif
        public void Touch(double t) { touchAt = userAt = lastAction = t; }
        public void Laugh(double t) { laughAt = userAt = lastAction = t; }
        public void StopLaugh() { laughAt = -100; }
        public bool KeyDown(int i, double t) { return down[i] || t < expires[i]; }
        public bool MouseDown(int i, double t) { return mouseDown[i] || t < mouseExpires[i]; }

        public int ActiveMouseButton(double t)
        {
            int selected = t < WheelUntil ? 3 : -1;
            double latest = selected < 0 ? double.NegativeInfinity : wheelAt;
            for (int i = 0; i < mouseDown.Length; i++)
            {
                if (!MouseDown(i, t) || mousePressTimes[i] <= latest) continue;
                latest = mousePressTimes[i];
                selected = i;
            }
            return selected;
        }

        public Contact ContactFor(bool left, double t, bool includeMouse = true)
        {
            double since = double.NegativeInfinity;
            int index = -1;
            for (int i = 0; i < Layout.Keys.Count; i++)
            {
                if (Layout.Keys[i].Left != left || !KeyDown(i, t) || strikeTimes[i] < since) continue;
                index = i;
                since = strikeTimes[i];
            }
            if (!left && includeMouse)
            {
                int button = -1;
                for (int i = 0; i < mouseDown.Length; i++)
                {
                    if (!MouseDown(i, t) || mousePressTimes[i] < since) continue;
                    button = i;
                    since = mousePressTimes[i];
                }
                if (t < WheelUntil && wheelAt >= since) return new Contact(-1, 3, wheelAt);
                if (button >= 0) return new Contact(-1, button, since);
            }
            return new Contact(index, -1, since);
        }

        public bool SideIdle(double t)
        {
            return t - lastAction >= TurnAfter && !ContactFor(true, t).Active && !ContactFor(false, t).Active;
        }

        public void Reset(double t)
        {
            Array.Clear(down, 0, down.Length);
            Array.Clear(expires, 0, expires.Length);
            Array.Clear(strikeTimes, 0, strikeTimes.Length);
            Array.Clear(mouseDown, 0, mouseDown.Length);
            Array.Clear(mouseExpires, 0, mouseExpires.Length);
            Array.Clear(mousePressTimes, 0, mousePressTimes.Length);
            leftAt = rightAt = mouseAt = touchAt = rateAt = -100;
            rate = WheelUntil = 0;
            pointingAt = pointerSampleAt = -100;
            pointerTravel = 0;
            leftFlash = rightFlash = mouseFlash = false;
            userAt = lastAction = t;
        }

        private static float Strike(double age)
        {
            if (age < 0 || age > .145) return 0;
            return (float)(age < .040 ? .40 + .60 * age / .040 : Math.Pow((.145 - age) / .105, 1.5));
        }

        public float Left(double t) { return leftFlash ? .72f + .28f * Strike(t - leftAt) : Strike(t - leftAt); }
        public float Right(double t) { return rightFlash ? .72f + .28f * Strike(t - rightAt) : Strike(t - rightAt); }
        public float MouseReach(double t)
        {
            return mouseFlash ? 1f : (float)Math.Max(0, Math.Min(1, (1.15 - (t - mouseAt)) * 5));
        }
        public float Poke(double t)
        {
            double age = t - touchAt;
            return age > .65 ? 0 : (float)(Math.Exp(-age * 6) * Math.Sin(age * 24));
        }
        public void Presented(double now)
        {
            leftFlash = rightFlash = mouseFlash = false;
            for (int i = 0; i < down.Length; i++)
                if (!down[i] && now >= expires[i]) { strikeTimes[i] = 0; expires[i] = 0; }
            for (int i = 0; i < mouseDown.Length; i++)
                if (!mouseDown[i] && now >= mouseExpires[i]) { mousePressTimes[i] = 0; mouseExpires[i] = 0; }
        }
        public Pose Current(double t)
        {
            if (t - laughAt < LaughDuration) return Pose.Laugh;
            if (t - touchAt < .56) return Pose.Touch;
            if (t - mouseAt < .17) return Pose.MouseClick;
            if (rate * Math.Exp(-(t - rateAt) / .30) > 4.1) return Pose.TypingFast;
            if (t - Math.Max(leftAt, rightAt) < .15)
                return leftAt >= rightAt ? Pose.TypingLeft : Pose.TypingRight;
            return t - userAt > 80 ? Pose.Sleep : Pose.Idle;
        }
    }
}
