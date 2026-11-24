using System;
using System.Collections.Generic;
using System.Globalization;
using PaimonPiercings.Logic;
using SfmKit.Pure;
using UnityEngine;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;
using Collider = PaimonPiercings.Logic.Collider;

namespace PaimonPiercings
{
    /// <summary>
    /// Her body as it is drawn: the nipples' tips, her arms under the armlets, what she wears over them, and the shapes the chains
    /// lie on (torso, breasts, arms, thighs), each measured on that part's own skin (<see cref="Skin"/>) and kept in its bone's
    /// frame, so they follow her between measurements.
    /// </summary>
    internal sealed class BodyMeter
    {
        private struct Round
        {
            public Transform Bone;
            public Vector3 Local;       // the middle, in the bone's frame
            public float Radius;
        }

        private struct Oval
        {
            public Transform Bone;
            public Vector3 Local, Right, Forward;   // in the bone's frame
            public NVector2 Half;
        }

        private Animator _anim;
        private Transform _leftBreast, _rightBreast;
        private Skin _body;
        private readonly List<Skin> _clothes = new List<Skin>();
        private readonly List<Round> _limbs = new List<Round>();   // pairs: a capsule's ends
        private readonly List<Round> _breasts = new List<Round>();
        private readonly List<Oval> _torso = new List<Oval>();
        public string Shapes = "not measured";

        public bool HasBody => _body != null;
        public string Clothes
        {
            get
            {
                var names = new List<string>();
                foreach (var c in _clothes) if (c.Drawn) names.Add(c.Renderer.name);
                return names.Count == 0 ? "none" : string.Join("+", names);
            }
        }

        public void Use(Animator anim, SkinnedMeshRenderer body, Transform leftBreast, Transform rightBreast)
        {
            _anim = anim;
            _leftBreast = leftBreast;
            _rightBreast = rightBreast;
            _body = body == null ? null : new Skin(body);
            _clothes.Clear();
            _limbs.Clear();
            _breasts.Clear();
            _torso.Clear();
        }

        /// <summary>Bake her skin and the clothes near her chest and arms as drawn now; false without a body.</summary>
        public bool Bake()
        {
            if (_body == null || !_body.Bake()) return false;
            FindClothes();
            var fresh = new List<Skin>();
            if (!_body.Sorted) fresh.Add(_body);
            for (int i = _clothes.Count - 1; i >= 0; i--)
            {
                if (_clothes[i].Renderer == null) { _clothes.RemoveAt(i); continue; }
                if (!_clothes[i].Drawn) continue;
                if (!_clothes[i].Bake()) continue;
                if (!_clothes[i].Sorted) fresh.Add(_clothes[i]);
            }
            if (fresh.Count > 0) Skin.Sort(_anim, _leftBreast, _rightBreast, fresh);
            return true;
        }

        /// <summary>The skinned meshes of what she wears: everything under her animator but the body, its hidden twin, the hair and
        /// what hangs at her hips.</summary>
        private void FindClothes()
        {
            foreach (var r in _anim.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled || r == _body.Renderer) continue;
                if (r.name == "Body.001" || Under(r.transform, "Head") || Under(r.transform, "Anal")) continue;
                bool known = false;
                foreach (var c in _clothes) known |= c.Renderer == r;
                if (!known) _clothes.Add(new Skin(r));
            }
        }

        private bool Under(Transform t, string name)
        {
            for (var x = t; x != null && x != _anim.transform; x = x.parent) if (x.name == name) return true;
            return false;
        }

        /// <summary>The nipple's tip near a piercing point; false without one.</summary>
        public bool Tip(NVector3 point, NVector3 forward, float pointScale, out NVector3 tip, out int vertex)
        {
            vertex = NippleApex.Find(_body.World, point, forward, NippleApex.Radius(pointScale));
            tip = vertex < 0 ? point : _body.World[vertex];
            return vertex >= 0;
        }

