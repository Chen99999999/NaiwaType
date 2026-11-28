using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NaiwaType
{
    internal sealed class FrontPose : IDisposable
    {
        private const int Art = 448, W = Layout.Width, H = Layout.Height;
        private const int Subdivision = 4, Segments = 9;
        private const int Rings = Segments * Subdivision + 1;
        private static readonly PointF[] ArmCenters =
        {
            new PointF(407,413), new PointF(367,461), new PointF(330,515),
            new PointF(309,573), new PointF(322,625), new PointF(365,651),
            new PointF(415,673), new PointF(455,690), new PointF(482,717), new PointF(483,743)
        };
        private static readonly float[] TextureRadius = { 66, 72, 74, 76, 74, 69, 76, 87, 89, 92 };
        private static readonly float[] ArmRadius = { 15, 16, 15, 14.5f, 14, 13, 12.5f, 14.8f, 16.4f, 16.8f };
        private readonly Bitmap body;
        public uint HipTone { get; private set; }
        private readonly Bitmap hands = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        private readonly int[] pixels = new int[W * H];
        private readonly int[] foreground = new int[W * H];
        private readonly Limb left, right;
        private PointF previousLeftRoot, previousRightRoot, previousLeftTip, previousRightTip;
        private float previousMouseGrip, previousMouseOffset, previousMousePress;
        private Rectangle armsBounds;
        private bool rendered;

        private struct Vertex
        {
            public float X, Y, U, V, Opacity;
        }

        private sealed class Limb
        {
            public readonly uint[] Texture;
            public readonly PointF[] Centers = new PointF[ArmCenters.Length];
            public readonly PointF[] Path = new PointF[Rings];
            public readonly PointF[] Uv = new PointF[Rings * 2];
            public readonly Vertex[] Mesh = new Vertex[Rings * 2];

            public Limb(uint[] texture, bool mirror)
            {
                Texture = texture;
                const float scale = Art / 1254f;
                for (int i = 0; i < Rings; i++) Path[i] = SmoothPath(ArmCenters, i / (float)Subdivision);
                for (int i = 0; i < Rings; i++)
                {
                    var point = Path[i];
                    PointF normal = Normal(Path, i);
                    for (int side = 0; side < 2; side++)
                    {
                        float r = RadiusAt(TextureRadius, i / (float)Subdivision) * ((side == 0) != mirror ? 1 : -1);
                        float x = point.X + normal.X * r;
                        Uv[i * 2 + side] = new PointF((mirror ? 1249 - x : x) * scale, (point.Y + normal.Y * r) * scale);
                    }
                }
            }
        }

        public FrontPose(string path, string torsoPath)
        {
            try
            {
                uint[] art = LoadTexture(path);
                int[] torso = TorsoPixels(art, torsoPath == null ? null : LoadTexture(torsoPath, false));
                HipTone = PelvisTone(torso);
                left = new Limb(IsolateLimb(art, torso, false), false);
                right = new Limb(IsolateLimb(art, torso, true), true);
                body = new Bitmap(Art, Art, PixelFormat.Format32bppPArgb);
                Write(body, torso);
            }
            catch { Dispose(); throw; }
        }

        private static uint[] LoadTexture(string path, bool square = true)
        {
            using (var source = new Bitmap(path))
            using (var resized = new Bitmap(Art, Art, PixelFormat.Format32bppPArgb))
            {
                if (source.Width < 300 || source.Width > 1800 || source.Height < 300 || source.Height > 1800 ||
                    (square && source.Width != source.Height))
                    throw new ArgumentException("正面原画或躯干参考图的尺寸无效。");
                using (var g = Graphics.FromImage(resized))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, new Rectangle(0, 0, Art, Art));
                }
                return Read(resized);
            }
        }

        private static uint[] Read(Bitmap bitmap)
        {
            var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var packed = new int[bitmap.Width * bitmap.Height];
                Marshal.Copy(bits.Scan0, packed, 0, packed.Length);
                var result = new uint[packed.Length];
                Buffer.BlockCopy(packed, 0, result, 0, packed.Length * 4);
                return result;
            }
            finally { bitmap.UnlockBits(bits); }
        }

        private static void Write(Bitmap bitmap, int[] packed)
        {
            var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(packed, 0, bits.Scan0, packed.Length); }
            finally { bitmap.UnlockBits(bits); }
        }

        private static float Unit(float amount) { return Math.Max(0f, Math.Min(1f, amount)); }

        private static float Smooth(float amount)
        {
            float t = Unit(amount);
            return t * t * (3 - 2 * t);
        }

        private static uint Mix(uint a, uint b, int amount)
        {
            const uint channels = 0x00ff00ff;
            uint t = (uint)amount, s = 256 - t;
            uint rb = ((a & channels) * s + (b & channels) * t) >> 8;
            uint ag = (((a >> 8) & channels) * s + ((b >> 8) & channels) * t);
            return (rb & channels) | (ag & 0xff00ff00);
        }

        private static uint Sample(uint[] data, float x, float y)
        {
            int ix = (int)x, iy = (int)y;
            if (ix < 0 || ix >= Art - 1 || iy < 0 || iy >= Art - 1) return 0;
            int fx = (int)((x - ix) * 256), fy = (int)((y - iy) * 256);
            int p = iy * Art + ix;
            return Mix(Mix(data[p], data[p + 1], fx), Mix(data[p + Art], data[p + Art + 1], fx), fy);
        }

        private static uint WithOpaqueColor(uint pixel, uint fallback)
        {
            uint alpha = pixel >> 24;
            if (alpha < 64) return fallback;
            if (alpha == 255) return pixel;
            uint r = Math.Min(255u, ((pixel >> 16) & 255u) * 255 / alpha);
            uint g = Math.Min(255u, ((pixel >> 8) & 255u) * 255 / alpha);
            uint b = Math.Min(255u, (pixel & 255u) * 255 / alpha);
            return 0xff000000u | (r << 16) | (g << 8) | b;
        }

        private static int[] TorsoPixels(uint[] art, uint[] reference)
        {
            var result = new int[art.Length];
            for (int y = 0; y < Art; y++)
            {
                float v = (float)y / Art;
                // Meet the neck contour before the baked sleeves widen the silhouette.
                float silhouette = Smooth((v - .219f) / .035f);
                float fillTorso = Smooth((v - .272f) / .080f);
                float edge = .26f + .092f * (float)Math.Exp(-8 * (v - .238f));
                float exposedArm = Smooth((v - .330f) / .075f);
                float concealed = Smooth((v - .440f) / .066f) * (1 - Smooth((v - .608f) / .036f));
                int above = (int)(.451f * Art) * Art, below = (int)(.64f * Art) * Art;
                int weight = (int)(Unit((v - .451f) / .189f) * 256);
                int refRow = Math.Min(Art - 1, (int)((.029f + .85f * v) * Art)) * Art;
                for (int x = 0; x < Art; x++)
                {
                    float u = (float)x / Art;
                    float side = Math.Min(u, 1 - u);
                    if (side < .191f || v < .012f || v > .73f) continue;
                    int p = y * Art + x;
                    if (silhouette <= 0)
                    {
                        result[p] = unchecked((int)art[p]);
                        continue;
                    }
                    float distanceFromEdge = side - edge;
                    float mask = Smooth(distanceFromEdge / .0078f);
                    uint gold = Mix(0xfff5c640u, 0xffdfa02au, (int)(Smooth((v - .34f) / .34f) * 256));
                    if (u > .5f) gold = Mix(gold, 0xffd99627u, 29);
                    int refX = Math.Max((int)(Art * .323f), Math.Min((int)(Art * .677f), x));
                    uint fallback = WithOpaqueColor(Mix(art[above + refX], art[below + refX], weight), gold);
                    uint skin = fallback;
                    if (reference != null)
                    {
                        float mapped = Math.Max(.225f, Math.Min(.775f, .5f + (u - .5f) * 1.34f));
                        skin = WithOpaqueColor(reference[refRow + (int)(mapped * Art)], fallback);
                    }
                    uint fill = Mix(gold, skin, (int)(Smooth((distanceFromEdge - .009f) / .077f) * 256));
                    float lateral = exposedArm * (1 - Smooth((side - .395f) / .058f));
                    float patch = Math.Max(lateral, concealed * (1 - Smooth((side - .455f) / .035f)));
                    uint color = Mix(WithOpaqueColor(art[p], fill), fill, (int)(patch * 256));
                    float originalOpacity = (float)(art[p] >> 24) / 255;
                    float inside = originalOpacity + (1 - originalOpacity) * fillTorso;
                    float opacity = originalOpacity * (1 - silhouette) + inside * mask * silhouette;
                    result[p] = unchecked((int)Mix(0, color, (int)(opacity * 256)));
                }
            }
            return result;
        }

        private static uint PelvisTone(int[] torso)
        {
            int red = 0, green = 0, blue = 0, count = 0;
            for (int y = (int)(Art * .413f); y < (int)(Art * .501f); y++)
                for (int x = (int)(Art * .693f); x < (int)(Art * .733f); x++)
                {
                    uint p = (uint)torso[y * Art + x];
                    int r = (int)((p >> 16) & 255), g = (int)((p >> 8) & 255), b = (int)(p & 255);
                    if (p >> 24 < 246 || r - g < 15 || g - b < 41) continue;
                    red += r; green += g; blue += b; count++;
                }
            return count == 0 ? 0 : 0xff000000u | ((uint)(red / count) << 16) |
                ((uint)(green / count) << 8) | (uint)(blue / count);
        }

        private static uint MatchShoulder(uint sample, uint color, float amount)
        {
            int alpha = (int)(sample >> 24);
            if (alpha < 64 || amount <= 0) return sample;
            float green = ((sample >> 8) & 255u) * 255f / alpha;
            // Lift golden midtones toward the torso while preserving the dark shoulder crease.
            float midtone = Smooth((green - 94) / 61) * (1 - Smooth((green - 201) / 43));
            uint shoulder = Mix(0, color, (alpha * 256 + 127) / 255);
            uint blended = Mix(sample, shoulder, (int)(amount * midtone * 256));
            return (sample & 0xff000000u) | (blended & 0x00ffffffu);
        }

        private static uint[] IsolateLimb(uint[] art, int[] torso, bool mirror)
        {
            using (var mask = new Bitmap(Art, Art, PixelFormat.Format32bppPArgb))
            {
                var border = new[] { new PointF(443,346), new PointF(351,369), new PointF(280,448),
                    new PointF(253,524), new PointF(251,591), new PointF(261,635), new PointF(286,667),
                    new PointF(333,698), new PointF(382,716), new PointF(405,734), new PointF(437,754),
                    new PointF(495,757), new PointF(552,744), new PointF(585,718), new PointF(584,676),
                    new PointF(562,656), new PointF(510,632), new PointF(434,627), new PointF(398,609),
                    new PointF(388,575), new PointF(415,505), new PointF(443,456), new PointF(463,413) };
                if (mirror)
                    for (int i = 0; i < border.Length; i++) border[i].X = 1249 - border[i].X;
                using (var g = Graphics.FromImage(mask))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(Art / 1254f, Art / 1254f);
                    g.FillClosedCurve(Brushes.White, border, FillMode.Winding, .24f);
                }
                uint[] result = Read(mask);
                int shoulderAt = (int)(Art * .338f) * Art + (int)(Art * (mirror ? .638f : .362f));
                uint shoulderTone = WithOpaqueColor(unchecked((uint)torso[shoulderAt]), 0xfff8c53fu);
                for (int y = 0; y < Art; y++)
                {
                    float v = (float)y / Art;
                    float rootFade = Smooth((v - .285f) / .071f);
                    float upperArm = .57f * (1 - Smooth((v - .346f) / .071f));
                    for (int x = 0; x < Art; x++)
                    {
                        int i = y * Art + x;
                        int coverage = (int)((result[i] >> 24) * rootFade);
                        result[i] = coverage == 0 ? 0 : Mix(0, MatchShoulder(art[i], shoulderTone, upperArm), coverage);
                    }
                }
                return result;
            }
        }

        private static PointF Normal(PointF[] points, int i)
        {
            PointF a = points[Math.Max(0, i - 1)], b = points[Math.Min(points.Length - 1, i + 1)];
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float length = Math.Max(.1f, (float)Math.Sqrt(dx * dx + dy * dy));
            return new PointF(-dy / length, dx / length);
        }

        private static PointF Interpolate(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        private static float RadiusAt(float[] values, float at)
        {
            int i = Math.Min(Segments - 1, (int)at);
            return values[i] + (values[i + 1] - values[i]) * (at - i);
        }

        private static PointF SmoothPath(PointF[] points, float at)
        {
            int i = Math.Min(Segments - 1, (int)at);
            PointF a = points[Math.Max(0, i - 1)], b = points[i],
                c = points[i + 1], d = points[Math.Min(Segments, i + 2)];
            float t = at - i;
            // Blend the neighboring tangents while keeping every contact control point fixed.
            float k = .36f, t2 = t * t, t3 = t2 * t;
            float h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t,
                h01 = -2 * t3 + 3 * t2, h11 = t3 - t2;
            return new PointF(h00 * b.X + h01 * c.X + k * (h10 * (c.X - a.X) + h11 * (d.X - b.X)),
                h00 * b.Y + h01 * c.Y + k * (h10 * (c.Y - a.Y) + h11 * (d.Y - b.Y)));
        }

        private static PointF BendElbow(PointF joint, PointF wrist, float side)
        {
            float dx = wrist.X - joint.X, dy = wrist.Y - joint.Y;
            float length = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
            float expansion = Math.Max(1, (length + 4) / 84);
            float upper = 43 * expansion, forearm = 41 * expansion;
            float along = (length * length + upper * upper - forearm * forearm) / (2 * length);
            float height = (float)Math.Sqrt(Math.Max(0, upper * upper - along * along));
            // Solving a very close wrist with full-length bones would fold the mesh back over the shoulder.
            height = Math.Min(height, Math.Min(25, 7 + length * .29f));
            if (side * dx > 1 && dy > 0)
            {
                // A reach to the side can open the shoulder without lifting the elbow above it.
                float lowestBend = dy * (along - .27f * length) / (side * dx);
                height = Math.Min(height, Math.Max(0, lowestBend));
            }
            return new PointF(joint.X + (dx * along + side * dy * height) / length,
                joint.Y + (dy * along - side * dx * height) / length);
        }

        private Rectangle RenderLimb(Limb limb, PointF root, PointF target, bool isLeft, int[] output,
            float mouseGrip = 0, PointF mouseAxis = default(PointF), float mouseOffset = 0, float mousePress = 0)
        {
            float side = isLeft ? -1 : 1;
            // Keep the joint fixed in the torso while rotating the upper arm toward the elbow.
            limb.Centers[0] = root;
            float delta = target.X - root.X, drop = target.Y - root.Y;
            float distance = (float)Math.Sqrt(delta * delta + drop * drop);
            float taper = Math.Max(.83f, Math.Min(1f, 1 - (distance - 70) * .0017f));
            var guess = new PointF(target.X, target.Y - 14);
            PointF elbow = BendElbow(root, guess, side);
            float foreX = guess.X - elbow.X, foreY = guess.Y - elbow.Y;
            float foreLength = Math.Max(1, (float)Math.Sqrt(foreX * foreX + foreY * foreY));
            float palmX = .51f * foreX / foreLength;
            float palmY = (float)Math.Sqrt(1 - palmX * palmX);
            if (mouseGrip > 0)
            {
                palmX += (mouseAxis.X - palmX) * mouseGrip;
                palmY += (mouseAxis.Y - palmY) * mouseGrip;
                float length = Math.Max(.01f, (float)Math.Sqrt(palmX * palmX + palmY * palmY));
                palmX /= length;
                palmY /= length;
            }
            float palmLength = 14 + mouseGrip * 4;
            float medial = mouseOffset * mouseGrip * .75f;
            var wrist = new PointF(target.X - palmX * palmLength - mouseAxis.Y * medial,
                target.Y - palmY * palmLength + mouseAxis.X * medial);
            elbow = BendElbow(root, wrist, side);
            limb.Centers[1] = Interpolate(root, elbow, .18f);
            limb.Centers[2] = Interpolate(root, elbow, .39f);
            limb.Centers[2].Y += 2.3f * Smooth((distance - 43) / 66);
            limb.Centers[3] = Interpolate(root, elbow, .68f);
            limb.Centers[4] = elbow;
            limb.Centers[5] = Interpolate(elbow, wrist, .52f);
            limb.Centers[6] = wrist;
            // Keep the palm supported by the shell while the leading finger lifts or presses.
            float fingerLift = 3.6f * mouseGrip * (1 - mousePress);
            var finger = new PointF(target.X, target.Y - fingerLift);
            limb.Centers[7] = Interpolate(wrist, finger, .51f);
            limb.Centers[8] = finger;
            limb.Centers[9] = new PointF(finger.X + palmX * 5, finger.Y + palmY * 5);
            for (int i = 0; i < Rings; i++) limb.Path[i] = SmoothPath(limb.Centers, i / (float)Subdivision);
            float minX = W, minY = H, maxX = 0, maxY = 0;
            for (int i = 0; i < Rings; i++)
            {
                PointF n = Normal(limb.Path, i);
                float at = i / (float)Subdivision;
                float stretch = 1 - (1 - taper) * Smooth((at - 2) / 2) * (1 - Smooth((at - 6) / 1.25f));
                float cupping = 1 - .18f * mouseGrip * Smooth((at - 6) / 2);
                float width = RadiusAt(ArmRadius, at) * stretch * cupping;
                for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    float signed = width * (sideIndex == 0 ? 1 : -1);
                    int j = i * 2 + sideIndex;
                    limb.Mesh[j] = new Vertex { X = limb.Path[i].X + n.X * signed,
                        Y = limb.Path[i].Y + n.Y * signed, U = limb.Uv[j].X, V = limb.Uv[j].Y,
                        Opacity = Smooth(at / 1.62f) };
                    minX = Math.Min(minX, limb.Mesh[j].X);
                    minY = Math.Min(minY, limb.Mesh[j].Y);
                    maxX = Math.Max(maxX, limb.Mesh[j].X);
                    maxY = Math.Max(maxY, limb.Mesh[j].Y);
                }
            }
            for (int i = 0; i < limb.Mesh.Length - 2; i += 2)
            {
                Raster(limb.Texture, limb.Mesh[i], limb.Mesh[i + 1], limb.Mesh[i + 2], output);
                Raster(limb.Texture, limb.Mesh[i + 2], limb.Mesh[i + 1], limb.Mesh[i + 3], output);
            }
            return Rectangle.FromLTRB(Math.Max(0, (int)Math.Floor(minX)), Math.Max(0, (int)Math.Floor(minY)),
                Math.Min(W, (int)Math.Ceiling(maxX)), Math.Min(H, (int)Math.Ceiling(maxY)));
        }

        private void Raster(uint[] texture, Vertex a, Vertex b, Vertex c, int[] output)
        {
            float bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y;
            float area = bx * cy - by * cx;
            if (Math.Abs(area) < .001f) return;
            float inv = 1 / area;
            float ux = cy * inv, uy = -cx * inv, vx = -by * inv, vy = bx * inv;
            float bu = b.U - a.U, cu = c.U - a.U, bv = b.V - a.V, cv = c.V - a.V;
            int leftEdge = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
            int rightEdge = Math.Min(W, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
            int topEdge = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
            int bottomEdge = Math.Min(H, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            float startX = leftEdge + .5f - a.X;
            bool fade = a.Opacity < 1 || b.Opacity < 1 || c.Opacity < 1;
            for (int y = topEdge; y < bottomEdge; y++)
            {
                float py = y + .5f - a.Y;
                float u = startX * ux + py * uy, v = startX * vx + py * vy;
                for (int x = leftEdge; x < rightEdge; x++, u += ux, v += vx)
                {
                    if (u < -.0001f || v < -.0001f || u + v > 1.0001f) continue;
                    uint color = Sample(texture, a.U + bu * u + cu * v, a.V + bv * u + cv * v);
                    if (fade)
                        color = Mix(0, color, (int)(Unit(a.Opacity + (b.Opacity - a.Opacity) * u +
                            (c.Opacity - a.Opacity) * v) * 256));
                    if (color >> 24 > 4) output[y * W + x] = unchecked((int)color);
                }
            }
        }

        public void DrawBody(Graphics g, RectangleF fullSprite) { g.DrawImage(body, fullSprite); }

        public static PointF Shoulder(RectangleF sprite, bool left)
        {
            return new PointF(sprite.X + sprite.Width * (left ? .354f : .646f), sprite.Y + sprite.Height * .329f);
        }

        public void DrawEye(Graphics g, RectangleF sprite, float u, float v, float dx, float dy)
        {
            float x = sprite.X + sprite.Width * u, y = sprite.Y + sprite.Height * v;
            var save = g.Save();
            using (var iris = new GraphicsPath())
            {
                iris.AddEllipse(x - 4.8f, y - 5.4f, 9.6f, 10.8f);
                g.SetClip(iris, CombineMode.Intersect);
                float sx = 9 * Art / sprite.Width, sy = 10 * Art / sprite.Height;
                g.DrawImage(body, new RectangleF(x - 9 + dx, y - 10 + dy, 18, 20),
                    new RectangleF(Art * u - sx, Art * v - sy, 2 * sx, 2 * sy), GraphicsUnit.Pixel);
            }
            g.Restore(save);
        }

        public void DrawHands(Graphics g, PointF leftRoot, PointF rightRoot, PointF leftTip, PointF rightTip,
            float mouseGrip = 0, PointF mouseAxis = default(PointF), float mouseOffset = 0, float mousePress = 0)
        {
            if (!rendered || !Near(leftRoot, previousLeftRoot) || !Near(rightRoot, previousRightRoot) ||
                !Near(leftTip, previousLeftTip) || !Near(rightTip, previousRightTip) ||
                Math.Abs(mouseGrip - previousMouseGrip) > .015f || Math.Abs(mouseOffset - previousMouseOffset) > .1f ||
                Math.Abs(mousePress - previousMousePress) > .025f)
            {
                Array.Clear(pixels, 0, pixels.Length);
                Array.Clear(foreground, 0, foreground.Length);
                var leftBounds = RenderLimb(left, leftRoot, leftTip, true, pixels);
                var bounds = RenderLimb(right, rightRoot, rightTip, false, foreground, mouseGrip, mouseAxis, mouseOffset, mousePress);
                // Composite once per pixel after each limb has finished writing its own mesh.
                for (int y = bounds.Top; y < bounds.Bottom; y++)
                    for (int p = y * W + bounds.Left, end = y * W + bounds.Right; p < end; p++)
                    {
                        uint front = unchecked((uint)foreground[p]);
                        if (front == 0) continue;
                        int remaining = 256 - (int)(front >> 24);
                        pixels[p] = unchecked((int)(front + Mix(0, (uint)pixels[p], remaining)));
                    }
                Write(hands, pixels);
                armsBounds = Rectangle.Union(leftBounds, bounds);
                armsBounds.Inflate(2, 2);
                armsBounds.Intersect(new Rectangle(0, 0, W, H));
                previousLeftRoot = leftRoot;
                previousRightRoot = rightRoot;
                previousLeftTip = leftTip;
                previousRightTip = rightTip;
                previousMouseGrip = mouseGrip;
                previousMouseOffset = mouseOffset;
                previousMousePress = mousePress;
                rendered = true;
            }
            if (!armsBounds.IsEmpty) g.DrawImage(hands, armsBounds, armsBounds, GraphicsUnit.Pixel);
        }

        private static bool Near(PointF a, PointF b)
        {
            return Math.Abs(a.X - b.X) < .22f && Math.Abs(a.Y - b.Y) < .22f;
        }

        public void Dispose()
        {
            if (body != null) body.Dispose();
            hands.Dispose();
        }
    }
}
