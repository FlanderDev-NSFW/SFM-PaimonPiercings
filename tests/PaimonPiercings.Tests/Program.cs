using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using PaimonPiercings.Logic;

namespace PaimonPiercings.Tests
{
    internal static class Program
    {
        private static int _passed, _failed;

        private static void Check(bool ok, string name)
        {
            if (ok) { _passed++; Console.WriteLine("  PASS  " + name); }
            else { _failed++; Console.WriteLine("  FAIL  " + name); }
        }

        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--obj") { Export(args[1]); return 0; }

            foreach (var (name, mesh) in new[] { ("armlet", Jewels.Armlet()), ("ring", Jewels.NippleRing()), ("bead", Jewels.Bead()) })
            {
                Check(mesh.Positions.All(p => float.IsFinite(p.X + p.Y + p.Z)), name + ": finite points");
                Check(mesh.Normals.All(n => Math.Abs(n.Length() - 1f) < 1e-3f), name + ": unit normals");
                Check(mesh.Indices.All(l => l.Count % 3 == 0 && l.All(i => i >= 0 && i < mesh.Positions.Count)), name + ": indices in range");
                Check(Outward(mesh) > 0.995, name + ": triangles face their normals");
            }
            var armlet = Jewels.Armlet();
            Check(armlet.Positions.Count < 36000, "armlet: fits 16 bit indices (" + armlet.Positions.Count + ")");
            Check(armlet.Indices[(int)JewelMaterial.Ruby].Count > 0, "armlet: has its ruby");
            Check(armlet.Positions.Min(p => p.Z) > -0.01f, "armlet: nothing below the skin");

            // The beads: the ends meet (pitch), the bead is longer than wide.
            var bead = Jewels.Bead();
            Check(Math.Abs(bead.Positions.Max(p => p.X) - Jewels.BeadPitch / 2f) < 0.07f, "bead: as long as the pitch");

            // Bending round an arm.
            var round = ArmFit.Round(0.036f, 0.06f);
            var bent = round.Bend(armlet, 1f);
            Check(bent.Positions.Min(p => new Vector2(p.X, p.Z).Length()) > 0.0355f, "bend: outside the arm");
            Vector3 crest = round.Bend(new Vector3(0, 3, 0.5f), 1f);
            Check(Vector3.Distance(crest, new Vector3(0, 0.03f, 0.041f)) < 1e-4f, "bend: the crest faces +z");
            Check(Outward(bent) > 0.99, "bend: triangles still face their normals");
            Check(bent.Normals.All(n => Math.Abs(n.Length() - 1f) < 1e-3f), "bend: unit normals");

            // Fitting an oval, off-centre outline.
            var oval = new List<Vector3>();
            for (int k = 0; k < 60; k++)
            {
                double t = 2 * Math.PI * k / 60;
                oval.Add(new Vector3(0.01f + 0.04f * (float)Math.Sin(t), 0f, -0.005f + 0.03f * (float)Math.Cos(t)));
            }
            Check(ArmFit.TryFit(oval, 0f, 0.001f, out var slice), "fit: oval");
            Check(Vector2.Distance(slice.Middle, new Vector2(0.01f, -0.005f)) < 1e-3f, "fit: its middle");
            Check(Math.Abs(slice.Radius(Math.PI / 2) - 0.041f) < 0.003f && Math.Abs(slice.Radius(0) - 0.031f) < 0.003f, "fit: its radii");
            Check(oval.All(p => { var d = new Vector2(p.X, p.Z) - slice.Middle; return d.Length() <= slice.Radius(Math.Atan2(d.X, d.Y)); }), "fit: clears every point");
            Check(!ArmFit.TryFit(oval.Take(8).ToList(), 0f, 0f, out _), "fit: too few points refused");
            Check(round.Difference(ArmFit.Round(0.038f, 0.06f)) > 0.0019f && round.Difference(round) == 0f, "fit: difference");

