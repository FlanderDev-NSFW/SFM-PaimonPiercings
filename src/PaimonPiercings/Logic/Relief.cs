using System;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// The armlet's drawn relief: its flat model seen from outside as a height map, fine engraving cut into it, and from that a
    /// texture that is dark in every groove and where one piece stands on another - the dark lines the anime draws between the
    /// ornaments. Also the textures of the beads and the metal's and the stone's reflections (matcaps). Pure and slow (a few hundred
    /// ms): made once, off the main thread.
    /// </summary>
    public static class Relief
    {
        public const float Bottom = -1.65f, Top = 9.35f;       // the heights (cm) the texture covers

        public static Vector2 Uv(Vector3 flat) => new Vector2(flat.X / Jewels.Around + 0.5f, (flat.Y - Bottom) / (Top - Bottom));

        public sealed class Image
        {
            public int Width, Height;
            public byte[] Rgba;         // rows from the bottom up

            public Image(int w, int h)
            {
                Width = w;
                Height = h;
                Rgba = new byte[w * h * 4];
            }

            public void Set(int x, int y, Vector3 c)
            {
                int i = (y * Width + x) * 4;
                Rgba[i] = Byte(c.X);
                Rgba[i + 1] = Byte(c.Y);
                Rgba[i + 2] = Byte(c.Z);
                Rgba[i + 3] = 255;
            }

            private static byte Byte(float v) => (byte)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);
        }

        /// <summary>The tint of the deepest lines.</summary>
        public static readonly Vector3 Ink = new Vector3(0.30f, 0.15f, 0.06f);

        public static Image Drawn(JewelMesh flat, int width = 2048, int height = 1024)
        {
            float[] h = Heights(flat, width, height);
            Engrave(h, width, height);
            float px = width / Jewels.Around;                  // pixels per cm
            float[] fine = Blur(h, width, height, Math.Max(1, (int)(0.045f * px)));
            float[] broad = Blur(h, width, height, Math.Max(1, (int)(0.22f * px)));
            var img = new Image(width, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    float line = Smooth(0.008f, 0.06f, fine[i] - h[i]);       // crisp, in narrow grooves
                    float shade = Smooth(0.0f, 0.22f, broad[i] - h[i]);       // soft, where the ground lies between ornaments
                    float edge = Smooth(0.01f, 0.05f, h[i] - fine[i]);        // worn bright on the ridges
                    float dark = 1f - (1f - 0.92f * line) * (1f - 0.62f * shade);
                    Vector3 c = Vector3.Lerp(Vector3.One * 0.93f, Vector3.One, edge);
                    img.Set(x, y, Vector3.Lerp(c, Ink, dark));
                }
            return img;
        }

        /// <summary>The outermost surface above every pixel (cm; 0 where there is none).</summary>
        public static float[] Heights(JewelMesh m, int width, int height)
        {
            var h = new float[width * height];
            foreach (var list in m.Indices)
                for (int t = 0; t + 2 < list.Count; t += 3)
                {
                    Vector3 a = Pixel(m.Positions[list[t]], width, height), b = Pixel(m.Positions[list[t + 1]], width, height), c = Pixel(m.Positions[list[t + 2]], width, height);
                    float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                    if (Math.Abs(area) < 1e-9f) continue;
                    int x0 = (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), x1 = (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X)));
                    int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = x + 0.5f, py = y + 0.5f;
                            float u = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) / area;
                            float v = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) / area;
                            float w = 1f - u - v;
                            if (u < -0.001f || v < -0.001f || w < -0.001f) continue;
                            int i = y * width + ((x % width) + width) % width;
                            h[i] = Math.Max(h[i], u * a.Z + v * b.Z + w * c.Z);
                        }
                }
            return h;
        }

        private static Vector3 Pixel(Vector3 p, int width, int height)
        {
            Vector2 uv = Uv(p);
            return new Vector3(uv.X * width, uv.Y * height, p.Z);
        }

        /// <summary>Fine goldsmith's work too small to model: rope twist on the thin wires, lines on the rim, rays in the arches.</summary>
        private static void Engrave(float[] h, int width, int height)
        {
            for (int y = 0; y < height; y++)
            {
                float cy = Bottom + (Top - Bottom) * (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float cx = Jewels.Around * ((x + 0.5f) / width - 0.5f);
                    int i = y * width + x;
                    if (cy > Jewels.CrestBottom && Math.Abs(cx) < Jewels.HalfWidth(cy) + 0.2f) continue;   // not across the crest
                    float cut = 0f;
                    foreach (float wire in Jewels.Wires)
                    {
                        float off = (cy - wire) / 0.12f;
                        if (off * off > 1f) continue;
                        double phase = (cx / Jewels.Around * 140 + off * 0.35f) % 1.0;
                        if (phase < 0) phase += 1;
                        if (phase < 0.28) cut = Math.Max(cut, 0.06f);
                    }
                    if (Math.Abs(cy - 0.24f) < 0.022f || Math.Abs(cy - 0.8f) < 0.022f) cut = Math.Max(cut, 0.05f);   // lines round the rim
                    float k = cx / Jewels.Around * Jewels.Arches;
                    float tx = (k - (float)Math.Floor(k) - 0.5f) * Jewels.Around / Jewels.Arches, ty = cy - Jewels.BandTop - 0.25f;
                    float r = (float)Math.Sqrt(tx * tx + ty * ty);
                    if (ty > 0.02f && cy < Jewels.CrownTop && r > 0.55f && Math.Abs(tx) < 1.3f && h[i] < 0.2f)
                    {
                        double a = Math.Atan2(ty, tx) / Math.PI * 22;
                        if (Math.Abs(a - Math.Round(a)) < 0.1) cut = Math.Max(cut, 0.035f);
                    }
                    h[i] -= cut;
                }
            }
        }

        private static float Smooth(float a, float b, float v)
        {
            float t = Math.Clamp((v - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Two passes of a box blur; round the arm it wraps.</summary>
        private static float[] Blur(float[] src, int w, int h, int r)
        {
            var a = (float[])src.Clone();
            var b = new float[a.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < h; y++)
                {
                    double sum = 0;
                    for (int k = -r; k <= r; k++) sum += a[y * w + ((k % w) + w) % w];
                    for (int x = 0; x < w; x++)
                    {
                        b[y * w + x] = (float)(sum / (2 * r + 1));
                        sum += a[y * w + (x + r + 1) % w] - a[y * w + ((x - r) % w + w) % w];
                    }
                }
                for (int x = 0; x < w; x++)
                {
                    double sum = 0;
                    for (int k = -r; k <= r; k++) sum += b[Math.Clamp(k, 0, h - 1) * w + x];
                    for (int y = 0; y < h; y++)
                    {
                        a[y * w + x] = (float)(sum / (2 * r + 1));
                        sum += b[Math.Min(y + r + 1, h - 1) * w + x] - b[Math.Max(y - r, 0) * w + x];
                    }
                }
            }
            return a;
        }

        /// <summary>The small parts: u along a bead, dark where the beads meet; u = 0.5 is plain.</summary>
        public static Image Beads(int width = 64)
        {
            var img = new Image(width, 4);
            for (int x = 0; x < width; x++)
            {
                float t = Math.Abs(2f * (x + 0.5f) / width - 1f);
                for (int y = 0; y < 4; y++) img.Set(x, y, Vector3.Lerp(Vector3.One, Ink, 0.85f * Smooth(0.72f, 0.98f, t)));
            }
            return img;
        }

        // --- matcaps (what a polished ball reflects) -----------------------------------------------------------------------------

        /// <summary>Polished gold, multiplied onto the colour: a bright sky, a dark horizon below the middle, warm light from below.</summary>
        public static Image Gold(int size = 256)
        {
            var stops = new (float At, float V)[]
            {
                (-1f, 0.34f), (-0.8f, 0.5f), (-0.55f, 0.66f), (-0.32f, 0.5f), (-0.12f, 0.3f), (0.02f, 0.34f), (0.16f, 0.6f),
                (0.34f, 0.78f), (0.52f, 0.92f), (0.72f, 0.8f), (0.88f, 0.66f), (1f, 0.5f),
            };
            return Matcap(size, n =>
            {
                float at = n.Y * 0.93f - n.X * 0.3f + 0.1f * n.X * n.X;
                float v = Stops(stops, at);
                v += 0.75f * Spot(n, new Vector2(-0.36f, 0.5f), 0.2f) + 0.2f * Spot(n, new Vector2(0.5f, -0.45f), 0.25f);
                return Vector3.Lerp(new Vector3(1f, 0.70f, 0.38f), new Vector3(1f, 0.98f, 0.88f), Math.Clamp(v, 0f, 1f)) * v;
            });
        }

        /// <summary>A polished ruby: dark body, light gathered low on the far side, a window above.</summary>
        public static Image Ruby(int size = 256) => Matcap(size, n =>
        {
            float r = n.Length();
            float v = 0.42f + 0.25f * (1f - r) + 0.5f * Spot(n, new Vector2(0.25f, -0.5f), 0.38f);
            v *= 1f - 0.55f * Smooth(0.75f, 1f, r);
            float window = Smooth(0.035f, 0.0f, Math.Abs(n.X + 0.3f) - 0.16f) * Smooth(0.035f, 0.0f, Math.Abs(n.Y - 0.42f) - 0.12f);
            return new Vector3(1f, 0.8f, 0.9f) * v + Vector3.One * (0.6f * window + 0.35f * Spot(n, new Vector2(0.3f, 0.5f), 0.07f));
        });

        private static Image Matcap(int size, Func<Vector2, Vector3> colour)
        {
            var img = new Image(size, size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var n = new Vector2(2f * (x + 0.5f) / size - 1f, 2f * (y + 0.5f) / size - 1f);
                    if (n.Length() > 1f) n = Vector2.Normalize(n);
                    img.Set(x, y, colour(n));
                }
            return img;
        }

        private static float Stops((float At, float V)[] stops, float at)
        {
            if (at <= stops[0].At) return stops[0].V;
            for (int i = 0; i + 1 < stops.Length; i++)
                if (at <= stops[i + 1].At)
                    return stops[i].V + (stops[i + 1].V - stops[i].V) * Smooth(stops[i].At, stops[i + 1].At, at);
            return stops[stops.Length - 1].V;
        }

        private static float Spot(Vector2 n, Vector2 at, float size) => (float)Math.Exp(-(n - at).LengthSquared() / (size * size));
    }
}
