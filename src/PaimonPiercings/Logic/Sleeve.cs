using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    public enum SleeveKind { None, Tight, Loose }

    /// <summary>Cloth around her arm, from a cut through it (points in the armlet's frame) and the arm's own cut.</summary>
    public static class Sleeve
    {
        /// <summary>How far a point lies above the skin (m).</summary>
        public static float Above(Vector3 p, ArmFit.Slice skin)
        {
            var d = new Vector2(p.X, p.Z) - skin.Middle;
            return d.Length() - skin.Radius(Math.Atan2(d.X, d.Y));
        }

        /// <summary>None: not all around the arm (a hem, a coat slipped off). Tight: on the skin, nowhere <paramref name="loose"/> off it
        /// over more than a fifth of the way round.</summary>
        public static SleeveKind Judge(IReadOnlyList<Vector3> cut, ArmFit.Slice skin, float loose)
        {
            const int bins = 16;
            var far = new float[bins];
            var has = new bool[bins];
            foreach (var p in cut)
            {
                var d = new Vector2(p.X, p.Z) - skin.Middle;
                int k = (int)((Math.Atan2(d.X, d.Y) / (2 * Math.PI) + 1) * bins) % bins;
                has[k] = true;
                far[k] = Math.Max(far[k], Above(p, skin));
            }
            int around = 0, off = 0;
            for (int k = 0; k < bins; k++)
            {
                if (!has[k]) continue;
                around++;
                if (far[k] > loose) off++;
            }
            if (around < bins * 0.6f) return SleeveKind.None;
            return off > bins * 0.2f ? SleeveKind.Loose : SleeveKind.Tight;
        }

        /// <summary>The sleeve's radius around the arm: most of its points are within it.</summary>
        public static float Radius(IReadOnlyList<Vector3> cut, ArmFit.Slice skin)
        {
            if (cut.Count == 0) return 0f;
            var r = new List<float>();
            foreach (var p in cut) r.Add((new Vector2(p.X, p.Z) - skin.Middle).Length());
            r.Sort();
            return r[(int)((r.Count - 1) * 0.9f)];
        }
    }
}
