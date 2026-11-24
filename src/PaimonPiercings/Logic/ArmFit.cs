using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// The shape of her upper arm where the armlet sits, in the armlet's frame (metres: y along the arm towards the shoulder, 0 =
    /// the armlet's lower edge; z towards the crest; x = the other way across): two slices, each a middle and a radius by
    /// direction (a smooth second order curve that clears every point of the skin), and straight lines between them.
    /// </summary>
    public sealed class ArmFit
    {
        public const int Directions = 24;

        public struct Slice
        {
            public float Y;
            public Vector2 Middle;       // x, z
            public float A0, A1, B1, A2, B2; // radius = A0 + A1 cos t + B1 sin t + A2 cos 2t + B2 sin 2t, t from +z towards +x

            public float Radius(double t) =>
                (float)(A0 + A1 * Math.Cos(t) + B1 * Math.Sin(t) + A2 * Math.Cos(2 * t) + B2 * Math.Sin(2 * t));
        }

        public Slice Low, High;

        /// <summary>An arm as round as the model's, for tests and before the first measurement.</summary>
        public static ArmFit Round(float radius, float height) => new ArmFit
        {
            Low = new Slice { Y = 0f, A0 = radius },
            High = new Slice { Y = height, A0 = radius },
        };

        public float MeanRadius => (Low.A0 + High.A0) / 2f;

        /// <summary>Fit a slice's outline (points in the armlet's frame, any order); false with too few, or no points in a
        /// quarter of the directions.</summary>
        public static bool TryFit(IReadOnlyList<Vector3> outline, float y, float clearance, out Slice slice)
        {
            slice = new Slice { Y = y };
            if (outline.Count < 12) return false;
            float loX = float.MaxValue, hiX = float.MinValue, loZ = float.MaxValue, hiZ = float.MinValue;
            foreach (var p in outline)
            {
                loX = Math.Min(loX, p.X); hiX = Math.Max(hiX, p.X);
                loZ = Math.Min(loZ, p.Z); hiZ = Math.Max(hiZ, p.Z);
            }
            var mid = new Vector2((loX + hiX) / 2f, (loZ + hiZ) / 2f);
            var far = new float[Directions];
            foreach (var p in outline)
            {
                var d = new Vector2(p.X - mid.X, p.Z - mid.Y);
                int k = (int)Math.Floor((Math.Atan2(d.X, d.Y) / (2 * Math.PI) + 1) * Directions) % Directions;
                far[k] = Math.Max(far[k], d.Length());
            }
            int empty = 0;
            foreach (float f in far) if (f <= 0f) empty++;
            if (empty > Directions / 2) return false;
            // Directions without a point of their own: between their neighbours.
            var full = (float[])far.Clone();
            for (int k = 0; k < Directions; k++)
            {
                if (far[k] > 0f) continue;
                int a = 1, b = 1;
                while (far[(k + Directions - a) % Directions] <= 0f) a++;
                while (far[(k + b) % Directions] <= 0f) b++;
                full[k] = (far[(k + Directions - a) % Directions] * b + far[(k + b) % Directions] * a) / (a + b);
            }
            double a0 = 0, a1 = 0, b1 = 0, a2 = 0, b2 = 0;
            for (int k = 0; k < Directions; k++)
            {
                double t = 2 * Math.PI * (k + 0.5) / Directions;
                a0 += full[k];
                a1 += full[k] * Math.Cos(t); b1 += full[k] * Math.Sin(t);
                a2 += full[k] * Math.Cos(2 * t); b2 += full[k] * Math.Sin(2 * t);
            }
            slice.Middle = mid;
            slice.A0 = (float)(a0 / Directions);
            slice.A1 = (float)(2 * a1 / Directions); slice.B1 = (float)(2 * b1 / Directions);
            slice.A2 = (float)(2 * a2 / Directions); slice.B2 = (float)(2 * b2 / Directions);
            float over = 0f;                                  // grown until it clears every point
            foreach (var p in outline)
            {
                var d = new Vector2(p.X - mid.X, p.Z - mid.Y);
                over = Math.Max(over, d.Length() - slice.Radius(Math.Atan2(d.X, d.Y)));
            }
            slice.A0 += over + clearance;
            return true;
        }

        /// <summary>The radius and the middle at a height (held beyond the slices) and direction.</summary>
        public (Vector2 Middle, float Radius) At(float y, double t)
        {
            float f = High.Y > Low.Y ? Math.Clamp((y - Low.Y) / (High.Y - Low.Y), 0f, 1f) : 0f;
            return (Vector2.Lerp(Low.Middle, High.Middle, f), Low.Radius(t) + (High.Radius(t) - Low.Radius(t)) * f);
        }

        /// <summary>Scale of the armlet's details for this arm (metres per cm of the model).</summary>
        public float Scale(float size) => MeanRadius / Jewels.ArmRadius * size;

        /// <summary>A point of the flat armlet (cm) laid around the arm (metres).</summary>
        public Vector3 Bend(Vector3 p, float size)
        {
            double t = p.X / Jewels.ArmRadius;
            float s = Scale(size);
            var (mid, r) = At(p.Y * s, t);
            r += p.Z * s;
            return new Vector3(mid.X + r * (float)Math.Sin(t), p.Y * s, mid.Y + r * (float)Math.Cos(t));
        }

        /// <summary>The flat armlet laid around the arm; normals turned with the surface.</summary>
        public JewelMesh Bend(JewelMesh flat, float size)
        {
            const float e = 0.02f;
            return flat.Map((p, n) =>
            {
                Vector3 at = Bend(p, size);
                Vector3 dx = Bend(p + new Vector3(e, 0, 0), size) - at, dy = Bend(p + new Vector3(0, e, 0), size) - at,
                        dz = Bend(p + new Vector3(0, 0, e), size) - at;
                // Normals go by the cofactors of the map (inverse transpose).
                Vector3 m = Vector3.Cross(dy, dz) * n.X + Vector3.Cross(dz, dx) * n.Y + Vector3.Cross(dx, dy) * n.Z;
                return (at, m.LengthSquared() > 1e-30f ? Vector3.Normalize(m) : n);
            });
        }

        /// <summary>The largest difference between two fits' surfaces, m.</summary>
        public float Difference(ArmFit o)
        {
            float worst = 0f;
            foreach (var (a, b) in new[] { (Low, o.Low), (High, o.High) })
                for (int k = 0; k < Directions; k++)
                {
                    double t = 2 * Math.PI * k / Directions;
                    worst = Math.Max(worst, Math.Abs(a.Radius(t) - b.Radius(t)) + (a.Middle - b.Middle).Length());
                }
            return Math.Max(worst, Math.Abs(High.Y - o.High.Y) * 0.2f);
        }
    }
}
