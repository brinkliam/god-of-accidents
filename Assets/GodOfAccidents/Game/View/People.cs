using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GOA.Game
{
    /// <summary>
    /// The villagers' bodies, clothes, hats, tools and baked movements, read from Resources/People/people.bytes
    /// (made by tools/people, see docs/ASSET_LICENSES.md). Two rigs, 0 = man and 1 = woman, share one texture of poses:
    /// a row is a moment of a movement, three pixels are one bone. Changing what is in the file never needs new code here.
    /// </summary>
    public static class People
    {
        [Serializable] sealed class Header { public RigData[] rigs = null; public MeshData[] meshes = null; public int poseRows = 0, poseWidth = 0, poseStart = 0, step = 0; }
        [Serializable] sealed class RigData { public string name = null; public ClipData[] clips = null; public float headX = 0, headY = 0, headZ = 0, height = 0; }
        [Serializable] sealed class ClipData { public string name = null; public int row = 0, count = 0; public float fps = 0; public bool loop = false; public float speed = 0; }
        [Serializable] sealed class MeshData { public string name = null; public int vstart = 0, verts = 0, istart = 0, indices = 0; }

        /// <summary>One baked movement. Speed is how fast it walks, in metres a second (0 for those that stay put).</summary>
        public sealed class Clip
        {
            public string Name; public int Row, Count; public float Seconds, Speed; public bool Loop;
            /// <summary>Row of the pose texture at a moment (0..1) of the movement.</summary>
            public float At(float u) => Row + Mathf.Clamp01(u) * Count;
        }

        sealed class Rig { public readonly Dictionary<string, Clip> Clips = new Dictionary<string, Clip>(); public float Height; }

        static Rig[] _rigs;
        static byte[] _bytes;
        static int _data;
        static readonly Dictionary<string, MeshData> _meshData = new Dictionary<string, MeshData>();
        static readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();
        static Material _material;
        public static Material Material { get { Load(); return _material; } }
        static bool _tried;

        /// <summary>Reads the file the first time anything is asked of it (and again if Unity has thrown the textures away).</summary>
        static void Load()
        {
            if (_tried && (_rigs == null || _material)) return;
            _tried = true;
            _rigs = null; _meshes.Clear(); _meshData.Clear();
            var asset = Resources.Load<TextAsset>("People/people");
            var shader = Resources.Load<Shader>("Shaders/GOA_Villager");
            if (!asset || !shader) { Debug.LogError("[GOA] The villagers' bodies are missing from Resources/People."); return; }
            _bytes = asset.bytes;
            Resources.UnloadAsset(asset);
            int jsonLength = BitConverter.ToInt32(_bytes, 8);
            var h = JsonUtility.FromJson<Header>(System.Text.Encoding.UTF8.GetString(_bytes, 12, jsonLength));
            _data = 12 + jsonLength;
            foreach (var m in h.meshes) _meshData[m.name] = m;

            // poses are stored as differences from the row above (small numbers squeeze well); add them up again
            int channels = h.poseWidth * 4, rows = h.poseRows, count = channels * rows;
            int low = _data + h.poseStart, high = low + count;
            var half = new ushort[count];
            var toHalf = 1f / h.step;
            for (int c = 0; c < channels; c++)
            {
                int sum = 0, i = c * rows;
                for (int r = 0; r < rows; r++, i++)
                {
                    sum += (short)(_bytes[low + i] | (_bytes[high + i] << 8));
                    half[r * channels + c] = Mathf.FloatToHalf(sum * toHalf);
                }
            }
            var poses = new Texture2D(h.poseWidth, rows, TextureFormat.RGBAHalf, false, true)
                { name = "GOA_Poses", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
            poses.SetPixelData(half, 0);
            poses.Apply(false, true);

            _material = new Material(shader) { name = "GOA_Villager", enableInstancing = true };
            _material.SetTexture("_Poses", poses);
            _material.SetVector("_HeadMan", new Vector4(h.rigs[0].headX, h.rigs[0].headY, h.rigs[0].headZ, 0));
            _material.SetVector("_HeadWoman", new Vector4(h.rigs[1].headX, h.rigs[1].headY, h.rigs[1].headZ, 0));

            var rigs = new Rig[h.rigs.Length];
            for (int g = 0; g < rigs.Length; g++)
            {
                rigs[g] = new Rig { Height = h.rigs[g].height };
                foreach (var c in h.rigs[g].clips)
                    rigs[g].Clips[c.name] = new Clip { Name = c.name, Row = c.row, Count = c.count, Seconds = c.count / c.fps, Speed = c.speed, Loop = c.loop };
            }
            _rigs = rigs;
        }

        public static float Height(int rig) { Load(); return _rigs[rig].Height; }
        /// <summary>First pixel column of a rig's bones in the pose texture.</summary>
        public static float Column(int rig) => rig * 63f;

        public static Clip Get(int rig, string name)
        {
            Load();
            if (_rigs[rig].Clips.TryGetValue(name, out var c)) return c;
            Debug.LogError($"[GOA] No movement called '{name}'");
            return _rigs[rig].Clips["idle"];
        }

        /// <summary>A body, garment, hat, tool or load, e.g. "man/tunic", "woman/skirt.far", "man/hat_straw" (null if there is none).</summary>
        public static Mesh Mesh(string name)
        {
            Load();
            if (_meshes.TryGetValue(name, out var mesh)) return mesh;
            if (!_meshData.TryGetValue(name, out var d)) { _meshes[name] = null; return null; }
            mesh = new Mesh { name = "GOA_" + name };
            mesh.SetVertexBufferParams(d.verts,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4));
            const MeshUpdateFlags quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.SetVertexBufferData(_bytes, _data + d.vstart, 0, d.verts * 28, 0, quick);
            var indices = new ushort[d.indices];
            Buffer.BlockCopy(_bytes, _data + d.istart, indices, 0, d.indices * 2);
            mesh.SetIndexBufferParams(d.indices, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, d.indices, quick);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, d.indices), quick);
            mesh.bounds = new Bounds(Vector3.up, Vector3.one * 5f);   // the shader moves the corners, so the box is only a rough one
            mesh.UploadMeshData(true);
            _meshes[name] = mesh;
            return mesh;
        }

        /// <summary>A colour as one number, for the shader to take apart again.</summary>
        public static float Pack(Color c)
        {
            int B(float v) => Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
            return B(c.r) * 65536 + B(c.g) * 256 + B(c.b);
        }
    }

    /// <summary>
    /// Collects who wears and carries what this frame and draws every copy of the same thing in one go: a whole village in a
    /// few dozen draw calls instead of a few hundred.
    /// </summary>
    public sealed class Crowd
    {
        const int Room = 60;   // fits the smallest per-draw buffer of phones and browsers
        sealed class Batch
        {
            public Mesh mesh; public int n; public Bounds bounds; public bool shadow;
            public readonly Matrix4x4[] at = new Matrix4x4[Room];
            public readonly Vector4[] a = new Vector4[Room], b = new Vector4[Room], c = new Vector4[Room];
            public readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        }

        static readonly int A = Shader.PropertyToID("_A"), B = Shader.PropertyToID("_B"), C = Shader.PropertyToID("_C");
        readonly Dictionary<Mesh, List<Batch>> _byMesh = new Dictionary<Mesh, List<Batch>>();
        readonly List<Batch> _all = new List<Batch>();
        readonly Material _material;
        public int People { get; private set; }
        public int Draws { get; private set; }

        /// <param name="material">What to draw with; the villagers' own if not given.</param>
        public Crowd(Material material = null) { _material = material; }

        public void Begin() { foreach (var b in _all) b.n = 0; People = 0; }

        static readonly HashSet<string> _nowhere = new HashSet<string>();
        /// <summary>How often somebody had no place so far. It should stay at nothing.</summary>
        public static int Lost { get; private set; }
        /// <summary>
        /// Somebody whose place is not a number. Left in, one of them hides everybody drawn with them, so they are left out,
        /// and the log says who it was.
        /// </summary>
        internal static bool Nowhere(Vector3 p, UnityEngine.Object who)
        {
            float sum = p.x + p.y + p.z;
            if (!float.IsNaN(sum) && !float.IsInfinity(sum)) return false;
            Lost++;
            if (_nowhere.Add(who.name)) Debug.LogWarning("[GOA] " + who.name + " is nowhere: " + p);   // (a name costs memory: only here)
            return true;
        }

        public void Person() => People++;

        public void Add(Mesh mesh, in Matrix4x4 at, in Vector4 a, in Vector4 b, in Vector4 c, bool shadow)
        {
            if (!mesh) return;
            if (!_byMesh.TryGetValue(mesh, out var list)) _byMesh[mesh] = list = new List<Batch>();
            Batch into = null;
            foreach (var x in list) if (x.n < Room && (x.n == 0 || x.shadow == shadow)) { into = x; break; }
            if (into == null) { into = new Batch { mesh = mesh }; list.Add(into); _all.Add(into); }
            var p = (Vector3)at.GetColumn(3);
            if (Nowhere(p, mesh)) return;
            if (into.n == 0) { into.bounds = new Bounds(p, Vector3.one * 8f); into.shadow = shadow; }
            else into.bounds.Encapsulate(new Bounds(p, Vector3.one * 8f));
            int i = into.n++;
            into.at[i] = at; into.a[i] = a; into.b[i] = b; into.c[i] = c;
        }

        public void Draw()
        {
            Draws = 0;
            var material = _material ? _material : global::GOA.Game.People.Material;
            foreach (var x in _all)
            {
                if (x.n == 0) continue;
                x.block.SetVectorArray(A, x.a); x.block.SetVectorArray(B, x.b); x.block.SetVectorArray(C, x.c);
                var rp = new RenderParams(material)
                {
                    matProps = x.block, worldBounds = x.bounds, receiveShadows = true,
                    shadowCastingMode = x.shadow ? ShadowCastingMode.On : ShadowCastingMode.Off,
                };
                Graphics.RenderMeshInstanced(rp, x.mesh, 0, x.at, x.n);
                Draws++;
            }
        }
    }

    /// <summary>What a villager (or a beast) can show over its head. The numbers are cells of Resources/Textures/Feelings.png.</summary>
    public enum Feeling { Shadow = 0, Heart, Note, Shout, Puzzled, Angry, Dizzy, Laugh, Sad, Coin, Sleepy, Idea, Talk, Star, Fright, Bee }

    /// <summary>Little pictures in the world: feelings over heads, and soft round shadows under feet.</summary>
    public sealed class Sprites
    {
        const int Room = 200;
        sealed class Layer
        {
            public Material mat; public int n; public Bounds bounds;
            public readonly Matrix4x4[] at = new Matrix4x4[Room];
            public readonly Vector4[] cell = new Vector4[Room], tint = new Vector4[Room];
            public readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        }
        static readonly int Cell = Shader.PropertyToID("_Cell"), Tint = Shader.PropertyToID("_Tint");
        readonly Layer _flat, _up;
        readonly Mesh _quad;

        public Sprites()
        {
            var tex = Resources.Load<Texture2D>("Textures/Feelings");
            var shader = Resources.Load<Shader>("Shaders/GOA_Sprite");
            Layer Make(float pull, int queue)
            {
                var m = new Material(shader) { name = "GOA_Sprite", enableInstancing = true, renderQueue = queue };
                m.SetTexture("_MainTex", tex); m.SetFloat("_Offset", pull);
                return new Layer { mat = m };
            }
            _flat = Make(0.25f, 2950);   // shadows go down before anything see-through
            _up = Make(1.2f, 3050);
            _quad = new Mesh { name = "SpriteQuad" };
            _quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
            _quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.RecalculateBounds();
        }

        public void Begin() { _flat.n = 0; _up.n = 0; }

        static Vector4 CellOf(Feeling f) { int i = (int)f; return new Vector4((i % 4) * 0.25f, 0.75f - (i / 4) * 0.25f, 0.25f, 0.25f); }

        void Add(Layer l, in Matrix4x4 at, Feeling f, Color tint)
        {
            if (l.n >= Room) return;
            var p = (Vector3)at.GetColumn(3);
            if (Crowd.Nowhere(p, l.mat)) return;
            if (l.n == 0) l.bounds = new Bounds(p, Vector3.one * 6f); else l.bounds.Encapsulate(new Bounds(p, Vector3.one * 6f));
            l.at[l.n] = at; l.cell[l.n] = CellOf(f); l.tint[l.n] = tint; l.n++;
        }

        /// <summary>A soft round shadow on the ground.</summary>
        public void Shadow(Vector3 ground, float radius, float strength)
            => Add(_flat, Matrix4x4.TRS(ground + Vector3.up * 0.06f, Quaternion.Euler(90, 0, 0), new Vector3(radius * 2, radius * 2, 1)), Feeling.Shadow, new Color(0.05f, 0.06f, 0.1f, strength));

        /// <summary>A picture facing the camera.</summary>
        public void Picture(Vector3 at, float size, Feeling f, float strength, Quaternion facing, float turn = 0)
            => Add(_up, Matrix4x4.TRS(at, facing * Quaternion.Euler(0, 0, turn), new Vector3(size, size, 1)), f, new Color(1, 1, 1, strength));

        public void Draw()
        {
            foreach (var l in new[] { _flat, _up })
            {
                if (l.n == 0) continue;
                l.block.SetVectorArray(Cell, l.cell); l.block.SetVectorArray(Tint, l.tint);
                var rp = new RenderParams(l.mat) { matProps = l.block, worldBounds = l.bounds, receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMeshInstanced(rp, _quad, 0, l.at, l.n);
            }
        }
    }
}