        public const float Reach = 0.06f;

        /// <summary>How far in front of a point the outermost cloth lies (m; negative = bare, up to <see cref="Reach"/>). A coat over
        /// it, even further out, is told in <paramref name="coat"/>.</summary>
        public float Covered(NVector3 tip, NVector3 forward, out bool coat)
        {
            float most = -1f;
            coat = false;
            foreach (var c in _clothes)
                if (!c.Drawn || c.Triangles == null) continue;
                else if (c.Coat) coat |= BodyShapes.LastHit(c.World, c.Triangles, tip - forward * 0.004f, forward, 0.15f) >= 0f;
                else
                    most = Math.Max(most, BodyShapes.LastHit(c.World, c.Triangles, tip - forward * 0.004f, forward, Reach) - 0.004f);
            return most;
        }

        /// <summary>The skin (and cloth) around a nipple cut by the ring's swing plane, as (forward, up) from the pierced point.</summary>
        public List<NVector2> NippleCut(NVector3 pierced, NVector3 axis, NVector3 forward, NVector3 up, bool withClothes)
        {
            var cut = new List<NVector3>();
            LimbGirth.Slice(_body.World, _body.Of(Part.LeftBreast), pierced, axis, 0.09f, cut);
            LimbGirth.Slice(_body.World, _body.Of(Part.RightBreast), pierced, axis, 0.09f, cut);
            LimbGirth.Slice(_body.World, _body.Of(Part.Torso), pierced, axis, 0.09f, cut);
            if (withClothes)
                foreach (var c in _clothes)
                    if (c.Drawn && !c.Coat && c.Triangles != null) LimbGirth.Slice(c.World, c.Triangles, pierced, axis, 0.09f, cut);
            var result = new List<NVector2>(cut.Count);
            foreach (var p in cut) result.Add(new NVector2(NVector3.Dot(p - pierced, forward), NVector3.Dot(p - pierced, up)));
            return result;
        }

        /// <summary>A sleeve further off her arm than this is loose: the armlet is under it (m).</summary>
        public const float LooseSleeve = 0.004f;

        /// <summary>The arm's shape in the armlet's frame (<paramref name="origin"/>, <paramref name="rotation"/>: z to the crest, y to
        /// the shoulder) between heights 0 and <paramref name="height"/>, a tight sleeve included; null where there is no clean
        /// outline. <paramref name="sleeveRadius"/>: of a loose sleeve over it (m; 0 = none).</summary>
        public ArmFit Fit(bool left, NVector3 origin, NQuaternion rotation, float height, float near, float clearance, out float sleeveRadius)
        {
            Part part = left ? Part.LeftUpperArm : Part.RightUpperArm;
            sleeveRadius = 0f;
            if (_body.Of(part).Length == 0) return null;
            NVector3 up = NVector3.Transform(NVector3.UnitY, rotation);
            var inverse = NQuaternion.Conjugate(rotation);
            List<NVector3> Outline(Skin skin, float y)
            {
                var cut = new List<NVector3>();
                LimbGirth.Slice(skin.World, skin == _body ? skin.Of(part) : skin.SleeveOf(left), origin + up * y, up, near, cut);
                for (int i = 0; i < cut.Count; i++) cut[i] = NVector3.Transform(cut[i] - origin, inverse);
                return cut;
            }
            float[] levels = { 0.04f, 0.25f, 0.5f, 0.75f, 0.96f };
            var outlines = new List<NVector3>[levels.Length];
            for (int i = 0; i < levels.Length; i++) outlines[i] = Outline(_body, height * levels[i]);
            if (!ArmFit.TryFit(outlines[2], 0f, 0f, out var skinMiddle)) return null;
            foreach (var c in _clothes)
            {
                if (!c.Drawn || c.SleeveOf(left).Length == 0) continue;
                // Around the arm (not a hem beside it), and on it or off it?
                var middle = Outline(c, height * 0.5f);
                var sleeve = Sleeve.Judge(middle, skinMiddle, LooseSleeve);
                if (c.Coat && sleeve == SleeveKind.Tight) sleeve = SleeveKind.Loose;
                if (sleeve == SleeveKind.Loose) sleeveRadius = Math.Max(sleeveRadius, Math.Min(0.12f, Sleeve.Radius(middle, skinMiddle)));
                if (sleeve != SleeveKind.Tight) continue;
                for (int i = 0; i < levels.Length; i++)
                    foreach (var q in Outline(c, height * levels[i]))
                        if (Sleeve.Above(q, skinMiddle) < LooseSleeve) outlines[i].Add(q);
            }
            var fit = new ArmFit();
            if (!ArmFit.TryFit(outlines[0], height * levels[0], clearance, out fit.Low)) return null;
            if (!ArmFit.TryFit(outlines[4], height * levels[4], clearance, out fit.High)) return null;
            float over = 0f;                                  // a bulge between the two
            for (int i = 1; i < 4; i++)
                foreach (var p in outlines[i])
                {
                    var (mid, _) = fit.At(p.Y, 0);
                    double t = Math.Atan2(p.X - mid.X, p.Z - mid.Y);
                    over = Math.Max(over, (new NVector2(p.X, p.Z) - mid).Length() + clearance - fit.At(p.Y, t).Radius);
                }
            fit.Low.A0 += over;
            fit.High.A0 += over;
            return fit;
        }

