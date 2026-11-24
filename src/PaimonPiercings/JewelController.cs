using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ExposureUnnoticed2.Object3D.Player.Scripts;
using ExposureUnnoticed2.Object3D.Player.Scripts.Other;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using PaimonPiercings.Logic;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;
using Collider = PaimonPiercings.Logic.Collider;

namespace PaimonPiercings
{
    /// <summary>
    /// Wears the jewellery: rings on the game's own nipple piercing points (as NipplePiercings does), armlets on the upper arm
    /// bones, chains between them. Everything is placed every frame before rendering (Camera.onPreCull, after all bone
    /// adjustments). Bridge diagnostics: <c>game get PaimonPiercings.JewelController::Status</c>.
    /// </summary>
    public sealed class JewelController : MonoBehaviour
    {
        public const float ReferenceNipple = 2.2385f / 1.3125f; // piercing point's scale per unit of height, first save's nipples
        public const float Clearance = 0.0008f;
        public const float ThroughCloth = 0.035f;               // cloth further in front of the nipple than this hides the ring (m)
        public static string Status = "starting";
        public static string Timing = "", PerFrame = "";

        private sealed class Side
        {
            public bool Left;
            public string Name;
            public Transform Anchor, Breast, Shoulder, Elbow;
            public int ApexVertex = -1;
            public Vector3 ApexLocal;
            public bool HasApex;
            public bool Coat;                       // a coat covers the nipple
            public float Cover = -1f, CoverShown;   // cloth in front of the nipple (m), and the ring's smoothed step out onto it
            public double SwingLow = -RingHang.Furthest, SwingHigh = RingHang.Furthest;
            public double Swing, SwingSpeed;
            public bool HasSwing;
            public Piece Ring, Armlet;
            public BeadMesh Beads;
            public BeadChain Chain;
            public float ChainReach, ChainScale, Reach;
            public string ChainMade = "";
            public Transform Collar;
            public readonly BreastPull Pull = new BreastPull();
            // The breast turn written in LateUpdate, put back in the next frame.
            public bool Written;
            public Quaternion SavedRot, WrittenRot;
            public Vector3 SavedScale, WrittenScale;
            public float Angle, Elongated = 1f;
            public float NippleSize = -1f;          // the piercing point's scale while the breast is not stretched (it scales with it)
            public float WoundSince = -1f;          // the chain is wound round her arm and pulls since
            public float BehindSince = -1f;         // the chain hangs behind the arm since
            public int Returned;                    // how often it was brought back to the front
            public ArmFit Fit;
            public float Sleeve;                    // radius of a loose sleeve over the armlet (m), 0 = none
            public int Fits;
            public string FitKey = "";
            public NVector3 Origin;                 // armlet frame, this frame
            public NQuaternion Rotation;
        }

        private readonly Side[] _sides = { new Side { Left = true, Name = "L" }, new Side { Name = "R" } };
        private readonly BodyMeter _meter = new BodyMeter();
        private readonly List<Collider> _colliders = new List<Collider>();
        private Models _models;
        private Materials _materials;
        private string _look = "";
        private GameObject _root;
        private Mesh _ringMesh;
        private Animator _anim;
        private Camera.CameraCallback _preCull;
        private int _exposed = -1;
        private float _nextLook, _clothesSince = -100f, _nextSearch, _nextBake, _nextShapes, _wornSince;
        private string _bodyKey = "";
        private int _placedFrame = -1;
        private readonly HashSet<string> _failed = new HashSet<string>();
        private bool _itemAdded;
        private double _ms, _chainMs;

        public JewelController(IntPtr pointer) : base(pointer) { }

        private void Start()
        {
            _preCull = DelegateSupport.ConvertDelegate<Camera.CameraCallback>(new Action<Camera>(OnPreCull));
            Camera.onPreCull = Camera.onPreCull == null
                ? _preCull
                : Il2CppSystem.Delegate.Combine(Camera.onPreCull, _preCull).Cast<Camera.CameraCallback>();
        }

        private void OnDestroy()
        {
            if (_preCull != null && Camera.onPreCull != null)
                Camera.onPreCull = Il2CppSystem.Delegate.Remove(Camera.onPreCull, _preCull)?.Cast<Camera.CameraCallback>();
            try { PutBackBreasts(true); }
            catch (Exception) { /* she is gone */ }
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }

