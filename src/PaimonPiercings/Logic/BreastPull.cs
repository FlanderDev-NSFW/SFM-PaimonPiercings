using System;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// What a taut chain does to her breast (after NippleTether's): it draws the nipple out towards the pull, up to
    /// <see cref="MaxStretch"/>. Fed every frame with how much the chain is too short, measured from where the nipple is drawn
    /// (already pulled by <see cref="Offset"/>): the offset grows by what is missing, holds while the chain is just taut, and goes back
    /// when it hangs slack - no further than the slack there is, so a held breast does not tremble. World space, metres.
    /// </summary>
    public sealed class BreastPull
    {
        public float MaxStretch = 0.15f;
        public float Tolerance = 0.004f;     // taut, but not to be drawn out further
        public float ReturnSeconds = 0.25f;
        public float MaxSpeed = 2.5f;        // m/s the nipple can be drawn out or spring back

        /// <summary>How far the nipple is drawn out of its place.</summary>
        public Vector3 Offset { get; private set; }

        /// <summary>How many times its length the breast is stretched when its nipple, at <paramref name="nipple"/> from its root, is drawn by
        /// an offset: only as far as that goes outwards. (Stretching it by the size of the pull, as NippleTether does, lengthens it away
        /// from a chain that pulls sideways or back.)</summary>
        public static float Elongation(Vector3 nipple, Vector3 offset, float share, float most)
        {
            float length = nipple.Length();
            if (length < 1e-4f) return 1f;
            return 1f + Math.Clamp(share * ((nipple + offset).Length() / length - 1f), 0f, Math.Max(0f, most));
        }

        public void Reset()
        {
            Offset = Vector3.Zero;
        }

        /// <param name="missing">How much the chain is too short (m), 0 = it reaches.</param>
        /// <param name="slack">How much longer it is than it needs to be (m), 0 = taut.</param>
        /// <param name="direction">The way it leaves the nipple.</param>
        public void Update(float dt, float missing, float slack, Vector3 direction)
        {
            if (!(dt > 0f) || !float.IsFinite(missing + slack)) return;
            Vector3 want = Offset;
            if (missing > Tolerance && direction.LengthSquared() > 1e-12f)
            {
                Vector3 way = Vector3.Normalize(direction);
                want += way * (missing - Tolerance * 0.5f);
            }
            else if (missing <= 0f && slack > Tolerance)
            {
                float len = Offset.Length();
                float back = Math.Min(len * (1f - (float)Math.Exp(-dt / Math.Max(ReturnSeconds, 1e-3f))), (slack - Tolerance) * 0.6f);
                want = len < 5e-4f ? Vector3.Zero : want * (1f - back / len);
            }
            float most = want.Length();
            if (most > MaxStretch) want *= MaxStretch / most;
            Vector3 step = want - Offset;
            float max = MaxSpeed * dt;
            if (step.Length() > max) step *= max / step.Length();
            Offset += step;
        }
    }
}