        // --- the shapes the chains lie on --------------------------------------------------------------------------------------

        /// <summary>Measure the shapes from the last bake.</summary>
        public void MeasureShapes()
        {
            if (_body == null || !_body.Sorted) return;
            _limbs.Clear();
            _breasts.Clear();
            _torso.Clear();
            Limb(Part.LeftUpperArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.25f, 0.85f);
            Limb(Part.RightUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.25f, 0.85f);
            Limb(Part.LeftLowerArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.12f, 0.85f);
            Limb(Part.RightLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.12f, 0.85f);
            Limb(Part.LeftThigh, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.3f, 0.85f);
            Limb(Part.RightThigh, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.3f, 0.85f);
            Breast(Part.LeftBreast, _leftBreast);
            Breast(Part.RightBreast, _rightBreast);
            Torso();
            var sb = new System.Text.StringBuilder();
            sb.Append("limbs ");
            for (int i = 0; i + 1 < _limbs.Count; i += 2) sb.Append(Cm(_limbs[i].Radius)).Append('-').Append(Cm(_limbs[i + 1].Radius)).Append(' ');
            sb.Append("breasts ");
            foreach (var b in _breasts) sb.Append(Cm(b.Radius)).Append(' ');
            sb.Append("torso ");
            foreach (var o in _torso) sb.Append(Cm(o.Half.X)).Append('x').Append(Cm(o.Half.Y)).Append(' ');
            Shapes = sb.ToString() + "cm";
        }

        private void Limb(Part part, HumanBodyBones from, HumanBodyBones to, float f0, float f1)
        {
            Transform a = _anim.GetBoneTransform(from), b = _anim.GetBoneTransform(to);
            if (a == null || b == null) return;
            NVector3 pa = Glue.N(a.position), pb = Glue.N(b.position), axis = NVector3.Normalize(pb - pa);
            NVector3 right = Across(axis), forward = NVector3.Cross(axis, right);
            var ends = new List<Round>();
            foreach (float f in new[] { f0, f1 })
            {
                var cut = new List<NVector3>();
                LimbGirth.Slice(_body.World, _body.Of(part), NVector3.Lerp(pa, pb, f), axis, NVector3.Distance(pa, pb) * 0.6f, cut);
                if (!BodyShapes.Ring(cut, right, forward, out NVector3 c, out _, out float r)) return;
                ends.Add(new Round { Bone = a, Local = a.InverseTransformPoint(Glue.U(c)), Radius = r });
            }
            _limbs.AddRange(ends);
        }

