using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>Fits of simple shapes to measured skin points.</summary>
    public static class BodyShapes
    {
        /// <summary>The ball nearest to the points (least squares); false for too few or flat ones.</summary>
        public static bool Ball(IReadOnlyList<Vector3> points, out Vector3 centre, out float radius)
        {
            centre = default;
            radius = 0f;
            if (points.Count < 8) return false;
            Vector3 mean = Vector3.Zero;
            foreach (var p in points) mean += p;
            mean /= points.Count;
            // |q|^2 = 2 q.c + k with q = p - mean: a 4x4 system.
            var m = new double[4, 5];
            foreach (var p in points)
            {
                Vector3 q = p - mean;
                var row = new double[] { 2 * q.X, 2 * q.Y, 2 * q.Z, 1 };
                double rhs = q.LengthSquared();
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++) m[i, j] += row[i] * row[j];
                    m[i, 4] += row[i] * rhs;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                int best = i;
                for (int r = i + 1; r < 4; r++) if (Math.Abs(m[r, i]) > Math.Abs(m[best, i])) best = r;
                if (Math.Abs(m[best, i]) < 1e-14) return false;
                for (int j = 0; j < 5; j++) (m[i, j], m[best, j]) = (m[best, j], m[i, j]);
                for (int r = 0; r < 4; r++)
                {
                    if (r == i) continue;
                    double f = m[r, i] / m[i, i];
                    for (int j = i; j < 5; j++) m[r, j] -= f * m[i, j];
                }
            }
            var c = new Vector3((float)(m[0, 4] / m[0, 0]), (float)(m[1, 4] / m[1, 1]), (float)(m[2, 4] / m[2, 2]));
            double k = m[3, 4] / m[3, 3], r2 = k + c.LengthSquared();
            if (!(r2 > 0)) return false;
            centre = mean + c;
            radius = (float)Math.Sqrt(r2);
            return float.IsFinite(radius);
        }

        /// <summary>The middle and the mean radius of a cut through a limb (points of the outline, in the cut's plane).</summary>
        public static bool Ring(IReadOnlyList<Vector3> outline, Vector3 right, Vector3 forward, out Vector3 centre, out Vector2 half, out float radius)
        {
            centre = default;
            half = default;
            radius = 0f;
            if (outline.Count < 8) return false;
            float loU = float.MaxValue, hiU = float.MinValue, loV = float.MaxValue, hiV = float.MinValue;
            Vector3 mean = Vector3.Zero;
            foreach (var p in outline)
            {
                float u = Vector3.Dot(p, right), v = Vector3.Dot(p, forward);
                loU = Math.Min(loU, u); hiU = Math.Max(hiU, u);
                loV = Math.Min(loV, v); hiV = Math.Max(hiV, v);
                mean += p;
            }
            mean /= outline.Count;
            centre = mean + right * ((loU + hiU) / 2f - Vector3.Dot(mean, right)) + forward * ((loV + hiV) / 2f - Vector3.Dot(mean, forward));
            half = new Vector2((hiU - loU) / 2f, (hiV - loV) / 2f);
            foreach (var p in outline) radius += Vector3.Distance(p, centre);
            radius /= outline.Count;
            return radius > 1e-4f;
        }

        /// <summary>How deep a point is inside a skin (m; 0 = outside): the skin turns around it by more than half (generalised winding
        /// number, right for skins with an open end too), and the distance to the nearest triangle.</summary>
        public static float DepthInside(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> triangles, Vector3 p, float reach)
        {
            float best = reach * reach;
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3 a = vertices[triangles[t]];
                if ((a - p).LengthSquared() > 4f * reach * reach) continue;
                best = Math.Min(best, (p - Closest(p, a, vertices[triangles[t + 1]], vertices[triangles[t + 2]])).LengthSquared());
            }
            if (best >= reach * reach) return 0f;             // nowhere near
            double solid = 0;
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3 a = vertices[triangles[t]] - p, b = vertices[triangles[t + 1]] - p, c = vertices[triangles[t + 2]] - p;
                float la = a.Length(), lb = b.Length(), lc = c.Length();
                solid += 2 * Math.Atan2(Vector3.Dot(a, Vector3.Cross(b, c)), la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb);
            }
            return Math.Abs(solid) > 2 * Math.PI ? (float)Math.Sqrt(best) : 0f;
        }

        /// <summary>The point of a triangle nearest to p.</summary>
        public static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }

        public static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float l2 = ab.LengthSquared(), t = l2 < 1e-12f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0f, 1f);
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>How far along a ray (0..<paramref name="most"/>) the last of the triangles is; negative = none.</summary>
        public static float LastHit(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> triangles, Vector3 from, Vector3 direction, float most)
        {
            float last = -1f;
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3 a = vertices[triangles[t]];
                Vector3 d = a - from;
                if (d.LengthSquared() > 4f * (most + 0.1f) * (most + 0.1f)) continue;
                Vector3 e1 = vertices[triangles[t + 1]] - a, e2 = vertices[triangles[t + 2]] - a;
                Vector3 p = Vector3.Cross(direction, e2);
                float det = Vector3.Dot(e1, p);
                if (Math.Abs(det) < 1e-12f) continue;
                Vector3 s = from - a;
                float u = Vector3.Dot(s, p) / det;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(direction, q) / det;
                if (v < 0f || u + v > 1f) continue;
                float hit = Vector3.Dot(e2, q) / det;
                if (hit >= 0f && hit <= most && hit > last) last = hit;
            }
            return last;
        }
    }
}