        private void Update()
        {
            try { PutBackBreasts(false); }
            catch (Exception e) { Fail("putting the breasts back", e); }
            try { if (!_itemAdded) _itemAdded = CostumeItem.TryAdd(); }
            catch (Exception e) { _itemAdded = true; Fail("adding the costume menu item", e); }
            try
            {
                if (Plugin.ToggleKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.ToggleKey.Value))
                {
                    Plugin.Worn.Value = !Plugin.Worn.Value;
                    Plugin.Logger.LogInfo("[SFM-ACCEPT] toggle: " + (Plugin.Worn.Value ? "worn" : "off"));
                }
                if (!Plugin.Worn.Value || Time.time < _nextSearch) return;
                if (_sides[0].Anchor != null && _sides[1].Anchor != null && _anim != null) return;
                _nextSearch = Time.time + 1f;
                FindBody();
            }
            catch (Exception e) { Fail("finding her body", e); }
        }

        /// <summary>Her piercing points, arm bones and body mesh, under the player's animator (not the menu's preview body).</summary>
        [HideFromIl2Cpp]
        private void FindBody()
        {
            var player = PlayerController.Instance;
            var anim = player == null || player.Pca == null ? null : player.Pca.Animator;
            if (anim == null) return;
            SkinnedMeshRenderer body = null;
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.name == "Selestia_body") { body = r; break; }
            foreach (var c in anim.GetComponentsInChildren<ChikubiPiasController>(true))
            {
                Transform t = c.transform, parent = t.parent;
                if (parent == null) continue;
                int i = parent.name.EndsWith("_L", StringComparison.Ordinal) ? 0 : parent.name.EndsWith("_R", StringComparison.Ordinal) ? 1 : -1;
                if (i < 0) continue;
                var s = _sides[i];
                s.Anchor = t;
                s.Breast = parent;
                s.ApexVertex = -1;
                s.HasApex = false;
                s.HasSwing = false;
                s.Chain = null;
                s.FitKey = "";
                s.Shoulder = anim.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                s.Elbow = anim.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                s.Collar = anim.GetBoneTransform(i == 0 ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                s.Reach = 0f;
                s.NippleSize = -1f;
                s.Written = false;
                s.Pull.Reset();
            }
            if (_sides[0].Breast == null || _sides[1].Breast == null) return;
            _anim = anim;
            // The breasts' root bones: the rotating parents.
            _meter.Use(anim, body, _sides[0].Breast.parent, _sides[1].Breast.parent);
            _nextBake = 0f;
            _bodyKey = "";
            _wornSince = Time.time;
            Plugin.Logger.LogInfo("[SFM-ACCEPT] body: found (skin " + (body != null) + ")");
        }

        // --- the breasts (after NippleTether's TetherController) -----------------------------------------------------------------

        /// <summary>The breasts drawn towards their taut chains, written after the animator so it shows on the skinned body; from what
        /// the chains measured in the last frame's render.</summary>
        private void LateUpdate()
        {
            try
            {
                PutBackBreasts(true);
                if (!Plugin.Worn.Value || _anim == null || _root == null || !_root.activeSelf) return;
                foreach (var s in _sides) TurnBreast(s);
            }
            catch (Exception e) { Fail("pulling her breasts", e); }
        }

