using System;
using System.Threading.Tasks;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using PaimonPiercings.Logic;
using UnityEngine;
using UnityEngine.Rendering;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace PaimonPiercings
{
    /// <summary>The models and drawn textures, made off the main thread while the game starts (pure C#, no Unity).</summary>
    internal sealed class Models
    {
        public JewelMesh Armlet, Ring, Bead;
        public Relief.Image Drawn, Beads, Gold, Ruby;

        private static Task<Models> _task;

        public static void Start() => _task = Task.Run(() =>
        {
            var m = new Models { Armlet = Jewels.Armlet() };
            // Ring and bead in metres at their usual size: the toon outline is measured in the model's own space.
            m.Ring = Jewels.NippleRing().Map((p, n) => (p * 0.01f, n));
            m.Bead = Jewels.Bead().Map((p, n) => (p * 0.01f, n));
            m.Drawn = Relief.Drawn(m.Armlet);
            m.Beads = Relief.Beads();
            m.Gold = Relief.Gold();
            m.Ruby = Relief.Ruby();
            return m;
        });

        /// <summary>The models once they are ready (throws what went wrong making them).</summary>
        public static Models Get() => _task != null && _task.IsCompleted ? _task.GetAwaiter().GetResult() : null;
    }

    internal static class Glue
    {
        public static Vector3 U(NVector3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Quaternion U(NQuaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        public static NVector3 N(Vector3 v) => new NVector3(v.x, v.y, v.z);

        public static Mesh ToMesh(JewelMesh m, string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset }; // survives map changes (UnloadUnusedAssets)
            var v = new Vector3[m.Positions.Count];
            var n = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = U(m.Positions[i]);
                n[i] = U(m.Normals[i]);
            }
            mesh.vertices = v;
            mesh.normals = n;
            if (m.Uvs != null)
            {
                var uv = new Vector2[v.Length];
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(m.Uvs[i].X, m.Uvs[i].Y);
                mesh.uv = uv;
            }
            bool two = m.Indices[1].Count > 0;
            mesh.subMeshCount = two ? 2 : 1;
            mesh.SetTriangles(m.Indices[0].ToArray(), 0);
            if (two) mesh.SetTriangles(m.Indices[1].ToArray(), 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static MeshRenderer Renderer(GameObject go, Material[] materials)
        {
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.allowOcclusionWhenDynamic = false; // the level's baked occlusion hides mod-built renderers from some spots
            return r;
        }
    }

    /// <summary>One rigid piece, placed in the world every frame before rendering.</summary>
    internal sealed class Piece
    {
        private readonly GameObject _go;
        private readonly MeshFilter _filter;
        private Mesh _own;

        public Piece(string name, Transform parent, int layer, Mesh mesh, Material[] materials)
        {
            _go = new GameObject(name) { layer = layer };
            _go.transform.SetParent(parent, false);
            _filter = _go.AddComponent<MeshFilter>();
            if (mesh != null) _filter.sharedMesh = mesh;
            Glue.Renderer(_go, materials);
        }

        public void Place(NVector3 at, NQuaternion rotation, float scale)
        {
            _go.transform.SetPositionAndRotation(Glue.U(at), Glue.U(rotation));
            _go.transform.localScale = Vector3.one * scale;
        }

        /// <summary>Another mesh, owned by this piece (the previous one is destroyed).</summary>
        public void Replace(Mesh mesh)
        {
            if (_own != null) UnityEngine.Object.Destroy(_own);
            _own = mesh;
            _filter.sharedMesh = mesh;
        }

        public void Show(bool on)
        {
            if (_go.activeSelf != on) _go.SetActive(on);
        }

        public void Destroy()
        {
            if (_own != null) UnityEngine.Object.Destroy(_own);
            UnityEngine.Object.Destroy(_go);
        }
    }

    /// <summary>
    /// A chain's beads as one mesh, its vertices written anew every frame (one draw call instead of 45; a skinned mesh would be a
    /// frame late, it is skinned before onPreCull). The vertex arrays live in the game's memory and are written in place, so
    /// nothing is allocated per frame.
    /// </summary>
    internal sealed unsafe class BeadMesh
    {
        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly NVector3[] _p, _n;
        private readonly Il2CppStructArray<Vector3> _vertices, _normals;
        private readonly float _scale;
        public readonly int Beads;

        public BeadMesh(string name, Transform parent, int layer, JewelMesh bead, int beads, float scale, Material[] materials)
        {
            Beads = beads;
            _scale = scale;
            _p = bead.Positions.ToArray();
            _n = bead.Normals.ToArray();
            int each = _p.Length;
            _vertices = new Il2CppStructArray<Vector3>(each * beads);
            _normals = new Il2CppStructArray<Vector3>(each * beads);
            var uv = new Vector2[each * beads];
            var idx = new int[bead.Indices[0].Count * beads];
            for (int b = 0; b < beads; b++)
            {
                for (int i = 0; i < each; i++) uv[b * each + i] = new Vector2(bead.Uvs[i].X, bead.Uvs[i].Y);
                for (int i = 0; i < bead.Indices[0].Count; i++) idx[b * bead.Indices[0].Count + i] = b * each + bead.Indices[0][i];
            }
            _mesh = new Mesh { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.uv = uv;
            _mesh.SetTriangles(idx, 0);
            _go = new GameObject(name) { layer = layer };
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            Glue.Renderer(_go, materials);
        }

        /// <summary>The elements of an Il2Cpp array: after its header (object header, bounds, length: four pointers).</summary>
        private static NVector3* Elements(Il2CppStructArray<Vector3> a) => (NVector3*)IntPtr.Add(a.Pointer, 4 * IntPtr.Size);

        /// <param name="shown">How many beads are drawn, from the ring on.</param>
        public void Place(BeadChain chain, int shown)
        {
            NVector3 origin = chain.Joint(chain.Count / 2), lo = new NVector3(float.MaxValue), hi = new NVector3(float.MinValue);
            NVector3* v = Elements(_vertices), n = Elements(_normals);
            for (int b = 0; b < Beads; b++)
            {
                var (centre, q, stretch) = chain.Bead(b);
                float size = 1f;
                if (b >= shown) stretch = size = 0f;
                NVector3 at = centre - origin;
                lo = NVector3.Min(lo, at);
                hi = NVector3.Max(hi, at);
                NVector3 x = NVector3.Transform(NVector3.UnitX, q), y = NVector3.Transform(NVector3.UnitY, q), z = NVector3.Transform(NVector3.UnitZ, q);
                NVector3 px = x * (_scale * stretch), py = y * (_scale * size), pz = z * (_scale * size);
                for (int i = 0; i < _p.Length; i++)
                {
                    NVector3 p = _p[i], d = _n[i];
                    *v++ = at + px * p.X + py * p.Y + pz * p.Z;
                    *n++ = x * d.X + y * d.Y + z * d.Z;
                }
            }
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            var bounds = new Bounds();
            bounds.SetMinMax(Glue.U(lo - new NVector3(0.02f)), Glue.U(hi + new NVector3(0.02f)));
            _mesh.bounds = bounds;
            _go.transform.position = Glue.U(origin);
        }

        public void Show(bool on)
        {
            if (_go.activeSelf != on) _go.SetActive(on);
        }

        public void Destroy()
        {
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_go);
        }
    }

    /// <summary>
    /// Gold and ruby on the game's own toon shader (UnityChanToonShader, a copy of the handcuff material, so they are lit like her and
    /// her things): drawn texture, cel shading in two steps, a polished reflection (matcap, multiplied) and a thin dark outline.
    /// The handcuff material itself has its shading steps at 0 and adds a realistic matcap at 1.5 - copied as it is, gold becomes a
    /// flat glowing yellow [observed 2026-11-24].
    /// </summary>
    internal sealed class Materials
    {
        public readonly Material[] Armlet, Small;

        public Materials(Models models)
        {
            Material source = FindHandcuffMaterial();
            Texture2D drawn = Texture(models.Drawn, "Drawn"), beads = Texture(models.Beads, "Beads"), gold = Texture(models.Gold, "Gold"), ruby = Texture(models.Ruby, "Ruby");
            Color g = Parse(Plugin.Gold.Value, new Color(0.957f, 0.773f, 0.263f)), r = Parse(Plugin.Ruby.Value, new Color(0.839f, 0.165f, 0.408f));
            Material band = Make(source, "Gold", g, drawn, gold, Plugin.Shine.Value);
            Material stone = Make(source, "Ruby", r, Texture2D.whiteTexture, ruby, 1.6f);
            Armlet = new[] { band, stone };
            Small = new[] { Make(source, "Chain", g, beads, gold, Plugin.Shine.Value) };
        }

        private static Texture2D Texture(Relief.Image img, string name)
        {
            var t = new Texture2D(img.Width, img.Height, TextureFormat.RGBA32, true)
            {
                name = "PaimonPiercings." + name, hideFlags = HideFlags.DontUnloadUnusedAsset,
                wrapMode = name == "Drawn" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8,
            };
            var px = new Color32[img.Width * img.Height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(img.Rgba[4 * i], img.Rgba[4 * i + 1], img.Rgba[4 * i + 2], 255);
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        private static Color Parse(string hex, Color fallback) =>
            ColorUtility.TryParseHtmlString("#" + (hex ?? "").TrimStart('#'), out Color c) ? c : fallback;

        private static Material Make(Material source, string name, Color c, Texture2D texture, Texture2D matcap, float shine)
        {
            Material mat;
            if (source != null) mat = new Material(source);
            else
            {
                Shader shader = Shader.Find("UnityChanToonShader/Toon_DoubleShadeWithFeather");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
            }
            mat.name = "PaimonPiercings." + name;
            mat.hideFlags = HideFlags.DontUnloadUnusedAsset;
            foreach (string tex in new[] { "_MainTex", "_BaseMap", "_1st_ShadeMap", "_2nd_ShadeMap" })
                if (mat.HasProperty(tex)) mat.SetTexture(tex, texture);
            Set(mat, "_BaseColor", c);
            Set(mat, "_Color", c);
            Set(mat, "_Use_BaseAs1st", 0f);
            Set(mat, "_Use_1stAs2nd", 0f);
            Set(mat, "_1st_ShadeColor", new Color(c.r * 0.80f, c.g * 0.66f, c.b * 0.55f, 1f));
            Set(mat, "_2nd_ShadeColor", new Color(c.r * 0.55f, c.g * 0.40f, c.b * 0.30f, 1f));
            Set(mat, "_Set_SystemShadowsToBase", 1f);
            Set(mat, "_BaseColor_Step", 0.5f);
            Set(mat, "_1st_ShadeColor_Step", 0.5f);
            Set(mat, "_BaseShade_Feather", 0.12f);
            Set(mat, "_1st_ShadeColor_Feather", 0.12f);
            Set(mat, "_ShadeColor_Step", 0.2f);
            Set(mat, "_2nd_ShadeColor_Step", 0.2f);
            Set(mat, "_1st2nd_Shades_Feather", 0.15f);
            Set(mat, "_2nd_ShadeColor_Feather", 0.15f);
            Set(mat, "_HighColor", new Color(0.35f, 0.33f, 0.25f, 1f));
            Set(mat, "_HighColor_Power", 0.12f);
            Set(mat, "_Is_SpecularToHighColor", 1f);
            Set(mat, "_Is_BlendAddToHiColor", 1f);
            Set(mat, "_RimLight", 0f);
            Set(mat, "_MatCap", 1f);
            if (mat.HasProperty("_MatCap_Sampler")) mat.SetTexture("_MatCap_Sampler", matcap);
            Set(mat, "_MatCapColor", new Color(shine, shine, shine, 1f));
            Set(mat, "_Is_BlendAddToMatCap", 0f);                 // multiplied
            Set(mat, "_Is_LightColor_MatCap", 0f);
            Set(mat, "_Is_UseTweakMatCapOnShadow", 0f);
            Set(mat, "_Is_LightColor_Base", 1f);
            Set(mat, "_Outline_Width", Plugin.Outline.Value);
            Set(mat, "_Farthest_Distance", 10f);
            Set(mat, "_Nearest_Distance", 0.5f);
            Set(mat, "_Outline_Color", new Color(0.16f, 0.08f, 0.02f, 1f));
            return mat;
        }

        private static void Set(Material m, string name, float v) { if (m.HasProperty(name)) m.SetFloat(name, v); }
        private static void Set(Material m, string name, Color v) { if (m.HasProperty(name)) m.SetColor(name, v); }

        /// <summary>The game's handcuff material (name "tejyou..."), found among the loaded materials.</summary>
        private static Material FindHandcuffMaterial()
        {
            try
            {
                foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
                {
                    var mat = o.TryCast<Material>();
                    if (mat != null && mat.name != null && mat.name.StartsWith("tejyou", StringComparison.Ordinal)) return mat;
                }
            }
            catch (Exception e) { Plugin.Logger.LogWarning("handcuff material lookup failed: " + e.Message); }
            Plugin.Logger.LogWarning("handcuff material not found; using a toon/standard shader");
            return null;
        }
    }
}