        private void Breast(Part part, Transform bone)
        {
            int[] tris = _body.Of(part);
            var points = new List<NVector3>(tris.Length);
            foreach (int i in new HashSet<int>(tris)) points.Add(_body.World[i]);
            if (!BodyShapes.Ball(points, out NVector3 c, out float r) || r > 0.3f) return;
            _breasts.Add(new Round { Bone = bone, Local = bone.InverseTransformPoint(Glue.U(c)), Radius = r });
        }

        private void Torso()
        {
            Transform hips = _anim.GetBoneTransform(HumanBodyBones.Hips), spine = _anim.GetBoneTransform(HumanBodyBones.Spine),
                      chest = _anim.GetBoneTransform(HumanBodyBones.Chest), neck = _anim.GetBoneTransform(HumanBodyBones.Neck),
                      l = _anim.GetBoneTransform(HumanBodyBones.LeftUpperArm), r = _anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (hips == null || spine == null || chest == null || neck == null || l == null || r == null) return;
            NVector3 ph = Glue.N(hips.position), pn = Glue.N(neck.position), axis = NVector3.Normalize(pn - ph);
            NVector3 right = Glue.N(r.position - l.position);
            right = NVector3.Normalize(right - axis * NVector3.Dot(right, axis));
            NVector3 forward = NVector3.Cross(right, axis);
            float length = NVector3.Distance(ph, pn), hs = NVector3.Dot(Glue.N(spine.position) - ph, axis) / length, hc = NVector3.Dot(Glue.N(chest.position) - ph, axis) / length;
            foreach (float f in new[] { -0.05f, 0.12f, 0.28f, 0.44f, 0.6f, 0.76f })
            {
                var cut = new List<NVector3>();
                LimbGirth.Slice(_body.World, _body.Of(Part.Torso), ph + axis * (length * f), axis, length * 0.7f, cut);
                if (!BodyShapes.Ring(cut, right, forward, out NVector3 c, out NVector2 half, out _)) continue;
                Transform bone = f < (0f + hs) / 2f ? hips : f < (hs + hc) / 2f + 0.05f ? spine : chest;
                _torso.Add(new Oval
                {
                    Bone = bone, Local = bone.InverseTransformPoint(Glue.U(c)), Half = half,
                    Right = bone.InverseTransformDirection(Glue.U(right)), Forward = bone.InverseTransformDirection(Glue.U(forward)),
                });
            }
        }

        private static NVector3 Across(NVector3 axis) =>
            NVector3.Normalize(NVector3.Cross(axis, Math.Abs(axis.Y) < 0.9f ? NVector3.UnitY : NVector3.UnitX));

        /// <summary>The shapes where she is now.</summary>
        public void AddColliders(List<Collider> to)
        {
            for (int i = 0; i + 1 < _limbs.Count; i += 2)
            {
                Round a = _limbs[i], b = _limbs[i + 1];
                to.Add(Collider.Capsule(Glue.N(a.Bone.TransformPoint(a.Local)), a.Radius, Glue.N(b.Bone.TransformPoint(b.Local)), b.Radius));
            }
            foreach (var b in _breasts) to.Add(Collider.Ball(Glue.N(b.Bone.TransformPoint(b.Local)), b.Radius));
            for (int i = 0; i + 1 < _torso.Count; i++)
            {
                Oval a = _torso[i], b = _torso[i + 1];
                to.Add(Collider.Tube(Glue.N(a.Bone.TransformPoint(a.Local)), a.Half, Glue.N(b.Bone.TransformPoint(b.Local)), b.Half,
                                     Glue.N(a.Bone.TransformDirection(a.Right)), Glue.N(a.Bone.TransformDirection(a.Forward))));
            }
        }

        private static string Cm(float m) => (m * 100f).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