            // Sleeves.
            ArmFit.TryFit(oval, 0f, 0f, out var skinCut);
            List<Vector3> Scaled(float f, int n = 60) => oval.Take(n).Select(p => new Vector3(0.01f, 0, -0.005f) + (p - new Vector3(0.01f, 0, -0.005f)) * f).ToList();
            Check(Sleeve.Judge(Scaled(1.08f), skinCut, 0.008f) == SleeveKind.Tight, "sleeve: tight");
            Check(Sleeve.Judge(Scaled(1.6f), skinCut, 0.008f) == SleeveKind.Loose, "sleeve: loose");
            Check(Sleeve.Judge(Scaled(1.6f, 25), skinCut, 0.008f) == SleeveKind.None && Sleeve.Judge(new List<Vector3>(), skinCut, 0.008f) == SleeveKind.None, "sleeve: a hem beside the arm is none");
            Check(Sleeve.Radius(Scaled(1.6f), skinCut) > 0.05f, "sleeve: its radius");

            // The ring: swings in its plane, down to her breast.
            Vector3 fwd = Vector3.UnitZ, up = Vector3.UnitY;
            Check(Math.Abs(RingHang.Angle(fwd, up, -up, Vector3.Zero, 0.5f) - Math.PI / 2) < 1e-6, "ring: hangs down by itself");
            double pulled = RingHang.Angle(fwd, up, -up, new Vector3(5f, -0.1f, 1f), 0.5f);
            Check(pulled > 0.3 && pulled < Math.PI / 2, "ring: the chain's pull lifts it");
            var skin = new List<Vector2>();              // a breast: a ball of 6 cm whose front is 1 cm behind the pierced point, with a nipple
            for (int k = 0; k < 400; k++)
            {
                double t = 2 * Math.PI * k / 400;
                skin.Add(new Vector2(-0.07f + 0.06f * (float)Math.Cos(t), 0.06f * (float)Math.Sin(t)));
            }
            var (low, high) = RingHang.Limits(skin, 0.025f, 0.003f);
            Check(high > 1.4 && high < 1.9 && Math.Abs(low + high) < 0.15, "ring: lies on the breast at " + (high * 57.3).ToString("0", CultureInfo.InvariantCulture) + " degrees either way");
            Vector2 end = new Vector2((float)Math.Cos(high), -(float)Math.Sin(high)) * 0.025f;
            Check(skin.All(p => (p - end).Length() > 0.0015f) && (end - new Vector2(-0.07f, 0f)).Length() > 0.06f, "ring: outside the skin there");
            Check(Vector3.Distance(RingHang.Direction(Math.PI / 2, fwd, up), -up) < 1e-5f, "ring: 90 degrees is down");

            // Colliders.
            var tube = Collider.Tube(Vector3.Zero, new Vector2(0.15f, 0.08f), new Vector3(0, 0.3f, 0), new Vector2(0.15f, 0.08f), Vector3.UnitX, Vector3.UnitZ);
            Check(tube.Depth(new Vector3(0, 0.1f, 0.075f), 0f, out Vector3 n1) > 0.004f && n1.Z > 0.99f, "tube: in front");
            Check(tube.Depth(new Vector3(0.1f, 0.1f, 0.075f), 0f, out _) < 0f, "tube: outside its oval");
            Check(tube.Depth(new Vector3(0.14f, 0.1f, 0f), 0f, out Vector3 n2) > 0.009f && n2.X > 0.99f, "tube: at its side");
            Check(tube.Depth(new Vector3(0, 0.35f, 0), 0f, out _) < 0f, "tube: open above");
            var taper = Collider.Capsule(Vector3.Zero, 0.04f, new Vector3(0, 0.2f, 0), 0.02f);
            Check(Math.Abs(taper.Depth(new Vector3(0.03f, 0.1f, 0), 0f, out _)) < 1e-5f, "capsule: tapers");

