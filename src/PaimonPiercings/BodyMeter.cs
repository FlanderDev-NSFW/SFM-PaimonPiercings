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
        private readonly List<List<Round>> _limbs = new List<List<Round>>();   // rows of balls, joined by capsules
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

        /// <summary>The nipple's tip near a piercing point, of that breast's own skin (a finger at the nipple is not its tip); false without one.</summary>
        public bool Tip(bool left, NVector3 point, NVector3 forward, float pointScale, out NVector3 tip, out int vertex)
        {
            int[] own = _body.VerticesOf(left ? Part.LeftBreast : Part.RightBreast);
            var skin = new NVector3[own.Length];
            for (int i = 0; i < own.Length; i++) skin[i] = _body.World[own[i]];
            vertex = NippleApex.Find(skin, point, forward, NippleApex.Radius(pointScale));
            if (vertex >= 0) vertex = own[vertex];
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
        /// <param name="anew">Her body has changed: take them whatever they are. Else a measurement with other parts than before (a cut that
        /// failed in this pose) is dropped, the chains need the same shapes in the same order.</param>
        public void MeasureShapes(bool anew)
        {
            if (_body == null || !_body.Sorted) return;
            var limbs = new List<List<Round>>(_limbs);
            var breasts = new List<Round>(_breasts);
            var torso = new List<Oval>(_torso);
            Measure();
            if (anew || limbs.Count == 0 || (Count(limbs) == Count(_limbs) && breasts.Count == _breasts.Count && torso.Count == _torso.Count)) return;
            _limbs.Clear();
            _limbs.AddRange(limbs);
            _breasts.Clear();
            _breasts.AddRange(breasts);
            _torso.Clear();
            _torso.AddRange(torso);
        }

        private static int Count(List<List<Round>> limbs)
        {
            int n = 0;
            foreach (var l in limbs) n += l.Count - 1;
            return n;
        }

        private void Measure()
        {
            _breasts.Clear();
            _torso.Clear();
            // The arms as they are when they are not bent much: the skin folds at a bent elbow.
            if (_limbs.Count == 0 || (Bend(true) < 60f && Bend(false) < 60f))
            {
                _limbs.Clear();
                Arm(true);
                Arm(false);
                Leg(Part.LeftThigh, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
                Leg(Part.RightThigh, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
            }
            Breast(Part.LeftBreast, _leftBreast);
            Breast(Part.RightBreast, _rightBreast);
            Torso();
            var sb = new System.Text.StringBuilder();
            sb.Append("limbs ");
            foreach (var l in _limbs)
            {
                foreach (var r in l) sb.Append(Cm(r.Radius)).Append(' ');
                sb.Append("| ");
            }
            sb.Append("breasts ");
            foreach (var b in _breasts) sb.Append(Cm(b.Radius)).Append(' ');
            sb.Append("torso ");
            foreach (var o in _torso) sb.Append(Cm(o.Half.X)).Append('x').Append(Cm(o.Half.Y)).Append(' ');
            Shapes = sb.ToString() + "cm";
        }

        private float Bend(bool left)
        {
            Transform a = _anim.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), b = _anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                      c = _anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            return a == null || b == null || c == null ? 180f : Vector3.Angle(b.position - a.position, c.position - b.position);
        }

        private static Round At(Transform bone, NVector3 p, float radius) => new Round { Bone = bone, Local = bone.InverseTransformPoint(Glue.U(p)), Radius = radius };

        /// <summary>Cuts along a limb, from its own skin: the middle, and the radius of the wide way across (a round shape around an
        /// oval limb: nothing of it sticks out).</summary>
        private void Cuts(List<Round> to, int[] skin, Transform bone, NVector3 pa, NVector3 pb, float[] shares)
        {
            NVector3 axis = NVector3.Normalize(pb - pa), right = Across(axis), forward = NVector3.Cross(axis, right);
            float length = NVector3.Distance(pa, pb);
            foreach (float f in shares)
            {
                var cut = new List<NVector3>();
                LimbGirth.Slice(_body.World, skin, NVector3.Lerp(pa, pb, f), axis, length * 0.35f, cut);
                if (!BodyShapes.Ring(cut, right, forward, out NVector3 c, out NVector2 half, out _)) continue;
                float r = Math.Max(half.X, half.Y);
                if (r > length * 0.3f) continue;              // not a clean cut
                to.Add(At(bone, c, r + 0.003f));
            }
        }

        /// <summary>A whole arm without gaps: shoulder to wrist as one row of balls joined by capsules, the palm and the fingers.</summary>
        private void Arm(bool left)
        {
            Transform B(HumanBodyBones l, HumanBodyBones r) => _anim.GetBoneTransform(left ? l : r);
            Transform upper = B(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm), lower = B(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm),
                      hand = B(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
            if (upper == null || lower == null || hand == null) return;
            NVector3 pu = Glue.N(upper.position), pl = Glue.N(lower.position), ph = Glue.N(hand.position);
            int[] skin = _body.SleeveOf(left);
            var row = new List<Round>();
            Cuts(row, skin, upper, pu, pl, new[] { 0.3f, 0.5f, 0.7f, 0.88f });
            if (row.Count > 0) row.Insert(0, At(upper, pu, row[0].Radius));
            int elbow = row.Count;
            Cuts(row, skin, lower, pl, ph, new[] { 0.12f, 0.3f, 0.5f, 0.7f, 0.9f });
            if (elbow > 0 && elbow < row.Count)
                row.Insert(elbow, At(lower, pl, Math.Max(row[elbow - 1].Radius, row[elbow].Radius) * 1.08f));   // the point of the elbow
            if (row.Count < 2) return;
            float wrist = row[row.Count - 1].Radius;
            row.Add(At(hand, ph, wrist));
            _limbs.Add(row);
            // Palm and fingers from the bones: a palm is about as thick as half its wrist is wide.
            float palm = wrist * 0.55f + 0.0025f;
            var fingers = new[]
            {
                (B(HumanBodyBones.LeftThumbProximal, HumanBodyBones.RightThumbProximal), B(HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.RightThumbIntermediate), B(HumanBodyBones.LeftThumbDistal, HumanBodyBones.RightThumbDistal)),
                (B(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal), B(HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.RightIndexIntermediate), B(HumanBodyBones.LeftIndexDistal, HumanBodyBones.RightIndexDistal)),
                (B(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal), B(HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.RightMiddleIntermediate), B(HumanBodyBones.LeftMiddleDistal, HumanBodyBones.RightMiddleDistal)),
                (B(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal), B(HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.RightLittleIntermediate), B(HumanBodyBones.LeftLittleDistal, HumanBodyBones.RightLittleDistal)),
            };
            // The middle of the hand, open or a fist.
            Transform knuckle = fingers[2].Item1;
            if (knuckle != null) _limbs.Add(new List<Round> { At(hand, ph, wrist + 0.002f), At(hand, Glue.N(knuckle.position), wrist * 0.95f + 0.003f) });
            foreach (var (p, i, d) in fingers)
            {
                if (p == null || i == null || d == null) continue;
                float r = palm * 0.6f, root = palm, knuckleSize = palm * 0.8f;
                if (p == fingers[0].Item1) { root = wrist * 0.9f + 0.002f; knuckleSize = palm; }   // the ball of the thumb
                NVector3 pi = Glue.N(i.position), pd = Glue.N(d.position);
                _limbs.Add(new List<Round> { At(hand, ph, root), At(p, Glue.N(p.position), knuckleSize), At(i, pi, r), At(d, pd + (pd - pi) * 0.6f, r * 0.85f) });
            }
        }

        private void Leg(Part part, HumanBodyBones from, HumanBodyBones to)
        {
            Transform a = _anim.GetBoneTransform(from), b = _anim.GetBoneTransform(to);
            if (a == null || b == null) return;
            var row = new List<Round>();
            Cuts(row, _body.Of(part), a, Glue.N(a.position), Glue.N(b.position), new[] { 0.3f, 0.6f, 0.85f });
            if (row.Count >= 2) _limbs.Add(row);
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

        /// <summary>Where the breasts' balls are among the shapes (left, right), if both were measured.</summary>
        public int FirstBreast { get; private set; }
        public bool HasBreasts => _breasts.Count == 2;

        /// <summary>The shapes where she is now.</summary>
        public void AddColliders(List<Collider> to)
        {
            foreach (var l in _limbs)
            {
                NVector3 from = Glue.N(l[0].Bone.TransformPoint(l[0].Local));
                for (int i = 1; i < l.Count; i++)
                {
                    NVector3 at = Glue.N(l[i].Bone.TransformPoint(l[i].Local));
                    to.Add(Collider.Capsule(from, l[i - 1].Radius, at, l[i].Radius));
                    from = at;
                }
            }
            FirstBreast = to.Count;
            foreach (var b in _breasts) to.Add(Collider.Ball(Glue.N(b.Bone.TransformPoint(b.Local)), b.Radius));
            for (int i = 0; i + 1 < _torso.Count; i++)
            {
                Oval a = _torso[i], b = _torso[i + 1];
                to.Add(Collider.Tube(Glue.N(a.Bone.TransformPoint(a.Local)), a.Half, Glue.N(b.Bone.TransformPoint(b.Local)), b.Half,
                                     Glue.N(a.Bone.TransformDirection(a.Right)), Glue.N(a.Bone.TransformDirection(a.Forward))));
            }
        }

        /// <summary>Diagnostics, independent of the shapes: how many of the points are inside her arms' drawn skin, and how deep (m).
        /// Bakes her body.</summary>
        public (int Count, float Deepest, string Where) InsideArms(List<NVector3> points)
        {
            string where = "";
            int count = 0;
            float deepest = 0f;
            if (_body == null || !_body.Bake() || !_body.Sorted) return (0, 0f, where);
            foreach (bool left in new[] { true, false })
                for (int i = 0; i < points.Count; i++)
                {
                    NVector3 p = points[i];
                    float d = BodyShapes.DepthInside(_body.World, _body.SleeveOf(left), p, 0.08f);
                    if (d <= 0f) continue;
                    count++;
                    if (d <= deepest) continue;
                    deepest = d;
                    Transform s = _anim.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), e = _anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                              h = _anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    NVector3 ps = Glue.N(s.position), pe = Glue.N(e.position), ph = Glue.N(h.position);
                    where = "point " + i + " in the " + (left ? "left" : "right") + " arm, " + Cm(NVector3.Distance(p, ps)) + " from the shoulder, " + Cm(NVector3.Distance(p, pe)) + " from the elbow, " +
                            Cm(NVector3.Distance(p, ph)) + " from the wrist, off the bones " + Cm(Math.Min(BodyShapes.SegmentDistance(p, ps, pe), BodyShapes.SegmentDistance(p, pe, ph)));
                }
            return (count, deepest, where);
        }

        private static string Cm(float m) => (m * 100f).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
