using System;
using System.Collections.Generic;
using System.Numerics;

namespace PaimonPiercings.Logic
{
    /// <summary>
    /// A chain of beads hung between two points, world space, metres: Verlet points with both ends held; all bead lengths are
    /// corrected at once by solving the linearised constraints (a tridiagonal system, as "fast projection" does), so a 45 bead chain
    /// keeps its length within a fraction of a per cent in a few passes. Beads are pushed out of <see cref="Colliders"/> and slide on
    /// them with friction. The chain has beads in reserve at its second end: when a pose needs more than its usual length, beads come out
    /// there one after the other, and go back in when they are not needed (<see cref="Out"/>). Only when all are out are they drawn
    /// apart (<see cref="Stretch"/>).
    /// </summary>
    public sealed class BeadChain
    {
        public const float StepSeconds = 1f / 120f;
        public const int MaxSteps = 6;
        public const int Rounds = 4;
        public const float MaxSpeed = 8f;     // m/s: nothing is flung through her
        public const float TeleportDistance = 0.5f;

        private readonly Vector3[] _x, _prev, _contact;
        private readonly Vector3[] _dir;
        private readonly float[] _diag, _off, _rhs, _lambda;
        private readonly float _pitch, _radius;
        private int _active;                  // beads out now; the last one may be partly in
        private float _out, _usual, _lastRest;
        private float _last = StepSeconds;
        private bool _hung;

        public float Damping = 1.5f;
        public float Friction = 0.35f;        // share of the sliding speed lost per step on skin
        public Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        /// <summary>Which way the chain is laid when it is hung anew (besides down): in front of her, not through her.</summary>
        public Vector3 Lay;
        public readonly List<Collider> Colliders = new List<Collider>();

        /// <summary>All beads, those in reserve included.</summary>
        public int Beads => _x.Length - 1;
        /// <summary>Beads out now.</summary>
        public int Active => _active;
        public int Count => _active + 1;
        public Vector3 Joint(int k) => _x[k];
        /// <summary>The length out now, and the usual one.</summary>
        public float Out => _out;
        public float Usual => _usual;
        public float Whole => _pitch * Beads;
        /// <summary>How much longer than its own the beads' pitch is now (1 = not pulled).</summary>
        public float Stretch { get; private set; } = 1f;
        /// <summary>Beads touching something in the last step.</summary>
        public int Touching { get; private set; }

        /// <param name="beads">Beads that are usually out.</param>
        /// <param name="reserve">Beads in reserve.</param>
        /// <param name="pitch">From bead to bead, m.</param>
        /// <param name="radius">Half a bead's thickness, m (kept off the skin).</param>
        public BeadChain(int beads, int reserve, float pitch, float radius)
        {
            if (beads < 2 || reserve < 0) throw new ArgumentException("a chain needs at least two beads");
            _usual = _out = beads * pitch;
            _active = beads;
            _lastRest = pitch;
            beads += reserve;
            _x = new Vector3[beads + 1];
            _prev = new Vector3[beads + 1];
            _contact = new Vector3[beads + 1];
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
            if (!_hung || !Finite(_x[n / 2]) || Vector3.Distance(a, _x[0]) > TeleportDistance || Vector3.Distance(b, _x[n]) > TeleportDistance)
            {
                Pay(Math.Max(_usual, Vector3.Distance(a, b) * Room), b);
                n = _active;
                Hang(a, b);
                _last = StepSeconds;
                for (int s = 0; s < 120; s++) Step(a, b, StepSeconds, 0.9f);  // it settles out of her at once
                for (int k = 0; k <= n; k++) _prev[k] = _x[k];
                return;
            }
            if (!(dt > 0f)) return;
            // Whole steps of about StepSeconds, however fast the game runs: the chain is right in every drawn frame.
            int steps = Math.Clamp((int)Math.Ceiling(dt / StepSeconds), 1, MaxSteps);
            float h = Math.Min(dt / steps, StepSeconds);
            Vector3 a0 = _x[0], b0 = _x[n];
            // Out as fast as it is needed, back in slowly.
            float need = Math.Max(_usual, Vector3.Distance(a, b) * Room);
            Pay(need > _out ? need : Math.Max(need, _out - PayIn * dt), b0);
            for (int s = 1; s <= steps; s++)
            {
                float f = (float)s / steps;
                Step(Vector3.Lerp(a0, a, f), Vector3.Lerp(b0, b, f), h, (float)Math.Exp(-Damping * h));
            }
        }

        public const float Room = 1.04f;       // a chain this much longer than the gap still hangs a little
        public const float PayIn = 0.12f;      // m/s

