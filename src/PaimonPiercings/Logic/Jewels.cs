using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// Paimon's nipple jewellery, drawn after the manga and the anime (docs/PaimonPiercings.md, "Reference"): a gold ring through
    /// the nipple closed by a bead, a gold chain of oval beads, and the gold armlet it ends at. Lengths in cm. The armlet is laid
    /// out flat - x around the arm (0 = the crest's middle), y towards the shoulder (0 = the lower edge), z out of the skin - for an
    /// arm of radius <see cref="ArmRadius"/>; <see cref="ArmFit.Bend"/> lays it around hers.
    /// </summary>
    public static class Jewels
    {
        public const float ArmRadius = 3.6f;
        public const float Around = (float)(2 * Math.PI) * ArmRadius;
        public const float BandTop = 6f;       // the crown's arches start here
        public const float CrownTop = 7.2f;
        public const float CrestTop = 8.9f;
        /// <summary>The eyelet under the crest, where the chain ends.</summary>
        public static readonly Vector3 Clasp = new Vector3(0f, -1.25f, 0.62f);

        private static readonly Vector3 Out = Vector3.UnitZ;

        public static JewelMesh Armlet()
        {
            var m = new JewelMesh();
            Band(m);
            Filigree(m);
            Crown(m);
            Crest(m);
            m = m.Map((p, n) => (new Vector3(p.X, p.Y, Math.Max(p.Z, 0f)), n)); // balls and wires end at the skin
            m.Uvs = m.Positions.Select(Relief.Uv).ToArray();
            return m;
        }

        // --- the band --------------------------------------------------------------------------------------------------------

        /// <summary>The band's thickness by height: a round lower rim, the recessed panel, a ridge under the crown.</summary>
        private static float Thickness(float y)
        {
            float z = 0.14f;
            if (y < 1.1f) z = Math.Max(z, 0.14f + 0.22f * Bulge((y - 0.5f) / 0.62f));
            z = Math.Max(z, 0.14f + 0.16f * Bulge((y - 1.22f) / 0.13f));   // thin wires either side of the bead rows
            z = Math.Max(z, 0.14f + 0.16f * Bulge((y - 1.98f) / 0.13f));
            z = Math.Max(z, 0.14f + 0.16f * Bulge((y - 4.62f) / 0.13f));
            z = Math.Max(z, 0.14f + 0.22f * Bulge((y - 5.72f) / 0.28f));
            return z;
        }

        private static float Bulge(float t) => t * t >= 1f ? 0f : (float)Math.Sqrt(1f - t * t);

        public const int Arches = 8;
        /// <summary>The thin wires' heights (beside the bead rows).</summary>
        public static readonly float[] Wires = { 1.22f, 1.98f, 4.62f };

        /// <summary>The crown's upper edge: round arches.</summary>
        private static float Edge(float x)
        {
            double phase = x / Around * Arches;                 // an arch between two whole numbers
            double t = 2 * (phase - Math.Floor(phase)) - 1;     // -1..1 across it
            return BandTop + 0.25f + (CrownTop - BandTop - 0.25f) * (float)Math.Sqrt(Math.Max(0, 1 - t * t));
        }

        private static void Band(JewelMesh m)
        {
            const int columns = 128;
            // Rows where the profile bends: the rim, the wires, the ridge.
            var ys = new List<float> { 0f, 0.06f, 0.15f, 0.28f, 0.45f, 0.65f, 0.82f, 0.95f, 1.04f };
            foreach (float wire in Wires) foreach (float o in new[] { -0.14f, -0.1f, -0.04f, 0.04f, 0.1f, 0.14f }) ys.Add(wire + o);
            foreach (float o in new[] { -0.28f, -0.24f, -0.14f, 0f, 0.14f, 0.24f, 0.28f }) ys.Add(5.72f + o);
            ys[ys.Count - 1] = BandTop;
            ys.Sort();
            int body = ys.Count;                                 // then up to the arched edge
            const int up = 3;
            float X(int k) => -Around / 2f + Around * k / columns;
            float Y(int i, int k) => i < body ? ys[i] : BandTop + (Edge(X(k)) - BandTop) * (i - body + 1) / up;
            int rows = body + up - 1;
            m.Sheet(rows, columns, (i, k) => new Vector3(X(k), Y(i, k), Thickness(Math.Min(Y(i, k), BandTop))), Out, true);
            m.Sheet(1, columns, (i, k) => new Vector3(X(k), Y(i * rows, k), 0f), -Out, true);                      // the inside
            m.Sheet(1, columns, (i, k) => new Vector3(X(k), 0f, i * Thickness(0f)), -Vector3.UnitY, true);          // lower and upper edge
            m.Sheet(1, columns, (i, k) => new Vector3(X(k), Y(rows, k), i * Thickness(BandTop)), Vector3.UnitY, true);
            Row(m, 1.6f, 0.24f, 42);
            Row(m, 5.12f, 0.31f, 34);
        }

        private static void Row(JewelMesh m, float y, float r, int count)
        {
            for (int i = 0; i < count; i++) m.Ball(new Vector3(-Around / 2f + Around * (i + 0.5f) / count, y, 0.16f), new Vector3(r * 0.98f, r, r * 0.9f), 12, 6);
        }

        // --- the panel's scrollwork ------------------------------------------------------------------------------------------

        private const int Motifs = 6;

        private static void Filigree(JewelMesh m)
        {
            const float mid = 3.3f;
            for (int i = 0; i < Motifs; i++)
            {
                float x = -Around / 2f + Around * (i + 0.5f) / Motifs;
                // A ring with a bead in it ...
                m.Tube(Ellipse(new Vector3(x, mid, 0.2f), 0.46f, 0.58f, 20), 0.1f, true, Out);
                m.Ball(new Vector3(x, mid, 0.18f), new Vector3(0.22f, 0.28f, 0.2f));
                foreach (int s in new[] { -1, 1 })
                {
                    // ... between leaves above and below ...
                    Leaf(m, new Vector3(x, mid + s * 0.98f, 0.18f), 0.24f, 0.2f);
                    Leaf(m, new Vector3(x + 0.36f, mid + s * 0.9f, 0.16f), 0.13f, 0.17f);
                    Leaf(m, new Vector3(x - 0.36f, mid + s * 0.9f, 0.16f), 0.13f, 0.17f);
                    // ... and a C-scroll on each side, back to back with the next motif's.
                    var path = new List<Vector3>();
                    Spiral(path, new Vector3(x + s * 1.22f, mid + 0.72f, 0.2f), 0.12f, 0.46f, s, 1, false);
                    Spiral(path, new Vector3(x + s * 1.22f, mid - 0.72f, 0.2f), 0.12f, 0.46f, s, -1, true);
                    m.Tube(path, t => 0.075f + 0.075f * (float)Math.Sin(Math.PI * t), false, Out, 5);
                    m.Ball(new Vector3(x + s * 1.22f, mid + 0.72f, 0.18f), 0.14f);
                    m.Ball(new Vector3(x + s * 1.22f, mid - 0.72f, 0.18f), 0.14f);
                    m.Ball(new Vector3(x + s * 1.3f, mid, 0.16f), new Vector3(0.28f, 0.18f, 0.16f));
                }
                m.Ball(new Vector3(x + Around / Motifs / 2f, mid, 0.16f), new Vector3(0.13f, 0.5f, 0.15f));
            }
        }

        private static void Leaf(JewelMesh m, Vector3 at, float w, float h) => m.Ball(at, new Vector3(w, h, Math.Min(w, h) * 0.9f));

        private static List<Vector3> Ellipse(Vector3 c, float rx, float ry, int n)
        {
            var path = new List<Vector3>();
            for (int k = 0; k < n; k++)
            {
                double a = 2 * Math.PI * k / n;
                path.Add(c + new Vector3(rx * (float)Math.Cos(a), ry * (float)Math.Sin(a), 0f));
            }
            return path;
        }

        /// <summary>A volute whose open end is at the side facing its motif's middle (<paramref name="s"/>: which side of that it
        /// is on); <paramref name="up"/>: 1 = the upper one. Added inside to outside, or (<paramref name="inwards"/>) back.</summary>
        private static void Spiral(List<Vector3> path, Vector3 c, float r0, float r1, int s, int up, bool inwards, float turns = 1.3f, int n = 26)
        {
            var pts = new List<Vector3>();
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / (n - 1);
                double a = Math.PI + (1 - t) * turns * 2 * Math.PI;      // ends at the near side (angle 180)
                float r = r0 + (r1 - r0) * t;
                pts.Add(c + new Vector3(s * r * (float)Math.Cos(a), -up * r * (float)Math.Sin(a), 0f));
            }
            if (inwards) pts.Reverse();
            path.AddRange(pts);
        }

        // --- the crown -------------------------------------------------------------------------------------------------------

        private static void Crown(JewelMesh m)
        {
            float w = Around / Arches;
            for (int i = 0; i < Arches; i++)
            {
                float x = -Around / 2f + w * (i + 0.5f);
                // A rim along the arch, a smaller arch in it, a bead in that; a bead where two arches meet.
                m.Tube(Arch(x, w * 0.5f, 0.25f, CrownTop - BandTop - 0.25f, 0.22f), 0.15f, false, Out);
                m.Tube(Arch(x, w * 0.3f, 0.12f, 0.62f, 0.2f), 0.1f, false, Out);
                m.Ball(new Vector3(x, BandTop + 0.28f, 0.2f), new Vector3(0.26f, 0.22f, 0.16f));
                m.Ball(new Vector3(x - w / 2f, BandTop + 0.2f, 0.2f), 0.22f);
            }
        }

        private static List<Vector3> Arch(float x, float half, float foot, float rise, float z)
        {
            var path = new List<Vector3>();
            const int n = 14;
            for (int k = 0; k <= n; k++)
            {
                double a = Math.PI * k / n;
                path.Add(new Vector3(x - half * (float)Math.Cos(a), BandTop + foot + rise * (float)Math.Sin(a), z));
            }
            return path;
        }

        // --- the crest ---------------------------------------------------------------------------------------------------------

        // Its outline: half widths by height (bottom to the pointed top).
        private static readonly (float Y, float W)[] Shield =
        {
            (-0.45f, 0.22f), (-0.1f, 0.62f), (0.5f, 1.02f), (1.3f, 1.42f), (2.6f, 1.66f), (3.9f, 1.56f), (4.9f, 1.28f),
            (5.6f, 1.2f), (6.3f, 1.16f), (7f, 0.92f), (7.7f, 0.55f), (8.3f, 0.24f), (CrestTop, 0.03f),
        };

        public const float CrestBottom = -0.45f;

        /// <summary>The crest's half width at a height.</summary>
        public static float HalfWidth(float y)
        {
            for (int i = 0; i + 1 < Shield.Length; i++)
            {
                if (y > Shield[i + 1].Y) continue;
                // Catmull-Rom through the points: no corners in the rim.
                var (y1, w1) = Shield[i];
                var (y2, w2) = Shield[i + 1];
                float t = Math.Clamp((y - y1) / (y2 - y1), 0f, 1f), d1 = Slope(i) * (y2 - y1), d2 = Slope(i + 1) * (y2 - y1);
                float t2 = t * t, t3 = t2 * t;
                return Math.Max(0.02f, (2 * t3 - 3 * t2 + 1) * w1 + (t3 - 2 * t2 + t) * d1 + (3 * t2 - 2 * t3) * w2 + (t3 - t2) * d2);
            }
            return Shield[Shield.Length - 1].W;
        }

        private static float Slope(int i)
        {
            var (y0, w0) = Shield[Math.Max(0, i - 1)];
            var (y1, w1) = Shield[Math.Min(Shield.Length - 1, i + 1)];
            return (w1 - w0) / (y1 - y0);
        }

        /// <summary>The crest stands off the band, and its point curls outwards.</summary>
        private static float Lift(float y) => 0.34f + (y > 6f ? 0.085f * (y - 6f) * (y - 6f) : 0f) + (y < 0.6f ? 0.12f * (0.6f - y) : 0f);

        private static void Crest(JewelMesh m)
        {
            const int rows = 40, columns = 10;
            float y0 = Shield[0].Y;
            float Y(int i) => y0 + (CrestTop - y0) * i / rows;
            float X(int i, int k) => HalfWidth(Y(i)) * (2f * k / columns - 1f);
            float Dome(int i, int k) { float t = 2f * k / columns - 1f; return 0.2f * (1f - t * t); }
            m.Sheet(rows, columns, (i, k) => new Vector3(X(i, k), Y(i), Lift(Y(i)) + Dome(i, k)), Out);
            m.Sheet(rows, columns, (i, k) => new Vector3(X(i, k), Y(i), Lift(Y(i)) - 0.2f), -Out);
            foreach (int s in new[] { -1, 1 })
            {
                // The rim, and a wire just inside it.
                var rim = new List<Vector3>();
                var wire = new List<Vector3>();
                for (int i = 0; i <= rows; i++)
                {
                    rim.Add(new Vector3(s * HalfWidth(Y(i)), Y(i), Lift(Y(i))));
                    if (Y(i) > 0.2f && Y(i) < 5.1f) wire.Add(new Vector3(s * (HalfWidth(Y(i)) - 0.28f), Y(i), Lift(Y(i)) + 0.1f));
                }
                m.Tube(rim, t => 0.2f - 0.1f * Math.Max(0f, t - 0.7f) / 0.3f, false, Out, 8);
                m.Tube(wire, 0.07f, false, Out);
                // Volutes: curling in above the stone, and out at the shoulders and the foot.
                var top = new List<Vector3>();
                for (int k = 0; k <= 30; k++)
                {
                    double a = 2.6 * Math.PI * k / 30;
                    float r = 0.1f + 0.36f * k / 30f;
                    top.Add(new Vector3(s * (0.55f - r * (float)Math.Cos(a)), 5.15f + r * (float)Math.Sin(a), Lift(5f) + 0.26f));
                }
                m.Tube(top, t => 0.08f + 0.06f * t, false, Out);
                m.Ball(new Vector3(s * 0.55f, 5.15f, Lift(5f) + 0.26f), 0.15f);
                var side = new List<Vector3>();
                for (int k = 0; k <= 28; k++)
                {
                    double a = 2.4 * Math.PI * k / 28;
                    float r = 0.1f + 0.34f * k / 28f;
                    side.Add(new Vector3(s * (1.62f + r * (float)Math.Cos(a)), 5.5f - r * (float)Math.Sin(a), Lift(5f) - 0.02f));
                }
                m.Tube(side, t => 0.1f + 0.06f * t, false, Out);
                m.Ball(new Vector3(s * 1.62f, 5.5f, Lift(5f)), 0.17f);
                var foot = new List<Vector3>();
                for (int k = 0; k <= 26; k++)
                {
                    double a = 2.2 * Math.PI * k / 26;
                    float r = 0.08f + 0.28f * k / 26f;
                    foot.Add(new Vector3(s * (1.05f + r * (float)Math.Cos(a)), -0.02f + r * (float)Math.Sin(a), Lift(0f) - 0.05f));
                }
                m.Tube(foot, t => 0.08f + 0.06f * t, false, Out);
                m.Ball(new Vector3(s * 1.05f, -0.02f, Lift(0f) - 0.05f), 0.13f);
                m.Ball(new Vector3(s * 0.36f, -0.5f, 0.5f), 0.2f);       // the beads under its foot
            }
            // The stone: an oval ruby in a bezel with a second wire around it.
            var stone = new Vector3(0f, 2.75f, Lift(2.75f) + 0.2f);
            m.Ball(stone, new Vector3(0.74f, 1.12f, 0.46f), 24, 16, JewelMaterial.Ruby);
            m.Tube(Ellipse(stone + new Vector3(0, 0, 0.1f), 0.82f, 1.2f, 36), 0.14f, true, Out, 8);
            m.Tube(Ellipse(stone + new Vector3(0, 0, -0.02f), 1.04f, 1.44f, 36), 0.09f, true, Out);
            // A palmette between the volutes and the point.
            m.Ball(new Vector3(0f, 6.55f, Lift(6.55f) + 0.22f), new Vector3(0.2f, 0.62f, 0.2f));
            foreach (int s in new[] { -1, 1 })
                m.Tube(new[]
                {
                    new Vector3(s * 0.12f, 5.9f, Lift(5.9f) + 0.2f), new Vector3(s * 0.42f, 6.3f, Lift(6.3f) + 0.2f),
                    new Vector3(s * 0.56f, 6.75f, Lift(6.75f) + 0.16f), new Vector3(s * 0.44f, 7.15f, Lift(7.15f) + 0.14f),
                }, t => 0.14f - 0.07f * t, false, Out);
            m.Ball(new Vector3(0f, 7.5f, Lift(7.5f) + 0.17f), new Vector3(0.14f, 0.26f, 0.14f));
            // The drop under the foot with the chain's eyelet.
            m.Ball(new Vector3(0f, -0.62f, 0.56f), new Vector3(0.27f, 0.32f, 0.27f));
            m.Tube(Ellipse(Clasp + new Vector3(0f, 0.14f, 0f), 0.2f, 0.24f, 16), 0.07f, true, Out);
        }

        // --- the nipple's ring, the chain's beads --------------------------------------------------------------------------------

        public const float RingRadius = 1.0f;
        /// <summary>Where the chain hangs from the ring: under its bead (ring frame).</summary>
        public static readonly Vector3 RingHook = new Vector3(0f, -2f * RingRadius - 0.5f, 0f);

        /// <summary>The ring through the nipple: the pierced point is the origin, the ring hangs along -y, its plane is x-y (the
        /// piercing runs along x). It is closed by a bead with an eye in front, as drawn in the manga.</summary>
        public static JewelMesh NippleRing()
        {
            var m = new JewelMesh();
            m.Tube(Ellipse(new Vector3(0f, -RingRadius, 0f), RingRadius, RingRadius, 48), 0.105f, true, Out, 10);
            var bead = new Vector3(0f, -2f * RingRadius - 0.1f, 0f);
            m.Ball(bead, 0.27f, 16, 10);
            foreach (int s in new[] { -1, 1 })
            {
                m.Tube(Ellipse(bead + new Vector3(0f, 0f, s * 0.2f), 0.16f, 0.16f, 16), 0.05f, true, Out, 6);
                m.Ball(bead + new Vector3(0f, 0f, s * 0.25f), 0.07f);
                m.Ball(new Vector3(s * 0.28f, bead.Y + 0.08f, 0f), new Vector3(0.1f, 0.17f, 0.17f)); // collars where the ring enters it
            }
            m.Ball(new Vector3(0f, bead.Y - 0.3f, 0f), new Vector3(0.1f, 0.12f, 0.1f));
            m.Uvs = m.Positions.Select(_ => new Vector2(0.5f, 0.5f)).ToArray();
            return m;
        }

        public const float BeadPitch = 0.95f, BeadHalf = 0.46f, BeadRadius = 0.25f;

        /// <summary>One bead of the chain along x, its middle at the origin: an almond shape on a thin wire.</summary>
        public static JewelMesh Bead()
        {
            var m = new JewelMesh();
            const int rows = 10, columns = 10;
            m.Sheet(rows, columns, (i, k) =>
            {
                float t = -(float)Math.Cos(Math.PI * i / rows);
                float r = BeadRadius * (float)Math.Pow(Math.Max(0f, 1f - t * t), 0.62) + 0.002f;
                double a = 2 * Math.PI * k / columns;
                return new Vector3(t * BeadHalf, r * (float)Math.Cos(a), r * (float)Math.Sin(a));
            }, null, true);
            m.Tube(new[] { new Vector3(-BeadPitch / 2f, 0, 0), new Vector3(BeadPitch / 2f, 0, 0) }, _ => 0.07f, false, Out, 6, JewelMaterial.Gold, false);
            m.Uvs = m.Positions.Select(p => new Vector2(p.X / BeadPitch + 0.5f, 0.5f)).ToArray();
            return m;
        }
    }
}
