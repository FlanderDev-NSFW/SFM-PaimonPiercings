using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    public enum JewelMaterial { Gold = 0, Ruby = 1 }

    /// <summary>A mesh put together from simple pieces (tubes, balls, sheets), one index list per material. Pure geometry; a
    /// triangle's front is where cross(b - a, c - a) points (Unity's convention), made to agree with the normals.</summary>
    public sealed class JewelMesh
    {
        public readonly List<Vector3> Positions = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public Vector2[] Uvs; // null = none
        public readonly List<int>[] Indices = { new List<int>(), new List<int>() };

        private void Tri(JewelMaterial m, int a, int b, int c)
        {
            Vector3 f = Vector3.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a]);
            if (f.LengthSquared() < 1e-14f) return;
            var list = Indices[(int)m];
            list.Add(a);
            if (Vector3.Dot(f, Normals[a] + Normals[b] + Normals[c]) >= 0f) { list.Add(b); list.Add(c); }
            else { list.Add(c); list.Add(b); }
        }

        /// <summary>An ellipsoid with half axes <paramref name="r"/>.</summary>
        public void Ball(Vector3 centre, Vector3 r, int around = 8, int rings = 5, JewelMaterial m = JewelMaterial.Gold)
        {
            int first = Positions.Count;
            for (int i = 0; i <= rings; i++)
            {
                double p = Math.PI * i / rings;
                for (int k = 0; k <= around; k++)
                {
                    double a = 2 * Math.PI * k / around;
                    var u = new Vector3((float)(Math.Sin(p) * Math.Cos(a)), (float)Math.Cos(p), (float)(Math.Sin(p) * Math.Sin(a)));
                    Positions.Add(centre + u * r);
                    Normals.Add(Vector3.Normalize(u / r));
                }
            }
            Grid(first, rings, around, m);
        }

        public void Ball(Vector3 centre, float r, int around = 8, int rings = 5, JewelMaterial m = JewelMaterial.Gold) =>
            Ball(centre, new Vector3(r), around, rings, m);

        private void Grid(int first, int rows, int columns, JewelMaterial m)
        {
            int w = columns + 1;
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < columns; k++)
                {
                    int a = first + i * w + k, b = a + 1, c = a + w, d = c + 1;
                    Tri(m, a, c, b);
                    Tri(m, b, c, d);
                }
        }

        /// <summary>A round wire along <paramref name="path"/>; <paramref name="radius"/> by the share of the way (0..1).
        /// <paramref name="side"/>: a direction never along the path (the rings' first axis is taken from it).</summary>
        public void Tube(IReadOnlyList<Vector3> path, Func<float, float> radius, bool closed, Vector3 side, int sides = 7, JewelMaterial m = JewelMaterial.Gold, bool caps = true)
        {
            int n = path.Count, first = Positions.Count, rows = closed ? n : n - 1;
            for (int i = 0; i <= rows; i++)
            {
                int at = i % n;
                Vector3 before = path[closed ? (at + n - 1) % n : Math.Max(0, at - 1)], after = path[closed ? (at + 1) % n : Math.Min(n - 1, at + 1)];
                Vector3 t = Vector3.Normalize(after - before);
                Vector3 u = Vector3.Normalize(side - t * Vector3.Dot(side, t)), v = Vector3.Cross(t, u);
                float r = radius((float)i / rows);
                for (int k = 0; k <= sides; k++)
                {
                    double a = 2 * Math.PI * k / sides;
                    Vector3 d = u * (float)Math.Cos(a) + v * (float)Math.Sin(a);
                    Positions.Add(path[at] + d * r);
                    Normals.Add(d);
                }
            }
            Grid(first, rows, sides, m);
            if (closed || !caps) return;
            // Rounded ends.
            Ball(path[0], radius(0f), 6, 4, m);
            Ball(path[n - 1], radius(1f), 6, 4, m);
        }

        public void Tube(IReadOnlyList<Vector3> path, float radius, bool closed, Vector3 side, int sides = 7, JewelMaterial m = JewelMaterial.Gold) =>
            Tube(path, _ => radius, closed, side, sides, m);

        /// <summary>A sheet over a grid: <paramref name="at"/>(row, column), smooth normals on <paramref name="outward"/>'s side
        /// (null: away from the sheet's middle). <paramref name="wrap"/>: the last column lies on the first one.</summary>
        public void Sheet(int rows, int columns, Func<int, int, Vector3> at, Vector3? outward, bool wrap = false, JewelMaterial m = JewelMaterial.Gold)
        {
            int first = Positions.Count, w = columns + 1;
            Vector3 middle = Vector3.Zero;
            for (int i = 0; i <= rows; i++)
                for (int k = 0; k <= columns; k++)
                {
                    Positions.Add(at(i, k));
                    Normals.Add(Vector3.Zero);
                    middle += Positions[Positions.Count - 1];
                }
            middle /= (rows + 1) * w;
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < columns; k++)
                {
                    int a = first + i * w + k, b = a + 1, c = a + w, d = c + 1;
                    Vector3 f = Vector3.Cross(Positions[c] - Positions[a], Positions[b] - Positions[a])
                              + Vector3.Cross(Positions[b] - Positions[d], Positions[c] - Positions[d]);
                    Normals[a] += f;
                    Normals[b] += f;
                    Normals[c] += f;
                    Normals[d] += f;
                }
            float sign = 0f;
            for (int q = first; q < Positions.Count; q++) sign += Vector3.Dot(Normals[q], outward ?? Positions[q] - middle);
            for (int i = 0; wrap && i <= rows; i++)
            {
                int a = first + i * w, b = a + columns;
                Normals[a] = Normals[b] = Normals[a] + Normals[b];
            }
            for (int q = first; q < Positions.Count; q++)
            {
                Vector3 n = Normals[q] * (sign < 0f ? -1f : 1f);
                Normals[q] = n.LengthSquared() > 1e-16f ? Vector3.Normalize(n) : Vector3.Normalize(outward ?? Positions[q] - middle);
            }
            Grid(first, rows, columns, m);
        }

        /// <summary>The same mesh with every point and normal mapped (triangles kept: the map must not mirror).</summary>
        public JewelMesh Map(Func<Vector3, Vector3, (Vector3 Position, Vector3 Normal)> map)
        {
            var r = new JewelMesh();
            for (int i = 0; i < Positions.Count; i++)
            {
                var (p, n) = map(Positions[i], Normals[i]);
                r.Positions.Add(p);
                r.Normals.Add(n);
            }
            for (int k = 0; k < Indices.Length; k++) r.Indices[k].AddRange(Indices[k]);
            r.Uvs = Uvs;
            return r;
        }
    }
}