            // Shapes from points.
            var ball = new List<Vector3>();
            for (int k = 0; k < 200; k++)
            {
                double p = Math.PI * (k + 0.5) / 400, t = 2.4 * k;          // a half of a ball only
                ball.Add(new Vector3(0.1f, 0.2f, 0.3f) + 0.06f * new Vector3((float)(Math.Sin(p) * Math.Cos(t)), (float)(Math.Sin(p) * Math.Sin(t)), (float)Math.Cos(p)));
            }
            Check(BodyShapes.Ball(ball, out Vector3 c0, out float r0) && Vector3.Distance(c0, new Vector3(0.1f, 0.2f, 0.3f)) < 1e-3f && Math.Abs(r0 - 0.06f) < 1e-3f, "ball fit");
            Check(!BodyShapes.Ball(ball.Take(4).ToList(), out _, out _), "ball fit: too few points refused");
            Check(BodyShapes.Ring(oval, Vector3.UnitX, Vector3.UnitZ, out Vector3 c1, out Vector2 half, out _) && Vector3.Distance(c1, new Vector3(0.01f, 0, -0.005f)) < 1e-3f
                  && Vector2.Distance(half, new Vector2(0.04f, 0.03f)) < 1e-3f, "ring fit");
            var quad = new[] { (-1, -1, 2), (1, -1, 2), (0, 1, 2), (-1, -1, 3), (1, -1, 3), (0, 1, 3) }.Select(q => new Vector3(q.Item1, q.Item2, q.Item3) * 0.01f).ToArray();
            Check(Math.Abs(BodyShapes.LastHit(quad, new[] { 0, 1, 2, 3, 4, 5 }, Vector3.Zero, Vector3.UnitZ, 0.05f) - 0.03f) < 1e-6f, "ray: the outermost layer");
            Check(BodyShapes.LastHit(quad, new[] { 0, 1, 2 }, Vector3.Zero, Vector3.UnitZ, 0.01f) < 0f, "ray: nothing that far");

