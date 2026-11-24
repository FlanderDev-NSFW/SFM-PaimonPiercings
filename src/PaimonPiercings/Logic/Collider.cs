using System;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>A shape the chains stay out of: a ball (a breast), a tapered capsule (a limb), a tube with oval ends (a part of
    /// her torso) or the floor.</summary>
    public readonly struct Collider
    {
        public enum ShapeKind : byte { Ball, Capsule, Tube, Floor }

        public readonly ShapeKind Shape;
        private readonly Vector3 _a, _b, _right, _forward;
        private readonly Vector2 _ra, _rb;      // ball / capsule: X = radius; tube: half widths along right / forward

        private Collider(ShapeKind shape, Vector3 a, Vector3 b, Vector2 ra, Vector2 rb, Vector3 right, Vector3 forward)
        {
            Shape = shape;
            _a = a; _b = b;
            _ra = ra; _rb = rb;
            _right = right; _forward = forward;
        }

        public static Collider Ball(Vector3 centre, float radius) =>
            new Collider(ShapeKind.Ball, centre, centre, new Vector2(radius), new Vector2(radius), default, default);

        public static Collider Capsule(Vector3 a, float radiusA, Vector3 b, float radiusB) =>
            new Collider(ShapeKind.Capsule, a, b, new Vector2(radiusA), new Vector2(radiusB), default, default);

        /// <summary>Everything below a point.</summary>
        public static Collider Floor(Vector3 at) => new Collider(ShapeKind.Floor, at, at, default, default, default, default);

        /// <summary>From an oval around <paramref name="a"/> (half widths along <paramref name="right"/> and <paramref name="forward"/>)
        /// to one around <paramref name="b"/>; open at both ends.</summary>
        public static Collider Tube(Vector3 a, Vector2 ra, Vector3 b, Vector2 rb, Vector3 right, Vector3 forward) =>
            new Collider(ShapeKind.Tube, a, b, ra, rb, Vector3.Normalize(right), Vector3.Normalize(forward));

        /// <summary>How deep <paramref name="p"/> (with <paramref name="margin"/> around it) is inside, and the way out
        /// (<paramref name="normal"/>, unit); 0 or less = outside.</summary>
        public float Depth(Vector3 p, float margin, out Vector3 normal)
        {
            normal = Vector3.UnitY;
            if (Shape == ShapeKind.Floor) return _a.Y + margin - p.Y;
            if (Shape == ShapeKind.Ball) return Round(p, _a, _ra.X + margin, out normal);
            Vector3 ab = _b - _a;
            float len2 = ab.LengthSquared();
            float t = len2 < 1e-12f ? 0f : Vector3.Dot(p - _a, ab) / len2;
            if (Shape == ShapeKind.Capsule)
            {
                t = Math.Clamp(t, 0f, 1f);
                return Round(p, _a + ab * t, _ra.X + (_rb.X - _ra.X) * t + margin, out normal);
            }
            if (t < 0f || t > 1f) return -1f;
            Vector3 d = p - (_a + ab * t);
            Vector2 half = Vector2.Lerp(_ra, _rb, t);
            float u = Vector3.Dot(d, _right), v = Vector3.Dot(d, _forward);
            float r = (float)Math.Sqrt(u * u + v * v);
            if (r < 1e-6f) return -1f;                         // on the axis: no way out is better than another
            float e = (float)Math.Sqrt(u * u / (half.X * half.X) + v * v / (half.Y * half.Y));
            Vector3 n = _right * (u / (half.X * half.X)) + _forward * (v / (half.Y * half.Y));
            normal = Vector3.Normalize(n);
            // The distance to the surface along the way from the axis, seen along the normal.
            float along = Math.Abs(Vector3.Dot(normal, (_right * u + _forward * v) / r));
            return (r / e - r) * along + margin;
        }

        private static float Round(Vector3 p, Vector3 c, float radius, out Vector3 normal)
        {
            Vector3 d = p - c;
            float dist = d.Length();
            normal = dist < 1e-9f ? Vector3.UnitY : d / dist;
            return radius - dist;
        }
    }
}
