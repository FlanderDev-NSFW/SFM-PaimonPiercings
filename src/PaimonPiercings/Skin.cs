using System;
using System.Collections.Generic;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace PaimonPiercings
{
    /// <summary>Which part of her a piece of skin or cloth moves with.</summary>
    internal enum Part : sbyte { Torso, LeftUpperArm, RightUpperArm, LeftLowerArm, RightLowerArm, LeftThigh, RightThigh, LeftBreast, RightBreast, Other }

    /// <summary>
    /// One skinned mesh on her (the body, a piece of clothing), baked as drawn (in onPreCull), and which part of her each vertex
    /// belongs to. The meshes have no readable bone weights, so the parts are found by moving their bones apart and baking again:
    /// what follows a bone by more than half belongs to it. A distance test would take neighbouring parts too.
    /// </summary>
    internal sealed class Skin
    {
        public readonly SkinnedMeshRenderer Renderer;
        public NVector3[] World = Array.Empty<NVector3>();
        public int[] Triangles;
        private int[][] _byPart;
        private int[][] _sleeves; // left, right: triangles with any corner on the arm
        /// <summary>A coat (the game's ClothesParent): hangs loose over everything else.</summary>
        public readonly bool Coat;
        private static Mesh _bake;

        public Skin(SkinnedMeshRenderer renderer)
        {
            Renderer = renderer;
            for (var t = renderer.transform.parent; t != null; t = t.parent) if (t.name == "ClothesParent") Coat = true;
        }

        public bool Drawn => Renderer != null && Renderer.enabled && Renderer.gameObject.activeInHierarchy && Renderer.sharedMesh != null;
        public bool Sorted => _byPart != null;

        /// <summary>The triangles of a part (empty until sorted).</summary>
        public int[] Of(Part p) => _byPart == null ? Array.Empty<int>() : _byPart[(int)p];

        private readonly Dictionary<Part, int[]> _vertices = new Dictionary<Part, int[]>();

        /// <summary>The vertices of a part.</summary>
        public int[] VerticesOf(Part p)
        {
            if (_byPart == null) return Array.Empty<int>();
            if (!_vertices.TryGetValue(p, out var v))
            {
                v = new List<int>(new HashSet<int>(_byPart[(int)p])).ToArray();
                _vertices[p] = v;
            }
            return v;
        }

        /// <summary>The sleeve on an arm: all triangles with a corner that belongs to it.</summary>
        public int[] SleeveOf(bool left) => _sleeves == null ? Array.Empty<int>() : _sleeves[left ? 0 : 1];

        public bool Bake()
        {
            if (!Drawn) return false;
            int before = World.Length;
            World = Read();
            if (World.Length != before) { Triangles = null; _byPart = null; _sleeves = null; _vertices.Clear(); }
            Triangles ??= _bake.triangles;
            return World.Length > 0;
        }

        private NVector3[] Read()
        {
            if (_bake == null) _bake = new Mesh { name = "PaimonPiercings.Bake", hideFlags = HideFlags.DontUnloadUnusedAsset };
            Renderer.BakeMesh(_bake, true);
            Vector3[] verts = _bake.vertices;
            Transform t = Renderer.transform;
            NVector3 pos = Glue.N(t.position), scale = Glue.N(t.lossyScale);
            var r = t.rotation;
            var rot = new NQuaternion(r.x, r.y, r.z, r.w);
            var world = new NVector3[verts.Length];
            for (int i = 0; i < world.Length; i++)
            {
                Vector3 v = verts[i];
                world[i] = pos + NVector3.Transform(new NVector3(v.x, v.y, v.z) * scale, rot);
            }
            return world;
        }

        private const float Shift = 0.5f;

        /// <summary>Sort freshly baked skins into parts (the bones are moved and put back within the call).</summary>
        public static void Sort(Animator anim, Transform leftBreast, Transform rightBreast, List<Skin> skins)
        {
            Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
            var first = new[]
            {
                (B(HumanBodyBones.LeftUpperArm), Vector3.up), (B(HumanBodyBones.RightUpperArm), -Vector3.up),
                (B(HumanBodyBones.LeftUpperLeg), Vector3.right), (B(HumanBodyBones.RightUpperLeg), -Vector3.right),
                (leftBreast, Vector3.forward), (rightBreast, -Vector3.forward),
            };
            var second = new[]
            {
                (B(HumanBodyBones.LeftLowerArm), Vector3.up), (B(HumanBodyBones.RightLowerArm), -Vector3.up),
                (B(HumanBodyBones.LeftLowerLeg), Vector3.right), (B(HumanBodyBones.RightLowerLeg), Vector3.right),
                (B(HumanBodyBones.Neck), Vector3.forward),
            };
            foreach (var (bone, _) in first) if (bone == null) return;
            foreach (var (bone, _) in second) if (bone == null) return;
            var moved = new[] { Moved(first, skins), Moved(second, skins) };
            for (int s = 0; s < skins.Count; s++)
            {
                var skin = skins[s];
                NVector3[] m1 = moved[0][s], m2 = moved[1][s];
                if (m1.Length != skin.World.Length || m2.Length != skin.World.Length) continue;
                var part = new Part[skin.World.Length];
                for (int i = 0; i < part.Length; i++)
                {
                    NVector3 a = (m1[i] - skin.World[i]) / Shift, b = (m2[i] - skin.World[i]) / Shift;
                    part[i] = b.Y > 0.5f ? Part.LeftLowerArm : b.Y < -0.5f ? Part.RightLowerArm : b.X > 0.5f || b.Z > 0.5f ? Part.Other
                            : a.Y > 0.5f ? Part.LeftUpperArm : a.Y < -0.5f ? Part.RightUpperArm : a.X > 0.5f ? Part.LeftThigh : a.X < -0.5f ? Part.RightThigh
                            : a.Z > 0.5f ? Part.LeftBreast : a.Z < -0.5f ? Part.RightBreast : Part.Torso;
                }
                var sleeves = new[] { new List<int>(), new List<int>() };
                var lists = new List<int>[(int)Part.Other + 1];
                for (int p = 0; p < lists.Length; p++) lists[p] = new List<int>();
                for (int t = 0; t + 2 < skin.Triangles.Length; t += 3)
                {
                    int x = skin.Triangles[t], y = skin.Triangles[t + 1], z = skin.Triangles[t + 2];
                    for (int a = 0; a < 2; a++)
                    {
                        Part u = a == 0 ? Part.LeftUpperArm : Part.RightUpperArm, l = a == 0 ? Part.LeftLowerArm : Part.RightLowerArm;
                        if (part[x] != u && part[y] != u && part[z] != u && part[x] != l && part[y] != l && part[z] != l) continue;
                        sleeves[a].Add(x);
                        sleeves[a].Add(y);
                        sleeves[a].Add(z);
                    }
                    if (part[x] != part[y] || part[x] != part[z]) continue;
                    var list = lists[(int)part[x]];
                    list.Add(x);
                    list.Add(y);
                    list.Add(z);
                }
                skin._sleeves = new[] { sleeves[0].ToArray(), sleeves[1].ToArray() };
                skin._byPart = new int[lists.Length][];
                for (int p = 0; p < lists.Length; p++) skin._byPart[p] = lists[p].ToArray();
            }
        }

        private static NVector3[][] Moved((Transform Bone, Vector3 Way)[] bones, List<Skin> skins)
        {
            var home = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++) home[i] = bones[i].Bone.localPosition;
            try
            {
                foreach (var (bone, way) in bones) bone.position += way * Shift;
                var result = new NVector3[skins.Count][];
                for (int s = 0; s < skins.Count; s++) result[s] = skins[s].Read();
                return result;
            }
            finally
            {
                for (int i = 0; i < bones.Length; i++) bones[i].Bone.localPosition = home[i];
            }
        }
    }
}