        /// <summary>Beads out to a length: new ones appear at the second end, with no length yet.</summary>
        private void Pay(float length, Vector3 end)
        {
            _out = Math.Clamp(length, 2f * _pitch, Whole);
            int active = Math.Clamp((int)Math.Ceiling(_out / _pitch - 1e-4f), 2, Beads);
            for (int k = _active + 1; k <= active; k++) _x[k] = _prev[k] = end;
            if (active < _active) _x[active] = _prev[active] = end;
            _active = active;
            _lastRest = Math.Max(_out - (active - 1) * _pitch, _pitch * 0.02f);
        }

        private float Rest(int k, float pitch) => k == _active - 1 ? pitch * (_lastRest / _pitch) : pitch;

        private void Step(Vector3 a, Vector3 b, float h, float keep)
        {
            int n = _active;
            float span = Vector3.Distance(a, b);
            Stretch = Math.Max(1f, span * 1.002f / _out);
            float pitch = _pitch * Stretch, speed = keep * h / _last;
            _last = h;
            _x[0] = _prev[0] = a;
            _x[n] = _prev[n] = b;
            Vector3 g = Gravity * (h * h);
            for (int k = 1; k < n; k++)
            {
                Vector3 v = (_x[k] - _prev[k]) * speed;
                float fast = v.Length(), most = MaxSpeed * h;
                if (fast > most) v *= most / fast;
                _prev[k] = _x[k];
                _x[k] += v + g;
                _contact[k] = Vector3.Zero;
            }
            for (int r = 0; r < Rounds; r++)
            {
                Project(pitch);
                PushOut();
            }
            Project(pitch);
            Settle(pitch);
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
                _rhs[k] = len - Rest(k, pitch);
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
            for (int it = 0; it < 60; it++)
            {
                float worst = 0f;
                for (int i = 0; i < n; i++)
                {
                    int k = it % 2 == 0 ? i : n - 1 - i;
                    Vector3 d = _x[k + 1] - _x[k];
                    float len = d.Length(), wa = k == 0 ? 0f : 1f, wb = k + 1 == n ? 0f : 1f;
                    if (len < 1e-9f) continue;
                    float rest = Rest(k, pitch);
                    worst = Math.Max(worst, Math.Abs(len - rest) / pitch);
                    d *= (len - rest) / (len * (wa + wb));
                    _x[k] += d * wa;
                    _x[k + 1] -= d * wb;
                }
                if (worst < 0.02f) break;
            }
        }

        private void PushOut()
        {
            int n = _active;
            for (int k = 1; k < n; k++)
            {
                // Twice: out of one shape may be into its neighbour.
                for (int pass = 0; pass < 2; pass++)
                {
                    float deepest = 0f;
                    Vector3 way = Vector3.Zero;
                    for (int i = 0; i < Colliders.Count; i++)
                    {
                        float depth = Colliders[i].Depth(_x[k], _radius, out Vector3 normal);
                        if (depth > deepest) { deepest = depth; way = normal; }
                    }
                    if (deepest <= 0f) break;
                    _x[k] += way * deepest;
                    _contact[k] = way;
                }
            }
        }

        /// <summary>A parabola between the ends with the chain's length, laid down and <see cref="Lay"/>.</summary>
        private void Hang(Vector3 a, Vector3 b)
        {
            int n = _active;
            float span = Vector3.Distance(a, b), length = _out;
            float sag = length > span ? (float)Math.Sqrt(3.0 / 8.0 * Math.Max(span, length * 0.2f) * (length - span)) : 0f;
            Vector3 down = Gravity.LengthSquared() > 1e-12f ? Vector3.Normalize(Gravity) : -Vector3.UnitY;
            down += Lay;
            down = down.LengthSquared() > 1e-6f ? Vector3.Normalize(down) : -Vector3.UnitY;
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n;
                _x[k] = _prev[k] = Vector3.Lerp(a, b, t) + down * (sag * 4f * t * (1f - t));
            }
            _hung = true;
        }

        /// <summary>Bead k: its centre, its rotation (x along the chain), how much it is drawn out along x, and its size (a bead
        /// coming out is smaller; 0 = in reserve).</summary>
        public (Vector3 Centre, Quaternion Rotation, float Stretch, float Size) Bead(int k)
        {
            if (k >= _active) return (_x[_active], Quaternion.Identity, 0f, 0f);
            Vector3 a = _x[k], b = _x[k + 1], axis = b - a;
            float len = axis.Length();
            axis = len < 1e-9f ? Vector3.UnitX : axis / len;
            Vector3 side = Vector3.Cross(axis, Vector3.UnitY);
            if (side.LengthSquared() < 1e-6f) side = Vector3.Cross(axis, Vector3.UnitZ);
            side = Vector3.Normalize(side);
            return ((a + b) / 2f, Turn.Look(side, Vector3.Cross(side, axis)), len / _pitch, k == _active - 1 ? Math.Min(1f, 0.35f + 0.65f * _lastRest / _pitch) : 1f);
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
