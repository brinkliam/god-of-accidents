using System.Collections.Generic;
using GOA.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace GOA.Game
{
    /// <summary>GPU-instanced vegetation and scatter: forests, wildflowers, reeds, rocks and crops, and the meadow (see Grass).</summary>
    public sealed class Foliage
    {
        sealed class Set
        {
            public Mesh mesh; public Material mat; public bool shadows; public float maxDistance;
            public readonly List<Cell> cells = new List<Cell>();
            public readonly Dictionary<long, Cell> byKey = new Dictionary<long, Cell>();
        }

        sealed class Cell
        {
            public readonly List<Matrix4x4> m = new List<Matrix4x4>();
            public Bounds bounds;
            public bool hasBounds;
            public Matrix4x4[] arr;
        }

        readonly List<Set> _sets = new List<Set>();
        public float Density = 1f;
        public bool DrawGrass = true;
        const float CellSize = 48f;
        readonly Plane[] _planes = new Plane[6];
        public int DrawnInstances { get; private set; }
        Grass _grass;
        // every crown that can stand between somebody and the camera, by squares of eight metres
        const float CrownCell = 8f;
        readonly Dictionary<long, List<(float x, float z, float r, float top)>> _crowns = new Dictionary<long, List<(float, float, float, float)>>();

        static long CrownKey(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;

        void Crown(Vector3 at, float radius, float height)
        {
            for (int gx = Mathf.FloorToInt((at.x - radius) / CrownCell); gx <= Mathf.FloorToInt((at.x + radius) / CrownCell); gx++)
                for (int gz = Mathf.FloorToInt((at.z - radius) / CrownCell); gz <= Mathf.FloorToInt((at.z + radius) / CrownCell); gz++)
                {
                    if (!_crowns.TryGetValue(CrownKey(gx, gz), out var here)) _crowns[CrownKey(gx, gz)] = here = new List<(float, float, float, float)>();
                    here.Add((at.x, at.z, radius, at.y + height));
                }
        }

        /// <summary>The top of the tree whose crown is over this spot, or the lowest number there is where none is.</summary>
        public float CrownAt(Vector3 p)
        {
            float top = float.MinValue;
            if (_crowns.TryGetValue(CrownKey(Mathf.FloorToInt(p.x / CrownCell), Mathf.FloorToInt(p.z / CrownCell)), out var here))
                foreach (var c in here) if ((p.x - c.x) * (p.x - c.x) + (p.z - c.z) * (p.z - c.z) < c.r * c.r) top = Mathf.Max(top, c.top);
            return top;
        }

        /// <summary>The nearest trunk to this spot: how far away its bark is (a large number: there is none near), and where it stands.</summary>
        public (float away, Vector3 at) TrunkNear(Vector3 p)
        {
            float best = 999; var at = Vector3.zero;
            if (_crowns.TryGetValue(CrownKey(Mathf.FloorToInt(p.x / CrownCell), Mathf.FloorToInt(p.z / CrownCell)), out var here))
                foreach (var c in here)
                {
                    float d = Mathf.Sqrt((p.x - c.x) * (p.x - c.x) + (p.z - c.z) * (p.z - c.z)) - Mathf.Clamp(c.r * 0.11f, 0.2f, 1.1f);
                    if (d < best) { best = d; at = new Vector3(c.x, 0, c.z); }
                }
            return (best, at);
        }

        Set NewSet(Mesh mesh, Material mat, bool shadows, float maxDist)
        {
            var s = new Set { mesh = mesh, mat = mat, shadows = shadows, maxDistance = maxDist };
            _sets.Add(s);
            return s;
        }

        static void Add(Set s, Matrix4x4 m)
        {
            Vector3 p = m.GetColumn(3);
            long key = ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellSize);
            if (!s.byKey.TryGetValue(key, out var c)) { c = new Cell(); s.byKey[key] = c; s.cells.Add(c); }
            c.m.Add(m);
            var b = new Bounds(p + Vector3.up * 4, new Vector3(10, 18, 10));
            if (!c.hasBounds) { c.bounds = b; c.hasBounds = true; } else c.bounds.Encapsulate(b);
        }

        // ------------------------------------------------------------------ meshes

        static Mesh PineMesh(int seed, float scale)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            k.Cylinder(Vector3.zero, 0.35f * scale, 2.2f * scale, 6, Palette.Bark);
            k.sway = 1f;
            int tiers = 3 + rng.Next(2);
            float y = 1.4f * scale;
            for (int i = 0; i < tiers; i++)
            {
                float r = (2.6f - i * 0.55f) * scale * (0.9f + (float)rng.NextDouble() * 0.2f);
                float h = (2.6f - i * 0.25f) * scale;
                var col = Color.Lerp(Palette.PineDark, Palette.Pine, i / (float)tiers + (float)rng.NextDouble() * 0.2f);
                k.Cone(new Vector3(0, y, 0), r, h, 7, col, (float)rng.NextDouble() * 60, Mathf.Clamp01(y / (8 * scale)) * 0.6f);
                y += h * 0.55f;
            }
            return k.ToMesh("Pine");
        }

        static Mesh BroadleafMesh(int seed, float scale, Color leaf, Color bark)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            k.Cylinder(Vector3.zero, 0.32f * scale, 3.2f * scale, 6, bark, null, 0.22f * scale);
            // a crown is a heap of rounded clumps: big ones round the middle, a small light one on top
            int blobs = 5 + rng.Next(2);
            float spin = (float)rng.NextDouble() * Mathf.PI * 2;
            for (int i = 0; i <= blobs; i++)
            {
                bool top = i == blobs;
                float a = spin + i * Mathf.PI * 2 / Mathf.Max(1, blobs - 1) + (float)rng.NextDouble() * 0.5f;
                float r = i == 0 ? 0 : top ? 0.35f * scale : (1.25f + (float)rng.NextDouble() * 0.35f) * scale;
                float y = i == 0 ? 3.9f : top ? 5.6f : 3.5f + (float)rng.NextDouble() * 1.1f;
                var c = new Vector3(Mathf.Cos(a) * r, y * scale, Mathf.Sin(a) * r);
                float s = (i == 0 ? 2.15f : top ? 1.25f : 1.25f + (float)rng.NextDouble() * 0.45f) * scale;
                var col = Color.Lerp(leaf, Palette.LeafLight, Mathf.InverseLerp(3.2f, 5.8f, y) * 0.7f + (float)rng.NextDouble() * 0.2f);
                k.Blob(c, new Vector3(s, s * 0.82f, s), col, seed * 7 + i, 0.2f, 1, 0.35f, 1f, 0.7f, 0.3f);
            }
            return k.ToMesh("Broadleaf");
        }

        static Mesh FlowerMesh(int seed)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            Color[] petals = { new Color(0.95f, 0.85f, 0.35f), new Color(0.92f, 0.45f, 0.55f), new Color(0.6f, 0.55f, 0.95f), new Color(0.98f, 0.97f, 0.92f), new Color(0.95f, 0.55f, 0.25f) };
            var pc = petals[seed % petals.Length];
            for (int i = 0; i < 5; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, r = (float)rng.NextDouble() * 0.4f;
                var b = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                float h = 0.3f + (float)rng.NextDouble() * 0.25f;
                k.Tri(b + new Vector3(-0.02f, 0, 0), b + Vector3.up * h, b + new Vector3(0.02f, 0, 0), Palette.GrassB, 0, 1, 0);
                k.sway = 1;
                k.Blob(b + Vector3.up * h, new Vector3(0.11f, 0.06f, 0.11f), pc, seed + i, 0.1f, 0, 1, 1);
                k.sway = 0;
            }
            return k.ToMesh("Flower");
        }

        static Mesh RockMesh(int seed)
        {
            var k = new MeshKit();
            k.Blob(new Vector3(0, 0.2f, 0), new Vector3(1f, 0.6f, 0.8f), Color.Lerp(Palette.Rock, Palette.RockDark, (seed % 5) / 5f), seed, 0.3f, 1);
            return k.ToMesh("Rock");
        }

        static Mesh BushMesh(int seed)
        {
            var k = new MeshKit();
            k.Blob(new Vector3(0, 0.55f, 0), new Vector3(1.1f, 0.75f, 1.0f), Palette.Bush, seed, 0.22f, 1, 0.1f, 0.6f, 0.65f, 0.28f);
            k.Blob(new Vector3(0.6f, 0.4f, 0.3f), new Vector3(0.65f, 0.55f, 0.65f), Palette.Leaf, seed + 3, 0.22f, 1, 0.1f, 0.6f, 0.65f, 0.28f);
            k.Blob(new Vector3(-0.5f, 0.45f, -0.35f), new Vector3(0.6f, 0.5f, 0.6f), Color.Lerp(Palette.Bush, Palette.LeafLight, 0.35f), seed + 5, 0.22f, 1, 0.1f, 0.6f, 0.65f, 0.28f);
            return k.ToMesh("Bush");
        }

        static Mesh ReedMesh(int seed)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            for (int i = 0; i < 7; i++)
            {
                var b = new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f) * 0.8f;
                float h = 1.0f + (float)rng.NextDouble() * 0.8f;
                var col = Color.Lerp(Palette.WheatGreen, Palette.Wheat, (float)rng.NextDouble() * 0.5f);
                k.Tri(b + new Vector3(-0.04f, 0, 0), b + Vector3.up * h, b + new Vector3(0.04f, 0, 0), col, 0, 1, 0);
                k.Tri(b + new Vector3(0, 0, -0.04f), b + Vector3.up * h, b + new Vector3(0, 0, 0.04f), col * 0.9f, 0, 1, 0);
                k.Box(b + Vector3.up * (h * 0.85f), new Vector3(0.07f, 0.25f, 0.07f), new Color(0.45f, 0.3f, 0.18f));
            }
            return k.ToMesh("Reeds");
        }

        public static Mesh CropMesh(int seed, Color col, float height)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            for (int i = 0; i < 5; i++)
            {
                var b = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.9f, 0, ((float)rng.NextDouble() - 0.5f) * 0.4f);
                float h = height * (0.8f + (float)rng.NextDouble() * 0.4f);
                k.Tri(b + new Vector3(-0.05f, 0, 0), b + Vector3.up * h, b + new Vector3(0.05f, 0, 0), col, 0, 1, 0);
                k.Tri(b + new Vector3(0, 0, -0.05f), b + Vector3.up * h, b + new Vector3(0, 0, 0.05f), col * 0.88f, 0, 1, 0);
            }
            return k.ToMesh("Crop");
        }

        // ------------------------------------------------------------------ field crops: one metre of a row per instance

        /// <summary>Wheat or barley: a metre of blades; ripe stalks carry ears; stubble is short and pale.</summary>
        /// <summary>A blade seen from both sides (the stylized shader culls back faces).</summary>
        static void Tri2(MeshKit k, Vector3 a, Vector3 b, Vector3 d, Color col, float sa = 0, float sb = 0, float sd = 0)
        {
            k.Tri(a, b, d, col, sa, sb, sd);
            k.Tri(a, d, b, col * 0.92f, sa, sd, sb);
        }

        public static Mesh WheatRow(int seed, Color stalk, float height, Color? ear, int blades = 9)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            for (int i = 0; i < blades; i++)
            {
                float x = -0.5f + (i + (float)rng.NextDouble() * 0.8f) / blades;
                float zz = ((float)rng.NextDouble() - 0.5f) * 0.28f;
                var b = new Vector3(x, 0, zz);
                float h = height * (0.82f + (float)rng.NextDouble() * 0.3f);
                var lean = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.12f, 0, ((float)rng.NextDouble() - 0.5f) * 0.12f);
                var top = b + Vector3.up * h + lean;
                var col = stalk * (0.9f + (float)rng.NextDouble() * 0.18f); col.a = 1;
                Tri2(k, b + new Vector3(-0.035f, 0, 0), top, b + new Vector3(0.035f, 0, 0), col, 0, 1, 0);
                Tri2(k, b + new Vector3(0, 0, -0.035f), top, b + new Vector3(0, 0, 0.035f), col * 0.86f, 0, 1, 0);
                if (ear.HasValue)
                {
                    // a fat diamond of grain at the tip, nodding a little
                    var e = ear.Value * (0.92f + (float)rng.NextDouble() * 0.14f); e.a = 1;
                    var a0 = top - lean * 0.2f; var a1 = top + Vector3.up * 0.2f + lean * 0.6f;
                    Tri2(k, a0, a1, a0 + new Vector3(0.05f, 0.09f, 0), e, 1, 1, 1);
                    Tri2(k, a0, a0 + new Vector3(-0.05f, 0.09f, 0), a1, e * 0.9f, 1, 1, 1);
                }
            }
            return k.ToMesh("WheatRow");
        }

        /// <summary>Two corn plants: a stalk, long arching leaves, and (when ripe) a cob and a tassel.</summary>
        public static Mesh CornRow(int seed, float height, Color leaf, bool cobs, bool dry)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            for (int p = 0; p < 2; p++)
            {
                var b = new Vector3(-0.25f + p * 0.5f + ((float)rng.NextDouble() - 0.5f) * 0.12f, 0, ((float)rng.NextDouble() - 0.5f) * 0.1f);
                float h = height * (0.85f + (float)rng.NextDouble() * 0.25f);
                var stalk = dry ? new Color(0.66f, 0.55f, 0.32f) : leaf * 0.85f; stalk.a = 1;
                Tri2(k, b + new Vector3(-0.04f, 0, 0), b + Vector3.up * h, b + new Vector3(0.04f, 0, 0), stalk, 0, 1, 0);
                Tri2(k, b + new Vector3(0, 0, -0.04f), b + Vector3.up * h, b + new Vector3(0, 0, 0.04f), stalk * 0.9f, 0, 1, 0);
                int leaves = height > 0.5f ? 5 : 3;
                for (int i = 0; i < leaves; i++)
                {
                    float y = h * (0.18f + 0.62f * i / leaves);
                    float ang = (i * 137f + p * 60f + (float)rng.NextDouble() * 30f) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    float len = 0.28f + 0.22f * height;
                    var root = b + Vector3.up * y;
                    var tip = root + dir * len + Vector3.up * (len * 0.15f - 0.08f);
                    var side = Vector3.Cross(dir, Vector3.up) * 0.05f;
                    var lc = dry ? new Color(0.72f, 0.6f, 0.36f) : leaf * (0.9f + 0.15f * (float)rng.NextDouble()); lc.a = 1;
                    Tri2(k, root - side, tip, root + side + Vector3.up * 0.04f, lc, 0.3f, 1, 0.3f);
                }
                if (cobs)
                {
                    var cob = b + Vector3.up * (h * 0.5f) + new Vector3(0.05f, 0, 0.03f);
                    k.Box(cob, new Vector3(0.06f, 0.18f, 0.06f), new Color(0.95f, 0.78f, 0.3f));
                    Tri2(k, b + Vector3.up * h + new Vector3(-0.07f, 0, 0), b + Vector3.up * (h + 0.16f), b + Vector3.up * h + new Vector3(0.07f, 0, 0), new Color(0.82f, 0.7f, 0.42f), 1, 1, 1);
                }
            }
            return k.ToMesh("CornRow");
        }

        /// <summary>Two cabbage heads: a pale heart and splayed outer leaves.</summary>
        public static Mesh CabbageRow(int seed, float size, Color col)
        {
            var k = new MeshKit();
            var rng = new System.Random(seed);
            for (int p = 0; p < 2; p++)
            {
                var b = new Vector3(-0.25f + p * 0.5f + ((float)rng.NextDouble() - 0.5f) * 0.1f, 0, ((float)rng.NextDouble() - 0.5f) * 0.1f);
                float s = size * (0.85f + (float)rng.NextDouble() * 0.3f);
                var heart = col * 1.25f; heart.a = 1;
                k.Cylinder(b, 0.11f * s, 0.16f * s, 5, heart * 0.9f, heart, 0.07f * s);
                for (int i = 0; i < 6; i++)
                {
                    float ang = (i * 60f + p * 25f) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    var side = Vector3.Cross(dir, Vector3.up) * 0.1f * s;
                    var lc = col * (0.85f + 0.2f * (float)rng.NextDouble()); lc.a = 1;
                    k.Tri(b + Vector3.up * 0.02f - side, b + dir * 0.26f * s + Vector3.up * 0.12f * s, b + Vector3.up * 0.02f + side, lc, 0, 0.4f, 0);
                }
            }
            return k.ToMesh("CabbageRow");
        }

        /// <summary>A stook: sheaves stood up together to dry, tied round the middle.</summary>
        public static Mesh Stook(Color straw)
        {
            var k = new MeshKit();
            k.Cone(Vector3.zero, 0.36f, 0.95f, 7, straw, 0, 0);
            k.Cylinder(Vector3.up * 0.42f, 0.2f, 0.07f, 7, straw * 0.7f);
            var head = straw * 1.12f; head.a = 1;
            k.Cone(Vector3.up * 0.78f, 0.16f, 0.32f, 6, head, 30, 0);
            return k.ToMesh("Stook");
        }

        /// <summary>A bundle of sheaves on a villager's shoulder (in the villager's own space).</summary>
        public static void Sheaf(MeshKit k, Color straw)
        {
            var m = k.M;
            k.M = Matrix4x4.TRS(new Vector3(0.16f, 1.2f, -0.05f), Quaternion.Euler(0, 0, 72), Vector3.one);
            k.Cylinder(new Vector3(0, -0.45f, 0), 0.12f, 0.9f, 6, straw, straw * 1.1f, 0.15f);
            k.Cylinder(new Vector3(0, -0.04f, 0), 0.14f, 0.07f, 6, straw * 0.65f);
            var ears = straw * 1.15f; ears.a = 1;
            k.Cone(new Vector3(0, 0.45f, 0), 0.2f, 0.22f, 6, ears);
            k.M = m;
        }

        /// <summary>A wooden plough: two handles, a beam and an iron share, pushed from behind.</summary>
        public static Mesh Plough()
        {
            var k = new MeshKit();
            var wood = new Color(0.5f, 0.36f, 0.22f); var iron = new Color(0.32f, 0.32f, 0.35f);
            k.M = Matrix4x4.TRS(new Vector3(0, 0.38f, 0.75f), Quaternion.Euler(-12, 0, 0), Vector3.one);
            k.Box(Vector3.zero, new Vector3(0.07f, 0.07f, 1.1f), wood);                                  // beam
            k.M = Matrix4x4.identity;
            k.M = Matrix4x4.TRS(new Vector3(-0.14f, 0.55f, 0.32f), Quaternion.Euler(38, 0, 0), Vector3.one);
            k.Box(Vector3.zero, new Vector3(0.05f, 0.05f, 0.62f), wood);                                 // left handle
            k.M = Matrix4x4.TRS(new Vector3(0.14f, 0.55f, 0.32f), Quaternion.Euler(38, 0, 0), Vector3.one);
            k.Box(Vector3.zero, new Vector3(0.05f, 0.05f, 0.62f), wood);                                 // right handle
            k.M = Matrix4x4.identity;
            k.Box(new Vector3(0, 0.12f, 0.62f), new Vector3(0.08f, 0.24f, 0.08f), wood);                 // standard
            k.Box(new Vector3(0, 0.05f, 0.78f), new Vector3(0.1f, 0.08f, 0.3f), iron);                   // share
            k.Box(new Vector3(0, 0.03f, 1.35f), new Vector3(0.5f, 0.04f, 0.04f), wood * 0.8f);           // yoke bar
            return k.ToMesh("Plough");
        }

        // ------------------------------------------------------------------ placement

        static float H01(int x, int z, int salt)
        {
            unchecked
            {
                int h = x * 73856093 ^ z * 19349663 ^ salt * 83492791;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
            }
        }

        bool Blocked(World w, in TerrainBuilder.Paint paint, float x, float z, float clearance)
        {
            if (TerrainBuilder.RoadDistance(paint, x, z) < clearance) return true;
            if (TerrainBuilder.InField(paint, x, z, out _, out _, out _, clearance * 0.6f)) return true;
            if (VillageLayout.DistanceToRiver(new Vec2(x, z)) < VillageLayout.RiverHalfWidth + clearance * 0.5f) return true;
            var p = new Vec2(x, z);
            foreach (var b in w.Buildings)
                if (Vec2.Distance(b.pos, p) < Mathf.Max(b.size.x, b.size.z) * 0.6f + clearance) return true;
            foreach (var lot in w.FreeLots)
                if (Vec2.Distance(lot.pos, p) < 5 + clearance) return true;
            foreach (var toy in VillageLayout.Toys)
                if (Vec2.Distance(toy.pos, p) < 1.8f + clearance) return true;
            if (Vec2.Distance(p, VillageLayout.LakeCenter) < VillageLayout.LakeRadius + 3) return true;
            return false;
        }

        public void Build(World w, float quality)
        {
            Density = quality;
            var paint = TerrainBuilder.BuildPaint(w);
            var foliageMat = Mats.Stylized("foliage", wind: 1f, foliage: 1f, rim: 0.35f, wrap: 0.6f, detail: 2);
            var trunkyMat = Mats.Stylized("foliage_pine", wind: 0.6f, foliage: 0.6f, rim: 0.3f, wrap: 0.55f, detail: 2);
            var flowerMat = Mats.Stylized("flowers", wind: 1.6f, foliage: 0.35f, rim: 0.1f, wrap: 0.8f, snow: 0.6f, frost: 0.85f);
            var rockMat = Mats.Stylized("rock", rim: 0.15f, wrap: 0.35f, detail: 4);

            var pines = new[] { NewSet(PineMesh(1, 1f), trunkyMat, true, 900), NewSet(PineMesh(2, 1.25f), trunkyMat, true, 900), NewSet(PineMesh(3, 0.8f), trunkyMat, true, 900) };
            var broad = new[] { NewSet(BroadleafMesh(4, 1f, Palette.Leaf, Palette.Bark), foliageMat, true, 900), NewSet(BroadleafMesh(5, 1.2f, Palette.Leaf, Palette.Bark), foliageMat, true, 900),
                                NewSet(BroadleafMesh(6, 0.9f, Palette.Birch, Palette.BarkLight), foliageMat, true, 900) };
            var bushes = new[] { NewSet(BushMesh(7), foliageMat, true, 260), NewSet(BushMesh(8), foliageMat, true, 260) };
            var rocks = new[] { NewSet(RockMesh(9), rockMat, true, 500), NewSet(RockMesh(10), rockMat, true, 500), NewSet(RockMesh(11), rockMat, true, 500) };
            var flowers = new[] { NewSet(FlowerMesh(14), flowerMat, false, 110), NewSet(FlowerMesh(15), flowerMat, false, 110), NewSet(FlowerMesh(16), flowerMat, false, 110), NewSet(FlowerMesh(17), flowerMat, false, 110) };
            var reeds = NewSet(ReedMesh(18), flowerMat, false, 160);
            _grass = new Grass();

            // the old oak - the crow's home
            var oak = NewSet(BroadleafMesh(99, 1.9f, Palette.Leaf * 0.9f, Palette.Bark), foliageMat, true, 1200);
            var oakPos = TerrainBuilder.Ground(VillageLayout.OakPos) - Vector3.up * 0.2f;
            Add(oak, Matrix4x4.TRS(oakPos, Quaternion.Euler(0, 37, 0), Vector3.one));
            Crown(oakPos, 5.2f, 12.5f);

            // forests
            float step = 4.6f / Mathf.Sqrt(Mathf.Max(0.3f, quality));
            int ext = Mathf.CeilToInt(380 / step);
            for (int gz = -ext; gz <= ext; gz++)
                for (int gx = -ext; gx <= ext; gx++)
                {
                    float x = gx * step + (H01(gx, gz, 1) - 0.5f) * step * 0.9f;
                    float z = gz * step + (H01(gx, gz, 2) - 0.5f) * step * 0.9f;
                    float r = Mathf.Sqrt(x * x + z * z);
                    bool far = Mathf.Abs(x) > 224 || Mathf.Abs(z) > 224;
                    if (far && H01(gx, gz, 9) > 0.45f) continue;
                    float forest = TerrainBuilder.Fbm(x * 0.012f + 100, z * 0.012f, 3) + Mathf.Clamp01((r - 60) / 90f) * 0.55f - 0.18f;
                    if (Mathf.Abs(x + 72) < 30 && Mathf.Abs(z - 30) < 25) forest += 0.4f; // woodcutters' forest
                    if (r < 48) forest -= 0.6f;
                    if (forest < 0.12f) continue;
                    float h = TerrainBuilder.Height(x, z);
                    if (h > 58 + TerrainBuilder.Fbm(x * 0.05f, z * 0.05f) * 10) continue;
                    var nrm = TerrainBuilder.Normal(x, z);
                    if (nrm.y < 0.62f) continue;
                    if (h < TerrainBuilder.WaterLevel + 0.4f) continue;
                    if (!far && Blocked(w, paint, x, z, 3.2f)) continue;
                    float pick = H01(gx, gz, 3);
                    float scale = 0.75f + H01(gx, gz, 4) * 0.6f;
                    var m = Matrix4x4.TRS(new Vector3(x, h - 0.15f, z), Quaternion.Euler(0, H01(gx, gz, 5) * 360, 0), Vector3.one * scale);
                    bool high = h > 22 || r > 150;
                    Set set;
                    if (high || pick < 0.35f) set = pines[(int)(H01(gx, gz, 6) * 3) % 3];
                    else set = broad[(int)(H01(gx, gz, 6) * 3) % 3];
                    Add(set, m);
                    if (!far) Crown(new Vector3(x, h, z), 2.8f * scale, 6.6f * scale);
                    if (!far && H01(gx, gz, 7) < 0.25f)
                    {
                        float bx = x + 2.5f, bz = z - 1.5f;
                        if (!Blocked(w, paint, bx, bz, 2.2f)) Add(bushes[gx & 1], Matrix4x4.TRS(TerrainBuilder.Ground(bx, bz), Quaternion.Euler(0, H01(gx, gz, 8) * 360, 0), Vector3.one * (0.7f + H01(gx, gz, 10) * 0.6f)));
                    }
                }

            // hedgerow bushes and orchard trees around the village
            for (int i = 0; i < 160; i++)
            {
                float a = H01(i, 0, 21) * Mathf.PI * 2, rr = 35 + H01(i, 1, 21) * 70;
                float x = Mathf.Cos(a) * rr, z = Mathf.Sin(a) * rr * 0.85f - 15;
                if (Blocked(w, paint, x, z, 2.5f)) continue;
                Add(bushes[i & 1], Matrix4x4.TRS(TerrainBuilder.Ground(x, z), Quaternion.Euler(0, a * 57, 0), Vector3.one * (0.6f + H01(i, 2, 21) * 0.7f)));
            }
            for (int i = 0; i < 26; i++)
            {
                float x = -40 + (i % 6 - 2.5f) * 4.2f + H01(i, 3, 22) * 1.5f, z = 22 + (i / 6 - 2f) * 4.2f;
                if (Blocked(w, paint, x, z, 1.6f)) continue;
                Add(broad[i % 2], Matrix4x4.TRS(TerrainBuilder.Ground(x, z), Quaternion.Euler(0, i * 47, 0), Vector3.one * 0.55f));
                Crown(TerrainBuilder.Ground(x, z), 1.6f, 3.7f);
            }

            // rocks
            for (int i = 0; i < 900; i++)
            {
                float x = (H01(i, 4, 23) - 0.5f) * 440, z = (H01(i, 5, 23) - 0.5f) * 440;
                float h = TerrainBuilder.Height(x, z);
                var nrm = TerrainBuilder.Normal(x, z);
                bool river = VillageLayout.DistanceToRiver(new Vec2(x, z)) < VillageLayout.RiverHalfWidth + 4;
                if (!(nrm.y < 0.86f || river || H01(i, 6, 23) < 0.15f)) continue;
                if (Blocked(w, paint, x, z, 1.5f) && !river) continue;
                float s = 0.4f + H01(i, 7, 23) * (nrm.y < 0.8f ? 2.4f : 1f);
                Add(rocks[i % 3], Matrix4x4.TRS(new Vector3(x, h - 0.15f, z), Quaternion.Euler(H01(i, 8, 23) * 20, H01(i, 9, 23) * 360, 0), new Vector3(s, s * (0.6f + H01(i, 10, 23) * 0.6f), s)));
            }

            // wildflowers near the village, in drifts of one or two kinds, and reeds along the water
            float gstep = 1.45f / Mathf.Sqrt(Mathf.Max(0.25f, quality));
            int gext = Mathf.CeilToInt(130 / gstep);
            for (int gz = -gext; gz <= gext; gz++)
                for (int gx = -gext; gx <= gext; gx++)
                {
                    float x = gx * gstep + (H01(gx, gz, 31) - 0.5f) * gstep;
                    float z = gz * gstep - 15 + (H01(gx, gz, 32) - 0.5f) * gstep;
                    if (x * x / (130f * 130f) + (z + 15) * (z + 15) / (125f * 125f) > 1) continue;
                    if (TerrainBuilder.RoadDistance(paint, x, z) < 2.3f) continue;
                    if (TerrainBuilder.InField(paint, x, z, out var fr, out _, out _, 0.3f) && fr.center.x != VillageLayout.Pasture.center.x) continue;
                    float h = TerrainBuilder.Height(x, z);
                    if (h < TerrainBuilder.WaterLevel + 0.25f) continue;
                    var nrm = TerrainBuilder.Normal(x, z);
                    if (nrm.y < 0.75f) continue;
                    var p = new Vec2(x, z);
                    bool nearBuilding = false;
                    foreach (var b in w.Buildings) if (Vec2.Distance(b.pos, p) < Mathf.Max(b.size.x, b.size.z) * 0.6f + 0.6f) { nearBuilding = true; break; }
                    foreach (var toy in VillageLayout.Toys) if (Vec2.Distance(toy.pos, p) < 1.7f) { nearBuilding = true; break; }
                    if (nearBuilding || (x * x + z * z) < 60) continue;
                    var rot = Quaternion.Euler(0, H01(gx, gz, 33) * 360, 0);
                    float s = 0.8f + H01(gx, gz, 34) * 0.7f;
                    float riverD = VillageLayout.DistanceToRiver(p);
                    if (riverD < VillageLayout.RiverHalfWidth + 2.2f && riverD > VillageLayout.RiverHalfWidth - 0.8f)
                    {
                        if (H01(gx, gz, 35) < 0.55f) Add(reeds, Matrix4x4.TRS(new Vector3(x, h - 0.1f, z), rot, Vector3.one * s));
                        continue;
                    }
                    float drift = TerrainBuilder.Fbm(x * 0.055f + 200, z * 0.055f, 2);
                    if (H01(gx, gz, 36) > (drift > 0.12f ? 0.34f : 0.025f)) continue;
                    float kind = Mathf.Repeat(TerrainBuilder.Fbm(x * 0.013f + 70, z * 0.013f, 2) * 4 + 4 + H01(gx, gz, 37) * 0.9f, 4);
                    Add(flowers[(int)kind % 4], Matrix4x4.TRS(new Vector3(x, h, z), rot, Vector3.one * s));
                }

            foreach (var s in _sets)
                foreach (var c in s.cells) c.arr = c.m.ToArray();
        }

        public void Draw(Camera cam)
        {
            if (cam == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            var camPos = cam.transform.position;
            int drawn = 0;
            foreach (var s in _sets)
            {
                var rp = new RenderParams(s.mat)
                {
                    shadowCastingMode = s.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = 0,
                };
                foreach (var c in s.cells)
                {
                    if (!c.hasBounds || c.arr.Length == 0) continue;
                    float d = Mathf.Sqrt(c.bounds.SqrDistance(camPos));
                    if (d > s.maxDistance) continue;
                    if (!GeometryUtility.TestPlanesAABB(_planes, c.bounds) && !(s.shadows && d < 120)) continue;
                    rp.worldBounds = c.bounds;
                    int total = c.arr.Length;
                    for (int start = 0; start < total; start += 1023)
                    {
                        int count = Mathf.Min(1023, total - start);
                        Graphics.RenderMeshInstanced(rp, s.mesh, 0, c.arr, count, start);
                        drawn += count;
                    }
                }
            }
            DrawnInstances = drawn;
            if (DrawGrass) _grass?.Draw(cam, _planes, Density >= 0.9f ? 1f : 0.6f);
        }
    }
}
