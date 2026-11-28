using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NaiwaType
{
    internal sealed class OriginalFootReach : IDisposable
    {
        // The upper rows include the original flank and pelvis above the leg crease.
        private static readonly float[] Rows = { 386, 409, 432, 455, 480, 512, 546, 579, 602, 622, 638 };
        private static readonly float[] Mid = { 261, 260, 257, 254, 253, 254, 259, 261, 269, 302, 305 };
        private static readonly float[] Inside = { 203, 198, 199, 199, 212, 220, 230, 240, 234, 232, 234 };
        private static readonly float[] Outside = { 325, 322, 315, 307, 302, 297, 294, 292, 321, 351, 352 };
        private const int Width = Layout.Width, Height = Layout.Height;
        private const int SourceWidth = 384, SourceHeight = 640;
        private readonly Bitmap layer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        private readonly int[] art = new int[SourceWidth * SourceHeight], pixels = new int[Width * Height];
        private readonly PointF[] center = new PointF[Rows.Length];
        private readonly PointF[] source = new PointF[2 * Rows.Length], target = new PointF[2 * Rows.Length];
        private PointF from, goal, toe;
        private double started;
        private int button = -1;
        private float amount, amountAtStart;
        public int LandedButton { get; private set; }
        public float Amount { get { return amount; } }
        public float ApproachOffset { get { return 101 * Smooth(amount * 1.32f); } }
        public float StepLift { get { return 4 * 4 * amount * (1 - amount); } }

        public OriginalFootReach(Bitmap sprite)
        {
            using (sprite)
            {
                if (sprite.Size != new Size(SourceWidth, SourceHeight)) throw new ArgumentException("脚部素材尺寸不符。");
                using (var converted = new Bitmap(SourceWidth, SourceHeight, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(converted)) g.DrawImageUnscaled(sprite, 0, 0);
                    var data = converted.LockBits(new Rectangle(0, 0, SourceWidth, SourceHeight),
                        ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    try { Marshal.Copy(data.Scan0, art, 0, art.Length); }
                    finally { converted.UnlockBits(data); }
                }
            }
            Reset();
        }

        public void Reset()
        {
            button = LandedButton = -1;
            amount = amountAtStart = 0;
        }

        private static float Smooth(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        public void Advance(int input, double now, PointF rest, PointF hit)
        {
            if (amount <= 0) toe = rest;
            if (button != input)
            {
                from = toe;
                goal = hit;
                started = now;
                amountAtStart = amount;
                button = input;
            }
            LandedButton = -1;
            if (amountAtStart <= 0 && button < 0) { amount = 0; return; }
            float t = Math.Max(0, Math.Min(1, (float)((now - started) / (button >= 0 ? .094 : .205))));
            float progress = Smooth(t);
            amount = amountAtStart + ((button >= 0 ? 1 : 0) - amountAtStart) * progress;
            toe = Mix(from, button >= 0 ? goal : rest, progress);
            toe.Y -= 17 * 4 * progress * (1 - progress);
            if (button >= 0 && t >= 1) LandedButton = button;
        }

        private static PointF Mix(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        public void Draw(Graphics g, PointF hip, uint hipTone)
        {
            if (amount <= .026f || toe.X - hip.X < 10) return;
            var ankle = new PointF(toe.X - 15, toe.Y + 7);
            var knee = new PointF(hip.X + (toe.X - hip.X) * .54f, Math.Max(hip.Y + 26, toe.Y + 16));
            var thighControl = new PointF(hip.X + (knee.X - hip.X) * .17f, knee.Y - 11);
            var shinControl = new PointF(knee.X + (ankle.X - knee.X) * .57f, knee.Y - 1);
            for (int i = 0; i <= 5; i++)
            {
                float t = i / 5f;
                center[i] = Mix(Mix(hip, thighControl, t), Mix(thighControl, knee, t), t);
            }
            for (int i = 6; i <= 8; i++)
            {
                float t = (i - 5) / 3f;
                center[i] = Mix(Mix(knee, shinControl, t), Mix(shinControl, ankle, t), t);
            }
            center[9] = toe;
            center[10] = new PointF(toe.X + 4, toe.Y - 4);

            for (int i = 0; i < Rows.Length; i++)
            {
                PointF a = center[Math.Max(0, i - 1)], b = center[Math.Min(Rows.Length - 1, i + 1)];
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float length = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
                for (int j = 0; j < 2; j++)
                {
                    int k = 2 * i + j;
                    float u = j == 0 ? Inside[i] : Outside[i];
                    source[k] = new PointF(u, Rows[i]);
                    // Turn the outside edge down as the leg extends sideways.
                    float offset = (u - Mid[i]) * (i >= 8 ? .34f : .49f);
                    target[k] = new PointF(center[i].X + offset * dy / length, center[i].Y - offset * dx / length);
                }
            }

            Array.Clear(pixels, 0, pixels.Length);
            for (int i = 0; i < target.Length - 2; i += 2)
            {
                Paint(i, i + 1, i + 2, hipTone);
                Paint(i + 2, i + 1, i + 3, hipTone);
            }
            var packed = layer.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(pixels, 0, packed.Scan0, pixels.Length); }
            finally { layer.UnlockBits(packed); }
            g.DrawImage(layer, new Rectangle(0, 0, Width, Height));
        }

        private void Paint(int i, int j, int k, uint hipTone)
        {
            PointF a = target[i], b = target[j], c = target[k];
            PointF u = source[i], v = source[j], w = source[k];
            float bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y;
            float det = bx * cy - by * cx;
            if (Math.Abs(det) < .001f) return;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
            int x1 = Math.Min(Width, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
            int y1 = Math.Min(Height, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    float dx = x + .5f - a.X, dy = y + .5f - a.Y;
                    float s = (dx * cy - dy * cx) / det, t = (bx * dy - by * dx) / det;
                    if (s < 0 || t < 0 || s + t > 1) continue;
                    float sx = u.X + (v.X - u.X) * s + (w.X - u.X) * t;
                    float sy = u.Y + (v.Y - u.Y) * s + (w.Y - u.Y) * t;
                    int ix = (int)sx, iy = (int)sy;
                    int h = (int)((sx - ix) * 256), vert = (int)((sy - iy) * 256);
                    int p = iy * SourceWidth + ix;
                    uint pixel = Blend(Blend((uint)art[p], (uint)art[p + 1], h),
                        Blend((uint)art[p + SourceWidth], (uint)art[p + SourceWidth + 1], h), vert);
                    if (hipTone != 0 && sy < 503)
                    {
                        int alpha = (int)(pixel >> 24);
                        uint bodyColor = Blend(0, hipTone, (alpha * 256 + 127) / 255);
                        float match = .38f * (1 - Smooth((sy - 418) / 85));
                        pixel = (pixel & 0xff000000u) | (Blend(pixel, bodyColor, (int)(256 * match)) & 0x00ffffffu);
                    }
                    if (sy < 447) pixel = Blend(0, pixel, (int)(256 * Smooth((sy - 386) / 61)));
                    if (pixel >> 24 > 8) pixels[y * Width + x] = (int)pixel;
                }
        }

        private static uint Blend(uint a, uint b, int weight)
        {
            const uint mask = 0x00ff00ff;
            uint t = (uint)weight, s = 256 - t;
            return ((((a & mask) * s + (b & mask) * t) >> 8) & mask) |
                ((((a >> 8) & mask) * s + ((b >> 8) & mask) * t) & 0xff00ff00);
        }

        public void Dispose() { layer.Dispose(); }
    }
}