        [HideFromIl2Cpp]
        private static void TurnBreast(Side s)
        {
            s.Angle = 0f;
            s.Elongated = 1f;
            if (s.Anchor == null || s.Breast == null || s.Breast.parent == null || s.Pull.Offset.LengthSquared() < 1e-8f) return;
            Transform root = s.Breast.parent; // BreastRotateL / R
            Vector3 pivot = root.position, r = s.Anchor.position - pivot, t = r + Glue.U(s.Pull.Offset);
            s.SavedRot = root.localRotation;
            s.SavedScale = root.localScale;
            // Stretched along the root's local axis that points at the nipple as far as the pull goes outwards, then turned.
            s.Elongated = BreastPull.Elongation(Glue.N(r), s.Pull.Offset, Plugin.Elongation.Value, Plugin.MaxElongation.Value);
            if (s.Elongated > 1.0001f)
            {
                Vector3 local = root.InverseTransformDirection(r);
                int axis = Math.Abs(local.x) > Math.Abs(local.y) ? (Math.Abs(local.x) > Math.Abs(local.z) ? 0 : 2) : (Math.Abs(local.y) > Math.Abs(local.z) ? 1 : 2);
                Vector3 scale = s.SavedScale;
                scale[axis] *= s.Elongated;
                root.localScale = scale;
                r = s.Anchor.position - pivot; // the stretched nipple
            }
            Quaternion q = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(r, t), Plugin.MaxAngle.Value);
            root.rotation = q * root.rotation;
            s.WrittenRot = root.localRotation;
            s.WrittenScale = root.localScale;
            s.Written = true;
            s.Angle = Quaternion.Angle(Quaternion.identity, q);
        }

        /// <summary>The breasts' root bones as the game left them. Tried in Update and before the next write: when another mod
        /// (NippleTether) has written over it, only after that one has put its own back. <paramref name="last"/>: the game has written
        /// them itself since, then nothing is left to do.</summary>
        [HideFromIl2Cpp]
        private void PutBackBreasts(bool last)
        {
            foreach (var s in _sides)
            {
                if (!s.Written) continue;
                Transform root = s.Breast == null ? null : s.Breast.parent;
                if (root == null) { s.Written = false; continue; }
                bool mine = Quaternion.Angle(root.localRotation, s.WrittenRot) < 0.01f && (root.localScale - s.WrittenScale).sqrMagnitude < 1e-10f;
                if (mine)
                {
                    root.localRotation = s.SavedRot;
                    root.localScale = s.SavedScale;
                }
                if (mine || last) s.Written = false;
            }
        }

        [HideFromIl2Cpp]
        private void OnPreCull(Camera cam)
        {
            if (_placedFrame == Time.frameCount) return;
            _placedFrame = Time.frameCount;
            try
            {
                bool on = Plugin.Worn.Value && _anim != null && _anim.gameObject.activeInHierarchy;
                foreach (var s in _sides)
                    on = on && s.Anchor != null && s.Shoulder != null && s.Elbow != null && s.Breast != null && s.Breast.gameObject.activeInHierarchy;
                on = on && Build();
                if (_root != null && _root.activeSelf != on) _root.SetActive(on);
                if (!on)
                {
                    Status = "off";
                    _wornSince = Time.time;
                    _nextBake = 0f;
                    foreach (var s in _sides) { s.Chain?.Reset(); s.HasSwing = false; s.Pull.Reset(); }
                    return;
                }
                var watch = Stopwatch.StartNew();
                foreach (var s in _sides)
                {
                    if (!s.Written || s.NippleSize < 0f) s.NippleSize = s.Anchor.lossyScale.z;
                    ArmletFrame(s);
                }
                if (Time.time >= _nextLook) LookAtClothes();
                if (Time.time >= _nextBake) Measure();
                _colliders.Clear();
                if ((Plugin.DebugDisable.Value & 1) == 0)
                {
                    _meter.AddColliders(_colliders);
                    foreach (var s in _sides) ArmletCollider(s);
                    _colliders.Add(Collider.Floor(Glue.N(PlayerController.Instance.transform.position)));
                }
                var sb = Time.frameCount % 15 == 0 ? new StringBuilder() : null;
                foreach (var s in _sides) Place(s, sb);
                _ms += (watch.Elapsed.TotalMilliseconds - _ms) * 0.05;
                TestClipping();
                if (sb == null) return;
                PerFrame = _ms.ToString("0.00", CultureInfo.InvariantCulture) + " ms per frame (chains " + _chainMs.ToString("0.00", CultureInfo.InvariantCulture) + "), clothes " + _meter.Clothes + ", exposed " + _exposed;
                Status = sb.ToString();
            }
            catch (Exception e) { Fail("placing the jewellery", e); }
        }

        /// <summary>Ten times a second: has what she shows changed (the game's own answer: a coat opened, a top taken off)? Then she is
        /// measured at once and often until the clothes have settled.</summary>
        [HideFromIl2Cpp]
        private void LookAtClothes()
        {
            _nextLook = Time.time + 0.1f;
            var facade = PlayerFacade.Instance;
            int exposed = facade == null ? 0 : (int)facade.GetExposedBodyPartsByClothesAndCostume();
            if (exposed == _exposed) return;
            _exposed = exposed;
            _clothesSince = Time.time;
            _nextBake = 0f;
        }

        /// <summary>The objects, once the models are made, and anew when the look changes; false until then.</summary>
        [HideFromIl2Cpp]
        private bool Build()
        {
            string look = Plugin.Gold.Value + "|" + Plugin.Ruby.Value + "|" + Plugin.Shine.Value + "|" + Plugin.Outline.Value;
            if (_root != null && look == _look) return true;
            _models ??= Models.Get();
            if (_models == null) return false;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _look = look;
            _root = new GameObject("PaimonPiercings");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _materials = new Materials(_models);
            if (_ringMesh == null) _ringMesh = Glue.ToMesh(_models.Ring, "PaimonPiercings.Ring");
            foreach (var s in _sides)
            {
                int layer = s.Anchor.gameObject.layer;
                s.Ring = new Piece("PaimonPiercings.Ring." + s.Name, _root.transform, layer, _ringMesh, _materials.Small);
                s.Armlet = new Piece("PaimonPiercings.Armlet." + s.Name, _root.transform, layer, null, _materials.Armlet);
                s.Beads = null;
                s.Chain = null;
                s.FitKey = "";
            }
            _nextBake = 0f;
            Plugin.Logger.LogInfo("[SFM-ACCEPT] wear: ring, chain and armlet on both sides (armlet " + _models.Armlet.Positions.Count + " vertices)");
            return true;
        }

        [HideFromIl2Cpp]
        private static float ArmLength(Side s) => Vector3.Distance(s.Shoulder.position, s.Elbow.position);

        /// <summary>Where the armlet is: y up the arm to the shoulder, z to the crest, the origin on its lower edge on the bone's line.
        /// The arm bones' own axes: forward points out of her side with the arm down, right to the back (left arm) / the front
        /// (right arm) [observed 2026-11-24].</summary>
        [HideFromIl2Cpp]
        private static void ArmletFrame(Side s)
        {
            NVector3 shoulder = Glue.N(s.Shoulder.position), elbow = Glue.N(s.Elbow.position);
            NVector3 up = NVector3.Normalize(shoulder - elbow);
            float a = Plugin.CrestAngle.Value * Mathf.Deg2Rad;
            Vector3 front = s.Left ? -s.Shoulder.right : s.Shoulder.right;
            NVector3 crest = Glue.N(s.Shoulder.forward) * (float)Math.Cos(a) + Glue.N(front) * (float)Math.Sin(a);
            crest = NVector3.Normalize(crest - up * NVector3.Dot(crest, up));
            s.Rotation = Turn.Look(crest, up);
            s.Origin = shoulder - up * (NVector3.Distance(shoulder, elbow) * Plugin.ArmletPosition.Value + Jewels.BandTop * 0.5f * Scale(s));
        }

        // Metres per cm of the model. Until the arm is measured: upper arm 26 cm long and 3.6 cm thick (first save).
        [HideFromIl2Cpp]
        private static float Scale(Side s) => s.Fit != null ? s.Fit.Scale(Plugin.ArmletSize.Value) : ArmLength(s) / 0.26f * 0.01f * Plugin.ArmletSize.Value;

        /// <summary>What changes when her body is changed (height, arms, breasts, nipples) or other clothes are put on.</summary>
        [HideFromIl2Cpp]
        private string BodyKey()
        {
            string R(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            foreach (var s in _sides) sb.Append(R((float)Math.Round(ArmLength(s) / 0.004f))).Append(R((float)Math.Round(s.NippleSize / 0.03f))).Append('|');
            return sb.Append(Plugin.ArmletSize.Value).Append('|').Append(Plugin.ArmletPosition.Value).Append('|').Append(Plugin.CrestAngle.Value)
                     .Append('|').Append(Plugin.RingSize.Value).Append('|').Append(Plugin.DebugDisable.Value).ToString();
        }

        /// <summary>Bake her and measure: often right after she is dressed or changed (bones and clothes settle), then now and then.</summary>
        [HideFromIl2Cpp]
        private void Measure()
        {
            var watch = Stopwatch.StartNew();
            string key = BodyKey();
            if (key != _bodyKey) { _bodyKey = key; _wornSince = Time.time; }
            _nextBake = Time.time + (Time.time - _clothesSince < 2f ? 0.2f : Time.time - _wornSince < 4f ? 0.5f : 2f);
            if (!_meter.HasBody || !_meter.Bake()) return;
            double baked = watch.Elapsed.TotalMilliseconds;
            foreach (var s in _sides) MeasureNipple(s);
            if (Time.time - _wornSince < 4f || Time.time >= _nextShapes) { _nextShapes = Time.time + 10f; _meter.MeasureShapes(Time.time - _wornSince < 4f); }
            foreach (var s in _sides) MeasureArm(s, key);
            Timing = "bake " + baked.ToString("0.0", CultureInfo.InvariantCulture) + " ms, all " + watch.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) +
                     " ms; " + _meter.Shapes;
        }

        [HideFromIl2Cpp]
        private void MeasureNipple(Side s)
        {
            Transform a = s.Anchor;
            NVector3 forward = Glue.N(a.forward);
            s.HasApex = _meter.Tip(Glue.N(a.position), forward, s.NippleSize, out NVector3 tip, out int vertex);
            if (!s.HasApex) return;
            if (vertex != s.ApexVertex) Plugin.Logger.LogInfo("[SFM-ACCEPT] apex: " + s.Name + " nipple tip is vertex " + vertex);
            s.ApexVertex = vertex;
            s.ApexLocal = a.InverseTransformPoint(Glue.U(tip));
            s.Cover = _meter.Covered(tip, forward, out s.Coat);
            if ((Plugin.DebugDisable.Value & 8) != 0) { s.Cover = -1f; s.Coat = false; }
            float ring = RingScale(s);
            NVector3 pierced = Pierced(s, tip, s.Cover);
            var cut = _meter.NippleCut(pierced, Glue.N(a.right), forward, Glue.N(a.up), s.Cover > 0f);
            (s.SwingLow, s.SwingHigh) = RingHang.Limits(cut, -Jewels.RingHook.Y * 0.01f * ring, 0.3f * 0.01f * ring);
        }

        [HideFromIl2Cpp]
        private static float Nipple(Side s) => s.NippleSize / ReferenceNipple;

        [HideFromIl2Cpp]
        private static float RingScale(Side s) => Plugin.RingSize.Value * Nipple(s);

        /// <summary>Where the ring goes through: a little behind the nipple's tip, or on the cloth over it.</summary>
        [HideFromIl2Cpp]
        private static NVector3 Pierced(Side s, NVector3 tip, float cover) =>
            tip + Glue.N(s.Anchor.forward) * (cover > 0f ? cover - 0.0015f : -Plugin.DepthCm.Value * 0.01f * Nipple(s));

        [HideFromIl2Cpp]
        private void MeasureArm(Side s, string key)
        {
            bool round = (Plugin.DebugDisable.Value & 2) != 0;
            float height = Jewels.BandTop * Scale(s);
            ArmFit fit = null;
            if (!round)
            {
                fit = _meter.Fit(s.Left, s.Origin, s.Rotation, height, ArmLength(s) * 0.3f, Clearance, out float sleeve);
                s.Sleeve = (Plugin.DebugDisable.Value & 8) == 0 ? sleeve : 0f;
            }
            if (fit == null)
            {
                if (s.Fit != null && !round) return;           // no clean outline in this pose: keep it
                fit = ArmFit.Round(ArmLength(s) / 0.26f * 0.036f, height);
            }
            float change = s.Fit == null ? 1f : s.Fit.Difference(fit);
            if (key == s.FitKey && change < 0.0015f) return;
            s.FitKey = key;
            s.Fit = fit;
            s.Fits++;
            s.Armlet.Replace(Glue.ToMesh(fit.Bend(_models.Armlet, Plugin.ArmletSize.Value), "PaimonPiercings.Armlet." + s.Name));
            if (s.Fits <= 20)
                Plugin.Logger.LogInfo("[SFM-ACCEPT] armlet: " + s.Name + " shaped to her arm, radius " + Cm(fit.Low.A0) + " (low) " + Cm(fit.High.A0) +
                                      " (high) cm, changed by " + Cm(change) + " cm" + (s.Sleeve > 0f ? ", under a sleeve of " + Cm(s.Sleeve) + " cm" : ""));
        }

        /// <summary>The armlet itself, thicker than the arm in it.</summary>
        [HideFromIl2Cpp]
        private void ArmletCollider(Side s)
        {
            if (s.Fit == null) return;
            float k = Scale(s), r = s.Fit.MeanRadius + 0.42f * k;
            NVector3 up = NVector3.Transform(NVector3.UnitY, s.Rotation);
            NVector3 middle = NVector3.Transform(new NVector3(s.Fit.Low.Middle.X + s.Fit.High.Middle.X, 0f, s.Fit.Low.Middle.Y + s.Fit.High.Middle.Y) * 0.5f, s.Rotation);
            _colliders.Add(Collider.Tube(s.Origin + middle, new System.Numerics.Vector2(r), s.Origin + middle + up * (Jewels.CrownTop * k), new System.Numerics.Vector2(r),
                                         NVector3.Transform(NVector3.UnitX, s.Rotation), NVector3.Transform(NVector3.UnitZ, s.Rotation)));
        }

        [HideFromIl2Cpp]
        private void Place(Side s, StringBuilder sb)
        {
            float dt = Time.deltaTime;
            Transform a = s.Anchor;
            float ring = RingScale(s);
            NVector3 forward = Glue.N(a.forward), up = Glue.N(a.up), axis = Glue.N(a.right);
            NVector3 tip = Glue.N(s.HasApex ? a.TransformPoint(s.ApexLocal) : a.position);
            bool hidden = s.Cover > ThroughCloth || s.Coat;
            NVector3 pierced = Pierced(s, tip, -1f), target = Pierced(s, tip, hidden ? -1f : s.Cover);
            float step = NVector3.Dot(target - pierced, forward);
            s.CoverShown = s.HasSwing ? s.CoverShown + (step - s.CoverShown) * (1f - (float)Math.Exp(-10f * dt)) : step;
            pierced += forward * s.CoverShown;
            NVector3 clasp = s.Fit != null ? s.Origin + NVector3.Transform(s.Fit.Bend(Jewels.Clasp, Plugin.ArmletSize.Value), s.Rotation) : s.Origin;

            // The ring swings about the piercing (a small pendulum), between straight down and the chain's pull, until it lies on her.
            NVector3 pull = s.Chain != null && s.Chain.Count > 3 ? s.Chain.Joint(2) - s.Chain.Joint(0) : NVector3.Zero;
            double want = RingHang.Clamp(RingHang.Angle(forward, up, -NVector3.UnitY, pull, s.Pull.Offset.LengthSquared() > 1e-5f ? 0.95f : 0.6f), s.SwingLow, s.SwingHigh);
            if (!s.HasSwing) { s.Swing = want; s.SwingSpeed = 0; s.HasSwing = true; }
            for (float left = Math.Min(dt, 0.05f); left > 1e-5f; left -= 0.005f)
            {
                float h = Math.Min(left, 0.005f);
                s.SwingSpeed += ((want - s.Swing) * 420 - s.SwingSpeed * 22) * h;
                s.Swing += s.SwingSpeed * h;
                double held = RingHang.Clamp(s.Swing, s.SwingLow, s.SwingHigh);
                if (held != s.Swing) { s.Swing = held; s.SwingSpeed = 0; }
            }
            NVector3 hang = RingHang.Direction(s.Swing, forward, up), ringUp = -hang;
            NQuaternion ringRotation = Turn.Look(NVector3.Cross(axis, ringUp), ringUp);
            s.Ring.Place(pierced, ringRotation, ring);
            NVector3 hook = pierced + NVector3.Transform(Jewels.RingHook * (0.01f * ring), ringRotation);

            s.Armlet.Place(s.Origin, s.Rotation, 1f);
            bool chain = PlaceChain(s, hook, clasp, !hidden);
            s.Ring.Show(!hidden);
            s.Armlet.Show(s.Sleeve <= 0f);
            if (sb == null) return;
            sb.Append(s.Name).Append(": nipple ").Append(s.Cover < 0f ? "bare" : Cm(s.Cover) + " cm under cloth").Append(s.Coat ? " and a coat" : "").Append(hidden ? " (hidden)" : "")
              .Append(", ring at ").Append((s.Swing * 57.2958).ToString("0", CultureInfo.InvariantCulture)).Append(" of ").Append((s.SwingLow * 57.2958).ToString("0", CultureInfo.InvariantCulture))
              .Append("..").Append((s.SwingHigh * 57.2958).ToString("0", CultureInfo.InvariantCulture)).Append(" deg");
            if (chain)
                sb.Append(", chain ").Append(s.Chain.Beads).Append(" beads ").Append(Cm(s.Chain.Length)).Append(" cm over ").Append(Cm(NVector3.Distance(hook, clasp)))
                  .Append(" cm, missing ").Append(Cm(s.Chain.Missing)).Append(" of ").Append(Cm(s.Chain.Needed)).Append(", breast ").Append(Cm(s.Pull.Offset.Length())).Append(" cm ").Append(s.Angle.ToString("0", CultureInfo.InvariantCulture)).Append(" deg x").Append(s.Elongated.ToString("0.00", CultureInfo.InvariantCulture)).Append(", stretch ").Append(s.Chain.Stretch.ToString("0.00", CultureInfo.InvariantCulture)).Append(", ").Append(s.Chain.Touching).Append(" touching, deepest ").Append(Cm(Deepest(s))).Append(" cm");
            sb.Append(", armlet ").Append(Cm(s.Fit != null ? s.Fit.MeanRadius : 0f)).Append(" cm").Append(s.Sleeve > 0f ? " under a sleeve of " + Cm(s.Sleeve) + " cm" : "").Append(", shaped ").Append(s.Fits).Append("x; ");
        }

        [HideFromIl2Cpp]
        private bool PlaceChain(Side s, NVector3 hook, NVector3 clasp, bool shown)
        {
            bool on = shown && s.Fit != null && (Plugin.DebugDisable.Value & 4) == 0;
            s.Beads?.Show(on);
            if (!on)
            {
                s.Chain?.Reset();
                s.Pull.Update(Time.deltaTime, 0f, 1f, NVector3.Zero);
                return false;
            }
            float scale = Scale(s), pitch = Jewels.BeadPitch * scale;
            NVector3 shoulder = Glue.N(s.Shoulder.position);
            // The length does not change with her pose: from parts of her that keep their lengths (but for her breasts' bounce), as they
            // were when it was made; anew for another body or setting.
            bool pulled = s.Pull.Offset.LengthSquared() > 1e-8f, settling = Time.time - _wornSince < 3f; // her bones settle after a load
            if (!pulled || s.Reach <= 0f)
            {
                NVector3 collar = s.Collar != null ? Glue.N(s.Collar.position) : shoulder;
                float reach = NVector3.Distance(Glue.N(s.Anchor.position), collar) + NVector3.Distance(collar, shoulder) + NVector3.Distance(shoulder, clasp);
                s.Reach = s.Reach <= 0f || settling ? reach : s.Reach + (reach - s.Reach) * (1f - (float)Math.Exp(-Time.deltaTime));
            }
            string made = Plugin.ChainLength.Value + "|" + Plugin.RingSize.Value;
            if (s.Chain == null || made != s.ChainMade || Math.Abs(scale / s.ChainScale - 1f) > 0.05f || Math.Abs(s.Reach / s.ChainReach - 1f) > (settling ? 0.015f : 0.12f))
            {
                float length = Plugin.ChainLength.Value * s.Reach;
                int n = Math.Clamp((int)Math.Round(length / Math.Max(pitch, 1e-4f)), 6, 120);
                s.Chain = new BeadChain(n, pitch, Jewels.BeadRadius * scale);
                s.ChainMade = made;
                s.ChainReach = s.Reach;
                s.ChainScale = scale;
                s.Beads?.Destroy();
                s.Beads = new BeadMesh("PaimonPiercings.Chain." + s.Name, _root.transform, s.Anchor.gameObject.layer, _models.Bead, n, scale * 100f, _materials.Small);
                Plugin.Logger.LogInfo("[SFM-ACCEPT] chain: " + s.Name + " " + n + " beads of " + Cm(pitch) + " cm, " + Cm(n * pitch) + " cm long (reach " + Cm(s.Reach) + " cm)");
            }
            s.Chain.Damping = Plugin.Damping.Value;
            s.Chain.Gravity = new NVector3(0f, -9.81f * Plugin.Gravity.Value, 0f);
            LayWay(s, hook, clasp);
            if (StaysBehind(s) || Wound(s, hook, clasp)) { s.Chain.Reset(); s.Returned++; }
            s.Chain.Colliders.Clear();
            s.Chain.Colliders.AddRange(_colliders);
            // A breast drawn out faces its chain: its ball (of a breast at rest) is not in the way then, and would push the chain that
            // pulls it.
            int ball = _meter.FirstBreast + (s.Left ? 0 : 1);
            if (_meter.HasBreasts && ball < s.Chain.Colliders.Count && s.Chain.Colliders[ball].Shape == Collider.ShapeKind.Ball)
                s.Chain.Colliders[ball] = s.Chain.Colliders[ball].Smaller(Math.Max(0f, 1f - s.Pull.Offset.Length() / (0.04f * _anim.transform.lossyScale.y)));
            long before = Stopwatch.GetTimestamp();
            s.Chain.Update(Time.deltaTime, hook, clasp);
            _chainMs += ((Stopwatch.GetTimestamp() - before) * 2000.0 / Stopwatch.Frequency - _chainMs) * 0.05;
            s.Pull.MaxStretch = (Plugin.DebugDisable.Value & 16) != 0 ? 0f : Plugin.MaxStretchCm.Value / 100f * _anim.transform.lossyScale.y;
            s.Pull.Tolerance = 0.003f + 0.004f * s.Chain.Length;
            s.Pull.Update(Time.deltaTime, s.Chain.Missing, s.Chain.Slack, s.Chain.PullDirection);
            // Under a loose sleeve: not the beads at the armlet's end that are in the sleeve (they would show through its folds).
            int shownBeads = s.Chain.Beads;
            if (s.Sleeve > 0f)
            {
                NVector3 elbow = Glue.N(s.Elbow.position);
                shownBeads = s.Chain.Beads;
                while (shownBeads > 0 && BodyShapes.SegmentDistance(s.Chain.Joint(shownBeads), shoulder, elbow) < s.Sleeve) shownBeads--;
            }
            s.Beads.Place(s.Chain, shownBeads);
            return true;
        }

        /// <summary>The chain is wound far round her arm (its way is much longer than the gap) and pulls her breast for that: laid in front anew.</summary>
        [HideFromIl2Cpp]
        private static bool Wound(Side s, NVector3 hook, NVector3 clasp)
        {
            float gap = NVector3.Distance(hook, clasp);
            if (s.Chain.Needed < gap + 0.3f * s.Chain.Length || s.Pull.Offset.Length() < 0.01f) { s.WoundSince = -1f; return false; }
            if (s.WoundSince < 0f) s.WoundSince = Time.time;
            if (Time.time - s.WoundSince < 0.15f) return false;
            s.WoundSince = Time.time + 1f;                    // not again at once
            return true;
        }

        /// <summary>When she bends her arms (running) they can come over the chain; it then hangs round the back of the arm. With the arm
        /// down again for a moment it is laid in front anew.</summary>
        [HideFromIl2Cpp]
        private bool StaysBehind(Side s)
        {
            Transform hand = _anim.GetBoneTransform(s.Left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (hand == null) return false;
            NVector3 shoulder = Glue.N(s.Shoulder.position), elbow = Glue.N(s.Elbow.position), wrist = Glue.N(hand.position);
            NVector3 outwards = Glue.N(s.Left ? -_anim.transform.right : _anim.transform.right), front = Glue.N(_anim.transform.forward);
            bool down = NVector3.Dot(NVector3.Normalize(elbow - shoulder), -NVector3.UnitY) > 0.6f && NVector3.Dot(NVector3.Normalize(wrist - elbow), -NVector3.UnitY) > 0.5f;
            if (!down || !s.Chain.Behind(shoulder, elbow, wrist, outwards, front, 0.12f)) { s.BehindSince = -1f; return false; }
            if (s.BehindSince < 0f) s.BehindSince = Time.time;
            if (Time.time - s.BehindSince < 0.4f) return false;
            s.BehindSince = -1f;
            return true;
        }

        /// <summary>The way the chain is laid along when it is put on (or was stuck): out in front of everything, across, and to the clasp
        /// from outside - so it starts on the right side of her arm.</summary>
        [HideFromIl2Cpp]
        private void LayWay(Side s, NVector3 hook, NVector3 clasp)
        {
            NVector3 front = Glue.N(_anim.transform.forward), crest = NVector3.Transform(NVector3.UnitZ, s.Rotation);
            float far = 0.1f;
            foreach (var c in _colliders)
                if (c.Shape == Collider.ShapeKind.Capsule) far = Math.Max(far, Math.Min(0.6f, NVector3.Dot(c.Foremost(front) - hook, front) + 0.04f));
            NVector3 out_ = clasp + crest * 0.1f;
            s.Chain.Way.Clear();
            s.Chain.Way.Add(hook + front * far);
            s.Chain.Way.Add(out_ + front * Math.Max(0f, far - NVector3.Dot(out_ - hook, front)));
            s.Chain.Way.Add(out_);
        }

        /// <summary>Diagnostics (bridge: <c>game set PaimonPiercings.JewelController::ClipTest true</c>): every frame, the beads inside her arms'
        /// drawn skin (baked, independent of the collision shapes); the worst since it was switched on.</summary>
        public static bool ClipTest;
        public static string Clip = "";
        private int _clipFrames, _clipBad, _clipWorst;
        private float _clipDepth;
        private string _clipWhere = "";

        [HideFromIl2Cpp]
        private void TestClipping()
        {
            if (!ClipTest) { _clipFrames = _clipBad = _clipWorst = 0; _clipDepth = 0f; _clipWhere = ""; return; }
            _clipFrames++;
            var points = new List<NVector3>();
            foreach (var s in _sides)
                if (s.Chain != null)
                    for (int k = 2; k < s.Chain.Count - 2; k++) points.Add(s.Chain.Joint(k));
            var (count, deepest, where) = _meter.InsideArms(points);
            if (count > 0) _clipBad++;
            _clipWorst = Math.Max(_clipWorst, count);
            if (deepest > _clipDepth) { _clipDepth = deepest; _clipWhere = where; }
            Clip = _clipFrames + " frames, beads in her arms in " + _clipBad + " of them, most " + _clipWorst + ", deepest " + Cm(_clipDepth) + " cm " + _clipWhere + "; now " + count + " / " + Cm(deepest) +
                   " cm; last " + _sides[1].Chain?.LastPutBack + ", ends in " + _sides[1].Chain?.EndDepths() + ", put back " + _sides[0].Chain?.PutBack + " / " + _sides[1].Chain?.PutBack + ", steps " + _sides[0].Chain?.Steps + " / " + _sides[1].Chain?.Steps + " moving " + _sides[0].Chain?.Moving + " fast " + _sides[0].Chain?.Fast.ToString("0.0") + " / " + _sides[1].Chain?.Fast.ToString("0.0") + ", to the front " + _sides[0].Returned + " / " + _sides[1].Returned + ", laid anew " + _sides[0].Chain?.Relaid + " / " + _sides[1].Chain?.Relaid + ", " + _colliders.Count + " shapes, " + PerFrame;
        }

        [HideFromIl2Cpp]
        private float Deepest(Side s)
        {
            float worst = -1f;
            for (int k = 2; k < s.Chain.Count - 2; k++)
                foreach (var c in _colliders) worst = Math.Max(worst, c.Depth(s.Chain.Joint(k), Jewels.BeadRadius * s.ChainScale, out _));
            return worst;
        }

        private static string Cm(float m) => (m * 100f).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>Each kind of failure is logged once, not every frame.</summary>
        [HideFromIl2Cpp]
        private void Fail(string what, Exception e)
        {
            if (_failed.Add(what + e.GetType().Name)) Plugin.Logger.LogError(what + " failed: " + e);
        }
    }
}
