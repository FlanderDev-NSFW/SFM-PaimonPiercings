using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// A chain of beads hung between two points, world space, metres: Verlet points with both ends held; all bead lengths are
    /// corrected at once by solving the linearised constraints (a tridiagonal system, as "fast projection" does), so a 45 bead chain
    /// keeps its length within a fraction of a per cent in a few passes. Its length never changes: <see cref="Missing"/> says how much it is
    /// too short for its way between its ends round her limbs, which the caller turns into a pull on her breast; what is left
    /// spreads the beads evenly (<see cref="Stretch"/>).
    /// <para><b>Collisions.</b> Beads are pushed out of <see cref="Colliders"/> and slide on them with friction. The shapes move between
    /// frames, so they are interpolated over the sub-steps, with more steps when they are fast. For capsules (limbs) the chain
    /// remembers where from the axis each bead was; a bead whose way since the last step led through the limb is put back on the
    /// side it came from, however thin the limb. Out of the limbs comes last, after the lengths: rather a bead out of place than
    /// in her arm.</para>
    /// </summary>
    public sealed class BeadChain
    {
        public const float StepSeconds = 1f / 120f;
        public const int MaxSteps = 12;
        public const int Rounds = 4;
        public const float MaxSpeed = 12f;        // m/s
        public const float MaxColliderStep = 0.015f; // how far a shape may move per sub-step (m)
        public const float TeleportDistance = 0.5f;
        public const int MaxColliders = 64;       // a bit each
        private const float Near = 0.12f;         // sides are remembered this close to a limb's surface (m)
        private const float StuckDepth = 0.004f, StuckSeconds = 0.25f;

        private readonly Vector3[] _x, _prev, _contact;
        private readonly Vector3[] _dir;
        private readonly float[] _diag, _off, _rhs, _lambda;
        private readonly float[] _endA = new float[MaxColliders], _endB = new float[MaxColliders];
        private readonly ulong[] _near;           // per bead: the shapes it could touch in this step
        private Vector3[] _between = Array.Empty<Vector3>(); // the same for the middles between bead k and k + 1
        private Vector3[] _side = Array.Empty<Vector3>(); // per shape and bead: where it is from the axis (zero = not near)
        private readonly List<Collider> _before = new List<Collider>(), _now = new List<Collider>();
        private readonly float _pitch, _radius;
        private readonly int _active;             // beads
        private float _last = StepSeconds, _stuck, _fast;
        private bool _hung;

        public float Damping = 1.5f;
        public float Friction = 0.35f;            // share of the sliding speed lost per step on skin
        public Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        /// <summary>Where the chain is laid along when it is hung anew, between its ends: a way that is clear of her arms.</summary>
        public readonly List<Vector3> Way = new List<Vector3>();
        /// <summary>The shapes where they are now (at most <see cref="MaxColliders"/>, always in the same order).</summary>
        public readonly List<Collider> Colliders = new List<Collider>();

        public int Beads => _active;
        public int Count => _active + 1;
        public Vector3 Joint(int k) => _x[k];
        public float Length => _pitch * _active;
        /// <summary>The length it needs (m): its own way between its ends, pulled tight round her limbs (geometry: whether it swings or is
        /// stretched for a moment does not matter). <see cref="Missing"/> and <see cref="Slack"/>: the difference to what it has.</summary>
        public float Needed { get; private set; }
        public float Missing => Math.Max(0f, Needed - Length);
        public float Slack => Math.Max(0f, Length - Needed);
        /// <summary>Pulled tight: the first place it bends round her from its first end (its second end, if it does not), and how much chain there
        /// is up to there if it is all there is. The first end cannot be further from that place than that.</summary>
        public Vector3 HeldBy { get; private set; }
        public float HeldLength { get; private set; }
        /// <summary>How far its beads are drawn apart (1 = not).</summary>
        public float Stretch { get; private set; } = 1f;
        /// <summary>Beads touching something in the last step, beads put back on their side of a limb since the start, and how often
        /// the chain was stuck in her and laid anew (diagnostics).</summary>
        public int Touching { get; private set; }
        public int PutBack { get; private set; }
        public int Relaid { get; private set; }
        public (int Bead, int Shape, float Off, float Was, float Turn) LastPutBack { get; private set; }
        public int Steps { get; private set; }
        public float Fast => _fast;
        public int Moving { get; private set; }

        /// <param name="pitch">From bead to bead, m.</param>
        /// <param name="radius">Half a bead's thickness, m (kept off the skin).</param>
        public BeadChain(int beads, float pitch, float radius)
        {
            if (beads < 2) throw new ArgumentException("a chain needs at least two beads");
            _active = beads;
            _x = new Vector3[beads + 1];
            _prev = new Vector3[beads + 1];
            _contact = new Vector3[beads + 1];
            _near = new ulong[beads + 1];
            _dir = new Vector3[beads];
            _diag = new float[beads];
            _off = new float[beads];
            _rhs = new float[beads];
            _lambda = new float[beads];
            _pitch = pitch;
            _radius = radius;
        }

        public void Reset() => _hung = false;

        public void Update(float dt, Vector3 a, Vector3 b)
        {
            int n = _active;
            if (!Finite(a) || !Finite(b)) return;
            if (Colliders.Count > MaxColliders) Colliders.RemoveRange(MaxColliders, Colliders.Count - MaxColliders);
            bool same = _before.Count == Colliders.Count;
            for (int i = 0; same && i < _before.Count; i++) same = _before[i].Shape == Colliders[i].Shape;
            if (!_hung || !same || !Finite(_x[n / 2]) || Vector3.Distance(a, _x[0]) > TeleportDistance || Vector3.Distance(b, _x[n]) > TeleportDistance)
            {
                LayAnew(a, b);
                return;
            }
            if (!(dt > 0f)) { Remember(); return; }
            // Whole steps of about StepSeconds, however fast the game runs (the chain is right in every drawn frame); more when a
            // shape or a bead moves far in this frame.
            Vector3 along = (a - _x[0] + (b - _x[n])) / 2f;    // where she herself goes: chain and shapes go with her
            float far = Math.Max(0f, _fast * dt - along.Length());
            Moving = -1;
            for (int i = 0; i < Colliders.Count; i++)
            {
                float moved = Colliders[i].Shape == Collider.ShapeKind.Floor ? 0f : Colliders[i].Moved(_before[i], along);
                if (moved <= far) continue;
                far = moved;
                Moving = i;
            }
            int steps = Math.Clamp((int)Math.Ceiling(Math.Max(dt / StepSeconds, far / MaxColliderStep)), 1, MaxSteps);
            float h = Math.Min(dt / steps, StepSeconds);
            Steps = steps;
            Vector3 a0 = _x[0], b0 = _x[n];
            for (int s = 1; s <= steps; s++)
            {
                float f = (float)s / steps;
                _now.Clear();
                for (int i = 0; i < Colliders.Count; i++) _now.Add(Collider.Lerp(_before[i], Colliders[i], f));
                Step(Vector3.Lerp(a0, a, f), Vector3.Lerp(b0, b, f), h, (float)Math.Exp(-Damping * h));
            }
            Tighten();
            Remember();
            // Beads that stay in a limb (it closed on them, or a pose jumped): laid anew on the clear way.
            _stuck = InLimbs() > StuckDepth ? _stuck + dt : Math.Min(_stuck, 0f) + (_stuck < 0f ? dt : 0f);
            if (_stuck <= StuckSeconds) return;
            _stuck = -1f;                                     // not again at once where there is no room for it
            Relaid++;
            LayAnew(a, b);
        }

        private void Remember()
        {
            _before.Clear();
            _before.AddRange(Colliders);
        }

        private void LayAnew(Vector3 a, Vector3 b)
        {
            Remember();
            _now.Clear();
            _now.AddRange(Colliders);
            _side = new Vector3[_now.Count * _x.Length];
            _between = new Vector3[_now.Count * _x.Length];
            Hang(a, b);
            _last = StepSeconds;
            FindNear();
            NoteSides();
            for (int s = 0; s < 90; s++)                      // it settles onto her at once
                Step(a, b, StepSeconds, 0.9f);
            for (int k = 0; k <= _active; k++) _prev[k] = _x[k];
            Tighten();
            _hung = true;
        }

        private void Step(Vector3 a, Vector3 b, float h, float keep)
        {
            int n = _active;
            float span = Vector3.Distance(a, b);
            Stretch = Math.Max(1f, span * 1.002f / Length);
            float pitch = _pitch * Stretch, speed = keep * h / _last;
            _last = h;
            _x[0] = _prev[0] = a;
            _x[n] = _prev[n] = b;
            Vector3 g = Gravity * (h * h);
            _fast = 0f;
            for (int k = 1; k < n; k++)
            {
                Vector3 v = (_x[k] - _prev[k]) * speed;
                float fast = v.Length(), most = MaxSpeed * h;
                _fast = Math.Max(_fast, Math.Min(fast, most) / h);
                if (fast > most) v *= most / fast;
                _prev[k] = _x[k];
                _x[k] += v + g;
                _contact[k] = Vector3.Zero;
            }
            FindNear();
            PushOut(false);
            for (int r = 0; r < Rounds; r++)
            {
                Project(pitch);
                PushOut(false);
            }
            Project(pitch);
            Settle(pitch);
            PushOut(false);
            PushOut(true);
            NoteSides();
            Touching = 0;
            float drag = (float)Math.Pow(1f - Friction, h / StepSeconds);
            for (int k = 1; k < n; k++)
            {
                if (_contact[k] == Vector3.Zero) continue;
                Touching++;
                // Resting on her, not bouncing off, and dragging on her skin.
                Vector3 v = _x[k] - _prev[k];
                float away = Vector3.Dot(v, _contact[k]);
                Vector3 slide = v - _contact[k] * away;
                // Squeezed between two shapes a bead is pushed to and fro: that is not speed.
                float quick = slide.Length(), quickest = 1.2f * h;
                if (quick > quickest) slide *= quickest / quick;
                _prev[k] = _x[k] - slide * drag - _contact[k] * Math.Min(away, 0f);
            }
        }

        /// <summary>All links to <paramref name="pitch"/> at once: A lambda = lengths - pitch with A the links' coupling over
        /// their shared joints (Thomas algorithm).</summary>
        private void Project(float pitch)
        {
            int n = _active;
            for (int k = 0; k < n; k++)
            {
                Vector3 d = _x[k + 1] - _x[k];
                float len = d.Length();
                _dir[k] = len > 1e-9f ? d / len : Vector3.UnitY;
                _rhs[k] = len - pitch;
                float wa = k == 0 ? 0f : 1f, wb = k + 1 == n ? 0f : 1f;
                _diag[k] = wa + wb + 0.002f;                  // a little give: a taut chain has no exact solution
            }
            for (int k = 0; k + 1 < n; k++) _off[k] = -Vector3.Dot(_dir[k], _dir[k + 1]);
            for (int k = 1; k < n; k++)
            {
                float m = _off[k - 1] / _diag[k - 1];
                _diag[k] -= m * _off[k - 1];
                _rhs[k] -= m * _rhs[k - 1];
                if (Math.Abs(_diag[k]) < 1e-4f) _diag[k] = 1e-4f;
            }
            _lambda[n - 1] = _rhs[n - 1] / _diag[n - 1];
            for (int k = n - 2; k >= 0; k--) _lambda[k] = (_rhs[k] - _off[k] * _lambda[k + 1]) / _diag[k];
            float most = pitch * 2f;
            for (int k = 1; k < n; k++)
            {
                Vector3 c = _dir[k] * _lambda[k] - _dir[k - 1] * _lambda[k - 1];
                float size = c.Length();
                _x[k] += size > most ? c * (most / size) : c;
            }
        }

        /// <summary>When the one-go solution has not converged (a hard jerk), link by link, from both ends in turn.</summary>
        private void Settle(float pitch)
        {
            int n = _active;
            for (int it = 0; it < 24; it++)
            {
                float worst = 0f;
                for (int i = 0; i < n; i++)
                {
                    int k = it % 2 == 0 ? i : n - 1 - i;
                    Vector3 d = _x[k + 1] - _x[k];
                    float len = d.Length(), wa = k == 0 ? 0f : 1f, wb = k + 1 == n ? 0f : 1f;
                    if (len < 1e-9f) continue;
                    worst = Math.Max(worst, Math.Abs(len - pitch) / pitch);
                    d *= (len - pitch) / (len * (wa + wb));
                    _x[k] += d * wa;
                    _x[k + 1] -= d * wb;
                }
                if (worst < 0.02f) break;
            }
        }

        // --- collisions -----------------------------------------------------------------------------------------------------------

        /// <summary>Which shapes each bead could touch in this step.</summary>
        private void FindNear()
        {
            for (int k = 1; k < _active; k++)
            {
                ulong m = 0;
                Vector3 p = _x[k];
                for (int i = 0; i < _now.Count; i++)
                    if (_now[i].Bounds(p) < Near + _radius) m |= 1UL << i;
                _near[k] = m;
            }
            // An end that is itself in a shape (her forearm folded over the armlet, a hand at her nipple): see Allowed.
            for (int i = 0; i < _now.Count; i++)
            {
                _endA[i] = Math.Max(0f, _now[i].Depth(_x[0], _radius, out _));
                _endB[i] = Math.Max(0f, _now[i].Depth(_x[_active], _radius, out _));
            }
        }

        /// <summary>How deep a bead may be in a shape: 0, but next to an end that is in it, where the beads can only come out of it one
        /// after the other.</summary>
        private float Allowed(int shape, float bead) =>
            Math.Max(0f, Math.Max(_endA[shape] - 0.85f * _pitch * bead, _endB[shape] - 0.85f * _pitch * (_active - bead)));

        private void PushOut(bool limbsOnly)
        {
            int n = _active, width = _x.Length;
            for (int k = 1; k < n; k++)
            {
                if (_near[k] == 0) continue;
                // A few times: out of one shape may be into its neighbour.
                for (int pass = 0; pass < 3; pass++)
                {
                    float deepest = 1e-6f;
                    Vector3 way = Vector3.Zero;
                    for (ulong m = _near[k]; m != 0; m &= m - 1)
                    {
                        int i = BitOperations.TrailingZeroCount(m);
                        var c = _now[i];
                        bool limb = c.Shape == Collider.ShapeKind.Capsule;
                        if (limbsOnly && !limb) continue;
                        float depth = c.Depth(_x[k], _radius, out Vector3 normal), allowed = Allowed(i, k);
                        depth -= allowed;
                        if (limb && allowed <= 0f)
                        {
                            Vector3 from = _side[i * width + k];
                            if (from == Vector3.Zero) from = c.FromAxis(_prev[k]);
                            if (c.Through(from, _x[k], _radius, out Vector3 side))
                            {
                                // Back out on the side it came from.
                                depth = c.DepthAlong(_x[k], _radius, side);
                                if (pass == 0) { PutBack++; LastPutBack = (k, i, c.FromAxis(_x[k]).Length(), from.Length(), Vector3.Dot(side, normal)); }
                                normal = side;
                            }
                        }
                        if (depth > deepest) { deepest = depth; way = normal; }
                    }
                    if (way == Vector3.Zero) break;
                    _x[k] += way * deepest;
                    _contact[k] = way;
                }
            }
            // Between the beads: limbs about as thin as a bead is long (fingers) could slip through there.
            for (int i = 0; i < _now.Count; i++)
            {
                if (!Thin(_now[i])) continue;
                for (int k = 1; k + 1 < n; k++)
                {
                    if (((_near[k] & _near[k + 1]) >> i & 1) == 0) continue;
                    Vector3 p = (_x[k] + _x[k + 1]) / 2f, from = _between[i * width + k];
                    float depth = _now[i].Depth(p, _radius, out Vector3 normal);
                    float allowed = Allowed(i, k + 0.5f);
                    depth -= allowed;
                    if (allowed <= 0f && from != Vector3.Zero && _now[i].Through(from, p, _radius, out Vector3 side))
                    {
                        depth = _now[i].DepthAlong(p, _radius, side);
                        normal = side;
                    }
                    if (depth <= 1e-6f) continue;
                    _x[k] += normal * depth;
                    _x[k + 1] += normal * depth;
                    _contact[k] = _contact[k + 1] = normal;
                }
            }
        }

        private bool Thin(in Collider c) => c.Shape == Collider.ShapeKind.Capsule && c.Thickest < _pitch * 2f;

        /// <summary>On which side of each limb the beads near it are, at the end of a step.</summary>
        private void NoteSides()
        {
            int n = _active, width = _x.Length;
            for (int i = 0; i < _now.Count; i++)
            {
                if (_now[i].Shape != Collider.ShapeKind.Capsule) continue;
                bool thin = Thin(_now[i]);
                for (int k = 1; k < n; k++)
                {
                    int at = i * width + k;
                    if (thin && k + 1 < n)
                    {
                        Vector3 p = (_x[k] + _x[k + 1]) / 2f;
                        float d = _now[i].Depth(p, _radius, out _);
                        if (d < -Near) _between[at] = Vector3.Zero;
                        else if (d < 0.002f || _between[at] == Vector3.Zero) _between[at] = _now[i].FromAxis(p);
                    }
                    if ((_near[k] >> i & 1) == 0) { _side[at] = Vector3.Zero; continue; }
                    float depth = _now[i].Depth(_x[k], _radius, out _);
                    if (depth < -Near) _side[at] = Vector3.Zero;
                    else if (depth < 0.002f || _side[at] == Vector3.Zero) _side[at] = _now[i].FromAxis(_x[k]);   // still inside: where it came from
                }
            }
        }

        public string EndDepths()
        {
            var sb = new System.Text.StringBuilder();
            foreach (int k in new[] { 0, _active })
                for (int i = 0; i < _now.Count; i++)
                {
                    float d = _now[i].Depth(_x[k], _radius, out _);
                    if (d > 0f) sb.Append(k == 0 ? "a" : "b").Append(" in ").Append(i).Append(' ').Append((d * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("; ");
                }
            return sb.ToString();
        }

        private const int TightPoints = 18, TightRounds = 40;
        private readonly Vector3[] _tight = new Vector3[TightPoints + 1];

        /// <summary>The chain's way pulled tight: points on it, each drawn to the middle between its neighbours (over-relaxed), kept out of
        /// the limbs and on the side of them it is on.</summary>
        private void Tighten()
        {
            for (int k = 0; k <= TightPoints; k++)
            {
                float at = (float)k / TightPoints * _active;
                int i = Math.Min((int)at, _active - 1);
                _tight[k] = Vector3.Lerp(_x[i], _x[i + 1], at - i);
            }
            // Only limbs that could be in its way.
            Vector3 lo = _tight[0], hi = _tight[0];
            foreach (var p in _tight) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            Vector3 middle = (lo + hi) / 2f;
            float around = Vector3.Distance(lo, hi) / 2f;
            ulong limbs = 0;
            for (int i = 0; i < _now.Count; i++)
                if (_now[i].Shape == Collider.ShapeKind.Capsule && _now[i].Bounds(middle) < around + _radius) limbs |= 1UL << i;
            for (int r = 0; r < TightRounds; r++)
            {
                float omega = r < TightRounds - 8 ? 1.6f : 1f;
                for (int n = 1; n < TightPoints; n++)
                {
                    int k = r % 2 == 0 ? n : TightPoints - n;
                    Vector3 was = _tight[k], p = was + ((_tight[k - 1] + _tight[k + 1]) / 2f - was) * omega;
                    for (ulong m = limbs; m != 0; m &= m - 1)
                    {
                        int i = BitOperations.TrailingZeroCount(m);
                        var c = _now[i];
                        // Next to an end that is in the limb itself: as deep as that.
                        float allowed = Math.Max(_endA[i] - 0.85f * Vector3.Distance(p, _tight[0]), _endB[i] - 0.85f * Vector3.Distance(p, _tight[TightPoints]));
                        float depth = c.Depth(p, _radius, out Vector3 normal);
                        if (allowed <= 0f && c.Through(c.FromAxis(was), p, _radius, out Vector3 side))
                        {
                            depth = c.DepthAlong(p, _radius, side);
                            normal = side;
                        }
                        depth -= Math.Max(0f, allowed);
                        if (depth > 0f) p += normal * depth;
                    }
                    _tight[k] = p;
                }
            }
            float length = 0f;
            for (int k = 0; k < TightPoints; k++) length += Vector3.Distance(_tight[k], _tight[k + 1]);
            Needed = length;
            // The first stretch that is straight.
            Vector3 way = _tight[1] - _tight[0];
            int bend = 1;
            while (bend < TightPoints && Vector3.Dot(Vector3.Normalize(_tight[bend + 1] - _tight[bend]), Vector3.Normalize(way)) > 0.985f) bend++;
            float straight = 0f;
            for (int k = 0; k < bend; k++) straight += Vector3.Distance(_tight[k], _tight[k + 1]);
            HeldBy = _tight[bend];
            HeldLength = Length - (length - straight);
        }

        /// <summary>Whether the chain passes an arm (shoulder, elbow, wrist) on its back: somewhere it goes from the arm's outer side to its
        /// inner side behind it. <paramref name="outwards"/> and <paramref name="front"/>: directions at the arm.</summary>
        public bool Behind(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 outwards, Vector3 front, float reach)
        {
            bool has = false;
            float u0 = 0f, v0 = 0f;
            for (int k = 1; k < _active; k++)
            {
                Vector3 d1 = FromSegment(_x[k], shoulder, elbow, out float t1), d2 = FromSegment(_x[k], elbow, wrist, out float t2);
                bool upper = d1.LengthSquared() < d2.LengthSquared();
                Vector3 d = upper ? d1 : d2;
                bool beside = d.Length() < reach && (upper ? t1 > 0f : t2 < 1f);   // not above the shoulder or past the hand
                float u = Vector3.Dot(d, outwards), v = Vector3.Dot(d, front);
                if (has && beside && u * u0 < 0f)
                {
                    float f = u0 / (u0 - u);
                    if (v0 + (v - v0) * f < 0f) return true;
                }
                has = beside;
                u0 = u;
                v0 = v;
            }
            return false;
        }

        private static Vector3 FromSegment(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            Vector3 ab = b - a;
            float l2 = ab.LengthSquared();
            t = l2 < 1e-12f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0f, 1f);
            return p - (a + ab * t);
        }

        /// <summary>How deep the deepest bead is in a limb (m), but for those next to the ends, which cannot move away.</summary>
        private float InLimbs()
        {
            float worst = 0f;
            for (int k = 4; k < _active - 3; k++)
                for (ulong m = _near[k]; m != 0; m &= m - 1)
                {
                    var c = _now[BitOperations.TrailingZeroCount(m)];
                    if (c.Shape == Collider.ShapeKind.Capsule) worst = Math.Max(worst, c.Depth(_x[k], _radius, out _));
                }
            return worst;
        }

        /// <summary>Along <see cref="Way"/> (as long as that is: the steps after it pull it together), or sagging between the ends.</summary>
        private void Hang(Vector3 a, Vector3 b)
        {
            int n = _active;
            var way = new List<Vector3> { a };
            way.AddRange(Way);
            way.Add(b);
            float whole = 0f;
            for (int i = 0; i + 1 < way.Count; i++) whole += Vector3.Distance(way[i], way[i + 1]);
            if (Way.Count > 0 && whole > 1e-6f)
            {
                for (int k = 0; k <= n; k++)
                {
                    float left = whole * k / n;
                    int i = 0;
                    while (i + 2 < way.Count && left > Vector3.Distance(way[i], way[i + 1])) { left -= Vector3.Distance(way[i], way[i + 1]); i++; }
                    float part = Vector3.Distance(way[i], way[i + 1]);
                    _x[k] = _prev[k] = part > 1e-6f ? Vector3.Lerp(way[i], way[i + 1], Math.Min(1f, left / part)) : way[i];
                }
                return;
            }
            float span = Vector3.Distance(a, b);
            float sag = Length > span ? (float)Math.Sqrt(3.0 / 8.0 * Math.Max(span, Length * 0.2f) * (Length - span)) : 0f;
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n;
                _x[k] = _prev[k] = Vector3.Lerp(a, b, t) - Vector3.UnitY * (sag * 4f * t * (1f - t));
            }
        }

        /// <summary>Bead k: its centre, its rotation (x along the chain), and how much it is drawn out along x.</summary>
        public (Vector3 Centre, Quaternion Rotation, float Stretch) Bead(int k)
        {
            Vector3 a = _x[k], b = _x[k + 1], axis = b - a;
            float len = axis.Length();
            axis = len < 1e-9f ? Vector3.UnitX : axis / len;
            Vector3 side = Vector3.Cross(axis, Vector3.UnitY);
            if (side.LengthSquared() < 1e-6f) side = Vector3.Cross(axis, Vector3.UnitZ);
            side = Vector3.Normalize(side);
            return ((a + b) / 2f, Turn.Look(side, Vector3.Cross(side, axis)), len / _pitch);
        }

        private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);
    }

    public static class Turn
    {
        /// <summary>Unity's Quaternion.LookRotation: +z onto <paramref name="forward"/>, +y onto <paramref name="up"/> (both unit,
        /// perpendicular); +x = up x forward (left-handed).</summary>
        public static Quaternion Look(Vector3 forward, Vector3 up)
        {
            Vector3 right = Vector3.Cross(up, forward);
            // Columns right, up, forward as a rotation matrix (System.Numerics stores rows: transpose).
            var m = new Matrix4x4(right.X, right.Y, right.Z, 0f, up.X, up.Y, up.Z, 0f, forward.X, forward.Y, forward.Z, 0f, 0f, 0f, 0f, 1f);
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
        }
    }
}