            // The chain: held at both ends, beads keep their pitch, hangs below its ends.
            Vector3 a = new Vector3(0, 1.2f, 0), b = new Vector3(0.12f, 1.05f, 0);
            var chain = new BeadChain(40, 0.0095f, 0.0025f);
            for (int i = 0; i < 400; i++) chain.Update(1f / 60f, a, b);
            Check(Worst(chain, 0.0095f) < 0.01f, "chain: beads keep their pitch (worst " + (Worst(chain, 0.0095f) * 100).ToString("0.00", CultureInfo.InvariantCulture) + " %)");
            Check(chain.Joint(0) == a && chain.Joint(chain.Count - 1) == b, "chain: held at both ends");
            Check(Enumerable.Range(0, chain.Count).Min(k => chain.Joint(k).Y) < 1.0f, "chain: hangs");
            // A ball in its way: it lies on it.
            var onBall = new BeadChain(40, 0.0095f, 0.0025f);
            onBall.Colliders.Add(Collider.Ball(new Vector3(0.06f, 1.0f, 0f), 0.06f));
            for (int i = 0; i < 400; i++) onBall.Update(1f / 60f, a, b);
            float deepest = Enumerable.Range(1, 39).Max(k => onBall.Colliders[0].Depth(onBall.Joint(k), 0.0025f, out _));
            Check(deepest < 0.0015f && Worst(onBall, 0.0095f) < 0.03f, "chain: stays out of a ball (" + (deepest * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " mm)");
            float rest = Enumerable.Range(1, 39).Sum(k => onBall.Joint(k).Length());
            for (int i = 0; i < 60; i++) onBall.Update(1f / 60f, a, b);
            Check(Math.Abs(Enumerable.Range(1, 39).Sum(k => onBall.Joint(k).Length()) - rest) < 0.002f, "chain: comes to rest on it");
            // An arm swung hard through the chain's loop: it pushes the chain along, and never passes through.
            foreach (float thin in new[] { 0.03f, 0.018f, 0.012f, 0.008f })
                foreach (float seconds in thin < 0.01f ? new[] { 0.5f, 0.2f, 0.1f } : new[] { 0.5f, 0.2f, 0.1f, 0.05f })
                {
                    var hit = new BeadChain(64, 0.0095f, 0.0025f);   // long enough not to slip over the arm
                    Collider Forearm(float z) => Collider.Capsule(new Vector3(-0.3f, 1.06f, z), thin, new Vector3(0.4f, 1.06f, z), thin);
                    hit.Colliders.Add(Forearm(-0.15f));
                    Vector3 hb = new Vector3(0.12f, 1.18f, 0);
                    for (int i = 0; i < 100; i++) hit.Update(1f / 60f, a, hb);
                    float in_ = 0f;
                    bool through = false;
                    for (int swing = 0; swing < 8; swing++)
                    {
                        float from = -0.15f, to = 0.1f;
                        if (swing % 2 == 1) (from, to) = (to, from);
                        int frames = Math.Max(1, (int)Math.Round(seconds * 60));
                        for (int i = 1; i <= frames + 20; i++)
                        {
                            float z = from + (to - from) * Math.Min(1f, (float)i / frames);
                            hit.Colliders[0] = Forearm(z);
                            hit.Update(1f / 60f, a, hb);
                            for (int k = 3; k < hit.Count - 3; k++)
                            {
                                in_ = Math.Max(in_, hit.Colliders[0].Depth(hit.Joint(k), 0.0025f, out _));
                            }
                            // The chain, closed between its ends, never winds around the arm's axis (it may be thrown over it).
                            double turned = 0;
                            for (int k = 0; k < hit.Count; k++)
                            {
                                Vector3 p = hit.Joint(k), q = hit.Joint((k + 1) % hit.Count);
                                double d = Math.Atan2(q.Z - z, q.Y - 1.06f) - Math.Atan2(p.Z - z, p.Y - 1.06f);
                                turned += d > Math.PI ? d - 2 * Math.PI : d < -Math.PI ? d + 2 * Math.PI : d;
                            }
                            through |= Math.Abs(turned) > 1;
                        }
                    }
                    Check(in_ < 0.002f && !through, "arm: " + (thin * 200).ToString("0.0", CultureInfo.InvariantCulture) + " cm thick, swung at " + (0.25f / seconds).ToString("0.0", CultureInfo.InvariantCulture) +
                          " m/s, " + (in_ * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " mm in" + (through ? ", through" : "") + ", put back " + hit.PutBack + ", laid anew " + hit.Relaid);
                }
            // An arm between the ends: the chain goes round it, and says how much it is too short for that.
            var round2 = new BeadChain(26, 0.0095f, 0.0025f);
            round2.Colliders.Add(Collider.Capsule(new Vector3(0.06f, 0.8f, 0), 0.035f, new Vector3(0.06f, 1.6f, 0), 0.035f));
            round2.Way.Add(new Vector3(0.06f, 1.15f, 0.1f));
            for (int i = 0; i < 200; i++) round2.Update(1f / 60f, a, b);
            float bad = Enumerable.Range(1, round2.Count - 2).Max(k => round2.Colliders[0].Depth(round2.Joint(k), 0.0025f, out _));
            Check(bad < 0.001f && round2.Missing == 0f && Enumerable.Range(1, round2.Count - 2).All(k => round2.Joint(k).Z > -0.001f), "arm between the ends: round it in front (" + (bad * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " mm in)");
            var shorter = new BeadChain(20, 0.0095f, 0.0025f);
            shorter.Colliders.AddRange(round2.Colliders);
            shorter.Way.AddRange(round2.Way);
            for (int i = 0; i < 200; i++) shorter.Update(1f / 60f, a, b);
            Check(shorter.Missing > 0.002f && shorter.Missing < 0.05f, "arm between the ends: too short for the way round (" + (shorter.Missing * 100).ToString("0.0", CultureInfo.InvariantCulture) + " cm missing)");
            var past = new BeadChain(40, 0.0095f, 0.0025f);
            past.Way.Add(new Vector3(0.06f, 1.1f, 0.15f));
            past.Update(1f / 60f, a, b);
            Vector3 sh = new Vector3(0.06f, 1.4f, -0.05f), el = new Vector3(0.06f, 1.1f, -0.05f), wr = new Vector3(0.06f, 0.8f, -0.05f);
            Check(!past.Behind(sh, el, wr, Vector3.UnitX, Vector3.UnitZ, 0.12f), "behind an arm: not in front of it");
            Vector3 fwdShift = new Vector3(0, 0, 0.1f);
            Check(past.Behind(sh + fwdShift, el + fwdShift, wr + fwdShift, Vector3.UnitX, Vector3.UnitZ, 0.12f), "behind an arm: behind it");
            // ... and draws a breast out by it, steadily.
            var held = new BreastPull();
            float shake = 0f;
            for (int i = 0; i < 600; i++)
            {
                shorter.Update(1f / 60f, a + held.Offset, b);
                Vector3 was = held.Offset;
                held.Update(1f / 60f, shorter.Missing, shorter.Slack, shorter.PullDirection);
                if (i > 400) shake = Math.Max(shake, Vector3.Distance(was, held.Offset));
            }
            Check(held.Offset.Length() > 0.002f && held.Offset.Length() < 0.05f && shake < 0.0005f, "arm between the ends: the breast is drawn " + (held.Offset.Length() * 100).ToString("0.0", CultureInfo.InvariantCulture) + " cm, shaking " + (shake * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " mm a frame");
            // Inside a closed skin.
            var cube = new[] { new Vector3(0, 0, 0), new Vector3(0.1f, 0, 0), new Vector3(0, 0.1f, 0), new Vector3(0, 0, 0.1f) };
            int[] faces = { 0, 2, 1, 0, 1, 3, 0, 3, 2, 1, 2, 3 };
            Check(Math.Abs(BodyShapes.DepthInside(cube, faces, new Vector3(0.02f, 0.02f, 0.01f), 0.2f) - 0.01f) < 1e-4f, "inside a skin: its depth");
            Check(BodyShapes.DepthInside(cube, faces, new Vector3(0.02f, 0.02f, -0.01f), 0.2f) == 0f && BodyShapes.DepthInside(cube, faces, new Vector3(0.09f, 0.09f, 0.09f), 0.2f) == 0f, "inside a skin: outside");
            // Pulled too long: spread evenly, and back.
            Vector3 far = a + new Vector3(0.52f, 0, 0);
            for (int i = 0; i < 120; i++) chain.Update(1f / 60f, a, Vector3.Lerp(b, far, Math.Min(1f, i / 60f)));
            float[] lens = Enumerable.Range(0, 40).Select(k => Vector3.Distance(chain.Joint(k), chain.Joint(k + 1))).ToArray();
            Check(chain.Stretch > 1.3f && lens.Max() / lens.Min() < 1.05f, "chain: pulled too long, its beads spread evenly");
            for (int i = 0; i < 400; i++) chain.Update(1f / 60f, a, Vector3.Lerp(far, b, Math.Min(1f, i / 60f)));
            Check(chain.Stretch == 1f && Worst(chain, 0.0095f) < 0.02f, "chain: and come back together");
            // Too short: how much is missing, and a breast drawn out by it, held still, and back.
            var taut = new BeadChain(40, 0.0095f, 0.0025f);
            for (int i = 0; i < 100; i++) taut.Update(1f / 60f, a, b);
            Check(taut.Missing == 0f && Math.Abs(taut.Slack - (0.38f - Vector3.Distance(a, b))) < 3e-3f, "pull: a hanging chain pulls at nothing");
            var pull = new BreastPull();
            float lastMove = 0f;
            for (int i = 0; i < 300; i++)
            {
                taut.Update(1f / 60f, a + pull.Offset, Vector3.Lerp(b, a + new Vector3(0.46f, 0, 0), Math.Min(1f, i / 60f)));
                Vector3 was = pull.Offset;
                pull.Update(1f / 60f, taut.Missing, taut.Slack, taut.PullDirection);
                lastMove = Vector3.Distance(was, pull.Offset);
            }
            Check(pull.Offset.X > 0.070f && pull.Offset.X < 0.088f && taut.Missing < 0.006f && lastMove < 1e-4f,
                  "pull: the breast gives what is missing (" + (pull.Offset.X * 100).ToString("0.0", CultureInfo.InvariantCulture) + " of 8 cm, " + (taut.Missing * 1000).ToString("0.0", CultureInfo.InvariantCulture) + " mm left) and holds still (" + (lastMove * 1000).ToString("0.00", CultureInfo.InvariantCulture) + " mm)");
            for (int i = 0; i < 200; i++)
            {
                taut.Update(1f / 60f, a + pull.Offset, Vector3.Lerp(a + new Vector3(0.46f, 0, 0), b, Math.Min(1f, i / 60f)));
                pull.Update(1f / 60f, taut.Missing, taut.Slack, taut.PullDirection);
            }
            Check(pull.Offset == Vector3.Zero && taut.Missing == 0f, "pull: springs back");
            Check(BreastPull.Elongation(new Vector3(0, 0, 0.2f), new Vector3(0, 0, 0.05f), 1f, 0.5f) > 1.249f && BreastPull.Elongation(new Vector3(0, 0, 0.2f), new Vector3(0.1f, 0, -0.1f), 1.5f, 0.5f) == 1f
                  && BreastPull.Elongation(new Vector3(0, 0, 0.2f), new Vector3(0, 0, 0.5f), 1f, 0.5f) == 1.5f, "pull: lengthened only outwards");
            pull.MaxStretch = 0.05f;
            for (int i = 0; i < 300; i++)
            {
                taut.Update(1f / 60f, a + pull.Offset, a + new Vector3(0.5f, 0, 0));
                pull.Update(1f / 60f, taut.Missing, taut.Slack, taut.PullDirection);
            }
            Check(Math.Abs(pull.Offset.Length() - 0.05f) < 1e-4f && taut.Beads == 40 && taut.Stretch > 1.1f, "pull: no further than allowed, then the beads are drawn apart");
            Check(Collider.Floor(new Vector3(0, 1, 0)).Depth(new Vector3(5, 0.9f, 0), 0.01f, out Vector3 n3) > 0.1f && n3.Y == 1f, "floor");
            // Shaken and dropped frames: stays finite and whole.
            for (int i = 0; i < 600; i++)
                chain.Update(i % 50 == 0 ? 0.4f : 1f / 60f, a + 0.1f * new Vector3((float)Math.Sin(i * 0.3), (float)Math.Cos(i * 0.4), (float)Math.Sin(i * 0.25)), b);
            Check(float.IsFinite(chain.Joint(20).Y) && Worst(chain, 0.0095f) < 0.12f, "chain: shaken hard, stays whole (worst " + (Worst(chain, 0.0095f) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %)");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 16; k++) onBall.Colliders.Add(Collider.Capsule(new Vector3(k, 0, 0), 0.04f, new Vector3(k, 0.2f, 0), 0.03f));
            for (int i = 0; i < 600; i++) onBall.Update(1f / 60f, a, b);
            Console.WriteLine("        chain: " + (watch.Elapsed.TotalMilliseconds / 600).ToString("0.000", CultureInfo.InvariantCulture) + " ms per frame with 17 colliders");

            // The drawn relief.
            watch.Restart();
            var img = Relief.Drawn(armlet, 1024, 512);
            Console.WriteLine("        relief: " + watch.ElapsedMilliseconds + " ms at 1024 x 512");
            float Lum(float x, float y)
            {
                Vector2 uv = Relief.Uv(new Vector3(x, y, 0));
                return img.Rgba[((int)(uv.Y * 512) * 1024 + (int)(uv.X * 1024)) * 4] / 255f;
            }
            Check(Lum(0f, 2.75f) > 0.85f, "relief: the stone's top is clean");
            Check(Enumerable.Range(0, 60).Min(k => Lum(0.75f + k * 0.005f, 2.75f)) < 0.6f, "relief: a dark line around the stone");
            Check(Relief.Gold(32).Rgba.Length == 32 * 32 * 4 && Relief.Ruby(32).Rgba[3] == 255 && Relief.Beads().Rgba[0] < 120, "relief: matcaps and beads");

            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static float Worst(BeadChain chain, float pitch) =>
            Enumerable.Range(0, chain.Beads).Max(k => Math.Abs(Vector3.Distance(chain.Joint(k), chain.Joint(k + 1)) / pitch - 1f));

        private static double Outward(JewelMesh m)
        {
            int ok = 0, all = 0;
            foreach (var l in m.Indices)
                for (int i = 0; i < l.Count; i += 3)
                {
                    Vector3 f = Vector3.Cross(m.Positions[l[i + 1]] - m.Positions[l[i]], m.Positions[l[i + 2]] - m.Positions[l[i]]);
                    all++;
                    if (Vector3.Dot(f, m.Normals[l[i]] + m.Normals[l[i + 1]] + m.Normals[l[i + 2]]) >= 0) ok++;
                }
            return (double)ok / Math.Max(1, all);
        }

        /// <summary>For a look at the models without the game: dotnet run -- --obj dir.</summary>
        private static void Export(string dir)
        {
            Directory.CreateDirectory(dir);
            var fit = ArmFit.Round(0.036f, 0.06f);
            Write(Path.Combine(dir, "armlet.obj"), fit.Bend(Jewels.Armlet(), 1f), 100f);
            foreach (var (name, image) in new[] { ("drawn", Relief.Drawn(Jewels.Armlet())), ("gold", Relief.Gold()), ("ruby", Relief.Ruby()) })
            {
                using var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".ppm")));
                w.Write(System.Text.Encoding.ASCII.GetBytes("P6\n" + image.Width + " " + image.Height + "\n255\n"));
                for (int y = image.Height - 1; y >= 0; y--)
                    for (int x = 0; x < image.Width; x++) w.Write(image.Rgba, (y * image.Width + x) * 4, 3);
            }
            Write(Path.Combine(dir, "ring.obj"), Jewels.NippleRing(), 1f);
            Write(Path.Combine(dir, "bead.obj"), Jewels.Bead(), 1f);
        }

        private static void Write(string file, JewelMesh m, float scale)
        {
            // Unity (left-handed) to the file's right-handed axes: x mirrored, triangles turned round.
            string F(float f) => f.ToString("0.######", CultureInfo.InvariantCulture);
            using var w = new StreamWriter(file);
            foreach (var p in m.Positions) w.WriteLine("v " + F(-p.X * scale) + " " + F(p.Y * scale) + " " + F(p.Z * scale));
            foreach (var n in m.Normals) w.WriteLine("vn " + F(-n.X) + " " + F(n.Y) + " " + F(n.Z));
            for (int s = 0; s < m.Indices.Length; s++)
            {
                w.WriteLine("usemtl " + (JewelMaterial)s);
                for (int i = 0; i < m.Indices[s].Count; i += 3)
                {
                    int a = m.Indices[s][i] + 1, b = m.Indices[s][i + 1] + 1, c = m.Indices[s][i + 2] + 1;
                    w.WriteLine($"f {a}//{a} {c}//{c} {b}//{b}");
                }
            }
        }
    }
}
