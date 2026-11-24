using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// Which way the ring through the nipple hangs. It can only swing about the piercing (its axis across the nipple), so its
    /// direction is an angle in the plane of the nipple's forward and down: 0 = straight out, 90 degrees = down the breast, negative
    /// = up. How far it can swing either way until it lies on her breast is measured from a cut through her skin
    /// (<see cref="Limits"/>).
    /// </summary>
    public static class RingHang
    {
        public const double Furthest = 1.95;              // 112 degrees

        /// <summary>The angle the ring wants: between straight down and the chain's pull (weight 0..1).</summary>
        public static double Angle(Vector3 forward, Vector3 up, Vector3 down, Vector3 pull, float weight)
        {
            Vector3 d = down;
            if (pull.LengthSquared() > 1e-12f) d = down * (1f - weight) + Vector3.Normalize(pull) * weight;
            float f = Vector3.Dot(d, forward), u = Vector3.Dot(d, up);
            if (f * f + u * u < 1e-6f) return 0;              // everything pulls across: straight out
            return Math.Atan2(-u, f);
        }

        /// <summary>Into the limits; an angle behind her breast comes to the nearer limit.</summary>
        public static double Clamp(double angle, double low, double high) => Math.Min(Math.Max(angle, low), high);

        public static Vector3 Direction(double angle, Vector3 forward, Vector3 up) =>
            Vector3.Normalize(forward * (float)Math.Cos(angle) - up * (float)Math.Sin(angle));

        /// <summary>
        /// How far the ring can swing up (negative) and down, from her skin cut by the swing plane: points as (forward, up) from the
        /// pierced point, metres. The ring's end, <paramref name="reach"/> away, has to stay <paramref name="margin"/> outside the skin.
        /// </summary>
        public static (double Low, double High) Limits(IReadOnlyList<Vector2> skin, float reach, float margin)
        {
            const int bins = 90;                               // 4 degrees each
            var far = new float[bins];
            foreach (var p in skin)
            {
                float r = p.Length();
                if (r > reach * 2.5f) continue;
                int k = (int)((Math.Atan2(-p.Y, p.X) / (2 * Math.PI) + 1) * bins) % bins;
                foreach (int near in new[] { k, (k + 1) % bins, (k + bins - 1) % bins }) far[near] = Math.Max(far[near], r);
            }
            double Walk(int way)
            {
                double step = 2 * Math.PI / bins * way, angle = 0;
                while (Math.Abs(angle + step) < Furthest)
                {
                    int k = (int)(((angle + step) / (2 * Math.PI) + 1) * bins) % bins;
                    // The skin as far out as the ring's end: it would touch. (Nearer to the pierced point: the nipple itself.)
                    if (far[k] + margin > reach) break;
                    angle += step;
                }
                return angle;
            }
            return (Walk(-1), Walk(1));
        }
    }
}
